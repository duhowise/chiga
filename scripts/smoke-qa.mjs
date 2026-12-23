#!/usr/bin/env node
// W2-03 runtime smoke: QC specs, release checklist gates and culture queue,
// hold/release/reject QA-only transitions and expiry stamping through a fresh
// local workerd.
//
// Usage:
//   node scripts/smoke-qa.mjs
//   CHIGA_QA_URL=http://127.0.0.1:8799 node scripts/smoke-qa.mjs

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
const QA_LOGIN = 'qa@chiga.local';
const QA_PASSWORD = 'qa-pass-1';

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

function configurationRoute(suffix = '') {
  return tenantRoute(`/configuration${suffix}`);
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

function specTests(fillLimit = '500 ± 10 ml') {
  return [
    { code: 'fill_volume', name: 'Fill volume', method: 'gravimetric · 10 bags at 10/50/90 %', limit: fillLimit, block: 'gate' },
    { code: 'seal_integrity', name: 'Seal integrity', method: 'visual + squeeze · 30 bags', limit: '0 defective', block: 'gate' },
    { code: 'appearance', name: 'Appearance', method: 'visual', limit: 'clear, colourless', block: 'gate' },
    { code: 'odour_taste', name: 'Odour and taste', method: 'panel of 2', limit: 'no objectionable odour or taste', block: 'gate' },
    { code: 'turbidity', name: 'Turbidity', method: 'meter · sample 12:05', limit: '≤ 5 NTU', block: 'gate' },
    { code: 'ph', name: 'pH', method: 'meter · sample 12:05', limit: '6.5 – 8.5', block: 'gate' },
    { code: 'tds', name: 'Conductivity · TDS', method: 'meter', limit: '≤ 500 mg/L', block: 'gate' },
    { code: 'residual_chlorine', name: 'Residual chlorine', method: 'kit · at fill', limit: '0.2 – 0.5 mg/L', block: 'gate' },
    { code: 'batch_coding', name: 'Batch coding', method: 'visual', limit: 'batch + expiry legible', block: 'gate' },
    { code: 'lot_traceability', name: 'Lot traceable to issue', method: 'movement ledger', limit: 'one issue, one lot', block: 'gate' },
    { code: 'total_coliform', name: 'Total coliform', method: 'membrane · 100 ml', limit: '0 per 100 ml', block: 'micro', incubationHours: 24 },
    { code: 'e_coli', name: 'E. coli', method: 'membrane · 100 ml', limit: '0 per 100 ml', block: 'micro', incubationHours: 24 },
    { code: 'heterotrophic_count', name: 'Heterotrophic count', method: 'pour plate · 22 °C / 72 h', limit: '≤ 100 cfu/ml', block: 'micro', incubationHours: 72 },
  ];
}

function gateReading(code) {
  switch (code) {
    case 'fill_volume': return '498–502 ml';
    case 'seal_integrity': return '0 of 30';
    case 'appearance': return 'clear';
    case 'odour_taste': return 'none';
    case 'turbidity': return '0.8 NTU';
    case 'ph': return '7.2';
    case 'tds': return '86 mg/L';
    case 'residual_chlorine': return '0.31 mg/L';
    case 'batch_coding': return 'B-0412-A · 1 Mar 2027';
    case 'lot_traceability': return 'MI-1201-1 · FL-2026-118';
    default: return 'measured';
  }
}

function validChecks() {
  return specTests().map((test) => ({
    code: test.code,
    block: test.block,
    outcome: test.block === 'gate' ? 'pass' : 'pending',
    ...(test.block === 'gate' ? { result: gateReading(test.code) } : {}),
  }));
}

function heldChecks() {
  return specTests().map((test) => ({
    code: test.code,
    block: test.block,
    outcome: test.block === 'gate'
      ? (test.code === 'turbidity' ? 'fail' : 'pass')
      : 'pending',
    ...(test.block === 'gate'
      ? { result: test.code === 'turbidity' ? '6.2 NTU' : gateReading(test.code) }
      : {}),
  }));
}

function runBody() {
  return {
    runNo: 'R-0411',
    batchCode: 'B-0412-A',
    businessDate: '2026-12-01',
    machine: 'M-01',
    shift: 'A',
    operator: 'Yaw Mensah',
    productSku: 'SACHET-BAG',
    waterSource: 'borehole',
    waterDrawnLitres: 7335,
    bagsProduced: 495,
    bagsRejected: 6,
    rejects: [{ code: 'seal_leak', bags: 6 }],
  };
}

function issueBody() {
  return {
    docNo: 'MI-1201-1',
    fromLocation: 'depot',
    toLocation: 'production:M-01',
    businessDate: '2026-12-01',
    issuedBy: 'Yaw Mensah',
    lines: [
      {
        material: 'Film',
        lot: 'FL-2026-118',
        unit: 'kg',
        issuedQuantity: 30.5,
        consumedQuantity: 30.5,
        returnedQuantity: 0,
        unitCostMinor: 7200,
      },
      {
        material: 'Salt',
        lot: 'SALT-2026-11',
        unit: 'kg',
        issuedQuantity: 30,
        consumedQuantity: 30,
        returnedQuantity: 0,
        unitCostMinor: 50,
      },
    ],
  };
}

function releaseBody(checks = validChecks()) {
  return {
    sampleRef: 'LAB-2026-1201-01',
    sampleTakenAt: '2026-12-01T12:05:00Z',
    qcSpecCode: 'SACHET-01',
    checks,
  };
}

function holdBody(reasonCode = 'turbidity', checks = heldChecks()) {
  return {
    sampleRef: 'LAB-2026-1201-01',
    sampleTakenAt: '2026-12-01T12:05:00Z',
    qcSpecCode: 'SACHET-01',
    reasonCode,
    checks,
  };
}

function addDays(dateText, days) {
  const date = new Date(`${dateText}T00:00:00Z`);
  date.setUTCDate(date.getUTCDate() + days);
  return date.toISOString().slice(0, 10);
}

async function main() {
  let base = process.env.CHIGA_QA_URL?.replace(/\/$/, '') ?? null;
  if (!base) {
    const port = await freePort();
    persistDir = await mkdtemp(path.join(tmpdir(), 'chiga-qa-smoke-'));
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

  const anonymousSpecs = await call(base, productionRoute('/qc-specs'));
  assertState(anonymousSpecs, 401, 'Session · signed out', 'anonymous qc specs');
  const anonymousReasons = await call(base, productionRoute('/qa-reasons'));
  assertState(anonymousReasons, 401, 'Session · signed out', 'anonymous qa reasons');

  const ownerSignIn = await call(base, tenantRoute('/access/sessions'), {
    method: 'POST',
    body: { login: OWNER_LOGIN, password: OWNER_PASSWORD },
  });
  assertEqual(ownerSignIn.status, 200, 'owner sign-in status');
  const owner = toSession(ownerSignIn, 'owner sign-in');
  assert(!owner.body.permissions.includes('Production.Releases.Manage'),
    'owner must not hold Production.Releases.Manage');

  async function putSetting(key, value) {
    const response = await call(base, configurationRoute(`/settings/${key}`), {
      method: 'PUT',
      session: owner,
      csrf: owner.csrf,
      body: { value, effectiveFrom: '2026-11-01' },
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

  const supervisor = await createRoleUser('Yaw Mensah', SUPERVISOR_LOGIN, SUPERVISOR_PASSWORD, 'supervisor');
  assert(supervisor.body.permissions.includes('Production.Runs.Write'), 'supervisor runs write');
  assert(!supervisor.body.permissions.includes('Production.Releases.Manage'),
    'supervisor must not hold Production.Releases.Manage');
  const qa = await createRoleUser('Auntie Akos', QA_LOGIN, QA_PASSWORD, 'qa');
  assert(qa.body.permissions.includes('Production.Releases.Manage'), 'qa releases manage');
  assert(qa.body.permissions.includes('Production.Batches.Read'), 'qa batches read');
  assert(!qa.body.permissions.includes('Production.Runs.Write'),
    'qa must not hold Production.Runs.Write');
  console.log('PASS QA role gates and QA-only grants');

  const run = await call(base, productionRoute('/runs'), {
    method: 'POST',
    session: supervisor,
    csrf: supervisor.csrf,
    body: runBody(),
  });
  assertEqual(run.status, 201, 'create R-0411 status');
  const issue = await call(base, productionRoute('/runs/R-0411/issues'), {
    method: 'POST',
    session: supervisor,
    csrf: supervisor.csrf,
    body: issueBody(),
  });
  assertEqual(issue.status, 201, 'issue MI-1201-1 status');
  const cost = await call(base, productionRoute('/runs/R-0411/cost-lines'), {
    method: 'POST',
    session: supervisor,
    csrf: supervisor.csrf,
    body: { kind: 'other', quantity: 1, unit: 'lump_sum', rateMinor: 52740, currency: 'GHS' },
  });
  assertEqual(cost.status, 201, 'cost line status');
  for (const stage of ['treated', 'filled', 'sealed', 'packed', 'submit']) {
    const moved = await call(base, productionRoute(`/runs/R-0411/${stage}`), {
      method: 'POST',
      session: supervisor,
      csrf: supervisor.csrf,
    });
    assertEqual(moved.status, 200, `R-0411 ${stage} status`);
  }
  const waiting = await call(base, productionRoute('/runs/R-0411'), { session: qa });
  assertEqual(waiting.body.status, 'qa_hold', 'R-0411 awaiting QA');
  assertEqual(waiting.body.totalCostMinor, 273840, 'R-0411 run cost');
  assertEqual(waiting.body.costPerGoodBagMinor, 560, 'R-0411 batch cost each');
  assertEqual(waiting.body.qaDecision, null, 'R-0411 has no QA decision yet');

  const supervisorSpec = await call(base, productionRoute('/qc-specs'), {
    method: 'POST',
    session: supervisor,
    csrf: supervisor.csrf,
    body: {
      productSku: 'SACHET-BAG',
      code: 'SACHET-01',
      name: 'Sachet 500 ml QC spec',
      tests: specTests(),
    },
  });
  assertState(supervisorSpec, 403, 'Access · not permitted', 'supervisor cannot write a QC spec');
  const ownerSpec = await call(base, productionRoute('/qc-specs'), {
    method: 'POST',
    session: owner,
    csrf: owner.csrf,
    body: {
      productSku: 'SACHET-BAG',
      code: 'SACHET-01',
      name: 'Sachet 500 ml QC spec',
      tests: specTests(),
    },
  });
  assertState(ownerSpec, 403, 'Access · not permitted', 'owner cannot write a QC spec');

  const noCsrfSpec = await call(base, productionRoute('/qc-specs'), {
    method: 'POST',
    session: qa,
    body: {
      productSku: 'SACHET-BAG',
      code: 'SACHET-01',
      name: 'Sachet 500 ml QC spec',
      tests: specTests(),
    },
  });
  assertState(noCsrfSpec, 403, 'Access · not permitted', 'QC spec without CSRF');
  const badSpecJson = await call(base, productionRoute('/qc-specs'), {
    method: 'POST',
    session: qa,
    csrf: qa.csrf,
    body: '{',
  });
  assertState(badSpecJson, 400, 'QC spec · unreadable', 'QC spec malformed JSON');
  const noGateSpec = await call(base, productionRoute('/qc-specs'), {
    method: 'POST',
    session: qa,
    csrf: qa.csrf,
    body: {
      productSku: 'SACHET-BAG',
      code: 'SACHET-01',
      name: 'Sachet 500 ml QC spec',
      tests: specTests().filter((test) => test.block === 'micro'),
    },
  });
  assertState(noGateSpec, 422, 'QC spec · gate required', 'QC spec without a gate');

  const emptySpecs = await call(base, productionRoute('/qc-specs'), { session: qa });
  assertEqual(emptySpecs.status, 200, 'empty QC spec list status');
  assertEqual(emptySpecs.body.total, 0, 'empty QC spec total');
  const spec = await call(base, productionRoute('/qc-specs'), {
    method: 'POST',
    session: qa,
    csrf: qa.csrf,
    body: {
      productSku: 'SACHET-BAG',
      code: 'SACHET-01',
      name: 'Sachet 500 ml QC spec',
      tests: specTests(),
    },
  });
  assertEqual(spec.status, 201, 'create QC spec status');
  assertEqual(spec.body.code, 'SACHET-01', 'QC spec code');
  assertEqual(spec.body.productSku, 'SACHET-BAG', 'QC spec product sku');
  assertEqual(spec.body.tests.length, 13, 'QC spec test count');
  assertEqual(spec.body.tests[0].block, 'gate', 'first test is a gate');
  assertEqual(spec.body.tests[10].incubationHours, 24, 'first culture hours');
  assertEqual(spec.body.tests[12].incubationHours, 72, 'heterotroph hours');
  const duplicateSpec = await call(base, productionRoute('/qc-specs'), {
    method: 'POST',
    session: qa,
    csrf: qa.csrf,
    body: {
      productSku: 'SACHET-BAG',
      code: 'SACHET-02',
      name: 'Second plan',
      tests: specTests(),
    },
  });
  assertState(duplicateSpec, 409, 'QC spec · exists', 'one QC spec per product');
  const specsList = await call(base, productionRoute('/qc-specs?product=SACHET-BAG'), { session: qa });
  assertEqual(specsList.status, 200, 'QC spec list status');
  assertEqual(specsList.body.total, 1, 'QC spec list total');
  const specGet = await call(base, productionRoute(`/qc-specs/${spec.body.id}`), { session: owner });
  assertEqual(specGet.status, 200, 'QC spec get status');
  const missingSpec = await call(base, productionRoute('/qc-specs/999'), { session: owner });
  assertState(missingSpec, 404, 'QC spec · not found', 'missing QC spec');

  const reasons = await call(base, productionRoute('/qa-reasons'), { session: supervisor });
  assertEqual(reasons.status, 200, 'QA reasons status');
  assertEqual(reasons.body.total, 5, 'QA reasons total');
  assertEqual(
    reasons.body.items.map((item) => item.label).join('|'),
    'Seal leak|Underfill|Turbidity|Coliform|Weight below spec',
    'QA reasons labels',
  );
  console.log('PASS QC spec gates, culture tests, duplicate refusal and QA reasons');

  const supervisorRelease = await call(base, productionRoute('/runs/R-0411/release'), {
    method: 'POST',
    session: supervisor,
    csrf: supervisor.csrf,
    body: releaseBody(),
  });
  assertState(supervisorRelease, 403, 'Access · not permitted', 'supervisor cannot release');
  const ownerHold = await call(base, productionRoute('/runs/R-0411/hold'), {
    method: 'POST',
    session: owner,
    csrf: owner.csrf,
    body: holdBody(),
  });
  assertState(ownerHold, 403, 'Access · not permitted', 'owner cannot hold');
  const qaCreateRun = await call(base, productionRoute('/runs'), {
    method: 'POST',
    session: qa,
    csrf: qa.csrf,
    body: runBody(),
  });
  assertState(qaCreateRun, 403, 'Access · not permitted', 'QA cannot post a production run');
  const noDecision = await call(base, productionRoute('/runs/R-0411/release'), { session: qa });
  assertState(noDecision, 404, 'QA decision · not found', 'no QA decision yet');

  const noCsrfRelease = await call(base, productionRoute('/runs/R-0411/release'), {
    method: 'POST',
    session: qa,
    body: releaseBody(),
  });
  assertState(noCsrfRelease, 403, 'Access · not permitted', 'release without CSRF');
  const badReleaseJson = await call(base, productionRoute('/runs/R-0411/release'), {
    method: 'POST',
    session: qa,
    csrf: qa.csrf,
    body: '{',
  });
  assertState(badReleaseJson, 400, 'QA release · unreadable', 'release malformed JSON');
  const wrongSpec = await call(base, productionRoute('/runs/R-0411/release'), {
    method: 'POST',
    session: qa,
    csrf: qa.csrf,
    body: { ...releaseBody(), qcSpecCode: 'BOTTLED-01' },
  });
  assertState(wrongSpec, 422, 'QA decision · spec mismatch', 'release wrong spec');
  const futureSample = await call(base, productionRoute('/runs/R-0411/release'), {
    method: 'POST',
    session: qa,
    csrf: qa.csrf,
    body: { ...releaseBody(), sampleTakenAt: '2030-01-01T09:00:00Z' },
  });
  assertState(futureSample, 422, 'QA decision · sample taken in future', 'release future sample');
  const failedGate = await call(base, productionRoute('/runs/R-0411/release'), {
    method: 'POST',
    session: qa,
    csrf: qa.csrf,
    body: releaseBody(heldChecks()),
  });
  assertState(failedGate, 422, 'QA decision · gate failed', 'release with a failed gate');
  const missingMicro = await call(base, productionRoute('/runs/R-0411/release'), {
    method: 'POST',
    session: qa,
    csrf: qa.csrf,
    body: releaseBody(validChecks().filter((check) => check.code !== 'e_coli')),
  });
  assertState(missingMicro, 422, 'QA decision · micro missing', 'release missing culture test');

  const released = await call(base, productionRoute('/runs/R-0411/release'), {
    method: 'POST',
    session: qa,
    csrf: qa.csrf,
    body: releaseBody(),
  });
  assertEqual(released.status, 201, 'release status');
  assertEqual(released.body.result, 'released', 'release result');
  assertEqual(released.body.status, 'released', 'release run status');
  assertEqual(released.body.qcSpecCode, 'SACHET-01', 'release spec code');
  assertEqual(released.body.checks.length, 13, 'release checks count');
  assertEqual(released.body.microPending, true, 'release micro pending');
  const expectedExpiry = addDays(released.body.decidedAt.slice(0, 10), 90);
  assertEqual(released.body.expiryDate, expectedExpiry, 'release expiry stamp');
  const releasedBy = released.body.decidedBy;
  assertEqual(releasedBy, 'Auntie Akos', 'release actor');
  const expectedDue = new Date(new Date(released.body.sampleTakenAt).getTime() + 24 * 3600 * 1000).toISOString();
  assertEqual(new Date(released.body.microDueAt).toISOString(), expectedDue, 'release micro due');
  const fillCheck = released.body.checks.find((check) => check.code === 'fill_volume');
  assertEqual(fillCheck.limit, '500 ± 10 ml', 'release fill limit');
  assertEqual(fillCheck.result, '498–502 ml', 'release fill reading');
  assertEqual(fillCheck.dueAt, null, 'gate has no due time');
  const coliformCheck = released.body.checks.find((check) => check.code === 'total_coliform');
  assertEqual(coliformCheck.outcome, 'pending', 'culture pending');
  assert(new Date(coliformCheck.dueAt).toISOString() === expectedDue, 'culture due at sample + 24h');

  const releasedRun = await call(base, productionRoute('/runs/R-0411'), { session: qa });
  assertEqual(releasedRun.body.status, 'released', 'run status released');
  assertEqual(releasedRun.body.expiryDate, expectedExpiry, 'run expiry stamped');
  assertEqual(releasedRun.body.qaDecision.id, released.body.id, 'run carries QA decision');
  assertEqual(releasedRun.body.transitions.length, 7, 'run transition history includes release');
  const storedDecision = await call(base, productionRoute('/runs/R-0411/release'), { session: qa });
  assertEqual(storedDecision.status, 200, 'get release decision status');
  assertEqual(storedDecision.body.id, released.body.id, 'get release decision id');

  const correction = await call(base, productionRoute(`/qc-specs/${spec.body.id}/corrections`), {
    method: 'POST',
    session: qa,
    csrf: qa.csrf,
    body: {
      tests: specTests('500 ± 5 ml'),
      note: 'Tightened the fill limit after the review',
    },
  });
  assertEqual(correction.status, 200, 'correct QC spec status');
  assertEqual(correction.body.tests[0].limit, '500 ± 5 ml', 'corrected fill limit');
  assertEqual(correction.body.correctionNote, 'Tightened the fill limit after the review', 'correction note');
  const snapshot = await call(base, productionRoute('/runs/R-0411/release'), { session: qa });
  assertEqual(
    snapshot.body.checks.find((check) => check.code === 'fill_volume').limit,
    '500 ± 10 ml',
    'signed decision keeps its snapshot',
  );
  const missingNote = await call(base, productionRoute(`/qc-specs/${spec.body.id}/corrections`), {
    method: 'POST',
    session: qa,
    csrf: qa.csrf,
    body: { tests: specTests(), note: ' ' },
  });
  assertState(missingNote, 422, 'QC spec · correction note required', 'correction without a note');
  console.log('PASS release gates, culture queue, expiry stamp and decision snapshot');

  const releaseAgain = await call(base, productionRoute('/runs/R-0411/release'), {
    method: 'POST',
    session: qa,
    csrf: qa.csrf,
    body: releaseBody(),
  });
  assertState(releaseAgain, 422, 'QA release · status invalid', 'release a released run');
  const missingHoldReason = await call(base, productionRoute('/runs/R-0411/hold'), {
    method: 'POST',
    session: qa,
    csrf: qa.csrf,
    body: holdBody(' '),
  });
  assertState(missingHoldReason, 422, 'QA hold · reason required', 'hold without a reason');
  const unknownHoldReason = await call(base, productionRoute('/runs/R-0411/hold'), {
    method: 'POST',
    session: qa,
    csrf: qa.csrf,
    body: holdBody('not_a_reason'),
  });
  assertState(unknownHoldReason, 422, 'QA hold · reason invalid', 'hold unknown reason');

  const held = await call(base, productionRoute('/runs/R-0411/hold'), {
    method: 'POST',
    session: qa,
    csrf: qa.csrf,
    body: holdBody('turbidity', heldChecks()),
  });
  assertEqual(held.status, 201, 'hold status');
  assertEqual(held.body.result, 'held', 'hold result');
  assertEqual(held.body.status, 'held', 'hold status field');
  assertEqual(held.body.reasonCode, 'turbidity', 'hold reason code');
  assertEqual(held.body.reasonLabel, 'Turbidity', 'hold reason label');
  assertEqual(held.body.expiryDate, expectedExpiry, 'hold preserves stamped expiry');
  const heldTurbidity = held.body.checks.find((check) => check.code === 'turbidity');
  assertEqual(heldTurbidity.outcome, 'fail', 'held gate outcome');
  assertEqual(heldTurbidity.result, '6.2 NTU', 'held gate reading');
  const heldRun = await call(base, productionRoute('/runs/R-0411'), { session: qa });
  assertEqual(heldRun.body.status, 'held', 'run status held');
  const heldFilter = await call(base, productionRoute('/runs?status=held'), { session: qa });
  assertEqual(heldFilter.body.total, 1, 'held run filter');

  const releasedFromHeld = await call(base, productionRoute('/runs/R-0411/release'), {
    method: 'POST',
    session: qa,
    csrf: qa.csrf,
    body: releaseBody(),
  });
  assertEqual(releasedFromHeld.status, 201, 'release from held status');
  assertEqual(releasedFromHeld.body.result, 'released', 'release from held result');
  const heldAgain = await call(base, productionRoute('/runs/R-0411/hold'), {
    method: 'POST',
    session: qa,
    csrf: qa.csrf,
    body: holdBody('coliform'),
  });
  assertEqual(heldAgain.status, 201, 'hold released run status');
  assertEqual(heldAgain.body.reasonLabel, 'Coliform', 'second hold reason label');
  const rejected = await call(base, productionRoute('/runs/R-0411/reject'), {
    method: 'POST',
    session: qa,
    csrf: qa.csrf,
    body: { ...holdBody('weight'), note: 'Weight below spec after re-test' },
  });
  assertEqual(rejected.status, 201, 'reject status');
  assertEqual(rejected.body.result, 'rejected', 'reject result');
  assertEqual(rejected.body.reasonCode, 'weight', 'reject reason code');
  assertEqual(rejected.body.reasonLabel, 'Weight below spec', 'reject reason label');
  assertEqual(rejected.body.note, 'Weight below spec after re-test', 'reject note');
  assertEqual(rejected.body.expiryDate, expectedExpiry, 'reject preserves expiry');
  const rejectedRun = await call(base, productionRoute('/runs/R-0411'), { session: qa });
  assertEqual(rejectedRun.body.status, 'rejected', 'run status rejected');
  assertEqual(rejectedRun.body.transitions.length, 11, 'QA transition history length');
  assertEqual(rejectedRun.body.qaDecision.id, rejected.body.id, 'latest QA decision is reject');
  const rejectedFilter = await call(base, productionRoute('/runs?status=rejected'), { session: qa });
  assertEqual(rejectedFilter.body.total, 1, 'rejected run filter');
  const finalRelease = await call(base, productionRoute('/runs/R-0411/release'), {
    method: 'POST',
    session: qa,
    csrf: qa.csrf,
    body: releaseBody(),
  });
  assertState(finalRelease, 422, 'QA release · status invalid', 'release a rejected run');
  console.log('PASS hold, release-from-held, reject and QA-only transition refusals');

  const health = await call(base, `/api/v1/tenants/${SHOP_CODE}/health`);
  assertEqual(health.status, 200, 'health status');
  assertEqual(health.body.schema.applied, 29, 'schema applied');
  assertEqual(health.body.schema.pending, 0, 'schema pending');
  assertEqual(health.body.schema.latest, '0029 · ops request errors', 'schema latest');
  assertEqual(health.body.storage.tables, 97, 'schema tables');
  console.log(
    `PASS QA health · schema ${health.body.schema.applied}/${health.body.schema.pending}`
      + ` · ${health.body.storage.tables} tables · SQLite ${Math.round(health.body.storage.sqliteBytes / 1024)} KB`,
  );

  console.log('QA SMOKE PASS');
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
