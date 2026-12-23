#!/usr/bin/env node
// W2-06 runtime smoke: material ledger, goods received, supplier bills, material
// issues, lot cost inheritance and store-leg-only stock reads through a fresh
// local workerd.
//
// Usage:
//   node scripts/smoke-stock.mjs
//   CHIGA_STOCK_URL=http://127.0.0.1:8799 node scripts/smoke-stock.mjs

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

function stockRoute(suffix = '') {
  return tenantRoute(`/stock${suffix}`);
}

function payablesRoute(suffix = '') {
  return tenantRoute(`/payables${suffix}`);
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

function supplierBody() {
  return { code: 'PLASTIC', name: 'Plastic Ltd', type: 'Film' };
}

function goodsReceivedBody(mutate = {}) {
  return {
    docNo: 'GR-0001',
    businessDate: '2026-12-01',
    supplierCode: 'PLASTIC',
    deliveryNote: 'DN-PLASTIC-01',
    billRef: 'FB-8841',
    receivedBy: 'Yaw Mensah',
    location: 'depot',
    currency: 'GHS',
    note: 'Film delivery',
    lines: [{
      materialCode: 'FILM-500',
      description: 'Film',
      lot: 'FL-2026-119',
      quantity: 32,
      unit: 'kg',
      unitCostMinor: 7200,
      currency: 'GHS',
    }],
    ...mutate,
  };
}

function billBody(mutate = {}) {
  return {
    docNo: 'FB-8841',
    supplierCode: 'PLASTIC',
    supplierInvoiceNo: 'INV-8841',
    goodsReceivedDocNo: 'GR-0001',
    description: 'Film delivery',
    issuedDate: '2026-12-01',
    dueDate: '2027-01-10',
    basis: 'actual',
    serviceFrom: '2026-12-01',
    serviceTo: '2026-12-01',
    currency: 'GHS',
    reference: 'FB-8841',
    note: 'Matched to GR-0001',
    lines: [{
      item: 'Film',
      costKind: 'film',
      lot: 'FL-2026-119',
      quantity: 32,
      unit: 'kg',
      unitPriceMinor: 7200,
      taxMinor: 0,
      currency: 'GHS',
    }],
    ...mutate,
  };
}

function runBody() {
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
  };
}

function issueBody(docNo = 'MI-1201-2', filmKg = 31, unitCostMinor = 1) {
  return {
    docNo,
    fromLocation: 'depot',
    toLocation: 'production:M-02',
    businessDate: '2026-12-01',
    issuedBy: 'Yaw Mensah',
    lines: [{
      material: 'Film',
      lot: 'FL-2026-119',
      unit: 'kg',
      issuedQuantity: filmKg,
      consumedQuantity: filmKg,
      returnedQuantity: 0,
      unitCostMinor,
    }],
  };
}

function findCheck(checks, label) {
  const check = checks.find((item) => item.label === label);
  assert(check, `missing check ${label} in ${JSON.stringify(checks.map((item) => item.label))}`);
  return check;
}

