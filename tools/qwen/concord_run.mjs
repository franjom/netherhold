/** Keep Concord's native OpenCode receiver alive while a worker awaits guidance. */
import { spawn, spawnSync } from 'node:child_process';
import { randomBytes } from 'node:crypto';
import { existsSync, readFileSync, renameSync, unlinkSync, writeFileSync } from 'node:fs';
import { join } from 'node:path';
import { createInterface } from 'node:readline';
import { pathToFileURL } from 'node:url';
import { setTimeout as delay } from 'node:timers/promises';
import { startStreamProgress } from './stream_progress.mjs';

const DEFAULT_MCP_PHASE_TIMEOUT_MS = 60000;
const MCP_READY_POLL_MS = 500;

export async function waitForMcpServers(request, directory, configuration,
  { now = Date.now, pause = delay } = {}) {
  const servers = Object.entries(configuration.mcp?.servers || {})
    .filter(([, server]) => !server.disabled);
  if (!servers.length) return [];
  const budget = Math.max(...servers.map(([, server]) =>
    (server.timeout?.startup ?? DEFAULT_MCP_PHASE_TIMEOUT_MS)
    + (server.timeout?.catalog ?? DEFAULT_MCP_PHASE_TIMEOUT_MS)));
  const deadline = now() + budget;
  const query = new URLSearchParams({ 'location[directory]': directory });
  while (true) {
    let rows;
    try { rows = JSON.parse(await request('GET', `/api/mcp?${query}`)).data; }
    catch { throw new Error('Cannot read MCP server readiness metadata'); }
    if (!Array.isArray(rows)) throw new Error('Invalid MCP server readiness metadata');
    const states = new Map(rows.map(row => [row.name, row.status?.status]));
    for (const [name] of servers) {
      if (['failed', 'needs_auth', 'disabled'].includes(states.get(name))) {
        throw new Error(`Configured MCP server is unavailable: ${name}`);
      }
    }
    if (servers.every(([name]) => states.get(name) === 'connected')) return servers.map(([name]) => name);
    if (now() >= deadline) throw new Error('Configured MCP servers did not become ready');
    await pause(MCP_READY_POLL_MS);
  }
}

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

export function redactSecrets(text) {
  return [process.env.QWEN_API_KEY, process.env.OPENCODE_PASSWORD, process.env.OPENCODE_SERVER_PASSWORD]
    .filter(Boolean).flatMap(secret => [secret, JSON.stringify(secret).slice(1, -1)])
    .reduce((result, secret) => result.split(secret).join('[REDACTED]'), text);
}

export async function run(options) {
  // This child owns a private, authenticated loopback server, never the owner's service.
  const password = privateServerAuthentication(process.env);
  const server = spawn(options.binary, ['serve', '--hostname', '127.0.0.1', '--port', '0'],
    { cwd: options.directory, windowsHide: true, stdio: ['ignore', 'pipe', 'pipe'] });
  let diagnostics = '';
  const redact = redactSecrets;
  server.stderr.on('data', data => {
    diagnostics = (diagnostics + redact(data.toString())).slice(-4000);
  });
  let host;
  let worker;
  let progress;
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
    const sessionId = options.session || newOpencodeSessionId();
    const agentId = agentIdForSession('opencode', sessionId);
    const request = openCodeApiRunner(options.binary, url);
    let configuration;
    try { configuration = JSON.parse(process.env.OPENCODE_CONFIG_CONTENT || '{}'); }
    catch { throw new Error('Invalid private OpenCode configuration'); }
    const readyServers = await waitForMcpServers(request, options.directory, configuration);
    writeFileSync(join(options.output, 'mcp-ready.json'), JSON.stringify({
      servers: readyServers, observed_at: Date.now(),
    }));
    if (!options.session) await prepareSession(request, sessionId, agentId, options.directory);
    host = await startOpencodeHost(agentId, sessionId, request, options.directory);
    writeFileSync(join(options.output, 'concord-session.json'), JSON.stringify({
      agent_id: agentId, session_id: sessionId, server_url: url, receiver: 'native-concord-opencode2',
    }, null, 2));
    if (options.control) progress = startStreamProgress({ url, password,
      username: process.env.OPENCODE_USERNAME || 'opencode', sessionId, control: options.control });
    const active = async () => JSON.parse(await request('GET', '/api/session/active')).data[sessionId];
    const warning = options.control && join(options.control, 'warning.txt');
    const tick = async () => {
      if (server.exitCode !== null) throw new Error('OpenCode server exited while awaiting guidance');
      if (progress?.error) throw progress.error;
      if (warning && existsSync(warning)) {
        const text = readFileSync(warning, 'utf8');
        unlinkSync(warning);
        await request('POST', `/api/session/${encodeURIComponent(sessionId)}/prompt`,
          JSON.stringify({ text, delivery: await active() ? 'steer' : 'queue' }));
      }
      await delay(250);
    };
    let file = options.file;
    for (let cycle = Number(options['cycle-start'] || 1); cycle <= 3; cycle += 1) {
      worker = spawn(options.binary, ['run', '--server', url, '--session', sessionId, '--format', 'json',
        '--model', options.model, 'Execute the attached supervisor task.', '--file', file],
        { cwd: options.directory, windowsHide: true, stdio: ['ignore', 'pipe', 'pipe'] });
      let spawnError;
      worker.once('error', error => { spawnError = error; });
      // Redact complete lines, including credentials split across stream chunks.
      for (const stream of [worker.stdout, worker.stderr]) {
        createInterface({ input: stream }).on('line', line => process.stdout.write(redact(line) + '\n'));
      }
      while (worker.exitCode === null && !spawnError) await tick();
      if (spawnError) throw spawnError;
      if (worker.exitCode !== 0) return worker.exitCode ?? 1;
      // A question can end a turn; Concord resumes the same session with its answer.
      while (!existsSync(options.summary)) await tick();
      while (await active()) await tick();
      if (!options.control) return 0;
      const ready = join(options.control, 'ready.json');
      writeFileSync(`${ready}.tmp`, JSON.stringify({ cycle }));
      renameSync(`${ready}.tmp`, ready);
      const responseFile = join(options.control, 'response.json');
      while (!existsSync(responseFile)) await tick();
      const response = JSON.parse(readFileSync(responseFile, 'utf8'));
      if (response.cycle !== cycle) throw new Error('Validation cycle mismatch');
      unlinkSync(responseFile);
      if (response.action === 'finish') return 0;
      if (response.action !== 'revise' || cycle === 3) return 3;
      // The Python runner saved the report before requesting this revision.
      unlinkSync(options.summary);
      file = join(options.control, `feedback-${cycle}.txt`);
      writeFileSync(file, `${response.feedback}\nReopen your existing Concord child before edits. Write the same structured report when ready.\n`);
    }
    return 3;
  } finally {
    progress?.stop();
    await progress?.done;
    try { await host?.stop(); }
    finally { stop(worker); stop(server); }
  }
}

if (process.argv[1] && import.meta.url === pathToFileURL(process.argv[1]).href) {
  run(argumentsOf(process.argv.slice(2))).then(code => { process.exitCode = code; })
    .catch(error => { console.error(redactSecrets(error.message)); process.exitCode = 1; });
}
