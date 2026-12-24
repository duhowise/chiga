#!/usr/bin/env node
// W6-03 runtime smoke: factory-floor telemetry intake over WebSocket and Queue
// into append-only production events. Proves a valid event is accepted, a
// duplicate event or stream sequence is rejected and logged, film g/bag updates
// from the accepted bags and film readings, validation refusals hold, and the
// platform read carries the streams and derivation without a ledger amount or
// customer.
//
// Usage:
//   node scripts/smoke-telemetry.mjs

import { spawn } from 'node:child_process';
import { stopWranglerTree } from './wrangler-worker.mjs';
import crypto from 'node:crypto';
import { mkdtemp, rm } from 'node:fs/promises';
import { tmpdir } from 'node:os';
import net from 'node:net';
import path from 'node:path';
import { fileURLToPath } from 'node:url';
import { signupBody } from './smoke-signup.mjs';

const ROOT = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '..');
const WORKER_DIR = path.join(ROOT, 'src', 'Chiga.Worker');
const COOKIE_NAME = '__Host-chiga_session';
const CSRF_HEADER = 'x-csrf-token';
const SHOP_CODE = 'adom-telemetry';
const OWNER_LOGIN = 'owner@adomtelemetry.gh';
const OWNER_PASSWORD = 'Str0ng!Pass2026';
const SUPERVISOR_LOGIN = 'supervisor@chiga.local';
const SUPERVISOR_PASSWORD = 'supervisor-pass-1';
const QA_LOGIN = 'qa@chiga.local';
const QA_PASSWORD = 'qa-pass-1';
const PLATFORM_LOGIN = 'platform@chiga.local';
const PLATFORM_PASSWORD = 'platform-local-2026';
const PLATFORM_COOKIE = '__Host-chiga_platform_session';
const RIDER_LOGIN = 'rider@chiga.local';
const RIDER_PASSWORD = 'rider-pass-1';
const NOTE = 'Append-only events · duplicate stream rejected';

function assert(condition, message) {
  if (!condition) {
    throw new Error(message);
  }
}

function assertEqual(actual, expected, label) {
  if (actual !== expected) {
    throw new Error(`${label}: expected ${JSON.stringify(expected)}, got ${JSON.stringify(actual)}`);
  }
}

function utcDay(days) {
  const date = new Date();
  date.setUTCHours(0, 0, 0, 0);
  date.setUTCDate(date.getUTCDate() + days);
  return date;
}

function isoDay(date) {
  return date.toISOString().slice(0, 10);
}

function freePort() {
  return new Promise((resolve, reject) => {
    const attempt = (left) => {
      const port = 20000 + Math.floor(Math.random() * 30000);
      const server = net.createServer();
      server.once('error', (error) => {
        if (left === 0) {
          reject(error);
          return;
        }
        attempt(left - 1);
      });
      server.listen(port, '127.0.0.1', () => {
        server.close(() => resolve(port));
      });
    };
    attempt(40);
  });
}

function tenantRoute(suffix = '') {
  return `/api/v1/tenants/${encodeURIComponent(SHOP_CODE)}${suffix}`;
}

function configurationRoute(suffix = '') {
  return tenantRoute(`/configuration${suffix}`);
}

function productionRoute(suffix = '') {
  return tenantRoute(`/production${suffix}`);
}

function telemetryRoute(suffix = '') {
  return tenantRoute(`/telemetry${suffix}`);
}

function setCookiesFrom(response) {
  if (typeof response.headers.getSetCookie === 'function') {
    const list = response.headers.getSetCookie();
    if (list && list.length > 0) {
      return list;
    }
  }
  const single = response.headers.get('set-cookie');
  return single ? [single] : [];
}

async function call(base, route, options = {}) {
  const { method = 'GET', session = null, csrf = null, body, headers = {} } = options;
  const finalHeaders = { ...headers };
  if (session) {
    finalHeaders.cookie = session.cookieHeader;
  }
  if (csrf) {
    finalHeaders[CSRF_HEADER] = csrf;
  }
  let payload;
  if (body !== undefined) {
    finalHeaders['content-type'] = finalHeaders['content-type'] ?? 'application/json';
    payload = typeof body === 'string' ? body : JSON.stringify(body);
  }
  const response = await fetch(base + route, {
    method,
    headers: finalHeaders,
    body: payload,
    redirect: 'manual',
  });
  const text = await response.text();
  let parsed = null;
  if (text) {
    try {
      parsed = JSON.parse(text);
    } catch {
      parsed = text;
    }
  }
  return {
    status: response.status,
    ok: response.ok,
    body: parsed,
    text,
    setCookies: setCookiesFrom(response),
  };
}

