"""Trusted validation and metadata-only monitoring for one persistent worker."""
import hashlib
from contextlib import closing
import json
import math
import os
from pathlib import Path
import re
import signal
import sqlite3
import subprocess
import time


def digest(path):
    return hashlib.sha256(Path(path).read_bytes()).hexdigest()


def snapshot(api, worktree, summary):
    return {p: h for p, h in api['inventory'](worktree).items() if p != summary.name}


def ignored_snapshot(api, worktree):
    return {p: digest(worktree / p) for p in api['ignored_files'](worktree)}


def input_manifest(api, worktree, summary, scopes=None):
    """Default to all repository files; narrower read sets require supervisor review."""
    names = api['git']('ls-files', '-z', '--cached', '--others', '--exclude-standard', cwd=worktree).split('\0')
    names = sorted({p for p in names if p and p != summary.name
                    and (not scopes or api['in_scope'](p, scopes))})
    present, values = [], {}
    for name in names:
        path = worktree / name
        if '\n' in name or '\r' in name or path.is_symlink():
            raise ValueError('Unsafe validation input path: ' + name)
        if not path.exists():
            values[name] = '<deleted>'
        elif not path.is_file():
            raise ValueError('Validation input is not a regular file: ' + name)
        else:
            present.append(name)
    if present:
        result = subprocess.run(['git', 'hash-object', '--stdin-paths'], cwd=worktree,
                                input=('\n'.join(present) + '\n').encode(), capture_output=True)
        if result.returncode:
            raise ValueError('Unable to hash validation inputs')
        hashes = result.stdout.decode().splitlines()
        if len(hashes) != len(present):
            raise ValueError('Incomplete validation input manifest')
        values.update({name: {'git_blob': blob, 'raw_sha256': digest(worktree / name)}
                       for name, blob in zip(present, hashes)})
    return values


def measurements(log):
    summaries = [dict(zip(('failed', 'passed', 'skipped', 'total'), map(int, m))) for m in
                 re.findall(r'Failed:\s*(\d+), Passed:\s*(\d+), Skipped:\s*(\d+), Total:\s*(\d+)', log)]
    if not summaries:
        matches = re.findall(r'Ran (\d+) tests?', log)
        summaries = [{'total': int(n)} for n in matches]
    return {'test_summaries': summaries,
            'failed_test_names': re.findall(r'^\s*Failed (\S+)', log, re.MULTILINE)}


def compact_feedback(command, log):
    lines = log.splitlines()
    start = next((i for i, line in enumerate(lines)
                  if re.search(r'error|failed|exception|traceback', line, re.IGNORECASE)), 0)
    selected = ['Command: ' + ' '.join(command), *lines[start:start + 30]]
    return '\n'.join(line.encode('utf-8')[:1500].decode('utf-8', errors='ignore') for line in selected)