async function main() {
  let base = process.env.CHIGA_STOCK_URL?.replace(/\/$/, '') ?? null;
  if (!base) {
    const port = await freePort();
    persistDir = await mkdtemp(path.join(tmpdir(), 'chiga-stock-smoke-'));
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

  const anonymousPosition = await call(base, stockRoute('/position'));
  assertState(anonymousPosition, 401, 'Session · signed out', 'anonymous stock position');
  const anonymousBills = await call(base, payablesRoute('/bills'));
  assertState(anonymousBills, 401, 'Session · signed out', 'anonymous bills');
  const anonymousReceipt = await call(base, stockRoute('/goods-received'), {
    method: 'POST',
    body: goodsReceivedBody(),
  });
  assertState(anonymousReceipt, 401, 'Session · signed out', 'anonymous goods received');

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
  const accountant = await createRoleUser(
    'Comfort Boateng',
    ACCOUNTANT_LOGIN,
    ACCOUNTANT_PASSWORD,
    'accountant',
  );
  assert(supervisor.body.permissions.includes('Stock.GoodsReceived.Write'),
    'supervisor receives goods');
  assert(accountant.body.permissions.includes('Receivables.Debtors.Read'),
    'accountant reads debtors');
  assert(accountant.body.permissions.includes('Receivables.CreditNotes.Write'),
    'accountant holds the payables write bridge');
  assert(!accountant.body.permissions.includes('Stock.GoodsReceived.Write'),
    'accountant must not receive goods');
  assert(!owner.body.permissions.includes('Stock.GoodsReceived.Write'),
    'owner must not receive goods');
  console.log('PASS stock role gates');

  const ownerReceipt = await call(base, stockRoute('/goods-received'), {
    method: 'POST',
    session: owner,
    csrf: owner.csrf,
    body: goodsReceivedBody(),
  });
  assertState(ownerReceipt, 403, 'Access · not permitted', 'owner receipt');
  const accountantReceipt = await call(base, stockRoute('/goods-received'), {
    method: 'POST',
    session: accountant,
    csrf: accountant.csrf,
    body: goodsReceivedBody(),
  });
  assertState(accountantReceipt, 403, 'Access · not permitted', 'accountant receipt');
  const noCsrfReceipt = await call(base, stockRoute('/goods-received'), {
    method: 'POST',
    session: supervisor,
    body: goodsReceivedBody(),
  });
  assertState(noCsrfReceipt, 403, 'Access · not permitted', 'receipt without CSRF');
  const malformedReceipt = await call(base, stockRoute('/goods-received'), {
    method: 'POST',
    session: supervisor,
    csrf: supervisor.csrf,
    body: '{',
  });
  assertState(malformedReceipt, 400, 'Goods received · unreadable', 'malformed receipt');
  const ownerPosition = await call(base, stockRoute('/position'), { session: owner });
  assertEqual(ownerPosition.status, 200, 'owner position status');
  const accountantPosition = await call(base, stockRoute('/position'), { session: accountant });
  assertState(accountantPosition, 403, 'Access · not permitted', 'accountant position');
  console.log('PASS receipt auth, CSRF and malformed-body refusals');

  const supplier = await call(base, payablesRoute('/suppliers'), {
    method: 'POST',
    session: accountant,
    csrf: accountant.csrf,
    body: supplierBody(),
  });
  assertEqual(supplier.status, 201, 'create supplier status');
  assertEqual(supplier.body.code, 'PLASTIC', 'supplier code');
  assertEqual(supplier.body.name, 'Plastic Ltd', 'supplier name');
  assertEqual(supplier.body.active, true, 'supplier active');
  const duplicateSupplier = await call(base, payablesRoute('/suppliers'), {
    method: 'POST',
    session: accountant,
    csrf: accountant.csrf,
    body: supplierBody(),
  });
  assertState(duplicateSupplier, 409, 'Supplier · code exists', 'duplicate supplier');
  const supervisorSupplier = await call(base, payablesRoute('/suppliers'), {
    method: 'POST',
    session: supervisor,
    csrf: supervisor.csrf,
    body: { code: 'SUP-X', name: 'Nope', type: 'Film' },
  });
  assertState(supervisorSupplier, 403, 'Access · not permitted', 'supervisor supplier write');
  const ownerSupplier = await call(base, payablesRoute('/suppliers'), {
    method: 'POST',
    session: owner,
    csrf: owner.csrf,
    body: { code: 'SUP-Y', name: 'Nope', type: 'Film' },
  });
  assertState(ownerSupplier, 403, 'Access · not permitted', 'owner supplier write');
  const noCsrfSupplier = await call(base, payablesRoute('/suppliers'), {
    method: 'POST',
    session: accountant,
    body: { code: 'SUP-Z', name: 'Nope', type: 'Film' },
  });
  assertState(noCsrfSupplier, 403, 'Access · not permitted', 'supplier without CSRF');
  const malformedSupplier = await call(base, payablesRoute('/suppliers'), {
    method: 'POST',
    session: accountant,
    csrf: accountant.csrf,
    body: '{',
  });
  assertState(malformedSupplier, 400, 'Supplier · unreadable', 'malformed supplier');
  const supplierList = await call(base, payablesRoute('/suppliers'), { session: supervisor });
  assertEqual(supplierList.status, 200, 'supervisor supplier list status');
  assertEqual(supplierList.body.total, 1, 'supplier list total');
  console.log('PASS supplier register and role gates');

  const receipt = await call(base, stockRoute('/goods-received'), {
    method: 'POST',
    session: supervisor,
    csrf: supervisor.csrf,
    body: goodsReceivedBody(),
  });
  assertEqual(receipt.status, 201, 'record goods received status');
  assertEqual(receipt.body.docNo, 'GR-0001', 'receipt doc');
  assertEqual(receipt.body.supplierName, 'Plastic Ltd', 'receipt supplier name');
  assertEqual(receipt.body.status, 'posted', 'receipt status');
  assertEqual(receipt.body.totalQuantity, 32, 'receipt quantity');
  assertEqual(receipt.body.totalValueMinor, 230400, 'receipt value');
  const valueCheck = findCheck(receipt.body.checks, 'Check · 32.0 kg × 72.00');
  assertEqual(valueCheck.value, '2,304.00', 'receipt value check');
  assertEqual(valueCheck.holds, true, 'receipt value check holds');
  assertEqual(
    findCheck(receipt.body.checks, 'Check · delivery value = FB-8841').holds,
    false,
    'receipt bill link pending until bill exists',
  );
  const duplicateReceipt = await call(base, stockRoute('/goods-received'), {
    method: 'POST',
    session: supervisor,
    csrf: supervisor.csrf,
    body: goodsReceivedBody(),
  });
  assertState(duplicateReceipt, 409, 'Goods received · document exists', 'duplicate receipt');
  const badReceipt = await call(base, stockRoute('/goods-received'), {
    method: 'POST',
    session: supervisor,
    csrf: supervisor.csrf,
    body: goodsReceivedBody({
      docNo: 'GR-0002',
      supplierCode: 'NOPE',
    }),
  });
  assertState(badReceipt, 422, 'Goods received · supplier not found', 'unknown receipt supplier');
  const receiptList = await call(base, stockRoute('/goods-received?date=2026-12-01'), {
    session: owner,
  });
  assertEqual(receiptList.status, 200, 'receipt list status');
  assertEqual(receiptList.body.total, 1, 'receipt list total');
  const missingReceipt = await call(base, stockRoute('/goods-received/GR-NOPE'), {
    session: supervisor,
  });
  assertState(missingReceipt, 404, 'Goods received · not found', 'missing receipt');
  const dayBeforeIssue = await call(base, stockRoute('/materials?date=2026-12-01'), {
    session: supervisor,
  });
  assertEqual(dayBeforeIssue.status, 200, 'material day before issue status');
  assertEqual(dayBeforeIssue.body.receivedKg, 32, 'material day received');
  assertEqual(dayBeforeIssue.body.onHandKg, 32, 'material day on hand before issue');
  assertEqual(dayBeforeIssue.body.movementCount, 1, 'material day movement count before issue');
  console.log('PASS goods received, lot cost and material day before issue');

  const run = await call(base, productionRoute('/runs'), {
    method: 'POST',
    session: supervisor,
    csrf: supervisor.csrf,
    body: runBody(),
  });
  assertEqual(run.status, 201, 'create run status');
  const issue = await call(base, productionRoute('/runs/R-0412/issues'), {
    method: 'POST',
    session: supervisor,
    csrf: supervisor.csrf,
    body: issueBody('MI-1201-2', 31, 1),
  });
  assertEqual(issue.status, 201, 'material issue status');
  assertEqual(issue.body.lines[0].unitCostMinor, 7200, 'issue inherits lot cost');
  assertEqual(issue.body.lines[0].valueMinor, 223200, 'issue value at lot cost');
  assertEqual(issue.body.totalValueMinor, 223200, 'issue total value');
  const shortage = await call(base, productionRoute('/runs/R-0412/issues'), {
    method: 'POST',
    session: supervisor,
    csrf: supervisor.csrf,
    body: issueBody('MI-1201-3', 2, 7200),
  });
  assertState(shortage, 422, 'Material issue · insufficient stock', 'shortage refusal');
  const issueList = await call(base, stockRoute('/material-issues?run=R-0412'), { session: owner });
  assertEqual(issueList.status, 200, 'material issue list status');
  assertEqual(issueList.body.total, 1, 'material issue list total');
  assertEqual(issueList.body.totalIssuedQuantity, 31, 'material issue list issued');
  assertEqual(issueList.body.totalValueMinor, 223200, 'material issue list value');
  const issueDetail = await call(base, stockRoute('/material-issues/MI-1201-2'), {
    session: owner,
  });
  assertEqual(issueDetail.status, 200, 'material issue detail status');
  assertEqual(issueDetail.body.runNo, 'R-0412', 'material issue detail run');
  const issueCheck = findCheck(
    issueDetail.body.checks,
    'Check · issued = consumed + returned + wip',
  );
  assertEqual(issueCheck.value, '31.0 kg', 'material issue check value');
  assertEqual(issueCheck.holds, true, 'material issue check holds');
  const missingIssue = await call(base, stockRoute('/material-issues/MI-NOPE'), {
    session: owner,
  });
  assertState(missingIssue, 404, 'Stock issue · not found', 'missing material issue');

  const day = await call(base, stockRoute('/materials?date=2026-12-01'), { session: supervisor });
  assertEqual(day.status, 200, 'material day status');
  assertEqual(day.body.openingKg, 0, 'material day opening');
  assertEqual(day.body.receivedKg, 32, 'material day received after issue');
  assertEqual(day.body.issuedKg, 31, 'material day issued');
  assertEqual(day.body.onHandKg, 1, 'material day on hand');
  assertEqual(day.body.receivedMinor, 230400, 'material day received value');
  assertEqual(day.body.issuedMinor, 223200, 'material day issued value');
  assertEqual(day.body.onHandMinor, 7200, 'material day on hand value');
  assertEqual(day.body.movementCount, 2, 'material day store-only movement count');
  assertEqual(day.body.rows.filter((row) => row.document === 'MI-1201-2').length, 1,
    'one store-leg issue row');
  assert(day.body.rows.every((row) =>
    row.refType === 'goods_received' || row.refType === 'material_issue'),
  'material day has no machine legs');
  const dayCheck = findCheck(day.body.checks, 'Check · 0.0 + 32.0 − 31.0 = 1.0 kg');
  assertEqual(dayCheck.value, '1.0 kg', 'material day check value');
  assertEqual(dayCheck.holds, true, 'material day check holds');
  console.log('PASS material issue lot-cost inheritance, store parity and shortage refusal');

  const bill = await call(base, payablesRoute('/bills'), {
    method: 'POST',
    session: accountant,
    csrf: accountant.csrf,
    body: billBody(),
  });
  assertEqual(bill.status, 201, 'record bill status');
  assertEqual(bill.body.docNo, 'FB-8841', 'bill doc');
  assertEqual(bill.body.supplierName, 'Plastic Ltd', 'bill supplier name');
  assertEqual(bill.body.goodsReceivedDocNo, 'GR-0001', 'bill goods received');
  assertEqual(bill.body.netMinor, 230400, 'bill net');
  assertEqual(bill.body.totalMinor, 230400, 'bill total');
  assertEqual(bill.body.status, 'open', 'bill status');
  const duplicateBill = await call(base, payablesRoute('/bills'), {
    method: 'POST',
    session: accountant,
    csrf: accountant.csrf,
    body: billBody(),
  });
  assertState(duplicateBill, 409, 'Supplier bill · document exists', 'duplicate bill');
  const supervisorBill = await call(base, payablesRoute('/bills'), {
    method: 'POST',
    session: supervisor,
    csrf: supervisor.csrf,
    body: billBody({ docNo: 'FB-8842' }),
  });
  assertState(supervisorBill, 403, 'Access · not permitted', 'supervisor bill write');
  const ownerBill = await call(base, payablesRoute('/bills'), {
    method: 'POST',
    session: owner,
    csrf: owner.csrf,
    body: billBody({ docNo: 'FB-8843' }),
  });
  assertState(ownerBill, 403, 'Access · not permitted', 'owner bill write');
  const noCsrfBill = await call(base, payablesRoute('/bills'), {
    method: 'POST',
    session: accountant,
    body: billBody({ docNo: 'FB-8844' }),
  });
  assertState(noCsrfBill, 403, 'Access · not permitted', 'bill without CSRF');
  const malformedBill = await call(base, payablesRoute('/bills'), {
    method: 'POST',
    session: accountant,
    csrf: accountant.csrf,
    body: '{',
  });
  assertState(malformedBill, 400, 'Supplier bill · unreadable', 'malformed bill');
  const unknownSupplierBill = await call(base, payablesRoute('/bills'), {
    method: 'POST',
    session: accountant,
    csrf: accountant.csrf,
    body: billBody({ docNo: 'FB-8845', supplierCode: 'NOPE' }),
  });
  assertState(unknownSupplierBill, 422, 'Supplier bill · supplier not found',
    'unknown bill supplier');
  const dueBeforeIssue = await call(base, payablesRoute('/bills'), {
    method: 'POST',
    session: accountant,
    csrf: accountant.csrf,
    body: billBody({ docNo: 'FB-8846', dueDate: '2026-11-30' }),
  });
  assertState(dueBeforeIssue, 422, 'Supplier bill · due before issue', 'due before issue');
  const billList = await call(base, payablesRoute('/bills?supplier=PLASTIC'), { session: owner });
  assertEqual(billList.status, 200, 'bill list status');
  assertEqual(billList.body.total, 1, 'bill list total');
  const missingBill = await call(base, payablesRoute('/bills/FB-NOPE'), { session: accountant });
  assertState(missingBill, 404, 'Supplier bill · not found', 'missing bill');

  const document = await call(base, payablesRoute('/bills/FB-8841'), { session: accountant });
  assertEqual(document.status, 200, 'bill document status');
  const evidence = document.body.lots[0];
  assertEqual(evidence.lot, 'FL-2026-119', 'bill lot');
  assertEqual(evidence.received, 32, 'bill lot received');
  assertEqual(evidence.issued, 31, 'bill lot issued');
  assertEqual(evidence.onHand, 1, 'bill lot on hand');
  assertEqual(evidence.unitCostMinor, 7200, 'bill lot cost');
  assertEqual(evidence.billedQuantity, 32, 'bill lot billed quantity');
  assertEqual(evidence.balances, true, 'bill lot balances');
  assertEqual(evidence.coveredByBill, true, 'bill lot covered by bill');
  const billCheck = findCheck(document.body.checks, 'Check · issued + on hand = received');
  assertEqual(billCheck.value, '1', 'bill lot check value');
  assertEqual(billCheck.holds, true, 'bill lot check holds');

  const linkedReceipt = await call(base, stockRoute('/goods-received/GR-0001'), {
    session: supervisor,
  });
  assertEqual(linkedReceipt.status, 200, 'linked receipt status');
  assertEqual(
    findCheck(linkedReceipt.body.checks, 'Check · delivery value = FB-8841').holds,
    true,
    'delivery value matches bill',
  );
  const lotCheck = findCheck(
    linkedReceipt.body.checks,
    'Check · 0.0 + 32.0 − 31.0 kg issued',
  );
  assertEqual(lotCheck.value, '1.0 kg on hand', 'receipt lot check value');
  assertEqual(lotCheck.holds, true, 'receipt lot check holds');

  const position = await call(base, stockRoute('/position?date=2026-12-01'), { session: owner });
  assertEqual(position.status, 200, 'stock position status');
  const rawLane = position.body.lanes.find((lane) => lane.key === 'raw');
  assertEqual(rawLane.live, true, 'raw lane live');
  assertEqual(rawLane.valueMinor, 7200, 'raw lane value');
  assertEqual(rawLane.basis, 'film 1.0 kg in 1 lot at 72.00/kg', 'raw lane basis');
  assertEqual(position.body.rows.length, 1, 'position row count');
  assertEqual(position.body.rows[0].item, 'Film', 'position item');
  assertEqual(position.body.rows[0].batchLot, 'FL-2026-119', 'position lot');
  assertEqual(position.body.rows[0].quantity, 1, 'position quantity');
  assertEqual(position.body.rows[0].unitCostMinor, 7200, 'position lot cost');
  assertEqual(position.body.rows[0].valueMinor, 7200, 'position value');
  assertEqual(position.body.totals.valueMinor, 7200, 'position totals value');
  assertEqual(position.body.totals.onHand, '1.0 kg', 'position totals on hand');
  assertEqual(findCheck(position.body.checks,
    'Check · raw materials + work in progress + finished goods = 72.00').holds,
  true, 'position check holds');
  console.log('PASS supplier bill, lot evidence and stock position parity');

  const health = await call(base, tenantRoute('/health'));
  assertEqual(health.status, 200, 'health status');
  assertEqual(health.body.schema.applied, 29, 'schema applied');
  assertEqual(health.body.schema.pending, 0, 'schema pending');
  assertEqual(health.body.schema.latest, '0029 · ops request errors', 'schema latest');
  assertEqual(health.body.storage.tables, 97, 'schema tables');
  console.log(
    `PASS stock health · schema ${health.body.schema.applied}/${health.body.schema.pending}`
      + ` · ${health.body.storage.tables} tables · SQLite ${Math.round(health.body.storage.sqliteBytes / 1024)} KB`,
  );

  console.log('STOCK SMOKE PASS');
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