function assertState(response, expectedStatus, expectedState, label) {
  assertEqual(response.status, expectedStatus, `${label} status`);
  assertEqual(response.body?.error, expectedState, `${label} state`);
}

function toSession(response, label) {
  const raw = response.setCookies.find((cookie) => cookie.startsWith(`${COOKIE_NAME}=`));
  assert(raw, `${label}: missing ${COOKIE_NAME} Set-Cookie`);
  return {
    cookieHeader: raw.split(';')[0],
    csrf: response.body.csrfToken,
    body: response.body,
  };
}

async function platformSignIn(base) {
  const response = await call(base, '/api/v1/ops/sessions', {
    method: 'POST',
    body: { login: PLATFORM_LOGIN, password: PLATFORM_PASSWORD },
  });
  assertEqual(response.status, 200, 'platform sign-in status');
  const raw = response.setCookies.find((cookie) => cookie.startsWith(`${PLATFORM_COOKIE}=`));
  assert(raw, 'platform sign-in: missing platform cookie');
  return {
    cookieHeader: raw.split(';')[0],
    csrf: response.body.csrfToken,
    body: response.body,
  };
}

async function waitForHealth(base, child, logs, timeoutMs = 480000) {
  const deadline = Date.now() + timeoutMs;
  let lastError = null;
  while (Date.now() < deadline) {
    if (child && child.exitCode !== null) {
      throw new Error(`wrangler dev exited early (${child.exitCode})\n${logs.join('')}`);
    }
    try {
      const response = await fetch(`${base}/health`);
      if (response.ok) {
        return;
      }
      lastError = new Error(`health returned ${response.status}`);
    } catch (error) {
      lastError = error;
    }
    await new Promise((resolve) => setTimeout(resolve, 250));
  }
  throw new Error(`worker did not become ready: ${lastError?.message}\n${logs.join('')}`);
}

let child = null;
let persistDir = null;
const logs = [];

async function stopWorker() {
  if (child) {
    const proc = child;
    child = null;
    if (proc.exitCode === null) {
      stopWranglerTree(proc, 'SIGTERM');
      await new Promise((resolve) => {
        const timer = setTimeout(() => {
          stopWranglerTree(proc, 'SIGKILL');
          resolve();
        }, 3000);
        proc.once('exit', () => {
          clearTimeout(timer);
          resolve();
        });
      });
    }
  }
  if (persistDir) {
    const dir = persistDir;
    persistDir = null;
    await rm(dir, { recursive: true, force: true }).catch(() => {});
  }
}

function onboarding() {
  return {
    shopName: 'Adom Nsuo Pure Water',
    shopCode: SHOP_CODE,
    manifestName: 'Adom Nsuo',
    paymentInstruction: 'Pay MTN MoMo · 024 400 0001',
    ownerFirstName: 'Ama',
    ownerLastName: 'Mensah',
    ownerLogin: OWNER_LOGIN,
    ownerPassword: OWNER_PASSWORD,
    unitsPerBag: 30,
    sachetVolumeMl: 500,
    shelfLifeDays: 90,
    productSku: 'SACHET-BAG',
    productName: 'Sachet water · bag',
    bagPriceMinor: 1200,
    currency: 'GHS',
    cashAccountName: 'Cash box',
    momoWalletName: 'MTN MoMo',
    momoMsisdn: '024 400 0001',
    momoFloatTargetMinor: 50000,
  };
}

