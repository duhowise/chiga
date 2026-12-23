#!/usr/bin/env node
// W4-03 runtime smoke: payables register, supplier payout, utility schedule,
// service-period accrual, reversal and missing/expected derivation.
//
// Usage:
//   node scripts/smoke-payables.mjs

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
const ACCOUNTANT_LOGIN = 'accountant@chiga.local';
const ACCOUNTANT_PASSWORD = 'accountant-pass-1';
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

function payablesRoute(suffix = '') {
  return tenantRoute(`/payables${suffix}`);
}

function utilitiesRoute(suffix = '') {
  return tenantRoute(`/utilities${suffix}`);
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

function billBody(docNo, supplierCode, description, issuedDate, dueDate, serviceFrom, serviceTo, lines) {
  return {
    docNo,
    supplierCode,
    description,
    issuedDate,
    dueDate,
    basis: 'actual',
    serviceFrom,
    serviceTo,
    currency: 'GHS',
    lines,
  };
}

async function main() {
  const port = await freePort();
  persistDir = await mkdtemp(path.join(tmpdir(), 'chiga-payables-smoke-'));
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

  const anonymous = await call(base, payablesRoute('/register?asOf=2026-12-01'));
  assertState(anonymous, 401, 'Session · signed out', 'anonymous payables');

  const ownerSignIn = await call(base, tenantRoute('/access/sessions'), {
    method: 'POST',
    body: { login: OWNER_LOGIN, password: OWNER_PASSWORD },
  });
  assertEqual(ownerSignIn.status, 200, 'owner sign-in status');
  const owner = toSession(ownerSignIn, 'owner sign-in');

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
  const qa = await createRoleUser('Auntie Akos', QA_LOGIN, QA_PASSWORD, 'qa');
  assert(accountant.body.permissions.includes('Receivables.Debtors.Read'), 'accountant payables read');
  assert(accountant.body.permissions.includes('Receivables.CreditNotes.Write'), 'accountant payables write bridge');
  assert(!supervisor.body.permissions.includes('Reporting.Payables.Read'), 'supervisor has no payables read');

  const qaRead = await call(base, payablesRoute('/register?asOf=2026-12-01'), {
    session: qa,
  });
  assertState(qaRead, 403, 'Access · not permitted', 'qa payables read');
  const qaUtilities = await call(base, utilitiesRoute('?month=2026-12&asOf=2026-12-01'), {
    session: qa,
  });
  assertState(qaUtilities, 403, 'Access · not permitted', 'qa utilities read');
  const supervisorRead = await call(base, payablesRoute('/register?asOf=2026-12-01'), {
    session: supervisor,
  });
  assertEqual(supervisorRead.status, 200, 'supervisor payables read bridge');
  console.log('PASS payables auth, roles and fixture seed');

  const register = await call(base, payablesRoute('/register?asOf=2026-12-01'), {
    session: accountant,
  });
  assertEqual(register.status, 200, 'register status');
  assertEqual(register.body.asOf, '2026-12-01', 'register as-of');
  assertEqual(register.body.billsCount, 9, 'register bills');
  assertEqual(register.body.totalMinor, 690660, 'register total');
  assertEqual(register.body.pastDueMinor, 5100, 'register past due');
  assertEqual(register.body.billedMinor, 690660, 'register billed');
  assertEqual(register.body.unbilledMinor, 0, 'register unbilled');
  assertEqual(register.body.payablesMinor, 690660, 'register payables');
  assertEqual(register.body.ledgerAccount2100Minor, 690660, 'register ledger 2100');
  assertEqual(register.body.checkDifferenceMinor, 0, 'register check difference');
  assertEqual(register.body.statusLine, '6,906.60 · 9 bills · 51.00 past due', 'register status line');
  assertEqual(register.body.banner, 'Nine bills', 'register banner');
  assertEqual(register.body.rows.length, 9, 'register row count');
  assertEqual(register.body.rows[0].payable, 'Periodic fee · November levy', 'register first payable');
  assertEqual(register.body.rows[0].bill, 'FB-8906', 'register first bill');
  assertEqual(register.body.rows[0].ageing, '1–30', 'register first ageing');
  assertEqual(register.body.rows[0].balanceMinor, 5100, 'register first balance');
  assertEqual(register.body.rows.find((row) => row.bill === 'FB-8841').balanceMinor, 230400,
    'register FB-8841 balance');
  assert(register.body.checks.every((check) => check.holds), 'register checks hold');
  assertEqual(findCheck(register.body.checks, 'Check · bills = 2100').value, '0.00',
    'register tie check');

  const choice = await call(base, payablesRoute('/bills/outstanding?asOf=2026-12-01'), {
    session: accountant,
  });
  assertEqual(choice.status, 200, 'choice status');
  assertEqual(choice.body.choiceSubtitle, '9 bills · 6,906.60 due', 'choice subtitle');
  assertEqual(choice.body.rows.length, 9, 'choice rows');
  console.log('PASS payables register, aging and 2100 tie');

  const malformedPayout = await call(base, payablesRoute('/payouts'), {
    method: 'POST',
    session: accountant,
    csrf: accountant.csrf,
    body: '{',
  });
  assertState(malformedPayout, 400, 'Payout · unreadable', 'malformed payout');
  const noCsrfPayout = await call(base, payablesRoute('/payouts'), {
    method: 'POST',
    session: accountant,
    body: { billDocNo: 'FB-8841', accountCode: 'cash', businessDate: '2026-12-02' },
  });
  assertState(noCsrfPayout, 403, 'Access · not permitted', 'payout without CSRF');
  const supervisorPayout = await call(base, payablesRoute('/payouts'), {
    method: 'POST',
    session: supervisor,
    csrf: supervisor.csrf,
    body: { billDocNo: 'FB-8841', accountCode: 'cash', businessDate: '2026-12-02' },
  });
  assertState(supervisorPayout, 403, 'Access · not permitted', 'supervisor payout');

  const payout = await call(base, payablesRoute('/payouts'), {
    method: 'POST',
    session: accountant,
    csrf: accountant.csrf,
    body: {
      billDocNo: 'FB-8841',
      amountMinor: 230400,
      accountCode: 'cash',
      businessDate: '2026-12-02',
      note: 'paid from the cash box',
    },
  });
  assertEqual(payout.status, 201, 'payout status');
  assertEqual(payout.body.voucherNo, 'PV-0007', 'payout voucher');
  assertEqual(payout.body.billDocNo, 'FB-8841', 'payout bill');
  assertEqual(payout.body.billDescription, 'Film · GR-0001, 32.0 kg', 'payout bill description');
  assertEqual(payout.body.billOpenBeforeMinor, 230400, 'payout bill open before');
  assertEqual(payout.body.paidMinor, 230400, 'payout paid');
  assertEqual(payout.body.allocatedMinor, 230400, 'payout allocated');
  assertEqual(payout.body.billOpenAfterMinor, 0, 'payout bill open after');
  assertEqual(payout.body.cashBeforeMinor, 388000, 'payout cash before');
  assertEqual(payout.body.cashAfterMinor, 157600, 'payout cash after');
  assertEqual(payout.body.payablesBeforeMinor, 690660, 'payout payables before');
  assertEqual(payout.body.payablesAfterMinor, 460260, 'payout payables after');
  assertEqual(payout.body.cashMovedMinor, 230400, 'payout cash moved');
  assertEqual(payout.body.submitLine, 'On submit · 2100 −2,304.00 · 1100 −2,304.00',
    'payout submit line');
  assert(payout.body.checks.every((check) => check.holds), 'payout checks hold');
  assertEqual(
    findCheck(payout.body.checks,
      'Check · 6,906.60 payables − 2,304.00 = 4,602.60').holds,
    true,
    'payout payables check',
  );
  assertEqual(
    findCheck(payout.body.checks,
      'Check · 3,880.00 cash − 2,304.00 = 1,576.00').holds,
    true,
    'payout cash check',
  );
  const payoutReadback = await call(base, payablesRoute('/payouts/PV-0007'), {
    session: accountant,
  });
  assertEqual(payoutReadback.status, 200, 'payout readback status');
  assertEqual(payoutReadback.body.payablesAfterMinor, 460260, 'payout readback payables');
  const payoutList = await call(base, payablesRoute('/payouts'), { session: accountant });
  assertEqual(payoutList.body.count, 1, 'payout list count');

  const afterPayout = await call(base, payablesRoute('/register?asOf=2026-12-02'), {
    session: accountant,
  });
  assertEqual(afterPayout.body.billsCount, 8, 'after payout bills');
  assertEqual(afterPayout.body.totalMinor, 460260, 'after payout total');
  assertEqual(afterPayout.body.ledgerAccount2100Minor, 460260, 'after payout ledger 2100');
  assert(!afterPayout.body.rows.some((row) => row.bill === 'FB-8841'), 'paid bill hidden');

  const billAfter = await call(base, payablesRoute('/bills/FB-8841'), { session: accountant });
  assertEqual(billAfter.status, 200, 'bill after payout status');
  assertEqual(billAfter.body.bill.status, 'paid', 'bill after payout status word');
  assertEqual(billAfter.body.bill.paidMinor, 230400, 'bill paid');
  assertEqual(billAfter.body.bill.outstandingMinor, 0, 'bill outstanding');

  const cashBook = await call(base, tenantRoute('/cashbook?date=2026-12-02'), {
    session: accountant,
  });
  const cashAccount = cashBook.body.accounts.find((row) => row.accountCode === 'cash');
  assertEqual(cashAccount.openingMinor, 388000, 'cashbook cash opening');
  assertEqual(cashAccount.outMinor, 230400, 'cashbook cash out');
  assertEqual(cashAccount.closingMinor, 157600, 'cashbook cash closing');
  const movement = await call(base, tenantRoute('/money/movements/PV-0007'), {
    session: accountant,
  });
  assertEqual(movement.status, 200, 'payout movement status');
  assertEqual(movement.body.kind, 'supplier_payout', 'payout movement kind');
  assertEqual(movement.body.direction, 'out', 'payout movement direction');
  assertEqual(movement.body.amountMinor, 230400, 'payout movement amount');
  assertEqual(movement.body.reference, 'FB-8841', 'payout movement reference');
  assertEqual(movement.body.label, 'PV-0007 · PolyPack Ghana', 'payout movement label');
  assertEqual(movement.body.balanceBeforeMinor, 388000, 'payout movement before');
  assertEqual(movement.body.balanceAfterMinor, 157600, 'payout movement after');

  const doublePayout = await call(base, payablesRoute('/payouts'), {
    method: 'POST',
    session: accountant,
    csrf: accountant.csrf,
    body: { billDocNo: 'FB-8841', accountCode: 'cash', businessDate: '2026-12-02' },
  });
  assertState(doublePayout, 409, 'Payout · already paid', 'double payout');
  const overPayout = await call(base, payablesRoute('/payouts'), {
    method: 'POST',
    session: accountant,
    csrf: accountant.csrf,
    body: {
      billDocNo: 'FB-8901',
      amountMinor: 48001,
      accountCode: 'cash',
      businessDate: '2026-12-02',
    },
  });
  assertState(overPayout, 422, 'Payout · exceeds bill', 'over payout');
  const lockedPayout = await call(base, payablesRoute('/payouts'), {
    method: 'POST',
    session: accountant,
    csrf: accountant.csrf,
    body: {
      billDocNo: 'FB-8901',
      amountMinor: 48000,
      accountCode: 'cash',
      businessDate: '2026-12-01',
    },
  });
  assertState(lockedPayout, 409, 'Cash book · period locked', 'locked period payout');
  console.log('PASS payout PV-0007, cash movement, double-post and locked refusal');

  const supplier = await call(base, payablesRoute('/suppliers'), {
    method: 'POST',
    session: accountant,
    csrf: accountant.csrf,
    body: { code: 'GWCL', name: 'Ghana Water Company', type: 'utility' },
  });
  assertEqual(supplier.status, 201, 'create GWCL supplier');

  const malformedSchedule = await call(base, utilitiesRoute('/schedules'), {
    method: 'POST',
    session: accountant,
    csrf: accountant.csrf,
    body: '{',
  });
  assertState(malformedSchedule, 400, 'Utility schedule · unreadable', 'malformed schedule');
  const schedule = await call(base, utilitiesRoute('/schedules'), {
    method: 'POST',
    session: accountant,
    csrf: accountant.csrf,
    body: {
      supplierCode: 'GWCL',
      accountRef: '04-1182',
      costKind: 'water',
      nextDue: '2027-01-10',
      frequency: 'monthly',
      state: 'active',
    },
  });
  assertEqual(schedule.status, 201, 'schedule status');
  assertEqual(schedule.body.scheduleNo, 'US-0001', 'schedule number');
  assertEqual(schedule.body.nextDueLabel, '10 Jan 2027', 'schedule due label');
  assertEqual(
    schedule.body.submitLine,
    'On submit · GWCL 04-1182 · water · 10 Jan 2027',
    'schedule submit line',
  );
  const scheduleList = await call(base, utilitiesRoute('/schedules'), { session: accountant });
  assertEqual(scheduleList.body.count, 1, 'schedule list count');

  const december = await call(base, utilitiesRoute('?month=2026-12&asOf=2026-12-01'), {
    session: accountant,
  });
  assertEqual(december.status, 200, 'december utility status');
  assertEqual(december.body.statusLine, 'December 2026 · open · 1 expected', 'december status line');
  assertEqual(december.body.subtitle, '480.00 · 1 bill · 1 expected', 'december subtitle');
  assertEqual(december.body.utilityTotalMinor, 48000, 'december utility total');
  assertEqual(december.body.receivedCount, 0, 'december water received count');
  assertEqual(december.body.expectedCount, 1, 'december expected');
  assertEqual(december.body.rows.filter((row) => row.status === 'Received').length, 2,
    'december received rows');
  assertEqual(december.body.rows.filter((row) => row.status === 'Expected').length, 1,
    'december expected rows');
  assertEqual(december.body.lanes[0].caption, 'Utilities · December', 'december lane caption');
  assertEqual(december.body.lanes[0].value, '480.00', 'december lane value');
  assertEqual(december.body.lanes[0].basis, 'electricity 420.00 · pumping 60.00',
    'december lane basis');
  assertEqual(december.body.rows.length, 3, 'december rows');
  assertEqual(december.body.rows.find((row) => row.utility === 'Electricity').bill, 'FB-8901',
    'december electricity bill');
  assertEqual(december.body.rows.find((row) => row.utility === 'Pumping · borehole').amountMinor,
    6000, 'december pumping amount');
  assertEqual(december.body.rows.find((row) => row.utility === 'Water supply').status, 'Expected',
    'december water expected');
  assert(december.body.checks.every((check) => check.holds), 'december checks hold');

  const missing = await call(base, utilitiesRoute('?month=2026-12&asOf=2027-01-01'), {
    session: accountant,
  });
  assertEqual(missing.status, 200, 'missing utility status');
  assertEqual(missing.body.missingCount, 1, 'missing count');
  assertEqual(missing.body.statusLine, 'December 2026 · close blocked · 1 missing', 'missing status line');
  assertEqual(missing.body.utilityTotalMinor, 48000, 'missing utility total');
  assert(missing.body.rows.some((row) => row.bill === '—' && row.utility === 'Water supply'
    && row.status === 'Missing'), 'missing water row');
  assert(missing.body.checks.every((check) => check.holds), 'missing checks hold');
  assertEqual(
    findCheck(missing.body.checks,
      'Check · 0 received + 0 accrued + 1 missing = 1 expected').holds,
    true,
    'missing expected check',
  );

  const powerBill = await call(base, payablesRoute('/bills'), {
    method: 'POST',
    session: accountant,
    csrf: accountant.csrf,
    body: billBody('FB-8891', 'SUP-ECG', 'Power · November', '2026-11-30', '2026-12-15',
      '2026-11-01', '2026-11-30', [
        { item: 'Electricity · 280 kWh', costKind: 'electricity', quantity: 280, unit: 'kWh', unitPriceMinor: 140 },
        { item: 'Pumping · 450 kWh', costKind: 'raw_water', quantity: 450, unit: 'kWh', unitPriceMinor: 12 },
      ]),
  });
  assertEqual(powerBill.status, 201, 'november power bill status');
  assertEqual(powerBill.body.totalMinor, 44600, 'november power bill total');

  const novemberMissing = await call(base, utilitiesRoute('?month=2026-11&asOf=2026-12-01'), {
    session: accountant,
  });
  assertEqual(novemberMissing.status, 200, 'november missing status');
  assertEqual(novemberMissing.body.statusLine, 'November 2026 · close blocked · 1 missing',
    'november missing status line');
  assertEqual(novemberMissing.body.utilityTotalMinor, 44600, 'november missing utility total');
  assertEqual(novemberMissing.body.missingCount, 1, 'november missing count');
  assertEqual(novemberMissing.body.lanes[0].value, '446.00', 'november missing lane value');
  assertEqual(novemberMissing.body.lanes[0].basis, 'bills 446.00 · water missing',
    'november missing lane basis');
  assertEqual(novemberMissing.body.lanes.find((lane) => lane.caption === 'Missing · November').value,
    '1', 'november missing lane count');
  assertEqual(novemberMissing.body.lanes.find((lane) => lane.caption === 'Missing · November').basis,
    'water supply · close blocked', 'november missing lane basis');
  const novemberMissingCheck = findCheck(novemberMissing.body.checks,
    'Check · 0 received + 0 accrued + 1 missing = 1 expected');
  assertEqual(novemberMissingCheck.holds, true, 'november missing expected check');

  const octoberBill = await call(base, payablesRoute('/bills'), {
    method: 'POST',
    session: accountant,
    csrf: accountant.csrf,
    body: billBody('FB-8821', 'GWCL', 'Water · October', '2026-11-01', '2026-11-15',
      '2026-10-01', '2026-10-31', [
        { item: 'Water · 16 m³', costKind: 'water', quantity: 16, unit: 'm³', unitPriceMinor: 400 },
      ]),
  });
  assertEqual(octoberBill.status, 201, 'october water bill status');
  assertEqual(octoberBill.body.totalMinor, 6400, 'october water bill total');

  const accrual = await call(base, utilitiesRoute('/accruals'), {
    method: 'POST',
    session: accountant,
    csrf: accountant.csrf,
    body: {
      supplierCode: 'GWCL',
      accountRef: '04-1182',
      costKind: 'water',
      periodStart: '2026-11-01',
      periodEnd: '2026-11-30',
    },
  });
  assertEqual(accrual.status, 201, 'accrual status');
  assertEqual(accrual.body.accrualNo, 'UA-0001', 'accrual number');
  assertEqual(accrual.body.sourceBillDoc, 'FB-8821', 'accrual source bill');
  assertEqual(accrual.body.sourceQuantity, '16', 'accrual source quantity');
  assertEqual(accrual.body.sourceUnit, 'm³', 'accrual source unit');
  assertEqual(accrual.body.sourceAmountMinor, 6400, 'accrual source amount');
  assertEqual(accrual.body.amountMinor, 6400, 'accrual amount');
  assertEqual(accrual.body.basis, 'last_bill', 'accrual basis');
  assertEqual(accrual.body.state, 'Open', 'accrual state');
  assert(accrual.body.checks.every((check) => check.holds), 'accrual checks hold');
  const duplicateAccrual = await call(base, utilitiesRoute('/accruals'), {
    method: 'POST',
    session: accountant,
    csrf: accountant.csrf,
    body: {
      supplierCode: 'GWCL',
      costKind: 'water',
      periodStart: '2026-11-01',
      periodEnd: '2026-11-30',
    },
  });
  assertState(duplicateAccrual, 409, 'Utility accrual · already raised', 'duplicate accrual');

  const accrued = await call(base, utilitiesRoute('?month=2026-11&asOf=2026-12-01'), {
    session: accountant,
  });
  assertEqual(accrued.status, 200, 'accrued month status');
  assertEqual(accrued.body.statusLine, 'November 2026 · closed · 1 accrued', 'accrued status line');
  assertEqual(accrued.body.utilityTotalMinor, 51000, 'accrued utility total');
  assertEqual(accrued.body.electricityTotalMinor, 44600, 'accrued electricity');
  assertEqual(accrued.body.waterTotalMinor, 0, 'accrued water');
  assertEqual(accrued.body.accruedMinor, 6400, 'accrued amount');
  assertEqual(accrued.body.accruedCount, 1, 'accrued count');
  assertEqual(accrued.body.receivedCount, 0, 'accrued received count');
  assertEqual(accrued.body.missingCount, 0, 'accrued missing count');
  assert(accrued.body.rows.some((row) => row.utility === 'Water supply'
    && row.status === 'Accrued' && row.amountMinor === 6400), 'accrued water row');
  assertEqual(accrued.body.lanes[0].basis, 'bills 446.00 · accrual 64.00', 'accrued first basis');
  assertEqual(accrued.body.lanes.find((lane) => lane.caption === 'Electricity · November').basis,
    'FB-8891 · 730 kWh · received', 'accrued electricity basis');
  assertEqual(accrued.body.lanes.find((lane) => lane.caption === 'Water supply · November').basis,
    'accrued · basis last bill · due Jan 2027', 'accrued water basis');
  assert(accrued.body.checks.every((check) => check.holds), 'accrued checks hold');
  assertEqual(
    findCheck(accrued.body.checks,
      'Check · accruals 64.00 + bills 446.00 − reversal 0.00 = 510.00 utility expense').holds,
    true,
    'accrued expense check',
  );
  assertEqual(
    findCheck(accrued.body.checks,
      'Check · 0 received + 1 accrued + 0 missing = 1 expected').holds,
    true,
    'accrued expected check',
  );

  const waterBill = await call(base, payablesRoute('/bills'), {
    method: 'POST',
    session: accountant,
    csrf: accountant.csrf,
    body: billBody('FB-8921', 'GWCL', 'Water · November', '2027-01-10', '2027-02-10',
      '2026-11-01', '2026-11-30', [
        { item: 'Water · 17 m³', costKind: 'water', quantity: 17, unit: 'm³', unitPriceMinor: 400 },
      ]),
  });
  assertEqual(waterBill.status, 201, 'november water bill status');
  assertEqual(waterBill.body.totalMinor, 6800, 'november water bill total');
  const duplicateWaterBill = await call(base, payablesRoute('/bills'), {
    method: 'POST',
    session: accountant,
    csrf: accountant.csrf,
    body: billBody('FB-8921', 'GWCL', 'Water · November', '2027-01-10', '2027-02-10',
      '2026-11-01', '2026-11-30', [
        { item: 'Water · 17 m³', costKind: 'water', quantity: 17, unit: 'm³', unitPriceMinor: 400 },
      ]),
  });
  assertState(duplicateWaterBill, 409, 'Supplier bill · document exists', 'duplicate water bill');

  const accrualList = await call(base, utilitiesRoute('/accruals'), { session: accountant });
  assertEqual(accrualList.status, 200, 'accrual list status');
  assertEqual(accrualList.body.count, 1, 'accrual list count');
  const reversed = accrualList.body.items[0];
  assertEqual(reversed.state, 'Reversed', 'accrual reversed state');
  assertEqual(reversed.reversedByBillDoc, 'FB-8921', 'accrual reversed by');
  assertEqual(reversed.differenceDocNo, 'UD-2611-01', 'difference document');
  assertEqual(reversed.differenceMinor, 400, 'difference amount');
  assert(reversed.checks.every((check) => check.holds), 'reversed accrual checks hold');

  const arrived = await call(base, utilitiesRoute('?month=2026-11&asOf=2027-01-10'), {
    session: accountant,
  });
  assertEqual(arrived.status, 200, 'arrived month status');
  assertEqual(arrived.body.statusLine, 'November 2026 · closed · 1 reversed', 'arrived status line');
  assertEqual(arrived.body.utilityTotalMinor, 51400, 'arrived utility total');
  assertEqual(arrived.body.electricityTotalMinor, 44600, 'arrived electricity');
  assertEqual(arrived.body.waterTotalMinor, 6800, 'arrived water');
  assertEqual(arrived.body.accruedMinor, 0, 'arrived accrued');
  assertEqual(arrived.body.differenceMinor, 400, 'arrived difference');
  assertEqual(arrived.body.receivedCount, 1, 'arrived received count');
  assertEqual(arrived.body.accruedCount, 0, 'arrived accrued count');
  assertEqual(arrived.body.missingCount, 0, 'arrived missing count');
  const differenceLane = arrived.body.lanes.find((lane) => lane.caption === 'Difference · GH¢');
  assertEqual(differenceLane.value, '+4.00', 'difference lane');
  assertEqual(differenceLane.basis, 'bill above accrual · UD-2611-01', 'difference lane basis');
  assertEqual(arrived.body.lanes.find((lane) => lane.caption === 'Water supply · November').basis,
    'FB-8921 · 17 m³ · issued 10 Jan 2027', 'arrived water lane basis');
  assert(arrived.body.checks.every((check) => check.holds), 'arrived checks hold');
  assertEqual(
    findCheck(arrived.body.checks,
      'Check · accruals 64.00 + bills 514.00 − reversal 64.00 = 514.00 utility expense').holds,
    true,
    'arrived expense check',
  );
  assertEqual(
    findCheck(arrived.body.checks,
      'Check · accrual 64.00 + difference 4.00 = 68.00 bill').holds,
    true,
    'arrived difference check',
  );
  assertEqual(
    findCheck(arrived.body.checks,
      'Check · 1 received + 0 accrued + 0 missing = 1 expected').holds,
    true,
    'arrived expected check',
  );

  const powerPayout = await call(base, payablesRoute('/payouts'), {
    method: 'POST',
    session: accountant,
    csrf: accountant.csrf,
    body: {
      billDocNo: 'FB-8891',
      amountMinor: 44600,
      accountCode: 'cash',
      businessDate: '2027-01-10',
    },
  });
  assertEqual(powerPayout.status, 201, 'power payout status');
  assertEqual(powerPayout.body.voucherNo, 'PV-0008', 'power payout voucher');
  const arrivedAfterPayout = await call(base, utilitiesRoute('?month=2026-11&asOf=2027-01-10'), {
    session: accountant,
  });
  assert(arrivedAfterPayout.body.rows.some((row) => row.bill === 'FB-8891' && row.status === 'Paid'),
    'power rows paid');
  assert(arrivedAfterPayout.body.rows.some((row) => row.bill === 'FB-8921' && row.status === 'Received'),
    'water row received');
  console.log('PASS utility schedule, accrual UA-0001, reversal UD-2611-01 and missing state');

  const health = await call(base, tenantRoute('/health'));
  assertEqual(health.status, 200, 'tenant health status');
  assertEqual(health.body.schema.applied, 29, 'schema applied');
  assertEqual(health.body.schema.pending, 0, 'schema pending');
  assertEqual(health.body.schema.latest, '0029 · ops request errors', 'schema latest');
  assertEqual(health.body.storage.tables, 97, 'schema tables');
  console.log(
    `PASS payables health · schema ${health.body.schema.applied}/${health.body.schema.pending}`
      + ` · ${health.body.storage.tables} tables`
      + ` · SQLite ${Math.round(health.body.storage.sqliteBytes / 1024)} KB`,
  );
  console.log('PAYABLES SMOKE PASS');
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
