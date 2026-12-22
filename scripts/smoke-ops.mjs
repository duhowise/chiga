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
import { stopWranglerTree } from './wrangler-worker.mjs';
import { mkdtemp, rm } from 'node:fs/promises';
import { tmpdir } from 'node:os';
import net from 'node:net';
import path from 'node:path';
import { fileURLToPath } from 'node:url';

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
    const server = net.createServer();
    server.once('error', reject);
    server.listen(0, '127.0.0.1', () => {
      const { port } = server.address();
      server.close(() => resolve(port));
    });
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
    body: onboarding(),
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
  const mailSink = await call(base, '/api/v1/public/mail-sink');
  assertEqual(mailSink.status, 200, 'mail sink status');
  assert((mailSink.body.mails ?? []).some((mail) => mail.to === OWNER_LOGIN
    && mail.subject === 'Chiga · Test email'), 'mail test must reach the dev sink');
  console.log('PASS platform mail settings · key write-only · test email');

  const tenantHealth = await call(base, tenantRoute('/health'));
  assertEqual(tenantHealth.status, 200, 'tenant health status');
  assertEqual(tenantHealth.body.schema.applied, 29, 'tenant health schema applied');
  assertEqual(tenantHealth.body.schema.pending, 0, 'tenant health schema pending');
  assertEqual(tenantHealth.body.schema.latest, '0029 · ops request errors', 'tenant health latest');
  assertEqual(tenantHealth.body.storage.tables, 97, 'tenant health tables');
  assert(tenantHealth.body.storage.sqliteBytes > 0, 'tenant health sqlite bytes');
  console.log(`PASS tenant health · schema ${tenantHealth.body.schema.applied}/${tenantHealth.body.schema.pending}`
    + ` · ${tenantHealth.body.storage.tables} tables · SQLite ${Math.round(tenantHealth.body.storage.sqliteBytes / 1024)} KB`);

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
