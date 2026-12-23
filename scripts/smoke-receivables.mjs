#!/usr/bin/env node
// W4-02 runtime smoke: debtors aging register, customer statement, oldest-first
// payment with unapplied credit, credit notes, write-offs and payment cash posting.
//
// Usage:
//   node scripts/smoke-receivables.mjs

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
const OWNER_NAME = 'Ama Mensah';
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

function receivablesRoute(suffix = '') {
  return tenantRoute(`/receivables${suffix}`);
}

function dispatchRoute(suffix = '') {
  return tenantRoute(`/dispatch${suffix}`);
}

function paymentsRoute(suffix = '') {
  return tenantRoute(`/payments${suffix}`);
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

function findCheck(checks, label) {
  const check = checks.find((item) => item.label === label);
  assert(check, `missing check ${label} in ${JSON.stringify(checks.map((item) => item.label))}`);
  return check;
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
    productName: 'Sachet bag · 500 ml',
    bagPriceMinor: 1200,
    currency: 'GHS',
    cashAccountName: 'Cash box',
    momoWalletName: 'MTN MoMo',
    momoMsisdn: '024 400 0001',
    momoFloatTargetMinor: 50000,
  };
}

function customerBody(code, name, phone, type, tier, limit) {
  return {
    code,
    name,
    area: 'Ashaiman',
    phone,
    type,
    tier,
    creditLimitMinor: limit,
    creditDays: 7,
  };
}

