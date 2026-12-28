import importlib.util
import pathlib
import io
import json
import tempfile
from concurrent.futures import ThreadPoolExecutor
import urllib.error
import unittest
from unittest.mock import patch

SPEC = importlib.util.spec_from_file_location('delegate', pathlib.Path(__file__).with_name('delegate.py'))
d = importlib.util.module_from_spec(SPEC)
SPEC.loader.exec_module(d)


class Contracts(unittest.TestCase):
    def setUp(self):
        self.fixture = tempfile.TemporaryDirectory(prefix='qwen-contract-')
        self.addCleanup(self.fixture.cleanup)
        self.root = pathlib.Path(self.fixture.name).resolve()
        self.root_patch = patch.object(d, 'ROOT', self.root)
        self.root_patch.start()
        self.addCleanup(self.root_patch.stop)
        self.env = patch.dict(d.os.environ, {'QWEN_API_BASE_URL': 'http://example.test/v1', 'QWEN_API_KEY': 'secret', 'QWEN_MODEL_ID': 'actual-id'})
        self.env.start()
        self.addCleanup(self.env.stop)
        self.mcp_env = patch.dict(d.os.environ, {'QWEN_MCP_MEMORY': '', 'QWEN_MCP_GHIDRA': '', 'QWEN_MCP_CONCORD': '0'})
        self.mcp_env.start()
        self.addCleanup(self.mcp_env.stop)

    def test_unreadable_brief_rejected_before_worker_side_effects(self):
        invalid = [
            {'description': 'x' * 1801},
            {'description': 'a\n' * 1001},
            {'description': ('a' * 1000 + '\n') * 41},
            {'description': 'ž' * 901},
            {'description': 'text\0binary'},
            {'acceptance_criteria': ['criterion' * 300]},
        ]
        for fields in invalid:
            with self.subTest(fields=tuple(fields)):
                task = dict(id='bounded', description='small task', allowed_paths=['a'], acceptance_criteria=['done'])
                task.update(fields)
                output = self.root / 'rejected-output'
                with patch.object(d, 'executable') as binary, patch.object(d, 'git') as git, self.assertRaisesRegex(ValueError, 'Task brief'):
                    d.run_task(task, output)
                binary.assert_not_called()
                git.assert_not_called()
                self.assertFalse(output.exists())

    def test_prompt_redacts_escaped_credentials_in_metadata_and_instructions(self):
        key = 'a"b\\c'
        task = dict(id='redacted', description='Never retain ' + key, allowed_paths=['a'], acceptance_criteria=['Remove ' + key])
        with patch.dict(d.os.environ, {'QWEN_API_KEY': key}):
            prompt = d.worker_prompt(task, '.summary.json')
        self.assertNotIn(key, prompt)
        self.assertNotIn(json.dumps(key)[1:-1], prompt)
        self.assertEqual(prompt.count('[REDACTED]'), 2)

    def test_validation_environment_has_no_credentials(self):
        with patch.dict(d.os.environ, {'GH_TOKEN': 'hidden', 'QWEN_WORKER_ACTIVE': ''}):
            env = d.validation_environment()
        self.assertNotIn('GH_TOKEN', env)
        self.assertNotIn('QWEN_API_KEY', env)
        self.assertEqual(env['QWEN_WORKER_ACTIVE'], '1')

    def test_escaped_secret_redacted_before_serialization(self):
        with patch.dict(d.os.environ, {'QWEN_API_KEY': 'a"b\\c'}):
            target = self.root / 'secret.json'
            d.save(target, {'nested': ['a"b\\c']})
            self.assertEqual(json.loads(target.read_text())['nested'], ['[REDACTED]'])

    def test_missing_config(self):
        with patch.dict(d.os.environ, {}, clear=True), self.assertRaises(ValueError):
            d.configuration()

    def test_scope_traversal(self):
        with self.assertRaises(ValueError):
            d.validate_task(dict(id='x', description='x', allowed_paths=['../escape'], acceptance_criteria=['x']))

    def test_retry_limit(self):
        with self.assertRaises(ValueError):
            d.validate_task(dict(id='x', description='x', allowed_paths=['src'], acceptance_criteria=['x'], attempt=4))

    def test_scope(self):
        self.assertTrue(d.in_scope('src/a.cs', ['src']))
        self.assertFalse(d.in_scope('src-other/a.cs', ['src']))

    def test_invalid_summary(self):
        with self.assertRaises(ValueError):
            d.validate_summary({'status': 'complete'})

    def test_redaction(self):
        self.assertEqual(d.redact('hello secret', 'secret'), 'hello [REDACTED]')

    def test_invalid_credentials(self):
        with patch.object(d.urllib.request, 'urlopen', side_effect=urllib.error.HTTPError('url', 401, 'unauthorized', {}, None)):
            with self.assertRaisesRegex(ValueError, '401'):
                d.request_api('/models')

    def test_unreachable(self):
        with patch.object(d.urllib.request, 'urlopen', side_effect=urllib.error.URLError('offline')):
            with self.assertRaisesRegex(ValueError, 'unreachable'):
                d.request_api('/models')

    def test_invalid_model(self):
        with patch.object(d, 'request_api', return_value=io.StringIO('{"data": []}')):
            with self.assertRaisesRegex(ValueError, 'absent'):
                d.validate_api()

    def test_actual_process_timeout(self):
        with self.assertRaises(TimeoutError):
            d.execute([d.sys.executable, '-c', 'import time; time.sleep(10)'], d.ROOT, 0.1)

    def test_process_failure(self):
        code, log = d.execute([d.sys.executable, '-c', 'raise SystemExit(7)'], d.ROOT, 5)
        self.assertEqual(code, 7)

    def test_permissions(self):
        config = d.overlay({'allowed_paths': ['src'], 'mode': 'review'}, pathlib.Path('work'), pathlib.Path('report.json'))
        self.assertIn({'action': 'shell', 'resource': '*', 'effect': 'deny'}, config['permissions'])
        self.assertIn({'action': 'edit', 'resource': '*', 'effect': 'deny'}, config['permissions'])
        self.assertNotIn('secret', json.dumps(config))

    def test_limits_require_pair(self):
        with patch.dict(d.os.environ, {'QWEN_CONTEXT_TOKENS': '8192', 'QWEN_OUTPUT_TOKENS': ''}):
            with self.assertRaisesRegex(ValueError, 'both'):
                d.overlay({'allowed_paths': ['src']}, pathlib.Path('work'), pathlib.Path('report.json'))

    def test_configured_output_limit_overrides_opencode_cap_in_child_only(self):
        for output in ('131072', '130000'):
            with self.subTest(output=output), patch.dict(d.os.environ, {
                'QWEN_CONTEXT_TOKENS': '256000', 'QWEN_OUTPUT_TOKENS': output,
                'OPENCODE_EXPERIMENTAL_OUTPUT_TOKEN_MAX': '32000',
            }):
                env = d.runtime_environment(self.root / output)
                self.assertEqual(env['OPENCODE_EXPERIMENTAL_OUTPUT_TOKEN_MAX'], output)
                self.assertEqual(d.os.environ['OPENCODE_EXPERIMENTAL_OUTPUT_TOKEN_MAX'], '32000')
                self.assertEqual(d.overlay()['providers']['qwen']['models']['actual-id']['limit']['output'], int(output))

    def test_unconfigured_output_preserves_opencode_cap_environment(self):
        for inherited in (None, '64000'):
            with self.subTest(inherited=inherited), patch.dict(d.os.environ, {'QWEN_OUTPUT_TOKENS': ''}):
                if inherited is None:
                    d.os.environ.pop('OPENCODE_EXPERIMENTAL_OUTPUT_TOKEN_MAX', None)
                else:
                    d.os.environ['OPENCODE_EXPERIMENTAL_OUTPUT_TOKEN_MAX'] = inherited
                env = d.runtime_environment(self.root / str(inherited))
                self.assertEqual(env.get('OPENCODE_EXPERIMENTAL_OUTPUT_TOKEN_MAX'), inherited)

    def test_mcp_is_opt_in(self):
        with patch.dict(d.os.environ, {'QWEN_MCP_MEMORY': '', 'QWEN_MCP_GHIDRA': ''}):
            self.assertNotIn('mcp', d.overlay())

    def test_vscode_delegation_output_uses_temp_directory(self):
        tasks = json.loads((pathlib.Path(__file__).resolve().parents[2] / '.vscode/tasks.json').read_text(encoding='utf-8-sig'))
        task = next(item for item in tasks['tasks'] if item['label'] == 'Qwen: delegate task')
        self.assertEqual(task['args'][task['args'].index('--output') + 1], '${env:TEMP}/${input:qwenOutput}')
        default = next(item['default'] for item in tasks['inputs'] if item['id'] == 'qwenOutput')
        self.assertFalse(any(char in default for char in '/\\:'))

    def test_external_runtime_rejects_other_checkout_and_redirected_temp(self):
        checkout = self.root / 'other-checkout'
        checkout.mkdir()
        (checkout / '.git').write_text('gitdir: elsewhere')
        with patch.object(d, 'ROOT', self.root / 'linked-worker'):
            with self.assertRaisesRegex(ValueError, 'outside the checkout'):
                d.external_runtime(checkout / 'logs')
            with patch.object(d.tempfile, 'gettempdir', return_value=str(checkout)):
                with self.assertRaisesRegex(ValueError, 'outside the checkout'):
                    d.runtime_home('interactive')

    def test_mcp_only_allows_named_read_tools(self):
        with patch.dict(d.os.environ, {'QWEN_MCP_MEMORY': '1', 'QWEN_MCP_GHIDRA': '1'}):
            config = d.overlay()
        rules = config['permissions']
        self.assertIn({'action': '*', 'resource': '*', 'effect': 'deny'}, rules)
        self.assertIn({'action': 'memory_search_nodes', 'resource': '*', 'effect': 'allow'}, rules)
        self.assertIn({'action': 'ghidra_decompile_function', 'resource': '*', 'effect': 'allow'}, rules)
        for tool in ['memory_create_entities', 'memory_add_observations', 'ghidra_save',
                     'ghidra_delete_project_binary', 'ghidra_set_comment', 'ghidra_rename_function']:
            self.assertFalse(any(rule['action'] == tool for rule in rules))
        self.assertNotIn('--servers', config['mcp']['servers']['memory']['command'])
        self.assertEqual(config['mcp']['servers']['ghidra']['command'][-2:], ['--agent', 'qwen'])

    def test_mcp_output_inside_checkout_rejected_before_worktree_creation(self):
        task = dict(id='mcp', description='read', mode='review', allowed_paths=[], acceptance_criteria=['read'])
        with patch.dict(d.os.environ, {'QWEN_MCP_MEMORY': '1'}), patch.object(d, 'executable', return_value='fake'), patch.object(d, 'git') as git:
            with self.assertRaisesRegex(ValueError, 'outside the checkout'):
                d.run_task(task, self.root / 'unsafe-output')
            git.assert_not_called()

    def test_overlay_contract(self):
        config = d.overlay({'allowed_paths': ['src']}, self.root, self.root / 'summary.json')
        self.assertEqual(config['providers']['qwen']['package'], '@opencode/ai/providers/openai-compatible')
        self.assertIn({'action': 'external_directory', 'resource': '*', 'effect': 'deny'}, config['permissions'])
        self.assertIn({'action': 'subagent', 'resource': '*', 'effect': 'deny'}, config['permissions'])
        self.assertIn({'action': 'edit', 'resource': 'src/*', 'effect': 'allow'}, config['permissions'])
        self.assertEqual(config['providers']['qwen']['settings']['apiKey'], '{env:QWEN_API_KEY}')

    def test_concord_uses_session_identity_and_only_coordination_tools(self):
        with patch.object(d, 'concord_package', return_value=self.root / 'concord'):
            config = d.overlay(concord_enabled=True)
        server = config['mcp']['servers']['concord']
        self.assertEqual(server['environment'], {'CONCORD_AGENT_KIND': 'opencode', 'CONCORD_AGENT_ID': ''})
        allowed = {rule['action'] for rule in config['permissions']
                   if rule['effect'] == 'allow' and rule['action'].startswith('concord_')}
        self.assertEqual(allowed, {'concord_start_work', 'concord_inspect_work',
                                   'concord_update_work', 'concord_finish_work'})

    def test_worker_does_not_inherit_the_supervisors_concord_identity(self):
        with patch.dict(d.os.environ, {'CONCORD_AGENT_ID': 'codex:parent', 'CONCORD_AGENT_KIND': 'codex'}):
            env = d.runtime_environment(self.root / 'identity')
            self.assertNotIn('CONCORD_AGENT_ID', env)
            self.assertNotIn('CONCORD_AGENT_KIND', env)
            self.assertEqual(d.os.environ['CONCORD_AGENT_ID'], 'codex:parent')

    def test_private_server_overrides_preferred_and_legacy_credentials(self):
        module = pathlib.Path(__file__).with_name('concord_run.mjs').resolve().as_uri()
        script = ('import assert from "node:assert/strict"; '
                  'import { privateServerAuthentication } from ' + json.dumps(module) + '; '
                  'for (const inherited of ["operator-credential", "", undefined]) { '
                  'const environment = { OPENCODE_SERVER_PASSWORD: "legacy-operator" }; '
                  'if (inherited !== undefined) environment.OPENCODE_PASSWORD = inherited; '
                  'const password = privateServerAuthentication(environment); '
                  'assert.ok(password.length >= 32); '
                  'assert.notEqual(password, inherited); '
                  'assert.notEqual(password, "legacy-operator"); '
                  'assert.equal(environment.OPENCODE_PASSWORD, password); '
                  'assert.equal(environment.OPENCODE_SERVER_PASSWORD, password); }')
        before = dict(d.os.environ)
        result = d.subprocess.run(['node', '--input-type=module', '-e', script],
                                  capture_output=True, text=True, timeout=10)
        self.assertEqual(result.returncode, 0, result.stderr)
        self.assertEqual(dict(d.os.environ), before)

    def test_v2_project_config_stays_disabled_despite_ambient_override(self):
        with patch.dict(d.os.environ, {'OPENCODE_CONFIG_PROJECT_DISABLE': '0'}):
            env = d.runtime_environment(self.root / 'config-isolation')
            self.assertEqual(env['OPENCODE_CONFIG_PROJECT_DISABLE'], '1')
            self.assertEqual(env['OPENCODE_DISABLE_PROJECT_CONFIG'], '1')
            self.assertEqual(d.os.environ['OPENCODE_CONFIG_PROJECT_DISABLE'], '0')

    def test_connected_worker_requires_supervisor_before_side_effects(self):
        task = dict(id='connected', description='small task', allowed_paths=['a'], acceptance_criteria=['done'])
        with patch.dict(d.os.environ, {'QWEN_MCP_CONCORD': '1'}), patch.object(d, 'git') as git, patch.object(d, 'executable') as binary:
            with self.assertRaisesRegex(ValueError, 'supervisor_agent_id'):
                d.run_task(task, self.root / 'unused')
            git.assert_not_called()
            binary.assert_not_called()

    def test_connected_prompt_explains_questions_and_identity(self):
        task = dict(id='connected', description='small task', allowed_paths=['a'], acceptance_criteria=['done'],
                    supervisor_agent_id='codex:supervisor', concord_task_id='parent-task')
        prompt = d.worker_prompt(task, 'report.json', True)
        self.assertIn('Your supervisor is codex:supervisor', prompt)
        self.assertIn('launcher identity notice', prompt)
        self.assertIn('without writing a final report', prompt)
        self.assertIn('parent task is parent-task', prompt)

    def test_recursion_denied_before_executable(self):
        with patch.dict(d.os.environ, {'QWEN_WORKER_ACTIVE': '1'}), patch.object(d, 'executable') as executable:
            with self.assertRaisesRegex(ValueError, 'Recursive'):
                d.run_task({}, self.root / 'never')
            executable.assert_not_called()

    def test_retry_requires_result_path(self):
        with self.assertRaisesRegex(ValueError, 'previous_result'):
            d.validate_task(dict(id='retry', description='fix', allowed_paths=['src'], acceptance_criteria=['a'], attempt=2))

    def test_response_read_timeout(self):
        from unittest.mock import Mock
        response = Mock()
        response.read.side_effect = TimeoutError('slow')
        with self.assertRaisesRegex(ValueError, 'read failed or timed out'):
            d.read_response(response)

    def test_git_error_retains_stderr(self):
        with self.assertRaisesRegex(ValueError, 'not a git repository'):
            d.git('status', cwd=self.root)

    def git_fixture(self):
        d.git('init', cwd=self.root)
        (self.root / '.gitignore').write_text('bin/\nobj/\n')
        (self.root / 'source file.txt').write_text('baseline')
        d.git('add', '.', cwd=self.root)
        d.git('-c', 'user.name=Qwen Test', '-c', 'user.email=qwen-test@example.invalid', 'commit', '-m', 'baseline', cwd=self.root)

    def actual_run(self, behavior, task=None, visible_markers=()):
        task = task or dict(id='actual', description=('task' * 100 + '\n') * 85, allowed_paths=['source file.txt', 'new file.txt'], acceptance_criteria=['done'], validation_commands=[['validator']])
        def worker(argv, cwd, timeout, env=None):
            if argv[0] == 'validator':
                self.assertNotEqual(behavior, 'worker_ignored', 'Validation must not run after ignored worker writes')
                self.assertNotIn('QWEN_API_KEY', env)
                self.assertNotIn('GH_TOKEN', env)
                self.assertEqual(env['QWEN_WORKER_ACTIVE'], '1')
                (cwd / 'bin').mkdir(exist_ok=True)
                (cwd / 'bin/result.dll').write_bytes(b'ignored binary')
                if behavior == 'validation_edit':
                    (cwd / 'source file.txt').write_text('validator changed source')
                return 0, 'pass'
            self.assertLess(sum(map(len, argv)), 2000)
            self.assertIn('--file', argv)
            prompt = pathlib.Path(argv[argv.index('--file') + 1]).read_text()
            # Reproduce the pinned OpenCode attachment reader's observed line clipping.
            visible = '\n'.join(line[:2000] for line in prompt.splitlines()[:2000])
            for marker in visible_markers:
                self.assertIn(marker, visible)
            self.assertIn(task['description'], prompt)
            summary = cwd / ('.qwen-summary-' + cwd.name[5:] + '.json')
            summary.write_text(json.dumps(dict(status='completed', changes=[], tests=[], unresolved_issues=[])))
            (cwd / 'source file.txt').write_text('worker changed source')
            (cwd / 'new file.txt').write_text('new source')
            if behavior == 'worker_ignored':
                injected = cwd / 'src/X/obj/X.csproj.nuget.g.props'
                injected.parent.mkdir(parents=True)
                injected.write_text('worker-created build import')
            return 0, '{}'
        with patch.object(d, 'executable', return_value='fake'), patch.object(d, 'execute', side_effect=worker), patch.dict(d.os.environ, {'GH_TOKEN': 'must-not-inherit'}):
            return d.run_task(task, self.root / ('output-' + d.uuid.uuid4().hex))

    def test_fixture_and_final_criterion_reach_attachment_preview(self):
        self.git_fixture()
        task = dict(id='complete-brief', description=('Read this bounded instruction.\n' * 100) + 'EXACT_FIXTURE_END',
            allowed_paths=['source file.txt', 'new file.txt'], acceptance_criteria=['FINAL_CRITERION_REACHED'],
            validation_commands=[['validator']])
        result = self.actual_run('success', task, visible_markers=('EXACT_FIXTURE_END', 'FINAL_CRITERION_REACHED'))
        self.assertEqual(result['status'], 'awaiting_review', result)

    def test_long_brief_uses_file_beyond_windows_argument_limit(self):
        self.git_fixture()
        task = dict(id='long-brief', description=('task' * 100 + '\n') * 85,
            allowed_paths=['source file.txt', 'new file.txt'], acceptance_criteria=['done'], validation_commands=[['validator']])
        self.assertGreater(len(task['description']), 32767)
        result = self.actual_run('success', task, visible_markers=('Task instructions:',))
        self.assertEqual(result['status'], 'awaiting_review', result)

    def test_worker_ignored_output_blocks_validation(self):
        self.git_fixture()
        result = self.actual_run('worker_ignored')
        self.assertEqual(result['status'], 'failed')
        self.assertEqual(result['validation_results'], [])
        self.assertIn('src/X/obj/X.csproj.nuget.g.props', result['ignored_artifacts'])
        self.assertTrue(any('Ignored files created by worker' in error for error in result['errors']))
    def test_ignored_build_outputs_and_new_file_diff(self):
        self.git_fixture()
        result = self.actual_run('success')
        self.assertEqual(result['status'], 'awaiting_review', result)
        self.assertIn('bin/result.dll', result['ignored_artifacts'])
        self.assertEqual(result['worker_files_modified'], ['new file.txt', 'source file.txt'])
        diff = pathlib.Path(result['diff_location']).read_text()
        self.assertIn('new source', diff)
        self.assertNotIn('ignored binary', diff)

    def test_validation_source_edit_rejected_even_in_scope(self):
        self.git_fixture()
        result = self.actual_run('validation_edit')
        self.assertEqual(result['status'], 'failed')
        self.assertTrue(any('Validation modified source' in x for x in result['errors']))

    def test_review_mode_edits_rejected(self):
        self.git_fixture()
        task = dict(id='review', description='review', allowed_paths=[], acceptance_criteria=['report'], mode='review')
        result = self.actual_run('success', task)
        self.assertEqual(result['status'], 'failed')
        self.assertTrue(any('Unauthorized' in x for x in result['errors']))

    def test_valid_revise_retry(self):
        self.git_fixture()
        prior = self.root / 'prior.json'
        prior.write_text(json.dumps(dict(task_id='retry', attempt=1, supervisor_decision='revise')))
        task = dict(id='retry', description='bounded revision', allowed_paths=['source file.txt', 'new file.txt'], acceptance_criteria=['done'], attempt=2, previous_result=str(prior))
        result = self.actual_run('success', task)
        self.assertEqual(result['status'], 'awaiting_review', result)

    def test_status_and_inventory_preserve_spaced_names(self):
        self.git_fixture()
        (self.root / 'source file.txt').rename(self.root / 'renamed file.txt')
        d.git('add', '.', cwd=self.root)
        status = d.git('status', '--porcelain=v1', '-z', cwd=self.root)
        self.assertIn('renamed file.txt\x00source file.txt\x00', status)
        self.assertIn('renamed file.txt', d.inventory(self.root))

    def test_inventory_hashes_only_changed_paths_and_marks_deletion(self):
        self.git_fixture()
        with patch.object(d.hashlib, 'sha256', wraps=d.hashlib.sha256) as digest:
            self.assertEqual(d.inventory(self.root), {})
            digest.assert_not_called()
        (self.root / 'source file.txt').unlink()
        self.assertEqual(d.inventory(self.root), {'source file.txt': '<deleted>'})

    def simulated_run(self, root, name, behavior='success', validation=False):
        task = dict(id=name, description='bounded test', allowed_paths=['src'], acceptance_criteria=['a'])
        if validation:
            task['validation_commands'] = [['fake-test']]
        def fake_git(*args, cwd=None):
            if args[0] == 'worktree':
                pathlib.Path(args[4]).mkdir(parents=True)
            if args[0] == 'status':
                return '\0'.join('?? ' + p.relative_to(cwd).as_posix() for p in cwd.rglob('*') if p.is_file()) + '\0'
            return ''
        def worker(argv, cwd, timeout, env=None):
            if argv[0] == 'fake-test':
                return 1, 'failed assertion'
            if behavior == 'timeout':
                raise TimeoutError('worker timed out')
            if behavior == 'failure':
                return 2, 'failure'
            summary = next(iter([cwd / ('.qwen-summary-' + cwd.name[5:] + '.json')]))
            summary.write_text('{}' if behavior == 'invalid' else json.dumps(dict(status='completed', changes=[], tests=[], unresolved_issues=[])))
            if behavior == 'unauthorized':
                (cwd / 'outside.txt').write_text('unauthorized')
            return 0, '{}'
        with patch.object(d, 'ROOT', root), patch.object(d, 'executable', return_value='fake'), patch.object(d, 'git', side_effect=fake_git), patch.object(d, 'execute', side_effect=worker):
            return d.run_task(task, root / name)

    def test_worker_lifecycle_failures_and_preservation(self):
        root = self.root
        for behavior in ('timeout', 'failure', 'invalid', 'unauthorized'):
            result = self.simulated_run(root, behavior, behavior)
            self.assertEqual(result['status'], 'failed', behavior)
            self.assertTrue(pathlib.Path(result['worktree']).exists())
            self.assertTrue(result['errors'])

    def test_validation_failure(self):
        root = self.root
        result = self.simulated_run(root, 'validation', validation=True)
        self.assertEqual(result['status'], 'failed')
        self.assertEqual(result['validation_results'][0]['exit_code'], 1)

    def test_unique_isolation(self):
        root = self.root
        a = self.simulated_run(root, 'a')
        b = self.simulated_run(root, 'b')
        self.assertNotEqual(a['worktree'], b['worktree'])
        self.assertNotEqual(a['branch'], b['branch'])
        self.assertEqual(a['status'], 'awaiting_review')

    def test_decision_reject_and_retry_requires_rejected_predecessor(self):
        root = self.root
        result = self.simulated_run(root, 'retry')
        path = root / 'retry/result.json'
        with patch.object(d.sys, 'argv', ['delegate', 'decision', '--result', str(path), '--decision', 'reject']):
            self.assertEqual(d.main(), 0)
        self.assertEqual(json.loads(path.read_text())['supervisor_decision'], 'reject')
        task = dict(id='retry', description='fix', allowed_paths=['src'], acceptance_criteria=['a'], attempt=3, previous_result=str(path))
        with patch.object(d, 'executable', return_value='fake'), self.assertRaisesRegex(ValueError, 'Retry'):
            d.run_task(task, root / 'attempt3')

    def test_uuid_branches_are_concurrent_unique(self):
        root = self.root
        d.git('init', cwd=root)
        (root / 'original.txt').write_text('supervisor state')
        d.git('add', 'original.txt', cwd=root)
        d.git('-c', 'user.name=Qwen Test', '-c', 'user.email=qwen-test@example.invalid', 'commit', '-m', 'test baseline', cwd=root)
        def worker(argv, cwd, timeout, env=None):
            summary = cwd / ('.qwen-summary-' + cwd.name[5:] + '.json')
            summary.write_text(json.dumps(dict(status='completed', changes=[], tests=[], unresolved_issues=[])))
            (cwd / 'authorized.txt').write_text(cwd.name)
            return 0, '{}'
        def run(index):
            task = dict(id='task' + str(index), description='isolated', allowed_paths=['authorized.txt'], acceptance_criteria=['a'])
            return d.run_task(task, root / ('output' + str(index)))
        with patch.object(d, 'ROOT', root), patch.object(d, 'executable', return_value='fake'), patch.object(d, 'execute', side_effect=worker):
            with ThreadPoolExecutor(max_workers=2) as pool:
                results = list(pool.map(run, range(2)))
        self.assertTrue(all(r['status'] == 'awaiting_review' for r in results), results)
        self.assertNotEqual(results[0]['branch'], results[1]['branch'])
        for result in results:
            self.assertEqual((pathlib.Path(result['worktree']) / 'original.txt').read_text(), 'supervisor state')
        self.assertFalse((root / 'authorized.txt').exists())
        self.assertEqual((root / 'original.txt').read_text(), 'supervisor state')

    def test_cleanup_only_inventories(self):
        root = d.ROOT / '.claude' / 'worktrees' / ('qwen-contract-' + d.uuid.uuid4().hex[:12])
        root.mkdir(parents=True)
        (root / 'ignored-artifact').write_text('retained')
        report = root / 'result.json'
        report.write_text(json.dumps({'worktree': str(root)}))
        with patch.object(d.sys, 'argv', ['delegate', 'cleanup-inventory', '--result', str(report)]), patch('sys.stdout', new=io.StringIO()):
            self.assertEqual(d.main(), 0)
        self.assertTrue((root / 'ignored-artifact').exists())


if __name__ == '__main__':
    unittest.main()
