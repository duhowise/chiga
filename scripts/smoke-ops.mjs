#!/usr/bin/env node
// W6-02 runtime smoke: the daily cron fans one queue message per registered
// tenant, the queue runs the reminder sweep in the tenant's DO, and the sweep
// writes only ops_alerts. Proves due-bill, recall follow-up and revocation
// alerts raise once, replay idempotently, clear when the fact clears, touch no
// ledger row, and feed the platform health/watchdog reads.
//
// Usage:
//   node scripts/smoke-ops.mjs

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
const COOKIE_NAME = '__Host-chiga_session';
const CSRF_HEADER = 'x-csrf-token';
const SHOP_CODE = 'adom-ops';
const OWNER_LOGIN = 'owner@adomops.gh';
const OWNER_PASSWORD = 'Str0ng!Pass2026';
const ACCOUNTANT_LOGIN = 'accountant@chiga.local';
const ACCOUNTANT_PASSWORD = 'accountant-pass-1';
const SUPERVISOR_LOGIN = 'supervisor@chiga.local';
const SUPERVISOR_PASSWORD = 'supervisor-pass-1';
const QA_LOGIN = 'qa@chiga.local';
const QA_PASSWORD = 'qa-pass-1';
const PLATFORM_LOGIN = 'platform@chiga.local';
const PLATFORM_PASSWORD = 'platform-local-2026';
const PLATFORM_COOKIE = '__Host-chiga_platform_session';
const RIDER_LOGIN = 'rider@chiga.local';
const RIDER_PASSWORD = 'rider-pass-1';
const TLS_HOST = 'ashaiman.example.test';
const WATCHDOG_NOTE = 'External watchdog · health and SSL checks · no ledger writes';
const ALERTS_NOTE = 'Queue · EVENTS · no ledger writes from cron';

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

function utcDay(days) {
  const date = new Date();
  date.setUTCHours(0, 0, 0, 0);
  date.setUTCDate(date.getUTCDate() + days);
  return date;
}

function isoDay(date) {
  return date.toISOString().slice(0, 10);
}