def validate_cycle(api, task, worktree, summary, output, cycle, allowed_ignored, checkpoint=None,
                   submitted_report=None, required_inputs=None):
    raw_report = summary.read_bytes() if submitted_report is None else submitted_report
    report = api['validate_summary'](json.loads(raw_report.decode('utf-8')))
    folder = output / ('cycle-' + str(cycle))
    folder.mkdir(exist_ok=False)
    if api['redact'](raw_report.decode('utf-8')) != raw_report.decode('utf-8'):
        raise ValueError('Worker report contains a configured credential')
    (folder / 'worker-report.json').write_bytes(raw_report)
    if digest(folder / 'worker-report.json') != digest(summary):
        raise ValueError('Worker report preservation failed')
    before = snapshot(api, worktree, summary)
    unauthorized = [p for p in before if task.get('mode', 'edit') == 'review'
                    or not api['in_scope'](p, task['allowed_paths'])]
    if unauthorized:
        raise ValueError('Unauthorized modifications: ' + ', '.join(unauthorized))
    if ignored_snapshot(api, worktree) != allowed_ignored:
        raise ValueError('Worker changed ignored validation artifacts')
    receipt = {'cycle': cycle, 'worker_status': report['status'],
               'summary_name': summary.name,
               'tested_head': api['git']('rev-parse', 'HEAD', cwd=worktree).strip(),
               'tested_tree': api['git']('rev-parse', 'HEAD^{tree}', cwd=worktree).strip(),
               'dirty_diff_sha256': hashlib.sha256(api['git']('diff', '--binary', 'HEAD', cwd=worktree).encode()).hexdigest(),
               'input_scopes': task.get('validation_inputs'),
               'input_coverage': 'supervisor-declared' if task.get('validation_inputs') else 'all-repository-files',
               'external_inputs_attested': False, 'commands': [], 'passed': False}
    receipt['input_blobs'] = input_manifest(api, worktree, summary, task.get('validation_inputs'))
    if required_inputs is not None and input_manifest(api, worktree, summary) != required_inputs:
        raise ValueError('Compiled inputs changed before validation')
    feedback = []
    if report['status'] == 'completed':
        for index, command in enumerate(task.get('validation_commands', [])):
            started = time.monotonic()
            try:
                code, log = api['execute'](command, worktree, task.get('timeout_seconds', 300), api['validation_environment']())
            except TimeoutError as error:
                code, log = 124, str(error)
            log_path = folder / ('validation-' + str(index + 1) + '.log')
            log_path.write_text(api['redact'](log), encoding='utf-8')
            counts = measurements(log)
            is_test = 'test' in command or 'unittest' in command or any('pytest' in p for p in command)
            if code == 0 and is_test and not any(m.get('total', 0) > 0 for m in counts['test_summaries']):
                code = 1
                log += '\nNo executed-test count was established.'
                log_path.write_text(api['redact'](log), encoding='utf-8')
            receipt['commands'].append(dict(argv=command, exit_code=code, log_path=str(log_path),
                                            seconds=round(time.monotonic() - started, 3), **counts))
            api['save'](folder / 'receipt.json', receipt)
            if checkpoint:
                checkpoint(ignored_snapshot(api, worktree))
            if snapshot(api, worktree, summary) != before:
                raise ValueError('Validation modified source files')
            if input_manifest(api, worktree, summary, task.get('validation_inputs')) != receipt['input_blobs']:
                raise ValueError('Validation changed tested inputs')
            if code:
                feedback = [compact_feedback(command, log)]
                break
        receipt['passed'] = not feedback
    api['save'](folder / 'receipt.json', receipt)
    return receipt, '\n'.join(feedback), ignored_snapshot(api, worktree)


def require_compiler_preflight(api, task, worktree, summary, state):
    if not task.get('compiler_preflight_project'):
        return
    attempts = state.get('compiler_preflights', [])
    if not attempts or not attempts[-1].get('passed'):
        raise ValueError('Current test draft needs a passing compiler preflight before review and baseline')
    receipt = json.loads(Path(attempts[-1]['path']).read_text(encoding='utf-8'))
    if receipt['input_blobs'] != input_manifest(api, worktree, summary):
        raise ValueError('Compiler preflight is stale: the draft changed before freezing')
    return receipt['input_blobs']


