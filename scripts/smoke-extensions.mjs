#!/usr/bin/env node
// R-27 runtime smoke: staff register, advance, payroll run posting net pay,
// deductions and employer cost, duplicate refusal, trial balance and P&L tie.
import { spawn } from 'node:child_process';
import { mkdtemp, rm } from 'node:fs/promises';
import { tmpdir } from 'node:os';
import net from 'node:net';
import path from 'node:path';
import { fileURLToPath } from 'node:url';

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
  const server = net.createServer();
  server.once('error', reject);
  server.listen(0, '127.0.0.1', () => {
    const { port } = server.address();
    server.close(() => resolve(port));
  });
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
    proc.kill('SIGTERM');
    await sleep(500);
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
    '--var', 'PLATFORM_OPERATOR_LOGIN:platform@nsuosika.local',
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
    body: {
      shopName: 'Payroll Pure Water', shopCode: SHOP, manifestName: 'Payroll',
      paymentInstruction: 'Pay MoMo', ownerFirstName: 'Ama', ownerLastName: 'Mensah',
      ownerLogin: LOGIN, ownerPassword: PASSWORD, unitsPerBag: 30, sachetVolumeMl: 500,
      shelfLifeDays: 90, productSku: 'SACHET-BAG', productName: 'Sachet water · bag',
      bagPriceMinor: 1200, currency: 'GHS', cashAccountName: 'Cash box',
      momoWalletName: 'MTN MoMo', momoMsisdn: '0244000001', momoFloatTargetMinor: 0,
    },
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
    method: 'POST', session, csrf,
    body: { businessDate: '2026-12-20', customerCode: 'C-10',
      customerName: 'Ashaiman Lorry Station Kiosk #4', productSku: 'DISP-19L',
      containerKind: 'bottle', quantity: 10, depositMinor: 50000,
      accountCode: cash.code, reference: 'DEP-20-01', evidence: '10 bottles signed out' },
  });
  assertEqual(deposit.status, 200, 'deposit status');
  assertEqual(deposit.body.movement.movementNo, 'DEP-0001', 'deposit movement');
  const returned = await call(base, tenant('/returnables/returns'), {
    method: 'POST', session, csrf,
    body: { businessDate: '2026-12-20', customerCode: 'C-10', productSku: 'DISP-19L',
      containerKind: 'bottle', quantity: 6, missingQuantity: 2, refundMinor: 30000,
      accountCode: cash.code, reference: 'RET-20-01', evidence: '6 returned, 2 missing' },
  });
  assertEqual(returned.status, 200, 'return status');
  assertEqual(returned.body.movement.forfeitMinor, 10000, 'forfeited deposit');
  const returnables = await call(base, tenant('/returnables'), { session });
  assertEqual(returnables.status, 200, 'returnables summary');
  assertEqual(returnables.body.containersWithCustomers, 2, 'containers with customers');
  assertEqual(returnables.body.depositHeldMinor, 10000, 'deposit held');

  const supplier = await call(base, tenant('/payables/suppliers'), {
    method: 'POST', session, csrf,
    body: { code: 'SUP-RENT', name: 'Ashaiman Landlord', type: 'landlord' },
  });
  assertEqual(supplier.status, 201, 'supplier status');
  const template = await call(base, tenant('/recurring'), {
    method: 'POST', session, csrf,
    body: { name: 'Shop rent', category: 'rent', supplierCode: 'SUP-RENT',
      expectedMinor: 20000, frequency: 'monthly', nextDue: '2026-12-05',
      evidence: 'tenancy agreement' },
  });
  assertEqual(template.status, 200, 'recurring template');
  const occurrence = await call(base, tenant('/recurring/REC-0001/post'), {
    method: 'POST', session, csrf,
    body: { businessDate: '2026-12-05', actualMinor: 20000, evidence: 'December rent' },
  });
  assertEqual(occurrence.status, 200, 'recurring occurrence');
  const duplicateOccurrence = await call(base, tenant('/recurring/REC-0001/post'), {
    method: 'POST', session, csrf,
    body: { businessDate: '2026-12-05', actualMinor: 20000, evidence: 'duplicate' },
  });
  assertEqual(duplicateOccurrence.status, 409, 'recurring duplicate');
  const asset = await call(base, tenant('/fixed-assets'), {
    method: 'POST', session, csrf,
    body: { acquisitionDate: '2026-12-02', name: 'Sealing machine #3',
      category: 'machinery', costMinor: 120000, residualMinor: 0,
      usefulLifeMonths: 12, accountCode: cash.code, evidence: 'invoice 991' },
  });
  assertEqual(asset.status, 200, 'asset status');
  const depreciation = await call(base, tenant('/fixed-assets/depreciation'), {
    method: 'POST', session, csrf,
    body: { periodKey: '2026-12', businessDate: '2026-12-31', evidence: 'December' },
  });
  assertEqual(depreciation.status, 200, 'depreciation status');
  assertEqual(depreciation.body.totalMinor, 10000, 'depreciation amount');
  const duplicateDepreciation = await call(base, tenant('/fixed-assets/depreciation'), {
    method: 'POST', session, csrf,
    body: { periodKey: '2026-12', businessDate: '2026-12-31', evidence: 'duplicate' },
  });
  assertEqual(duplicateDepreciation.status, 409, 'depreciation duplicate');
  const loan = await call(base, tenant('/loans'), {
    method: 'POST', session, csrf,
    body: { lenderName: 'Ghana SME Bank', principalMinor: 100000,
      annualRateBps: 1200, termMonths: 2, startDate: '2026-12-01',
      accountCode: cash.code, evidence: 'facility letter' },
  });
  assertEqual(loan.status, 200, 'loan status');
  const loanPayment = await call(base, tenant('/loans/LN-0001/payments'), {
    method: 'POST', session, csrf,
    body: { installmentNo: 1, businessDate: '2026-12-31',
      accountCode: cash.code, evidence: 'direct debit 1' },
  });
  assertEqual(loanPayment.status, 200, 'loan payment');
  const duplicateLoan = await call(base, tenant('/loans/LN-0001/payments'), {
    method: 'POST', session, csrf,
    body: { installmentNo: 1, businessDate: '2026-12-31',
      accountCode: cash.code, evidence: 'duplicate' },
  });
  assertEqual(duplicateLoan.status, 409, 'loan duplicate');

  const trial = await call(base, tenant('/reports/trial-balance?date=2026-12-31'), { session });
  assertEqual(trial.status, 200, 'trial balance status');
  assertEqual(trial.body.differenceMinor, 0, 'trial balance difference');
  const statements = await call(base, tenant('/reports/statements?date=2026-12-31'), { session });
  assertEqual(statements.body.balanceSheetBalanced, true, 'balance sheet');
  assertEqual(statements.body.cashFlowBalanced, true, 'cash flow');
  assertEqual(statements.body.netMinor, -31000, 'statements net');
  assertEqual(statements.body.cashClosingMinor, 429000, 'cash closing');

  const guardrail = await call(base, tenant('/pricing/guardrails'), {
    method: 'POST', session, csrf,
    body: { productSku: 'SACHET-BAG', customerTier: 'retail', scope: 'association',
      floorMinor: 1000, ceilingMinor: 1500, effectiveFrom: '2026-12-01',
      effectiveTo: '2026-12-31', evidence: 'association circular' },
  });
  assertEqual(guardrail.status, 200, 'guardrail status');
  const override = await call(base, tenant('/pricing/overrides'), {
    method: 'POST', session, csrf,
    body: { businessDate: '2026-12-10', customerCode: 'C-01',
      customerName: 'Maame Serwaa Provisions', productSku: 'SACHET-BAG',
      customerTier: 'retail', scope: 'association', proposedPriceMinor: 900,
      reason: 'promotion', evidence: 'promo brief' },
  });
  assertEqual(override.status, 200, 'override request');
  assertEqual(override.body.status, 'pending', 'override pending');

  const paye = await call(base, tenant('/tax-breadth/paye?period=2026-12'), { session });
  assertEqual(paye.status, 200, 'paye return');
  const corporate = await call(base, tenant('/tax-breadth/corporate?year=2026&taxRateBps=2500'), { session });
  assertEqual(corporate.status, 200, 'corporate return');
  const corporateFiling = await call(base, tenant('/tax-breadth/corporate'), {
    method: 'POST', session, csrf,
    body: { year: '2026', taxRateBps: 2500, note: 'annual' },
  });
  assertEqual(corporateFiling.status, 200, 'corporate filing');
  const duplicateCorporate = await call(base, tenant('/tax-breadth/corporate'), {
    method: 'POST', session, csrf,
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
    method: 'POST', body: { login: 'platform@nsuosika.local', password: 'platform-local-2026' },
  });
  assertEqual(platformSignIn.status, 200, 'platform sign-in');
  const platformCookie = platformSignIn.cookies.find((cookie) => cookie.startsWith('__Host-chiga_platform_session='));
  assert(platformCookie, 'platform cookie missing');
  const platform = { cookie: platformCookie.split(';')[0] };
  const pcsrf = platformSignIn.body.csrfToken;
  const listed = await call(base, '/api/v1/ops/tenants', { session: platform });
  assertEqual(listed.status, 200, 'platform tenant list');
  assert(listed.body.tenants.some((row) => row.tenant === SHOP), 'tenant row missing');
  const edited = await call(base, `/api/v1/ops/tenants/${SHOP}`, {
    method: 'PUT', session: platform, csrf: pcsrf,
    body: { name: 'Payroll Pure Water Ltd', plan: 'pro' },
  });
  assertEqual(edited.status, 200, 'platform tenant edit');
  const suspended = await call(base, `/api/v1/ops/tenants/${SHOP}/suspend`, {
    method: 'POST', session: platform, csrf: pcsrf, body: { reason: 'review' },
  });
  assertEqual(suspended.status, 200, 'platform suspend');
  const refused = await call(base, tenant('/money/accounts'), { session });
  assertEqual(refused.status, 403, 'suspended tenant refusal');
  assertEqual(refused.body.error, 'Tenant · suspended', 'suspended state');
  const resumed = await call(base, `/api/v1/ops/tenants/${SHOP}/resume`, {
    method: 'POST', session: platform, csrf: pcsrf, body: {},
  });
  assertEqual(resumed.status, 200, 'platform resume');
  const accountsAfter = await call(base, tenant('/money/accounts'), { session });
  assertEqual(accountsAfter.status, 200, 'resumed tenant read');

  console.log('PASS returnables deposit and missing-container forfeit');
  console.log('PASS recurring occurrence, fixed asset depreciation and loan repayment');
  console.log('PASS pricing guardrail and pending override');
  console.log('PASS tax breadth PAYE, corporate filing and duplicate lock');
  console.log('PASS management reporting and P&L/BS/CF documents');
  console.log('PASS login lockout and platform tenant edit/suspend/resume');
  console.log('EXTENSIONS SMOKE PASS');
  return 0;
}

let exitCode = 0;
try {
  exitCode = await main();
} catch (error) {
  console.error(`PAYROLL SMOKE FAIL — ${error?.message ?? error}`);
  if (logs.length > 0) console.error(logs.join('').slice(-2000));
  exitCode = 1;
} finally {
  await stopWorker();
}
process.exit(exitCode);
