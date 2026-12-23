#!/usr/bin/env node
// W2-07 runtime smoke: stock lane position, opening/closing stock counts with
// variance reason and append-only adjustment, finished-goods custody transfer
// pairing and no-negative-stock refusals through a fresh local workerd.
//
// Usage:
//   node scripts/smoke-stock-count.mjs
//   CHIGA_STOCK_COUNT_URL=http://127.0.0.1:8799 node scripts/smoke-stock-count.mjs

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

function stockRoute(suffix = '') {
  return tenantRoute(`/stock${suffix}`);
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
    case 'batch_coding': return 'B-0412-B · 1 Mar 2027';
    case 'lot_traceability': return 'MI-1201-2 · FL-2026-119';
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
    sampleRef: 'LAB-2026-1201-04',
    sampleTakenAt: '2026-12-01T12:05:00Z',
    qcSpecCode: 'SACHET-01',
    checks: validChecks(),
  };
}

function runBody(runNo, batchCode, machine, shift, produced, rejected, rejectCode) {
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
    bagsProduced: produced,
    bagsRejected: rejected,
    rejects: [{ code: rejectCode, bags: rejected }],
  };
}

function issueBody(runNo, machine, filmLot, filmKg, saltKg) {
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
    docNo: `MI-${runNo}`,
    fromLocation: 'depot',
    toLocation: `production:${machine}`,
    businessDate: '2026-12-01',
    issuedBy: 'Yaw Mensah',
    lines,
  };
}

function findCheck(checks, label) {
  const check = checks.find((item) => item.label === label);
  assert(check, `missing check ${label} in ${JSON.stringify(checks.map((item) => item.label))}`);
  return check;
}

function countRequest(docNo, lines, extra = {}) {
  return {
    docNo,
    businessDate: '2026-12-01',
    countedBy: 'Yaw Mensah',
    location: 'depot',
    lines,
    ...extra,
  };
}

function closingCountLines(film118 = 17.5) {
  return [
    { itemKind: 'finished', item: 'Finished goods', lot: 'B-0412-A', countedQuantity: 30, unit: 'bags' },
    { itemKind: 'finished', item: 'Finished goods', lot: 'B-0412-B', countedQuantity: 473, unit: 'bags' },
    { itemKind: 'material', item: 'Film', lot: 'FL-2026-118', countedQuantity: film118, unit: 'kg' },
    { itemKind: 'material', item: 'Film', lot: 'FL-2026-119', countedQuantity: 1, unit: 'kg' },
    { itemKind: 'material', item: 'Salt', lot: 'SALT-2026-11', countedQuantity: 0, unit: 'kg' },
  ];
}

function transferBody(lot, fromLocation, toLocation, quantity, itemKind = 'finished') {
  return {
    businessDate: '2026-12-01',
    itemKind,
    item: itemKind === 'finished' ? 'Finished goods' : 'Film',
    lot,
    fromLocation,
    toLocation,
    quantity,
    reason: 'Transfer out',
  };
}