def handle_compiler_preflight(api, task, worktree, summary, output, control, state,
                             checkpoint, remaining_seconds):
    module = api['compiler_preflight']
    request_path = control / module.REQUEST
    if not request_path.exists():
        return None
    response = {'request_id': None, 'status': 'refused'}
    fatal = None
    try:
        request = json.loads(request_path.read_text(encoding='utf-8'))
        if not isinstance(request, dict):
            raise ValueError('Compiler preflight request must be an object')
        request_id = request.get('request_id')
        response['request_id'] = request_id if isinstance(request_id, str) else None
        if (set(request) != {'request_id', 'task_sha256'} or not isinstance(request_id, str)
                or not re.fullmatch(r'[0-9a-f]{32}', request_id)
                or request.get('task_sha256') != state['task_sha256']):
            raise ValueError('Compiler preflight request may contain only its identity, never command arguments')
        command = module.build_command(task)
        if command is None:
            raise ValueError('Compiler preflight is not enabled for this task')
        if state['cycles_started'] != 0:
            raise ValueError('Compiler preflight is refused after trusted validation starts')
        attempts = state.setdefault('compiler_preflights', [])
        if len(attempts) >= module.MAX_ATTEMPTS:
            raise ValueError('Two compiler preflights exhausted')
        project = worktree / command[-1]
        if not project.is_file() or project.is_symlink() or not project.resolve().is_relative_to(worktree.resolve()):
            raise ValueError('Compiler project must be a regular file inside this checkout')
        before = snapshot(api, worktree, summary)
        if any(not api['in_scope'](name, task['allowed_paths']) for name in before):
            raise ValueError('Unauthorized source changes before compiler preflight')
        if any(name.lower().endswith(('.csproj', '.props', '.targets', '.sln', '.slnx', '.rsp', '.user'))
               or Path(name).name.lower() in ('global.json', 'nuget.config') for name in before):
            raise ValueError('Compiler preflight cannot execute worker-modified build configuration')
        prefix = project.parent.relative_to(worktree).as_posix() + '/'
        changed_tests = [name for name in before if name.startswith('tests/') and name.endswith('.cs')]
        if not changed_tests or any(not name.startswith(prefix) for name in changed_tests):
            raise ValueError('Compiler preflight requires a draft in exactly the configured test project')
        if ignored_snapshot(api, worktree) != state['ignored_artifact_hashes']:
            raise ValueError('Unattested ignored artifacts before compiler preflight')
        timeout = min(task.get('timeout_seconds', 300), remaining_seconds)
        if timeout <= 0:
            raise ValueError('No task time remains for compiler preflight')
        attempt = len(attempts) + 1
        folder = output / ('compiler-preflight-' + str(attempt))
        folder.mkdir(exist_ok=False)
        receipt_path = folder / 'receipt.json'
        entry = {'attempt': attempt, 'passed': False, 'status': 'running', 'path': str(receipt_path)}
        attempts.append(entry)
        api['save'](output / 'workflow-state.json', state)
        inputs = input_manifest(api, worktree, summary)
        started = time.monotonic()
        try:
            code, log = api['execute'](command, worktree, timeout, api['validation_environment']())
        except (TimeoutError, OSError) as error:
            code, log = 124, str(error)
        finally:
            checkpoint(ignored_snapshot(api, worktree))
        log = api['redact'](log)
        seconds = round(time.monotonic() - started, 3)
        (folder / 'compiler.log').write_text(log, encoding='utf-8')
        if snapshot(api, worktree, summary) != before or input_manifest(api, worktree, summary) != inputs:
            code = 1
            fatal = 'Compiler preflight changed inputs; do not edit during compilation'
        errors = module.error_lines(log, worktree, {p for p in before if p.endswith('.cs')})
        receipt = {'kind': 'compiler-only', 'attempt': attempt, 'argv': command, 'exit_code': code,
                   'seconds': seconds, 'timeout_seconds': timeout, 'input_blobs': inputs,
                   'passed': code == 0, 'compiler_errors': errors, 'external_inputs_attested': False}
        api['save'](receipt_path, receipt)
        entry.update(passed=code == 0, status='passed' if code == 0 else 'failed', seconds=seconds)
        if code and attempt == module.MAX_ATTEMPTS:
            fatal = 'Second compiler preflight failed; hand the task to the fixer'
        if fatal:
            state['compiler_preflight_terminal'] = fatal
        api['save'](output / 'workflow-state.json', state)
        response.update(status=entry['status'], attempt=attempt, compiler_errors=errors,
                        receipt=str(receipt_path), compiler_only=True, task_stopped=bool(fatal))
        if fatal:
            response['error'] = fatal
    except (ValueError, OSError) as error:
        response['error'] = api['redact'](str(error))
    api['save'](control / module.RESPONSE, response)
    request_path.unlink()
    return fatal