function clientFrame(text) {
  const payload = Buffer.from(text, 'utf8');
  const mask = crypto.randomBytes(4);
  let header;
  if (payload.length < 126) {
    header = Buffer.alloc(2);
    header[0] = 0x81;
    header[1] = 0x80 | payload.length;
  } else if (payload.length < 65536) {
    header = Buffer.alloc(4);
    header[0] = 0x81;
    header[1] = 0x80 | 126;
    header.writeUInt16BE(payload.length, 2);
  } else {
    header = Buffer.alloc(10);
    header[0] = 0x81;
    header[1] = 0x80 | 127;
    header.writeBigUInt64BE(BigInt(payload.length), 2);
  }
  const masked = Buffer.alloc(payload.length);
  for (let i = 0; i < payload.length; i += 1) {
    masked[i] = payload[i] ^ mask[i % 4];
  }
  return Buffer.concat([header, mask, masked]);
}

function parseFrames(buffer) {
  const frames = [];
  let offset = 0;
  while (offset + 2 <= buffer.length) {
    const b0 = buffer[offset];
    const b1 = buffer[offset + 1];
    const opcode = b0 & 0x0f;
    const masked = (b1 & 0x80) !== 0;
    let length = b1 & 0x7f;
    let pos = offset + 2;
    if (length === 126) {
      if (pos + 2 > buffer.length) break;
      length = buffer.readUInt16BE(pos);
      pos += 2;
    } else if (length === 127) {
      if (pos + 8 > buffer.length) break;
      length = Number(buffer.readBigUInt64BE(pos));
      pos += 8;
    }
    const maskLength = masked ? 4 : 0;
    if (pos + maskLength + length > buffer.length) break;
    let payload = buffer.subarray(pos + maskLength, pos + maskLength + length);
    if (masked) {
      const mask = buffer.subarray(pos, pos + 4);
      const unmasked = Buffer.alloc(length);
      for (let i = 0; i < length; i += 1) {
        unmasked[i] = payload[i] ^ mask[i % 4];
      }
      payload = unmasked;
    }
    frames.push({ opcode, payload });
    offset = pos + maskLength + length;
  }
  return { frames, consumed: offset };
}

function rawWebSocket(host, port, route, cookieHeader, messages) {
  return new Promise((resolve, reject) => {
    const key = crypto.randomBytes(16).toString('base64');
    const socket = net.connect(port, host);
    const replies = [];
    let buffer = Buffer.alloc(0);
    let headerDone = false;
    let headerStatus = 0;
    let step = 0;
    let settled = false;
    const timer = setTimeout(() => {
      finish({ error: new Error(`websocket timed out (${route})`) });
    }, 10000);

    function finish(result) {
      if (settled) return;
      settled = true;
      clearTimeout(timer);
      try { socket.destroy(); } catch { /* ignore */ }
      if (result.error) {
        reject(result.error);
      } else {
        resolve(result);
      }
    }

    socket.on('error', (error) => finish({ error }));
    socket.on('close', () => {
      if (!settled) {
        finish({
          status: headerStatus,
          replies,
          error: headerDone ? new Error('websocket closed before replies') : null,
        });
      }
    });
    socket.on('connect', () => {
      const lines = [
        `GET ${route} HTTP/1.1`,
        `Host: ${host}:${port}`,
        'Upgrade: websocket',
        'Connection: Upgrade',
        `Sec-WebSocket-Key: ${key}`,
        'Sec-WebSocket-Version: 13',
      ];
      if (cookieHeader) {
        lines.push(`Cookie: ${cookieHeader}`);
      }
      socket.write(lines.join('\r\n') + '\r\n\r\n');
    });
    socket.on('data', (chunk) => {
      buffer = Buffer.concat([buffer, chunk]);
      if (!headerDone) {
        const marker = buffer.indexOf('\r\n\r\n');
        if (marker < 0) return;
        const head = buffer.subarray(0, marker).toString('utf8');
        const statusLine = head.split('\r\n')[0];
        headerStatus = Number(statusLine.split(' ')[1] || '0');
        buffer = buffer.subarray(marker + 4);
        headerDone = true;
        if (headerStatus !== 101) {
          finish({ status: headerStatus, replies: [] });
          return;
        }
        if (messages.length === 0) {
          finish({ status: headerStatus, replies: [] });
          return;
        }
        socket.write(clientFrame(messages[0]));
        step = 1;
      }
      const parsed = parseFrames(buffer);
      buffer = buffer.subarray(parsed.consumed);
      for (const frame of parsed.frames) {
        if (frame.opcode === 0x9) {
          const mask = Buffer.alloc(4);
          const pong = Buffer.concat([Buffer.from([0x8a, 0x80 | frame.payload.length]), mask, frame.payload]);
          socket.write(pong);
          continue;
        }
        if (frame.opcode === 0x8) {
          finish({ status: headerStatus, replies });
          return;
        }
        if (frame.opcode === 0x1 || frame.opcode === 0x2) {
          const text = frame.payload.toString('utf8');
          let parsedReply = text;
          try { parsedReply = JSON.parse(text); } catch { /* keep text */ }
          replies.push(parsedReply);
          if (step < messages.length) {
            socket.write(clientFrame(messages[step]));
            step += 1;
          } else {
            socket.write(Buffer.from([0x88, 0x80, 0, 0, 0, 0]));
            finish({ status: headerStatus, replies });
            return;
          }
        }
      }
    });
  });
}