async function main() {
  const port = await freePort();
  persistDir = await mkdtemp(path.join(tmpdir(), 'chiga-receivables-smoke-'));
  const base = `http://127.0.0.1:${port}`;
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

  const onboarded = await call(base, '/api/v1/public/onboarding', {
    method: 'POST',
    body: await signupBody(base, call, onboarding()),
  });
  assertEqual(onboarded.status, 201, 'onboarding status');

  const loaded = await call(base, tenantRoute('/fixture/load'), {
    method: 'POST',
    headers: { 'content-type': 'application/json' },
    body: await readFile(FIXTURE, 'utf8'),
  });
  assertEqual(loaded.status, 200, 'fixture load status');

  const anonymous = await call(base, receivablesRoute('/debtors?asOf=2026-12-01'));
  assertState(anonymous, 401, 'Session · signed out', 'anonymous debtors');

  const ownerSignIn = await call(base, tenantRoute('/access/sessions'), {
    method: 'POST',
    body: { login: OWNER_LOGIN, password: OWNER_PASSWORD },
  });
  assertEqual(ownerSignIn.status, 200, 'owner sign-in status');
  const owner = toSession(ownerSignIn, 'owner sign-in');
  assert(owner.body.permissions.includes('Receivables.Debtors.Read'), 'owner debtors read');
  assert(owner.body.permissions.includes('Close.DayClose.Write'), 'owner write-off permission');
  assert(!owner.body.permissions.includes('Receivables.Payments.Write'), 'owner cannot record payments');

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

  const accountant = await createRoleUser(
    'Comfort Boateng',
    ACCOUNTANT_LOGIN,
    ACCOUNTANT_PASSWORD,
    'accountant',
  );
  const supervisor = await createRoleUser(
    'Yaw Mensah',
    SUPERVISOR_LOGIN,
    SUPERVISOR_PASSWORD,
    'supervisor',
  );
  assert(accountant.body.permissions.includes('Receivables.Debtors.Read'), 'accountant debtors read');
  assert(accountant.body.permissions.includes('Reporting.Statements.Read'), 'accountant statement read');
  assert(accountant.body.permissions.includes('Receivables.Payments.Write'), 'accountant payment write');
  assert(!accountant.body.permissions.includes('Close.DayClose.Write'), 'accountant cannot write off');

  const supervisorRead = await call(base, receivablesRoute('/debtors?asOf=2026-12-01'), {
    session: supervisor,
  });
  assertState(supervisorRead, 403, 'Access · not permitted', 'supervisor debtors read');

  const createCustomer = await call(base, dispatchRoute('/customers'), {
    method: 'POST',
    session: owner,
    csrf: owner.csrf,
    body: customerBody('C-001', 'Maame Serwaa Provisions', '0244000089', 'retailer', 'retail', 20000),
  });
  assertEqual(createCustomer.status, 201, 'create C-001 status');
  const createGolden = await call(base, dispatchRoute('/customers'), {
    method: 'POST',
    session: owner,
    csrf: owner.csrf,
    body: customerBody('C-002', 'Golden Spoon Chop Bar', '0200000044', 'institution', 'institution', 15000),
  });
  assertEqual(createGolden.status, 201, 'create C-002 status');
  const vehicle = await call(base, dispatchRoute('/vehicles'), {
    method: 'POST',
    session: owner,
    csrf: owner.csrf,
    body: { plate: 'GT-4521-24', type: 'Kia truck', capacityBags: 1000 },
  });
  assertEqual(vehicle.status, 201, 'create vehicle status');
  const rider = await call(base, dispatchRoute('/riders'), {
    method: 'POST',
    session: owner,
    csrf: owner.csrf,
    body: { code: 'R-001', name: 'Musah Ibrahim', phone: '024 400 0002' },
  });
  assertEqual(rider.status, 201, 'create rider status');
  const route = await call(base, dispatchRoute('/routes'), {
    method: 'POST',
    session: owner,
    csrf: owner.csrf,
    body: {
      name: 'ASH-01 Ashaiman',
      weekday: 'tuesday',
      riderCode: 'R-001',
      vehiclePlate: 'GT-4521-24',
      effectiveFrom: '2026-11-01',
      effectiveTo: null,
      stops: [
        { customerCode: 'C-001', defaultBags: 25 },
        { customerCode: 'C-002', defaultBags: 30 },
      ],
    },
  });
  assertEqual(route.status, 201, 'create route status');
  console.log('PASS receivables auth, roles and customer/route setup');

  const invalidFilter = await call(base, receivablesRoute('/debtors?asOf=2026-12-01&filter=bogus'), {
    session: accountant,
  });
  assertState(invalidFilter, 422, 'Debtors · filter invalid', 'invalid debtors filter');
  const missingStatement = await call(
    base,
    receivablesRoute('/customers/C-999/statement?from=2026-12-01&to=2026-12-13'),
    { session: accountant },
  );
  assertState(missingStatement, 404, 'Customer · not found', 'missing customer statement');

  const debtors = await call(base, receivablesRoute('/debtors?asOf=2026-12-01'), {
    session: accountant,
  });
  assertEqual(debtors.status, 200, 'debtors status');
  assertEqual(debtors.body.asOf, '2026-12-01', 'debtors as of');
  assert(debtors.body.asOfLabel.includes('1 December 2026'), 'debtors as-of label');
  assertEqual(debtors.body.allCount, 2, 'debtors all count');
  assertEqual(debtors.body.overdueCount, 0, 'debtors overdue count');
  assertEqual(debtors.body.overLimitCount, 0, 'debtors over-limit count');
  assertEqual(debtors.body.totalOwedMinor, 24000, 'debtors total');
  assertEqual(debtors.body.totalCreditMinor, 0, 'debtors credit');
  assertEqual(debtors.body.customerOwedCount, 2, 'debtors owed count');
  assertEqual(debtors.body.totalLabel, 'GH¢ 240.00 owed by 2 customers', 'debtors total label');
  assertEqual(
    debtors.body.creditsLabel,
    'Customer credits · 0.00 · never netted into the debt',
    'debtors credits label',
  );
  assertEqual(debtors.body.matchesOwnerView, true, 'debtors match owner view');
  assertEqual(debtors.body.rows.length, 2, 'debtors row count');
  const maameRow = debtors.body.rows.find((row) => row.customerCode === 'C-001');
  const goldenRow = debtors.body.rows.find((row) => row.customerCode === 'C-002');
  assertEqual(maameRow.customerName, 'Maame Serwaa Provisions', 'Maame name');
  assertEqual(maameRow.route, 'ASH-01', 'Maame route');
  assertEqual(maameRow.routeName, 'ASH-01 Ashaiman', 'Maame route name');
  assertEqual(maameRow.balanceMinor, 14400, 'Maame balance');
  assertEqual(maameRow.creditMinor, 0, 'Maame credit');
  assertEqual(maameRow.currentMinor, 14400, 'Maame current');
  assertEqual(maameRow.days1To30Minor, 0, 'Maame 1-30');
  assertEqual(maameRow.oldestDueDate, '2026-12-08', 'Maame oldest due');
  assertEqual(maameRow.oldestDueLabel, '8 Dec 2026', 'Maame oldest due label');
  assertEqual(maameRow.limitMinor, 20000, 'Maame limit');
  assertEqual(maameRow.availableMinor, 5600, 'Maame available');
  assertEqual(maameRow.lastPaymentLabel, '—', 'Maame last payment');
  assertEqual(goldenRow.balanceMinor, 9600, 'Golden balance');
  assertEqual(goldenRow.currentMinor, 9600, 'Golden current');
  assertEqual(goldenRow.limitMinor, 15000, 'Golden limit');
  assertEqual(goldenRow.availableMinor, 5400, 'Golden available');
  assertEqual(goldenRow.route, 'ASH-01', 'Golden route');
  assert(debtors.body.checks.every((check) => check.holds), 'debtors checks hold');

  const aged = await call(
    base,
    receivablesRoute('/debtors?asOf=2026-12-13&filter=overdue'),
    { session: accountant },
  );
  assertEqual(aged.status, 200, 'overdue debtors status');
  assertEqual(aged.body.overdueCount, 2, 'overdue count at 13 Dec');
  assertEqual(aged.body.rows.length, 2, 'overdue row count');
  assertEqual(aged.body.days1To30Minor, 24000, 'overdue 1-30 total');
  assertEqual(aged.body.currentMinor, 0, 'overdue current total');
  const searched = await call(
    base,
    receivablesRoute('/debtors?asOf=2026-12-01&search=Maame'),
    { session: accountant },
  );
  assertEqual(searched.body.rows.length, 1, 'search row count');
  assertEqual(searched.body.rows[0].customerCode, 'C-001', 'search customer');
  console.log('PASS debtors register, aging buckets, filters and owner tie');

  const statement = await call(
    base,
    receivablesRoute('/customers/C-001/statement?from=2026-12-01&to=2026-12-13'),
    { session: accountant },
  );
  assertEqual(statement.status, 200, 'statement status');
  assertEqual(statement.body.documentType, 'Statement of account', 'statement type');
  assertEqual(statement.body.customerCode, 'C-001', 'statement code');
  assertEqual(statement.body.customerName, 'Maame Serwaa Provisions', 'statement customer');
  assertEqual(statement.body.routeName, 'ASH-01 Ashaiman', 'statement route');
  assertEqual(statement.body.periodLabel, '1 Dec – 13 Dec 2026', 'statement period');
  assertEqual(statement.body.asOfLabel, 'As of 13 Dec 2026 · page 1 of 1', 'statement as-of');
  assertEqual(statement.body.termsLabel, 'Net 7', 'statement terms');
  assertEqual(statement.body.currencyMark, 'GH¢', 'statement currency');
  assertEqual(statement.body.limitMinor, 20000, 'statement limit');
  assertEqual(statement.body.availableMinor, 5600, 'statement available');
  assertEqual(statement.body.openingMinor, 0, 'statement opening');
  assertEqual(statement.body.invoicedMinor, 14400, 'statement invoiced');
  assertEqual(statement.body.paidMinor, 0, 'statement paid');
  assertEqual(statement.body.creditedMinor, 0, 'statement credited');
  assertEqual(statement.body.writtenOffMinor, 0, 'statement written off');
  assertEqual(statement.body.creditBalanceMinor, 0, 'statement credit balance');
  assertEqual(statement.body.closingMinor, 14400, 'statement closing');
  assertEqual(statement.body.invoices.length, 1, 'statement invoice count');
  const statementInvoice = statement.body.invoices[0];
  assertEqual(statementInvoice.invoice, 'INV-0891', 'statement invoice number');
  assertEqual(statementInvoice.dateLabel, '1 Dec 2026', 'statement invoice date');
  assertEqual(statementInvoice.dueLabel, '8 Dec 2026', 'statement invoice due');
  assertEqual(statementInvoice.invoicedMinor, 14400, 'statement invoice invoiced');
  assertEqual(statementInvoice.outstandingMinor, 14400, 'statement invoice outstanding');
  assertEqual(statement.body.aging.currentMinor, 0, 'statement aging current');
  assertEqual(statement.body.aging.days1To30Minor, 14400, 'statement aging 1-30');
  assertEqual(statement.body.aging.totalMinor, 14400, 'statement aging total');
  assertEqual(statement.body.paymentTitle, 'MTN MoMo · merchant 0244000001', 'statement payment title');
  assertEqual(statement.body.paymentHint, 'Quote the invoice number', 'statement payment hint');
  assertEqual(statement.body.preparedBy, 'Comfort Boateng · 13 Dec 2026', 'statement prepared by');
  assertEqual(statement.body.footerLeft, 'Chiga · Adom Nsuo Pure Water', 'statement footer left');
  assertEqual(statement.body.footerRight, 'Statement · C-001 · page 1 of 1', 'statement footer right');
  assert(statement.body.checks.every((check) => check.holds), 'statement checks hold');
  console.log('PASS customer statement frame 68');

  const payment = await call(base, paymentsRoute(), {
    method: 'POST',
    session: accountant,
    csrf: accountant.csrf,
    body: {
      customerCode: 'C-001',
      amountMinor: 20000,
      method: 'momo',
      accountCode: 'momo',
      reference: 'MM-4502',
      businessDate: '2026-12-03',
      note: 'settled and round-up credit',
    },
  });
  assertEqual(payment.status, 201, 'payment status');
  assertEqual(payment.body.paymentNo, 'PAY-0001', 'payment number');
  assertEqual(payment.body.customerCode, 'C-001', 'payment customer');
  assertEqual(payment.body.owesBeforeMinor, 14400, 'payment owes before');
  assertEqual(payment.body.owesAfterMinor, 0, 'payment owes after');
  assertEqual(payment.body.amountMinor, 20000, 'payment amount');
  assertEqual(payment.body.appliedMinor, 14400, 'payment applied');
  assertEqual(payment.body.unappliedMinor, 5600, 'payment unapplied');
  assertEqual(payment.body.receivableEffectMinor, 14400, 'payment receivable effect');
  assertEqual(payment.body.cashEffectMinor, 20000, 'payment cash effect');
  assertEqual(payment.body.debtorsBeforeCount, 2, 'payment debtors before count');
  assertEqual(payment.body.debtorsBeforeMinor, 24000, 'payment debtors before');
  assertEqual(payment.body.debtorsAfterCount, 1, 'payment debtors after count');
  assertEqual(payment.body.debtorsAfterMinor, 9600, 'payment debtors after');
  assertEqual(payment.body.allocations.length, 1, 'payment allocation count');
  assertEqual(payment.body.allocations[0].invoiceDocNo, 'INV-0891', 'payment allocation invoice');
  assertEqual(payment.body.allocations[0].appliedMinor, 14400, 'payment allocation amount');
  assert(payment.body.checks.every((check) => check.holds), 'payment checks hold');
  assertEqual(
    findCheck(payment.body.checks, 'Check · 144.00 allocated + 56.00 unapplied = 200.00 paid').holds,
    true,
    'payment allocation check',
  );
  const paymentReadback = await call(base, paymentsRoute('/PAY-0001'), { session: accountant });
  assertEqual(paymentReadback.status, 200, 'payment readback status');
  assertEqual(paymentReadback.body.unappliedMinor, 5600, 'payment readback unapplied');

  const afterPaymentDebtors = await call(
    base,
    receivablesRoute('/debtors?asOf=2026-12-03'),
    { session: accountant },
  );
  assertEqual(afterPaymentDebtors.status, 200, 'debtors after payment status');
  assertEqual(afterPaymentDebtors.body.rows.length, 2, 'credit customer still listed');
  const creditRow = afterPaymentDebtors.body.rows.find((row) => row.customerCode === 'C-001');
  const debtRow = afterPaymentDebtors.body.rows.find((row) => row.customerCode === 'C-002');
  assertEqual(creditRow.balanceMinor, 0, 'C-001 balance after payment');
  assertEqual(creditRow.creditMinor, 5600, 'C-001 unapplied credit');
  assertEqual(debtRow.balanceMinor, 9600, 'C-002 balance');
  assertEqual(afterPaymentDebtors.body.totalOwedMinor, 9600, 'debtors owed excludes credit');
  assertEqual(afterPaymentDebtors.body.totalCreditMinor, 5600, 'debtors credit total');
  assertEqual(afterPaymentDebtors.body.customerOwedCount, 1, 'owed customer count');
  assertEqual(afterPaymentDebtors.body.totalLabel, 'GH¢ 96.00 owed by 1 customer', 'owed label');
  assertEqual(
    afterPaymentDebtors.body.creditsLabel,
    'Customer credits · 56.00 · never netted into the debt',
    'credit not netted label',
  );
  assert(afterPaymentDebtors.body.checks.every((check) => check.holds), 'credit checks hold');

  const paidStatement = await call(
    base,
    receivablesRoute('/customers/C-001/statement?from=2026-12-01&to=2026-12-13'),
    { session: accountant },
  );
  assertEqual(paidStatement.body.openingMinor, 0, 'paid statement opening');
  assertEqual(paidStatement.body.invoicedMinor, 14400, 'paid statement invoiced');
  assertEqual(paidStatement.body.paidMinor, 14400, 'paid statement paid');
  assertEqual(paidStatement.body.creditBalanceMinor, 5600, 'paid statement credit');
  assertEqual(paidStatement.body.closingMinor, 0, 'paid statement closing');
  assertEqual(paidStatement.body.aging.totalMinor, 0, 'paid statement aging');
  assertEqual(paidStatement.body.invoices[0].outstandingMinor, 0, 'paid statement invoice outstanding');
  assert(paidStatement.body.checks.every((check) => check.holds), 'paid statement checks hold');

  const dayThree = await call(base, tenantRoute('/cashbook?date=2026-12-03'), {
    session: accountant,
  });
  assertEqual(dayThree.status, 200, 'cashbook day three status');
  const momo = dayThree.body.accounts.find((row) => row.accountCode === 'momo');
  assertEqual(momo.openingMinor, 149500, 'cashbook momo opening');
  assertEqual(momo.inMinor, 20000, 'cashbook momo in');
  assertEqual(momo.closingMinor, 169500, 'cashbook momo closing');
  assertEqual(dayThree.body.totals.closingMinor, 557500, 'cashbook total closing');
  assertEqual(dayThree.body.movementCount, 1, 'cashbook day three movement count');
  const paymentMovement = dayThree.body.movements[0];
  assertEqual(paymentMovement.movementNo, 'PAY-0001', 'payment movement number');
  assertEqual(paymentMovement.kind, 'receivable_payment', 'payment movement kind');
  assertEqual(paymentMovement.direction, 'in', 'payment movement direction');
  assertEqual(paymentMovement.amountMinor, 20000, 'payment movement amount');
  assertEqual(paymentMovement.reference, 'MM-4502', 'payment movement reference');
  assertEqual(paymentMovement.label, 'PAY-0001 · Maame Serwaa Provisions', 'payment movement label');
  const paymentMovementDetail = await call(base, tenantRoute('/money/movements/PAY-0001'), {
    session: accountant,
  });
  assertEqual(paymentMovementDetail.status, 200, 'payment movement detail status');
  assertEqual(paymentMovementDetail.body.reason, 'payment', 'payment movement reason');
  assertEqual(paymentMovementDetail.body.counterparty, 'Maame', 'payment movement counterparty');
  assertEqual(paymentMovementDetail.body.postedBy, 'Comfort Boateng', 'payment movement posted by');
  assertEqual(paymentMovementDetail.body.balanceBeforeMinor, 149500, 'payment movement before');
  assertEqual(paymentMovementDetail.body.balanceAfterMinor, 169500, 'payment movement after');
  assert(paymentMovementDetail.body.checks.every((check) => check.holds), 'payment movement checks hold');
  console.log('PASS payment allocation, unapplied credit not netted and cash posting');

  const creditNote = await call(base, tenantRoute('/credit-notes'), {
    method: 'POST',
    session: accountant,
    csrf: accountant.csrf,
    body: {
      invoiceDocNo: 'INV-0892',
      bags: 1,
      businessDate: '2026-12-03',
      reason: 'damaged bag returned',
    },
  });
  assertEqual(creditNote.status, 201, 'credit note status');
  assertEqual(creditNote.body.docNo, 'CN-0001', 'credit note number');
  assertEqual(creditNote.body.paymentDueMinor, 8400, 'credit note payment due');
  assertEqual(creditNote.body.cashMovedMinor, 0, 'credit note cash moved');
  assert(creditNote.body.checks.every((check) => check.holds), 'credit note checks hold');

  const malformedWriteOff = await call(base, receivablesRoute('/write-offs'), {
    method: 'POST',
    session: owner,
    csrf: owner.csrf,
    body: '{',
  });
  assertState(malformedWriteOff, 400, 'Write-off · unreadable', 'malformed write-off');
  const noCsrfWriteOff = await call(base, receivablesRoute('/write-offs'), {
    method: 'POST',
    session: owner,
    body: {
      invoiceDocNo: 'INV-0892',
      amountMinor: 1000,
      businessDate: '2026-12-04',
      reason: 'damaged bags agreed',
    },
  });
  assertState(noCsrfWriteOff, 403, 'Access · not permitted', 'write-off without CSRF');
  const accountantWriteOff = await call(base, receivablesRoute('/write-offs'), {
    method: 'POST',
    session: accountant,
    csrf: accountant.csrf,
    body: {
      invoiceDocNo: 'INV-0892',
      amountMinor: 1000,
      businessDate: '2026-12-04',
      reason: 'damaged bags agreed',
    },
  });
  assertState(accountantWriteOff, 403, 'Access · not permitted', 'accountant write-off');

  const writeOff = await call(base, receivablesRoute('/write-offs'), {
    method: 'POST',
    session: owner,
    csrf: owner.csrf,
    body: {
      invoiceDocNo: 'INV-0892',
      amountMinor: 1000,
      businessDate: '2026-12-04',
      reason: 'damaged bags agreed',
      note: 'owner approved after count',
    },
  });
  assertEqual(writeOff.status, 201, 'write-off status');
  assertEqual(writeOff.body.docNo, 'WO-0001', 'write-off number');
  assertEqual(writeOff.body.invoiceDocNo, 'INV-0892', 'write-off invoice');
  assertEqual(writeOff.body.customerCode, 'C-002', 'write-off customer');
  assertEqual(writeOff.body.amountMinor, 1000, 'write-off amount');
  assertEqual(writeOff.body.outstandingBeforeMinor, 8400, 'write-off before');
  assertEqual(writeOff.body.outstandingAfterMinor, 7400, 'write-off after');
  assertEqual(writeOff.body.debtorsBeforeMinor, 8400, 'write-off debtors before');
  assertEqual(writeOff.body.debtorsAfterMinor, 7400, 'write-off debtors after');
  assertEqual(writeOff.body.cashMovedMinor, 0, 'write-off cash moved');
  assertEqual(writeOff.body.writtenOffBy, OWNER_NAME, 'write-off actor');
  assertEqual(
    writeOff.body.submitLine,
    'On submit · WO-0001 · INV-0892 · 10.00 · damaged bags agreed',
    'write-off submit line',
  );
  assert(writeOff.body.checks.every((check) => check.holds), 'write-off checks hold');
  assertEqual(
    findCheck(writeOff.body.checks, 'Check · 84.00 − 10.00 = 74.00').holds,
    true,
    'write-off invoice check',
  );
  assertEqual(
    findCheck(writeOff.body.checks, 'Check · cash moved = 0.00').holds,
    true,
    'write-off cash check',
  );

  const overWriteOff = await call(base, receivablesRoute('/write-offs'), {
    method: 'POST',
    session: owner,
    csrf: owner.csrf,
    body: {
      invoiceDocNo: 'INV-0892',
      amountMinor: 7401,
      businessDate: '2026-12-04',
      reason: 'too much',
    },
  });
  assertState(overWriteOff, 422, 'Write-off · exceeds invoice', 'over write-off');

  const writeOffReadback = await call(base, receivablesRoute('/write-offs/WO-0001'), {
    session: accountant,
  });
  assertEqual(writeOffReadback.status, 200, 'write-off readback status');
  assertEqual(writeOffReadback.body.outstandingAfterMinor, 7400, 'write-off readback after');
  const writeOffList = await call(
    base,
    receivablesRoute('/write-offs?customerCode=C-002'),
    { session: accountant },
  );
  assertEqual(writeOffList.status, 200, 'write-off list status');
  assertEqual(writeOffList.body.count, 1, 'write-off list count');

  const invoiceAfter = await call(base, tenantRoute('/sales/documents/INV-0892'), {
    session: accountant,
  });
  assertEqual(invoiceAfter.status, 200, 'invoice after write-off status');
  assertEqual(invoiceAfter.body.outstandingMinor, 7400, 'invoice after write-off outstanding');
  assertEqual(invoiceAfter.body.writeOffs.length, 1, 'invoice write-off link count');
  assertEqual(invoiceAfter.body.writeOffs[0].docNo, 'WO-0001', 'invoice write-off link');
  assert(invoiceAfter.body.checks.every((check) => check.holds), 'invoice after write-off checks');
  assertEqual(
    findCheck(invoiceAfter.body.checks,
      'Check · 96.00 − 12.00 − 0.00 − 10.00 = 74.00').holds,
    true,
    'invoice write-off check',
  );

  const finalDebtors = await call(base, receivablesRoute('/debtors?asOf=2026-12-04'), {
    session: accountant,
  });
  assertEqual(finalDebtors.body.totalOwedMinor, 7400, 'final debtors owed');
  assertEqual(finalDebtors.body.totalCreditMinor, 5600, 'final debtors credit');
  assertEqual(finalDebtors.body.totalLabel, 'GH¢ 74.00 owed by 1 customer', 'final owed label');
  assertEqual(
    finalDebtors.body.creditsLabel,
    'Customer credits · 56.00 · never netted into the debt',
    'final credit label',
  );
  assertEqual(
    finalDebtors.body.rows.find((row) => row.customerCode === 'C-002').balanceMinor,
    7400,
    'final C-002 balance',
  );

  const goldenStatement = await call(
    base,
    receivablesRoute('/customers/C-002/statement?from=2026-12-01&to=2026-12-13'),
    { session: accountant },
  );
  assertEqual(goldenStatement.status, 200, 'golden statement status');
  assertEqual(goldenStatement.body.openingMinor, 0, 'golden statement opening');
  assertEqual(goldenStatement.body.invoicedMinor, 9600, 'golden statement invoiced');
  assertEqual(goldenStatement.body.creditedMinor, 1200, 'golden statement credited');
  assertEqual(goldenStatement.body.writtenOffMinor, 1000, 'golden statement written off');
  assertEqual(goldenStatement.body.closingMinor, 7400, 'golden statement closing');
  assertEqual(goldenStatement.body.writeOffs.length, 1, 'golden statement write-offs');
  assertEqual(goldenStatement.body.invoices[0].creditedMinor, 1200, 'golden row credited');
  assertEqual(goldenStatement.body.invoices[0].writtenOffMinor, 1000, 'golden row written off');
  assertEqual(goldenStatement.body.invoices[0].outstandingMinor, 7400, 'golden row outstanding');
  assertEqual(goldenStatement.body.aging.days1To30Minor, 7400, 'golden aging 1-30');
  assertEqual(goldenStatement.body.aging.totalMinor, 7400, 'golden aging total');
  assert(goldenStatement.body.checks.every((check) => check.holds), 'golden statement checks hold');

  const lockedPayment = await call(base, paymentsRoute(), {
    method: 'POST',
    session: accountant,
    csrf: accountant.csrf,
    body: {
      customerCode: 'C-002',
      amountMinor: 1000,
      method: 'cash',
      accountCode: 'cash',
      businessDate: '2026-12-01',
    },
  });
  assertState(lockedPayment, 409, 'Cash book · period locked', 'locked period payment');
  const absentPayment = await call(base, paymentsRoute('/PAY-0002'), { session: accountant });
  assertState(absentPayment, 404, 'Payment · not found', 'locked payment not posted');
  console.log('PASS credit note, owner write-off, statement and locked-period refusal');

  const health = await call(base, tenantRoute('/health'));
  assertEqual(health.status, 200, 'tenant health status');
  assertEqual(health.body.schema.applied, 29, 'schema applied');
  assertEqual(health.body.schema.pending, 0, 'schema pending');
  assertEqual(health.body.schema.latest, '0029 · ops request errors', 'schema latest');
  assertEqual(health.body.storage.tables, 97, 'schema tables');
  console.log(
    `PASS receivables health · schema ${health.body.schema.applied}/${health.body.schema.pending}`
      + ` · ${health.body.storage.tables} tables`
      + ` · SQLite ${Math.round(health.body.storage.sqliteBytes / 1024)} KB`,
  );
  console.log('RECEIVABLES SMOKE PASS');
}

try {
  await main();
} catch (error) {
  console.error(error.stack || error.message || String(error));
  await stopWorker();
  process.exit(1);
} finally {
  await stopWorker();
}