class Watchdog:
    def __init__(self, now):
        self.seen = {}
        self.reads = 0
        self.warned = False
        self.last_activity = now
        self.last_concrete_activity = now
        self.stream_sequence = 0
        self.fingerprint = None
        self.steps = 0
        self.tool_seconds = 0.0

    def observe(self, rows, fingerprint, now, stream_sequence=None):
        if self.fingerprint is not None and fingerprint != self.fingerprint:
            self.reads = 0
            self.warned = False
            self.last_activity = now
            self.last_concrete_activity = now
        self.fingerprint = fingerprint
        for key, name, status, updated, created, completed in rows:
            previous = self.seen.get(key)
            if previous != (status, updated):
                self.last_activity = now
            if previous is None:
                self.last_concrete_activity = now
                self.steps += 1
                if name in ('read', 'grep', 'glob', 'list') or any(part in (name or '') for part in
                    ('_search_', '_read_', '_list_', '_decompile', '_disassemble', '_inspect_work', '_gen_callgraph')):
                    self.reads += 1
            if completed and (previous is None or previous[0] != 'completed'):
                self.tool_seconds += max(0, completed - created) / 1000
            self.seen[key] = (status, updated)
        if type(stream_sequence) is int and stream_sequence > self.stream_sequence:
            self.stream_sequence = stream_sequence
            self.last_activity = now
        if now - self.last_activity >= 600:
            return 'blocked: ten minutes without model, tool or source activity'
        if now - self.last_concrete_activity >= 1800:
            return 'blocked: thirty minutes without a new tool call or source edit'
        if self.reads >= 50:
            return 'blocked: fifty read/search calls without a source/test change'
        if self.reads >= 40 and not self.warned:
            self.warned = True
            return 'warning'
        return None

def activity_sequence(control, session_id):
    """Only a current controller's routing/timing metadata can extend liveness."""
    try:
        value = json.loads((control / 'activity.json').read_text(encoding='utf-8'))
    except (OSError, ValueError):
        return None
    keys = {'schema', 'generation', 'session_id', 'sequence', 'kind', 'observed_at'}
    allowed = ('session.reasoning.delta', 'session.text.delta', 'session.tool.input.delta')
    if (not isinstance(value, dict) or set(value) != keys
            or type(value.get('schema')) is not int or value.get('schema') != 1
            or value.get('generation') != control.name
            or value.get('session_id') != session_id or value.get('kind') not in allowed
            or type(value.get('observed_at')) not in (int, float)
            or (type(value['observed_at']) is float and not math.isfinite(value['observed_at']))
            or type(value.get('sequence')) is not int or value['sequence'] <= 0):
        return None
    return value['sequence']


def tool_metadata(database, session_id):
    if not database.exists():
        return []
    # Never select text or reasoning parts; only tool identity/status/timing metadata.
    with closing(sqlite3.connect(database.as_uri() + '?mode=ro', uri=True, timeout=1)) as connection:
        try:
            rows = connection.execute("""SELECT message_id, ordinal, json_extract(data, '$.name'),
                json_extract(data, '$.state.status'), time_updated,
                json_extract(data, '$.time.created'), json_extract(data, '$.time.completed')
                FROM session_part WHERE session_id=? AND type='tool'""", (session_id,)).fetchall()
        except sqlite3.OperationalError as error:
            if 'no such table' not in str(error) and 'locked' not in str(error):
                raise
            return []
    return [(str(message) + ':' + str(ordinal), name, status, updated, created or updated, completed)
            for message, ordinal, name, status, updated, created, completed in rows]


def terminate(process):
    if process.poll() is not None:
        return
    if os.name == 'nt':
        subprocess.run(['taskkill', '/PID', str(process.pid), '/T', '/F'], capture_output=True)
    else:
        os.killpg(process.pid, signal.SIGTERM)
    try:
        process.wait(timeout=10)
    except subprocess.TimeoutExpired:
        if os.name != 'nt':
            os.killpg(process.pid, signal.SIGKILL)
        process.wait()


def wait_for_consumption(path, process, clock):
    started = clock()
    while path.exists() and process.poll() is None:
        if clock() - started >= 600:
            return False
        time.sleep(.25)
    return True


