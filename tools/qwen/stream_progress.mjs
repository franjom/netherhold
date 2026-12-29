/** Observe session activity without retaining or exposing event payloads. */
import { renameSync, writeFileSync } from 'node:fs';
import { basename, join } from 'node:path';
import { setTimeout as delay } from 'node:timers/promises';

const ACTIVITY_TYPES = new Set([
  'session.reasoning.delta', 'session.text.delta', 'session.tool.input.delta',
]);
const WRITE_INTERVAL_MS = 250;
const RECONNECT_DELAY_MS = 1000;
const MAX_FRAME_CHARACTERS = 512 * 1024;

export class ProgressRecorder {
  constructor(control, sessionId, now = Date.now) {
    this.control = control;
    this.sessionId = sessionId;
    this.now = now;
    this.sequence = 0;
    this.lastWrite = -Infinity;
  }

  accept(event) {
    if (!ACTIVITY_TYPES.has(event?.type) || event?.data?.sessionID !== this.sessionId) return false;
    if (typeof event.id !== 'string' || !event.id.startsWith('evt_')
      || typeof event.created !== 'number' || !Number.isFinite(event.created) || event.created <= 0
      || typeof event.data.assistantMessageID !== 'string'
      || !event.data.assistantMessageID.startsWith('msg_')) return false;
    if (event.type === 'session.tool.input.delta') {
      if (typeof event.data.id !== 'string' || !event.data.id) return false;
    } else if (!Number.isInteger(event.data.ordinal) || event.data.ordinal < 0) return false;
    const now = this.now();
    this.sequence += 1;
    if (now - this.lastWrite < WRITE_INTERVAL_MS) return true;
    // Do not access delta, text, tool input, or any other event payload field.
    const metadata = { schema: 1, generation: basename(this.control), session_id: this.sessionId,
      sequence: this.sequence, kind: event.type, observed_at: now };
    const path = join(this.control, 'activity.json');
    try {
      writeFileSync(`${path}.tmp`, JSON.stringify(metadata));
      renameSync(`${path}.tmp`, path);
      this.lastWrite = now;
    } catch (error) {
      // A Windows reader can briefly prevent replacement; the next delta retries.
      if (!['EACCES', 'EPERM', 'EBUSY'].includes(error.code)) {
        const failure = new Error('Cannot persist OpenCode activity metadata');
        failure.code = 'QWEN_PROGRESS_IO';
        throw failure;
      }
    }
    return true;
  }
}

export class EventFrames {
  constructor(accept) {
    this.accept = accept;
    this.buffer = '';
  }

  feed(text) {
    this.buffer += text;
    let boundary;
    while ((boundary = /\r?\n\r?\n/u.exec(this.buffer))) {
      const frame = this.buffer.slice(0, boundary.index);
      this.buffer = this.buffer.slice(boundary.index + boundary[0].length);
      if (frame.length > MAX_FRAME_CHARACTERS) continue;
      const data = frame.split(/\r?\n/u).filter(line => line.startsWith('data:'))
        .map(line => line.slice(5).replace(/^ /u, '')).join('\n');
      if (!data) continue;
      let event;
      try { event = JSON.parse(data); }
      catch { continue; } // Never include a malformed frame in diagnostics.
      this.accept(event);
    }
    if (this.buffer.length > MAX_FRAME_CHARACTERS) this.buffer = '';
  }
}

export function startStreamProgress({ url, password, username = 'opencode', sessionId, control }) {
  const abort = new AbortController();
  const recorder = new ProgressRecorder(control, sessionId);
  let fatalError;
  const done = (async () => {
    while (!abort.signal.aborted) {
      try {
        const response = await fetch(new URL('/api/event', url), {
          headers: { Authorization: `Basic ${Buffer.from(`${username}:${password}`).toString('base64')}`,
            Accept: 'text/event-stream' },
          redirect: 'error', signal: abort.signal,
        });
        if (response.status >= 400 && response.status < 500) {
          await cancelBody(response);
          fatalError = new Error(`OpenCode activity stream unavailable (HTTP ${response.status})`);
          return;
        }
        if (!response.ok) {
          await cancelBody(response);
          throw new Error('Temporary activity connection failure');
        }
        if (!response.headers.get('content-type')?.toLowerCase().includes('text/event-stream')) {
          await cancelBody(response);
          fatalError = new Error('OpenCode activity stream has an unsupported format');
          return;
        }
        const decoder = new TextDecoder();
        const frames = new EventFrames(event => recorder.accept(event));
        for await (const chunk of response.body) frames.feed(decoder.decode(chunk, { stream: true }));
      } catch (error) {
        if (abort.signal.aborted) return;
        if (error.code === 'QWEN_PROGRESS_IO') { fatalError = error; return; }
        // Connection errors are retried without logging URLs, credentials or payloads.
      }
      if (!abort.signal.aborted) await delay(RECONNECT_DELAY_MS, undefined, { signal: abort.signal }).catch(() => {});
    }
  })();
  return { done, stop: () => abort.abort(), get error() { return fatalError; } };
}

async function cancelBody(response) {
  try { await response.body?.cancel(); }
  catch { /* Do not read an error body or include it in diagnostics. */ }
}
