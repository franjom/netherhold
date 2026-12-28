/** Keep Concord's native OpenCode receiver alive while a worker awaits guidance. */
import { spawn, spawnSync } from 'node:child_process';
import { randomBytes } from 'node:crypto';
import { existsSync, writeFileSync } from 'node:fs';
import { join } from 'node:path';
import { createInterface } from 'node:readline';
import { pathToFileURL } from 'node:url';
import { setTimeout as delay } from 'node:timers/promises';

export function argumentsOf(argv) {
  const options = {};
  for (let index = 0; index < argv.length; index += 2) {
    if (!argv[index].startsWith('--') || argv[index + 1] === undefined) throw new Error('Invalid receiver arguments');
    options[argv[index].slice(2)] = argv[index + 1];
  }
  for (const key of ['binary', 'package', 'directory', 'output', 'summary', 'model', 'file']) {
    if (!options[key]) throw new Error(`Missing receiver argument: ${key}`);
  }
  return options;
}

export function localServerUrl(line) {
  const match = line.match(/http:\/\/127\.0\.0\.1:(\d+)/u);
  return match && Number(match[1]) > 0 ? match[0] : undefined;
}

function stop(child) {
  if (!child || child.exitCode !== null) return;
  if (process.platform === 'win32') {
    spawnSync('taskkill', ['/PID', String(child.pid), '/T', '/F'], { windowsHide: true, stdio: 'ignore' });
  } else child.kill('SIGTERM');
}

export function privateServerAuthentication(environment) {
  const password = randomBytes(32).toString('base64url');
  environment.OPENCODE_PASSWORD = password;
  environment.OPENCODE_SERVER_PASSWORD = password;
  return password;
}

export async function run(options) {
  // This child owns a private, authenticated loopback server, never the owner's service.
  privateServerAuthentication(process.env);
  const server = spawn(options.binary, ['serve', '--hostname', '127.0.0.1', '--port', '0'],
    { cwd: options.directory, windowsHide: true, stdio: ['ignore', 'pipe', 'pipe'] });
  let diagnostics = '';
  const redact = text => [process.env.QWEN_API_KEY, process.env.OPENCODE_PASSWORD, process.env.OPENCODE_SERVER_PASSWORD]
    .filter(Boolean).reduce((result, secret) => result.split(secret).join('[REDACTED]'), text);
  server.stderr.on('data', data => {
    diagnostics = (diagnostics + redact(data.toString())).slice(-4000);
  });
  let host;
  let worker;
  try {
    const url = await new Promise((resolve, reject) => {
      const timer = setTimeout(() => reject(new Error('OpenCode server startup timed out')), 30000);
      const lines = createInterface({ input: server.stdout });
      server.once('error', error => { clearTimeout(timer); reject(error); });
      server.once('exit', code => { clearTimeout(timer); reject(new Error(`OpenCode server startup exit: ${code}; ${diagnostics}`)); });
      lines.on('line', line => {
        const address = localServerUrl(line);
        if (address) { clearTimeout(timer); resolve(address); }
      });
    });
    const load = path => import(pathToFileURL(join(options.package, 'dist', path)));
    const [{ newOpencodeSessionId, prepareSession, startOpencodeHost }, { openCodeApiRunner }, { agentIdForSession }] =
      await Promise.all([load('cli/commands/opencode-adapter.js'), load('relay/opencode-api.js'), load('domain/identity.js')]);
    const sessionId = newOpencodeSessionId();
    const agentId = agentIdForSession('opencode', sessionId);
    const request = openCodeApiRunner(options.binary, url);
    await prepareSession(request, sessionId, agentId, options.directory);
    host = await startOpencodeHost(agentId, sessionId, request, options.directory);
    writeFileSync(join(options.output, 'concord-session.json'), JSON.stringify({
      agent_id: agentId, session_id: sessionId, server_url: url, receiver: 'native-concord-opencode2',
    }, null, 2));
    worker = spawn(options.binary, ['run', '--server', url, '--session', sessionId, '--format', 'json',
      '--model', options.model, 'Execute the attached supervisor task.', '--file', options.file],
      { cwd: options.directory, windowsHide: true, stdio: ['ignore', 'pipe', 'pipe'] });
    worker.stdout.pipe(process.stdout, { end: false });
    worker.stderr.pipe(process.stderr, { end: false });
    const code = await new Promise((resolve, reject) => {
      worker.once('error', reject);
      worker.once('exit', resolve);
    });
    if (code !== 0) return code ?? 1;
    // Asking a question ends a turn. Native Concord can wake this same session
    // with the answer; the Python adapter owns the overall timeout.
    while (!existsSync(options.summary)) {
      if (server.exitCode !== null) throw new Error('OpenCode server exited while awaiting guidance');
      await delay(250);
    }
    const active = async () => JSON.parse(await request('GET', '/api/session/active')).data[sessionId];
    while (await active()) await delay(250);
    return 0;
  } finally {
    try { await host?.stop(); }
    finally { stop(worker); stop(server); }
  }
}

if (process.argv[1] && import.meta.url === pathToFileURL(process.argv[1]).href) {
  run(argumentsOf(process.argv.slice(2))).then(code => { process.exitCode = code; })
    .catch(error => { console.error(error.message); process.exitCode = 1; });
}
