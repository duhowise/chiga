#!/usr/bin/env node
// R-27 runtime smoke: staff register, advance, payroll run posting net pay,
// deductions and employer cost, duplicate refusal, trial balance and P&L tie.
import { spawn } from 'node:child_process';
import { pbkdf2Sync } from 'node:crypto';
import { stopWranglerTree } from './wrangler-worker.mjs';
import { mkdtemp, rm } from 'node:fs/promises';
import { tmpdir } from 'node:os';
import net from 'node:net';
import path from 'node:path';
import { fileURLToPath } from 'node:url';
import { signupBody } from './smoke-signup.mjs';

const ROOT = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '..');
const WORKER_DIR = path.join(ROOT, 'src', 'Chiga.Worker');
const SHOP = 'payroll-shop';
const LOGIN = 'owner@payroll.gh';
const PASSWORD = 'Str0ng!Pass2026';
const COOKIE = '__Host-chiga_session';

const assert = (condition, message) => {
  if (!condition) throw new Error(message);
};
const assertEqual = (actual, expected, label) => {
  if (actual !== expected) {
    throw new Error(`${label}: expected ${JSON.stringify(expected)}, got ${JSON.stringify(actual)}`);
  }
};
const freePort = () => new Promise((resolve, reject) => {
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
const tenant = (suffix = '') => `/api/v1/tenants/${SHOP}${suffix}`;
const sleep = (ms) => new Promise((resolve) => setTimeout(resolve, ms));

async function call(base, route, { method = 'GET', session = null, csrf = null, body } = {}) {
  const headers = {};
  if (session) headers.cookie = session.cookie;
  if (csrf) headers['x-csrf-token'] = csrf;
  let payload;
  if (body !== undefined) {
    headers['content-type'] = 'application/json';
    payload = JSON.stringify(body);
  }
  const response = await fetch(base + route, { method, headers, body: payload });
  const text = await response.text();
  let parsed = null;
  if (text) {
    try { parsed = JSON.parse(text); } catch { parsed = text; }
  }
  const raw = typeof response.headers.getSetCookie === 'function'
    ? response.headers.getSetCookie()
    : [response.headers.get('set-cookie')];
  return { status: response.status, body: parsed, cookies: raw.filter(Boolean) };
}

let child = null;
let persistDir = null;
const logs = [];
async function stopWorker() {
  if (child) {
    const proc = child;
    child = null;
    stopWranglerTree(proc, 'SIGTERM');
    await sleep(500);
    stopWranglerTree(proc, 'SIGKILL');
  }
  if (persistDir) {
    await rm(persistDir, { recursive: true, force: true }).catch(() => {});
  }
}

async function main() {
  const port = await freePort();
  persistDir = await mkdtemp(path.join(tmpdir(), 'chiga-payroll-smoke-'));
  const base = `http://127.0.0.1:${port}`;
  child = spawn('npx', [
    '--yes', 'wrangler', 'dev',
    '--config', 'wrangler.jsonc',
    '--ip', '127.0.0.1',
    '--port', String(port),
    '--log-level', 'error',
    '--show-interactive-dev-session=false',
    '--var', 'PLATFORM_OPERATOR_LOGIN:platform@chiga.local',
    '--var', 'PLATFORM_OPERATOR_PASSWORD:platform-local-2026',
    '--var', 'PLATFORM_OPERATOR_NAME:Platform Operator',
    '--persist-to', persistDir,
  ], {
    cwd: WORKER_DIR,
    env: { ...process.env, WRANGLER_SEND_METRICS: 'false', WRANGLER_HIDE_BANNER: 'true' },
    stdio: ['ignore', 'pipe', 'pipe'],
  });
  child.stdout.on('data', (chunk) => logs.push(chunk.toString()));
  child.stderr.on('data', (chunk) => logs.push(chunk.toString()));
  const deadline = Date.now() + 240000;
  let ready = false;
  while (Date.now() < deadline) {
    if (child.exitCode !== null) {
      throw new Error(`wrangler dev exited early (${child.exitCode})\n${logs.join('').slice(-2000)}`);
    }
    try {
      const response = await fetch(base + '/health');
      if (response.ok) { ready = true; break; }
    } catch { /* worker starting */ }
    await sleep(500);
  }
  if (!ready) throw new Error(`worker did not become ready\n${logs.join('').slice(-2000)}`);
  console.log(`fresh workerd ready on ${base}`);

  const onboarded = await call(base, '/api/v1/public/onboarding', {
    method: 'POST',
    body: await signupBody(base, call, {
      shopName: 'Payroll Pure Water', shopCode: SHOP, manifestName: 'Payroll',
      paymentInstruction: 'Pay MoMo', ownerFirstName: 'Ama', ownerLastName: 'Mensah',
      ownerLogin: LOGIN, ownerPassword: PASSWORD, unitsPerBag: 30, sachetVolumeMl: 500,
      shelfLifeDays: 90, productSku: 'SACHET-BAG', productName: 'Sachet water · bag',
      bagPriceMinor: 1200, currency: 'GHS', cashAccountName: 'Cash box',
      momoWalletName: 'MTN MoMo', momoMsisdn: '0244000001', momoFloatTargetMinor: 0,
    }),
  });
  assertEqual(onboarded.status, 201, 'onboarding status');
  const signedIn = await call(base, tenant('/access/sessions'), {
    method: 'POST', body: { login: LOGIN, password: PASSWORD },
  });
  assertEqual(signedIn.status, 200, 'owner sign-in');
  const raw = signedIn.cookies.find((cookie) => cookie.startsWith(`${COOKIE}=`));
  assert(raw, 'missing session cookie');
  const session = { cookie: raw.split(';')[0] };
  const csrf = signedIn.body.csrfToken;

  async function createRoleUser(name, login, password, role) {
    const user = await call(base, tenant('/access/users'), {
      method: 'POST', session, csrf, body: { name, login, password },
    });
    assertEqual(user.status, 201, `create ${role} user status`);
    const assigned = await call(base, tenant(`/access/roles/${role}/members/${user.body.id}`), {
      method: 'PUT', session, csrf,
    });
    assertEqual(assigned.status, 200, `assign ${role} status`);
    const roleSignIn = await call(base, tenant('/access/sessions'), {
      method: 'POST', body: { login, password },
    });
    assertEqual(roleSignIn.status, 200, `${role} sign-in status`);
    const roleCookie = roleSignIn.cookies.find((cookie) => cookie.startsWith(`${COOKIE}=`));
    assert(roleCookie, `missing ${role} session cookie`);
    return { session: { cookie: roleCookie.split(';')[0] }, csrf: roleSignIn.body.csrfToken };
  }

  const accountantAuth = await createRoleUser(
    'Comfort Boateng', 'accountant@payroll.gh', 'Accountant-pass-1', 'accountant');
  const supervisorAuth = await createRoleUser(
    'Yaw Mensah', 'supervisor@payroll.gh', 'Supervisor-pass-1', 'supervisor');
  const accountant = accountantAuth.session;
  const accountantCsrf = accountantAuth.csrf;
  const supervisor = supervisorAuth.session;
  const supervisorCsrf = supervisorAuth.csrf;

  const accounts = await call(base, tenant('/money/accounts'), { session });
  assertEqual(accounts.status, 200, 'accounts status');
  const cash = accounts.body.accounts.find((item) => item.kind === 'cash');
  assert(cash, 'cash account missing');
  const opening = await call(base, tenant('/opening/cash'), {
    method: 'POST', session, csrf,
    body: {
      businessDate: '2026-12-01', accountCode: cash.code, amountMinor: 500000,
      currency: 'GHS', evidence: 'opening count 30 November',
    },
  });
  assertEqual(opening.status, 200, 'opening cash status');

  const line = await call(base, tenant('/configuration/product-lines'), {
    method: 'POST', session, csrf,
    body: { code: 'dispenser19l', atomicUnit: 'bottle', unitsPerSellable: 1,
      unitVolumeMl: 19000, returnable: true },
  });
  assertEqual(line.status, 201, 'dispenser line status');
  const product = await call(base, tenant('/configuration/products'), {
    method: 'POST', session, csrf,
    body: { lineCode: 'dispenser19l', sku: 'DISP-19L', name: '19 L dispenser bottle',
      volumeMl: 19000, shelfLifeDays: 90 },
  });
  assertEqual(product.status, 201, 'dispenser product status');
  const deposit = await call(base, tenant('/returnables/deposits'), {
    method: 'POST', session: accountant, csrf: accountantCsrf,
    body: { businessDate: '2026-12-20', customerCode: 'C-10',
      customerName: 'Ashaiman Lorry Station Kiosk #4', productSku: 'DISP-19L',
      containerKind: 'bottle', quantity: 10, depositMinor: 50000,
      accountCode: cash.code, reference: 'DEP-20-01', evidence: '10 bottles signed out' },
  });
  assertEqual(deposit.status, 200, 'deposit status');
  assertEqual(deposit.body.movement.movementNo, 'DEP-0001', 'deposit movement');
  const returned = await call(base, tenant('/returnables/returns'), {
    method: 'POST', session: accountant, csrf: accountantCsrf,
    body: { businessDate: '2026-12-20', customerCode: 'C-10', productSku: 'DISP-19L',
      containerKind: 'bottle', quantity: 6, missingQuantity: 2, refundMinor: 30000,
      accountCode: cash.code, reference: 'RET-20-01', evidence: '6 returned, 2 missing' },
  });
  assertEqual(returned.status, 200, 'return status');
  assertEqual(returned.body.movement.forfeitMinor, 10000, 'forfeited deposit');
  const returnables = await call(base, tenant('/returnables'), { session: accountant });
  assertEqual(returnables.status, 200, 'returnables summary');
  assertEqual(returnables.body.containersWithCustomers, 2, 'containers with customers');
  assertEqual(returnables.body.depositHeldMinor, 10000, 'deposit held');

  const supplier = await call(base, tenant('/payables/suppliers'), {
    method: 'POST', session: accountant, csrf: accountantCsrf,
    body: { code: 'SUP-RENT', name: 'Ashaiman Landlord', type: 'landlord' },
  });
  assertEqual(supplier.status, 201, 'supplier status');
  const template = await call(base, tenant('/recurring'), {
    method: 'POST', session: accountant, csrf: accountantCsrf,
    body: { name: 'Shop rent', category: 'rent', supplierCode: 'SUP-RENT',
      expectedMinor: 20000, frequency: 'monthly', nextDue: '2026-12-05',
      evidence: 'tenancy agreement' },
  });
  assertEqual(template.status, 200, 'recurring template');
  const occurrence = await call(base, tenant('/recurring/REC-0001/post'), {
    method: 'POST', session: accountant, csrf: accountantCsrf,
    body: { businessDate: '2026-12-05', actualMinor: 20000, evidence: 'December rent' },
  });
  assertEqual(occurrence.status, 200, 'recurring occurrence');
  const duplicateOccurrence = await call(base, tenant('/recurring/REC-0001/post'), {
    method: 'POST', session: accountant, csrf: accountantCsrf,
    body: { businessDate: '2026-12-05', actualMinor: 20000, evidence: 'duplicate' },
  });
  assertEqual(duplicateOccurrence.status, 409, 'recurring duplicate');
  const asset = await call(base, tenant('/fixed-assets'), {
    method: 'POST', session: accountant, csrf: accountantCsrf,
    body: { acquisitionDate: '2026-12-02', name: 'Sealing machine #3',
      category: 'machinery', costMinor: 120000, residualMinor: 0,
      usefulLifeMonths: 12, accountCode: cash.code, evidence: 'invoice 991' },
  });
  assertEqual(asset.status, 200, 'asset status');
  const depreciation = await call(base, tenant('/fixed-assets/depreciation'), {
    method: 'POST', session: accountant, csrf: accountantCsrf,
    body: { periodKey: '2026-12', businessDate: '2026-12-31', evidence: 'December' },
  });
  assertEqual(depreciation.status, 200, 'depreciation status');
  assertEqual(depreciation.body.totalMinor, 10000, 'depreciation amount');
  const duplicateDepreciation = await call(base, tenant('/fixed-assets/depreciation'), {
    method: 'POST', session: accountant, csrf: accountantCsrf,
    body: { periodKey: '2026-12', businessDate: '2026-12-31', evidence: 'duplicate' },
  });
  assertEqual(duplicateDepreciation.status, 409, 'depreciation duplicate');
  const loan = await call(base, tenant('/loans'), {
    method: 'POST', session: accountant, csrf: accountantCsrf,
    body: { lenderName: 'Ghana SME Bank', principalMinor: 100000,
      annualRateBps: 1200, termMonths: 2, startDate: '2026-12-01',
      accountCode: cash.code, evidence: 'facility letter' },
  });
  assertEqual(loan.status, 200, 'loan status');
  const loanPayment = await call(base, tenant('/loans/LN-0001/payments'), {
    method: 'POST', session: accountant, csrf: accountantCsrf,
    body: { installmentNo: 1, businessDate: '2026-12-31',
      accountCode: cash.code, evidence: 'direct debit 1' },
  });
  assertEqual(loanPayment.status, 200, 'loan payment');
  const duplicateLoan = await call(base, tenant('/loans/LN-0001/payments'), {
    method: 'POST', session: accountant, csrf: accountantCsrf,
    body: { installmentNo: 1, businessDate: '2026-12-31',
      accountCode: cash.code, evidence: 'duplicate' },
  });
  assertEqual(duplicateLoan.status, 409, 'loan duplicate');

  const trial = await call(base, tenant('/trial-balance?date=2026-12-31'), { session: accountant });
  assertEqual(trial.status, 200, 'trial balance status');
  assertEqual(trial.body.differenceMinor, 0, 'trial balance difference');
  const statements = await call(base, tenant('/statements?date=2026-12-31'), { session: accountant });
  assertEqual(statements.body.balanceSheetBalanced, true, 'balance sheet');
  assertEqual(statements.body.cashFlowBalanced, true, 'cash flow');
  assertEqual(statements.body.netMinor, -21000, 'statements net');
  assertEqual(statements.body.cashClosingMinor, 449000, 'cash closing');

  const guardrail = await call(base, tenant('/pricing/guardrails'), {
    method: 'POST', session, csrf,
    body: { productSku: 'SACHET-BAG', customerTier: 'retail', scope: 'association',
      floorMinor: 1000, ceilingMinor: 1500, effectiveFrom: '2026-12-01',
      effectiveTo: '2026-12-31', evidence: 'association circular' },
  });
  assertEqual(guardrail.status, 200, 'guardrail status');
  const override = await call(base, tenant('/pricing/overrides'), {
    method: 'POST', session: supervisor, csrf: supervisorCsrf,
    body: { businessDate: '2026-12-10', customerCode: 'C-01',
      customerName: 'Maame Serwaa Provisions', productSku: 'SACHET-BAG',
      customerTier: 'retail', scope: 'association', proposedPriceMinor: 900,
      reason: 'promotion', evidence: 'promo brief' },
  });
  assertEqual(override.status, 200, 'override request');
  assertEqual(override.body.status, 'pending', 'override pending');

  const paye = await call(base, tenant('/tax-breadth/paye?period=2026-12'), { session: accountant });
  assertEqual(paye.status, 200, 'paye return');
  const corporate = await call(base, tenant('/tax-breadth/corporate?year=2026&taxRateBps=2500'), { session: accountant });
  assertEqual(corporate.status, 200, 'corporate return');
  const corporateFiling = await call(base, tenant('/tax-breadth/corporate'), {
    method: 'POST', session: accountant, csrf: accountantCsrf,
    body: { year: '2026', taxRateBps: 2500, note: 'annual' },
  });
  assertEqual(corporateFiling.status, 200, 'corporate filing');
  const duplicateCorporate = await call(base, tenant('/tax-breadth/corporate'), {
    method: 'POST', session: accountant, csrf: accountantCsrf,
    body: { year: '2026', taxRateBps: 2500 },
  });
  assertEqual(duplicateCorporate.status, 409, 'corporate duplicate');

  const trend = await call(base, tenant('/reports/cost-trend?from=2026-12-01&to=2026-12-31'), { session });
  assertEqual(trend.status, 200, 'cost trend');
  const margin = await call(base, tenant('/reports/route-margin?from=2026-12-01&to=2026-12-31'), { session });
  assertEqual(margin.status, 200, 'route margin');
  const variances = await call(base, tenant('/reports/open-variances?asOf=2026-12-31'), { session });
  assertEqual(variances.status, 200, 'variance dashboard');
  for (const kind of ['profit_and_loss', 'balance_sheet', 'cash_flow']) {
    const doc = await call(base, tenant(`/reports/documents/${kind}?date=2026-12-31`), { session });
    assertEqual(doc.status, 200, `${kind} document`);
  }

  // R-29 · statement import: provenance, dedupe, matched/unmatched, explicit accept/reject
  const statementRequest = {
    accountCode: cash.code,
    sourceName: 'GCB statement',
    statementRef: 'ST-12',
    lines: [
      { lineNo: 1, valueDate: '2026-12-20', narration: 'Customer deposit',
        payee: 'Ashaiman Lorry Station Kiosk #4', amountMinor: 50000,
        direction: 'in', reference: 'ST-12-1' },
      { lineNo: 2, valueDate: '2026-12-21', narration: 'Diesel for generator',
        payee: 'GOIL', amountMinor: 2000, direction: 'out', reference: 'ST-12-2' },
    ],
  };
  const imported = await call(base, tenant('/statement-imports'), {
    method: 'POST', session, csrf, body: statementRequest,
  });
  assertEqual(imported.status, 200, 'statement import status');
  assertEqual(imported.body.batchNo, 'STMT-0001', 'statement batch no');
  assertEqual(imported.body.addedCount, 2, 'statement added');
  assertEqual(imported.body.duplicateCount, 0, 'statement duplicates');
  assertEqual(imported.body.matchedCount, 1, 'statement matched');
  assertEqual(imported.body.unmatchedCount, 1, 'statement unmatched');
  const matchedLine = imported.body.lines.find((line) => line.lineNo === 1);
  assertEqual(matchedLine.state, 'matched', 'statement line 1 state');
  assertEqual(matchedLine.matchedMovementNo, 'DEP-0001', 'statement line 1 match');
  const unmatchedLine = imported.body.lines.find((line) => line.lineNo === 2);
  assertEqual(unmatchedLine.state, 'unmatched', 'statement line 2 state');
  assertEqual(unmatchedLine.narration, 'Diesel for generator', 'statement narration');
  assertEqual(unmatchedLine.payee, 'GOIL', 'statement payee');
  assertEqual(unmatchedLine.postedMovementNo, null, 'statement line 2 unposted');
  const reimported = await call(base, tenant('/statement-imports'), {
    method: 'POST', session, csrf, body: statementRequest,
  });
  assertEqual(reimported.body.addedCount, 0, 'statement reimport added');
  assertEqual(reimported.body.duplicateCount, 2, 'statement reimport duplicates');
  const statementBatches = await call(base, tenant('/statement-imports'), { session });
  assertEqual(statementBatches.body.count, 1, 'statement batch count');
  assertEqual(statementBatches.body.lineCount, 2, 'statement line count');
  const acceptedMatch = await call(base, tenant('/statement-imports/STMT-0001/lines/1/accept'), {
    method: 'POST', session, csrf,
  });
  assertEqual(acceptedMatch.status, 200, 'statement accept match status');
  const acceptedMatchLine = acceptedMatch.body.lines.find((line) => line.lineNo === 1);
  assertEqual(acceptedMatchLine.state, 'accepted', 'match line accepted');
  assertEqual(acceptedMatchLine.postedMovementNo, 'DEP-0001', 'match keeps the movement');
  const repeatAccept = await call(base, tenant('/statement-imports/STMT-0001/lines/1/accept'), {
    method: 'POST', session, csrf,
  });
  assertEqual(repeatAccept.status, 409, 'repeat accept status');
  assertEqual(repeatAccept.body.error, 'Statement import · already accepted', 'repeat accept state');
  const acceptedUnmatched = await call(base, tenant('/statement-imports/STMT-0001/lines/2/accept'), {
    method: 'POST', session, csrf,
  });
  assertEqual(acceptedUnmatched.status, 200, 'statement accept unmatched status');
  const postedLine = acceptedUnmatched.body.lines.find((line) => line.lineNo === 2);
  assertEqual(postedLine.state, 'accepted', 'unmatched line accepted');
  assertEqual(postedLine.postedMovementNo, 'SI-0002', 'unmatched line movement');
  const rejectedBatch = await call(base, tenant('/statement-imports'), {
    method: 'POST', session, csrf,
    body: {
      accountCode: cash.code, sourceName: 'GCB statement', statementRef: 'ST-12b',
      lines: [{ lineNo: 1, valueDate: '2026-12-22', narration: 'Unknown transfer',
        payee: 'Unknown', amountMinor: 1000, direction: 'out' }],
    },
  });
  assertEqual(rejectedBatch.body.batchNo, 'STMT-0003', 'second batch no');
  const rejectedLine = await call(base, tenant('/statement-imports/STMT-0003/lines/1/reject'), {
    method: 'POST', session, csrf, body: { reason: 'Not ours' },
  });
  assertEqual(rejectedLine.status, 200, 'statement reject status');
  assertEqual(rejectedLine.body.lines[0].state, 'rejected', 'rejected line state');
  assertEqual(rejectedLine.body.lines[0].rejectReason, 'Not ours', 'rejected reason');
  const acceptRejected = await call(base, tenant('/statement-imports/STMT-0003/lines/1/accept'), {
    method: 'POST', session, csrf,
  });
  assertEqual(acceptRejected.status, 409, 'accept rejected status');
  assertEqual(acceptRejected.body.error, 'Statement import · already rejected', 'accept rejected state');
  const missingBatch = await call(base, tenant('/statement-imports/STMT-NOPE'), { session });
  assertEqual(missingBatch.status, 404, 'statement missing batch status');

  // R-28 · replenishment: reorder point, cover days and the purchase order lifecycle
  const filmSupplier = await call(base, tenant('/payables/suppliers'), {
    method: 'POST', session: accountant, csrf: accountantCsrf,
    body: { code: 'SUP-FILM', name: 'PolyPack Ghana', type: 'Film' },
  });
  assertEqual(filmSupplier.status, 201, 'film supplier status');
  const ownerSetting = await call(base, tenant('/replenishment/settings'), {
    method: 'POST', session, csrf,
    body: { material: 'film', reorderPointQuantity: 50, coverDays: 7, unit: 'kg' },
  });
  assertEqual(ownerSetting.status, 403, 'owner replenishment setting refusal');
  const noCsrfSetting = await call(base, tenant('/replenishment/settings'), {
    method: 'POST', session: supervisor,
    body: { material: 'film', reorderPointQuantity: 50, coverDays: 7, unit: 'kg' },
  });
  assertEqual(noCsrfSetting.status, 403, 'replenishment setting CSRF refusal');
  const setting = await call(base, tenant('/replenishment/settings'), {
    method: 'POST', session: supervisor, csrf: supervisorCsrf,
    body: { material: 'film', reorderPointQuantity: 50, coverDays: 7, unit: 'kg' },
  });
  assertEqual(setting.status, 200, 'replenishment setting status');
  assertEqual(setting.body.coverDays, 7, 'replenishment cover days');
  const settings = await call(base, tenant('/replenishment/settings'), { session: supervisor });
  assertEqual(settings.body.items.length, 1, 'replenishment settings count');
  const low = await call(base, tenant('/replenishment?date=2026-12-10'), { session: supervisor });
  assertEqual(low.status, 200, 'replenishment dashboard status');
  assertEqual(low.body.lowCount, 1, 'replenishment low count');
  assertEqual(low.body.items[0].state, 'low', 'replenishment low state');
  assertEqual(low.body.items[0].stateLabel, 'Low', 'replenishment low label');
  assertEqual(low.body.items[0].onHandQuantity, 0, 'replenishment on hand');
  const order = await call(base, tenant('/replenishment/orders'), {
    method: 'POST', session: supervisor, csrf: supervisorCsrf,
    body: { poNo: 'PO-0001', supplierCode: 'SUP-FILM', material: 'film', quantity: 100,
      unit: 'kg', unitCostMinor: 7200, currency: 'GHS', orderDate: '2026-12-09',
      expectedDate: '2026-12-15', note: 'Restock film' },
  });
  assertEqual(order.status, 200, 'purchase order status');
  assertEqual(order.body.status, 'draft', 'purchase order draft');
  assertEqual(order.body.statusLabel, 'Draft', 'purchase order draft label');
  const duplicateOrder = await call(base, tenant('/replenishment/orders'), {
    method: 'POST', session: supervisor, csrf: supervisorCsrf,
    body: { poNo: 'PO-0001', supplierCode: 'SUP-FILM', material: 'film', quantity: 100,
      unit: 'kg', unitCostMinor: 7200, currency: 'GHS', orderDate: '2026-12-09' },
  });
  assertEqual(duplicateOrder.status, 409, 'duplicate purchase order status');
  assertEqual(duplicateOrder.body.error, 'Replenishment · order exists', 'duplicate purchase order state');
  const sent = await call(base, tenant('/replenishment/orders/PO-0001/send'), {
    method: 'POST', session: supervisor, csrf: supervisorCsrf,
  });
  assertEqual(sent.status, 200, 'purchase order send status');
  assertEqual(sent.body.status, 'sent', 'purchase order sent');
  const missingReceipt = await call(base, tenant('/replenishment/orders/PO-0001/receive'), {
    method: 'POST', session: supervisor, csrf: supervisorCsrf,
    body: { goodsReceivedDocNo: 'GR-NOPE' },
  });
  assertEqual(missingReceipt.status, 422, 'missing goods received status');
  assertEqual(missingReceipt.body.error, 'Replenishment · goods received not found', 'missing goods received state');
  const filmReceipt = await call(base, tenant('/stock/goods-received'), {
    method: 'POST', session: supervisor, csrf: supervisorCsrf,
    body: { docNo: 'GR-0002', businessDate: '2026-12-10', supplierCode: 'SUP-FILM',
      deliveryNote: 'DN-0002', receivedBy: 'Yaw Mensah', location: 'depot', currency: 'GHS',
      lines: [{ materialCode: 'film', description: 'LDPE film', lot: 'FL-0002',
        quantity: 100, unit: 'kg', unitCostMinor: 7200, currency: 'GHS' }] },
  });
  assertEqual(filmReceipt.status, 201, 'film goods received status');
  const received = await call(base, tenant('/replenishment/orders/PO-0001/receive'), {
    method: 'POST', session: supervisor, csrf: supervisorCsrf,
    body: { goodsReceivedDocNo: 'GR-0002' },
  });
  assertEqual(received.status, 200, 'purchase order receive status');
  assertEqual(received.body.status, 'received', 'purchase order received');
  assertEqual(received.body.goodsReceivedDocNo, 'GR-0002', 'purchase order receipt doc');
  const covered = await call(base, tenant('/replenishment?date=2026-12-10'), { session: supervisor });
  assertEqual(covered.body.lowCount, 0, 'replenishment covered count');
  assertEqual(covered.body.items[0].state, 'covered', 'replenishment covered state');
  assertEqual(covered.body.items[0].onHandQuantity, 100, 'replenishment covered on hand');
  const orderList = await call(base, tenant('/replenishment/orders'), { session: supervisor });
  assertEqual(orderList.body.count, 1, 'purchase order list count');
  const readOrder = await call(base, tenant('/replenishment/orders/PO-0001'), { session: supervisor });
  assertEqual(readOrder.status, 200, 'purchase order read status');
  const missingOrder = await call(base, tenant('/replenishment/orders/PO-NOPE'), { session: supervisor });
  assertEqual(missingOrder.status, 404, 'missing purchase order status');

  for (let attempt = 0; attempt < 5; attempt++) {
    const failed = await call(base, tenant('/access/sessions'), {
      method: 'POST', body: { login: 'ghost@payroll.gh', password: 'wrong-password' },
    });
    assertEqual(failed.status, 401, 'failed sign-in');
  }
  const locked = await call(base, tenant('/access/sessions'), {
    method: 'POST', body: { login: 'ghost@payroll.gh', password: 'wrong-password' },
  });
  assertEqual(locked.status, 429, 'lockout status');
  assertEqual(locked.body.error, 'Credentials · locked', 'lockout state');

  const platformSignIn = await call(base, '/api/v1/ops/sessions', {
    method: 'POST', body: { login: 'platform@chiga.local', password: 'platform-local-2026' },
  });
  assertEqual(platformSignIn.status, 200, 'platform sign-in');
  const platformCookie = platformSignIn.cookies.find((cookie) => cookie.startsWith('__Host-chiga_platform_session='));
  assert(platformCookie, 'platform cookie missing');
  const platform = { cookie: platformCookie.split(';')[0] };
  const pcsrf = platformSignIn.body.csrfToken;
  const listed = await call(base, '/api/v1/ops/tenants', { session: platform });
  assertEqual(listed.status, 200, 'platform tenant list');
  assert(listed.body.tenants.some((row) => row.tenant === SHOP), 'tenant row missing');
  // CHIGA-D-151: the platform list and detail read the OPS KV registry record
  // (`ops:tenant:<tenant>`) — no tenant DO call on a 10 ms Workers Free budget.
  const detail = await call(base, `/api/v1/ops/tenants/${SHOP}`, { session: platform });
  assertEqual(detail.status, 200, 'platform tenant detail');
  assertEqual(detail.body.tenant, SHOP, 'platform tenant detail id');
  assertEqual(detail.body.plan, 'standard', 'platform tenant detail plan');
  assertEqual(detail.body.suspended, false, 'platform tenant detail active');
  assertEqual(detail.body.lifecycle, 'active', 'platform tenant detail lifecycle');
  assertEqual(detail.body.lifecycleLabel, 'Active', 'platform tenant detail lifecycle label');
  const missingTenant = await call(base, '/api/v1/ops/tenants/no-such-shop', {
    session: platform,
  });
  assertEqual(missingTenant.status, 404, 'platform unknown tenant status');
  assertEqual(missingTenant.body.error, 'Tenant · not found', 'platform unknown tenant state');
  const edited = await call(base, `/api/v1/ops/tenants/${SHOP}`, {
    method: 'PUT', session: platform, csrf: pcsrf,
    body: { name: 'Payroll Pure Water Ltd', plan: 'pro' },
  });
  assertEqual(edited.status, 200, 'platform tenant edit');
  const detailEdited = await call(base, `/api/v1/ops/tenants/${SHOP}`, { session: platform });
  assertEqual(detailEdited.body.name, 'Payroll Pure Water Ltd', 'platform registry name');
  assertEqual(detailEdited.body.plan, 'pro', 'platform registry plan');
  const listedEdited = await call(base, '/api/v1/ops/tenants', { session: platform });
  const editedRow = (listedEdited.body.tenants ?? []).find((row) => row.tenant === SHOP);
  assertEqual(editedRow?.name, 'Payroll Pure Water Ltd', 'platform list registry name');
  // CHIGA-D-156 (BO-02): suspension is a shop state move — owner only, with an
  // approved reference from a second operator. Writes are refused; reads stay.
  const approverLogin = 'approver@chiga.test';
  const approverPassword = 'Platform pass 2026';
  const approverPrehash = pbkdf2Sync(
    approverPassword,
    `chiga-platform-prehash:v1:${approverLogin}`,
    600000,
    32,
    'sha256',
  ).toString('hex');
  const approverCreated = await call(base, '/api/v1/ops/operators', {
    method: 'POST', session: platform, csrf: pcsrf,
    body: { login: approverLogin, name: 'Approver', role: 'owner', prehash: approverPrehash },
  });
  assertEqual(approverCreated.status, 201, 'approver create status');
  const approverSignIn = await call(base, '/api/v1/ops/sessions', {
    method: 'POST', body: { login: approverLogin, prehash: approverPrehash },
  });
  assertEqual(approverSignIn.status, 200, 'approver sign-in status');
  const approverCookie = approverSignIn.cookies.find((cookie) => cookie.startsWith('__Host-chiga_platform_session='));
  assert(approverCookie, 'approver platform cookie missing');
  const approver = { cookie: approverCookie.split(';')[0] };
  const approverCsrf = approverSignIn.body.csrfToken;
  const suspendApproval = await call(base, '/api/v1/ops/approvals', {
    method: 'POST', session: platform, csrf: pcsrf,
    body: { action: 'tenant.suspend', subject: SHOP, reason: 'review' },
  });
  assertEqual(suspendApproval.status, 201, 'suspend approval request status');
  assertEqual(suspendApproval.body.state, 'pending', 'suspend approval pending');
  const suspendNoRef = await call(base, `/api/v1/ops/tenants/${SHOP}/suspend`, {
    method: 'POST', session: platform, csrf: pcsrf, body: { reasonCode: 'invoice_overdue' },
  });
  assertEqual(suspendNoRef.status, 422, 'platform suspend needs an approval');
  assertEqual(suspendNoRef.body.error, 'Approval · required', 'platform suspend approval refusal');
  const suspendApproved = await call(base, `/api/v1/ops/approvals/${suspendApproval.body.approvalNo}/decide`, {
    method: 'POST', session: approver, csrf: approverCsrf, body: { decision: 'approve' },
  });
  assertEqual(suspendApproved.status, 200, 'suspend approval decide status');
  assertEqual(suspendApproved.body.state, 'approved', 'suspend approval approved');
  const suspended = await call(base, `/api/v1/ops/tenants/${SHOP}/suspend`, {
    method: 'POST', session: platform, csrf: pcsrf,
    body: {
      approvalNo: suspendApproval.body.approvalNo,
      reasonCode: 'invoice_overdue',
      invoiceNo: 'SB-0001',
      note: 'review',
    },
  });
  assertEqual(suspended.status, 200, 'platform suspend');
  assertEqual(suspended.body.suspended, true, 'platform suspend answer');
  assertEqual(suspended.body.lifecycle, 'suspended', 'platform suspend lifecycle');
  const detailSuspended = await call(base, `/api/v1/ops/tenants/${SHOP}`, { session: platform });
  assertEqual(detailSuspended.body.suspended, true, 'platform registry suspended');
  assertEqual(detailSuspended.body.suspendedReason, 'invoice_overdue', 'platform registry reason');
  assertEqual(detailSuspended.body.lifecycle, 'suspended', 'platform registry lifecycle');
  const refused = await call(base, tenant('/meta/smoke.suspended'), {
    method: 'PUT', session, csrf, body: 'x',
  });
  assertEqual(refused.status, 403, 'suspended tenant write refusal');
  assertEqual(refused.body.error, 'Shop · suspended', 'suspended state');
  const readable = await call(base, tenant('/money/accounts'), { session });
  assertEqual(readable.status, 200, 'suspended tenant read stays open');
  const resumed = await call(base, `/api/v1/ops/tenants/${SHOP}/resume`, {
    method: 'POST', session: platform, csrf: pcsrf, body: {},
  });
  assertEqual(resumed.status, 200, 'platform resume');
  assertEqual(resumed.body.lifecycle, 'active', 'platform resume lifecycle');
  const detailResumed = await call(base, `/api/v1/ops/tenants/${SHOP}`, { session: platform });
  assertEqual(detailResumed.body.suspended, false, 'platform registry resumed');
  const accountsAfter = await call(base, tenant('/money/accounts'), { session });
  assertEqual(accountsAfter.status, 200, 'resumed tenant read');
  const refreshNoCsrf = await call(base, `/api/v1/ops/tenants/${SHOP}/refresh`, {
    method: 'POST', session: platform,
  });
  assertEqual(refreshNoCsrf.status, 403, 'platform tenant refresh needs csrf');
  const refreshed = await call(base, `/api/v1/ops/tenants/${SHOP}/refresh`, {
    method: 'POST', session: platform, csrf: pcsrf,
  });
  assertEqual(refreshed.status, 200, 'platform tenant refresh');
  assertEqual(refreshed.body.name, 'Payroll Pure Water Ltd', 'platform tenant refresh name');
  const refreshMissing = await call(base, '/api/v1/ops/tenants/no-such-shop/refresh', {
    method: 'POST', session: platform, csrf: pcsrf,
  });
  assertEqual(refreshMissing.status, 404, 'platform unknown tenant refresh status');
  assertEqual(refreshMissing.body.error, 'Tenant · not found', 'platform unknown refresh state');
  // CHIGA-D-152: Refresh all re-reads every registered tenant in one call.
  const refreshAllNoCsrf = await call(base, '/api/v1/ops/tenants/refresh-all', {
    method: 'POST', session: platform,
  });
  assertEqual(refreshAllNoCsrf.status, 403, 'platform refresh all needs csrf');
  const refreshedAll = await call(base, '/api/v1/ops/tenants/refresh-all', {
    method: 'POST', session: platform, csrf: pcsrf,
  });
  assertEqual(refreshedAll.status, 200, 'platform refresh all');
  assertEqual(refreshedAll.body.total, 1, 'platform refresh all total');
  assertEqual(refreshedAll.body.refreshed, 1, 'platform refresh all refreshed');
  assertEqual(refreshedAll.body.failed, 0, 'platform refresh all failed');
  assertEqual(refreshedAll.body.remaining, 0, 'platform refresh all remaining');

  console.log('PASS returnables deposit and missing-container forfeit');
  console.log('PASS recurring occurrence, fixed asset depreciation and loan repayment');
  console.log('PASS pricing guardrail and pending override');
  console.log('PASS tax breadth PAYE, corporate filing and duplicate lock');
  console.log('PASS management reporting and P&L/BS/CF documents');
  console.log('PASS statement import provenance, dedupe, match and explicit accept/reject');
  console.log('PASS replenishment low cover, purchase order lifecycle and goods receipt');
  console.log('PASS login lockout and platform tenant edit/suspend/resume');
  console.log('EXTENSIONS SMOKE PASS');
  return 0;
}

let exitCode = 0;
try {
  exitCode = await main();
} catch (error) {
  console.error(`EXTENSIONS SMOKE FAIL — ${error?.message ?? error}`);
  if (logs.length > 0) console.error(logs.join('').slice(-2000));
  exitCode = 1;
} finally {
  await stopWorker();
}
process.exit(exitCode);
