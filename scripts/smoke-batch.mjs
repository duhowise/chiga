#!/usr/bin/env node
// W2-04 runtime smoke: batch snapshot at QA release, allocation lineage and
// custody partition, recall raise with value identity, notice outcomes and
// refusals through a fresh local workerd.
//
// Usage:
//   node scripts/smoke-batch.mjs
//   CHIGA_BATCH_URL=http://127.0.0.1:8799 node scripts/smoke-batch.mjs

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

function dispatchRoute(suffix = '') {
  return tenantRoute(`/dispatch${suffix}`);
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

function customerBody(code, name, phone) {
  return {
    code,
    name,
    area: 'Ashaiman',
    phone,
    type: 'retailer',
    tier: 'retail',
    creditLimitMinor: 0,
    creditDays: 0,
  };
}

function specTests() {
  return [
    { code: 'fill_volume', name: 'Fill volume', method: 'gravimetric · 10 bags at 10/50/90 %', limit: '500 ± 10 ml', block: 'gate' },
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

function releaseBody() {
  return {
    sampleRef: 'LAB-2026-1201-01',
    sampleTakenAt: '2026-12-01T12:05:00Z',
    qcSpecCode: 'SACHET-01',
    checks: validChecks(),
  };
}

function runBody(runNo, batchCode, machine, shift) {
  return {
    runNo,
    batchCode,
    businessDate: '2026-12-01',
    machine,
    shift,
    operator: 'Yaw Mensah',
    productSku: 'SACHET-BAG',
    waterSource: 'borehole',
    waterDrawnLitres: 7335,
    bagsProduced: 495,
    bagsRejected: 6,
    rejects: [{ code: 'seal_leak', bags: 6 }],
  };
}

function issueBody(runNo, machine) {
  return {
    docNo: `MI-${runNo}`,
    fromLocation: 'depot',
    toLocation: `production:${machine}`,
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

function addDays(dateText, days) {
  const date = new Date(`${dateText}T00:00:00Z`);
  date.setUTCDate(date.getUTCDate() + days);
  return date.toISOString().slice(0, 10);
}

function findCheck(checks, label) {
  const check = checks.find((item) => item.label === label);
  assert(check, `missing check ${label} in ${JSON.stringify(checks.map((item) => item.label))}`);
  return check;
}

async function main() {
  let base = process.env.CHIGA_BATCH_URL?.replace(/\/$/, '') ?? null;
  if (!base) {
    const port = await freePort();
    persistDir = await mkdtemp(path.join(tmpdir(), 'chiga-batch-smoke-'));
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

  const anonymousBatches = await call(base, productionRoute('/batches'));
  assertState(anonymousBatches, 401, 'Session · signed out', 'anonymous batches');
  const anonymousRecall = await call(base, productionRoute('/recalls/RC-0001'));
  assertState(anonymousRecall, 401, 'Session · signed out', 'anonymous recall');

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
      body: { value, effectiveFrom: '2026-11-01' },
    });
    assertEqual(response.status, 200, `put setting ${key} status`);
  }

  await putSetting('production.film.grams_per_bag', '60.0');
  await putSetting('production.film.tolerance.percent', '2.0');

  for (const customer of [
    ['C-014', 'Maame Serwaa Provisions', '0244 000 010'],
    ['C-002', 'Golden Spoon Chop Bar', '0244 000 011'],
    ['C-003', 'Kiosk Ama', '0244 000 012'],
    ['C-004', 'Alhaji Fuseini', null],
  ]) {
    const made = await call(base, dispatchRoute('/customers'), {
      method: 'POST',
      session: owner,
      csrf: owner.csrf,
      body: customerBody(customer[0], customer[1], customer[2]),
    });
    assertEqual(made.status, 201, `create customer ${customer[0]} status`);
  }
  console.log('PASS owner creates customers for the notice register');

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
  const qa = await createRoleUser('Auntie Akos', QA_LOGIN, QA_PASSWORD, 'qa');
  assert(supervisor.body.permissions.includes('Production.Runs.Write'), 'supervisor runs write');
  assert(!supervisor.body.permissions.includes('Production.Releases.Manage'),
    'supervisor must not hold Production.Releases.Manage');
  assert(qa.body.permissions.includes('Production.Releases.Manage'), 'qa releases manage');
  assert(!qa.body.permissions.includes('Production.Runs.Write'), 'qa must not hold Production.Runs.Write');
  assert(!owner.body.permissions.includes('Production.Runs.Write'), 'owner must not hold Production.Runs.Write');
  console.log('PASS batch role gates');

  const qcSpec = await call(base, productionRoute('/qc-specs'), {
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
  assertEqual(qcSpec.status, 201, 'QC spec status');

  async function createAndRelease(runNo, batchCode, machine, shift, costLine) {
    const run = await call(base, productionRoute('/runs'), {
      method: 'POST',
      session: supervisor,
      csrf: supervisor.csrf,
      body: runBody(runNo, batchCode, machine, shift),
    });
    assertEqual(run.status, 201, `create ${runNo} status`);
    const issue = await call(base, productionRoute(`/runs/${runNo}/issues`), {
      method: 'POST',
      session: supervisor,
      csrf: supervisor.csrf,
      body: issueBody(runNo, machine),
    });
    assertEqual(issue.status, 201, `issue ${runNo} status`);
    const cost = await call(base, productionRoute(`/runs/${runNo}/cost-lines`), {
      method: 'POST',
      session: supervisor,
      csrf: supervisor.csrf,
      body: { kind: 'other', quantity: 1, unit: 'lump_sum', rateMinor: costLine, currency: 'GHS' },
    });
    assertEqual(cost.status, 201, `cost line ${runNo} status`);
    for (const stage of ['treated', 'filled', 'sealed', 'packed', 'submit']) {
      const moved = await call(base, productionRoute(`/runs/${runNo}/${stage}`), {
        method: 'POST',
        session: supervisor,
        csrf: supervisor.csrf,
      });
      assertEqual(moved.status, 200, `${runNo} ${stage} status`);
    }
    const released = await call(base, productionRoute(`/runs/${runNo}/release`), {
      method: 'POST',
      session: qa,
      csrf: qa.csrf,
      body: releaseBody(),
    });
    assertEqual(released.status, 201, `release ${runNo} status`);
    assertEqual(released.body.status, 'released', `release ${runNo} result`);
    return released.body;
  }

  const releaseA = await createAndRelease('R-0411', 'B-0412-A', 'M-01', 'A', 52740);
  const expectedExpiryA = addDays(releaseA.decidedAt.slice(0, 10), 90);
  assertEqual(releaseA.expiryDate, expectedExpiryA, 'R-0411 expiry');

  const batches = await call(base, productionRoute('/batches'), { session: qa });
  assertEqual(batches.status, 200, 'list batches status');
  assertEqual(batches.body.total, 1, 'batch total');
  const batchA = batches.body.items[0];
  assertEqual(batchA.code, 'B-0412-A', 'batch code');
  assertEqual(batchA.runNo, 'R-0411', 'batch run');
  assertEqual(batchA.goodBags, 489, 'batch good bags');
  assertEqual(batchA.costPerGoodBagMinor, 560, 'batch cost per bag');
  assertEqual(batchA.currency, 'GHS', 'batch currency');
  assertEqual(batchA.expiryDate, expectedExpiryA, 'batch expiry');
  assertEqual(batchA.shelfLifeDays, 90, 'batch shelf life');
  assertEqual(batchA.filmLot, 'FL-2026-118', 'batch film lot');
  assertEqual(batchA.releasedBy, 'Auntie Akos', 'batch released by');
  assertEqual(batchA.recalled, false, 'batch recalled');
  assertEqual(batchA.recallNo, null, 'batch recall no');

  const missingBatch = await call(base, productionRoute('/batches/B-9999'), { session: qa });
  assertState(missingBatch, 404, 'Batch · not found', 'missing batch');

  const allocationRoute = (batchCode = 'B-0412-A') =>
    productionRoute(`/batches/${encodeURIComponent(batchCode)}/allocations`);
  const recallRoute = (batchCode = 'B-0412-A') =>
    productionRoute(`/batches/${encodeURIComponent(batchCode)}/recalls`);

  const anonymousAlloc = await call(base, allocationRoute(), {
    method: 'POST',
    body: { kind: 'wasted', bags: 1 },
  });
  assertState(anonymousAlloc, 401, 'Session · signed out', 'anonymous allocation');
  const ownerAlloc = await call(base, allocationRoute(), {
    method: 'POST',
    session: owner,
    csrf: owner.csrf,
    body: { kind: 'wasted', bags: 1 },
  });
  assertState(ownerAlloc, 403, 'Access · not permitted', 'owner allocation');
  const qaAlloc = await call(base, allocationRoute(), {
    method: 'POST',
    session: qa,
    csrf: qa.csrf,
    body: { kind: 'wasted', bags: 1 },
  });
  assertState(qaAlloc, 403, 'Access · not permitted', 'qa allocation');
  const noCsrfAlloc = await call(base, allocationRoute(), {
    method: 'POST',
    session: supervisor,
    body: { kind: 'wasted', bags: 1 },
  });
  assertState(noCsrfAlloc, 403, 'Access · not permitted', 'allocation without CSRF');
  const malformedAlloc = await call(base, allocationRoute(), {
    method: 'POST',
    session: supervisor,
    csrf: supervisor.csrf,
    body: '{',
  });
  assertState(malformedAlloc, 400, 'Batch allocation · unreadable', 'malformed allocation');

  async function allocate(body, label) {
    const response = await call(base, allocationRoute(), {
      method: 'POST',
      session: supervisor,
      csrf: supervisor.csrf,
      body,
    });
    assertEqual(response.status, 201, `${label} status`);
    return response.body;
  }

  const delivered = (customerCode, tripNo, stopSeq, bags, documents, valueMinor, plate = 'GT-4521-24', rider = 'Musah') => ({
    kind: 'delivered',
    bags,
    tripNo,
    stopSeq,
    customerCode,
    vehiclePlate: plate,
    riderName: rider,
    documents,
    valueMinor,
  });
  const first = await allocate(delivered('C-014', 'T-1201-A', 1, 190, 'SR-1201-A01', 228000), 'allocation 1');
  assertEqual(first.kind, 'delivered', 'allocation 1 kind');
  assertEqual(first.customerName, 'Maame Serwaa Provisions', 'allocation 1 customer snapshot');
  assertEqual(first.createdBy, 'Yaw Mensah', 'allocation 1 created by');
  assertEqual(first.bags, 190, 'allocation 1 bags');
  await allocate(delivered('C-014', 'T-1201-A', 2, 134, 'SR-1201-A02', 160800), 'allocation 2');
  await allocate(delivered('C-002', 'T-1201-A', 3, 110, 'SR-1201-A03', 132000), 'allocation 3');
  await allocate(delivered('C-004', 'T-1201-B', 1, 25, 'SR-1201-B01', 30000, 'GT-8832-22', 'Kofi'), 'allocation 4');
  await allocate({
    kind: 'unsold_return',
    bags: 30,
    tripNo: 'T-1201-B',
    stopSeq: 2,
    customerCode: 'C-003',
    vehiclePlate: 'GT-8832-22',
    riderName: 'Kofi',
    documents: 'skipped · no document',
  }, 'allocation 5');

  const duplicateStop = await call(base, allocationRoute(), {
    method: 'POST',
    session: supervisor,
    csrf: supervisor.csrf,
    body: delivered('C-014', 'T-1201-A', 1, 1, 'SR-dup', 1200),
  });
  assertState(duplicateStop, 409, 'Batch allocation · stop exists', 'duplicate stop allocation');
  const badKind = await call(base, allocationRoute(), {
    method: 'POST',
    session: supervisor,
    csrf: supervisor.csrf,
    body: { kind: 'teleported', bags: 1 },
  });
  assertState(badKind, 422, 'Batch allocation · kind invalid', 'bad allocation kind');
  const missingCustomer = await call(base, allocationRoute(), {
    method: 'POST',
    session: supervisor,
    csrf: supervisor.csrf,
    body: delivered('C-999', 'T-1201-A', 9, 1, 'SR-x', 1200),
  });
  assertState(missingCustomer, 422, 'Batch allocation · customer not found', 'unknown allocation customer');
  const tooMany = await call(base, allocationRoute(), {
    method: 'POST',
    session: supervisor,
    csrf: supervisor.csrf,
    body: { kind: 'wasted', bags: 1 },
  });
  assertState(tooMany, 422, 'Batch allocation · exceeds good bags', 'allocation exceeds good bags');
  console.log('PASS allocation lineage, partition budget and refusals');

  let trace = await call(base, productionRoute('/batches/B-0412-A'), { session: qa });
  assertEqual(trace.status, 200, 'trace before recall status');
  assertEqual(trace.body.code, 'B-0412-A', 'trace code');
  assertEqual(trace.body.runNo, 'R-0411', 'trace run');
  assertEqual(trace.body.machine, 'M-01', 'trace machine');
  assertEqual(trace.body.shift, 'A', 'trace shift');
  assertEqual(trace.body.operator, 'Yaw Mensah', 'trace operator');
  assertEqual(trace.body.goodBags, 489, 'trace good bags');
  assertEqual(trace.body.costPerGoodBagMinor, 560, 'trace cpgb');
  assertEqual(trace.body.batchValueMinor, 273840, 'trace batch value');
  assertEqual(trace.body.filmLot, 'FL-2026-118', 'trace film lot');
  assertEqual(trace.body.runStatus, 'released', 'trace run status');
  assertEqual(trace.body.recalled, false, 'trace recalled');
  assertEqual(trace.body.recall, null, 'trace recall');
  assertEqual(trace.body.disposition.delivered, 459, 'trace delivered');
  assertEqual(trace.body.disposition.unsoldReturns, 30, 'trace unsold returns');
  assertEqual(trace.body.disposition.onVehicle, 0, 'trace on vehicle');
  assertEqual(trace.body.disposition.undispatched, 0, 'trace undispatched');
  assertEqual(trace.body.disposition.wasted, 0, 'trace wasted');
  assertEqual(trace.body.disposition.depot, 30, 'trace depot');
  assertEqual(trace.body.disposition.quarantine, 0, 'trace quarantine');
  assertEqual(trace.body.rows.length, 5, 'trace rows');
  assertEqual(trace.body.totals.stops, 5, 'trace stops');
  assertEqual(trace.body.totals.trips, 2, 'trace trips');
  assertEqual(trace.body.totals.vehicles, 2, 'trace vehicles');
  assertEqual(trace.body.totals.documents, 4, 'trace documents');
  assertEqual(trace.body.totals.servedStops, 4, 'trace served stops');
  assertEqual(trace.body.totals.skippedStops, 1, 'trace skipped stops');
  assertEqual(trace.body.totals.deliveredBags, 459, 'trace delivered bags');
  assertEqual(trace.body.totals.returnedBags, 30, 'trace returned bags');
  assertEqual(trace.body.totals.valueMinor, 550800, 'trace value minor');
  assert(findCheck(trace.body.checks, 'Check · 459 + 30 + 0 + 0 + 0 = 489').holds, 'trace partition check');
  assert(findCheck(trace.body.checks, 'Check · 4 served + 1 skipped = 5 stops').holds, 'trace served/skipped check');
  assert(findCheck(trace.body.checks, 'Check · 4 documents = 4 served stops').holds, 'trace documents check');
  const listByRun = await call(base, productionRoute('/batches?run=R-0411'), { session: qa });
  assertEqual(listByRun.body.total, 1, 'batch filter run');

  const ownerRecall = await call(base, recallRoute(), {
    method: 'POST',
    session: owner,
    csrf: owner.csrf,
    body: { reason: 'Coliform after release' },
  });
  assertState(ownerRecall, 403, 'Access · not permitted', 'owner recall');
  const supervisorRecall = await call(base, recallRoute(), {
    method: 'POST',
    session: supervisor,
    csrf: supervisor.csrf,
    body: { reason: 'Coliform after release' },
  });
  assertState(supervisorRecall, 403, 'Access · not permitted', 'supervisor recall');
  const noCsrfRecall = await call(base, recallRoute(), {
    method: 'POST',
    session: qa,
    body: { reason: 'Coliform after release' },
  });
  assertState(noCsrfRecall, 403, 'Access · not permitted', 'recall without CSRF');
  const malformedRecall = await call(base, recallRoute(), {
    method: 'POST',
    session: qa,
    csrf: qa.csrf,
    body: '{',
  });
  assertState(malformedRecall, 400, 'Recall · unreadable', 'malformed recall');
  const missingReason = await call(base, recallRoute(), {
    method: 'POST',
    session: qa,
    csrf: qa.csrf,
    body: { reason: ' ' },
  });
  assertState(missingReason, 422, 'Recall · reason required', 'recall missing reason');

  const raised = await call(base, recallRoute(), {
    method: 'POST',
    session: qa,
    csrf: qa.csrf,
    body: { reason: 'Coliform after release' },
  });
  assertEqual(raised.status, 201, 'raise recall status');
  const recall = raised.body;
  assertEqual(recall.recallNo, 'RC-0001', 'recall number');
  assertEqual(recall.batchCode, 'B-0412-A', 'recall batch');
  assertEqual(recall.batchExpiryDate, expectedExpiryA, 'recall batch expiry');
  assertEqual(recall.reason, 'Coliform after release', 'recall reason');
  assertEqual(recall.status, 'open', 'recall status');
  assertEqual(recall.goodBags, 489, 'recall good bags');
  assertEqual(recall.deliveredBags, 459, 'recall delivered');
  assertEqual(recall.depotBags, 30, 'recall depot');
  assertEqual(recall.vehicleBags, 0, 'recall vehicle');
  assertEqual(recall.quarantinedBags, 0, 'recall quarantined');
  assertEqual(recall.wastedBags, 0, 'recall wasted');
  assertEqual(recall.costPerGoodBagMinor, 560, 'recall cpgb');
  assertEqual(recall.currency, 'GHS', 'recall currency');
  assertEqual(recall.valueMinor, 273840, 'recall value');
  assertEqual(recall.raisedBy, 'Auntie Akos', 'recall raised by');
  assertEqual(recall.closedAt, null, 'recall closed at');
  assertEqual(recall.custody.length, 4, 'recall custody rows');
  assertEqual(recall.custody[0].custody, 'Delivered to customers', 'recall custody 1');
  assertEqual(recall.custody[0].bags, 459, 'recall custody 1 bags');
  assertEqual(recall.custody[0].valueMinor, 257040, 'recall custody 1 value');
  assertEqual(recall.custody[0].action, 'notify the stop', 'recall custody 1 action');
  assertEqual(recall.custody[0].stockMovement, 'no', 'recall custody 1 movement');
  assertEqual(recall.custody[1].custody, 'In the depot', 'recall custody 2');
  assertEqual(recall.custody[1].bags, 30, 'recall custody 2 bags');
  assertEqual(recall.custody[1].valueMinor, 16800, 'recall custody 2 value');
  assertEqual(recall.custody[1].action, 'quarantine', 'recall custody 2 action');
  assertEqual(recall.custody[1].stockMovement, 'yes · zero delta', 'recall custody 2 movement');
  assertEqual(recall.custody[2].custody, 'On a vehicle', 'recall custody 3');
  assertEqual(recall.custody[3].custody, 'Already quarantined', 'recall custody 4');
  assert(findCheck(recall.checks, 'Check · 459 + 30 = 489 good bags').holds, 'recall partition check');
  const valueCheck = findCheck(recall.checks, 'Check · 489 bags × 5.60 = 2,738.40');
  assertEqual(valueCheck.value, '2,738.40', 'recall value check');
  assertEqual(valueCheck.holds, true, 'recall value holds');
  assertEqual(recall.pendingStops, 4, 'recall pending stops');
  console.log('PASS recall raise, custody snapshot, value identity and role gates');

  const duplicateRecall = await call(base, recallRoute(), {
    method: 'POST',
    session: qa,
    csrf: qa.csrf,
    body: { reason: 'Coliform after release' },
  });
  assertState(duplicateRecall, 409, 'Recall · already raised', 'duplicate recall');
  const allocationAfterRecall = await call(base, allocationRoute(), {
    method: 'POST',
    session: supervisor,
    csrf: supervisor.csrf,
    body: { kind: 'wasted', bags: 1 },
  });
  assertState(allocationAfterRecall, 422, 'Batch allocation · recalled', 'allocation after recall');
  const fetchedRecall = await call(base, productionRoute('/recalls/RC-0001'), { session: qa });
  assertEqual(fetchedRecall.status, 200, 'get recall status');
  assertEqual(fetchedRecall.body.recallNo, 'RC-0001', 'get recall number');
  const missingRecall = await call(base, productionRoute('/recalls/RC-9999'), { session: qa });
  assertState(missingRecall, 404, 'Recall · not found', 'missing recall');
  trace = await call(base, productionRoute('/batches/B-0412-A'), { session: qa });
  assertEqual(trace.body.recalled, true, 'trace recalled');
  assertEqual(trace.body.recall.recallNo, 'RC-0001', 'trace recall number');
  assert(findCheck(trace.body.checks, 'Check · 0 + 0 + 459 = 459 delivered').holds, 'trace recall strip check');

  const noticesRoute = productionRoute('/recalls/RC-0001/notices');
  const notices = await call(base, noticesRoute, { session: qa });
  assertEqual(notices.status, 200, 'get notices status');
  assertEqual(notices.body.stops, 4, 'notices stops');
  assertEqual(notices.body.bags, 459, 'notices bags');
  assertEqual(notices.body.told, 0, 'notices told');
  assertEqual(notices.body.unreachable, 0, 'notices unreachable');
  assertEqual(notices.body.pending, 4, 'notices pending');
  assertEqual(notices.body.returnedBags, 0, 'notices returned');
  assertEqual(notices.body.writtenOffBags, 0, 'notices written off');
  assertEqual(notices.body.rows.length, 4, 'notices rows');
  const c004 = notices.body.rows.find((row) => row.customerCode === 'C-004');
  assertEqual(c004.phone, null, 'no-phone customer phone');
  assertEqual(c004.state, 'no phone', 'no-phone state');
  assertEqual(c004.action, 'record the visit', 'no-phone action');
  const c014Rows = notices.body.rows.filter((row) => row.customerCode === 'C-014');
  assertEqual(c014Rows.length, 2, 'C-014 stops');
  assert(c014Rows.every((row) => row.state === 'not yet' && row.action === 'record the call'),
    'C-014 pending state');
  assert(findCheck(notices.body.checks, 'Check · 0 told + 4 pending = 4 stops').holds, 'notices stops check');
  assert(findCheck(notices.body.checks, 'Check · 0 told bags + 459 pending bags = 459 delivered').holds,
    'notices bags check');

  const ownerNotice = await call(base, noticesRoute, {
    method: 'POST',
    session: owner,
    csrf: owner.csrf,
    body: { stopId: c014Rows[0].stopId, outcome: 'told' },
  });
  assertState(ownerNotice, 403, 'Access · not permitted', 'owner notice');
  const supervisorNotice = await call(base, noticesRoute, {
    method: 'POST',
    session: supervisor,
    csrf: supervisor.csrf,
    body: { stopId: c014Rows[0].stopId, outcome: 'told' },
  });
  assertState(supervisorNotice, 403, 'Access · not permitted', 'supervisor notice');
  const malformedNotice = await call(base, noticesRoute, {
    method: 'POST',
    session: qa,
    csrf: qa.csrf,
    body: '{',
  });
  assertState(malformedNotice, 400, 'Recall notice · unreadable', 'malformed notice');
  const badNoticeOutcome = await call(base, noticesRoute, {
    method: 'POST',
    session: qa,
    csrf: qa.csrf,
    body: { stopId: c014Rows[0].stopId, outcome: 'shouted' },
  });
  assertState(badNoticeOutcome, 422, 'Recall notice · outcome invalid', 'invalid notice outcome');
  const unknownStop = await call(base, noticesRoute, {
    method: 'POST',
    session: qa,
    csrf: qa.csrf,
    body: { stopId: 999999, outcome: 'told' },
  });
  assertState(unknownStop, 422, 'Recall notice · stop unknown', 'unknown notice stop');
  const toldWithBags = await call(base, noticesRoute, {
    method: 'POST',
    session: qa,
    csrf: qa.csrf,
    body: { stopId: c014Rows[0].stopId, outcome: 'told', bags: 5 },
  });
  assertState(toldWithBags, 422, 'Recall notice · bags not allowed', 'told with bags');

  const told = await call(base, noticesRoute, {
    method: 'POST',
    session: qa,
    csrf: qa.csrf,
    body: { stopId: c014Rows[0].stopId, outcome: 'told', note: 'Spoke to Maame' },
  });
  assertEqual(told.status, 201, 'record told status');
  assertEqual(told.body.state, 'told', 'record told state');
  assertEqual(told.body.action, '—', 'record told action');
  assertEqual(told.body.notedBy, 'Auntie Akos', 'record told noted by');
  assertEqual(told.body.note, 'Spoke to Maame', 'record told note');
  let noticesAfter = await call(base, noticesRoute, { session: qa });
  assertEqual(noticesAfter.body.told, 2, 'told covers both customer stops');
  assertEqual(noticesAfter.body.pending, 2, 'told pending');
  assert(noticesAfter.body.rows.filter((row) => row.customerCode === 'C-014')
    .every((row) => row.state === 'told'), 'both C-014 stops told');

  const c002 = noticesAfter.body.rows.find((row) => row.customerCode === 'C-002');
  const unreachable = await call(base, noticesRoute, {
    method: 'POST',
    session: qa,
    csrf: qa.csrf,
    body: { stopId: c002.stopId, outcome: 'unreachable' },
  });
  assertEqual(unreachable.status, 201, 'record unreachable status');
  assertEqual(unreachable.body.state, 'unreachable', 'record unreachable state');
  assertEqual(unreachable.body.action, 'record the call', 'record unreachable action');
  noticesAfter = await call(base, noticesRoute, { session: qa });
  assertEqual(noticesAfter.body.told, 2, 'notices told after unreachable');
  assertEqual(noticesAfter.body.unreachable, 1, 'notices unreachable count');
  assertEqual(noticesAfter.body.pending, 1, 'notices pending after unreachable');
  assert(findCheck(noticesAfter.body.checks, 'Check · 2 told + 1 unreachable + 1 pending = 4 stops').holds,
    'notices unreachable check');
  assert(findCheck(noticesAfter.body.checks, 'Check · 434 told bags + 25 pending bags = 459 delivered').holds,
    'notices told bags check');

  const returned = await call(base, noticesRoute, {
    method: 'POST',
    session: qa,
    csrf: qa.csrf,
    body: { stopId: c002.stopId, outcome: 'returned', bags: 60, note: '60 returned to depot' },
  });
  assertEqual(returned.status, 201, 'record returned status');
  assertEqual(returned.body.returnedBags, 60, 'record returned bags');
  const writtenOff = await call(base, noticesRoute, {
    method: 'POST',
    session: qa,
    csrf: qa.csrf,
    body: { stopId: c002.stopId, outcome: 'written_off', bags: 50, note: '50 not recoverable' },
  });
  assertEqual(writtenOff.status, 201, 'record written off status');
  assertEqual(writtenOff.body.writtenOffBags, 50, 'record written off bags');
  noticesAfter = await call(base, noticesRoute, { session: qa });
  assertEqual(noticesAfter.body.returnedBags, 60, 'notices returned total');
  assertEqual(noticesAfter.body.writtenOffBags, 50, 'notices written off total');
  const recallAfter = await call(base, productionRoute('/recalls/RC-0001'), { session: qa });
  assertEqual(recallAfter.body.customerReturns, 60, 'recall customer returns');
  assertEqual(recallAfter.body.writtenOff, 50, 'recall written off');
  assertEqual(recallAfter.body.withCustomers, 349, 'recall with customers');
  trace = await call(base, productionRoute('/batches/B-0412-A'), { session: qa });
  assert(findCheck(trace.body.checks, 'Check · 60 + 50 + 349 = 459 delivered').holds,
    'trace recall strip after recovery');

  const tooManyBags = await call(base, noticesRoute, {
    method: 'POST',
    session: qa,
    csrf: qa.csrf,
    body: { stopId: c002.stopId, outcome: 'returned', bags: 1 },
  });
  assertState(tooManyBags, 422, 'Recall notice · bags exceed', 'notice bags exceed');
  const missingBags = await call(base, noticesRoute, {
    method: 'POST',
    session: qa,
    csrf: qa.csrf,
    body: { stopId: c002.stopId, outcome: 'returned' },
  });
  assertState(missingBags, 422, 'Recall notice · bags required', 'notice missing bags');
  const zeroBags = await call(base, noticesRoute, {
    method: 'POST',
    session: qa,
    csrf: qa.csrf,
    body: { stopId: c002.stopId, outcome: 'written_off', bags: 0 },
  });
  assertState(zeroBags, 422, 'Recall notice · bags invalid', 'notice zero bags');
  const longNote = await call(base, noticesRoute, {
    method: 'POST',
    session: qa,
    csrf: qa.csrf,
    body: { stopId: c002.stopId, outcome: 'told', note: 'n'.repeat(201) },
  });
  assertState(longNote, 422, 'Recall notice · note too long', 'notice long note');
  console.log('PASS notice register, customer-wide cover, recovery outcomes and refusals');

  await createAndRelease('R-0412', 'B-0412-B', 'M-02', 'B', 62520);
  const allocateB = await call(base, allocationRoute('B-0412-B'), {
    method: 'POST',
    session: supervisor,
    csrf: supervisor.csrf,
    body: delivered('C-014', 'T-1201-B', 1, 16, 'SR-1201-B08', 19200, 'GT-8832-22', 'Kofi'),
  });
  assertEqual(allocateB.status, 201, 'B allocation status');
  const traceB = await call(base, productionRoute('/batches/B-0412-B'), { session: qa });
  assertEqual(traceB.body.disposition.delivered, 16, 'B trace delivered');
  assertEqual(traceB.body.disposition.undispatched, 473, 'B trace undispatched');
  assertEqual(traceB.body.disposition.depot, 473, 'B trace depot');
  assert(findCheck(traceB.body.checks, 'Check · 16 + 0 + 0 + 473 + 0 = 489').holds, 'B trace partition');
  const recallB = await call(base, recallRoute('B-0412-B'), {
    method: 'POST',
    session: qa,
    csrf: qa.csrf,
    body: { reason: 'Customer complaint' },
  });
  assertEqual(recallB.status, 201, 'recall B status');
  assertEqual(recallB.body.recallNo, 'RC-0002', 'recall B number');
  assertEqual(recallB.body.costPerGoodBagMinor, 580, 'recall B cpgb');
  assertEqual(recallB.body.valueMinor, 283620, 'recall B value');
  assertEqual(recallB.body.deliveredBags, 16, 'recall B delivered');
  assertEqual(recallB.body.depotBags, 473, 'recall B depot');
  assert(findCheck(recallB.body.checks, 'Check · 16 + 473 = 489 good bags').holds, 'recall B partition');
  const valueB = findCheck(recallB.body.checks, 'Check · 489 bags × 5.80 = 2,836.20');
  assertEqual(valueB.value, '2,836.20', 'recall B value check');
  assertEqual(valueB.holds, true, 'recall B value holds');

  const allBatches = await call(base, productionRoute('/batches'), { session: qa });
  assertEqual(allBatches.body.total, 2, 'two batches');
  assert(allBatches.body.items.every((item) => item.recalled && item.recallNo),
    'both batches recalled');
  console.log('PASS recall RC-0002 on its own cost and two-batch FEFO list');

  const health = await call(base, `/api/v1/tenants/${SHOP_CODE}/health`);
  assertEqual(health.status, 200, 'health status');
  assertEqual(health.body.schema.applied, 29, 'schema applied');
  assertEqual(health.body.schema.pending, 0, 'schema pending');
  assertEqual(health.body.schema.latest, '0029 · ops request errors', 'schema latest');
  assertEqual(health.body.storage.tables, 97, 'schema tables');
  console.log(
    `PASS batch health · schema ${health.body.schema.applied}/${health.body.schema.pending}`
      + ` · ${health.body.storage.tables} tables · SQLite ${Math.round(health.body.storage.sqliteBytes / 1024)} KB`,
  );

  console.log('BATCH SMOKE PASS');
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
