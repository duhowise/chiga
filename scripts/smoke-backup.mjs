#!/usr/bin/env node
// W0-05 backup smoke: load the acceptance fixture into a tenant, back up to R2,
// mutate tenant metadata, restore, and prove the tenant state and acceptance
// day survive while a second tenant stays isolated.
//
// Usage:
//   node scripts/smoke-backup.mjs
//   CHIGA_BACKUP_URL=http://127.0.0.1:8799 node scripts/smoke-backup.mjs

import { spawn } from 'node:child_process';
import { stopWranglerTree } from './wrangler-worker.mjs';
import { mkdtemp, readFile, rm } from 'node:fs/promises';
import { tmpdir } from 'node:os';
import net from 'node:net';
import path from 'node:path';
import { fileURLToPath } from 'node:url';

const ROOT = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '..');
const WORKER_DIR = path.join(ROOT, 'src', 'Chiga.Worker');
const FIXTURE = path.join(ROOT, 'docs', 'product', 'fixtures', 'ashaiman-tuesday.json');
const TENANT = 'ashaiman';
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
  return { status: response.status, ok: response.ok, body };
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
  let base = process.env.CHIGA_BACKUP_URL?.replace(/\/$/, '') ?? null;
  if (!base) {
    const port = await freePort();
    persistDir = await mkdtemp(path.join(tmpdir(), 'chiga-backup-smoke-'));
    base = `http://127.0.0.1:${port}`;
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
  } else {
    await waitForHealth(base, null, logs);
    console.log(`using running workerd on ${base}`);
  }
  const platform = await platformSignIn(base);

  const fixtureText = await readFile(FIXTURE, 'utf8');
  const loaded = await jsonRequest(base, `/api/v1/tenants/${TENANT}/fixture/load`, {
    method: 'POST',
    headers: { 'content-type': 'application/json' },
    body: fixtureText,
  });
  assertEqual(loaded.status, 200, 'fixture load status');
  assertEqual(loaded.body.bagsBalanced, true, 'fixture bags balanced');
  assertEqual(loaded.body.moneyBalanced, true, 'fixture money balanced');

  const before = await jsonRequest(base, `/api/v1/tenants/${TENANT}/close/day-close/2026-12-01`);
  assertEqual(before.status, 200, 'day close status before backup');
  const beforeDay = before.body;
  assertEqual(beforeDay.producedBags, 1000, 'produced bags before backup');
  assertEqual(beforeDay.positions.inStockMinor, 424340, 'in stock before backup');
  assertEqual(beforeDay.positions.inCashMinor, 537500, 'in cash before backup');
  assertEqual(beforeDay.positions.inDebtMinor, 24000, 'in debt before backup');
  assertEqual(beforeDay.money.leftMinorOrQty, 624000, 'value loaded before backup');

  await jsonRequest(base, `/api/v1/tenants/${TENANT}/meta/backupMarker`, {
    method: 'PUT',
    body: 'before-backup',
  });
  const backup = await jsonRequest(base, `/api/v1/tenants/${TENANT}/backup`, {
    method: 'POST',
    headers: { cookie: platform.cookie, 'x-csrf-token': platform.csrf },
  });
  assertEqual(backup.status, 200, 'backup status');
  assertEqual(backup.body.ok, true, 'backup ok');
  assertEqual(backup.body.schemaVersion, 29, 'backup schema version');
  assertEqual(backup.body.key, `tenants/${TENANT}/backup.json`, 'backup key');

  await jsonRequest(base, `/api/v1/tenants/${TENANT}/meta/backupMarker`, {
    method: 'PUT',
    body: 'after-backup',
  });
  await jsonRequest(base, `/api/v1/tenants/${TENANT}/meta/name`, {
    method: 'PUT',
    body: 'Changed later',
  });

  const restore = await jsonRequest(base, `/api/v1/tenants/${TENANT}/restore`, {
    method: 'POST',
    headers: { cookie: platform.cookie, 'x-csrf-token': platform.csrf },
  });
  assertEqual(restore.status, 200, 'restore status');
  assertEqual(restore.body.ok, true, 'restore ok');
  assertEqual(restore.body.tenant, TENANT, 'restore tenant');

  const marker = await jsonRequest(base, `/api/v1/tenants/${TENANT}/meta/backupMarker`);
  assertEqual(marker.body.value, 'before-backup', 'marker restored');
  const name = await jsonRequest(base, `/api/v1/tenants/${TENANT}/meta/name`);
  assertEqual(name.body.value, 'Ashaiman Pure Water', 'shop name restored');

  const after = await jsonRequest(base, `/api/v1/tenants/${TENANT}/close/day-close/2026-12-01`);
  assertEqual(after.status, 200, 'day close status after restore');
  assertEqual(after.body.producedBags, beforeDay.producedBags, 'produced bags after restore');
  assertEqual(after.body.money.leftMinorOrQty, beforeDay.money.leftMinorOrQty,
    'value loaded after restore');
  assertEqual(after.body.positions.inStockMinor, beforeDay.positions.inStockMinor,
    'in stock after restore');

  const health = await jsonRequest(base, `/api/v1/tenants/${TENANT}/health`);
  assertEqual(health.status, 200, 'health status');
  assertEqual(health.body.schema.applied, 29, 'schema applied');
  assertEqual(health.body.schema.pending, 0, 'schema pending');
  assertEqual(health.body.schema.latest, '0029 · ops request errors', 'schema latest');
  assertEqual(health.body.storage.tables, 97, 'schema tables');
  assertEqual(health.body.backup.restoreOk, true, 'restore check ok');
  assertEqual(health.body.backup.lastKey, `tenants/${TENANT}/backup.json`, 'last backup key');
  assert(health.body.backup.restoreVerifiedAt, 'restore verification timestamp');

  const isolated = await jsonRequest(base, `/api/v1/tenants/tema/close/day-close/2026-12-01`);
  assertEqual(isolated.status, 404, 'second tenant has no fixture day');
  assertEqual(isolated.body.error, 'Fixture · not loaded', 'second tenant refusal state');

  console.log('PASS fixture load before backup');
  console.log(`PASS backup to R2 with schema version ${backup.body.schemaVersion}`);
  console.log('PASS restore of tenant metadata and acceptance day');
  console.log(`PASS tenant health · schema ${health.body.schema.applied}/${health.body.schema.pending}`
    + ` · ${health.body.storage.tables} tables · SQLite ${Math.round(health.body.storage.sqliteBytes / 1024)} KB`);
  console.log('PASS tenant isolation after restore');
  console.log('BACKUP SMOKE PASS');
  return 0;
}

let exitCode = 0;
try {
  exitCode = await main();
} catch (error) {
  console.error(`BACKUP SMOKE FAIL — ${error?.message ?? error}`);
  if (logs.length > 0) {
    console.error('--- worker log tail ---');
    console.error(logs.join('').slice(-3000));
  }
  exitCode = 1;
} finally {
  await stopWorker();
}
process.exit(exitCode);