async function main() {
  let base = process.env.CHIGA_STOCK_COUNT_URL?.replace(/\/$/, '') ?? null;
  if (!base) {
    const port = await freePort();
    persistDir = await mkdtemp(path.join(tmpdir(), 'chiga-stock-count-smoke-'));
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

  const anonymousCounts = await call(base, stockRoute('/counts'));
  assertState(anonymousCounts, 401, 'Session · signed out', 'anonymous counts');
  const anonymousTransfers = await call(base, stockRoute('/transfers'));
  assertState(anonymousTransfers, 401, 'Session · signed out', 'anonymous transfers');
  const anonymousCountPost = await call(base, stockRoute('/counts'), {
    method: 'POST',
    body: countRequest('SC-0000', []),
  });
  assertState(anonymousCountPost, 401, 'Session · signed out', 'anonymous count post');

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

  const supervisor = await createRoleUser(
    'Yaw Mensah',
    SUPERVISOR_LOGIN,
    SUPERVISOR_PASSWORD,
    'supervisor',
  );
  const qa = await createRoleUser('Auntie Akos', QA_LOGIN, QA_PASSWORD, 'qa');
  const accountant = await createRoleUser(
    'Comfort Boateng',
    ACCOUNTANT_LOGIN,
    ACCOUNTANT_PASSWORD,
    'accountant',
  );
  assert(supervisor.body.permissions.includes('Stock.Position.Read'), 'supervisor position read');
  assert(supervisor.body.permissions.includes('Stock.GoodsReceived.Write'),
    'supervisor stock write bridge');
  assert(!supervisor.body.permissions.includes('Stock.Counts.Write'),
    'supervisor counts bridge is not a default grant');
  assert(!supervisor.body.permissions.includes('Stock.Transfers.Write'),
    'supervisor transfers bridge is not a default grant');
  assert(!owner.body.permissions.includes('Stock.Counts.Write'), 'owner must not count stock');
  assert(!accountant.body.permissions.includes('Stock.Counts.Write'),
    'accountant must not count stock');
  assert(qa.body.permissions.includes('Production.Releases.Manage'), 'qa releases manage');
  console.log('PASS stock count and transfer role gates');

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

  const ownerCount = await call(base, stockRoute('/counts'), {
    method: 'POST',
    session: owner,
    csrf: owner.csrf,
    body: countRequest('SC-0000', closingCountLines()),
  });
  assertState(ownerCount, 403, 'Access · not permitted', 'owner count');
  const accountantCount = await call(base, stockRoute('/counts'), {
    method: 'POST',
    session: accountant,
    csrf: accountant.csrf,
    body: countRequest('SC-0000', closingCountLines()),
  });
  assertState(accountantCount, 403, 'Access · not permitted', 'accountant count');
  const noCsrfCount = await call(base, stockRoute('/counts'), {
    method: 'POST',
    session: supervisor,
    body: countRequest('SC-0000', closingCountLines()),
  });
  assertState(noCsrfCount, 403, 'Access · not permitted', 'count without CSRF');
  const malformedCount = await call(base, stockRoute('/counts'), {
    method: 'POST',
    session: supervisor,
    csrf: supervisor.csrf,
    body: '{',
  });
  assertState(malformedCount, 400, 'Stock count · unreadable', 'malformed count');
  console.log('PASS stock count auth, CSRF and malformed refusals');

  const opening = await call(base, stockRoute('/counts'), {
    method: 'POST',
    session: supervisor,
    csrf: supervisor.csrf,
    body: countRequest('SC-0001', [
      {
        itemKind: 'material',
        item: 'Film',
        lot: 'FL-2026-118',
        countedQuantity: 48,
        unit: 'kg',
        unitCostMinor: 7200,
        currency: 'GHS',
      },
      {
        itemKind: 'material',
        item: 'Salt',
        lot: 'SALT-2026-11',
        countedQuantity: 60,
        unit: 'kg',
        unitCostMinor: 50,
        currency: 'GHS',
      },
    ]),
  });
  assertEqual(opening.status, 201, 'opening count status');
  assertEqual(opening.body.docNo, 'SC-0001', 'opening count doc');
  assertEqual(opening.body.status, 'posted', 'opening count status word');
  assertEqual(opening.body.scope, 'store + depot', 'opening count scope');
  assertEqual(opening.body.totals.countedValueMinor, 348600, 'opening count value');
  const openingCheck = findCheck(opening.body.checks, 'Check · count value = stock position');
  assertEqual(openingCheck.value, '3,486.00', 'opening count check value');
  assertEqual(openingCheck.holds, true, 'opening count check holds');
  const duplicateOpening = await call(base, stockRoute('/counts'), {
    method: 'POST',
    session: supervisor,
    csrf: supervisor.csrf,
    body: countRequest('SC-0001', []),
  });
  assertState(duplicateOpening, 409, 'Stock count · document exists', 'duplicate count');

  const receipt = await call(base, stockRoute('/goods-received'), {
    method: 'POST',
    session: supervisor,
    csrf: supervisor.csrf,
    body: {
      docNo: 'GR-0001',
      businessDate: '2026-12-01',
      deliveryNote: 'DN-PLASTIC-01',
      billRef: 'FB-8841',
      receivedBy: 'Yaw Mensah',
      location: 'depot',
      currency: 'GHS',
      lines: [{
        materialCode: 'FILM-500',
        description: 'Film',
        lot: 'FL-2026-119',
        quantity: 32,
        unit: 'kg',
        unitCostMinor: 7200,
        currency: 'GHS',
      }],
    },
  });
  assertEqual(receipt.status, 201, 'goods received status');
  assertEqual(receipt.body.totalValueMinor, 230400, 'goods received value');

  async function createAndRelease(runNo, batchCode, machine, shift, produced, rejected, rejectCode,
    filmLot, filmKg, saltKg, costLine) {
    const run = await call(base, productionRoute('/runs'), {
      method: 'POST',
      session: supervisor,
      csrf: supervisor.csrf,
      body: runBody(runNo, batchCode, machine, shift, produced, rejected, rejectCode),
    });
    assertEqual(run.status, 201, `create ${runNo} status`);
    const issue = await call(base, productionRoute(`/runs/${runNo}/issues`), {
      method: 'POST',
      session: supervisor,
      csrf: supervisor.csrf,
      body: issueBody(runNo, machine, filmLot, filmKg, saltKg),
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
    const batch = await call(base, productionRoute(`/batches/${batchCode}`), { session: qa });
    assertEqual(batch.status, 200, `batch ${batchCode} status`);
    assertEqual(batch.body.goodBags, 489, `${runNo} good bags`);
    return batch.body;
  }

  const releaseA = await createAndRelease(
    'R-0411', 'B-0412-A', 'M-01', 'A', 495, 6, 'seal_leak',
    'FL-2026-118', 30.5, 30, 52740,
  );
  assertEqual(releaseA.costPerGoodBagMinor, 560, 'R-0411 CPGB');
  const releaseB = await createAndRelease(
    'R-0412', 'B-0412-B', 'M-02', 'B', 505, 16, 'underfill',
    'FL-2026-119', 31, 30, 58920,
  );
  assertEqual(releaseB.costPerGoodBagMinor, 580, 'R-0412 CPGB');

  async function allocate(batchCode, customerCode, tripNo, bags, documents, valueMinor) {
    const response = await call(base, productionRoute(`/batches/${batchCode}/allocations`), {
      method: 'POST',
      session: supervisor,
      csrf: supervisor.csrf,
      body: {
        kind: 'delivered',
        bags,
        tripNo,
        stopSeq: 1,
        customerCode,
        vehiclePlate: 'GT-4521-24',
        riderName: 'Musah',
        documents,
        valueMinor,
      },
    });
    assertEqual(response.status, 201, `allocate ${batchCode} status`);
  }

  await allocate('B-0412-A', 'C-014', 'T-1201-A', 459, 'INV-0891', 550800);
  await allocate('B-0412-B', 'C-002', 'T-1201-B', 16, 'INV-0892', 19200);
  console.log('PASS opening count, delivery, two runs and depot batches');

  const position = await call(base, stockRoute('/position?date=2026-12-01'), { session: owner });
  assertEqual(position.status, 200, 'stock position status');
  const rawLane = position.body.lanes.find((lane) => lane.key === 'raw');
  const finishedLane = position.body.lanes.find((lane) => lane.key === 'finished');
  assertEqual(rawLane.valueMinor, 133200, 'raw lane value');
  assertEqual(rawLane.basis, 'film 18.5 kg in 2 lots at 72.00/kg', 'raw lane basis');
  assertEqual(finishedLane.valueMinor, 291140, 'finished lane value');
  assertEqual(position.body.totals.lines, 5, 'position lines');
  assertEqual(position.body.totals.batches, 2, 'position batches');
  assertEqual(position.body.totals.lots, 2, 'position lots');
  assertEqual(position.body.totals.onHand, '503 bags · 18.5 kg', 'position on hand');
  assertEqual(position.body.totals.valueMinor, 424340, 'position value');
  assertEqual(position.body.custody.depotBags, 503, 'position depot bags');
  assertEqual(position.body.custody.onVehicleBags, 0, 'position on vehicle');
  assertEqual(position.body.custody.quarantineBags, 0, 'position quarantine');
  assert(findCheck(position.body.checks,
    'Check · raw materials + work in progress + finished goods = 4,243.40').holds,
  'position lane check holds');
  console.log('PASS stock position lanes and custody before count and transfer');

  const tie = await call(base, stockRoute('/counts'), {
    method: 'POST',
    session: supervisor,
    csrf: supervisor.csrf,
    body: countRequest('SC-0002', closingCountLines()),
  });
  assertEqual(tie.status, 201, 'closing count status');
  assertEqual(tie.body.lines.length, 5, 'closing count lines');
  assertEqual(tie.body.totals.lines, 5, 'closing count totals lines');
  assertEqual(tie.body.totals.batches, 2, 'closing count batches');
  assertEqual(tie.body.totals.lots, 2, 'closing count lots');
  assertEqual(tie.body.totals.varianceLines, 0, 'closing count variance lines');
  assertEqual(tie.body.totals.countedBags, 503, 'closing count bags');
  assertEqual(tie.body.totals.bookValueMinor, 424340, 'closing count book value');
  assertEqual(tie.body.totals.countedValueMinor, 424340, 'closing count value');
  const tieCheck = findCheck(tie.body.checks, 'Check · count value = stock position');
  assertEqual(tieCheck.value, '4,243.40', 'closing count check value');
  assertEqual(tieCheck.holds, true, 'closing count check holds');
  const bagsCheck = findCheck(tie.body.checks,
    'Check · counted bags = depot finished goods');
  assertEqual(bagsCheck.value, '503', 'closing count bags check value');
  assertEqual(bagsCheck.holds, true, 'closing count bags check holds');
  const tieStored = await call(base, stockRoute('/counts/SC-0002'), { session: owner });
  assertEqual(tieStored.status, 200, 'stored count status');
  assertEqual(tieStored.body.totals.countedValueMinor, 424340, 'stored count value');
  const countList = await call(base, stockRoute('/counts?date=2026-12-01'), { session: owner });
  assertEqual(countList.status, 200, 'count list status');
  assertEqual(countList.body.total, 2, 'count list total');
  const missingCount = await call(base, stockRoute('/counts/SC-NOPE'), { session: owner });
  assertState(missingCount, 404, 'Stock count · not found', 'missing count');

  const noReason = await call(base, stockRoute('/counts'), {
    method: 'POST',
    session: supervisor,
    csrf: supervisor.csrf,
    body: countRequest('SC-0003', closingCountLines(17.0)),
  });
  assertState(noReason, 422, 'Stock count · reason required', 'variance without reason');
  const variance = await call(base, stockRoute('/counts'), {
    method: 'POST',
    session: supervisor,
    csrf: supervisor.csrf,
    body: countRequest('SC-0003', closingCountLines(17.0), {
      note: 'Film leak on the line',
    }),
  });
  assertEqual(variance.status, 201, 'variance count status');
  assertEqual(variance.body.totals.varianceLines, 1, 'variance count lines');
  assertEqual(variance.body.totals.bookValueMinor, 424340, 'variance count book');
  assertEqual(variance.body.totals.countedValueMinor, 420740, 'variance count counted');
  assertEqual(variance.body.totals.varianceValueMinor, -3600, 'variance count difference');
  assertEqual(variance.body.lines[2].variance, -0.5, 'variance count film variance');
  const varianceCheck = findCheck(variance.body.checks,
    'Check · counted 4,207.40 ≠ position 4,243.40');
  assertEqual(varianceCheck.value, '(36.00)', 'variance count check value');
  assertEqual(varianceCheck.holds, false, 'variance count check holds');
  assertEqual(findCheck(variance.body.checks,
    'Check · counted bags = depot finished goods').holds, true, 'variance bags check');
  const adjusted = await call(base, stockRoute('/position?date=2026-12-01'), { session: owner });
  assertEqual(adjusted.body.totals.valueMinor, 420740, 'adjusted position value');
  assertEqual(adjusted.body.totals.onHand, '503 bags · 18.0 kg', 'adjusted position on hand');
  assertEqual(adjusted.body.lanes.find((lane) => lane.key === 'raw').valueMinor,
    129600, 'adjusted raw lane');
  assertEqual(adjusted.body.rows.find((row) => row.batchLot === 'FL-2026-118').quantity,
    17, 'adjusted film lot');
  console.log('PASS count tie, variance reason and append-only adjustment');

  const transfer = await call(base, stockRoute('/transfers'), {
    method: 'POST',
    session: supervisor,
    csrf: supervisor.csrf,
    body: transferBody('B-0412-B', 'depot', 'quarantine', 30),
  });
  assertEqual(transfer.status, 201, 'stock transfer status');
  assertEqual(transfer.body.docNo, 'ST-0001', 'stock transfer doc');
  assertEqual(transfer.body.unit, 'bags', 'stock transfer unit');
  assertEqual(transfer.body.fromBefore, 473, 'transfer from before');
  assertEqual(transfer.body.fromAfter, 443, 'transfer from after');
  assertEqual(transfer.body.toBefore, 0, 'transfer to before');
  assertEqual(transfer.body.toAfter, 30, 'transfer to after');
  assertEqual(transfer.body.totalBefore, 473, 'transfer batch total before');
  assertEqual(transfer.body.totalAfter, 473, 'transfer batch total after');
  assertEqual(transfer.body.unitCostMinor, 580, 'transfer lot cost');
  assertEqual(transfer.body.reason, 'Transfer out', 'transfer reason');

  const afterTransfer = await call(base, stockRoute('/position?date=2026-12-01'), { session: owner });
  assertEqual(afterTransfer.body.custody.depotBags, 473, 'transfer position depot');
  assertEqual(afterTransfer.body.custody.quarantineBags, 30, 'transfer position quarantine');
  assertEqual(afterTransfer.body.custody.onVehicleBags, 0, 'transfer position on vehicle');
  assertEqual(afterTransfer.body.totals.onHand, '503 bags · 18.0 kg', 'transfer position on hand');
  assertEqual(afterTransfer.body.totals.valueMinor, 420740, 'transfer position value');
  const movedBatch = afterTransfer.body.rows.find((row) => row.batchLot === 'B-0412-B');
  assertEqual(movedBatch.custody, 'depot + quarantine', 'transfer batch custody');
  assertEqual(movedBatch.quantity, 473, 'transfer batch quantity');
  const transferList = await call(base, stockRoute('/transfers?date=2026-12-01'), { session: owner });
  assertEqual(transferList.status, 200, 'transfer list status');
  assertEqual(transferList.body.total, 1, 'transfer list total');
  assertEqual(transferList.body.items[0].docNo, 'ST-0001', 'transfer list doc');

  const ownerTransfer = await call(base, stockRoute('/transfers'), {
    method: 'POST',
    session: owner,
    csrf: owner.csrf,
    body: transferBody('B-0412-B', 'depot', 'quarantine', 1),
  });
  assertState(ownerTransfer, 403, 'Access · not permitted', 'owner transfer');
  const accountantTransfer = await call(base, stockRoute('/transfers'), {
    method: 'POST',
    session: accountant,
    csrf: accountant.csrf,
    body: transferBody('B-0412-B', 'depot', 'quarantine', 1),
  });
  assertState(accountantTransfer, 403, 'Access · not permitted', 'accountant transfer');
  const noCsrfTransfer = await call(base, stockRoute('/transfers'), {
    method: 'POST',
    session: supervisor,
    body: transferBody('B-0412-B', 'depot', 'quarantine', 1),
  });
  assertState(noCsrfTransfer, 403, 'Access · not permitted', 'transfer without CSRF');
  const malformedTransfer = await call(base, stockRoute('/transfers'), {
    method: 'POST',
    session: supervisor,
    csrf: supervisor.csrf,
    body: '{',
  });
  assertState(malformedTransfer, 400, 'Stock transfer · unreadable', 'malformed transfer');
  const shortage = await call(base, stockRoute('/transfers'), {
    method: 'POST',
    session: supervisor,
    csrf: supervisor.csrf,
    body: transferBody('B-0412-B', 'depot', 'quarantine', 444),
  });
  assertState(shortage, 422, 'Stock transfer · insufficient stock', 'transfer shortage');
  const sameLocation = await call(base, stockRoute('/transfers'), {
    method: 'POST',
    session: supervisor,
    csrf: supervisor.csrf,
    body: transferBody('B-0412-B', 'depot', 'depot', 1),
  });
  assertState(sameLocation, 422, 'Stock transfer · locations invalid', 'transfer same location');
  const unknownBatch = await call(base, stockRoute('/transfers'), {
    method: 'POST',
    session: supervisor,
    csrf: supervisor.csrf,
    body: transferBody('B-NOPE', 'depot', 'quarantine', 1),
  });
  assertState(unknownBatch, 422, 'Stock transfer · batch not found', 'transfer unknown batch');
  const stillOne = await call(base, stockRoute('/transfers?date=2026-12-01'), { session: owner });
  assertEqual(stillOne.body.total, 1, 'failed transfers write nothing');
  console.log('PASS stock transfer pairing, custody lanes and no-negative-stock refusals');

  const health = await call(base, tenantRoute('/health'));
  assertEqual(health.status, 200, 'health status');
  assertEqual(health.body.schema.applied, 29, 'schema applied');
  assertEqual(health.body.schema.pending, 0, 'schema pending');
  assertEqual(health.body.schema.latest, '0029 · ops request errors', 'schema latest');
  assertEqual(health.body.storage.tables, 97, 'schema tables');
  console.log(
    `PASS stock count health · schema ${health.body.schema.applied}/${health.body.schema.pending}`
      + ` · ${health.body.storage.tables} tables · SQLite ${Math.round(health.body.storage.sqliteBytes / 1024)} KB`,
  );

  console.log('STOCK COUNT SMOKE PASS');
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
