#!/usr/bin/env node
// W2-05 runtime smoke: recall recovery close, credit note/refund postings with
// tax inside the value, partition checks, loss at cost, append-only refusals and
// the uncredited-recall day-close blocker through a fresh local workerd.
//
// Usage:
//   node scripts/smoke-recall-credit.mjs
//   CHIGA_RECALL_CREDIT_URL=http://127.0.0.1:8799 node scripts/smoke-recall-credit.mjs

import { spawn } from 'node:child_process';
import { stopWranglerTree } from './wrangler-worker.mjs';
import { mkdtemp, readFile, rm } from 'node:fs/promises';
import { tmpdir } from 'node:os';
import net from 'node:net';
import path from 'node:path';
import { fileURLToPath } from 'node:url';
import { signupBody } from './smoke-signup.mjs';

const ROOT = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '..');
const WORKER_DIR = path.join(ROOT, 'src', 'Chiga.Worker');
const FIXTURE = path.join(ROOT, 'docs', 'product', 'fixtures', 'ashaiman-tuesday.json');
const COOKIE_NAME = '__Host-chiga_session';
const CSRF_HEADER = 'x-csrf-token';
const SHOP_CODE = 'adom-nsuo';
const OWNER_LOGIN = 'owner@adomnsuo.gh';
const OWNER_PASSWORD = 'Str0ng!Pass2026';
const SUPERVISOR_LOGIN = 'supervisor@chiga.local';
const SUPERVISOR_PASSWORD = 'supervisor-pass-1';
const QA_LOGIN = 'qa@chiga.local';
const QA_PASSWORD = 'qa-pass-1';
const ACCOUNTANT_LOGIN = 'accountant@chiga.local';
const ACCOUNTANT_PASSWORD = 'accountant-pass-1';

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

