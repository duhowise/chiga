#!/usr/bin/env node
// Runs the W0-05 acceptance gate in a fresh tenant:
//   1. start local workerd with a new temp persistence directory;
//   2. load the canonical Ashaiman Tuesday fixture into tenant `ashaiman`;
//   3. run scripts/assert-day.py --acceptance and require all 35 checks.
//
// Usage:
//   node scripts/run-acceptance.mjs
//   CHIGA_ACCEPTANCE_URL=http://127.0.0.1:8799 node scripts/run-acceptance.mjs

import { spawn } from 'node:child_process';
import { stopWranglerTree } from './wrangler-worker.mjs';
import { mkdtemp, readFile, rm } from 'node:fs/promises';
import { tmpdir } from 'node:os';
import net from 'node:net';
import path from 'node:path';
import { fileURLToPath } from 'node:url';

const ROOT = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '..');
const WORKER_DIR = path.join(ROOT, 'src', 'Chiga.Worker');
const TENANT = 'ashaiman';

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

async function waitForHealth(base, child, logs, timeoutMs = 240000) {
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

function runPython(script, args) {
  return new Promise((resolve) => {
    const proc = spawn('python3', [path.join(ROOT, 'scripts', script), ...args], {
      cwd: ROOT,
      env: {
        ...process.env,
        CHIGA_BASE_URL: baseUrl,
        CHIGA_TENANT: TENANT,
        PYTHONUNBUFFERED: '1',
      },
      stdio: 'inherit',
    });
    proc.on('exit', (code) => resolve(code ?? 1));
  });
}

let worker = null;
let persistDir = null;
const logs = [];
let baseUrl = process.env.CHIGA_ACCEPTANCE_URL?.replace(/\/$/, '') ?? null;

async function stopWorker() {
  if (worker) {
    const proc = worker;
    worker = null;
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

try {
  if (!baseUrl) {
    const port = await freePort();
    persistDir = await mkdtemp(path.join(tmpdir(), 'chiga-acceptance-'));
    baseUrl = `http://127.0.0.1:${port}`;
    worker = spawn('npx', [
      '--yes', 'wrangler', 'dev',
      '--config', 'wrangler.jsonc',
      '--ip', '127.0.0.1',
      '--port', String(port),
      '--log-level', 'error',
      '--show-interactive-dev-session=false',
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
    worker.stdout.on('data', (chunk) => logs.push(chunk.toString()));
    worker.stderr.on('data', (chunk) => logs.push(chunk.toString()));
    await waitForHealth(baseUrl, worker, logs);
    console.log(`fresh workerd ready on ${baseUrl}`);
  } else {
    await waitForHealth(baseUrl, null, logs);
    console.log(`using running workerd on ${baseUrl}`);
  }

  const loaded = await runPython('load-ashaiman.py', [
    '--base-url', baseUrl,
    '--tenant', TENANT,
    '--fixture', path.join(ROOT, 'docs', 'product', 'fixtures', 'ashaiman-tuesday.json'),
  ]);
  if (loaded !== 0) {
    throw new Error(`fixture loader exited ${loaded}`);
  }

  const checked = await runPython('assert-day.py', [
    '--acceptance',
    '--base-url', baseUrl,
    '--tenant', TENANT,
    '--fixture', path.join(ROOT, 'docs', 'product', 'fixtures', 'ashaiman-tuesday.json'),
  ]);
  if (checked !== 0) {
    throw new Error(`assert-day exited ${checked}`);
  }

  const fixturePath = path.join(ROOT, 'docs', 'product', 'fixtures', 'ashaiman-tuesday.json');
  const fixtureText = await readFile(fixturePath, 'utf8');
  const fixtureDoc = JSON.parse(fixtureText);
  const untied = structuredClone(fixtureDoc);
  untied.expected.identityA.produced = 999;
  const untiedResponse = await fetch(
    `${baseUrl}/api/v1/tenants/${TENANT}/fixture/load`,
    {
      method: 'POST',
      headers: { 'content-type': 'application/json' },
      body: JSON.stringify(untied),
    },
  );
  const untiedBody = await untiedResponse.json();
  if (untiedResponse.status !== 422 || untiedBody.error !== 'Fixture · does not tie') {
    throw new Error(`untied fixture refusal: ${untiedResponse.status} ${JSON.stringify(untiedBody)}`);
  }
  const malformedResponse = await fetch(
    `${baseUrl}/api/v1/tenants/${TENANT}/fixture/load`,
    {
      method: 'POST',
      headers: { 'content-type': 'application/json' },
      body: '{ not json',
    },
  );
  const malformedBody = await malformedResponse.json();
  if (malformedResponse.status !== 400 || malformedBody.error !== 'Fixture · unreadable') {
    throw new Error(`unreadable fixture refusal: ${malformedResponse.status} ${JSON.stringify(malformedBody)}`);
  }
  const intact = await fetch(`${baseUrl}/api/v1/tenants/${TENANT}/close/day-close/2026-12-01`);
  const intactBody = await intact.json();
  if (!intact.ok || intactBody.producedBags !== 1000 || intactBody.bags?.differenceMinorOrQty !== 0) {
    throw new Error('refused fixture load changed the stored acceptance day');
  }
  console.log('PASS live fixture refusals · unreadable 400 · untied 422 · day intact');
  console.log('ACCEPTANCE PASS — 35 checks in a fresh tenant');
} catch (error) {
  console.error(`ACCEPTANCE FAIL — ${error?.message ?? error}`);
  if (logs.length > 0) {
    console.error('--- worker log tail ---');
    console.error(logs.join('').slice(-3000));
  }
  process.exitCode = 1;
} finally {
  await stopWorker();
}
process.exit(process.exitCode ?? 0);