async function waitForTelemetry(base, session, predicate, label, timeoutMs = 30000) {
  const deadline = Date.now() + timeoutMs;
  let last = null;
  while (Date.now() < deadline) {
    const response = await call(base, telemetryRoute(''), { session });
    if (response.status === 200) {
      last = response.body;
      if (predicate(last)) {
        return last;
      }
    }
    await new Promise((resolve) => setTimeout(resolve, 250));
  }
  throw new Error(`${label}: timed out; last ${JSON.stringify(last)}\n${logs.join('')}`);
}

async function main() {
  const today = utcDay(0);
  const todayIso = isoDay(today);
  const port = await freePort();
  persistDir = await mkdtemp(path.join(tmpdir(), 'chiga-telemetry-smoke-'));
  const base = `http://127.0.0.1:${port}`;
  child = spawn('npx', [
    '--yes', 'wrangler', 'dev',
    '--config', 'wrangler.jsonc',
    '--ip', '127.0.0.1',
    '--port', String(port),
    '--log-level', 'error',
    '--show-interactive-dev-session=false',
    '--var', `PLATFORM_OPERATOR_LOGIN:${PLATFORM_LOGIN}`,
    '--var', `PLATFORM_OPERATOR_PASSWORD:${PLATFORM_PASSWORD}`,
    '--var', 'PLATFORM_OPERATOR_NAME:Platform Operator',
    '--persist-to', persistDir,
  ], {
    cwd: WORKER_DIR,
    env: {
      ...process.env,
      WRANGLER_SEND_METRICS: 'false',
      WRANGLER_HIDE_BANNER: 'true',
    },
    stdio: ['ignore', 'pipe', 'pipe'],
  });
  child.stdout.on('data', (chunk) => logs.push(chunk.toString()));
  child.stderr.on('data', (chunk) => logs.push(chunk.toString()));
  await waitForHealth(base, child, logs);
  console.log(`fresh workerd ready on ${base}`);
  const platform = await platformSignIn(base);

  const onboarded = await call(base, '/api/v1/public/onboarding', {
    method: 'POST',
    body: await signupBody(base, call, onboarding()),
  });
  assertEqual(onboarded.status, 201, 'onboarding status');

  const ownerSignIn = await call(base, tenantRoute('/access/sessions'), {
    method: 'POST',
    body: { login: OWNER_LOGIN, password: OWNER_PASSWORD },
  });
  assertEqual(ownerSignIn.status, 200, 'owner sign-in status');
  const owner = toSession(ownerSignIn, 'owner sign-in');

  async function putSetting(key, value) {
    const response = await call(base, configurationRoute(`/settings/${key}`), {
      method: 'PUT',
      session: owner,
      csrf: owner.csrf,
      body: { value, effectiveFrom: isoDay(utcDay(-1)) },
    });
    assertEqual(response.status, 200, `put setting ${key} status`);
  }

  await putSetting('production.film.grams_per_bag', '60.0');
  await putSetting('production.film.tolerance.percent', '2.0');

  async function createRoleUser(name, login, password, role) {
    const user = await call(base, tenantRoute('/access/users'), {
      method: 'POST',
      session: owner,
      csrf: owner.csrf,
      body: { name, login, password },
    });
    assertEqual(user.status, 201, `create ${role} user status`);
    const assigned = await call(
      base,
      tenantRoute(`/access/roles/${role}/members/${user.body.id}`),
      { method: 'PUT', session: owner, csrf: owner.csrf },
    );
    assertEqual(assigned.status, 200, `assign ${role} status`);
    const signedIn = await call(base, tenantRoute('/access/sessions'), {
      method: 'POST',
      body: { login, password },
    });
    assertEqual(signedIn.status, 200, `${role} sign-in status`);
    return toSession(signedIn, `${role} sign-in`);
  }

  const supervisor = await createRoleUser(
    'Yaw Mensah',
    SUPERVISOR_LOGIN,
    SUPERVISOR_PASSWORD,
    'supervisor',
  );
  const qa = await createRoleUser('Auntie Akos', QA_LOGIN, QA_PASSWORD, 'qa');
  const rider = await createRoleUser(
    'Musah Ibrahim',
    RIDER_LOGIN,
    RIDER_PASSWORD,
    'rider',
  );

  const run = await call(base, productionRoute('/runs'), {
    method: 'POST',
    session: supervisor,
    csrf: supervisor.csrf,
    body: {
      runNo: 'R-0411',
      batchCode: 'B-0412-A',
      businessDate: todayIso,
      machine: 'M-01',
      shift: 'A',
      operator: 'Yaw Mensah',
      productSku: 'SACHET-BAG',
      waterSource: 'borehole',
      waterDrawnLitres: 7335,
      bagsProduced: 495,
      bagsRejected: 6,
      rejects: [{ code: 'seal_leak', bags: 6 }],
    },
  });
  assertEqual(run.status, 201, 'create run status');

  const anonymousTelemetry = await call(base, telemetryRoute(''));
  assertState(anonymousTelemetry, 401, 'Session · signed out', 'anonymous telemetry');
  const riderTelemetry = await call(base, telemetryRoute(''), { session: rider });
  assertState(riderTelemetry, 403, 'Access · not permitted', 'rider telemetry');
  for (const [session, label] of [[owner, 'owner'], [supervisor, 'supervisor'], [qa, 'qa']]) {
    const read = await call(base, telemetryRoute(''), { session });
    assertEqual(read.status, 200, `${label} telemetry read status`);
  }
  const empty = await call(base, telemetryRoute(''), { session: owner });
  assertEqual(empty.body.acceptedCount, 0, 'telemetry empty accepted');
  assertEqual(empty.body.duplicateCount, 0, 'telemetry empty duplicate');
  assertEqual(empty.body.rows.length, 0, 'telemetry empty rows');
  assertEqual(empty.body.checks[0].label, 'Check · 0 accepted + 0 duplicate = 0 events',
    'telemetry empty check');
  console.log('PASS telemetry auth and empty state');

  const ownerPost = await call(base, telemetryRoute('/events'), {
    method: 'POST',
    session: owner,
    csrf: owner.csrf,
    body: {
      eventId: 'EV-0042',
      machine: 'M-01',
      channel: 'sealer_count',
      sequence: 42,
      reading: 495,
      runNo: 'R-0411',
    },
  });
  assertState(ownerPost, 403, 'Access · not permitted', 'owner telemetry enqueue');
  const noCsrfPost = await call(base, telemetryRoute('/events'), {
    method: 'POST',
    session: supervisor,
    body: {
      eventId: 'EV-0042',
      machine: 'M-01',
      channel: 'sealer_count',
      sequence: 42,
      reading: 495,
      runNo: 'R-0411',
    },
  });
  assertState(noCsrfPost, 403, 'Access · not permitted', 'telemetry enqueue without CSRF');
  const malformedPost = await call(base, telemetryRoute('/events'), {
    method: 'POST',
    session: supervisor,
    csrf: supervisor.csrf,
    body: '{',
  });
  assertState(malformedPost, 400, 'Telemetry · unreadable', 'malformed telemetry enqueue');
  console.log('PASS telemetry queue role, CSRF and malformed gates');

  const anonymousSocket = await rawWebSocket('127.0.0.1', port, telemetryRoute('/connect'), null, []);
  assertEqual(anonymousSocket.status, 401, 'anonymous telemetry websocket');
  const riderSocket = await rawWebSocket(
    '127.0.0.1', port, telemetryRoute('/connect'), rider.cookieHeader, []);
  assertEqual(riderSocket.status, 403, 'rider telemetry websocket');
  const ws = await rawWebSocket(
    '127.0.0.1',
    port,
    telemetryRoute('/connect'),
    supervisor.cookieHeader,
    [
      JSON.stringify({
        eventId: 'EV-0042',
        machine: 'M-01',
        channel: 'sealer_count',
        sequence: 42,
        reading: 495,
        runNo: 'R-0411',
      }),
      JSON.stringify({
        eventId: 'EV-0042',
        machine: 'M-01',
        channel: 'sealer_count',
        sequence: 42,
        reading: 495,
        runNo: 'R-0411',
      }),
      JSON.stringify({
        eventId: 'EV-0043',
        machine: 'M-01',
        channel: 'film_kg',
        sequence: 43,
        reading: 30.5,
        runNo: 'R-0411',
      }),
      JSON.stringify({
        eventId: 'EV-BAD',
        machine: 'M-01',
        channel: 'temperature',
        sequence: 44,
        reading: 10,
        runNo: 'R-0411',
      }),
    ],
  );
  assertEqual(ws.status, 101, 'telemetry websocket upgrade');
  assertEqual(ws.replies.length, 4, 'telemetry websocket replies');
  assertEqual(ws.replies[0].accepted, true, 'websocket accepted');
  assertEqual(ws.replies[0].state, 'accepted', 'websocket accepted state');
  assertEqual(ws.replies[0].stateLabel, 'Accepted', 'websocket accepted label');
  assertEqual(ws.replies[0].channelLabel, 'Sealing count', 'websocket channel label');
  assertEqual(ws.replies[0].readingLabel, '495 bags', 'websocket reading label');
  assertEqual(ws.replies[0].filmGramsPerBag, null, 'websocket bags before film');
  assertEqual(ws.replies[1].accepted, false, 'websocket duplicate accepted');
  assertEqual(ws.replies[1].duplicate, true, 'websocket duplicate flag');
  assertEqual(ws.replies[1].state, 'duplicate', 'websocket duplicate state');
  assertEqual(ws.replies[1].stateLabel, 'Duplicate', 'websocket duplicate label');
  assertEqual(ws.replies[1].error, 'Telemetry · duplicate', 'websocket duplicate error');
  assertEqual(ws.replies[2].accepted, true, 'websocket film accepted');
  assertEqual(ws.replies[2].readingLabel, '30.5 kg', 'websocket film label');
  assertEqual(ws.replies[2].filmGramsPerBag, 61.62, 'websocket film g/bag updates');
  assertEqual(ws.replies[3].accepted, false, 'websocket invalid refused');
  assertEqual(ws.replies[3].state, 'refused', 'websocket invalid state');
  assertEqual(ws.replies[3].stateLabel, 'Refused', 'websocket invalid label');
  assertEqual(ws.replies[3].error, 'Telemetry · channel invalid', 'websocket invalid error');
  console.log('PASS websocket ingest accepts, rejects duplicate and updates film g/bag');

  for (const payload of [
    {
      eventId: 'EV-0118',
      machine: 'M-01',
      channel: 'water_pulse',
      sequence: 118,
      reading: 12450,
      runNo: 'R-0411',
    },
    {
      eventId: 'EV-0119',
      machine: 'M-01',
      channel: 'ecg_pulse',
      sequence: 119,
      reading: 8920,
      runNo: 'R-0411',
    },
  ]) {
    const queued = await call(base, telemetryRoute('/events'), {
      method: 'POST',
      session: supervisor,
      csrf: supervisor.csrf,
      body: payload,
    });
    assertEqual(queued.status, 202, `enqueue ${payload.channel} status`);
    assertEqual(queued.body.queued, true, `enqueue ${payload.channel} queued`);
    assertEqual(queued.body.eventId, payload.eventId, `enqueue ${payload.channel} event`);
  }
  const duplicateQueue = await call(base, telemetryRoute('/events'), {
    method: 'POST',
    session: supervisor,
    csrf: supervisor.csrf,
    body: {
      eventId: 'EV-0118-REPLAY',
      machine: 'M-01',
      channel: 'water_pulse',
      sequence: 118,
      reading: 12450,
      runNo: 'R-0411',
    },
  });
  assertEqual(duplicateQueue.status, 202, 'enqueue duplicate status');
  const settled = await waitForTelemetry(
    base,
    owner,
    (body) => body.acceptedCount === 4 && body.duplicateCount === 2,
    'queue telemetry accepted four and rejected two duplicates',
  );
  assertEqual(settled.rows.length, 6, 'telemetry rows after queue');
  assertEqual(settled.rows.filter((row) => row.state === 'accepted').length, 4,
    'accepted rows count');
  assertEqual(settled.rows.filter((row) => row.stateLabel === 'Duplicate').length, 2,
    'duplicate rows count');
  assertEqual(settled.checks[0].label, 'Check · 4 accepted + 2 duplicate = 6 events',
    'telemetry total check');
  assertEqual(settled.checks[0].holds, true, 'telemetry total check holds');
  assertEqual(settled.note, NOTE, 'telemetry note');
  const readingLabels = settled.rows
    .filter((row) => row.state === 'accepted')
    .map((row) => row.readingLabel);
  for (const label of ['495 bags', '30.5 kg', '12,450 pulses', '8,920 pulses']) {
    assert(readingLabels.includes(label), `telemetry reading ${label}`);
  }
  assertEqual(settled.runs.length, 1, 'telemetry run summaries');
  const summary = settled.runs[0];
  assertEqual(summary.runNo, 'R-0411', 'summary run');
  assertEqual(summary.batchCode, 'B-0412-A', 'summary batch');
  assertEqual(summary.machine, 'M-01', 'summary machine');
  assertEqual(summary.bags, 495, 'summary bags');
  assertEqual(summary.filmKg, 30.5, 'summary film kg');
  assertEqual(summary.filmGramsPerBag, 61.62, 'summary film g/bag');
  assertEqual(summary.filmNormGramsPerBag, 60, 'summary norm');
  assertEqual(summary.tolerancePercent, 2, 'summary tolerance');
  assertEqual(summary.deviationPercent, 2.7, 'summary deviation');
  assertEqual(summary.normState, 'flagged', 'summary norm state');
  assertEqual(summary.normStateLabel, 'Flagged', 'summary norm label');
  assertEqual(summary.waterPulses, 12450, 'summary water pulses');
  assertEqual(summary.ecgPulses, 8920, 'summary ecg pulses');
  assertEqual(summary.acceptedEvents, 4, 'summary accepted events');
  assertEqual(settled.checks[1].label, 'Check · 30.5 kg × 1000 ÷ 495 bags = 61.62 g/bag',
    'telemetry film check');
  assertEqual(settled.checks[1].holds, true, 'telemetry film check holds');
  console.log('PASS queue ingest, duplicate rejection, film g/bag and run derivation');

  const filtered = await call(base, telemetryRoute('/?runNo=R-0411'), { session: owner });
  assertEqual(filtered.status, 200, 'telemetry run filter status');
  assertEqual(filtered.body.rows.length, 6, 'telemetry run filter rows');
  const missingRun = await call(base, telemetryRoute('/?runNo=R-9999'), { session: owner });
  assertEqual(missingRun.body.rows.length, 0, 'telemetry missing run rows');
  assertEqual(missingRun.body.checks[0].label, 'Check · 0 accepted + 0 duplicate = 0 events',
    'telemetry missing run check');

  const platformRead = await call(base, '/api/v1/ops/telemetry', { session: platform });
  assertEqual(platformRead.status, 200, 'platform telemetry status');
  assertEqual(platformRead.body.acceptedCount, 4, 'platform accepted');
  assertEqual(platformRead.body.duplicateCount, 2, 'platform duplicate');
  assertEqual(platformRead.body.rows.length, 6, 'platform rows');
  assertEqual(platformRead.body.note, NOTE, 'platform telemetry note');
  assertEqual(platformRead.body.checks[0].label, 'Check · 4 accepted + 2 duplicate = 6 events',
    'platform telemetry check');
  assertEqual(platformRead.body.checks[0].holds, true, 'platform telemetry check holds');
  assertEqual(platformRead.body.rows[0].state, 'accepted', 'platform first row accepted');
  assertEqual(platformRead.body.rows[5].state, 'duplicate', 'platform last row duplicate');
  assertEqual(platformRead.body.rows[0].tenant, `tenant:${SHOP_CODE}`, 'platform tenant');
  assertEqual(platformRead.body.rows[0].channelLabel, 'Sealing count', 'platform channel label');
  assertEqual(platformRead.body.rows[0].readingLabel, '495 bags', 'platform reading label');
  assertEqual(platformRead.body.derivations.length, 1, 'platform derivations');
  assertEqual(platformRead.body.derivations[0].runNo, 'R-0411', 'platform derivation run');
  assertEqual(platformRead.body.derivations[0].filmGramsPerBag, 61.62, 'platform derivation g/bag');
  assertEqual(platformRead.body.derivations[0].normStateLabel, 'Flagged', 'platform norm label');
  for (const word of ['GH¢', 'minor', 'amount', 'customer']) {
    assert(!platformRead.text.includes(word), `platform telemetry leaked ${word}`);
  }
  console.log('PASS platform telemetry rows, derivation and no ledger field');

  // CHIGA-D-151: the platform read aggregates the R2 snapshot each tenant DO
  // writes after an ingest — no DO fan-out. One more accepted event must show
  // up in the platform read without the platform route opening the DO.
  const snapshotIngest = await call(base, telemetryRoute('/events'), {
    method: 'POST',
    session: supervisor,
    csrf: supervisor.csrf,
    body: {
      eventId: 'EV-0120',
      machine: 'M-01',
      channel: 'water_pulse',
      sequence: 120,
      reading: 12600,
      runNo: 'R-0411',
    },
  });
  assertEqual(snapshotIngest.status, 202, 'snapshot enqueue status');
  let snapshotRead = null;
  const snapshotDeadline = Date.now() + 30000;
  while (Date.now() < snapshotDeadline) {
    snapshotRead = await call(base, '/api/v1/ops/telemetry', { session: platform });
    if (snapshotRead.status === 200 && snapshotRead.body.acceptedCount === 5) {
      break;
    }
    await new Promise((resolve) => setTimeout(resolve, 250));
  }
  assertEqual(snapshotRead.status, 200, 'platform snapshot read status');
  assertEqual(snapshotRead.body.acceptedCount, 5, 'platform snapshot accepted after ingest');
  assertEqual(snapshotRead.body.duplicateCount, 2, 'platform snapshot duplicates');
  assertEqual(snapshotRead.body.rows.length, 7, 'platform snapshot rows');
  assertEqual(snapshotRead.body.derivations[0].waterPulses, 25050, 'platform snapshot pulses');
  console.log('PASS platform telemetry snapshot refreshes on ingest');

  const tenantHealth = await call(base, tenantRoute('/health'));
  assertEqual(tenantHealth.status, 200, 'tenant health status');
  assertEqual(tenantHealth.body.schema.applied, 29, 'tenant health schema applied');
  assertEqual(tenantHealth.body.schema.pending, 0, 'tenant health schema pending');
  assertEqual(tenantHealth.body.schema.latest, '0029 · ops request errors', 'tenant health latest');
  assertEqual(tenantHealth.body.storage.tables, 97, 'tenant health tables');
  assert(tenantHealth.body.storage.sqliteBytes > 0, 'tenant health sqlite bytes');
  console.log(`PASS tenant health · schema ${tenantHealth.body.schema.applied}/${tenantHealth.body.schema.pending}`
    + ` · ${tenantHealth.body.storage.tables} tables · SQLite ${Math.round(tenantHealth.body.storage.sqliteBytes / 1024)} KB`);

  console.log('TELEMETRY SMOKE PASS — websocket/queue/DO ingest, duplicate rejected, film g/bag updated');
  return 0;
}

let exitCode = 0;
try {
  exitCode = await main();
} catch (error) {
  console.error(String(error?.stack ?? error));
  if (logs.length > 0) {
    console.error('--- wrangler logs ---');
    console.error(logs.join('').slice(-4000));
  }
} finally {
  await stopWorker();
}
process.exit(exitCode);