def execute_connected(api, task, worktree, summary, output, env, argv, resumed=False, cycle_start=1,
                      prior_ignored=None, clock=time.monotonic):
    state_path = output / 'workflow-state.json'
    task_digest = hashlib.sha256(json.dumps(task, sort_keys=True).encode()).hexdigest()
    if state_path.exists():
        state = json.loads(state_path.read_text())
        if state['task_sha256'] != task_digest or state['worktree'] != str(worktree):
            raise ValueError('Workflow ledger identity mismatch')
    else:
        state = {'task_sha256': task_digest, 'worktree': str(worktree), 'cycles_started': 0,
                 'receipts': [], 'ignored_artifact_hashes': prior_ignored or {}}
    if state.get('compiler_preflight_terminal'):
        raise ValueError(state['compiler_preflight_terminal'])
    cycle_start = max(cycle_start, state['cycles_started'] + 1)
    if not 1 <= cycle_start <= 3:
        raise ValueError('Three validation cycles exhausted; supervisor must rescope the task')
    control = output / ('workflow-' + str(time.time_ns()))
    control.mkdir()
    argv = [*argv, '--control', str(control), '--cycle-start', str(cycle_start)]
    log_path = control / 'worker.jsonl'
    state['control'] = str(control)
    api['save'](state_path, state)
    guard = Watchdog(clock())
    if resumed and '--session' in argv:
        old_session = argv[argv.index('--session') + 1]
        old_rows = tool_metadata(output / 'data/opencode/opencode.db', old_session)
        guard.seen = {row[0]: (row[2], row[3]) for row in old_rows}
    started = clock()
    allowed_ignored = state['ignored_artifact_hashes']
    if ignored_snapshot(api, worktree) != allowed_ignored:
        raise ValueError('Unattested ignored artifacts before worker startup')
    total_steps, total_tool_seconds = 0, 0.0
    def checkpoint(ignored):
        nonlocal allowed_ignored
        allowed_ignored = ignored
        state['ignored_artifact_hashes'] = ignored
        api['save'](state_path, state)

    def block(reason):
        state['blocked_reason'] = reason
        api['save'](state_path, state)
        api['save'](control / 'blocked.json', {'reason': reason, 'source': 'supervisor-watchdog'})
        terminate(process)
        print('QWEN_WATCHDOG', reason, flush=True)
    kwargs = {'creationflags': subprocess.CREATE_NEW_PROCESS_GROUP} if os.name == 'nt' else {'start_new_session': True}
    with log_path.open('wb') as log:
        process = subprocess.Popen(argv, cwd=worktree, env=env, stdout=log, stderr=subprocess.STDOUT, **kwargs)
        try:
            while process.poll() is None:
                if (control / api['compiler_preflight'].REQUEST).exists():
                    now = clock()
                    remaining = min(600 - (now - guard.last_activity),
                                    1800 - (now - guard.last_concrete_activity))
                    fatal = handle_compiler_preflight(api, task, worktree, summary, output, control,
                                                     state, checkpoint, remaining)
                    if fatal:
                        block(fatal)
                        break
                ready = control / 'ready.json'
                if ready.exists():
                    cycle = json.loads(ready.read_text())['cycle']
                    if cycle != state['cycles_started'] + 1 or cycle > 3:
                        raise ValueError('Untrusted validation cycle number')
                    submitted = summary.read_bytes()
                    report = api['validate_summary'](json.loads(submitted.decode('utf-8')))
                    required_inputs = None
                    if cycle == 1 and report['status'] == 'completed':
                        required_inputs = require_compiler_preflight(api, task, worktree, summary, state)
                    state['cycles_started'] = cycle
                    state.setdefault('cycle_receipt_paths', {})[str(cycle)] = str(control / ('cycle-' + str(cycle)) / 'receipt.json')
                    api['save'](state_path, state)
                    receipt, feedback, allowed_ignored = validate_cycle(api, task, worktree, summary, output=control,
                        cycle=cycle, allowed_ignored=allowed_ignored, checkpoint=checkpoint,
                        submitted_report=submitted, required_inputs=required_inputs)
                    state['receipts'].append({'cycle': cycle, 'passed': receipt['passed'], 'commands': receipt['commands'],
                                              'path': str(control / ('cycle-' + str(cycle)) / 'receipt.json')})
                    checkpoint(allowed_ignored)
                    if receipt['passed']:
                        action = 'finish'
                    elif receipt['worker_status'] != 'completed' or cycle >= 3:
                        action = 'blocked'
                    else:
                        action = 'revise'
                    total_steps += guard.steps
                    total_tool_seconds += guard.tool_seconds
                    guard = Watchdog(clock())
                    session = json.loads((output / 'concord-session.json').read_text())
                    previous_rows = tool_metadata(output / 'data/opencode/opencode.db', session['session_id'])
                    guard.seen = {row[0]: (row[2], row[3]) for row in previous_rows}
                    guard.stream_sequence = activity_sequence(control, session['session_id']) or 0
                    api['save'](control / 'response.json', {'cycle': cycle, 'action': action,
                        'feedback': api['redact']('Fix only the approved task using this validator feedback. No new research.\n' + feedback)})
                    ready.unlink()
                    print('QWEN_VALIDATION', cycle, action, flush=True)
                    # The controller consumes the response before beginning another worker turn.
                    if not wait_for_consumption(control / 'response.json', process, clock):
                        block('blocked: controller did not consume validator feedback for ten minutes')
                        break
                    continue
                session_file = output / 'concord-session.json'
                rows = []
                stream_sequence = None
                if session_file.exists():
                    session = json.loads(session_file.read_text())
                    rows = tool_metadata(output / 'data/opencode/opencode.db', session['session_id'])
                    stream_sequence = activity_sequence(control, session['session_id'])
                values = snapshot(api, worktree, summary)
                # This also runs before session registration; API startup cannot bypass inactivity checks.
                fingerprint = {p: h for p, h in values.items() if p.startswith(('src/', 'tests/', 'godot/', 'tools/'))}
                event = guard.observe(rows, fingerprint, clock(), stream_sequence)
                if event == 'warning':
                    (control / 'warning.txt').write_text('Forty read/search calls without a source/test edit. Edit now or name a concrete blocker; ten more calls will block this phase.', encoding='utf-8')
                    print('QWEN_WATCHDOG warning', flush=True)
                elif event:
                    block(event)
                    break
                time.sleep(2)
        finally:
            terminate(process)
            api['save'](state_path, state)
            api['save'](control / 'metrics.json', {'seconds': round(clock() - started, 3),
                'validation_cycles': state['cycles_started'], 'steps': total_steps + guard.steps,
                'tool_seconds': round(total_tool_seconds + guard.tool_seconds, 3),
                'token_usage': None, 'token_usage_note': 'Not established by this metadata schema; no private text inspected.'})
    blocked = (control / 'blocked.json').exists() or not state['receipts'] or not state['receipts'][-1]['passed']
    return {'exit_code': 3 if blocked else process.returncode, 'log_path': str(log_path),
            'receipts': state['receipts'], 'cycles_started': state['cycles_started'],
            'compiler_preflights': state.get('compiler_preflights', []),
            'control': str(control), 'ignored_artifact_hashes': allowed_ignored}


