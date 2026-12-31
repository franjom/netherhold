import hashlib
import importlib.util
import io
import json
import os
from pathlib import Path
import subprocess
import sys
import tempfile
import time
import unittest
from concurrent.futures import ThreadPoolExecutor
from unittest.mock import patch


SPEC = importlib.util.spec_from_file_location('preflight_delegate', Path(__file__).with_name('delegate.py'))
d = importlib.util.module_from_spec(SPEC)
SPEC.loader.exec_module(d)


class CompilerPreflightContracts(unittest.TestCase):
    def setUp(self):
        fixture = tempfile.TemporaryDirectory(prefix='qwen-compiler-contract-')
        runtime = tempfile.TemporaryDirectory(prefix='qwen-compiler-runtime-')
        self.addCleanup(fixture.cleanup)
        self.addCleanup(runtime.cleanup)
        self.root, self.output = Path(fixture.name).resolve(), Path(runtime.name).resolve()
        self.source = 'tests/Fixture.Tests/Subject.cs'
        self.project = 'tests/Fixture.Tests/Fixture.Tests.csproj'
        (self.root / self.source).parent.mkdir(parents=True)
        (self.root / self.source).write_text('class Subject {}')
        (self.root / self.project).write_text('<Project />')
        (self.root / '.gitignore').write_text('bin/\nobj/\n')
        d.git('init', '-q', cwd=self.root)
        d.git('add', '.', cwd=self.root)
        d.git('-c', 'user.name=Contract Tests', '-c', 'user.email=tests@example.invalid',
              'commit', '-qm', 'fixture', cwd=self.root)
        (self.root / self.source).write_text('class Subject { int draft; }')
        self.task = dict(id='compiler', description='Compiler-only contract',
                         allowed_paths=[self.source], acceptance_criteria=['bounded'],
                         compiler_preflight_project=self.project, timeout_seconds=30)
        self.control = self.output / 'workflow-test'
        self.control.mkdir()
        self.state = dict(task_sha256=self.task_hash(), worktree=str(self.root),
                          cycles_started=0, receipts=[], ignored_artifact_hashes={},
                          control=str(self.control))
        self.summary = self.root / '.qwen-summary.json'
        self.api = d.workflow_api()
        self.workflow = d.load_workflow()
        self.module = self.api['compiler_preflight']
        self.calls = []
        self.code, self.log = 0, 'Build succeeded.'
        self.api['execute'] = self.build
        self.persist()

    def task_hash(self):
        return hashlib.sha256(json.dumps(self.task, sort_keys=True).encode()).hexdigest()

    def persist(self):
        self.state['task_sha256'] = self.task_hash()
        d.save(self.output / 'task.json', self.task)
        d.save(self.output / 'workflow-state.json', self.state)

    def build(self, argv, cwd, timeout, env):
        self.calls.append((argv, cwd, timeout, env))
        generated = self.root / 'tests/Fixture.Tests/bin/generated.dll'
        generated.parent.mkdir(exist_ok=True)
        generated.write_text('compiler output')
        return self.code, self.log

    def checkpoint(self, ignored):
        self.state['ignored_artifact_hashes'] = ignored
        d.save(self.output / 'workflow-state.json', self.state)

    def invoke(self, extra=None, remaining=20):
        request = dict(request_id='a' * 32, task_sha256=self.state['task_sha256'])
        request.update(extra or {})
        d.save(self.control / self.module.REQUEST, request)
        fatal = self.workflow.handle_compiler_preflight(
            self.api, self.task, self.root, self.summary, self.output,
            self.control, self.state, self.checkpoint, remaining)
        return json.loads((self.control / self.module.RESPONSE).read_text()), fatal

    def test_only_two_compiler_builds_across_reloaded_state_and_no_validation_cycle(self):
        for attempt in (1, 2):
            response, fatal = self.invoke()
            self.assertEqual(response['status'], 'passed')
            self.assertEqual(response['attempt'], attempt)
            self.assertIsNone(fatal)
            self.assertTrue(response['compiler_only'])
        self.state = json.loads((self.output / 'workflow-state.json').read_text())
        response, fatal = self.invoke()
        self.assertEqual(response['status'], 'refused')
        self.assertIn('exhausted', response['error'])
        self.assertEqual(len(self.calls), 2)
        self.assertEqual(self.state['cycles_started'], 0)
        self.assertEqual(self.state['receipts'], [])
        self.assertIn('tests/Fixture.Tests/bin/generated.dll', self.state['ignored_artifact_hashes'])

    def test_fixed_build_command_cannot_run_tests_or_accept_request_arguments(self):
        response, _ = self.invoke({'argv': ['dotnet', 'test'], 'project': 'other.csproj'})
        self.assertEqual(response['status'], 'refused')
        self.assertEqual(self.calls, [])
        response, _ = self.invoke()
        self.assertEqual(response['status'], 'passed')
        self.assertEqual(self.calls[0][0],
                         ['dotnet', 'build', '-c', 'Release', 'tests/Fixture.Tests/Fixture.Tests.csproj'])
        self.assertNotIn('test', self.calls[0][0])

    def test_disabled_and_invalid_projects_never_start_compiler(self):
        for value in (True, ['a.csproj'], '../x.csproj', 'tests/X.Tests/X.Tests.csproj --target:VSTest',
                      'tests/X.Tests/../Other.csproj'):
            with self.subTest(value=value), self.assertRaises(ValueError):
                self.module.build_command(dict(self.task, compiler_preflight_project=value))
        self.task.pop('compiler_preflight_project')
        response, _ = self.invoke()
        self.assertEqual(response['status'], 'refused')
        self.assertEqual(self.calls, [])

    def test_preflight_is_refused_after_freezing_and_stale_compile_cannot_start_baseline(self):
        self.state['cycles_started'] = 1
        response, _ = self.invoke()
        self.assertEqual(response['status'], 'refused')
        self.assertEqual(self.calls, [])
        self.state['cycles_started'] = 0
        self.invoke()
        self.workflow.require_compiler_preflight(self.api, self.task, self.root, self.summary, self.state)
        (self.root / self.source).write_text('class Subject { int editedAfterCompile; }')
        with self.assertRaisesRegex(ValueError, 'stale'):
            self.workflow.require_compiler_preflight(self.api, self.task, self.root, self.summary, self.state)

    def test_second_failed_compile_is_terminal_even_on_resume(self):
        self.code = 1
        self.assertIsNone(self.invoke()[1])
        response, fatal = self.invoke()
        self.assertTrue(response['task_stopped'])
        self.assertIn('Second compiler', fatal)
        with patch.object(self.workflow.subprocess, 'Popen') as launch:
            with self.assertRaisesRegex(ValueError, 'Second compiler'):
                self.workflow.execute_connected(self.api, self.task, self.root, self.summary,
                    self.output, {}, ['unused'], resumed=True)
            launch.assert_not_called()
        self.assertEqual(len(self.calls), 2)

    def test_remaining_time_caps_compile_and_zero_time_does_not_run(self):
        response, _ = self.invoke(remaining=0)
        self.assertEqual(response['status'], 'refused')
        self.assertEqual(self.calls, [])
        self.invoke(remaining=2.5)
        self.assertEqual(self.calls[0][2], 2.5)

    def test_only_bounded_owned_file_error_lines_reach_worker_and_credentials_are_redacted(self):
        own = str(self.root / self.source)
        self.code = 1
        self.log = '\n'.join([
            'private arbitrary build output',
            f'{self.root / "other.cs"}(1,2): error CS1000: OUTSIDE',
            *[f'{own}({i},2): error CS1503: PRIVATE_TEST_TOKEN ' + 'x' * 1000 for i in range(20)]])
        with patch.dict(os.environ, {'QWEN_API_KEY': 'PRIVATE_TEST_TOKEN'}):
            response, _ = self.invoke()
        errors = response['compiler_errors']
        self.assertEqual(len(errors), 10)
        self.assertTrue(all(len(line.encode()) <= 400 for line in errors))
        encoded = json.dumps(response)
        self.assertNotIn('PRIVATE_TEST_TOKEN', encoded)
        self.assertNotIn('OUTSIDE', encoded)
        self.assertNotIn('private arbitrary', encoded)
        self.assertIn('[REDACTED]', encoded)

    def test_modified_build_configuration_and_second_test_project_are_refused(self):
        self.task['allowed_paths'].append(self.project)
        (self.root / self.project).write_text('<Project><Target Name="RunTests" /></Project>')
        self.persist()
        response, _ = self.invoke()
        self.assertEqual(response['status'], 'refused')
        self.assertIn('build configuration', response['error'])
        self.assertEqual(self.calls, [])
        (self.root / self.project).write_text('<Project />')
        other = self.root / 'tests/Other.Tests/Other.cs'
        other.parent.mkdir(parents=True)
        other.write_text('class Other {}')
        self.task['allowed_paths'].append('tests/Other.Tests/Other.cs')
        self.persist()
        response, _ = self.invoke()
        self.assertEqual(response['status'], 'refused')
        self.assertIn('exactly', response['error'])
        self.assertEqual(self.calls, [])

    def test_compiler_cannot_change_attested_inputs(self):
        normal = self.build
        def changed(*args):
            result = normal(*args)
            (self.root / self.source).write_text('changed during compilation')
            return result
        self.api['execute'] = changed
        response, fatal = self.invoke()
        self.assertEqual(response['status'], 'failed')
        self.assertTrue(response['task_stopped'])
        self.assertIn('changed inputs', fatal)

    def test_mixed_case_build_imports_are_refused_before_any_compiler(self):
        self.task['allowed_paths'] = ['tests/Fixture.Tests']
        self.persist()
        for name in ('Directory.Build.PROPS', 'Directory.Build.TARGETS',
                     'Directory.Build.RSP', 'Fixture.Tests.csproj.USER'):
            with self.subTest(name=name):
                configuration = self.root / 'tests/Fixture.Tests' / name
                configuration.write_text('<Project />')
                response, _ = self.invoke()
                self.assertEqual(response['status'], 'refused')
                self.assertIn('build configuration', response['error'])
                configuration.unlink()
        self.assertEqual(self.calls, [])

    def test_malformed_requests_are_refused_without_aborting_controller(self):
        for raw in ('not JSON', '[]', 'null',
                    json.dumps({'request_id': None, 'task_sha256': self.state['task_sha256']}),
                    json.dumps({'request_id': 3, 'task_sha256': self.state['task_sha256']})):
            with self.subTest(raw=raw):
                (self.control / self.module.REQUEST).write_text(raw)
                fatal = self.workflow.handle_compiler_preflight(
                    self.api, self.task, self.root, self.summary, self.output,
                    self.control, self.state, self.checkpoint, 20)
                response = json.loads((self.control / self.module.RESPONSE).read_text())
                self.assertEqual(response['status'], 'refused')
                self.assertIsNone(fatal)
                self.assertFalse((self.control / self.module.REQUEST).exists())
        self.assertEqual(self.calls, [])

    def test_captured_report_and_compiled_inputs_cannot_change_at_baseline(self):
        self.invoke()
        allowed = self.state['ignored_artifact_hashes']
        report = dict(status='completed', changes=[], tests=[], unresolved_issues=[])
        captured = json.dumps(report).encode()
        self.summary.write_text(json.dumps(dict(report, status='blocked')))
        with self.assertRaisesRegex(ValueError, 'preservation'):
            self.workflow.validate_cycle(self.api, self.task, self.root, self.summary,
                self.output, 1, allowed, submitted_report=captured)
        self.summary.write_bytes(captured)
        compiled = self.workflow.require_compiler_preflight(
            self.api, self.task, self.root, self.summary, self.state)
        (self.root / self.source).write_text('class Subject { int changedBeforeBaseline; }')
        with self.assertRaisesRegex(ValueError, 'Compiled inputs changed'):
            self.workflow.validate_cycle(self.api, self.task, self.root, self.summary,
                self.output, 2, allowed, submitted_report=captured, required_inputs=compiled)

    def test_compiled_inputs_preserve_narrow_validation_scope(self):
        self.invoke()
        self.task['validation_inputs'] = [self.source]
        report = dict(status='completed', changes=[], tests=[], unresolved_issues=[])
        self.summary.write_text(json.dumps(report))
        compiled = self.workflow.require_compiler_preflight(
            self.api, self.task, self.root, self.summary, self.state)
        receipt, feedback, _ = self.workflow.validate_cycle(
            self.api, self.task, self.root, self.summary, self.output, 1,
            self.state['ignored_artifact_hashes'], required_inputs=compiled)
        self.assertTrue(receipt['passed'])
        self.assertEqual(feedback, '')
        self.assertEqual(receipt['input_scopes'], [self.source])
        self.assertEqual(set(receipt['input_blobs']), {self.source})

    def test_blocked_and_failed_first_reports_need_no_green_compile(self):
        receiver = self.output / 'blocked_receiver.py'
        receiver.write_text("""from pathlib import Path
import sys,time,json,os
control=Path(sys.argv[sys.argv.index('--control')+1])
summary=Path(sys.argv[sys.argv.index('--summary')+1])
status=sys.argv[sys.argv.index('--status')+1]
def publish(path,data):
 temporary=path.with_suffix('.tmp');temporary.write_text(json.dumps(data));os.replace(temporary,path)
publish(control.parent/'concord-session.json',{'session_id':'blocked-test'})
publish(summary,{'status':status,'changes':[],'tests':[],'unresolved_issues':['stopped']})
publish(control/'ready.json',{'cycle':1})
response=control/'response.json'
while not response.exists():time.sleep(.02)
action=json.loads(response.read_text())['action'];response.unlink()
sys.exit(3 if action=='blocked' else 1)
""")
        for status in ('blocked', 'failed'):
            with self.subTest(status=status):
                output = self.output / status
                output.mkdir()
                with patch.object(self.workflow, 'require_compiler_preflight',
                                  side_effect=AssertionError('Blocked reports must not require compilation')):
                    result = self.workflow.execute_connected(
                        self.api, self.task, self.root, self.summary, output,
                        d.validation_environment(), [sys.executable, str(receiver),
                        '--summary', str(self.summary), '--status', status])
                self.assertEqual(result['exit_code'], 3)
                self.assertEqual(result['compiler_preflights'], [])
                receipt = result['receipts'][0]
                self.assertEqual(receipt['commands'], [])
                preserved = Path(receipt['path']).parent / 'worker-report.json'
                self.assertEqual(json.loads(preserved.read_text())['status'], status)
        self.assertEqual(self.calls, [])

    def test_supervisor_cli_has_no_command_or_project_override(self):
        with patch.object(sys, 'argv', ['delegate.py', 'compiler-preflight', '--output',
                                       str(self.output), '--project', 'other.csproj']):
            with patch('sys.stderr', new=io.StringIO()), self.assertRaises(SystemExit) as failure:
                d.main()
        self.assertEqual(failure.exception.code, 2)
        self.assertEqual(self.calls, [])

    def test_request_transport_and_controller_stop_after_second_failure(self):
        self.code = 1
        previous = self.control
        with ThreadPoolExecutor(max_workers=1) as pool:
            future = pool.submit(self.workflow.execute_connected, self.api, self.task, self.root,
                                 self.summary, self.output, dict(os.environ),
                                 [sys.executable, '-c', 'import time; time.sleep(30)'])
            deadline = time.monotonic() + 10
            while time.monotonic() < deadline:
                state = json.loads((self.output / 'workflow-state.json').read_text())
                if Path(state['control']) != previous:
                    break
                time.sleep(0.02)
            else:
                self.fail('Controller did not publish its control directory')
            first = self.module.request(self.api, self.output)
            second = self.module.request(self.api, self.output)
            self.assertEqual(first['status'], 'failed')
            self.assertTrue(second['task_stopped'])
            result = future.result(timeout=10)
        self.assertEqual(result['exit_code'], 3)
        self.assertEqual(result['cycles_started'], 0)
        self.assertEqual(len(self.calls), 2)
        self.assertEqual((self.root / self.source).read_text(), 'class Subject { int draft; }')


if __name__ == '__main__':
    unittest.main()
