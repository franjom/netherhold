"""Compiler-only preparation requested by the supervisor, never by worker argv."""
import hashlib
import json
from pathlib import Path, PurePosixPath
import re
import time
import uuid


MAX_ATTEMPTS = 2
REQUEST = 'compiler-preflight-request.json'
RESPONSE = 'compiler-preflight-response.json'


def build_command(task):
    project = task.get('compiler_preflight_project')
    if project is None:
        return None
    if not isinstance(project, str) or any(c in project for c in '\\:\r\n'):
        raise ValueError('Compiler preflight requires one literal test project')
    parts = PurePosixPath(project).parts
    if (len(parts) != 3 or parts[0] != 'tests' or not parts[1].endswith('.Tests')
            or parts[2] != parts[1] + '.csproj' or '/'.join(parts) != project
            or task.get('mode', 'edit') != 'edit'):
        raise ValueError('Compiler preflight requires one literal tests/<name>.Tests/<name>.Tests.csproj')
    prefix = '/'.join(parts[:2])
    if not any(scope == prefix or scope.startswith(prefix + '/') or prefix.startswith(scope + '/')
               for scope in task.get('allowed_paths', [])):
        raise ValueError('Compiler project must own an allowed test path')
    return ['dotnet', 'build', '-c', 'Release', project]


def error_lines(log, worktree, owned):
    """Return bounded compiler errors in edited, allowed C# files only."""
    root = Path(worktree).resolve()
    result = []
    for line in log.splitlines():
        match = re.match(r'^\s*(.+?\.cs)\((\d+),(\d+)\)\s*:\s*error\s+([A-Z]+\d+)\s*:\s*(.*)', line)
        if not match:
            continue
        path, row, column, code, message = match.groups()
        candidate = Path(path.replace('\\', '/'))
        if not candidate.is_absolute():
            candidate = root / candidate
        try:
            relative = candidate.resolve().relative_to(root).as_posix()
        except ValueError:
            continue
        if relative not in owned:
            continue
        message = re.sub(r'\s+\[[^\]]+\.csproj\]\s*$', '', message)
        value = f'{relative}({row},{column}): error {code}: {message}'
        value = value.encode('utf-8')[:400].decode('utf-8', errors='ignore')
        if value not in result:
            result.append(value)
        if len(result) == 10:
            break
    return result


def request(api, output):
    """Publish a fixed-action request to the existing trusted controller."""
    output = Path(output).resolve()
    task = json.loads((output / 'task.json').read_text(encoding='utf-8'))
    if build_command(task) is None:
        raise ValueError('Compiler preflight is not enabled for this task')
    state = json.loads((output / 'workflow-state.json').read_text(encoding='utf-8'))
    task_hash = hashlib.sha256(json.dumps(task, sort_keys=True).encode()).hexdigest()
    if state['task_sha256'] != task_hash:
        raise ValueError('Compiler preflight task identity mismatch')
    if state['cycles_started'] != 0:
        raise ValueError('Compiler preflight is refused after trusted validation starts')
    if len(state.get('compiler_preflights', [])) >= MAX_ATTEMPTS:
        raise ValueError('Two compiler preflights exhausted')
    control = Path(state['control']).resolve()
    if control.parent != output or not control.name.startswith('workflow-'):
        raise ValueError('Compiler preflight control directory is outside this runtime')
    if (control / 'metrics.json').exists():
        raise ValueError('Compiler preflight requires an active controller')
    result_path = output / 'result.json'
    if result_path.exists():
        result = json.loads(result_path.read_text(encoding='utf-8'))
        if result.get('supervisor_decision') in ('accept', 'reject'):
            raise ValueError('A terminal supervisor decision cannot request a preflight')
    lock = control / 'compiler-preflight.lock'
    try:
        with lock.open('x', encoding='utf-8'):
            pass
    except FileExistsError as error:
        raise ValueError('Another compiler preflight request is pending') from error
    try:
        if (control / REQUEST).exists():
            raise ValueError('Another compiler preflight request is pending')
        request_id = uuid.uuid4().hex
        api['save'](control / REQUEST, {'request_id': request_id, 'task_sha256': task_hash})
        deadline = time.monotonic() + task.get('timeout_seconds', 300)
        while time.monotonic() < deadline:
            response_path = control / RESPONSE
            if response_path.exists():
                response = json.loads(response_path.read_text(encoding='utf-8'))
                if response.get('request_id') == request_id:
                    return response
            if (control / 'metrics.json').exists():
                raise ValueError('Controller ended before answering the compiler preflight')
            time.sleep(0.05)
        raise ValueError('Timed out waiting for the compiler preflight')
    finally:
        lock.unlink()
