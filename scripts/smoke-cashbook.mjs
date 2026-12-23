#!/usr/bin/env node
// W4-01 runtime smoke: cash book accounts, manual movements, paired transfers,
// period reconciliation, non-overlap and locked-period refusals.
//
// Usage:
//   node scripts/smoke-cashbook.mjs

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

function moneyRoute(suffix = '') {
  return tenantRoute(`/money${suffix}`);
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

async function main() {
  const port = await freePort();
  persistDir = await mkdtemp(path.join(tmpdir(), 'chiga-cashbook-smoke-'));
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

  const anonymous = await call(base, tenantRoute('/cashbook?date=2026-12-01'));
  assertState(anonymous, 401, 'Session · signed out', 'anonymous cash book');

  const ownerSignIn = await call(base, tenantRoute('/access/sessions'), {
    method: 'POST',
    body: { login: OWNER_LOGIN, password: OWNER_PASSWORD },
  });
  assertEqual(ownerSignIn.status, 200, 'owner sign-in status');
  const owner = toSession(ownerSignIn, 'owner sign-in');
  assert(owner.body.permissions.includes('Cash.CashBook.Read'), 'owner cash book read');
  assert(owner.body.permissions.includes('Cash.Reconciliation.Accept'), 'owner accepts reconciliation');
  assert(!owner.body.permissions.includes('Cash.CashBook.Write'), 'owner has no cash book write');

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
  assert(accountant.body.permissions.includes('Cash.CashBook.Write'), 'accountant cash book write');
  assert(!accountant.body.permissions.includes('Cash.Reconciliation.Accept'), 'accountant cannot accept');

  const supervisorRead = await call(base, tenantRoute('/cashbook?date=2026-12-01'), {
    session: supervisor,
  });
  assertState(supervisorRead, 403, 'Access · not permitted', 'supervisor cash book read');
  const ownerWrite = await call(base, moneyRoute('/accounts'), {
    method: 'POST',
    session: owner,
    csrf: owner.csrf,
    body: {
      code: 'NOPE',
      name: 'Not allowed',
      kind: 'Bank',
      currency: 'GHS',
    },
  });
  assertState(ownerWrite, 403, 'Access · not permitted', 'owner account open');
  console.log('PASS cash book auth, role and permission gates');

  const book = await call(base, tenantRoute('/cashbook?date=2026-12-01'), {
    session: accountant,
  });
  assertEqual(book.status, 200, 'cash book status');
  assertEqual(book.body.title, 'Cash book · 1 December 2026', 'cash book title');
  assertEqual(book.body.subtitle, '1 December 2026 · 3 accounts', 'cash book subtitle');
  assertEqual(book.body.accountCount, 3, 'cash book account count');
  assertEqual(book.body.reconciledAccounts, 3, 'cash book reconciled count');
  assertEqual(book.body.countedAccounts, 1, 'cash book counted count');
  assert(book.body.statusLine.includes('3 accounts reconciled'), 'cash book status line');
  assertEqual(
    book.body.accounts.map((row) => row.accountLabel).join('|'),
    'Cash box|MoMo · MTN 0244000001|Bank · GCB 0041',
    'cash book account labels',
  );
  const cashRow = book.body.accounts[0];
  assertEqual(cashRow.openingMinor, 0, 'cash opening');
  assertEqual(cashRow.inMinor, 388000, 'cash in');
  assertEqual(cashRow.outMinor, 0, 'cash out');
  assertEqual(cashRow.closingMinor, 388000, 'cash closing');
  assertEqual(cashRow.confirmedMinor, 388000, 'cash confirmed');
  assertEqual(cashRow.varianceMinor, 0, 'cash variance');
  assert(cashRow.reconciledBy.includes('Comfort Boateng 18:45'), 'cash reconciled by');
  const momoRow = book.body.accounts[1];
  assertEqual(momoRow.closingMinor, 149500, 'momo closing');
  assertEqual(momoRow.confirmedMinor, 149500, 'momo confirmed');
  assertEqual(book.body.accounts[2].closingMinor, 0, 'bank closing');
  assertEqual(book.body.totals.inMinor, 537500, 'cash book total in');
  assertEqual(book.body.totals.closingMinor, 537500, 'cash book total closing');
  assertEqual(book.body.moneyInTodayMinor, 537500, 'cash book money in today');
  assertEqual(
    book.body.movements.map((row) => row.label).join('|'),
    'RC-0301 · cash · Musah|RC-0303 · cash · Kofi|MM-4471 · MTN · Musah|MM-4488 · MTN · Kofi',
    'cash book movement rows',
  );
  assertEqual(
    book.body.movements.map((row) => row.reference).join('|'),
    'T-1201-A|T-1201-B|T-1201-A|T-1201-B',
    'cash book movement references',
  );
  assertEqual(book.body.float.floatTargetMinor, 20000, 'float target');
  assertEqual(book.body.float.closingFloatMinor, 149500, 'closing float');
  assertEqual(book.body.float.differenceMinor, 129500, 'above target');
  assertEqual(book.body.float.stateLabel, 'Float · above target', 'float state label');
  assert(book.body.checks.every((check) => check.holds), 'cash book checks hold');
  const movementList = await call(base, moneyRoute('/movements?date=2026-12-01'), {
    session: accountant,
  });
  assertEqual(movementList.status, 200, 'movement list status');
  assertEqual(movementList.body.count, 4, 'movement list count');
  console.log('PASS fixture cash book ties 3 accounts, 4 movements and 5,375.00');

  const noCsrf = await call(base, moneyRoute('/accounts'), {
    method: 'POST',
    session: accountant,
    body: {
      code: 'MTN-02',
      name: 'MTN MoMo 2',
      kind: 'Momo',
      msisdn: '0244000001',
      floatTargetMinor: 20000,
      currency: 'GHS',
    },
  });
  assertState(noCsrf, 403, 'Access · not permitted', 'account open without CSRF');
  const malformed = await call(base, moneyRoute('/accounts'), {
    method: 'POST',
    session: accountant,
    csrf: accountant.csrf,
    body: '{',
  });
  assertState(malformed, 400, 'Money account · unreadable', 'malformed account');
  const account = await call(base, moneyRoute('/accounts'), {
    method: 'POST',
    session: accountant,
    csrf: accountant.csrf,
    body: {
      code: 'MTN-02',
      name: 'MTN MoMo 2',
      kind: 'Momo',
      msisdn: '0244000001',
      floatTargetMinor: 20000,
      currency: 'GHS',
    },
  });
  assertEqual(account.status, 201, 'open account status');
  assertEqual(account.body.code, 'MTN-02', 'open account code');
  assertEqual(account.body.kind, 'momo', 'open account kind');
  assertEqual(account.body.kindLabel, 'Momo', 'open account kind label');
  assertEqual(account.body.label, 'MoMo · MTN MoMo 2 0244000001', 'open account label');
  assertEqual(account.body.submitLine, 'On submit · MTN-02 · Momo · 0244000001', 'open account submit line');
  const duplicateAccount = await call(base, moneyRoute('/accounts'), {
    method: 'POST',
    session: accountant,
    csrf: accountant.csrf,
    body: {
      code: 'mtn-02',
      name: 'Duplicate',
      kind: 'Momo',
      msisdn: '0244000001',
      currency: 'GHS',
    },
  });
  assertState(duplicateAccount, 409, 'Money account · already open', 'duplicate account');
  console.log('PASS open a money account MTN-02 with duplicate refusal');

  const transfer = await call(base, moneyRoute('/transfers'), {
    method: 'POST',
    session: accountant,
    csrf: accountant.csrf,
    body: {
      fromAccountCode: 'momo',
      toAccountCode: 'bank',
      amountMinor: 129500,
      reason: 'above float target',
      businessDate: '2026-12-02',
    },
  });
  assertEqual(transfer.status, 201, 'transfer status');
  assertEqual(transfer.body.transferNo, 'TR-0001', 'transfer number');
  assertEqual(transfer.body.fromAccountLabel, 'MTN MoMo', 'transfer from label');
  assertEqual(transfer.body.toAccountLabel, 'Bank · GCB 0041', 'transfer to label');
  assertEqual(transfer.body.amountMinor, 129500, 'transfer amount');
  assertEqual(transfer.body.fromBeforeMinor, 149500, 'transfer from before');
  assertEqual(transfer.body.fromAfterMinor, 20000, 'transfer from after');
  assertEqual(transfer.body.toBeforeMinor, 0, 'transfer to before');
  assertEqual(transfer.body.toAfterMinor, 129500, 'transfer to after');
  assertEqual(transfer.body.totalBeforeMinor, 537500, 'transfer total before');
  assertEqual(transfer.body.totalAfterMinor, 537500, 'transfer total after');
  assertEqual(transfer.body.cashMovedMinor, 0, 'transfer cash moved');
  assertEqual(transfer.body.legs.length, 2, 'transfer legs');
  assertEqual(transfer.body.legs.filter((leg) => leg.direction === 'out').length, 1, 'transfer out leg');
  assertEqual(transfer.body.legs.filter((leg) => leg.direction === 'in').length, 1, 'transfer in leg');
  assertEqual(
    transfer.body.legs.filter((leg) => leg.direction === 'out').reduce((sum, leg) => sum + leg.amountMinor, 0),
    129500,
    'transfer out sum',
  );
  assertEqual(
    transfer.body.legs.filter((leg) => leg.direction === 'in').reduce((sum, leg) => sum + leg.amountMinor, 0),
    129500,
    'transfer in sum',
  );
  assertEqual(
    transfer.body.legs.reduce((sum, leg) => sum + leg.deltaMinor, 0),
    0,
    'transfer legs net zero',
  );
  assertEqual(
    transfer.body.submitLine,
    'On submit · MTN MoMo −1,295.00 · Bank · GCB 0041 +1,295.00',
    'transfer submit line',
  );
  assertEqual(findCheck(transfer.body.checks, 'Check · 1,495.00 − 1,295.00 = 200.00').holds, true, 'transfer from check');
  assertEqual(findCheck(transfer.body.checks, 'Check · 1,295.00 out = 1,295.00 in').holds, true, 'transfer leg check');
  assertEqual(findCheck(transfer.body.checks, 'Check · total cash unchanged').holds, true, 'transfer total check');
  const transferReadback = await call(base, moneyRoute('/transfers/TR-0001'), {
    session: accountant,
  });
  assertEqual(transferReadback.status, 200, 'transfer readback status');
  assertEqual(transferReadback.body.legs.length, 2, 'transfer readback legs');
  const dayTwo = await call(base, tenantRoute('/cashbook?date=2026-12-02'), {
    session: accountant,
  });
  assertEqual(dayTwo.status, 200, 'day two cash book status');
  const dayTwoMomo = dayTwo.body.accounts.find((row) => row.accountCode === 'momo');
  const dayTwoBank = dayTwo.body.accounts.find((row) => row.accountCode === 'bank');
  assertEqual(dayTwoMomo.openingMinor, 149500, 'day two momo opening');
  assertEqual(dayTwoMomo.outMinor, 129500, 'day two momo out');
  assertEqual(dayTwoMomo.closingMinor, 20000, 'day two momo closing');
  assertEqual(dayTwoBank.openingMinor, 0, 'day two bank opening');
  assertEqual(dayTwoBank.inMinor, 129500, 'day two bank in');
  assertEqual(dayTwoBank.closingMinor, 129500, 'day two bank closing');
  assertEqual(dayTwo.body.totals.closingMinor, 537500, 'day two total closing');
  console.log('PASS paired transfer TR-0001 keeps legs opposite and total cash unchanged');

  const openBank = await call(
    base,
    moneyRoute('/reconciliations/open?accountCode=bank&date=2026-12-02'),
    { session: accountant },
  );
  assertEqual(openBank.status, 200, 'open bank reconciliation status');
  assertEqual(openBank.body.reconciliationNo, null, 'open bank has no number');
  assertEqual(openBank.body.status, 'open', 'open bank status');
  assertEqual(openBank.body.statusLabel, 'Open · not counted', 'open bank status label');
  assertEqual(openBank.body.title, 'Reconcile wallet · GCB 0041', 'open bank title');
  assertEqual(openBank.body.periodLabel, '2 Dec – 2 Dec 2026', 'open bank period');
  assertEqual(openBank.body.basis, 'Movements as posted', 'open bank basis');
  assertEqual(openBank.body.openingMinor, 0, 'open bank opening');
  assertEqual(openBank.body.inMinor, 129500, 'open bank in');
  assertEqual(openBank.body.closingMinor, 129500, 'open bank closing');
  assertEqual(openBank.body.lineCount, 2, 'open bank lines');
  assertEqual(openBank.body.lines[0].line, 'Opening float', 'open bank opening line');
  assertEqual(openBank.body.lines[1].line, 'TR-0001 · transfer · MTN MoMo → Bank · GCB 0041', 'open bank transfer line');
  assertEqual(openBank.body.lines[1].reference, 'TR-0001', 'open bank transfer reference');

  const bankRec = await call(base, moneyRoute('/reconciliations'), {
    method: 'POST',
    session: accountant,
    csrf: accountant.csrf,
    body: {
      accountCode: 'bank',
      periodStart: '2026-12-02',
      periodEnd: '2026-12-02',
      statementClosingMinor: 129500,
      deviceClosingMinor: 129500,
      statementRef: 'GCB-STM-1202',
      note: 'Bank statement agrees to the sweep',
    },
  });
  assertEqual(bankRec.status, 201, 'bank reconciliation status');
  assertEqual(bankRec.body.reconciliationNo, 'RC-0004', 'bank reconciliation number');
  assertEqual(bankRec.body.status, 'open', 'bank reconciliation open');
  assertEqual(bankRec.body.statusLabel, 'Open · counted', 'bank reconciliation label');
  const lockedBank = await call(base, moneyRoute('/reconciliations/RC-0004/lock'), {
    method: 'POST',
    session: accountant,
    csrf: accountant.csrf,
  });
  assertEqual(lockedBank.status, 200, 'bank lock status');
  assertEqual(lockedBank.body.status, 'locked', 'bank locked status');
  assertEqual(lockedBank.body.statusLabel, 'Locked · difference 0.00', 'bank locked label');
  assertEqual(lockedBank.body.statementClosingMinor, 129500, 'bank statement closing');
  assertEqual(lockedBank.body.deviceClosingMinor, 129500, 'bank device closing');
  assertEqual(findCheck(lockedBank.body.checks, 'Check 1,295.00 − 1,295.00 = 0.00').holds, true, 'bank zero difference check');
  assertEqual(lockedBank.body.sweepDocumentLabel, 'registered · not drawn', 'bank sweep document');
  console.log('PASS reconcile wallet RC-0004 locks the bank period with zero difference');

  const openMomo = await call(
    base,
    moneyRoute('/reconciliations/open?accountCode=momo&date=2026-12-02'),
    { session: accountant },
  );
  assertEqual(openMomo.status, 200, 'open momo reconciliation status');
  assertEqual(openMomo.body.title, 'Reconcile wallet · MTN 0244000001', 'open momo title');
  assertEqual(openMomo.body.openingMinor, 149500, 'open momo opening');
  assertEqual(openMomo.body.closingMinor, 20000, 'open momo closing');
  assertEqual(openMomo.body.float.floatTargetMinor, 20000, 'open momo float target');
  assertEqual(openMomo.body.float.differenceMinor, 0, 'open momo float difference');
  assertEqual(openMomo.body.float.stateLabel, 'Float · at target', 'open momo float state');

  const momoRec = await call(base, moneyRoute('/reconciliations'), {
    method: 'POST',
    session: accountant,
    csrf: accountant.csrf,
    body: {
      accountCode: 'momo',
      periodStart: '2026-12-02',
      periodEnd: '2026-12-02',
      statementClosingMinor: 20000,
      deviceClosingMinor: 20000,
      statementRef: 'MTN-STM-1202',
      note: 'Wallet closes at the float target after the sweep',
    },
  });
  assertEqual(momoRec.status, 201, 'momo reconciliation status');
  assertEqual(momoRec.body.reconciliationNo, 'RC-0005', 'momo reconciliation number');
  const lockedMomo = await call(base, moneyRoute('/reconciliations/RC-0005/lock'), {
    method: 'POST',
    session: accountant,
    csrf: accountant.csrf,
  });
  assertEqual(lockedMomo.status, 200, 'momo lock status');
  assertEqual(lockedMomo.body.statusLabel, 'Locked · difference 0.00', 'momo locked label');
  const transferAfterLock = await call(base, moneyRoute('/transfers/TR-0001'), {
    session: accountant,
  });
  assert(transferAfterLock.body.reconciledBy?.startsWith('RC-0005 · '), 'transfer reconciled by');

  const overlap = await call(base, moneyRoute('/reconciliations'), {
    method: 'POST',
    session: accountant,
    csrf: accountant.csrf,
    body: {
      accountCode: 'bank',
      periodStart: '2026-12-01',
      periodEnd: '2026-12-03',
      statementClosingMinor: 0,
    },
  });
  assertState(overlap, 409, 'Reconciliation · period overlaps', 'overlapping period');

  const lockedMovement = await call(base, moneyRoute('/movements'), {
    method: 'POST',
    session: accountant,
    csrf: accountant.csrf,
    body: {
      accountCode: 'bank',
      reason: 'Adjustment',
      direction: 'In',
      businessDate: '2026-12-02',
      amountMinor: 5000,
      note: 'Locked period refuses',
    },
  });
  assertState(lockedMovement, 409, 'Cash book · period locked', 'locked period movement');

  const lockedTransfer = await call(base, moneyRoute('/transfers'), {
    method: 'POST',
    session: accountant,
    csrf: accountant.csrf,
    body: {
      fromAccountCode: 'momo',
      toAccountCode: 'MTN-02',
      amountMinor: 5000,
      reason: 'locked period test',
      businessDate: '2026-12-02',
    },
  });
  assertState(lockedTransfer, 409, 'Cash book · period locked', 'locked period transfer');
  console.log('PASS period non-overlap and locked-period refusals');

  const floatMove = await call(base, moneyRoute('/movements'), {
    method: 'POST',
    session: accountant,
    csrf: accountant.csrf,
    body: {
      accountCode: 'MTN-02',
      reason: 'Adjustment',
      direction: 'In',
      businessDate: '2026-12-05',
      amountMinor: 149500,
      note: 'Float opening',
    },
  });
  assertEqual(floatMove.status, 201, 'float movement status');
  assertEqual(floatMove.body.movementNo, 'MV-0001', 'float movement number');
  assertEqual(floatMove.body.balanceBeforeMinor, 0, 'float movement before');
  assertEqual(floatMove.body.balanceAfterMinor, 149500, 'float movement after');
  assertEqual(floatMove.body.submitLine, 'On submit · MTN MoMo 2 +1,495.00 · Adjustment', 'float movement submit line');
  assertEqual(findCheck(floatMove.body.checks, 'Check · 0.00 + 1,495.00 = 1,495.00').holds, true, 'float movement check');

  const openFloat = await call(
    base,
    moneyRoute('/reconciliations/open?accountCode=MTN-02&date=2026-12-05'),
    { session: accountant },
  );
  assertEqual(openFloat.status, 200, 'open float reconciliation status');
  assertEqual(openFloat.body.status, 'open', 'open float status');
  assertEqual(openFloat.body.statusLabel, 'Open · not counted', 'open float status label');
  assertEqual(openFloat.body.title, 'Reconcile wallet · MTN MoMo 2 0244000001', 'open float title');
  assertEqual(openFloat.body.openingMinor, 0, 'open float opening');
  assertEqual(openFloat.body.inMinor, 149500, 'open float in');
  assertEqual(openFloat.body.closingMinor, 149500, 'open float closing');
  assertEqual(openFloat.body.lineCount, 2, 'open float lines');
  assertEqual(openFloat.body.float.floatTargetMinor, 20000, 'open float target');
  assertEqual(openFloat.body.float.differenceMinor, 129500, 'open float above target');

  const difference = await call(base, moneyRoute('/reconciliations'), {
    method: 'POST',
    session: accountant,
    csrf: accountant.csrf,
    body: {
      accountCode: 'MTN-02',
      periodStart: '2026-12-05',
      periodEnd: '2026-12-05',
      countedMinor: 148300,
      note: 'Counted twice; 12.00 missing',
    },
  });
  assertEqual(difference.status, 201, 'difference reconciliation status');
  assertEqual(difference.body.reconciliationNo, 'RC-0006', 'difference reconciliation number');
  assertEqual(difference.body.status, 'open', 'difference reconciliation state');
  assertEqual(difference.body.countedClosingMinor, 148300, 'difference counted closing');
  assertEqual(difference.body.differenceMinor, -1200, 'difference minor');
  assertEqual(findCheck(difference.body.checks, 'Check 1,483.00 − 1,495.00 = −12.00').holds, true, 'difference check');
  assertEqual(findCheck(difference.body.checks, 'Check · 0.00 + 1,495.00 − 0.00 = 1,495.00').holds, true, 'difference ledger check');

  const lockedDifference = await call(base, moneyRoute('/reconciliations/RC-0006/lock'), {
    method: 'POST',
    session: accountant,
    csrf: accountant.csrf,
  });
  assertEqual(lockedDifference.status, 200, 'difference lock status');
  assertEqual(lockedDifference.body.status, 'locked', 'difference lock state');
  assertEqual(lockedDifference.body.statusLabel, 'Locked · difference −12.00', 'difference lock label');

  const accountantAccept = await call(base, moneyRoute('/reconciliations/RC-0006/accept'), {
    method: 'POST',
    session: accountant,
    csrf: accountant.csrf,
    body: { reason: 'Counted the drawer twice; 12.00 missing' },
  });
  assertState(accountantAccept, 403, 'Access · not permitted', 'accountant accept difference');
  const ownerAccept = await call(base, moneyRoute('/reconciliations/RC-0006/accept'), {
    method: 'POST',
    session: owner,
    csrf: owner.csrf,
    body: { reason: 'Counted the drawer twice; 12.00 missing' },
  });
  assertEqual(ownerAccept.status, 200, 'owner accept difference status');
  assertEqual(ownerAccept.body.acceptedBy, OWNER_NAME, 'owner accepted by');
  assertEqual(ownerAccept.body.acceptanceReason, 'Counted the drawer twice; 12.00 missing', 'owner acceptance reason');
  const repeatAccept = await call(base, moneyRoute('/reconciliations/RC-0006/accept'), {
    method: 'POST',
    session: owner,
    csrf: owner.csrf,
    body: { reason: 'again' },
  });
  assertState(repeatAccept, 409, 'Reconciliation · already accepted', 'repeat acceptance');

  const lockedFloatMovement = await call(base, moneyRoute('/movements'), {
    method: 'POST',
    session: accountant,
    csrf: accountant.csrf,
    body: {
      accountCode: 'MTN-02',
      reason: 'Adjustment',
      direction: 'In',
      businessDate: '2026-12-05',
      amountMinor: 5000,
    },
  });
  assertState(lockedFloatMovement, 409, 'Cash book · period locked', 'locked difference period movement');
  console.log('PASS RC-0006 difference, lock, non-overlap and owner acceptance');

  const manual = await call(base, moneyRoute('/movements'), {
    method: 'POST',
    session: accountant,
    csrf: accountant.csrf,
    body: {
      accountCode: 'cash',
      reason: 'Adjustment',
      direction: 'In',
      businessDate: '2026-12-03',
      amountMinor: 5000,
      note: 'Float rounded up',
    },
  });
  assertEqual(manual.status, 201, 'manual movement status');
  assertEqual(manual.body.movementNo, 'MV-0002', 'manual movement number');
  assertEqual(manual.body.balanceBeforeMinor, 388000, 'manual movement before');
  assertEqual(manual.body.balanceAfterMinor, 393000, 'manual movement after');
  assertEqual(manual.body.submitLine, 'On submit · Cash box +50.00 · Adjustment', 'manual movement submit line');
  assertEqual(findCheck(manual.body.checks, 'Check · 3,880.00 + 50.00 = 3,930.00').holds, true, 'manual movement check');
  const manualReadback = await call(base, moneyRoute('/movements/MV-0002'), {
    session: accountant,
  });
  assertEqual(manualReadback.status, 200, 'manual movement readback status');
  assertEqual(manualReadback.body.businessDate, '2026-12-03', 'manual movement date');
  const dayThree = await call(base, tenantRoute('/cashbook?date=2026-12-03'), {
    session: accountant,
  });
  const dayThreeCash = dayThree.body.accounts.find((row) => row.accountCode === 'cash');
  assertEqual(dayThreeCash.openingMinor, 388000, 'day three cash opening');
  assertEqual(dayThreeCash.inMinor, 5000, 'day three cash in');
  assertEqual(dayThreeCash.closingMinor, 393000, 'day three cash closing');
  console.log('PASS post a money movement MV-0002 on the cash box');

  const health = await call(base, tenantRoute('/health'));
  assertEqual(health.status, 200, 'tenant health status');
  assertEqual(health.body.schema.applied, 29, 'schema applied');
  assertEqual(health.body.schema.pending, 0, 'schema pending');
  assertEqual(health.body.schema.latest, '0029 · ops request errors', 'schema latest');
  assertEqual(health.body.storage.tables, 97, 'schema tables');
  console.log(
    `PASS cash book health · schema ${health.body.schema.applied}/${health.body.schema.pending}`
      + ` · ${health.body.storage.tables} tables`
      + ` · SQLite ${Math.round(health.body.storage.sqliteBytes / 1024)} KB`,
  );
  console.log('CASH BOOK SMOKE PASS');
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
