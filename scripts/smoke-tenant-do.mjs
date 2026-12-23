#!/usr/bin/env node
// Local workerd smoke for W0-02: tenant Durable Objects, migrations, isolation,
// R2 backup/restore, Queue event intake, Cron heartbeat and WebSocket upgrade.
//
// Usage:
//   node scripts/smoke-tenant-do.mjs              # builds/starts wrangler locally
//   CHIGA_SMOKE_URL=http://127.0.0.1:8799 node scripts/smoke-tenant-do.mjs

import { spawn } from 'node:child_process';
import { stopWranglerTree } from './wrangler-worker.mjs';
import { mkdtemp, rm } from 'node:fs/promises';
import { tmpdir } from 'node:os';
import net from 'node:net';
import path from 'node:path';
import { fileURLToPath } from 'node:url';

const ROOT = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '..');
const WORKER_DIR = path.join(ROOT, 'src', 'Chiga.Worker');
const PLATFORM_LOGIN = 'platform@chiga.local';
const PLATFORM_PASSWORD = 'platform-local-2026';
const PLATFORM_COOKIE = '__Host-chiga_platform_session';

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

async function jsonRequest(base, route, init) {
  const response = await fetch(base + route, init);
  const text = await response.text();
  let body = null;
  if (text) {
    try {
      body = JSON.parse(text);
    } catch {
      body = text;
    }
  }
  return { status: response.status, ok: response.ok, body, text };
}

async function platformSignIn(base) {
  const response = await fetch(`${base}/api/v1/ops/sessions`, {
    method: 'POST',
    headers: { 'content-type': 'application/json' },
    body: JSON.stringify({ login: PLATFORM_LOGIN, password: PLATFORM_PASSWORD }),
  });
  const body = await response.json();
  assertEqual(response.status, 200, 'platform sign-in status');
  const cookies = typeof response.headers.getSetCookie === 'function'
    ? response.headers.getSetCookie()
    : [response.headers.get('set-cookie')];
  const raw = cookies.find((cookie) => cookie && cookie.startsWith(`${PLATFORM_COOKIE}=`));
  assert(raw, 'platform sign-in: missing platform cookie');
  return { cookie: raw.split(';')[0], csrf: body.csrfToken };
}