function formatDay(date) {
  return new Intl.DateTimeFormat('en-GB', {
    day: 'numeric',
    month: 'short',
    year: 'numeric',
    timeZone: 'UTC',
  }).format(date);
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

function configurationRoute(suffix = '') {
  return tenantRoute(`/configuration${suffix}`);
}

function productionRoute(suffix = '') {
  return tenantRoute(`/production${suffix}`);
}

function dispatchRoute(suffix = '') {
  return tenantRoute(`/dispatch${suffix}`);
}

function payablesRoute(suffix = '') {
  return tenantRoute(`/payables${suffix}`);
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
    requestId: response.headers.get('x-request-id') || '',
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
      const response = await fetch(`${base}/health`);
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

async function waitForAlerts(base, session, predicate, label, timeoutMs = 30000) {
  const deadline = Date.now() + timeoutMs;
  let last = null;
  while (Date.now() < deadline) {
    const response = await call(base, tenantRoute('/ops/alerts'), { session });
    if (response.status === 200) {
      last = response.body;
      if (predicate(last)) {
        return last;
      }
    }
    await new Promise((resolve) => setTimeout(resolve, 250));
  }
  throw new Error(`${label}: timed out waiting for alerts; last ${JSON.stringify(last)}\n${logs.join('')}`);
}

async function waitForBackupOverview(base, session, predicate, label, timeoutMs = 30000) {
  const deadline = Date.now() + timeoutMs;
  let last = null;
  while (Date.now() < deadline) {
    const response = await call(base, '/api/v1/ops/backup', { session });
    if (response.status === 200) {
      last = response.body;
      if (predicate(last)) {
        return last;
      }
    }
    await new Promise((resolve) => setTimeout(resolve, 250));
  }
  throw new Error(`${label}: timed out waiting for backup overview; last ${JSON.stringify(last)}\n${logs.join('')}`);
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
  ];
}

function releaseBody() {
  return {
    sampleRef: 'LAB-OPS-01',
    sampleTakenAt: new Date().toISOString(),
    qcSpecCode: 'SACHET-01',
    checks: specTests().map((test) => ({
      code: test.code,
      block: test.block,
      outcome: 'pass',
      result: 'measured',
    })),
  };
}

function billBody(docNo, supplierCode, description, issuedDate, dueDate, lines) {
  return {
    docNo,
    supplierCode,
    description,
    issuedDate,
    dueDate,
    basis: 'actual',
    serviceFrom: issuedDate,
    serviceTo: dueDate,
    currency: 'GHS',
    lines,
  };
}

async function main() {
  const today = utcDay(0);
  const todayIso = isoDay(today);
  const dueSoon = utcDay(3);
  const dueFar = utcDay(45);
  const port = await freePort();
  persistDir = await mkdtemp(path.join(tmpdir(), 'chiga-ops-smoke-'));
  const base = `http://127.0.0.1:${port}`;
  child = spawn('npx', [
    '--yes', 'wrangler', 'dev',
    '--config', 'wrangler.jsonc',
    '--ip', '127.0.0.1',
    '--port', String(port),
    '--log-level', 'error',
    '--show-interactive-dev-session=false',
    '--persist-to', persistDir,
    '--test-scheduled',
    '--var', `WATCHDOG_TLS_HOST:${TLS_HOST}`,
    '--var', `WATCHDOG_TLS_EXPIRES_ON:${isoDay(utcDay(90))}`,
    '--var', `PLATFORM_OPERATOR_LOGIN:${PLATFORM_LOGIN}`,
    '--var', `PLATFORM_OPERATOR_PASSWORD:${PLATFORM_PASSWORD}`,
    '--var', 'PLATFORM_OPERATOR_NAME:Platform Operator',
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
    body: await signupBody(base, call, onboarding()),
  });
  assertEqual(onboarded.status, 201, 'onboarding status');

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
      body: { value, effectiveFrom: isoDay(utcDay(-1)) },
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
  const rider = await createRoleUser(
    'Musah Ibrahim',
    RIDER_LOGIN,
    RIDER_PASSWORD,
    'rider',
  );

  const customer = await call(base, dispatchRoute('/customers'), {
    method: 'POST',
    session: owner,
    csrf: owner.csrf,
    body: customerBody('C-014', 'Maame Serwaa Provisions', '0244 000 010'),
  });
  assertEqual(customer.status, 201, 'create customer status');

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

  const run = await call(base, productionRoute('/runs'), {
    method: 'POST',
    session: supervisor,
    csrf: supervisor.csrf,
    body: {
      runNo: 'R-0411',
      batchCode: 'B-0412-A',
      businessDate: todayIso,
      machine: 'M-01',
      shift: 'A',
      operator: 'Yaw Mensah',
      productSku: 'SACHET-BAG',
      waterSource: 'borehole',
      waterDrawnLitres: 7335,
      bagsProduced: 495,
      bagsRejected: 6,
      rejects: [{ code: 'seal_leak', bags: 6 }],
    },
  });
  assertEqual(run.status, 201, 'create run status');
  const issue = await call(base, productionRoute('/runs/R-0411/issues'), {
    method: 'POST',
    session: supervisor,
    csrf: supervisor.csrf,
    body: {
      docNo: 'MI-R-0411',
      fromLocation: 'depot',
      toLocation: 'production:M-01',
      businessDate: todayIso,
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
      ],
    },
  });
  assertEqual(issue.status, 201, 'issue run status');
  const cost = await call(base, productionRoute('/runs/R-0411/cost-lines'), {
    method: 'POST',
    session: supervisor,
    csrf: supervisor.csrf,
    body: { kind: 'other', quantity: 1, unit: 'lump_sum', rateMinor: 52740, currency: 'GHS' },
  });
  assertEqual(cost.status, 201, 'cost line status');
  for (const stage of ['treated', 'filled', 'sealed', 'packed', 'submit']) {
    const moved = await call(base, productionRoute(`/runs/R-0411/${stage}`), {
      method: 'POST',
      session: supervisor,
      csrf: supervisor.csrf,
    });
    assertEqual(moved.status, 200, `run ${stage} status`);
  }
  const released = await call(base, productionRoute('/runs/R-0411/release'), {
    method: 'POST',
    session: qa,
    csrf: qa.csrf,
    body: releaseBody(),
  });
  assertEqual(released.status, 201, 'release run status');

  const allocation = await call(base, productionRoute('/batches/B-0412-A/allocations'), {
    method: 'POST',
    session: supervisor,
    csrf: supervisor.csrf,
    body: {
      kind: 'delivered',
      bags: 10,
      tripNo: 'T-OPS-A',
      stopSeq: 1,
      customerCode: 'C-014',
      vehiclePlate: 'GT-4521-24',
      riderName: 'Musah',
      documents: 'SR-OPS-01',
      valueMinor: 12000,
    },
  });
  assertEqual(allocation.status, 201, 'allocate delivered stop status');

  const recall = await call(base, productionRoute('/batches/B-0412-A/recalls'), {
    method: 'POST',
    session: qa,
    csrf: qa.csrf,
    body: { reason: 'Coliform after release' },
  });
  assertEqual(recall.status, 201, 'raise recall status');
  assertEqual(recall.body.recallNo, 'RC-0001', 'recall no');
  assertEqual(recall.body.pendingStops, 1, 'recall pending stops');

  const supplier = await call(base, payablesRoute('/suppliers'), {
    method: 'POST',
    session: accountant,
    csrf: accountant.csrf,
    body: { code: 'PLASTIC', name: 'PolyPack Ghana', type: 'packaging' },
  });
  assertEqual(supplier.status, 201, 'create supplier status');
  const dueBill = await call(base, payablesRoute('/bills'), {
    method: 'POST',
    session: accountant,
    csrf: accountant.csrf,
    body: billBody('FB-OPS-1', 'PLASTIC', 'Film · December', isoDay(utcDay(-2)),
      isoDay(dueSoon), [
        { item: 'Film', costKind: 'film', quantity: 10, unit: 'kg', unitPriceMinor: 7200 },
      ]),
  });
  assertEqual(dueBill.status, 201, 'create due bill status');
  assertEqual(dueBill.body.totalMinor, 72000, 'due bill total');
  const farBill = await call(base, payablesRoute('/bills'), {
    method: 'POST',
    session: accountant,
    csrf: accountant.csrf,
    body: billBody('FB-OPS-FAR', 'PLASTIC', 'Film · next quarter', todayIso,
      isoDay(dueFar), [
        { item: 'Film', costKind: 'film', quantity: 10, unit: 'kg', unitPriceMinor: 7200 },
      ]),
  });
  assertEqual(farBill.status, 201, 'create far bill status');

  const riderRecord = await call(base, dispatchRoute('/riders'), {
    method: 'POST',
    session: owner,
    csrf: owner.csrf,
    body: { code: 'R-001', name: 'Musah Ibrahim', phone: '024 400 0002' },
  });
  assertEqual(riderRecord.status, 201, 'create rider status');
  const linked = await call(base, dispatchRoute('/riders/R-001/account'), {
    method: 'PUT',
    session: owner,
    csrf: owner.csrf,
    body: { accountLogin: RIDER_LOGIN },
  });
  assertEqual(linked.status, 200, 'link rider account status');
  const device = await call(base, dispatchRoute('/rider/devices'), {
    method: 'POST',
    session: rider,
    csrf: rider.csrf,
    body: {
      deviceId: 'dev-ops-01',
      label: 'Musah handset',
      platform: 'web',
      appVersion: '1.4.0',
    },
  });
  assertEqual(device.status, 201, 'register rider device status');
  const revoked = await call(base, dispatchRoute('/devices/dev-ops-01/revoke'), {
    method: 'POST',
    session: supervisor,
    csrf: supervisor.csrf,
    body: { wipe: true },
  });
  assertEqual(revoked.status, 200, 'revoke device status');
  assertEqual(revoked.body.wipeRequested, true, 'revoke wipe requested');
  console.log('PASS seeded bill, recall follow-up and revoked handset');

  const anonymousAlerts = await call(base, tenantRoute('/ops/alerts'));
  assertState(anonymousAlerts, 401, 'Session · signed out', 'anonymous ops alerts');
  const riderAlerts = await call(base, tenantRoute('/ops/alerts'), { session: rider });
  assertState(riderAlerts, 403, 'Access · not permitted', 'rider ops alerts');
  for (const [session, label] of [
    [owner, 'owner'],
    [accountant, 'accountant'],
    [supervisor, 'supervisor'],
    [qa, 'qa'],
  ]) {
    const read = await call(base, tenantRoute('/ops/alerts'), { session });
    assertEqual(read.status, 200, `${label} ops alerts status`);
  }
  const emptyAlerts = await call(base, tenantRoute('/ops/alerts'), { session: owner });
  assertEqual(emptyAlerts.body.openCount, 0, 'alerts empty before sweep');
  assertEqual(emptyAlerts.body.rows.length, 0, 'alerts rows empty before sweep');
  assertEqual(emptyAlerts.body.checks[0].label, 'Check · 0 open + 0 clear = 0 alerts',
    'alerts empty check');
  console.log('PASS ops alert auth and empty state');

  const registerBefore = await call(base, payablesRoute(`/register?asOf=${todayIso}`), {
    session: accountant,
  });
  assertEqual(registerBefore.status, 200, 'register before sweep');
  const traceBefore = await call(base, productionRoute('/batches/B-0412-A'), { session: qa });
  assertEqual(traceBefore.status, 200, 'trace before sweep');
  const devicesBefore = await call(base, dispatchRoute('/devices'), { session: owner });
  assertEqual(devicesBefore.body.total, 1, 'devices before sweep');

  const firstCron = await fetch(`${base}/__scheduled?cron=0+6+*+*+*`);
  assert(firstCron.ok, `scheduled trigger returned ${firstCron.status}`);
  const alertsOpen = await waitForAlerts(
    base,
    owner,
    (body) => body.openCount === 3,
    'first sweep raises three alerts',
  );
  assertEqual(alertsOpen.clearCount, 0, 'alerts clear after first sweep');
  assertEqual(alertsOpen.rows.length, 3, 'alerts total after first sweep');
  assertEqual(alertsOpen.checks[0].label, 'Check · 3 open + 0 clear = 3 alerts',
    'alerts open check');
  assertEqual(alertsOpen.checks[0].holds, true, 'alerts open check holds');
  const billRow = alertsOpen.rows.find((row) => row.kind === 'bill_due');
  assert(billRow, 'bill due row raised');
  assertEqual(billRow.kindLabel, 'Bill due', 'bill due label');
  assertEqual(billRow.subject, 'FB-OPS-1 · PLASTIC', 'bill due subject');
  assertEqual(billRow.basis, `Due ${formatDay(dueSoon)}`, 'bill due basis');
  assertEqual(billRow.dueOn, isoDay(dueSoon), 'bill due date');
  assertEqual(billRow.state, 'open', 'bill due state');
  assertEqual(billRow.stateLabel, 'Open', 'bill due state label');
  assert(!alertsOpen.rows.some((row) => row.subject.startsWith('FB-OPS-FAR')),
    'far bill outside the lead window');
  const recallRow = alertsOpen.rows.find((row) => row.kind === 'recall_follow_up');
  assert(recallRow, 'recall follow-up row raised');
  assertEqual(recallRow.kindLabel, 'Recall follow-up', 'recall label');
  assertEqual(recallRow.subject, 'RC-0001 · B-0412-A', 'recall subject');
  assertEqual(recallRow.basis, '1 stop pending', 'recall basis');
  const revocationRow = alertsOpen.rows.find((row) => row.kind === 'revocation_expiry');
  assert(revocationRow, 'revocation expiry row raised');
  assertEqual(revocationRow.kindLabel, 'Revocation expiry', 'revocation label');
  assertEqual(revocationRow.subject, 'dev-ops-01', 'revocation subject');
  assertEqual(revocationRow.basis, `Wipe pending · ${formatDay(today)}`, 'revocation basis');
  console.log('PASS first sweep raised due bill, recall follow-up and revocation expiry');

  const backupOverview = await waitForBackupOverview(
    base,
    platform,
    (body) => (body.rows ?? []).some((row) => row.tenant === `tenant:${SHOP_CODE}`
      && String(row.backupLabel ?? '').endsWith(' · format 2')),
    'daily cron writes a tenant backup',
  );
  const backupRow = backupOverview.rows.find((row) => row.tenant === `tenant:${SHOP_CODE}`);
  assert(backupRow, 'scheduled backup row present');
  assert(String(backupRow.backupLabel).endsWith(' · format 2'), 'scheduled backup label');
  console.log('PASS daily cron writes a format 2 tenant backup to R2');

  const anonymousHealth = await call(base, '/api/v1/ops/health');
  assertState(anonymousHealth, 401, 'Platform · signed out', 'anonymous platform health');
  const health = await call(base, '/api/v1/ops/health', { session: platform });
  assertEqual(health.status, 200, 'platform health status');
  assertEqual(health.body.state, 'healthy', 'platform health state');
  assertEqual(health.body.stateLabel, 'Healthy', 'platform health label');
  assertEqual(health.body.note, WATCHDOG_NOTE, 'platform health note');
  assertEqual(health.body.tenants, 1, 'platform health tenants');
  assertEqual(health.body.tenantsHealthy, 1, 'platform health healthy tenants');
  assertEqual(health.body.openAlerts, 3, 'platform health open alerts');
  assertEqual(health.body.healthTarget, `tenant:${SHOP_CODE}`, 'platform health target');
  assertEqual(health.body.cron.schedule, '0 6 * * *', 'platform cron schedule');
  assertEqual(health.body.cron.state, 'current', 'platform cron state');
  assertEqual(health.body.cron.stateLabel, 'Current', 'platform cron label');
  assert(health.body.cron.lastRunAt, 'platform cron last run');
  assertEqual(health.body.ssl.host, TLS_HOST, 'platform ssl host');
  assertEqual(health.body.ssl.state, 'valid', 'platform ssl state');
  assertEqual(health.body.ssl.stateLabel, 'Valid', 'platform ssl label');
  assertEqual(health.body.checks.length, 4, 'platform health checks');
  assertEqual(
    health.body.checks.map((check) => `${check.check}:${check.stateLabel}`).join('|'),
    'Worker:Healthy|Cron:Current|Health check:Passing|SSL certificate:Valid',
    'platform health check states',
  );
  assert(health.body.checks.every((check) => check.ok), 'platform health checks hold');
  console.log('PASS platform health watchdog reports current, passing and valid');

  const platformAlerts = await call(base, '/api/v1/ops/alerts', { session: platform });
  assertEqual(platformAlerts.status, 200, 'platform alerts status');
  assertEqual(platformAlerts.body.openCount, 3, 'platform alerts open');
  assertEqual(platformAlerts.body.clearCount, 2, 'platform alerts clear');
  assertEqual(platformAlerts.body.schedule, '0 6 * * *', 'platform alerts schedule');
  assertEqual(platformAlerts.body.note, ALERTS_NOTE, 'platform alerts note');
  assertEqual(platformAlerts.body.checks[0].label, 'Check · 3 open + 2 clear = 5 alerts',
    'platform alerts check');
  assertEqual(platformAlerts.body.rows.length, 5, 'platform alerts rows');
  assertEqual(
    platformAlerts.body.rows.map((row) => row.kind).join('|'),
    'bill_due|recall_follow_up|revocation_expiry|health_check|ssl_expiry',
    'platform alerts order',
  );
  const healthCheckRow = platformAlerts.body.rows.find((row) => row.kind === 'health_check');
  assertEqual(healthCheckRow.kindLabel, 'Health check', 'platform health check label');
  assertEqual(healthCheckRow.subject, `tenant:${SHOP_CODE}`, 'platform health check subject');
  assert(healthCheckRow.basis.startsWith('200 · '), 'platform health check basis');
  assertEqual(healthCheckRow.stateLabel, 'Clear', 'platform health check state');
  const sslRow = platformAlerts.body.rows.find((row) => row.kind === 'ssl_expiry');
  assertEqual(sslRow.kindLabel, 'SSL expiry', 'platform ssl row label');
  assertEqual(sslRow.subject, TLS_HOST, 'platform ssl row subject');
  assertEqual(sslRow.stateLabel, 'Clear', 'platform ssl row state');
  for (const word of ['GH¢', 'minor', 'amount', 'customer', 'Maame']) {
    assert(!platformAlerts.text.includes(word), `platform alerts leaked ${word}`);
    assert(!health.text.includes(word), `platform health leaked ${word}`);
  }
  console.log('PASS platform alerts carry five rows and no ledger amount or customer');

  const anonymousVerification = await call(base, `/api/v1/ops/tenants/${SHOP_CODE}/verification`);
  assertState(anonymousVerification, 401, 'Platform · signed out',
    'anonymous platform verification');
  const missingVerification = await call(base, '/api/v1/ops/tenants/no-such-shop/verification', {
    session: platform,
  });
  assertState(missingVerification, 404, 'Tenant · not found', 'unknown tenant verification');
  const verification = await call(base, `/api/v1/ops/tenants/${SHOP_CODE}/verification`, {
    session: platform,
  });
  assertEqual(verification.status, 200, 'platform verification status');
  assertEqual(verification.body.tenant, SHOP_CODE, 'platform verification tenant');
  assertEqual(verification.body.businessDate, todayIso, 'platform verification date');
  assertEqual(verification.body.source, 'live', 'platform verification source');
  assertEqual(verification.body.evaluated, true, 'platform verification evaluated');
  assertEqual(verification.body.holds, true, 'platform verification holds');
  assertEqual(verification.body.checked, 13, 'platform verification checked');
  assertEqual(verification.body.failed, 0, 'platform verification failed');
  assertEqual(verification.body.skipped, 1, 'platform verification skipped');
  assert(verification.body.rows.some((row) => row.label === 'Dispatch · dispatch summary'
    && row.state === 'n/a'), 'platform verification dispatch skipped');
  assertEqual(verification.body.summary, '13 checked · 0 failed · 1 not evaluable',
    'platform verification summary');
  console.log('PASS platform verification refuses anonymous and unknown tenants and checks the live day');

  assert(/^[0-9a-f]+$/.test(health.requestId), 'response carries x-request-id');

  const refusedPayout = await call(base, payablesRoute('/payouts'), {
    method: 'POST',
    session: accountant,
    csrf: accountant.csrf,
    body: {},
  });
  assertState(refusedPayout, 422, 'Payout · bill required', 'refused payout');
  const beacon = await call(base, '/api/v1/public/client-errors', {
    method: 'POST',
    body: { tenant: SHOP_CODE, surface: 'day-close', kind: 'exception' },
  });
  assertEqual(beacon.status, 204, 'client error beacon status');
  const unknownBeacon = await call(base, '/api/v1/public/client-errors', {
    method: 'POST',
    body: { tenant: 'no-such-shop', surface: 'day-close', kind: 'exception' },
  });
  assertEqual(unknownBeacon.status, 204, 'unknown shop beacon status');
  const errors = await call(base, '/api/v1/ops/errors', { session: platform });
  assertEqual(errors.status, 200, 'platform errors status');
  assertEqual(errors.body.days, 7, 'platform errors days');
  assertEqual(errors.body.tenants, 1, 'platform errors tenants');
  const payablesRow = errors.body.rows.find((row) => row.tenant === SHOP_CODE
    && row.route === 'payables');
  assert(payablesRow, 'payables refusal counted');
  assertEqual(payablesRow.status, 422, 'payables refusal status');
  assertEqual(payablesRow.statusLabel, '422', 'payables refusal status label');
  assertEqual(payablesRow.count, 1, 'payables refusal count');
  assertEqual(payablesRow.lastRef, refusedPayout.requestId, 'payables refusal ref');
  const clientRow = errors.body.rows.find((row) => row.tenant === SHOP_CODE
    && row.route === 'client:day-close');
  assert(clientRow, 'client beacon counted');
  assertEqual(clientRow.status, 0, 'client beacon status');
  assertEqual(clientRow.statusLabel, 'Client', 'client beacon status label');
  assertEqual(clientRow.lastRef, 'exception', 'client beacon kind');
  assert(errors.body.total >= 2, 'errors total counts both rows');
  for (const word of ['GH¢', 'minor', 'customer', 'Maame']) {
    assert(!errors.text.includes(word), `platform errors leaked ${word}`);
  }
  console.log('PASS error counters count a refusal and a client beacon without a body');

  const registerAfter = await call(base, payablesRoute(`/register?asOf=${todayIso}`), {
    session: accountant,
  });
  assertEqual(registerAfter.body.totalMinor, registerBefore.body.totalMinor, 'sweep writes no bill total');
  assertEqual(registerAfter.body.paidMinor, registerBefore.body.paidMinor, 'sweep writes no payout');
  assertEqual(registerAfter.body.billsCount, registerBefore.body.billsCount, 'sweep writes no bill');
  const traceAfter = await call(base, productionRoute('/batches/B-0412-A'), { session: qa });
  assertEqual(traceAfter.body.goodBags, traceBefore.body.goodBags, 'sweep writes no batch');
  assertEqual(traceAfter.body.recall.recallNo, traceBefore.body.recall.recallNo,
    'sweep writes no recall');
  const devicesAfter = await call(base, dispatchRoute('/devices'), { session: owner });
  assertEqual(devicesAfter.body.revoked, devicesBefore.body.revoked, 'sweep writes no device');
  console.log('PASS cron sweep writes no bill, batch, recall or device ledger row');

  const replay = await fetch(`${base}/__scheduled?cron=0+6+*+*+*`);
  assert(replay.ok, `scheduled replay returned ${replay.status}`);
  await new Promise((resolve) => setTimeout(resolve, 1500));
  const alertsReplay = await call(base, tenantRoute('/ops/alerts'), { session: owner });
  assertEqual(alertsReplay.body.openCount, 3, 'replay keeps three open');
  assertEqual(alertsReplay.body.rows.length, 3, 'replay keeps three rows');
  for (const row of alertsReplay.body.rows) {
    const original = alertsOpen.rows.find((item) => item.alertKey === row.alertKey);
    assert(original, `replay row ${row.alertKey} matches first sweep`);
    assertEqual(row.raisedAt, original.raisedAt, `replay keeps raisedAt for ${row.kind}`);
  }
  console.log('PASS replay is idempotent and keeps raisedAt');

  const payout = await call(base, payablesRoute('/payouts'), {
    method: 'POST',
    session: accountant,
    csrf: accountant.csrf,
    body: {
      billDocNo: 'FB-OPS-1',
      amountMinor: 72000,
      accountCode: 'cash',
      businessDate: todayIso,
      note: 'paid in full',
    },
  });
  assertEqual(payout.status, 201, 'bill payout status');
  const notices = await call(base, productionRoute('/recalls/RC-0001/notices'), { session: qa });
  assertEqual(notices.status, 200, 'recall notices status');
  assertEqual(notices.body.pending, 1, 'recall notice pending');
  const notice = await call(base, productionRoute('/recalls/RC-0001/notices'), {
    method: 'POST',
    session: qa,
    csrf: qa.csrf,
    body: { stopId: notices.body.rows[0].stopId, outcome: 'told' },
  });
  assertEqual(notice.status, 201, 'recall notice told status');
  const wiped = await call(base, dispatchRoute('/rider/devices/dev-ops-01/wiped'), {
    method: 'POST',
    session: rider,
    csrf: rider.csrf,
  });
  assertEqual(wiped.status, 200, 'wipe ack status');
  assertEqual(wiped.body.status, 'wiped', 'wipe ack state');

  const clearCron = await fetch(`${base}/__scheduled?cron=0+6+*+*+*`);
  assert(clearCron.ok, `scheduled clear trigger returned ${clearCron.status}`);
  const alertsCleared = await waitForAlerts(
    base,
    owner,
    (body) => body.openCount === 0 && body.clearCount === 3,
    'sweep clears the three reminders',
  );
  assertEqual(alertsCleared.rows.length, 3, 'cleared rows retained');
  assert(alertsCleared.rows.every((row) => row.state === 'resolved' && row.stateLabel === 'Clear'),
    'cleared rows state');
  assertEqual(alertsCleared.checks[0].label, 'Check · 0 open + 3 clear = 3 alerts',
    'cleared check');
  const platformCleared = await call(base, '/api/v1/ops/alerts', { session: platform });
  assertEqual(platformCleared.body.openCount, 0, 'platform alerts open after clear');
  assertEqual(platformCleared.body.clearCount, 5, 'platform alerts clear after clear');
  assertEqual(platformCleared.body.checks[0].label, 'Check · 0 open + 5 clear = 5 alerts',
    'platform cleared check');
  console.log('PASS sweep resolves paid bill, told recall and wiped handset');

  // Access mail settings (CHIGA-D-136): the platform operator sets the sender
  // and Resend key from the platform; the key is write-only.
  const mailUnauthed = await call(base, '/api/v1/ops/mail');
  assertState(mailUnauthed, 401, 'Platform · signed out', 'mail settings without session');
  const mailInitial = await call(base, '/api/v1/ops/mail', { session: platform });
  assertEqual(mailInitial.status, 200, 'mail settings status');
  assertEqual(mailInitial.body.mode, 'sink', 'mail initial mode');
  assertEqual(mailInitial.body.source, 'sink', 'mail initial source');
  assertEqual(mailInitial.body.saved, false, 'mail initial saved');
  assert(mailInitial.body.lastSend && mailInitial.body.lastSend.ok === true,
    'mail settings carry the last send outcome (the sign-up code mail)');
  const mailNoCsrf = await call(base, '/api/v1/ops/mail', {
    method: 'PUT',
    session: platform,
    body: { from: 'Chiga <no-reply@chiga.app>', apiKey: 're_test_key' },
  });
  assertState(mailNoCsrf, 403, 'Platform · not permitted', 'mail save without csrf');
  const mailNoSender = await call(base, '/api/v1/ops/mail', {
    method: 'PUT',
    session: platform,
    csrf: platform.csrf,
    body: { from: '' },
  });
  assertState(mailNoSender, 422, 'Mail · sender required', 'mail save without sender');
  const mailBadSender = await call(base, '/api/v1/ops/mail', {
    method: 'PUT',
    session: platform,
    csrf: platform.csrf,
    body: { from: 'not a sender' },
  });
  assertState(mailBadSender, 422, 'Mail · sender invalid', 'mail save with bad sender');
  const mailNoKey = await call(base, '/api/v1/ops/mail', {
    method: 'PUT',
    session: platform,
    csrf: platform.csrf,
    body: { from: 'Chiga <no-reply@chiga.app>' },
  });
  assertState(mailNoKey, 422, 'Mail · key required', 'mail save without key');
  const mailSecret = 're_test_key_123';
  const mailSaved = await call(base, '/api/v1/ops/mail', {
    method: 'PUT',
    session: platform,
    csrf: platform.csrf,
    body: { from: 'Chiga <no-reply@chiga.app>', apiKey: mailSecret },
  });
  assertEqual(mailSaved.status, 200, 'mail save status');
  assertEqual(mailSaved.body.mode, 'resend', 'mail saved mode');
  assertEqual(mailSaved.body.source, 'platform', 'mail saved source');
  assertEqual(mailSaved.body.from, 'Chiga <no-reply@chiga.app>', 'mail saved sender');
  assertEqual(mailSaved.body.fromSource, 'platform', 'mail saved sender source');
  assertEqual(mailSaved.body.saved, true, 'mail saved flag');
  assertEqual(mailSaved.body.updatedBy, PLATFORM_LOGIN, 'mail saved by');
  assert(!mailSaved.text.includes(mailSecret), 'mail response must not echo the key');
  const mailKept = await call(base, '/api/v1/ops/mail', {
    method: 'PUT',
    session: platform,
    csrf: platform.csrf,
    body: { from: 'Chiga <mail@chiga.app>', apiKey: '' },
  });
  assertEqual(mailKept.status, 200, 'mail update status');
  assertEqual(mailKept.body.from, 'Chiga <mail@chiga.app>', 'mail updated sender');
  assertEqual(mailKept.body.source, 'platform', 'mail keeps the saved key');
  const sinkWhileSaved = await call(base, '/api/v1/public/mail-sink');
  assertEqual(sinkWhileSaved.status, 404, 'mail sink off while a platform key is saved');
  const mailCleared = await call(base, '/api/v1/ops/mail', {
    method: 'DELETE',
    session: platform,
    csrf: platform.csrf,
  });
  assertEqual(mailCleared.status, 200, 'mail clear status');
  assertEqual(mailCleared.body.mode, 'sink', 'mail cleared mode');
  assertEqual(mailCleared.body.source, 'sink', 'mail cleared source');
  assertEqual(mailCleared.body.saved, false, 'mail cleared saved');
  const mailTestEmpty = await call(base, '/api/v1/ops/mail/test', {
    method: 'POST',
    session: platform,
    csrf: platform.csrf,
    body: { to: '' },
  });
  assertState(mailTestEmpty, 422, 'Mail · recipient required', 'mail test without recipient');
  const mailTestBad = await call(base, '/api/v1/ops/mail/test', {
    method: 'POST',
    session: platform,
    csrf: platform.csrf,
    body: { to: 'not-an-address' },
  });
  assertState(mailTestBad, 422, 'Mail · recipient invalid', 'mail test with bad recipient');
  const mailTest = await call(base, '/api/v1/ops/mail/test', {
    method: 'POST',
    session: platform,
    csrf: platform.csrf,
    body: { to: OWNER_LOGIN },
  });
  assertEqual(mailTest.status, 200, 'mail test status');
  assertEqual(mailTest.body.mode, 'sink', 'mail test mode');
  assertEqual(mailTest.body.sent, true, 'mail test sent');
  const mailAfterTest = await call(base, '/api/v1/ops/mail', { session: platform });
  assertEqual(mailAfterTest.status, 200, 'mail settings after test status');
  assert(mailAfterTest.body.lastSend && mailAfterTest.body.lastSend.ok === true,
    'last send recorded after the test email');
  assert(String(mailAfterTest.body.lastSend.at ?? '').length > 0,
    'last send carries a timestamp');
  assertEqual(mailAfterTest.body.lastSend.detail, '', 'a clean send carries no provider reply');
  const mailSink = await call(base, '/api/v1/public/mail-sink');
  assertEqual(mailSink.status, 200, 'mail sink status');
  const testMail = (mailSink.body.mails ?? []).find((mail) => mail.to === OWNER_LOGIN
    && mail.subject === 'Chiga · Test email');
  assert(testMail, 'mail test must reach the dev sink');
  assert(testMail.html.startsWith('<!doctype html>') && testMail.html.includes('Test email'),
    'mail test carries the HTML template');
  assert(testMail.html.includes('Chiga &lt;onboarding@resend.dev&gt;'),
    'mail test template names the escaped default sender');
  assert(testMail.text.includes('Sender: Chiga <onboarding@resend.dev>.'),
    'mail test text names the sender');
  assert(!testMail.html.includes('href=') && !testMail.html.includes('<script'),
    'mail test template carries no link or script');
  console.log('PASS platform mail settings · key write-only · test email');

  // Platform settings (CHIGA-D-138): named operators replace the deploy-secret
  // sign-in, onboarding policy and default plan, monitoring certificate and
  // the maintenance/announcement switch.
  const policyOpen = await call(base, '/api/v1/public/onboarding-policy');
  assertEqual(policyOpen.status, 200, 'onboarding policy status');
  assertEqual(policyOpen.body.mode, 'open', 'onboarding policy default mode');
  assertEqual(policyOpen.body.inviteRequired, false, 'onboarding policy default invite');
  const noticeOpen = await call(base, '/api/v1/public/platform-notice');
  assertEqual(noticeOpen.status, 200, 'platform notice status');
  assertEqual(noticeOpen.body.maintenance, false, 'platform notice default maintenance');
  assertEqual(noticeOpen.body.announcement, '', 'platform notice default announcement');

  const settingsAnon = await call(base, '/api/v1/ops/settings');
  assertState(settingsAnon, 401, 'Platform · signed out', 'settings without session');
  const settingsInitial = await call(base, '/api/v1/ops/settings', { session: platform });
  assertEqual(settingsInitial.status, 200, 'settings status');
  assertEqual(settingsInitial.body.onboardingMode, 'open', 'settings default mode');
  assertEqual(settingsInitial.body.inviteCode, '', 'settings default invite code');
  assertEqual(settingsInitial.body.defaultPlan, 'standard', 'settings default plan');
  assertEqual(settingsInitial.body.plans.join('|'), 'standard|pro', 'settings default plans');
  assertEqual(settingsInitial.body.maintenance, false, 'settings default maintenance');
  assertEqual(settingsInitial.body.tlsHost, '', 'settings default tls host');
  const settingsNoCsrf = await call(base, '/api/v1/ops/settings', {
    method: 'PUT',
    session: platform,
    body: { onboardingMode: 'closed' },
  });
  assertState(settingsNoCsrf, 403, 'Platform · not permitted', 'settings save without csrf');
  const settingsBadMode = await call(base, '/api/v1/ops/settings', {
    method: 'PUT',
    session: platform,
    csrf: platform.csrf,
    body: { onboardingMode: 'chaos' },
  });
  assertState(settingsBadMode, 422, 'Settings · onboarding mode invalid', 'settings bad onboarding mode');
  const settingsBadPlans = await call(base, '/api/v1/ops/settings', {
    method: 'PUT',
    session: platform,
    csrf: platform.csrf,
    body: { plans: ['Standard Plan'] },
  });
  assertState(settingsBadPlans, 422, 'Settings · plans invalid', 'settings bad plans');
  const settingsBadPlan = await call(base, '/api/v1/ops/settings', {
    method: 'PUT',
    session: platform,
    csrf: platform.csrf,
    body: { defaultPlan: 'gold' },
  });
  assertState(settingsBadPlan, 422, 'Settings · plan invalid', 'settings bad default plan');
  const settingsBadInvite = await call(base, '/api/v1/ops/settings', {
    method: 'PUT',
    session: platform,
    csrf: platform.csrf,
    body: { onboardingMode: 'invite', inviteCode: '' },
  });
  assertState(settingsBadInvite, 422, 'Settings · invite code invalid', 'settings invite mode without code');
  const settingsBadHost = await call(base, '/api/v1/ops/settings', {
    method: 'PUT',
    session: platform,
    csrf: platform.csrf,
    body: { tlsHost: 'shop example.test' },
  });
  assertState(settingsBadHost, 422, 'Settings · host invalid', 'settings bad tls host');
  const settingsBadDate = await call(base, '/api/v1/ops/settings', {
    method: 'PUT',
    session: platform,
    csrf: platform.csrf,
    body: { tlsExpiresOn: '31-01-2027' },
  });
  assertState(settingsBadDate, 422, 'Settings · date invalid', 'settings bad tls date');
  const settingsBadNotice = await call(base, '/api/v1/ops/settings', {
    method: 'PUT',
    session: platform,
    csrf: platform.csrf,
    body: { announcement: 'line one\nline two' },
  });
  assertState(settingsBadNotice, 422, 'Settings · notice invalid', 'settings bad announcement');
  console.log('PASS platform settings defaults, validation refusals and csrf gate');

  const operatorsAnon = await call(base, '/api/v1/ops/operators');
  assertState(operatorsAnon, 401, 'Platform · signed out', 'operators without session');
  const operatorsInitial = await call(base, '/api/v1/ops/operators', { session: platform });
  assertEqual(operatorsInitial.status, 200, 'operators status');
  assertEqual(operatorsInitial.body.count, 0, 'operators initial count');
  assertEqual(operatorsInitial.body.environmentOperator, true, 'operators env operator');
  const operatorLogin = 'ops@chiga.test';
  const operatorPassword = 'Platform pass 2026';
  const platformPrehash = (login, password) => pbkdf2Sync(
    password,
    `chiga-platform-prehash:v1:${login.toLowerCase()}`,
    600000,
    32,
    'sha256',
  ).toString('hex');
  const operatorPrehash = platformPrehash(operatorLogin, operatorPassword);
  const operatorBadLogin = await call(base, '/api/v1/ops/operators', {
    method: 'POST',
    session: platform,
    csrf: platform.csrf,
    body: { login: 'not a login', name: 'Ops Two', prehash: operatorPrehash },
  });
  assertState(operatorBadLogin, 422, 'Operator · login invalid', 'operator bad login');
  const operatorNoName = await call(base, '/api/v1/ops/operators', {
    method: 'POST',
    session: platform,
    csrf: platform.csrf,
    body: { login: operatorLogin, name: '', prehash: operatorPrehash },
  });
  assertState(operatorNoName, 422, 'Operator · name required', 'operator empty name');
  const operatorNoPassword = await call(base, '/api/v1/ops/operators', {
    method: 'POST',
    session: platform,
    csrf: platform.csrf,
    body: { login: operatorLogin, name: 'Ops Two', prehash: 'short' },
  });
  assertState(operatorNoPassword, 422, 'Operator · password required', 'operator bad prehash');
  const operatorNoCsrf = await call(base, '/api/v1/ops/operators', {
    method: 'POST',
    session: platform,
    body: { login: operatorLogin, name: 'Ops Two', prehash: operatorPrehash },
  });
  assertState(operatorNoCsrf, 403, 'Platform · not permitted', 'operator create without csrf');
  const operatorCreated = await call(base, '/api/v1/ops/operators', {
    method: 'POST',
    session: platform,
    csrf: platform.csrf,
    body: { login: operatorLogin, name: 'Ops Two', prehash: operatorPrehash },
  });
  assertEqual(operatorCreated.status, 201, 'operator create status');
  assertEqual(operatorCreated.body.login, operatorLogin, 'operator created login');
  assertEqual(operatorCreated.body.name, 'Ops Two', 'operator created name');
  assertEqual(operatorCreated.body.active, true, 'operator created active');
  assert(!operatorCreated.text.includes('prehash') && !operatorCreated.text.includes('hash'),
    'operator create must not echo the stored hash');
  const operatorDuplicate = await call(base, '/api/v1/ops/operators', {
    method: 'POST',
    session: platform,
    csrf: platform.csrf,
    body: { login: operatorLogin, name: 'Ops Two', prehash: operatorPrehash },
  });
  assertState(operatorDuplicate, 409, 'Operator · exists', 'operator duplicate login');
  const operatorsAfter = await call(base, '/api/v1/ops/operators', { session: platform });
  assertEqual(operatorsAfter.body.count, 1, 'operators count after create');
  assertEqual(operatorsAfter.body.operators[0].login, operatorLogin, 'operators row login');
  assertEqual(operatorsAfter.body.operators[0].name, 'Ops Two', 'operators row name');
  assertEqual(operatorsAfter.body.operators[0].active, true, 'operators row active');
  assert(!operatorsAfter.text.includes('prehash') && !operatorsAfter.text.includes('hash'),
    'operators list must not leak the stored hash');

  const operatorPlain = await call(base, '/api/v1/ops/sessions', {
    method: 'POST',
    body: { login: operatorLogin, password: operatorPassword },
  });
  assertState(operatorPlain, 401, 'Platform · credentials invalid', 'named operator refuses a plain password');
  const operatorWrong = await call(base, '/api/v1/ops/sessions', {
    method: 'POST',
    body: { login: operatorLogin, prehash: '0'.repeat(64) },
  });
  assertState(operatorWrong, 401, 'Platform · credentials invalid', 'named operator wrong prehash');
  const operatorSignIn = await call(base, '/api/v1/ops/sessions', {
    method: 'POST',
    body: { login: operatorLogin, prehash: operatorPrehash },
  });
  assertEqual(operatorSignIn.status, 200, 'named operator sign-in status');
  assertEqual(operatorSignIn.body.login, operatorLogin, 'named operator sign-in login');
  assertEqual(operatorSignIn.body.name, 'Ops Two', 'named operator sign-in name');
  const operatorRaw = operatorSignIn.setCookies.find((cookie) => cookie.startsWith(`${PLATFORM_COOKIE}=`));
  assert(operatorRaw, 'named operator sign-in: missing platform cookie');
  const operatorSession = {
    cookieHeader: operatorRaw.split(';')[0],
    csrf: operatorSignIn.body.csrfToken,
  };
  const operatorMe = await call(base, '/api/v1/ops/session', { session: operatorSession });
  assertEqual(operatorMe.status, 200, 'named operator session status');
  assertEqual(operatorMe.body.login, operatorLogin, 'named operator session login');
  const operatorSettings = await call(base, '/api/v1/ops/settings', { session: operatorSession });
  assertEqual(operatorSettings.status, 200, 'named operator reads settings');

  const operatorPath = `/api/v1/ops/operators/${encodeURIComponent(operatorLogin)}`;
  const operatorMissing = await call(base, '/api/v1/ops/operators/nobody%40chiga.test', {
    method: 'PUT',
    session: platform,
    csrf: platform.csrf,
    body: { name: 'Nobody' },
  });
  assertState(operatorMissing, 404, 'Operator · not found', 'operator missing');
  const operatorRenamed = await call(base, operatorPath, {
    method: 'PUT',
    session: platform,
    csrf: platform.csrf,
    body: { name: 'Ops Lead' },
  });
  assertEqual(operatorRenamed.status, 200, 'operator rename status');
  assertEqual(operatorRenamed.body.name, 'Ops Lead', 'operator renamed');
  assertEqual(operatorRenamed.body.updatedBy, PLATFORM_LOGIN, 'operator renamed by');
  const operatorDisabled = await call(base, operatorPath, {
    method: 'PUT',
    session: platform,
    csrf: platform.csrf,
    body: { active: false },
  });
  assertEqual(operatorDisabled.status, 200, 'operator disable status');
  assertEqual(operatorDisabled.body.active, false, 'operator disabled');
  const operatorSessionAfterDisable = await call(base, '/api/v1/ops/session', { session: operatorSession });
  assertState(operatorSessionAfterDisable, 401, 'Platform · signed out', 'disabling an operator revokes their session');
  const operatorSignInDisabled = await call(base, '/api/v1/ops/sessions', {
    method: 'POST',
    body: { login: operatorLogin, prehash: operatorPrehash },
  });
  assertState(operatorSignInDisabled, 401, 'Platform · credentials invalid', 'disabled operator sign-in');
  const operatorNewPassword = 'Platform pass 2027';
  const operatorNewPrehash = platformPrehash(operatorLogin, operatorNewPassword);
  const operatorReset = await call(base, operatorPath, {
    method: 'PUT',
    session: platform,
    csrf: platform.csrf,
    body: { active: true, prehash: operatorNewPrehash },
  });
  assertEqual(operatorReset.status, 200, 'operator reset status');
  assertEqual(operatorReset.body.active, true, 'operator re-enabled');
  const operatorOldPrehash = await call(base, '/api/v1/ops/sessions', {
    method: 'POST',
    body: { login: operatorLogin, prehash: operatorPrehash },
  });
  assertState(operatorOldPrehash, 401, 'Platform · credentials invalid', 'password reset retires the old prehash');
  const operatorSignInAgain = await call(base, '/api/v1/ops/sessions', {
    method: 'POST',
    body: { login: operatorLogin, prehash: operatorNewPrehash },
  });
  assertEqual(operatorSignInAgain.status, 200, 'operator sign-in after reset');
  const operatorNewRaw = operatorSignInAgain.setCookies.find((cookie) => cookie.startsWith(`${PLATFORM_COOKIE}=`));
  assert(operatorNewRaw, 'operator sign-in after reset: missing platform cookie');
  const operatorNewSession = {
    cookieHeader: operatorNewRaw.split(';')[0],
    csrf: operatorSignInAgain.body.csrfToken,
  };

  const signOutAllAnon = await call(base, '/api/v1/ops/sessions/sign-out-all', { method: 'POST' });
  assertState(signOutAllAnon, 401, 'Platform · signed out', 'sign-out-all without session');
  const signOutAllNoCsrf = await call(base, '/api/v1/ops/sessions/sign-out-all', {
    method: 'POST',
    session: platform,
  });
  assertState(signOutAllNoCsrf, 403, 'Platform · not permitted', 'sign-out-all without csrf');
  const signOutAll = await call(base, '/api/v1/ops/sessions/sign-out-all', {
    method: 'POST',
    session: platform,
    csrf: platform.csrf,
  });
  assertEqual(signOutAll.status, 204, 'sign-out-all status');
  const envAfterSignOutAll = await call(base, '/api/v1/ops/session', { session: platform });
  assertState(envAfterSignOutAll, 401, 'Platform · signed out', 'sign-out-all clears the env operator session');
  const operatorAfterSignOutAll = await call(base, '/api/v1/ops/session', { session: operatorNewSession });
  assertState(operatorAfterSignOutAll, 401, 'Platform · signed out', 'sign-out-all clears named operator sessions');
  const platformAfter = await platformSignIn(base);
  console.log('PASS platform operators · named sign-in · disable and reset revoke · sign-out-all');

  const inviteCode = 'ASH-2026';
  const settingsInvite = await call(base, '/api/v1/ops/settings', {
    method: 'PUT',
    session: platformAfter,
    csrf: platformAfter.csrf,
    body: { onboardingMode: 'invite', inviteCode, defaultPlan: 'pro', plans: ['standard', 'pro'] },
  });
  assertEqual(settingsInvite.status, 200, 'settings invite save status');
  assertEqual(settingsInvite.body.onboardingMode, 'invite', 'settings invite mode');
  assertEqual(settingsInvite.body.inviteCode, inviteCode, 'settings invite code');
  assertEqual(settingsInvite.body.defaultPlan, 'pro', 'settings default plan');
  assertEqual(settingsInvite.body.updatedBy, PLATFORM_LOGIN, 'settings saved by');
  const policyInvite = await call(base, '/api/v1/public/onboarding-policy');
  assertEqual(policyInvite.body.mode, 'invite', 'policy invite mode');
  assertEqual(policyInvite.body.inviteRequired, true, 'policy invite required');
  const inviteBody = {
    ...onboarding(),
    shopName: 'Adom Invite Water',
    shopCode: 'adom-invite',
    manifestName: 'Adom Invite',
    ownerLogin: 'owner@adominvite.gh',
  };
  const inviteWrong = await call(base, '/api/v1/public/onboarding', {
    method: 'POST',
    body: { ...inviteBody, inviteCode: 'WRONG-CODE' },
  });
  assertState(inviteWrong, 422, 'Shop · invite code invalid', 'onboarding wrong invite code');
  const inviteMissing = await call(base, '/api/v1/public/onboarding', {
    method: 'POST',
    body: inviteBody,
  });
  assertState(inviteMissing, 422, 'Shop · invite code invalid', 'onboarding missing invite code');
  const inviteAccepted = await call(base, '/api/v1/public/onboarding', {
    method: 'POST',
    body: await signupBody(base, call, { ...inviteBody, inviteCode }),
  });
  assertEqual(inviteAccepted.status, 201, 'invite onboarding status');
  const invitedTenant = await call(base, '/api/v1/ops/tenants/adom-invite', { session: platformAfter });
  assertEqual(invitedTenant.status, 200, 'invited tenant status');
  assertEqual(invitedTenant.body.plan, 'pro', 'invited tenant gets the default plan');

  const settingsClosed = await call(base, '/api/v1/ops/settings', {
    method: 'PUT',
    session: platformAfter,
    csrf: platformAfter.csrf,
    body: { onboardingMode: 'closed' },
  });
  assertEqual(settingsClosed.status, 200, 'settings closed status');
  const policyClosed = await call(base, '/api/v1/public/onboarding-policy');
  assertEqual(policyClosed.body.mode, 'closed', 'policy closed mode');
  assertEqual(policyClosed.body.inviteRequired, false, 'policy closed invite required');
  const closedRefused = await call(base, '/api/v1/public/onboarding', {
    method: 'POST',
    body: { ...inviteBody, shopCode: 'adom-closed', inviteCode },
  });
  assertState(closedRefused, 403, 'Shop · onboarding closed', 'onboarding closed');
  console.log('PASS onboarding policy · invite gate · default plan · closed refusal');

  const settingsMaintenance = await call(base, '/api/v1/ops/settings', {
    method: 'PUT',
    session: platformAfter,
    csrf: platformAfter.csrf,
    body: {
      maintenance: true,
      maintenanceNotice: 'Stock count · writes paused until 14:00',
      announcement: 'Month end close · Saturday',
    },
  });
  assertEqual(settingsMaintenance.status, 200, 'settings maintenance status');
  assertEqual(settingsMaintenance.body.maintenance, true, 'settings maintenance on');
  const noticeMaintenance = await call(base, '/api/v1/public/platform-notice');
  assertEqual(noticeMaintenance.status, 200, 'notice maintenance status');
  assertEqual(noticeMaintenance.body.maintenance, true, 'notice maintenance on');
  assertEqual(noticeMaintenance.body.maintenanceNotice, 'Stock count · writes paused until 14:00',
    'notice maintenance text');
  assertEqual(noticeMaintenance.body.announcement, 'Month end close · Saturday', 'notice announcement');
  const maintenanceWrite = await call(base, tenantRoute('/access/sessions'), {
    method: 'POST',
    body: { login: OWNER_LOGIN, password: OWNER_PASSWORD },
  });
  assertState(maintenanceWrite, 503, 'Platform · maintenance', 'shop write refused during maintenance');
  const maintenanceOnboard = await call(base, '/api/v1/public/onboarding', {
    method: 'POST',
    body: { ...onboarding(), shopCode: 'adom-maintenance' },
  });
  assertState(maintenanceOnboard, 503, 'Platform · maintenance', 'onboarding refused during maintenance');
  const maintenanceRead = await call(base, tenantRoute('/health'));
  assertEqual(maintenanceRead.status, 200, 'maintenance keeps reads open');
  const maintenanceOps = await call(base, '/api/v1/ops/settings', { session: platformAfter });
  assertEqual(maintenanceOps.status, 200, 'maintenance keeps platform ops open');
  const settingsResume = await call(base, '/api/v1/ops/settings', {
    method: 'PUT',
    session: platformAfter,
    csrf: platformAfter.csrf,
    body: { maintenance: false, maintenanceNotice: '' },
  });
  assertEqual(settingsResume.status, 200, 'settings resume status');
  assertEqual(settingsResume.body.maintenance, false, 'settings maintenance off');
  assertEqual(settingsResume.body.announcement, 'Month end close · Saturday',
    'maintenance off keeps the announcement');
  const noticeAnnouncement = await call(base, '/api/v1/public/platform-notice');
  assertEqual(noticeAnnouncement.body.maintenance, false, 'notice maintenance off');
  assertEqual(noticeAnnouncement.body.maintenanceNotice, '', 'notice maintenance text cleared');
  assertEqual(noticeAnnouncement.body.announcement, 'Month end close · Saturday',
    'notice announces while open');
  console.log('PASS maintenance refuses shop writes · reads and platform ops stay open · announcement shows');

  const settingsTls = await call(base, '/api/v1/ops/settings', {
    method: 'PUT',
    session: platformAfter,
    csrf: platformAfter.csrf,
    body: { tlsHost: 'chiga-settings.example.test', tlsExpiresOn: isoDay(utcDay(20)) },
  });
  assertEqual(settingsTls.status, 200, 'settings tls status');
  assertEqual(settingsTls.body.tlsHost, 'chiga-settings.example.test', 'settings tls host');
  const healthTls = await call(base, '/api/v1/ops/health', { session: platformAfter });
  assertEqual(healthTls.body.ssl.host, 'chiga-settings.example.test', 'settings tls host overrides env');
  assertEqual(healthTls.body.ssl.state, 'expiring', 'settings tls expiring state');
  assertEqual(healthTls.body.ssl.stateLabel, 'Expiring', 'settings tls expiring label');
  const settingsRestored = await call(base, '/api/v1/ops/settings', {
    method: 'PUT',
    session: platformAfter,
    csrf: platformAfter.csrf,
    body: {
      onboardingMode: 'open',
      inviteCode: '',
      defaultPlan: 'standard',
      plans: ['standard', 'pro'],
      tlsHost: '',
      tlsExpiresOn: '',
      announcement: '',
    },
  });
  assertEqual(settingsRestored.status, 200, 'settings restore status');
  assertEqual(settingsRestored.body.onboardingMode, 'open', 'settings restored mode');
  const policyRestored = await call(base, '/api/v1/public/onboarding-policy');
  assertEqual(policyRestored.body.mode, 'open', 'policy restored open');
  const healthRestored = await call(base, '/api/v1/ops/health', { session: platformAfter });
  assertEqual(healthRestored.body.ssl.host, TLS_HOST, 'health falls back to env tls host');
  assertEqual(healthRestored.body.ssl.state, 'valid', 'health ssl valid after restore');
  console.log('PASS monitoring certificate setting overrides env and hands back');

  // Abandoned setup attempts (CHIGA-D-142): a code request that never opens
  // a shop stays on the platform list with the address masked, a follow-up
  // goes out at most once a day, and opening the shop clears the attempt.
  const attemptEmail = 'abandoned@adomops.gh';
  const attemptShop = 'Adom Abandoned Water';
  const attemptRequest = await call(base, '/api/v1/public/onboarding/email', {
    method: 'POST',
    body: { email: attemptEmail, shopName: attemptShop },
  });
  assertEqual(attemptRequest.status, 200, 'attempt email request status');
  const attemptsAnon = await call(base, '/api/v1/ops/signup-attempts');
  assertState(attemptsAnon, 401, 'Platform · signed out', 'setup attempts anonymous');
  const attempts = await call(base, '/api/v1/ops/signup-attempts', { session: platformAfter });
  assertEqual(attempts.status, 200, 'setup attempts status');
  const attempt = (attempts.body.attempts ?? []).find((row) => row.maskedEmail === 'a***@adomops.gh');
  assert(attempt, 'abandoned setup attempt missing from the list');
  assertEqual(attempt.shopName, attemptShop, 'attempt shop name');
  assertEqual(attempt.codeSends, 1, 'attempt code sends');
  assertEqual(attempt.stateLabel, 'Waiting', 'attempt state');
  assertEqual(attempt.canFollowUp, true, 'attempt can be followed up');
  assertEqual(attempt.firstSeenAt, attempt.lastCodeAt, 'attempt first seen equals last code');
  assert(!attempts.text.includes(attemptEmail), 'attempt list must mask the email address');

  const followUpNoCsrf = await call(base, `/api/v1/ops/signup-attempts/${attempt.id}/follow-up`, {
    method: 'POST',
    session: platformAfter,
  });
  assertState(followUpNoCsrf, 403, 'Platform · not permitted', 'follow-up without csrf');
  const followUp = await call(base, `/api/v1/ops/signup-attempts/${attempt.id}/follow-up`, {
    method: 'POST',
    session: platformAfter,
    csrf: platformAfter.csrf,
  });
  assertEqual(followUp.status, 200, 'follow-up status');
  assertEqual(followUp.body.followUpCount, 1, 'follow-up count');
  assertEqual(followUp.body.canFollowUp, false, 'follow-up cooldown');
  const attemptSink = await call(base, '/api/v1/public/mail-sink');
  const followUpMail = (attemptSink.body.mails ?? []).find((mail) => mail.subject === 'Chiga · Finish setup');
  assert(followUpMail, 'follow-up mail missing from the dev sink');
  assertEqual(followUpMail.to, attemptEmail, 'follow-up recipient');
  assert(followUpMail.text.includes(attemptShop), 'follow-up text names the shop');
  assert(followUpMail.html.includes(attemptShop), 'follow-up html names the shop');
  assert(!followUpMail.html.includes('href='), 'follow-up html carries no link');
  assert(!followUpMail.html.includes('<script'), 'follow-up html carries no script');
  const followUpRepeat = await call(base, `/api/v1/ops/signup-attempts/${attempt.id}/follow-up`, {
    method: 'POST',
    session: platformAfter,
    csrf: platformAfter.csrf,
  });
  assertState(followUpRepeat, 409, 'Attempt · followed up', 'follow-up cooldown refusal');
  const followUpMissing = await call(base, '/api/v1/ops/signup-attempts/no-such-attempt/follow-up', {
    method: 'POST',
    session: platformAfter,
    csrf: platformAfter.csrf,
  });
  assertState(followUpMissing, 404, 'Attempt · not found', 'follow-up missing attempt');

  const attemptShopBody = await signupBody(base, call, {
    ...onboarding(),
    shopName: attemptShop,
    shopCode: 'adom-abandoned',
    manifestName: 'Adom Abandoned',
    ownerLogin: 'owner@adomabandoned.gh',
    ownerEmail: attemptEmail,
  });
  const attemptShopCreated = await call(base, '/api/v1/public/onboarding', {
    method: 'POST',
    body: attemptShopBody,
  });
  assertEqual(attemptShopCreated.status, 201, 'abandoned shop opens status');
  const attemptsAfter = await call(base, '/api/v1/ops/signup-attempts', { session: platformAfter });
  assertEqual(attemptsAfter.status, 200, 'setup attempts after status');
  assert(!(attemptsAfter.body.attempts ?? []).some((row) => row.maskedEmail === 'a***@adomops.gh'),
    'completed shop must clear its setup attempt');
  console.log('PASS setup attempts · masked list · one follow-up a day · cleared on shop open');

  const tenantHealth = await call(base, tenantRoute('/health'));
  assertEqual(tenantHealth.status, 200, 'tenant health status');
  assertEqual(tenantHealth.body.schema.applied, 29, 'tenant health schema applied');
  assertEqual(tenantHealth.body.schema.pending, 0, 'tenant health schema pending');
  assertEqual(tenantHealth.body.schema.latest, '0029 · ops request errors', 'tenant health latest');
  assertEqual(tenantHealth.body.storage.tables, 97, 'tenant health tables');
  assert(tenantHealth.body.storage.sqliteBytes > 0, 'tenant health sqlite bytes');
  console.log(`PASS tenant health · schema ${tenantHealth.body.schema.applied}/${tenantHealth.body.schema.pending}`
    + ` · ${tenantHealth.body.storage.tables} tables · SQLite ${Math.round(tenantHealth.body.storage.sqliteBytes / 1024)} KB`);

  // CHIGA-D-156 (BO-01/BO-02): operator roles, two-operator approvals and the
  // shop lifecycle — active → grace → restricted → suspended → active.
  const secondLogin = 'owner2@chiga.test';
  const secondPassword = 'Platform pass 2026';
  const secondPrehash = platformPrehash(secondLogin, secondPassword);
  const secondNoRole = await call(base, '/api/v1/ops/operators', {
    method: 'POST',
    session: platformAfter,
    csrf: platformAfter.csrf,
    body: { login: secondLogin, name: 'Owner Two', role: 'admin', prehash: secondPrehash },
  });
  assertState(secondNoRole, 422, 'Operator · role invalid', 'operator invalid role');
  const secondCreated = await call(base, '/api/v1/ops/operators', {
    method: 'POST',
    session: platformAfter,
    csrf: platformAfter.csrf,
    body: { login: secondLogin, name: 'Owner Two', role: 'owner', prehash: secondPrehash },
  });
  assertEqual(secondCreated.status, 201, 'second owner create status');
  assertEqual(secondCreated.body.role, 'owner', 'second owner role');
  const secondSignIn = await call(base, '/api/v1/ops/sessions', {
    method: 'POST',
    body: { login: secondLogin, prehash: secondPrehash },
  });
  assertEqual(secondSignIn.status, 200, 'second owner sign-in status');
  assertEqual(secondSignIn.body.role, 'owner', 'second owner sign-in role');
  const secondRaw = secondSignIn.setCookies.find((cookie) => cookie.startsWith(`${PLATFORM_COOKIE}=`));
  assert(secondRaw, 'second owner sign-in: missing platform cookie');
  const secondOwner = { cookieHeader: secondRaw.split(';')[0], csrf: secondSignIn.body.csrfToken };

  const billingLogin = 'billing@chiga.test';
  const billingPassword = 'Platform pass 2026';
  const billingPrehash = platformPrehash(billingLogin, billingPassword);
  const billingCreated = await call(base, '/api/v1/ops/operators', {
    method: 'POST',
    session: platformAfter,
    csrf: platformAfter.csrf,
    body: { login: billingLogin, name: 'Billing', role: 'billing', prehash: billingPrehash },
  });
  assertEqual(billingCreated.status, 201, 'billing operator create status');
  assertEqual(billingCreated.body.role, 'billing', 'billing operator role');
  const billingSignIn = await call(base, '/api/v1/ops/sessions', {
    method: 'POST',
    body: { login: billingLogin, prehash: billingPrehash },
  });
  assertEqual(billingSignIn.status, 200, 'billing sign-in status');
  assertEqual(billingSignIn.body.role, 'billing', 'billing sign-in role');
  const billingRaw = billingSignIn.setCookies.find((cookie) => cookie.startsWith(`${PLATFORM_COOKIE}=`));
  assert(billingRaw, 'billing sign-in: missing platform cookie');
  const billing = { cookieHeader: billingRaw.split(';')[0], csrf: billingSignIn.body.csrfToken };
  const billingSettings = await call(base, '/api/v1/ops/settings', {
    method: 'PUT',
    session: billing,
    csrf: billing.csrf,
    body: { announcement: 'nope' },
  });
  assertState(billingSettings, 403, 'Access · not permitted', 'billing cannot save settings');
  const billingBackup = await call(base, '/api/v1/ops/backup', { session: billing });
  assertState(billingBackup, 403, 'Access · not permitted', 'billing cannot read backup');
  const billingOperators = await call(base, '/api/v1/ops/operators', { session: billing });
  assertState(billingOperators, 403, 'Access · not permitted', 'billing cannot read operators');
  const billingAudit = await call(base, '/api/v1/ops/audit', { session: billing });
  assertState(billingAudit, 403, 'Access · not permitted', 'billing cannot read the platform audit');
  const billingTenants = await call(base, '/api/v1/ops/tenants', { session: billing });
  assertEqual(billingTenants.status, 200, 'billing reads the shop directory');
  console.log('PASS operator roles · billing reads the directory, refused settings, backup, operators and audit');

  const beforeLifecycle = await call(base, `/api/v1/ops/tenants/${SHOP_CODE}`, { session: platformAfter });
  assertEqual(beforeLifecycle.body.lifecycle, 'active', 'lifecycle starts active');
  assertEqual(beforeLifecycle.body.lifecycleLabel, 'Active', 'lifecycle label active');
  assert(beforeLifecycle.body.ownerName, 'registry carries the owner name');
  assert(beforeLifecycle.body.createdAt, 'registry carries the opened date');

  // Two operators: the env owner asks, the second owner approves, the env
  // owner applies. A login can never approve its own request.
  const approvalRequest = await call(base, '/api/v1/ops/approvals', {
    method: 'POST',
    session: platformAfter,
    csrf: platformAfter.csrf,
    body: { action: 'tenant.suspend', subject: SHOP_CODE, reason: 'Bill SB-0001 unpaid' },
  });
  assertEqual(approvalRequest.status, 201, 'approval request status');
  assertEqual(approvalRequest.body.approvalNo, 'AP-0001', 'approval number');
  assertEqual(approvalRequest.body.state, 'pending', 'approval pending');
  assertEqual(approvalRequest.body.requestedBy, PLATFORM_LOGIN, 'approval requested by');
  const selfApproval = await call(base, '/api/v1/ops/approvals/AP-0001/decide', {
    method: 'POST',
    session: platformAfter,
    csrf: platformAfter.csrf,
    body: { decision: 'approve' },
  });
  assertState(selfApproval, 422, 'Approval · self approval', 'self approval refused');
  const decideBySecond = await call(base, '/api/v1/ops/approvals/AP-0001/decide', {
    method: 'POST',
    session: secondOwner,
    csrf: secondOwner.csrf,
    body: { decision: 'approve' },
  });
  assertEqual(decideBySecond.status, 200, 'second owner approve status');
  assertEqual(decideBySecond.body.state, 'approved', 'approval approved');
  assertEqual(decideBySecond.body.decidedBy, secondLogin, 'approval decided by');
  console.log('PASS two-operator approval · self approval refused, second owner approves');

  // active → grace (billing) → restricted (billing)
  const grace = await call(base, `/api/v1/ops/tenants/${SHOP_CODE}/grace`, {
    method: 'POST',
    session: billing,
    csrf: billing.csrf,
    body: { invoiceNo: 'SB-0001', graceEndsOn: '2027-01-12' },
  });
  assertEqual(grace.status, 200, 'grace status');
  assertEqual(grace.body.lifecycle, 'grace', 'grace lifecycle');
  assertEqual(grace.body.lifecycleLabel, 'Grace period', 'grace label');
  assertEqual(grace.body.graceEndsOn, '2027-01-12', 'grace ends on');
  const restrict = await call(base, `/api/v1/ops/tenants/${SHOP_CODE}/restrict`, {
    method: 'POST',
    session: billing,
    csrf: billing.csrf,
    body: { reasonCode: 'invoice_overdue', invoiceNo: 'SB-0001' },
  });
  assertEqual(restrict.status, 200, 'restrict status');
  assertEqual(restrict.body.lifecycle, 'restricted', 'restricted lifecycle');
  assertEqual(restrict.body.lifecycleLabel, 'Restricted · read only', 'restricted label');

  // Restricted: writes refused, reads, export, the status strip and the
  // public passport stay open.
  const restrictedWrite = await call(base, tenantRoute('/meta/smoke.restricted'), {
    method: 'PUT',
    session: owner,
    csrf: owner.csrf,
    body: 'x',
  });
  assertState(restrictedWrite, 403, 'Shop · restricted', 'restricted write refused');
  const restrictedRead = await call(base, tenantRoute('/money/accounts'), { session: owner });
  assertEqual(restrictedRead.status, 200, 'restricted read stays open');
  const restrictedExport = await call(base, tenantRoute('/backup/export'), { session: owner });
  assertEqual(restrictedExport.status, 200, 'restricted export stays open');
  const restrictedStatus = await call(base, tenantRoute('/status'), { session: owner });
  assertEqual(restrictedStatus.status, 200, 'restricted status read');
  assertEqual(restrictedStatus.body.lifecycle, 'restricted', 'status lifecycle restricted');
  assertEqual(restrictedStatus.body.stateLabel, 'Restricted · read only', 'status label restricted');
  const restrictedPassport = await call(base, `/api/v1/public/tenants/${SHOP_CODE}/batches/B-0412-A/passport`);
  assertEqual(restrictedPassport.status, 200, 'public passport stays live while restricted');

  // Suspension: owner only, approved reference, writes refused, reads and
  // export open, the public passport stays live.
  const suspendNoApproval = await call(base, `/api/v1/ops/tenants/${SHOP_CODE}/suspend`, {
    method: 'POST',
    session: platformAfter,
    csrf: platformAfter.csrf,
    body: { reasonCode: 'invoice_overdue', invoiceNo: 'SB-0001' },
  });
  assertState(suspendNoApproval, 422, 'Approval · required', 'suspend needs an approval reference');
  const suspendByBilling = await call(base, `/api/v1/ops/tenants/${SHOP_CODE}/suspend`, {
    method: 'POST',
    session: billing,
    csrf: billing.csrf,
    body: { approvalNo: 'AP-0001', reasonCode: 'invoice_overdue' },
  });
  assertState(suspendByBilling, 403, 'Access · not permitted', 'billing cannot suspend');
  const suspend = await call(base, `/api/v1/ops/tenants/${SHOP_CODE}/suspend`, {
    method: 'POST',
    session: platformAfter,
    csrf: platformAfter.csrf,
    body: { approvalNo: 'AP-0001', reasonCode: 'invoice_overdue', invoiceNo: 'SB-0001', note: 'payment overdue' },
  });
  assertEqual(suspend.status, 200, 'suspend status');
  assertEqual(suspend.body.lifecycle, 'suspended', 'suspended lifecycle');
  assertEqual(suspend.body.suspended, true, 'suspended mirror');
  const suspendAgain = await call(base, `/api/v1/ops/tenants/${SHOP_CODE}/suspend`, {
    method: 'POST',
    session: platformAfter,
    csrf: platformAfter.csrf,
    body: { approvalNo: 'AP-0001', reasonCode: 'invoice_overdue' },
  });
  assertState(suspendAgain, 422, 'Shop state · already in state', 'suspend twice refused');
  const approvalUsed = await call(base, '/api/v1/ops/approvals', { session: platformAfter });
  const usedRow = (approvalUsed.body.approvals ?? []).find((row) => row.approvalNo === 'AP-0001');
  assertEqual(usedRow?.state, 'used', 'approval marked used');

  const suspendedWrite = await call(base, tenantRoute('/meta/smoke.suspended'), {
    method: 'PUT',
    session: owner,
    csrf: owner.csrf,
    body: 'x',
  });
  assertState(suspendedWrite, 403, 'Shop · suspended', 'suspended write refused');
  const suspendedRead = await call(base, tenantRoute('/money/accounts'), { session: owner });
  assertEqual(suspendedRead.status, 200, 'suspended read stays open');
  const suspendedExport = await call(base, tenantRoute('/backup/export'), { session: owner });
  assertEqual(suspendedExport.status, 200, 'suspended export stays open');
  const suspendedStatus = await call(base, tenantRoute('/status'), { session: owner });
  assertEqual(suspendedStatus.body.stateLabel, 'Suspended', 'status label suspended');
  const suspendedPassport = await call(base, `/api/v1/public/tenants/${SHOP_CODE}/batches/B-0412-A/passport`);
  assertEqual(suspendedPassport.status, 200, 'public passport stays live while suspended');
  assertEqual(suspendedPassport.body.batchCode, 'B-0412-A', 'passport batch while suspended');
  console.log('PASS shop state · restricted and suspended refuse writes · reads, export, status and passport stay');

  const shopTrail = await call(base, tenantRoute('/audit/trail'), { session: owner });
  assertEqual(shopTrail.status, 200, 'shop audit trail status');
  const stateRows = (shopTrail.body.rows ?? []).filter((row) => row.object === 'Platform admin' && row.action === 'Shop state');
  assert(stateRows.some((row) => row.reason === 'Grace period · bill SB-0001'), 'shop audit trail carries the grace move');
  assert(stateRows.some((row) => row.reason.startsWith('Suspended · invoice_overdue · bill SB-0001')),
    'shop audit trail carries the suspension');

  const resume = await call(base, `/api/v1/ops/tenants/${SHOP_CODE}/resume`, {
    method: 'POST',
    session: secondOwner,
    csrf: secondOwner.csrf,
    body: {},
  });
  assertEqual(resume.status, 200, 'resume status');
  assertEqual(resume.body.lifecycle, 'active', 'resumed lifecycle');
  const writeAgain = await call(base, tenantRoute('/meta/smoke.active'), {
    method: 'PUT',
    session: owner,
    csrf: owner.csrf,
    body: 'ok',
  });
  assertEqual(writeAgain.status, 200, 'resumed write accepted');

  // Cancel needs its own approval and a close date; a canceled shop can still
  // be reactivated before closeOn.
  const cancelRequest = await call(base, '/api/v1/ops/approvals', {
    method: 'POST',
    session: secondOwner,
    csrf: secondOwner.csrf,
    body: { action: 'tenant.cancel', subject: SHOP_CODE, reason: 'Owner asked to close' },
  });
  assertEqual(cancelRequest.status, 201, 'cancel approval request status');
  const cancelNo = cancelRequest.body.approvalNo;
  const cancelDecide = await call(base, `/api/v1/ops/approvals/${cancelNo}/decide`, {
    method: 'POST',
    session: platformAfter,
    csrf: platformAfter.csrf,
    body: { decision: 'approve' },
  });
  assertEqual(cancelDecide.status, 200, 'cancel approval decided');
  const cancel = await call(base, `/api/v1/ops/tenants/${SHOP_CODE}/cancel`, {
    method: 'POST',
    session: platformAfter,
    csrf: platformAfter.csrf,
    body: { approvalNo: cancelNo, reasonCode: 'owner_request', closeOn: '2027-01-24' },
  });
  assertEqual(cancel.status, 200, 'cancel status');
  assertEqual(cancel.body.lifecycle, 'canceled', 'canceled lifecycle');
  assertEqual(cancel.body.closeOn, '2027-01-24', 'close date');
  const reactivate = await call(base, `/api/v1/ops/tenants/${SHOP_CODE}/resume`, {
    method: 'POST',
    session: platformAfter,
    csrf: platformAfter.csrf,
    body: {},
  });
  assertEqual(reactivate.body.lifecycle, 'active', 'canceled reactivated');
  console.log('PASS shop state walk · active → grace → restricted → suspended → active, cancel → reactivate');

  const platformAudit = await call(base, '/api/v1/ops/audit?limit=200', { session: platformAfter });
  assertEqual(platformAudit.status, 200, 'platform audit status');
  const auditRows = platformAudit.body.rows ?? [];
  assert(auditRows.some((row) => row.action === 'operator.create' && row.actor === PLATFORM_LOGIN && row.role === 'owner'),
    'platform audit carries the operator create with actor and role');
  assert(auditRows.some((row) => row.action === 'tenant.suspend' && row.subject === SHOP_CODE && row.role === 'owner'),
    'platform audit carries the suspension');
  const shopAudit = await call(base, `/api/v1/ops/audit?subject=${encodeURIComponent(SHOP_CODE)}`, { session: platformAfter });
  assertEqual(shopAudit.status, 200, 'platform audit by subject status');
  assert((shopAudit.body.rows ?? []).every((row) => row.subject === SHOP_CODE), 'platform audit subject filter');
  console.log('PASS platform audit ledger · operator create and shop state moves recorded');

  console.log('OPS SMOKE PASS — cron heartbeat, queue reminder sweep, idempotence, no ledger writes, watchdog');
  return 0;
}

let exitCode = 0;
try {
  exitCode = await main();
} catch (error) {
  console.error(String(error?.stack ?? error));
  if (logs.length > 0) {
    console.error('--- wrangler logs ---');
    console.error(logs.join('').slice(-4000));
  }
} finally {
  await stopWorker();
}
process.exit(exitCode);
