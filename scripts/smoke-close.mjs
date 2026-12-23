#!/usr/bin/env node
// W4-05 runtime smoke: day-close identities, blockers, accepted differences,
// signatures, day reopen/re-close, period snapshot/reopen and append-only audit
// with backup/restore through a fresh local workerd.
//
// Usage:
//   node scripts/smoke-close.mjs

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
const BLOCKED_SHOP = 'adom-blocked';
const OWNER_LOGIN = 'owner@adomnsuo.gh';
const OWNER_PASSWORD = 'Str0ng!Pass2026';
const ACCOUNTANT_LOGIN = 'accountant@chiga.local';
const ACCOUNTANT_PASSWORD = 'accountant-pass-1';
const PLATFORM_LOGIN = 'platform@chiga.local';
const PLATFORM_PASSWORD = 'platform-local-2026';
const PLATFORM_COOKIE = '__Host-chiga_platform_session';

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

function tenantRoute(shop, suffix = '') {
  return `/api/v1/tenants/${encodeURIComponent(shop)}${suffix}`;
}

function closeRoute(shop, suffix = '') {
  return tenantRoute(shop, `/close${suffix}`);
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

async function platformSignIn(base) {
  const response = await call(base, '/api/v1/ops/sessions', {
    method: 'POST',
    body: { login: PLATFORM_LOGIN, password: PLATFORM_PASSWORD },
  });
  assertEqual(response.status, 200, 'platform sign-in status');
  const raw = response.setCookies.find((cookie) => cookie.startsWith(`${PLATFORM_COOKIE}=`));
  assert(raw, 'platform sign-in: missing platform cookie');
  return {
    cookieHeader: raw.split(';')[0],
    csrf: response.body.csrfToken,
    body: response.body,
  };
}

async function waitForHealth(base, child, logs, timeoutMs = 480000) {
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

function onboarding(shopCode, ownerLogin) {
  return {
    shopName: shopCode === SHOP_CODE ? 'Adom Nsuo Pure Water' : 'Blocked Close Water',
    shopCode,
    manifestName: shopCode === SHOP_CODE ? 'Adom Nsuo' : 'Blocked Water',
    paymentInstruction: 'Pay MTN MoMo · 024 400 0001',
    ownerFirstName: 'Auntie',
    ownerLastName: 'Akos',
    ownerLogin,
    ownerPassword: OWNER_PASSWORD,
    unitsPerBag: 30,
    sachetVolumeMl: 500,
    shelfLifeDays: 30,
    productSku: 'SACHET-500-30',
    productName: 'Sachet water, bag of 30',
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
  persistDir = await mkdtemp(path.join(tmpdir(), 'chiga-close-smoke-'));
  const base = `http://127.0.0.1:${port}`;
  child = spawn('npx', [
    '--yes', 'wrangler', 'dev',
    '--config', 'wrangler.jsonc',
    '--ip', '127.0.0.1',
    '--port', String(port),
    '--log-level', 'error',
    '--show-interactive-dev-session=false',
    '--var', `PLATFORM_OPERATOR_LOGIN:${PLATFORM_LOGIN}`,
    '--var', `PLATFORM_OPERATOR_PASSWORD:${PLATFORM_PASSWORD}`,
    '--var', 'PLATFORM_OPERATOR_NAME:Platform Operator',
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
  const platform = await platformSignIn(base);

  const onboarded = await call(base, '/api/v1/public/onboarding', {
    method: 'POST',
    body: await signupBody(base, call, onboarding(SHOP_CODE, OWNER_LOGIN)),
  });
  assertEqual(onboarded.status, 201, 'onboarding status');

  const ownerSignIn = await call(base, tenantRoute(SHOP_CODE, '/access/sessions'), {
    method: 'POST',
    body: { login: OWNER_LOGIN, password: OWNER_PASSWORD },
  });
  assertEqual(ownerSignIn.status, 200, 'owner sign-in status');
  const owner = toSession(ownerSignIn, 'owner sign-in');
  assert(owner.body.permissions.includes('Close.DayClose.Read'), 'owner day close read');
  assert(owner.body.permissions.includes('Close.DayClose.Write'), 'owner day close write');
  assert(!owner.body.permissions.includes('Reporting.Ledger.Read'), 'owner has no audit read');

  const user = await call(base, tenantRoute(SHOP_CODE, '/access/users'), {
    method: 'POST',
    session: owner,
    csrf: owner.csrf,
    body: { name: 'Comfort Boateng', login: ACCOUNTANT_LOGIN, password: ACCOUNTANT_PASSWORD },
  });
  assertEqual(user.status, 201, 'create accountant status');
  const assigned = await call(
    base,
    tenantRoute(SHOP_CODE, `/access/roles/accountant/members/${user.body.id}`),
    { method: 'PUT', session: owner, csrf: owner.csrf },
  );
  assertEqual(assigned.status, 200, 'assign accountant status');
  const accountantSignIn = await call(base, tenantRoute(SHOP_CODE, '/access/sessions'), {
    method: 'POST',
    body: { login: ACCOUNTANT_LOGIN, password: ACCOUNTANT_PASSWORD },
  });
  assertEqual(accountantSignIn.status, 200, 'accountant sign-in status');
  const accountant = toSession(accountantSignIn, 'accountant sign-in');
  assert(accountant.body.permissions.includes('Close.DayClose.Read'), 'accountant day close read');
  assert(!accountant.body.permissions.includes('Close.DayClose.Write'), 'accountant has no day close write');

  const loaded = await call(base, tenantRoute(SHOP_CODE, '/fixture/load'), {
    method: 'POST',
    headers: { 'content-type': 'application/json' },
    body: await readFile(FIXTURE, 'utf8'),
  });
  assertEqual(loaded.status, 200, 'fixture load status');
  console.log('PASS close auth roles and canonical fixture loaded');

  const anonymousRead = await call(base, closeRoute(SHOP_CODE, '/day/2026-12-01'));
  assertState(anonymousRead, 401, 'Session · signed out', 'anonymous day close read');
  const legacyAnonymous = await call(base, closeRoute(SHOP_CODE, '/day-close/2026-12-01'));
  assertEqual(legacyAnonymous.status, 200, 'legacy fixture day-close read status');
  assertEqual(legacyAnonymous.body.producedBags, 1000, 'legacy fixture produced bags');
  assertEqual(legacyAnonymous.body.bags.leftMinorOrQty, 1000, 'legacy fixture bags');

  const accountantRead = await call(base, closeRoute(SHOP_CODE, '/day/2026-12-01'), {
    session: accountant,
  });
  assertEqual(accountantRead.status, 200, 'accountant day close read status');
  assertEqual(accountantRead.body.status, 'balanced', 'accountant day close status');
  const badDate = await call(base, closeRoute(SHOP_CODE, '/day/2026-13-99'), {
    session: accountant,
  });
  assertState(badDate, 422, 'Day close · date invalid', 'invalid day close date');

  const accountantNoCsrf = await call(base, closeRoute(SHOP_CODE, '/day-close/2026-12-01/close'), {
    method: 'POST',
    session: accountant,
  });
  assertState(accountantNoCsrf, 403, 'Access · not permitted', 'close without CSRF');
  const accountantClose = await call(base, closeRoute(SHOP_CODE, '/day-close/2026-12-01/close'), {
    method: 'POST',
    session: accountant,
    csrf: accountant.csrf,
  });
  assertState(accountantClose, 403, 'Access · not permitted', 'accountant close refusal');

  const account = await call(base, tenantRoute(SHOP_CODE, '/money/accounts'), {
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
  assertEqual(account.status, 201, 'open MTN-02 status');
  const movement = await call(base, tenantRoute(SHOP_CODE, '/money/movements'), {
    method: 'POST',
    session: accountant,
    csrf: accountant.csrf,
    body: {
      accountCode: 'MTN-02',
      reason: 'Adjustment',
      direction: 'In',
      businessDate: '2026-12-01',
      amountMinor: 60000,
      note: 'Opening float counted',
    },
  });
  assertEqual(movement.status, 201, 'accepted difference movement status');
  const difference = await call(base, tenantRoute(SHOP_CODE, '/money/reconciliations'), {
    method: 'POST',
    session: accountant,
    csrf: accountant.csrf,
    body: {
      accountCode: 'MTN-02',
      periodStart: '2026-12-01',
      periodEnd: '2026-12-01',
      countedMinor: 59900,
      note: 'Notes short at the counter',
    },
  });
  assertEqual(difference.status, 201, 'difference reconciliation status');
  assertEqual(difference.body.differenceMinor, -100, 'difference reconciliation amount');
  const differenceNo = difference.body.reconciliationNo;
  const locked = await call(
    base,
    tenantRoute(SHOP_CODE, `/money/reconciliations/${differenceNo}/lock`),
    { method: 'POST', session: accountant, csrf: accountant.csrf },
  );
  assertEqual(locked.status, 200, 'difference reconciliation lock status');
  const accepted = await call(
    base,
    tenantRoute(SHOP_CODE, `/money/reconciliations/${differenceNo}/accept`),
    {
      method: 'POST',
      session: owner,
      csrf: owner.csrf,
      body: { reason: 'Notes short at the counter' },
    },
  );
  assertEqual(accepted.status, 200, 'accepted difference status');
  assertEqual(accepted.body.acceptedBy, 'Auntie Akos', 'accepted difference by');
  console.log('PASS accepted difference on the day comes from the cash book');

  const day = await call(base, closeRoute(SHOP_CODE, '/day-close/2026-12-01'), {
    session: owner,
  });
  assertEqual(day.status, 200, 'day close read status');
  assertEqual(day.body.businessDate, '2026-12-01', 'day close business date');
  assertEqual(day.body.dateLabel, '1 December 2026', 'day close date label');
  assertEqual(day.body.periodLabel, '1 Dec – 1 Dec 2026', 'day close period label');
  assertEqual(day.body.basis, 'Documents as posted', 'day close basis');
  assertEqual(day.body.status, 'balanced', 'day close status');
  assert(/^Balanced \d\d:\d\d · not yet closed$/.test(day.body.statusLabel), 'day close status label');
  assertEqual(day.body.statusBarLabel, 'Balanced', 'day close status bar label');
  assertEqual(day.body.bags.leftMinorOrQty, 1000, 'bags left');
  assertEqual(day.body.bags.rightMinorOrQty, 1000, 'bags right');
  assertEqual(day.body.bags.differenceMinorOrQty, 0, 'bags difference');
  assertEqual(day.body.bags.balanced, true, 'bags balanced');
  assertEqual(day.body.bags.terms.length, 5, 'bags terms');
  assertEqual(day.body.money.leftMinorOrQty, 624000, 'money left');
  assertEqual(day.body.money.rightMinorOrQty, 624000, 'money right');
  assertEqual(day.body.money.differenceMinorOrQty, 0, 'money difference');
  assertEqual(day.body.money.balanced, true, 'money balanced');
  assertEqual(day.body.positions.inStockMinor, 424340, 'in stock');
  assertEqual(day.body.positions.inCashMinor, 537500, 'in cash');
  assertEqual(day.body.positions.inDebtMinor, 24000, 'in debt');
  assertEqual(day.body.debtorsRowsTotalMinor, 24000, 'debtors rows total');
  assertEqual(day.body.debtorsTieLabel, '240.00 = 240.00', 'debtors tie label');
  assertEqual(day.body.debtorsTieHolds, true, 'debtors tie holds');
  assertEqual(day.body.blockers.length, 0, 'day close blockers');
  assertEqual(day.body.routes.trips, 2, 'routes trips');
  assertEqual(day.body.routes.vehicles, 2, 'routes vehicles');
  assertEqual(day.body.routes.stopsServed, 19, 'routes stops served');
  assertEqual(day.body.routes.bagsDelivered, 475, 'routes bags delivered');
  assertEqual(day.body.tripsSettled, 2, 'trips settled');
  assertEqual(day.body.tripsTotal, 2, 'trips total');
  assertEqual(day.body.cashAccountsCounted, 1, 'cash boxes counted');
  assertEqual(day.body.cashAccountsTotal, 1, 'cash boxes total');
  assertEqual(day.body.lastCountedLabel, '18:45', 'cash box counted at');
  assertEqual(day.body.acceptedDifferenceMinor, -100, 'accepted difference total');
  assertEqual(day.body.acceptedDifferences.length, 1, 'accepted difference rows');
  assertEqual(day.body.acceptedDifferences[0].accountName, 'MTN MoMo 2', 'accepted account');
  assertEqual(day.body.acceptedDifferences[0].differenceMinor, -100, 'accepted row difference');
  assertEqual(day.body.acceptedDifferences[0].acceptedBy, 'Auntie Akos', 'accepted row acceptor');
  assertEqual(day.body.documentsRead, 'Runs 2 · trips 2 · receipts 19 · invoices 2',
    'day close documents read');
  assert(day.body.rows.some((row) => row.label === 'Trips not settled' && row.value === 'none'),
    'trips not settled row');
  assert(day.body.rows.some((row) => row.label === 'Cash box counted' && row.value === '1 of 1 · 18:45'),
    'cash box row');
  assert(day.body.rows.some((row) => row.label === 'Counted differences · accepted'
    && row.value === '−1.00 · Auntie Akos'), 'accepted difference row');
  console.log('PASS day close frame 04: both identities, blockers and accepted differences');

  const closed = await call(base, closeRoute(SHOP_CODE, '/day-close/2026-12-01/close'), {
    method: 'POST',
    session: owner,
    csrf: owner.csrf,
  });
  assertEqual(closed.status, 200, 'close day status');
  assertEqual(closed.body.status, 'closed', 'closed day status');
  assert(/^Closed \d\d:\d\d · period locked$/.test(closed.body.statusLabel), 'closed day status label');
  assertEqual(closed.body.statusBarLabel, 'Closed · locked', 'closed day status bar');
  assertEqual(closed.body.closedBy, 'Auntie Akos', 'closed by');
  assert(/^\d\d:\d\d$/.test(closed.body.closedAtLabel), 'closed at label');
  assertEqual(closed.body.attempt, 1, 'day close attempt');
  assertEqual(closed.body.canClose, false, 'closed day cannot close again');
  const duplicate = await call(base, closeRoute(SHOP_CODE, '/day-close/2026-12-01/close'), {
    method: 'POST',
    session: owner,
    csrf: owner.csrf,
  });
  assertState(duplicate, 409, 'Day close · already closed', 'duplicate day close');

  const proof = await call(base, closeRoute(SHOP_CODE, '/day-close/2026-12-01/proof'), {
    session: accountant,
  });
  assertEqual(proof.status, 200, 'day close proof status');
  assertEqual(proof.body.periodLabel, '1 Dec – 1 Dec 2026', 'proof period');
  assertEqual(proof.body.mappingVersion, 'v2', 'proof mapping');
  assertEqual(proof.body.documentsRead, 'Runs 2 · trips 2 · receipts 19 · invoices 2',
    'proof documents read');
  assertEqual(proof.body.checks.length, 2, 'proof checks');
  assert(proof.body.checks.every((check) => check.balanced), 'proof checks balanced');
  assertEqual(proof.body.checks[0].label, 'Bags · attempt 1', 'proof bags label');
  assertEqual(proof.body.checks[0].differenceLabel, '0 · Balanced', 'proof bags difference');
  assertEqual(proof.body.checks[1].differenceLabel, '0.00 · Balanced', 'proof money difference');
  assertEqual(proof.body.closedByLabel, `Auntie Akos ${closed.body.closedAtLabel}`, 'proof closed by label');
  console.log('PASS closed day, duplicate refusal and proof attempt 1');

  const prepare = await call(
    base,
    closeRoute(SHOP_CODE, '/day-close/2026-12-01/signatures/prepare'),
    { method: 'POST', session: accountant, csrf: accountant.csrf },
  );
  assertEqual(prepare.status, 200, 'prepare signature status');
  assertEqual(prepare.body.prepared.actor, 'Comfort Boateng', 'prepared signature actor');
  const sameActor = await call(
    base,
    closeRoute(SHOP_CODE, '/day-close/2026-12-01/signatures/approve'),
    { method: 'POST', session: accountant, csrf: accountant.csrf },
  );
  assertState(sameActor, 403, 'Access · not permitted', 'accountant approve refusal');
  const approve = await call(
    base,
    closeRoute(SHOP_CODE, '/day-close/2026-12-01/signatures/approve'),
    { method: 'POST', session: owner, csrf: owner.csrf },
  );
  assertEqual(approve.status, 200, 'approve signature status');
  assertEqual(approve.body.signedOff, true, 'signature signed off');
  assertEqual(approve.body.approved.actor, 'Auntie Akos', 'approved signature actor');
  console.log('PASS append-only report signature prepared and approved by two actors');

  const reopenNoReason = await call(base, closeRoute(SHOP_CODE, '/day-close/2026-12-01/reopen'), {
    method: 'POST',
    session: owner,
    csrf: owner.csrf,
    body: { reason: '' },
  });
  assertState(reopenNoReason, 422, 'Day close · reason required', 'day reopen without reason');
  const reopened = await call(base, closeRoute(SHOP_CODE, '/day-close/2026-12-01/reopen'), {
    method: 'POST',
    session: owner,
    csrf: owner.csrf,
    body: { reason: 'Cash count corrected' },
  });
  assertEqual(reopened.status, 200, 'day reopen status');
  assertEqual(reopened.body.status, 'balanced', 'reopened day status');
  assertEqual(reopened.body.reopenedBy, 'Auntie Akos', 'reopened by');
  assertEqual(reopened.body.reopenReason, 'Cash count corrected', 'reopen reason');
  assertEqual(reopened.body.reopens.length, 1, 'day reopens');
  const reclosed = await call(base, closeRoute(SHOP_CODE, '/day-close/2026-12-01/close'), {
    method: 'POST',
    session: owner,
    csrf: owner.csrf,
  });
  assertEqual(reclosed.status, 200, 'day re-close status');
  assertEqual(reclosed.body.attempt, 2, 'day re-close attempt');
  assert(/^Closed \d\d:\d\d · period locked$/.test(reclosed.body.statusLabel), 'day re-close status label');
  const secondProof = await call(base, closeRoute(SHOP_CODE, '/day-close/2026-12-01/proof'), {
    session: accountant,
  });
  assertEqual(secondProof.body.attempt, 2, 'proof attempt 2');
  assertEqual(secondProof.body.checks[0].label, 'Bags · attempt 2', 'proof attempt 2 label');
  assertEqual(secondProof.body.reopens.length, 1, 'proof keeps reopen history');
  console.log('PASS reopen with reason, re-close as attempt 2 and reopen history kept');

  for (let dayNumber = 2; dayNumber <= 31; dayNumber += 1) {
    const date = `2026-12-${String(dayNumber).padStart(2, '0')}`;
    const response = await call(base, closeRoute(SHOP_CODE, `/day-close/${date}/close`), {
      method: 'POST',
      session: owner,
      csrf: owner.csrf,
    });
    assertEqual(response.status, 200, `close empty ${date} status`);
  }
  const filed = await call(base, tenantRoute(SHOP_CODE, '/tax/return/file'), {
    method: 'POST',
    session: accountant,
    csrf: accountant.csrf,
    body: { period: '2026-12', note: 'December return checked' },
  });
  assertEqual(filed.status, 201, 'file return status');

  const periodRead = await call(base, closeRoute(SHOP_CODE, '/period?month=2026-12'), {
    session: accountant,
  });
  assertEqual(periodRead.status, 200, 'period close read status');
  assertEqual(periodRead.body.periodKey, '2026-12', 'period key');
  assertEqual(periodRead.body.monthLabel, 'December 2026', 'period month label');
  assertEqual(periodRead.body.periodLabel, '1 Dec – 31 Dec 2026', 'period label');
  assertEqual(periodRead.body.daysClosed, 31, 'period days closed');
  assertEqual(periodRead.body.daysInMonth, 31, 'period days in month');
  assertEqual(periodRead.body.tripsSettled, 2, 'period trips settled');
  assertEqual(periodRead.body.tripsTotal, 2, 'period trips total');
  assertEqual(periodRead.body.returnsFiled, 1, 'period returns filed');
  assertEqual(periodRead.body.returnsTotal, 1, 'period returns total');
  assert(periodRead.body.blockers.every((row) => row.clear), 'period blockers clear');
  assertEqual(periodRead.body.canClose, true, 'period can close');
  assertEqual(periodRead.body.status, 'ready', 'period ready status');
  console.log('PASS period close frame 51 blockers clear after every day and return');

  const accountantPeriod = await call(base, closeRoute(SHOP_CODE, '/period/close?month=2026-12'), {
    method: 'POST',
    session: accountant,
    csrf: accountant.csrf,
  });
  assertState(accountantPeriod, 403, 'Access · not permitted', 'accountant period close refusal');
  const periodClosed = await call(base, closeRoute(SHOP_CODE, '/period/close?month=2026-12'), {
    method: 'POST',
    session: owner,
    csrf: owner.csrf,
  });
  assertEqual(periodClosed.status, 200, 'period close status');
  assertEqual(periodClosed.body.status, 'closed', 'period closed status');
  assertEqual(periodClosed.body.closedBy, 'Auntie Akos', 'period closed by');
  assertEqual(periodClosed.body.mappingVersion, 'v2', 'period mapping');
  assertEqual(periodClosed.body.debitMinor, periodClosed.body.creditMinor, 'period debit = credit');
  assertEqual(periodClosed.body.differenceMinor, 0, 'period difference');
  assertEqual(periodClosed.body.revision, 1, 'period revision');
  assert(periodClosed.body.documents.length > 0, 'period snapshot documents');
  const periodDuplicate = await call(base, closeRoute(SHOP_CODE, '/period/close?month=2026-12'), {
    method: 'POST',
    session: owner,
    csrf: owner.csrf,
  });
  assertState(periodDuplicate, 409, 'Period close · already closed', 'duplicate period close');

  const periodReopenNoReason = await call(base, closeRoute(SHOP_CODE, '/period/reopen?month=2026-12'), {
    method: 'POST',
    session: owner,
    csrf: owner.csrf,
    body: { reason: '' },
  });
  assertState(periodReopenNoReason, 422, 'Period close · reason required', 'period reopen without reason');
  const periodReopened = await call(base, closeRoute(SHOP_CODE, '/period/reopen?month=2026-12'), {
    method: 'POST',
    session: owner,
    csrf: owner.csrf,
    body: { reason: 'Late supplier bill correction' },
  });
  assertEqual(periodReopened.status, 200, 'period reopen status');
  assertEqual(periodReopened.body.status, 'reopened', 'period reopened status');
  assertEqual(periodReopened.body.reopenReason, 'Late supplier bill correction', 'period reopen reason');
  assertEqual(periodReopened.body.reopens.length, 1, 'period reopens');
  const periodReclosed = await call(base, closeRoute(SHOP_CODE, '/period/close?month=2026-12'), {
    method: 'POST',
    session: owner,
    csrf: owner.csrf,
  });
  assertEqual(periodReclosed.status, 200, 'period re-close status');
  assertEqual(periodReclosed.body.revision, 2, 'period re-close revision');
  assertEqual(periodReclosed.body.reopens.length, 1, 'period re-close keeps reopen');
  console.log('PASS period snapshot closed, reopened with reason and re-closed at revision 2');

  const anonymousAudit = await call(base, tenantRoute(SHOP_CODE, '/audit?from=2026-12-01&to=2026-12-31'));
  assertState(anonymousAudit, 401, 'Session · signed out', 'anonymous audit trail');
  const ownerAudit = await call(base, tenantRoute(SHOP_CODE, '/audit?from=2026-12-01&to=2026-12-31'), {
    session: owner,
  });
  assertState(ownerAudit, 403, 'Access · not permitted', 'owner audit trail refusal');
  const badAuditDate = await call(base, tenantRoute(SHOP_CODE, '/audit?from=2026-13-01&to=2026-12-31'), {
    session: accountant,
  });
  assertState(badAuditDate, 422, 'Audit trail · period invalid', 'invalid audit period');
  const audit = await call(base, tenantRoute(SHOP_CODE, '/audit?from=2026-12-01&to=2026-12-31'), {
    session: accountant,
  });
  assertEqual(audit.status, 200, 'audit trail status');
  assertEqual(audit.body.periodLabel, '1 Dec – 31 Dec 2026', 'audit period label');
  assertEqual(audit.body.basis, 'Audit rows', 'audit basis');
  assertEqual(audit.body.statusLabel, 'Posted', 'audit status');
  assert(audit.body.proof, 'audit trail carries close proof');
  assertEqual(audit.body.proof.documentsRead, 'Runs 2 · trips 2 · receipts 19 · invoices 2',
    'audit proof documents');
  assert(audit.body.rows.some((row) => row.object === 'Day close 2026-12-01' && row.action === 'Closed'),
    'audit has day close');
  assert(audit.body.rows.some((row) => row.object.startsWith('Sale invoice INV-0891') && row.action === 'Posted'),
    'audit has sale invoice');
  assert(audit.body.rows.some((row) => row.object === 'Settlement T-1201-B' && row.action === 'Settled'),
    'audit has settlement');
  assert(audit.body.rows.some((row) => row.object.startsWith('Period close December 2026')
    && row.action === 'Reopened'), 'audit has period reopen');
  console.log('PASS audit trail frame 67: proof, posted records and append-only rows');

  const backup = await call(base, tenantRoute(SHOP_CODE, '/backup'), {
    method: 'POST',
    session: platform,
    csrf: platform.csrf,
  });
  assertEqual(backup.status, 200, 'backup status');
  assertEqual(backup.body.schemaVersion, 29, 'backup schema version');
  const probe = await call(base, closeRoute(SHOP_CODE, '/period/reopen?month=2026-12'), {
    method: 'POST',
    session: owner,
    csrf: owner.csrf,
    body: { reason: 'Audit restore probe' },
  });
  assertEqual(probe.status, 200, 'restore probe reopen status');
  const beforeRestore = await call(base, tenantRoute(SHOP_CODE, '/audit?from=2026-12-01&to=2026-12-31'), {
    session: accountant,
  });
  assert(beforeRestore.body.rows.some((row) => row.reason === 'Audit restore probe'),
    'probe audit row exists before restore');
  const restore = await call(base, tenantRoute(SHOP_CODE, '/restore'), {
    method: 'POST',
    session: platform,
    csrf: platform.csrf,
  });
  assertEqual(restore.status, 200, 'restore status');
  const afterRestore = await call(base, tenantRoute(SHOP_CODE, '/audit?from=2026-12-01&to=2026-12-31'), {
    session: accountant,
  });
  assert(!afterRestore.body.rows.some((row) => row.reason === 'Audit restore probe'),
    'restore removes the post-backup audit row');
  assertEqual(afterRestore.body.rows.length, beforeRestore.body.rows.length - 1,
    'audit row count restored');
  console.log('PASS backup/restore preserves the append-only audit trail');

  const blockedOnboard = await call(base, '/api/v1/public/onboarding', {
    method: 'POST',
    body: await signupBody(base, call, onboarding(BLOCKED_SHOP, 'owner@blockedwater.gh')),
  });
  assertEqual(blockedOnboard.status, 201, 'blocked tenant onboarding status');
  const blockedOwnerSignIn = await call(base, tenantRoute(BLOCKED_SHOP, '/access/sessions'), {
    method: 'POST',
    body: { login: 'owner@blockedwater.gh', password: OWNER_PASSWORD },
  });
  assertEqual(blockedOwnerSignIn.status, 200, 'blocked owner sign-in status');
  const blockedOwner = toSession(blockedOwnerSignIn, 'blocked owner sign-in');
  const fixture = JSON.parse(await readFile(FIXTURE, 'utf8'));
  fixture.operations.settlements = fixture.operations.settlements.filter(
    (row) => row.tripNo !== 'T-1201-A',
  );
  const blockedLoaded = await call(base, tenantRoute(BLOCKED_SHOP, '/fixture/load'), {
    method: 'POST',
    headers: { 'content-type': 'application/json' },
    body: JSON.stringify(fixture),
  });
  assertEqual(blockedLoaded.status, 200, 'blocked fixture load status');
  const blockedDay = await call(base, closeRoute(BLOCKED_SHOP, '/day-close/2026-12-01'), {
    session: blockedOwner,
  });
  assertEqual(blockedDay.status, 200, 'blocked day close read status');
  assertEqual(blockedDay.body.status, 'blocked', 'blocked day close status');
  assert(blockedDay.body.statusLabel.includes('T-1201-A open'), 'blocked day close status label');
  assertEqual(blockedDay.body.tripsSettled, 1, 'blocked trips settled');
  assertEqual(blockedDay.body.tripsTotal, 2, 'blocked trips total');
  const tripBlocker = blockedDay.body.blockers.find((row) => row.code === 'trips_not_settled');
  assert(tripBlocker, 'blocked day has trips_not_settled');
  assert(tripBlocker.detail.includes('T-1201-A'), 'blocked day names T-1201-A');
  const blockedClose = await call(base, closeRoute(BLOCKED_SHOP, '/day-close/2026-12-01/close'), {
    method: 'POST',
    session: blockedOwner,
    csrf: blockedOwner.csrf,
  });
  assertState(blockedClose, 409, 'Day close · blocked', 'close refuses open trip');
  console.log('PASS frame 36: close refuses an open trip T-1201-A');

  const health = await call(base, tenantRoute(SHOP_CODE, '/health'));
  assertEqual(health.status, 200, 'health status');
  assertEqual(health.body.schema.applied, 29, 'schema applied');
  assertEqual(health.body.schema.pending, 0, 'schema pending');
  assertEqual(health.body.schema.latest, '0029 · ops request errors', 'schema latest');
  assertEqual(health.body.storage.tables, 97, 'schema tables');
  console.log(
    `PASS close health · schema ${health.body.schema.applied}/${health.body.schema.pending}`
      + ` · ${health.body.storage.tables} tables`
      + ` · SQLite ${Math.round(health.body.storage.sqliteBytes / 1024)} KB`,
  );
  console.log('CLOSE SMOKE PASS');
}

main()
  .catch((error) => {
    console.error(`CLOSE SMOKE FAILED: ${error.message}`);
    if (logs.length) {
      console.error(logs.join(''));
    }
    process.exitCode = 1;
  })
  .finally(async () => {
    await stopWorker();
    process.exit(process.exitCode ?? 0);
  });