def carry_receipt(api, receipt, worktree, review_head):
    """Keep the original execution identity; attest a new head without claiming a rerun."""
    if not receipt.get('passed'):
        raise ValueError('Cannot carry unsuccessful validation')
    if api['git']('rev-parse', 'HEAD', cwd=worktree).strip() != review_head:
        raise ValueError('Carry must inspect the checked-out review head')
    summary = Path(receipt.get('summary_name', '.no-worker-report'))
    if snapshot(api, worktree, summary):
        raise ValueError('Carry requires a clean source tree')
    expected = receipt['input_blobs']
    actual = input_manifest(api, worktree, summary, receipt.get('input_scopes'))
    for path, value in expected.items():
        if value == '<deleted>' and path not in actual and not (worktree / path).exists():
            actual[path] = value
    if actual != expected:
        raise ValueError('Tested input mismatch; rerun the affected validation')
    api['git']('merge-base', '--is-ancestor', receipt['tested_head'], review_head, cwd=worktree)
    baseline = api['git']('diff', '--name-only', receipt['tested_head'], review_head, cwd=worktree).splitlines()
    # Input equality proves committed tested patches; differences outside the declared
    # read set may only be documentation. The reviewer must approve that read set.
    unproved = [p for p in baseline if p not in expected and not p.startswith('docs/')]
    if unproved:
        raise ValueError('Unproved intervening changes: ' + ', '.join(unproved))
    return {'review_head': review_head, 'review_tree': api['git']('rev-parse', 'HEAD^{tree}', cwd=worktree).strip(),
            'original_receipt_sha256': hashlib.sha256(json.dumps(receipt, sort_keys=True).encode()).hexdigest(),
            'original_tested_head': receipt['tested_head'], 'original_tested_tree': receipt['tested_tree'],
            'original_dirty_diff_sha256': receipt['dirty_diff_sha256'],
            'input_blobs_match': True, 'requires_reviewed_input_scope': True,
            'external_inputs_attested': receipt.get('external_inputs_attested', False),
            'claim': 'Mechanical repository-input carry, not a new test execution or external-input attestation'}
