#!/usr/bin/env node
// W2-01 runtime smoke: production runs, material issues, film grams per bag
// and cost per good bag through a fresh local workerd.
//
// Usage:
//   node scripts/smoke-production.mjs
//   CHIGA_PRODUCTION_URL=http://127.0.0.1:8799 node scripts/smoke-production.mjs

import { spawn } from 'node:child_process';
import { stopWranglerTree } from './wrangler-worker.mjs';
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
const SHOP_CODE = 'adom-nsuo';
const OWNER_LOGIN = 'owner@adomnsuo.gh';
const OWNER_PASSWORD = 'Str0ng!Pass2026';
const SUPERVISOR_LOGIN = 'supervisor@chiga.local';
const SUPERVISOR_PASSWORD = 'supervisor-pass-1';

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

function tenantRoute(suffix = '') {
  return `/api/v1/tenants/${encodeURIComponent(SHOP_CODE)}${suffix}`;
}

function productionRoute(suffix = '') {
  return tenantRoute(`/production${suffix}`);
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
  const cookieHeader = raw.split(';')[0];
  return {
    cookieHeader,
    csrf: response.body.csrfToken,
    body: response.body,
  };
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

function runBody(mutate = {}) {
  return {
    runNo: 'R-0412',
    batchCode: 'B-0412-B',
    businessDate: '2026-12-01',
    machine: 'M-02',
    shift: 'B',
    operator: 'Yaw Mensah',
    productSku: 'SACHET-BAG',
    waterSource: 'borehole',
    waterDrawnLitres: 7335,
    bagsProduced: 505,
    bagsRejected: 16,
    rejects: [{ code: 'underfill', bags: 16 }],
    ...mutate,
  };
}

function issueBody(docNo, filmLot, filmKg, saltKg, mutate = {}) {
  const lines = [{
    material: 'Film',
    lot: filmLot,
    unit: 'kg',
    issuedQuantity: filmKg,
    consumedQuantity: filmKg,
    returnedQuantity: 0,
    unitCostMinor: 7200,
  }];
  if (saltKg > 0) {
    lines.push({
      material: 'Salt',
      lot: 'SALT-2026-11',
      unit: 'kg',
      issuedQuantity: saltKg,
      consumedQuantity: saltKg,
      returnedQuantity: 0,
      unitCostMinor: 50,
    });
  }
  return {
    docNo,
    fromLocation: 'depot',
    toLocation: 'production:M-02',
    businessDate: '2026-12-01',
    issuedBy: 'Yaw Mensah',
    lines,
    ...mutate,
  };
}

async function main() {
  let base = process.env.CHIGA_PRODUCTION_URL?.replace(/\/$/, '') ?? null;
  if (!base) {
    const port = await freePort();
    persistDir = await mkdtemp(path.join(tmpdir(), 'chiga-production-smoke-'));
    base = `http://127.0.0.1:${port}`;
    child = spawn('npx', [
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
    child.stdout.on('data', (chunk) => logs.push(chunk.toString()));
    child.stderr.on('data', (chunk) => logs.push(chunk.toString()));
    await waitForHealth(base, child, logs);
    console.log(`fresh workerd ready on ${base}`);
  } else {
    await waitForHealth(base, null, logs);
    console.log(`using running workerd on ${base}`);
  }

  const created = await call(base, '/api/v1/public/onboarding', {
    method: 'POST',
    body: await signupBody(base, call, onboarding()),
  });
  assertEqual(created.status, 201, 'onboarding status');

  const anonymousRuns = await call(base, productionRoute('/runs'));
  assertState(anonymousRuns, 401, 'Session · signed out', 'anonymous runs');
  const anonymousNorm = await call(base, productionRoute('/film-norm'));
  assertState(anonymousNorm, 401, 'Session · signed out', 'anonymous film norm');

  const signedIn = await call(base, tenantRoute('/access/sessions'), {
    method: 'POST',
    body: { login: OWNER_LOGIN, password: OWNER_PASSWORD },
  });
  assertEqual(signedIn.status, 200, 'owner sign-in status');
  const owner = toSession(signedIn, 'owner sign-in');
  assert(owner.body.permissions.includes('Production.Runs.Read'), 'owner missing production read');
  assert(!owner.body.permissions.includes('Production.Runs.Write'),
    'owner must not hold Production.Runs.Write');

  const noNorm = await call(base, productionRoute('/film-norm?as_of=2026-12-01'), { session: owner });
  assertState(noNorm, 404, 'Run · film norm not configured', 'film norm before settings');

  async function putSetting(key, value) {
    const response = await call(base, tenantRoute(`/configuration/settings/${key}`), {
      method: 'PUT',
      session: owner,
      csrf: owner.csrf,
      body: { value, effectiveFrom: '2026-11-01' },
    });
    assertEqual(response.status, 200, `put setting ${key} status`);
    return response.body;
  }

  await putSetting('production.film.grams_per_bag', '60.0');
  await putSetting('production.film.tolerance.percent', '2.0');
  const norm = await call(base, productionRoute('/film-norm?as_of=2026-12-01'), { session: owner });
  assertEqual(norm.status, 200, 'film norm status');
  assertEqual(norm.body.gramsPerBag, 60, 'film norm grams');
  assertEqual(norm.body.tolerancePercent, 2, 'film norm tolerance');

  const ownerCreate = await call(base, productionRoute('/runs'), {
    method: 'POST',
    session: owner,
    csrf: owner.csrf,
    body: runBody(),
  });
  assertState(ownerCreate, 403, 'Access · not permitted', 'owner cannot record a run');

  const user = await call(base, tenantRoute('/access/users'), {
    method: 'POST',
    session: owner,
    csrf: owner.csrf,
    body: { name: 'Yaw Mensah', login: SUPERVISOR_LOGIN, password: SUPERVISOR_PASSWORD },
  });
  assertEqual(user.status, 201, 'create supervisor status');
  const assigned = await call(
    base,
    tenantRoute(`/access/roles/supervisor/members/${user.body.id}`),
    { method: 'PUT', session: owner, csrf: owner.csrf },
  );
  assertEqual(assigned.status, 200, 'assign supervisor status');
  const supervisorSignIn = await call(base, tenantRoute('/access/sessions'), {
    method: 'POST',
    body: { login: SUPERVISOR_LOGIN, password: SUPERVISOR_PASSWORD },
  });
  assertEqual(supervisorSignIn.status, 200, 'supervisor sign-in status');
  const supervisor = toSession(supervisorSignIn, 'supervisor sign-in');
  for (const permission of ['Production.Runs.Read', 'Production.Runs.Write', 'Production.Runs.Submit']) {
    assert(supervisor.body.permissions.includes(permission), `supervisor missing ${permission}`);
  }
  console.log('PASS production auth gates and film norm settings');

  const noCsrf = await call(base, productionRoute('/runs'), {
    method: 'POST',
    session: supervisor,
    body: runBody(),
  });
  assertState(noCsrf, 403, 'Access · not permitted', 'run without CSRF');

  const second = await call(base, productionRoute('/runs'), {
    method: 'POST',
    session: supervisor,
    csrf: supervisor.csrf,
    body: runBody(),
  });
  assertEqual(second.status, 201, 'create R-0412 status');
  assertEqual(second.body.runNo, 'R-0412', 'R-0412 run number');
  assertEqual(second.body.goodBags, 489, 'R-0412 good bags');
  assertEqual(second.body.expiryDate, '2027-03-01', 'R-0412 expiry');
  assertEqual(second.body.status, 'planned', 'R-0412 status');
  assertEqual(second.body.totalCostMinor, 0, 'R-0412 cost before issues');
  assertEqual(second.body.costPerGoodBagMinor, null, 'R-0412 cost per good bag before issues');
  assertEqual(second.body.filmNormGramsPerBag, 60, 'R-0412 norm');
  assertEqual(second.body.filmTolerancePercent, 2, 'R-0412 tolerance');
  assertEqual(second.body.filmFlagged, false, 'R-0412 flag before issues');
  assertEqual(second.body.transitions.length, 1, 'R-0412 initial transition');

  const duplicateRun = await call(base, productionRoute('/runs'), {
    method: 'POST',
    session: supervisor,
    csrf: supervisor.csrf,
    body: runBody(),
  });
  assertState(duplicateRun, 409, 'Run · run number exists', 'duplicate run number');
  const duplicateBatch = await call(base, productionRoute('/runs'), {
    method: 'POST',
    session: supervisor,
    csrf: supervisor.csrf,
    body: runBody({ runNo: 'R-0412-DUP' }),
  });
  assertState(duplicateBatch, 409, 'Run · batch exists', 'duplicate batch');
  const badReject = await call(base, productionRoute('/runs'), {
    method: 'POST',
    session: supervisor,
    csrf: supervisor.csrf,
    body: runBody({ runNo: 'R-9000', batchCode: 'B-9000', bagsProduced: 10, bagsRejected: 11 }),
  });
  assertState(badReject, 422, 'Run · rejected exceeds produced', 'rejected exceeds produced');
  const badProduct = await call(base, productionRoute('/runs'), {
    method: 'POST',
    session: supervisor,
    csrf: supervisor.csrf,
    body: runBody({ runNo: 'R-9001', batchCode: 'B-9001', productSku: 'NOPE' }),
  });
  assertState(badProduct, 404, 'Run · product not found', 'unknown product');

  const issue = await call(base, productionRoute('/runs/R-0412/issues'), {
    method: 'POST',
    session: supervisor,
    csrf: supervisor.csrf,
    body: issueBody('MI-1201-2', 'FL-2026-119', 31.0, 30.0),
  });
  assertEqual(issue.status, 201, 'issue MI-1201-2 status');
  assertEqual(issue.body.totalValueMinor, 224700, 'issue total value');
  assertEqual(issue.body.totalIssuedQuantity, 61, 'issue total issued');
  assertEqual(issue.body.totalConsumedQuantity, 61, 'issue total consumed');
  assertEqual(issue.body.totalWipQuantity, 0, 'issue total WIP');
  assertEqual(issue.body.lines.length, 2, 'issue line count');
  assertEqual(issue.body.lines[0].valueMinor, 223200, 'film issue value');
  assertEqual(issue.body.lines[0].wipQuantity, 0, 'film WIP');
  assertEqual(issue.body.currency, 'GHS', 'issue currency');

  const afterIssue = await call(base, productionRoute('/runs/R-0412'), { session: supervisor });
  assertEqual(afterIssue.status, 200, 'R-0412 get status');
  assertEqual(afterIssue.body.totalCostMinor, 224700, 'R-0412 total cost');
  assertEqual(afterIssue.body.costPerGoodBagMinor, Math.floor(224700 / 489), 'R-0412 CPGB');
  assertEqual(afterIssue.body.filmConsumedKg, 31, 'R-0412 film consumed');
  assertEqual(afterIssue.body.filmGramsPerBag, 61.386, 'R-0412 film g/bag');
  assertEqual(afterIssue.body.filmDeviationPercent, 2.3, 'R-0412 film deviation');
  assertEqual(afterIssue.body.filmFlagged, true, 'R-0412 film flagged');

  const duplicateIssue = await call(base, productionRoute('/runs/R-0412/issues'), {
    method: 'POST',
    session: supervisor,
    csrf: supervisor.csrf,
    body: issueBody('MI-1201-2', 'FL-2026-119', 31.0, 30.0),
  });
  assertState(duplicateIssue, 409, 'Material issue · document exists', 'duplicate issue');
  const badIdentity = await call(base, productionRoute('/runs/R-0412/issues'), {
    method: 'POST',
    session: supervisor,
    csrf: supervisor.csrf,
    body: issueBody('MI-9002', 'FL-2026-119', 31.0, 0, {
      lines: [{
        material: 'Film',
        lot: 'FL-2026-119',
        unit: 'kg',
        issuedQuantity: 31,
        consumedQuantity: 30,
        returnedQuantity: 2,
        unitCostMinor: 7200,
      }],
    }),
  });
  assertState(badIdentity, 422, 'Material issue · issue identity invalid', 'issue identity');

  const first = await call(base, productionRoute('/runs'), {
    method: 'POST',
    session: supervisor,
    csrf: supervisor.csrf,
    body: runBody({
      runNo: 'R-0411',
      batchCode: 'B-0412-A',
      machine: 'M-01',
      shift: 'A',
      bagsProduced: 495,
      bagsRejected: 6,
      rejects: [{ code: 'seal_leak', bags: 6 }],
    }),
  });
  assertEqual(first.status, 201, 'create R-0411 status');
  const firstIssue = await call(base, productionRoute('/runs/R-0411/issues'), {
    method: 'POST',
    session: supervisor,
    csrf: supervisor.csrf,
    body: issueBody('MI-1201-1', 'FL-2026-118', 30.5, 30.0),
  });
  assertEqual(firstIssue.status, 201, 'issue MI-1201-1 status');
  const firstRun = await call(base, productionRoute('/runs/R-0411'), { session: supervisor });
  assertEqual(firstRun.body.filmGramsPerBag, 61.616, 'R-0411 film g/bag');
  assertEqual(firstRun.body.filmDeviationPercent, 2.7, 'R-0411 film deviation');
  assertEqual(firstRun.body.filmFlagged, true, 'R-0411 film flagged');
  console.log('PASS runs, material issues, film grams per bag and cost per good bag');

  const treated = await call(base, productionRoute('/runs/R-0412/treated'), {
    method: 'POST',
    session: supervisor,
    csrf: supervisor.csrf,
  });
  assertEqual(treated.status, 200, 'treated status');
  assertEqual(treated.body.status, 'treated', 'treated stage');
  assertEqual(treated.body.transitions.length, 2, 'treated transition count');
  const jump = await call(base, productionRoute('/runs/R-0412/sealed'), {
    method: 'POST',
    session: supervisor,
    csrf: supervisor.csrf,
  });
  assertState(jump, 422, 'Run · stage transition invalid', 'skip a stage');
  for (const stage of ['filled', 'sealed', 'packed', 'submit']) {
    const moved = await call(base, productionRoute(`/runs/R-0412/${stage}`), {
      method: 'POST',
      session: supervisor,
      csrf: supervisor.csrf,
    });
    assertEqual(moved.status, 200, `${stage} status`);
  }
  const submitted = await call(base, productionRoute('/runs/R-0412'), { session: supervisor });
  assertEqual(submitted.body.status, 'qa_hold', 'submitted stage');
  assert(submitted.body.submittedAt, 'submittedAt should be recorded');
  assertEqual(submitted.body.transitions.length, 6, 'six transition rows');
  assertEqual(submitted.body.transitions[5].toStatus, 'qa_hold', 'last transition');
  const afterSubmit = await call(base, productionRoute('/runs/R-0412/issues'), {
    method: 'POST',
    session: supervisor,
    csrf: supervisor.csrf,
    body: issueBody('MI-1201-3', 'FL-2026-119', 1.0, 0),
  });
  assertState(afterSubmit, 422, 'Run · submitted', 'issue after submit');
  const secondSubmit = await call(base, productionRoute('/runs/R-0412/submit'), {
    method: 'POST',
    session: supervisor,
    csrf: supervisor.csrf,
  });
  assertState(secondSubmit, 422, 'Run · stage transition invalid', 'submit twice');

  const list = await call(base, productionRoute('/runs?date=2026-12-01'), { session: supervisor });
  assertEqual(list.status, 200, 'run list status');
  assertEqual(list.body.total, 2, 'run list total');
  assertEqual(list.body.produced, 1000, 'run list produced');
  assertEqual(list.body.rejected, 22, 'run list rejected');
  assertEqual(list.body.goodBags, 978, 'run list good bags');
  assertEqual(list.body.totalCostMinor, 445800, 'run list total cost');
  assertEqual(list.body.items.length, 2, 'run list item count');
  const submittedOnly = await call(
    base,
    productionRoute('/runs?date=2026-12-01&status=qa_hold'),
    { session: supervisor },
  );
  assertEqual(submittedOnly.body.total, 1, 'run list qa hold filter');
  const missing = await call(base, productionRoute('/runs/R-9999'), { session: supervisor });
  assertState(missing, 404, 'Run · not found', 'missing run');
  console.log('PASS six-state append-only lifecycle, submit lock and list totals');

  const health = await call(base, `/api/v1/tenants/${SHOP_CODE}/health`);
  assertEqual(health.status, 200, 'health status');
  assertEqual(health.body.schema.applied, 29, 'schema applied');
  assertEqual(health.body.schema.pending, 0, 'schema pending');
  assertEqual(health.body.schema.latest, '0029 · ops request errors', 'schema latest');
  assertEqual(health.body.storage.tables, 97, 'schema tables');
  console.log(
    `PASS production health · schema ${health.body.schema.applied}/${health.body.schema.pending}`
      + ` · ${health.body.storage.tables} tables · SQLite ${Math.round(health.body.storage.sqliteBytes / 1024)} KB`,
  );

  console.log('PRODUCTION SMOKE PASS');
  return 0;
}

let exitCode = 0;
try {
  exitCode = await main();
} catch (error) {
  console.error(error instanceof Error ? error.stack ?? error.message : String(error));
  exitCode = 1;
} finally {
  await stopWorker();
}
process.exit(exitCode);