function closeRoute(date) {
  return tenantRoute(`/close/day-close/${encodeURIComponent(date)}`);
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

function findCheck(checks, label) {
  const check = checks.find((item) => item.label === label);
  assert(check, `missing check ${label} in ${JSON.stringify(checks.map((item) => item.label))}`);
  return check;
}

async function main() {
  let base = process.env.CHIGA_RECALL_CREDIT_URL?.replace(/\/$/, '') ?? null;
  if (!base) {
    const port = await freePort();
    persistDir = await mkdtemp(path.join(tmpdir(), 'chiga-recall-credit-smoke-'));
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

  const anonymousClose = await call(base, productionRoute('/recalls/RC-0001/close'), {
    method: 'POST',
  });
  assertState(anonymousClose, 401, 'Session · signed out', 'anonymous close');
  const anonymousCredit = await call(base, productionRoute('/recalls/RC-0001/credit'), {
    method: 'POST',
  });
  assertState(anonymousCredit, 401, 'Session · signed out', 'anonymous credit');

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
  ]) {
    const made = await call(base, dispatchRoute('/customers'), {
      method: 'POST',
      session: owner,
      csrf: owner.csrf,
      body: customerBody(customer[0], customer[1], customer[2]),
    });
    assertEqual(made.status, 201, `create customer ${customer[0]} status`);
  }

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
  const accountant = await createRoleUser('Comfort Boateng', ACCOUNTANT_LOGIN, ACCOUNTANT_PASSWORD, 'accountant');
  assert(qa.body.permissions.includes('Production.Releases.Manage'), 'qa releases manage');
  assert(!qa.body.permissions.includes('Receivables.CreditNotes.Write'), 'qa must not credit');
  assert(accountant.body.permissions.includes('Receivables.CreditNotes.Write'), 'accountant credits');
  assert(!accountant.body.permissions.includes('Production.Releases.Manage'), 'accountant must not close');
  assert(!owner.body.permissions.includes('Production.Releases.Manage'), 'owner must not close');
  assert(!owner.body.permissions.includes('Receivables.CreditNotes.Write'), 'owner must not credit');
  console.log('PASS close and credit role gates');

  const rate = await call(base, configurationRoute('/tax-rates'), {
    method: 'POST',
    session: owner,
    csrf: owner.csrf,
    body: {
      code: 'VAT-INC',
      name: 'VAT inclusive 20%',
      lineCode: 'sachet',
      base: 'line_net',
      effectiveFrom: '2026-11-01',
      effectiveTo: null,
      parts: [{
        seq: 1,
        name: 'VAT',
        percent: 20,
        amountType: 'percent',
        direction: 'output',
        inclusive: true,
        postingKey: '2200',
        base: 'line_net',
      }],
    },
  });
  assertEqual(rate.status, 201, 'tax rate status');
  const updatedProduct = await call(base, configurationRoute('/products/SACHET-BAG'), {
    method: 'PUT',
    session: owner,
    csrf: owner.csrf,
    body: {
      name: 'Sachet water · bag',
      volumeMl: 15000,
      shelfLifeDays: 90,
      taxRateCode: 'VAT-INC',
    },
  });
  assertEqual(updatedProduct.status, 200, 'product tax rate status');
  assertEqual(updatedProduct.body.taxRateCode, 'VAT-INC', 'product tax rate code');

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
    return released.body;
  }

  await createAndRelease('R-0411', 'B-0412-A', 'M-01', 'A', 52740);
  const allocationRoute = productionRoute('/batches/B-0412-A/allocations');
  const delivered = (customerCode, stopSeq, bags, documents, valueMinor) => ({
    kind: 'delivered',
    bags,
    tripNo: 'T-1201-A',
    stopSeq,
    customerCode,
    vehiclePlate: 'GT-4521-24',
    riderName: 'Musah',
    documents,
    valueMinor,
  });
  const first = await call(base, allocationRoute, {
    method: 'POST',
    session: supervisor,
    csrf: supervisor.csrf,
    body: delivered('C-014', 1, 200, 'INV-0891', 112000),
  });
  assertEqual(first.status, 201, 'invoice stop allocation status');
  const second = await call(base, allocationRoute, {
    method: 'POST',
    session: supervisor,
    csrf: supervisor.csrf,
    body: delivered('C-002', 2, 259, 'SR-1201-A02', 145040),
  });
  assertEqual(second.status, 201, 'cash stop allocation status');

  const trace = await call(base, productionRoute('/batches/B-0412-A'), { session: qa });
  assertEqual(trace.body.disposition.delivered, 459, 'trace delivered');
  assertEqual(trace.body.disposition.depot, 30, 'trace depot');
  assertEqual(trace.body.totals.stops, 2, 'trace stops');
  assertEqual(trace.body.totals.documents, 2, 'trace documents');
  assertEqual(trace.body.totals.valueMinor, 257040, 'trace value');

  const recallRoute = productionRoute('/batches/B-0412-A/recalls');
  const raised = await call(base, recallRoute, {
    method: 'POST',
    session: qa,
    csrf: qa.csrf,
    body: { reason: 'Coliform after release' },
  });
  assertEqual(raised.status, 201, 'raise recall status');
  const recall = raised.body;
  assertEqual(recall.recallNo, 'RC-0001', 'recall number');
  assertEqual(recall.status, 'open', 'recall status');
  assertEqual(recall.deliveredBags, 459, 'recall delivered');
  assertEqual(recall.depotBags, 30, 'recall depot');
  assertEqual(recall.costPerGoodBagMinor, 560, 'recall cpgb');
  assertEqual(recall.valueMinor, 273840, 'recall value');
  assertEqual(recall.money, null, 'open recall has no money');
  assert(findCheck(recall.checks, 'Check · 459 + 30 = 489 good bags').holds, 'recall partition');
  console.log('PASS recall raised on the frame batch with invoice and cash stops');

  const recallDay = recall.raisedOn;
  assert(/^\d{4}-\d{2}-\d{2}$/.test(recallDay), 'recall raised on a date');
  const fixtureText = (await readFile(FIXTURE, 'utf8'))
    .split('"2026-12-01"')
    .join(`"${recallDay}"`);
  const loaded = await call(base, tenantRoute('/fixture/load'), {
    method: 'POST',
    headers: { 'content-type': 'application/json' },
    body: fixtureText,
  });
  assertEqual(loaded.status, 200, 'fixture load status');
  let dayClose = await call(base, closeRoute(recallDay));
  assertEqual(dayClose.status, 200, 'day close status');
  assertEqual(dayClose.body.blockers.length, 0, 'open recall does not block day close');

  const closeRouteForRecall = (recallNo = 'RC-0001') =>
    productionRoute(`/recalls/${recallNo}/close`);
  const creditRouteForRecall = (recallNo = 'RC-0001') =>
    productionRoute(`/recalls/${recallNo}/credit`);
  const noticesRoute = productionRoute('/recalls/RC-0001/notices');

  const ownerClose = await call(base, closeRouteForRecall(), {
    method: 'POST',
    session: owner,
    csrf: owner.csrf,
  });
  assertState(ownerClose, 403, 'Access · not permitted', 'owner close');
  const supervisorClose = await call(base, closeRouteForRecall(), {
    method: 'POST',
    session: supervisor,
    csrf: supervisor.csrf,
  });
  assertState(supervisorClose, 403, 'Access · not permitted', 'supervisor close');
  const accountantClose = await call(base, closeRouteForRecall(), {
    method: 'POST',
    session: accountant,
    csrf: accountant.csrf,
  });
  assertState(accountantClose, 403, 'Access · not permitted', 'accountant close');
  const noCsrfClose = await call(base, closeRouteForRecall(), {
    method: 'POST',
    session: qa,
  });
  assertState(noCsrfClose, 403, 'Access · not permitted', 'close without CSRF');
  const missingClose = await call(base, closeRouteForRecall('RC-9999'), {
    method: 'POST',
    session: qa,
    csrf: qa.csrf,
  });
  assertState(missingClose, 404, 'Recall · not found', 'missing recall close');
  const pendingClose = await call(base, closeRouteForRecall(), {
    method: 'POST',
    session: qa,
    csrf: qa.csrf,
  });
  assertState(pendingClose, 422, 'Recall close · notice pending', 'close while pending');

  const ownerCredit = await call(base, creditRouteForRecall(), {
    method: 'POST',
    session: owner,
    csrf: owner.csrf,
  });
  assertState(ownerCredit, 403, 'Access · not permitted', 'owner credit');
  const qaCredit = await call(base, creditRouteForRecall(), {
    method: 'POST',
    session: qa,
    csrf: qa.csrf,
  });
  assertState(qaCredit, 403, 'Access · not permitted', 'qa credit');
  const noCsrfCredit = await call(base, creditRouteForRecall(), {
    method: 'POST',
    session: accountant,
  });
  assertState(noCsrfCredit, 403, 'Access · not permitted', 'credit without CSRF');
  const beforeCloseCredit = await call(base, creditRouteForRecall(), {
    method: 'POST',
    session: accountant,
    csrf: accountant.csrf,
  });
  assertState(beforeCloseCredit, 409, 'Recall credit · recall not closed', 'credit before close');
  console.log('PASS close and credit auth, pending and before-close refusals');

  let notices = await call(base, noticesRoute, { session: qa });
  assertEqual(notices.status, 200, 'notices status');
  assertEqual(notices.body.stops, 2, 'notices stops');
  assertEqual(notices.body.bags, 459, 'notices bags');
  assertEqual(notices.body.pending, 2, 'notices pending');
  const invoiceStop = notices.body.rows.find((row) => row.customerCode === 'C-014');
  const cashStop = notices.body.rows.find((row) => row.customerCode === 'C-002');
  assert(invoiceStop && cashStop, 'notice rows found');

  for (const stop of [invoiceStop, cashStop]) {
    const told = await call(base, noticesRoute, {
      method: 'POST',
      session: qa,
      csrf: qa.csrf,
      body: { stopId: stop.stopId, outcome: 'told' },
    });
    assertEqual(told.status, 201, `told ${stop.customerCode} status`);
  }
  const unaccounted = await call(base, closeRouteForRecall(), {
    method: 'POST',
    session: qa,
    csrf: qa.csrf,
  });
  assertState(unaccounted, 422, 'Recall close · bags unaccounted', 'close unaccounted');

  const returnedOne = await call(base, noticesRoute, {
    method: 'POST',
    session: qa,
    csrf: qa.csrf,
    body: { stopId: invoiceStop.stopId, outcome: 'returned', bags: 200 },
  });
  assertEqual(returnedOne.status, 201, 'returned invoice stop status');
  const returnedTwo = await call(base, noticesRoute, {
    method: 'POST',
    session: qa,
    csrf: qa.csrf,
    body: { stopId: cashStop.stopId, outcome: 'returned', bags: 201 },
  });
  assertEqual(returnedTwo.status, 201, 'returned cash stop status');
  const writtenOff = await call(base, noticesRoute, {
    method: 'POST',
    session: qa,
    csrf: qa.csrf,
    body: { stopId: cashStop.stopId, outcome: 'written_off', bags: 58 },
  });
  assertEqual(writtenOff.status, 201, 'written off cash stop status');
  notices = await call(base, noticesRoute, { session: qa });
  assertEqual(notices.body.told, 2, 'notices told');
  assertEqual(notices.body.pending, 0, 'notices pending after settlement');
  assertEqual(notices.body.returnedBags, 401, 'notices returned');
  assertEqual(notices.body.writtenOffBags, 58, 'notices written off');
  assert(findCheck(notices.body.checks, 'Check · 2 told + 0 pending = 2 stops').holds,
    'notices stops check');
  assert(findCheck(notices.body.checks, 'Check · 459 told bags + 0 pending bags = 459 delivered').holds,
    'notices bags check');

  const closed = await call(base, closeRouteForRecall(), {
    method: 'POST',
    session: qa,
    csrf: qa.csrf,
  });
  assertEqual(closed.status, 200, 'close status');
  assertEqual(closed.body.status, 'closed', 'closed status word');
  assertEqual(closed.body.closedBy, 'Auntie Akos', 'closed by');
  assert(closed.body.closedAt, 'closed at is stamped');
  assertEqual(closed.body.customerReturns, 401, 'closed customer returns');
  assertEqual(closed.body.writtenOff, 58, 'closed written off');
  assertEqual(closed.body.withCustomers, 0, 'closed with customers');
  assertEqual(closed.body.custody[0].action, 'notified', 'closed delivered action');
  assertEqual(closed.body.custody[1].action, 'quarantined', 'closed depot action');
  assertEqual(closed.body.money, null, 'closed uncredited money is null');
  const closedTrace = await call(base, productionRoute('/batches/B-0412-A'), { session: qa });
  assert(findCheck(closedTrace.body.checks, 'Check · 401 + 58 + 0 = 459 delivered').holds,
    'closed recovery partition');

  dayClose = await call(base, closeRoute(recallDay));
  assertEqual(dayClose.body.blockers.length, 1, 'closed uncredited recall blocks day close');
  const blocker = dayClose.body.blockers[0];
  assertEqual(blocker.code, 'recall_credit_missing', 'blocker code');
  assertEqual(blocker.label, 'Recalled bags not credited', 'blocker label');
  assertEqual(
    blocker.detail,
    'RC-0001 settled 459 bag(s) with no credit: the revenue is still recognised on water the factory withdrew.',
    'blocker detail',
  );

  const repeatClose = await call(base, closeRouteForRecall(), {
    method: 'POST',
    session: qa,
    csrf: qa.csrf,
  });
  assertState(repeatClose, 409, 'Recall close · already closed', 'repeat close');
  const noticeAfterClose = await call(base, noticesRoute, {
    method: 'POST',
    session: qa,
    csrf: qa.csrf,
    body: { stopId: cashStop.stopId, outcome: 'written_off', bags: 1 },
  });
  assertState(noticeAfterClose, 422, 'Recall notice · recall closed', 'notice after close');
  console.log('PASS recovery close, pending/unaccounted refusals and day-close blocker');

  const credited = await call(base, creditRouteForRecall(), {
    method: 'POST',
    session: accountant,
    csrf: accountant.csrf,
  });
  assertEqual(credited.status, 200, 'credit status');
  assertEqual(credited.body.status, 'closed', 'credited status stays closed');
  assertEqual(credited.body.closedAt, closed.body.closedAt, 'credit preserves closed at');
  assertEqual(credited.body.closedBy, closed.body.closedBy, 'credit preserves closed by');
  const money = credited.body.money;
  assert(money, 'credit returns money');
  assertEqual(money.documents, 2, 'money documents');
  assertEqual(money.settledBags, 459, 'money settled bags');
  assertEqual(money.grossMinor, 257040, 'money gross');
  assertEqual(money.taxMinor, 42840, 'money tax');
  assertEqual(money.refundMinor, 145040, 'money refunded');
  assertEqual(money.lossAtCostMinor, 257040, 'money loss at cost');
  assertEqual(money.currency, 'GHS', 'money currency');
  assertEqual(money.rows.length, 2, 'money rows');

  const noteRow = money.rows[0];
  assertEqual(noteRow.kind, 'credit_note', 'credit note kind');
  assertEqual(noteRow.docNo, 'CN-RC-0001-01', 'credit note doc');
  assertEqual(noteRow.settledBags, 200, 'credit note bags');
  assertEqual(noteRow.grossMinor, 112000, 'credit note gross');
  assertEqual(noteRow.taxMinor, 18667, 'credit note tax');
  assertEqual(noteRow.refundMinor, 0, 'credit note refunded');
  assertEqual(noteRow.lossAtCostMinor, 112000, 'credit note loss at cost');
  assertEqual(noteRow.customerCode, 'C-014', 'credit note customer');
  assertEqual(noteRow.postedBy, 'Comfort Boateng', 'credit note posted by');

  const refundRow = money.rows[1];
  assertEqual(refundRow.kind, 'refund', 'refund kind');
  assertEqual(refundRow.docNo, 'RF-RC-0001-02', 'refund doc');
  assertEqual(refundRow.settledBags, 259, 'refund bags');
  assertEqual(refundRow.grossMinor, 145040, 'refund gross');
  assertEqual(refundRow.taxMinor, 24173, 'refund tax');
  assertEqual(refundRow.refundMinor, 145040, 'refund refunded');
  assertEqual(refundRow.lossAtCostMinor, 145040, 'refund loss at cost');

  const docCheck = findCheck(money.checks, 'Check · 1 credit note + 1 refund = 2 documents');
  assertEqual(docCheck.value, '2', 'document check value');
  assertEqual(docCheck.holds, true, 'document check holds');
  const partition = findCheck(
    money.checks,
    'Check · 1,120.00 credited + 1,450.40 refunded + 0.00 unrecovered = 2,570.40 settled value',
  );
  assertEqual(partition.value, '2,570.40', 'partition check value');
  assertEqual(partition.holds, true, 'partition check holds');
  const loss = findCheck(money.checks, 'Check · 459 bags × 5.60 = 2,570.40 loss at cost');
  assertEqual(loss.value, '2,570.40', 'loss check value');
  assertEqual(loss.holds, true, 'loss check holds');

  dayClose = await call(base, closeRoute(recallDay));
  assertEqual(dayClose.body.blockers.length, 0, 'credit clears day-close blocker');
  const repeatCredit = await call(base, creditRouteForRecall(), {
    method: 'POST',
    session: accountant,
    csrf: accountant.csrf,
  });
  assertState(repeatCredit, 409, 'Recall credit · already credited', 'repeat credit');
  const fetched = await call(base, productionRoute('/recalls/RC-0001'), { session: qa });
  assertEqual(fetched.body.money.documents, 2, 'fetched recall money');
  console.log('PASS credit note and refund, money partition, loss at cost and blocker cleared');

  const health = await call(base, tenantRoute('/health'));
  assertEqual(health.status, 200, 'health status');
  assertEqual(health.body.schema.applied, 29, 'schema applied');
  assertEqual(health.body.schema.pending, 0, 'schema pending');
  assertEqual(health.body.schema.latest, '0029 · ops request errors', 'schema latest');
  assertEqual(health.body.storage.tables, 97, 'schema tables');
  console.log(
    `PASS recall credit health · schema ${health.body.schema.applied}/${health.body.schema.pending}`
      + ` · ${health.body.storage.tables} tables · SQLite ${Math.round(health.body.storage.sqliteBytes / 1024)} KB`,
  );

  console.log('RECALL CREDIT SMOKE PASS');
  return 0;
}

let exitCode = 0;
try {
  exitCode = await main();
} catch (error) {
  console.error(error?.stack ?? error);
  exitCode = 1;
} finally {
  await stopWorker();
}
process.exit(exitCode);