async function waitForHealth(base, child, logs, timeoutMs = 240000) {
  const deadline = Date.now() + timeoutMs;
  let lastError = null;
  while (Date.now() < deadline) {
    if (child && child.exitCode !== null) {
      throw new Error(`wrangler dev exited early (${child.exitCode})\n${logs.join('')}`);
    }
    try {
      const response = await fetch(base + '/health');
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

function websocketPing(url) {
  return new Promise((resolve, reject) => {
    const socket = new WebSocket(url);
    const timer = setTimeout(() => {
      try { socket.close(); } catch { /* ignore */ }
      reject(new Error('websocket timed out'));
    }, 8000);

    socket.addEventListener('open', () => socket.send('ping'));
    socket.addEventListener('message', (event) => {
      clearTimeout(timer);
      const data = typeof event.data === 'string' ? event.data : String(event.data);
      socket.close();
      resolve(data);
    });
    socket.addEventListener('error', () => {
      clearTimeout(timer);
      reject(new Error('websocket connection error'));
    });
  });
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

async function main() {
  let base = process.env.CHIGA_SMOKE_URL?.replace(/\/$/, '') ?? null;

  if (!base) {
    const port = await freePort();
    persistDir = await mkdtemp(path.join(tmpdir(), 'chiga-wrangler-'));
    base = `http://127.0.0.1:${port}`;
    const args = [
      '--yes', 'wrangler', 'dev',
      '--config', 'wrangler.jsonc',
      '--ip', '127.0.0.1',
      '--port', String(port),
      '--test-scheduled',
      '--log-level', 'error',
      '--show-interactive-dev-session=false',
      '--var', `PLATFORM_OPERATOR_LOGIN:${PLATFORM_LOGIN}`,
      '--var', `PLATFORM_OPERATOR_PASSWORD:${PLATFORM_PASSWORD}`,
      '--var', 'PLATFORM_OPERATOR_NAME:Platform Operator',
      '--persist-to', persistDir,
    ];
    child = spawn('npx', args, {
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
    console.log(`workerd ready on ${base}`);
  } else {
    await waitForHealth(base, null, logs);
    console.log(`using running workerd on ${base}`);
  }
  const platform = await platformSignIn(base);
  const platformHeaders = { cookie: platform.cookie, 'x-csrf-token': platform.csrf };

  // 1. Worker liveness.
  const health = await jsonRequest(base, '/health');
  assertEqual(health.status, 200, 'worker health status');
  assertEqual(health.body.status, 'ok', 'worker health status field');
  assertEqual(health.body.service, 'chiga-worker', 'worker health service');
  console.log('PASS worker health');

  // 2. Tenant DO health after migrations.
  const name = await jsonRequest(base, '/api/v1/tenants/ashaiman/meta/name', {
    method: 'PUT',
    body: 'Ashaiman Pure Water',
  });
  assertEqual(name.status, 200, 'put ashaiman meta status');
  assertEqual(name.body.value, 'Ashaiman Pure Water', 'put ashaiman meta value');

  const tenantHealth = await jsonRequest(base, '/api/v1/tenants/ashaiman/health');
  assertEqual(tenantHealth.status, 200, 'ashaiman health status');
  assertEqual(tenantHealth.body.tenant, 'ashaiman', 'health tenant');
  assertEqual(tenantHealth.body.name, 'Ashaiman Pure Water', 'health name');
  assertEqual(tenantHealth.body.object, 'tenant:ashaiman', 'health object');
  assertEqual(tenantHealth.body.state, 'Healthy', 'health state');
  assertEqual(tenantHealth.body.schema.applied, 29, 'schema applied');
  assertEqual(tenantHealth.body.schema.pending, 0, 'schema pending');
  assertEqual(tenantHealth.body.schema.current, true, 'schema current');
  assertEqual(tenantHealth.body.schema.latest, '0029 · ops request errors', 'schema latest');
  assertEqual(tenantHealth.body.storage.tables, 97, 'storage tables');
  assert(tenantHealth.body.storage.sqliteBytes > 0, 'storage sqliteBytes should be positive');
  assertEqual(tenantHealth.body.backup.lastKey, null, 'initial lastKey');
  assertEqual(tenantHealth.body.backup.restoreVerifiedAt, null, 'initial restore check');
  console.log(
    `PASS tenant health and migrations · schema ${tenantHealth.body.schema.applied}/${tenantHealth.body.schema.pending}`
      + ` · ${tenantHealth.body.storage.tables} tables · SQLite ${Math.round(tenantHealth.body.storage.sqliteBytes / 1024)} KB`,
  );

  // 3. Tenant isolation: tema has its own DO and no backup.
  await jsonRequest(base, '/api/v1/tenants/tema/meta/name', { method: 'PUT', body: 'Tema Pure Water' });
  const temaHealth = await jsonRequest(base, '/api/v1/tenants/tema/health');
  assertEqual(temaHealth.body.name, 'Tema Pure Water', 'tema health name');
  assertEqual(temaHealth.body.object, 'tenant:tema', 'tema health object');
  const ashaimanAgain = await jsonRequest(base, '/api/v1/tenants/ashaiman/health');
  assertEqual(ashaimanAgain.body.name, 'Ashaiman Pure Water', 'ashaiman isolated from tema');
  const missingBackup = await jsonRequest(base, '/api/v1/tenants/tema/restore', {
    method: 'POST',
    headers: platformHeaders,
  });
  assertEqual(missingBackup.status, 404, 'tema restore without backup');
  console.log('PASS tenant isolation');

  // 4. Backup to R2, mutate, restore from R2.
  const backup = await jsonRequest(base, '/api/v1/tenants/ashaiman/backup', {
    method: 'POST',
    headers: platformHeaders,
  });
  assertEqual(backup.status, 200, 'backup status');
  assertEqual(backup.body.ok, true, 'backup ok');
  assertEqual(backup.body.key, 'tenants/ashaiman/backup.json', 'backup key');
  assertEqual(backup.body.schemaVersion, 29, 'backup schema version');

  const afterBackup = await jsonRequest(base, '/api/v1/tenants/ashaiman/health');
  assertEqual(afterBackup.body.backup.lastKey, 'tenants/ashaiman/backup.json', 'health lastKey');
  assertEqual(afterBackup.body.backup.lastBackupAt, backup.body.backupAt, 'health lastBackupAt');

  await jsonRequest(base, '/api/v1/tenants/ashaiman/meta/name', { method: 'PUT', body: 'Changed later' });
  await jsonRequest(base, '/api/v1/tenants/ashaiman/meta/extra', { method: 'PUT', body: '1' });
  const changed = await jsonRequest(base, '/api/v1/tenants/ashaiman/meta/name');
  assertEqual(changed.body.value, 'Changed later', 'meta changed before restore');

  const restore = await jsonRequest(base, '/api/v1/tenants/ashaiman/restore', {
    method: 'POST',
    headers: platformHeaders,
  });
  assertEqual(restore.status, 200, 'restore status');
  assertEqual(restore.body.ok, true, 'restore ok');
  assertEqual(restore.body.tenant, 'ashaiman', 'restore tenant');

  const restoredName = await jsonRequest(base, '/api/v1/tenants/ashaiman/meta/name');
  assertEqual(restoredName.body.value, 'Ashaiman Pure Water', 'restored tenant name');
  const removedExtra = await jsonRequest(base, '/api/v1/tenants/ashaiman/meta/extra');
  assertEqual(removedExtra.status, 404, 'extra meta removed by restore');

  const afterRestore = await jsonRequest(base, '/api/v1/tenants/ashaiman/health');
  assertEqual(afterRestore.body.name, 'Ashaiman Pure Water', 'health name after restore');
  assert(afterRestore.body.backup.restoreVerifiedAt !== null, 'restore verification timestamp');
  assertEqual(afterRestore.body.backup.restoreOk, true, 'restore verification ok');
  assertEqual(afterRestore.body.backup.lastKey, 'tenants/ashaiman/backup.json', 'lastKey survives restore');
  assertEqual(afterRestore.body.schema.applied, 29, 'schema applied after restore');
  assertEqual(afterRestore.body.storage.tables, 97, 'tables after restore');

  const temaAfterRestore = await jsonRequest(base, '/api/v1/tenants/tema/meta/name');
  assertEqual(temaAfterRestore.body.value, 'Tema Pure Water', 'tema untouched by ashaiman restore');
  console.log('PASS R2 backup and restore smoke');

  // 5. Queue event intake -> DO audit_events.
  const enqueued = await jsonRequest(base, '/api/v1/tenants/ashaiman/events', {
    method: 'POST',
    headers: { 'content-type': 'application/json' },
    body: JSON.stringify({ kind: 'smoke', payload: 'queue' }),
  });
  assertEqual(enqueued.status, 202, 'enqueue status');
  assertEqual(enqueued.body.tenant, 'ashaiman', 'enqueued tenant');

  let events = null;
  const queueDeadline = Date.now() + 20000;
  while (Date.now() < queueDeadline) {
    const listed = await jsonRequest(base, '/api/v1/tenants/ashaiman/events');
    assertEqual(listed.status, 200, 'list events status');
    if ((listed.body.events ?? []).some((event) => event.kind === 'smoke' && event.payload === 'queue')) {
      events = listed.body.events;
      break;
    }
    await new Promise((resolve) => setTimeout(resolve, 250));
  }
  assert(events !== null, 'queued event was not delivered to the tenant Durable Object');
  const temaEvents = await jsonRequest(base, '/api/v1/tenants/tema/events');
  assertEqual(temaEvents.status, 200, 'tema events status');
  assertEqual(temaEvents.body.events.length, 0, 'tema has no ashaiman events');
  console.log('PASS queue event intake');

  // 6. WebSocket upgrade reaches the tenant DO.
  const wsUrl = base.replace(/^http/, 'ws') + '/api/v1/tenants/ashaiman/connect';
  const wsReply = await websocketPing(wsUrl);
  assertEqual(wsReply, 'tenant:ashaiman:ping', 'websocket reply');
  console.log('PASS websocket upgrade');

  // 7. Cron trigger writes the heartbeat through the R2 binding.
  const scheduled = await fetch(base + '/__scheduled?cron=0+6+*+*+*');
  assert(scheduled.ok, `scheduled trigger returned ${scheduled.status}`);
  console.log('PASS cron trigger');

  console.log('SMOKE PASS — tenant isolation, migrations, restore, queue, websocket and cron');
  return 0;
}

let exitCode = 0;
try {
  exitCode = await main();
} catch (error) {
  console.error(`SMOKE FAIL — ${error?.message ?? error}`);
  if (logs.length > 0) {
    console.error('--- worker log tail ---');
    console.error(logs.join('').slice(-3000));
  }
  exitCode = 1;
} finally {
  await stopWorker();
}
process.exit(exitCode);
