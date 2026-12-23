#!/usr/bin/env node
// W5-01/W5-02 runtime smoke: rider handset contract, account link, offline stop
// capture (cash, MoMo, skip, pending credit), duplicate replay, refusals,
// sync queue with client-version pause, conflict suggestions, device revoke,
// wipe acknowledgement and tenant health through a fresh local workerd.
//
// Usage:
//   node scripts/smoke-rider.mjs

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
const SHOP_CODE = 'adom-rider';
const OWNER_LOGIN = 'owner@adomrider.gh';
const OWNER_PASSWORD = 'Str0ng!Pass2026';
const SUPERVISOR_LOGIN = 'supervisor@chiga.local';
const SUPERVISOR_PASSWORD = 'supervisor-pass-1';
const QA_LOGIN = 'qa@chiga.local';
const QA_PASSWORD = 'qa-pass-1';
const RIDER_LOGIN = 'musah@chiga.local';
const RIDER_PASSWORD = 'rider-pass-1';

const FRAME_STOPS = [
  ['C-001', 'Maame Serwaa Provisions', 25, 20000],
  ['C-002', 'Golden Spoon Chop Bar', 30, 15000],
  ['C-003', 'Kiosk Ama', 20, 0],
  ['C-004', 'Market Stall 14', 24, 0],
  ['C-005', 'Nii Armah Provisions', 12, 0],
  ['C-006', 'Sister Efua', 10, 0],
  ['C-007', 'Tema Station Kiosk', 30, 20000],
  ['C-008', 'Alhaji Fuseini', 25, 0],
  ['C-009', 'Mama Adjei', 20, 0],
  ['C-010', 'Official Town Shop', 40, 0],
  ['C-011', 'Zongo Junction Store', 36, 0],
  ['C-012', 'Community 22 Kiosk', 28, 0],
];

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

function configurationRoute(suffix = '') {
  return tenantRoute(`/configuration${suffix}`);
}

function productionRoute(suffix = '') {
  return tenantRoute(`/production${suffix}`);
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

function customerBody(code, name, limit) {
  return {
    code,
    name,
    area: 'Ashaiman',
    phone: '024 400 0001',
    type: 'retailer',
    tier: 'retail',
    creditLimitMinor: limit,
    creditDays: 7,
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
    sampleRef: 'LAB-2026-1201-01',
    sampleTakenAt: '2026-12-01T12:05:00Z',
    qcSpecCode: 'SACHET-01',
    checks: specTests().map((test) => ({
      code: test.code,
      block: test.block,
      outcome: 'pass',
      result: 'measured',
    })),
  };
}

async function main() {
  const port = await freePort();
  persistDir = await mkdtemp(path.join(tmpdir(), 'chiga-rider-smoke-'));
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

  const anonymousToday = await call(base, dispatchRoute('/rider/today'));
  assertState(anonymousToday, 401, 'Session · signed out', 'anonymous rider today');
  const anonymousStop = await call(base, dispatchRoute('/rider/stops/T-1201-A%3A1'), {
    method: 'POST',
    body: { clientEventId: 'evt-anon', kind: 'sale', paymentMode: 'cash', bags: 1 },
  });
  assertState(anonymousStop, 401, 'Session · signed out', 'anonymous stop capture');

  const ownerSignIn = await call(base, tenantRoute('/access/sessions'), {
    method: 'POST',
    body: { login: OWNER_LOGIN, password: OWNER_PASSWORD },
  });
  assertEqual(ownerSignIn.status, 200, 'owner sign-in status');
  const owner = toSession(ownerSignIn, 'owner sign-in');
  assert(owner.body.permissions.includes('Dispatch.Riders.Write'), 'owner riders write');
  assert(!owner.body.permissions.includes('Rider.Today.Read'), 'owner has no rider today read');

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
  const price = await call(base, configurationRoute('/price-lists'), {
    method: 'POST',
    session: owner,
    csrf: owner.csrf,
    body: {
      sku: 'SACHET-BAG',
      customerTier: 'retail',
      scope: 'Ashaiman association',
      priceMinor: 1200,
      currency: 'GHS',
      effectiveFrom: '2026-12-01',
      effectiveTo: '2026-12-16',
    },
  });
  assertEqual(price.status, 201, 'price status');

  for (const [code, name, , limit] of FRAME_STOPS) {
    const made = await call(base, dispatchRoute('/customers'), {
      method: 'POST',
      session: owner,
      csrf: owner.csrf,
      body: customerBody(code, name, limit),
    });
    assertEqual(made.status, 201, `create customer ${code} status`);
  }
  const vehicle = await call(base, dispatchRoute('/vehicles'), {
    method: 'POST',
    session: owner,
    csrf: owner.csrf,
    body: { plate: 'GT-4521-24', type: 'Kia truck', capacityBags: 1000 },
  });
  assertEqual(vehicle.status, 201, 'create vehicle status');
  const riderRecord = await call(base, dispatchRoute('/riders'), {
    method: 'POST',
    session: owner,
    csrf: owner.csrf,
    body: { code: 'R-001', name: 'Musah Ibrahim', phone: '024 400 0002' },
  });
  assertEqual(riderRecord.status, 201, 'create rider status');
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
      stops: FRAME_STOPS.map(([code, , bags]) => ({ customerCode: code, defaultBags: bags })),
    },
  });
  assertEqual(route.status, 201, 'create route status');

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

  const supervisor = await createRoleUser('Yaw Mensah', SUPERVISOR_LOGIN, SUPERVISOR_PASSWORD, 'supervisor');
  const qa = await createRoleUser('Auntie Akos', QA_LOGIN, QA_PASSWORD, 'qa');
  const rider = await createRoleUser('Musah Ibrahim', RIDER_LOGIN, RIDER_PASSWORD, 'rider');
  assert(rider.body.permissions.includes('Rider.Today.Read'), 'rider today read');
  assert(rider.body.permissions.includes('Rider.Stops.Write'), 'rider stops write');
  assert(!rider.body.permissions.includes('Dispatch.LoadOut.Read'), 'rider has no load-out read');

  const unlinkedToday = await call(base, dispatchRoute('/rider/today?date=2026-12-01'), { session: rider });
  assertState(unlinkedToday, 422, 'Rider · not linked', 'unlinked rider today');
  const ownerToday = await call(base, dispatchRoute('/rider/today?date=2026-12-01'), { session: owner });
  assertState(ownerToday, 403, 'Access · not permitted', 'owner rider today');

  const linked = await call(base, dispatchRoute('/riders/R-001/account'), {
    method: 'PUT',
    session: owner,
    csrf: owner.csrf,
    body: { accountLogin: RIDER_LOGIN },
  });
  assertEqual(linked.status, 200, 'link rider account status');
  assertEqual(linked.body.accountLogin, RIDER_LOGIN, 'linked rider login');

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
  assertEqual(qcSpec.status, 201, 'qc spec status');

  const opening = await call(base, stockRoute('/counts'), {
    method: 'POST',
    session: supervisor,
    csrf: supervisor.csrf,
    body: {
      docNo: 'SC-0001',
      businessDate: '2026-12-01',
      countedBy: 'Yaw Mensah',
      location: 'depot',
      lines: [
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
      ],
    },
  });
  assertEqual(opening.status, 201, 'opening count status');
  const run = await call(base, productionRoute('/runs'), {
    method: 'POST',
    session: supervisor,
    csrf: supervisor.csrf,
    body: {
      runNo: 'R-0411',
      batchCode: 'B-0412-A',
      businessDate: '2026-12-01',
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
  assertEqual(run.status, 201, 'run status');
  const issue = await call(base, productionRoute('/runs/R-0411/issues'), {
    method: 'POST',
    session: supervisor,
    csrf: supervisor.csrf,
    body: {
      docNo: 'MI-R-0411',
      fromLocation: 'depot',
      toLocation: 'production:M-01',
      businessDate: '2026-12-01',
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
        {
          material: 'Salt',
          lot: 'SALT-2026-11',
          unit: 'kg',
          issuedQuantity: 30,
          consumedQuantity: 30,
          returnedQuantity: 0,
          unitCostMinor: 50,
        },
      ],
    },
  });
  assertEqual(issue.status, 201, 'issue status');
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
    assertEqual(moved.status, 200, `R-0411 ${stage} status`);
  }
  const released = await call(base, productionRoute('/runs/R-0411/release'), {
    method: 'POST',
    session: qa,
    csrf: qa.csrf,
    body: releaseBody(),
  });
  assertEqual(released.status, 201, 'release status');

  const createdLoadOut = await call(base, dispatchRoute('/load-outs'), {
    method: 'POST',
    session: supervisor,
    csrf: supervisor.csrf,
    body: {
      tripNo: 'T-1201-A',
      businessDate: '2026-12-01',
      routeName: 'ASH-01 Ashaiman',
      stops: [{ customerCode: 'C-007', creditBags: 12 }],
    },
  });
  assertEqual(createdLoadOut.status, 201, 'load-out create status');
  assertEqual(createdLoadOut.body.status, 'ready', 'load-out ready state');
  assertEqual(createdLoadOut.body.stops.length, 12, 'load-out stops');
  assertEqual(createdLoadOut.body.stops[6].customerCode, 'C-007', 'Tema stop code');
  assertEqual(createdLoadOut.body.stops[6].creditLimitMinor, 20000, 'Tema credit limit');
  assertEqual(createdLoadOut.body.stops[6].stillAvailableMinor, 5600, 'Tema credit available');
  const confirmedLoadOut = await call(base, dispatchRoute('/load-outs/T-1201-A/confirm'), {
    method: 'POST',
    session: supervisor,
    csrf: supervisor.csrf,
  });
  assertEqual(confirmedLoadOut.status, 200, 'load-out confirm status');
  assertEqual(confirmedLoadOut.body.status, 'loaded', 'load-out loaded state');

  const todayResponse = await call(base, dispatchRoute('/rider/today?date=2026-12-01'), { session: rider });
  assertEqual(todayResponse.status, 200, 'rider today status');
  const today = todayResponse.body;
  assertEqual(today.businessDate, '2026-12-01', 'today date');
  assertEqual(today.dateLabel, '1 December 2026', 'today date label');
  assertEqual(today.shopName, 'Adom Nsuo Pure Water', 'today shop');
  assertEqual(today.riderCode, 'R-001', 'today rider code');
  assertEqual(today.riderName, 'Musah Ibrahim', 'today rider name');
  assertEqual(today.vehiclePlate, 'GT-4521-24', 'today vehicle');
  assertEqual(today.tripNo, 'T-1201-A', 'today trip');
  assertEqual(today.routeCode, 'ASH-01', 'today route code');
  assertEqual(today.headerLabel, 'ASH-01 · T-1201-A', 'today header');
  assertEqual(today.tripStatus, 'open', 'today trip status');
  assert(today.tripOpen, 'today trip open');
  assertEqual(today.stopCount, 12, 'today stop count');
  assertEqual(today.recordedCount, 0, 'today recorded count');
  assertEqual(today.skippedCount, 0, 'today skipped count');
  assertEqual(today.pendingCount, 0, 'today pending count');
  assertEqual(today.progressLabel, '0 of 12 stops recorded', 'today progress');
  assertEqual(today.skipReasons.length, 3, 'today skip reason count');
  assertEqual(today.skipReasons[0], 'Shop closed', 'skip reason 1');
  assertEqual(today.skipReasons[1], 'Owner absent', 'skip reason 2');
  assertEqual(today.skipReasons[2], 'Refused delivery', 'skip reason 3');
  assertEqual(today.money.cashMinor, 0, 'today cash minor');
  assertEqual(today.money.cashLabel, 'GH¢0.00', 'today cash label');
  assertEqual(today.money.momoMinor, 0, 'today momo minor');
  assertEqual(today.money.creditMinor, 0, 'today credit minor');
  const temaStart = today.stops.find((stop) => stop.sequence === 7);
  assert(temaStart, 'Tema stop present');
  assertEqual(temaStart.customerCode, 'C-007', 'Tema customer code');
  assertEqual(temaStart.customerName, 'Tema Station Kiosk', 'Tema customer name');
  assertEqual(temaStart.plannedBags, 30, 'Tema planned bags');
  assertEqual(temaStart.unitPriceMinor, 1200, 'Tema unit price');
  assertEqual(temaStart.unitPriceLabel, 'GH¢12.00', 'Tema unit price label');
  assertEqual(temaStart.creditLimitMinor, 20000, 'Tema credit limit');
  assertEqual(temaStart.creditLimitLabel, 'GH¢200.00', 'Tema credit limit label');
  assertEqual(temaStart.creditAvailableMinor, 5600, 'Tema credit available');
  assertEqual(temaStart.creditAvailableLabel, 'GH¢56.00', 'Tema credit available label');
  assertEqual(temaStart.status, 'to_record', 'Tema initial status');
  assertEqual(temaStart.statusLabel, 'To record', 'Tema initial status label');
  const invalidDate = await call(base, dispatchRoute('/rider/today?date=2026-13-01'), { session: rider });
  assertState(invalidDate, 422, 'Rider · date invalid', 'invalid rider date');
  const noTrip = await call(base, dispatchRoute('/rider/today?date=2026-12-02'), { session: rider });
  assertState(noTrip, 404, 'Rider · no trip', 'date without trip');
  console.log('PASS rider today, account link, permissions and date refusals');

  const noCsrf = await call(base, dispatchRoute('/rider/stops/T-1201-A%3A7'), {
    method: 'POST',
    session: rider,
    body: { clientEventId: 'evt-no-csrf', kind: 'skip', reason: 'Shop closed' },
  });
  assertState(noCsrf, 403, 'Access · not permitted', 'stop capture without CSRF');
  const malformed = await call(base, dispatchRoute('/rider/stops/T-1201-A%3A7'), {
    method: 'POST',
    session: rider,
    csrf: rider.csrf,
    body: '{',
  });
  assertState(malformed, 400, 'Stop · unreadable', 'malformed stop capture');
  const emptyEvent = await call(base, dispatchRoute('/rider/stops/T-1201-A%3A5'), {
    method: 'POST',
    session: rider,
    csrf: rider.csrf,
    body: {},
  });
  assertState(emptyEvent, 422, 'Stop · event required', 'stop without event');
  const badKind = await call(base, dispatchRoute('/rider/stops/T-1201-A%3A5'), {
    method: 'POST',
    session: rider,
    csrf: rider.csrf,
    body: { clientEventId: 'evt-bad-kind', kind: 'bogus', deviceId: 'dev-01' },
  });
  assertState(badKind, 422, 'Stop · kind invalid', 'stop with bad kind');
  const badMode = await call(base, dispatchRoute('/rider/stops/T-1201-A%3A5'), {
    method: 'POST',
    session: rider,
    csrf: rider.csrf,
    body: { clientEventId: 'evt-bad-mode', kind: 'sale', paymentMode: 'cheque', bags: 1 },
  });
  assertState(badMode, 422, 'Stop · mode invalid', 'stop with bad mode');
  const badBags = await call(base, dispatchRoute('/rider/stops/T-1201-A%3A5'), {
    method: 'POST',
    session: rider,
    csrf: rider.csrf,
    body: { clientEventId: 'evt-bad-bags', kind: 'sale', paymentMode: 'cash', bags: 0 },
  });
  assertState(badBags, 422, 'Stop · bags invalid', 'stop with zero bags');
  const badReason = await call(base, dispatchRoute('/rider/stops/T-1201-A%3A5'), {
    method: 'POST',
    session: rider,
    csrf: rider.csrf,
    body: { clientEventId: 'evt-bad-reason', kind: 'skip', reason: 'Gone fishing' },
  });
  assertState(badReason, 422, 'Stop · reason invalid', 'stop with bad skip reason');
  const longNote = await call(base, dispatchRoute('/rider/stops/T-1201-A%3A5'), {
    method: 'POST',
    session: rider,
    csrf: rider.csrf,
    body: {
      clientEventId: 'evt-long-note',
      kind: 'sale',
      paymentMode: 'cash',
      bags: 1,
      note: 'x'.repeat(501),
    },
  });
  assertState(longNote, 422, 'Stop · note too long', 'stop note too long');
  const missingStop = await call(base, dispatchRoute('/rider/stops/T-1201-A%3A99'), {
    method: 'POST',
    session: rider,
    csrf: rider.csrf,
    body: { clientEventId: 'evt-missing-stop', kind: 'skip', reason: 'Shop closed' },
  });
  assertState(missingStop, 404, 'Stop · not found', 'missing stop');
  const missingTrip = await call(base, dispatchRoute('/rider/stops/T-NOPE%3A1'), {
    method: 'POST',
    session: rider,
    csrf: rider.csrf,
    body: { clientEventId: 'evt-missing-trip', kind: 'skip', reason: 'Shop closed' },
  });
  assertState(missingTrip, 404, 'Stop · not found', 'missing trip stop');
  console.log('PASS stop capture auth, CSRF, malformed and validation refusals');

  const credit = await call(base, dispatchRoute('/rider/stops/T-1201-A%3A7'), {
    method: 'POST',
    session: rider,
    csrf: rider.csrf,
    body: {
      clientEventId: 'evt-credit-1',
      deviceId: 'dev-01',
      localSeq: 1,
      occurredAt: '2026-12-01T12:20:00Z',
      kind: 'sale',
      paymentMode: 'credit',
      bags: 12,
      reason: null,
      note: null,
    },
  });
  assertEqual(credit.status, 201, 'credit pending status');
  assertEqual(credit.body.accepted, false, 'credit pending accepted');
  assertEqual(credit.body.duplicate, false, 'credit pending duplicate');
  assertEqual(credit.body.pending, true, 'credit pending flag');
  assertEqual(credit.body.resultCode, 'credit_approval_pending', 'credit pending result code');
  assertEqual(credit.body.resultLabel, 'Pending approval', 'credit pending result label');
  assertEqual(credit.body.clientEventId, 'evt-credit-1', 'credit pending event id');
  assertEqual(credit.body.stopId, 'T-1201-A:7', 'credit pending stop id');
  assertEqual(credit.body.customerCode, 'C-007', 'credit pending customer');
  assertEqual(credit.body.status, 'pending_approval', 'credit pending stored status');
  assertEqual(credit.body.bags, 12, 'credit pending bags');
  assertEqual(credit.body.amountMinor, 14400, 'credit pending amount');
  assertEqual(credit.body.amountLabel, 'GH¢144.00', 'credit pending amount label');
  assertEqual(credit.body.pendingRequestNo, 'CR-0001', 'credit pending request');
  assertEqual(credit.body.message, 'Stop stays open · not counted as served', 'credit pending message');
  assertEqual(credit.body.today.recordedCount, 0, 'credit pending today recorded');
  assertEqual(credit.body.today.pendingCount, 1, 'credit pending today pending');
  assertEqual(credit.body.today.money.creditMinor, 0, 'credit pending today credit');
  const temaPending = credit.body.today.stops.find((stop) => stop.sequence === 7);
  assertEqual(temaPending.status, 'pending_approval', 'Tema pending status');
  assertEqual(temaPending.statusLabel, 'Pending approval', 'Tema pending label');
  assertEqual(temaPending.pendingBags, 12, 'Tema pending bags');
  assertEqual(temaPending.pendingValueMinor, 14400, 'Tema pending value');
  assertEqual(temaPending.pendingLabel, '12 bags · GH¢144.00 credit · stop 7', 'Tema pending line');
  assertEqual(temaPending.pendingRequestNo, 'CR-0001', 'Tema pending request no');
  assertEqual(temaPending.countedAsServed, false, 'Tema pending not served');

  const creditDuplicate = await call(base, dispatchRoute('/rider/stops/T-1201-A%3A7'), {
    method: 'POST',
    session: rider,
    csrf: rider.csrf,
    body: {
      clientEventId: 'evt-credit-1',
      deviceId: 'dev-01',
      localSeq: 1,
      occurredAt: '2026-12-01T12:20:00Z',
      kind: 'sale',
      paymentMode: 'credit',
      bags: 12,
    },
  });
  assertEqual(creditDuplicate.status, 201, 'duplicate capture status');
  assertEqual(creditDuplicate.body.duplicate, true, 'duplicate capture duplicate');
  assertEqual(creditDuplicate.body.pending, true, 'duplicate capture pending');
  assertEqual(creditDuplicate.body.pendingRequestNo, 'CR-0001', 'duplicate reuses request');
  assertEqual(creditDuplicate.body.today.pendingCount, 1, 'duplicate leaves pending count');
  const creditSameStop = await call(base, dispatchRoute('/rider/stops/T-1201-A%3A7'), {
    method: 'POST',
    session: rider,
    csrf: rider.csrf,
    body: {
      clientEventId: 'evt-credit-2',
      deviceId: 'dev-01',
      localSeq: 2,
      kind: 'sale',
      paymentMode: 'credit',
      bags: 1,
    },
  });
  assertState(creditSameStop, 409, 'Stop · already recorded', 'second event for stop');
  console.log('PASS offline credit pending, duplicate replay and stop lock');

  const cash = await call(base, dispatchRoute('/rider/stops/T-1201-A%3A6'), {
    method: 'POST',
    session: rider,
    csrf: rider.csrf,
    body: {
      clientEventId: 'evt-cash-2',
      deviceId: 'dev-01',
      localSeq: 3,
      occurredAt: '2026-12-01T12:24:00Z',
      kind: 'sale',
      paymentMode: 'cash',
      bags: 10,
    },
  });
  assertEqual(cash.status, 201, 'cash capture status');
  assertEqual(cash.body.accepted, true, 'cash accepted');
  assertEqual(cash.body.pending, false, 'cash not pending');
  assertEqual(cash.body.resultCode, 'recorded', 'cash result code');
  assertEqual(cash.body.resultLabel, 'Recorded', 'cash result label');
  assertEqual(cash.body.amountMinor, 12000, 'cash amount');
  assertEqual(cash.body.amountLabel, 'GH¢120.00', 'cash amount label');
  assertEqual(cash.body.message, null, 'cash message');
  assertEqual(cash.body.today.recordedCount, 1, 'cash today recorded');
  assertEqual(cash.body.today.progressLabel, '1 of 12 stops recorded', 'cash today progress');
  assertEqual(cash.body.today.money.cashMinor, 12000, 'cash today cash');
  const sister = cash.body.today.stops.find((stop) => stop.sequence === 6);
  assertEqual(sister.status, 'recorded', 'Sister recorded status');
  assertEqual(sister.recordedBags, 10, 'Sister recorded bags');
  assertEqual(sister.paymentMode, 'cash', 'Sister payment mode');
  assertEqual(sister.recordedLabel, '10 bags · GH¢120.00 cash · stop 6', 'Sister recorded line');
  assertEqual(sister.countedAsServed, true, 'Sister counted served');

  const momo = await call(base, dispatchRoute('/rider/stops/T-1201-A%3A3'), {
    method: 'POST',
    session: rider,
    csrf: rider.csrf,
    body: {
      clientEventId: 'evt-momo-3',
      deviceId: 'dev-01',
      localSeq: 4,
      kind: 'sale',
      paymentMode: 'momo',
      bags: 2,
    },
  });
  assertEqual(momo.status, 201, 'momo capture status');
  assertEqual(momo.body.resultCode, 'recorded', 'momo result code');
  assertEqual(momo.body.amountMinor, 2400, 'momo amount');
  assertEqual(momo.body.today.money.momoMinor, 2400, 'momo today momo');
  const kiosk = momo.body.today.stops.find((stop) => stop.sequence === 3);
  assertEqual(kiosk.recordedLabel, '2 bags · GH¢24.00 MoMo · stop 3', 'Kiosk recorded line');

  const skip = await call(base, dispatchRoute('/rider/stops/T-1201-A%3A4'), {
    method: 'POST',
    session: rider,
    csrf: rider.csrf,
    body: {
      clientEventId: 'evt-skip-4',
      deviceId: 'dev-01',
      localSeq: 5,
      kind: 'skip',
      reason: 'Shop closed',
    },
  });
  assertEqual(skip.status, 201, 'skip capture status');
  assertEqual(skip.body.accepted, true, 'skip accepted');
  assertEqual(skip.body.pending, false, 'skip not pending');
  assertEqual(skip.body.resultCode, 'skipped', 'skip result code');
  assertEqual(skip.body.resultLabel, 'Skipped · no document', 'skip result label');
  assertEqual(skip.body.bags, 0, 'skip bags');
  assertEqual(skip.body.amountMinor, 0, 'skip amount');
  assertEqual(skip.body.reason, 'Shop closed', 'skip reason');
  assertEqual(skip.body.today.recordedCount, 2, 'skip today recorded');
  assertEqual(skip.body.today.skippedCount, 1, 'skip today skipped');
  assertEqual(skip.body.today.pendingCount, 1, 'skip today pending');
  assertEqual(skip.body.today.progressLabel, '2 of 12 stops recorded', 'skip today progress');
  assertEqual(skip.body.today.money.cashMinor, 12000, 'skip today cash');
  assertEqual(skip.body.today.money.momoMinor, 2400, 'skip today momo');
  assertEqual(skip.body.today.money.creditMinor, 0, 'skip today credit');
  const stall = skip.body.today.stops.find((stop) => stop.sequence === 4);
  assertEqual(stall.status, 'skipped', 'stall skipped status');
  assertEqual(stall.statusLabel, 'Skipped · no document', 'stall skipped label');
  assertEqual(stall.reason, 'Shop closed', 'stall skip reason');
  assertEqual(stall.countedAsServed, false, 'stall not served');

  const after = await call(base, dispatchRoute('/rider/today'), { session: rider });
  assertEqual(after.status, 200, 'rider today after capture status');
  assertEqual(after.body.businessDate, '2026-12-01', 'rider today defaults to latest date');
  assertEqual(after.body.recordedCount, 2, 'rider today after recorded');
  assertEqual(after.body.skippedCount, 1, 'rider today after skipped');
  assertEqual(after.body.pendingCount, 1, 'rider today after pending');
  assertEqual(after.body.stopCount, 12, 'rider today after stop count');
  assertEqual(after.body.money.cashLabel, 'GH¢120.00', 'rider today after cash label');
  assertEqual(after.body.money.momoLabel, 'GH¢24.00', 'rider today after momo label');
  console.log('PASS cash, MoMo, skip capture and refreshed today totals');

  // ---- W5-02: sync queue, client version, conflicts, devices and wipe.
  const anonymousSync = await call(base, dispatchRoute('/rider/sync'), {
    method: 'POST',
    body: { clientVersion: '1.4.0', deviceId: 'dev-01', events: [] },
  });
  assertState(anonymousSync, 401, 'Session · signed out', 'anonymous sync');
  const noCsrfSync = await call(base, dispatchRoute('/rider/sync'), {
    method: 'POST',
    session: rider,
    body: { clientVersion: '1.4.0', deviceId: 'dev-01', events: [] },
  });
  assertState(noCsrfSync, 403, 'Access · not permitted', 'sync without CSRF');
  const ownerSync = await call(base, dispatchRoute('/rider/sync'), {
    method: 'POST',
    session: owner,
    csrf: owner.csrf,
    body: { clientVersion: '1.4.0', deviceId: 'dev-01', events: [] },
  });
  assertState(ownerSync, 403, 'Access · not permitted', 'owner sync');
  const malformedSync = await call(base, dispatchRoute('/rider/sync'), {
    method: 'POST',
    session: rider,
    csrf: rider.csrf,
    body: '{',
  });
  assertState(malformedSync, 400, 'Sync · unreadable', 'malformed sync');

  const staleVersion = await call(base, dispatchRoute('/rider/sync'), {
    method: 'POST',
    session: rider,
    csrf: rider.csrf,
    body: {
      clientVersion: '0.9.0',
      deviceId: 'dev-01',
      deviceLabel: 'Musah handset',
      platform: 'web',
      appVersion: '0.9.0',
      events: [{
        stopId: 'T-1201-A:2',
        clientEventId: 'evt-sync-2',
        localSeq: 6,
        occurredAt: '2026-12-01T12:30:00Z',
        kind: 'sale',
        paymentMode: 'cash',
        bags: 8,
      }],
    },
  });
  assertEqual(staleVersion.status, 200, 'stale version status');
  assertEqual(staleVersion.body.clientVersionSupported, false, 'stale version supported');
  assertEqual(staleVersion.body.paused, true, 'stale version paused');
  assertEqual(staleVersion.body.pauseReason, 'version', 'stale version reason');
  assertEqual(staleVersion.body.queueKept, true, 'stale version queue kept');
  assertEqual(staleVersion.body.message, 'Update · required', 'stale version message');
  assertEqual(staleVersion.body.supportedVersions, '1.3.0, 1.4.0', 'supported versions');
  assertEqual(staleVersion.body.accepted, 0, 'stale version accepted');
  assertEqual(staleVersion.body.results.length, 0, 'stale version results');
  assertEqual(staleVersion.body.today, null, 'stale version today');
  const afterStale = await call(base, dispatchRoute('/rider/today'), { session: rider });
  assertEqual(afterStale.body.recordedCount, 2, 'stale version wrote no stop');
  const devicesBeforeSync = await call(base, dispatchRoute('/devices'), { session: owner });
  assertEqual(devicesBeforeSync.status, 200, 'devices list status');
  assertEqual(devicesBeforeSync.body.total, 0, 'stale version registered no device');
  console.log('PASS sync auth, malformed and unsupported client version pause');

  const syncBody = {
    clientVersion: '1.4.0',
    deviceId: 'dev-01',
    deviceLabel: 'Musah handset',
    platform: 'web',
    appVersion: '1.4.0',
    events: [
      {
        stopId: 'T-1201-A:2',
        clientEventId: 'evt-sync-2',
        localSeq: 6,
        occurredAt: '2026-12-01T12:30:00Z',
        kind: 'sale',
        paymentMode: 'cash',
        bags: 8,
      },
      {
        stopId: 'T-1201-A:5',
        clientEventId: 'evt-sync-skip-5',
        localSeq: 7,
        occurredAt: '2026-12-01T12:31:00Z',
        kind: 'skip',
        reason: 'Owner absent',
      },
    ],
  };
  const syncFirst = await call(base, dispatchRoute('/rider/sync'), {
    method: 'POST',
    session: rider,
    csrf: rider.csrf,
    body: syncBody,
  });
  assertEqual(syncFirst.status, 200, 'sync first status');
  assertEqual(syncFirst.body.clientVersion, '1.4.0', 'sync client version');
  assertEqual(syncFirst.body.clientVersionSupported, true, 'sync version supported');
  assertEqual(syncFirst.body.paused, false, 'sync not paused');
  assertEqual(syncFirst.body.wipe, false, 'sync no wipe');
  assertEqual(syncFirst.body.deviceId, 'dev-01', 'sync device id');
  assertEqual(syncFirst.body.deviceState, 'active', 'sync device state');
  assertEqual(syncFirst.body.queueKept, false, 'sync queue kept');
  assertEqual(syncFirst.body.accepted, 2, 'sync accepted');
  assertEqual(syncFirst.body.duplicate, 0, 'sync duplicate');
  assertEqual(syncFirst.body.pending, 0, 'sync pending');
  assertEqual(syncFirst.body.conflicts, 0, 'sync conflicts');
  assertEqual(syncFirst.body.refused, 0, 'sync refused');
  assertEqual(syncFirst.body.results.length, 2, 'sync results');
  const syncedSale = syncFirst.body.results[0];
  assertEqual(syncedSale.stopId, 'T-1201-A:2', 'sync sale stop');
  assertEqual(syncedSale.clientEventId, 'evt-sync-2', 'sync sale event id');
  assertEqual(syncedSale.customerCode, 'C-002', 'sync sale customer code');
  assertEqual(syncedSale.customerName, 'Golden Spoon Chop Bar', 'sync sale customer name');
  assertEqual(syncedSale.accepted, true, 'sync sale accepted');
  assertEqual(syncedSale.duplicate, false, 'sync sale duplicate');
  assertEqual(syncedSale.conflict, false, 'sync sale conflict');
  assertEqual(syncedSale.refused, false, 'sync sale refused');
  assertEqual(syncedSale.resultCode, 'recorded', 'sync sale result code');
  assertEqual(syncedSale.amountMinor, 9600, 'sync sale amount');
  assertEqual(syncedSale.amountLabel, 'GH¢96.00', 'sync sale amount label');
  const syncedSkip = syncFirst.body.results[1];
  assertEqual(syncedSkip.resultCode, 'skipped', 'sync skip result code');
  assertEqual(syncedSkip.resultLabel, 'Skipped · no document', 'sync skip result label');
  assertEqual(syncFirst.body.today.recordedCount, 3, 'sync today recorded');
  assertEqual(syncFirst.body.today.skippedCount, 2, 'sync today skipped');
  assertEqual(syncFirst.body.today.pendingCount, 1, 'sync today pending');
  assertEqual(syncFirst.body.today.progressLabel, '3 of 12 stops recorded', 'sync today progress');
  assertEqual(syncFirst.body.today.money.cashMinor, 21600, 'sync today cash');
  assertEqual(syncFirst.body.today.money.momoMinor, 2400, 'sync today momo');
  assertEqual(syncFirst.body.today.money.creditMinor, 0, 'sync today credit');
  const golden = syncFirst.body.today.stops.find((stop) => stop.sequence === 2);
  assertEqual(golden.recordedLabel, '8 bags · GH¢96.00 cash · stop 2', 'Golden Spoon recorded line');

  const devices = await call(base, dispatchRoute('/devices'), { session: owner });
  assertEqual(devices.body.total, 1, 'devices total');
  assertEqual(devices.body.active, 1, 'devices active');
  assertEqual(devices.body.revoked, 0, 'devices revoked');
  assertEqual(devices.body.wiped, 0, 'devices wiped');
  const musahDevice = devices.body.items[0];
  assertEqual(musahDevice.deviceId, 'dev-01', 'device id');
  assertEqual(musahDevice.riderCode, 'R-001', 'device rider code');
  assertEqual(musahDevice.riderName, 'Musah Ibrahim', 'device rider name');
  assertEqual(musahDevice.label, 'Musah handset', 'device label');
  assertEqual(musahDevice.platform, 'web', 'device platform');
  assertEqual(musahDevice.appVersion, '1.4.0', 'device app version');
  assertEqual(musahDevice.status, 'active', 'device status');
  assertEqual(musahDevice.stateLabel, 'Active', 'device state label');
  assertEqual(musahDevice.wipeRequested, false, 'device wipe requested');
  assert(musahDevice.lastSeenLabel && musahDevice.lastSeenLabel !== '—', 'device last seen label');
  const riderDevices = await call(base, dispatchRoute('/devices'), { session: rider });
  assertState(riderDevices, 403, 'Access · not permitted', 'rider devices list');
  const supervisorDevices = await call(base, dispatchRoute('/devices'), { session: supervisor });
  assertEqual(supervisorDevices.status, 200, 'supervisor devices list status');
  assertEqual(supervisorDevices.body.total, 1, 'supervisor devices list total');
  const qaDevices = await call(base, dispatchRoute('/devices'), { session: qa });
  assertState(qaDevices, 403, 'Access · not permitted', 'qa devices list');

  const syncReplay = await call(base, dispatchRoute('/rider/sync'), {
    method: 'POST',
    session: rider,
    csrf: rider.csrf,
    body: syncBody,
  });
  assertEqual(syncReplay.status, 200, 'sync replay status');
  assertEqual(syncReplay.body.accepted, 0, 'sync replay accepted');
  assertEqual(syncReplay.body.duplicate, 2, 'sync replay duplicate');
  assertEqual(syncReplay.body.today.recordedCount, 3, 'sync replay today recorded');
  assert(syncReplay.body.results.every((result) => result.duplicate === true), 'sync replay results duplicate');

  const lateBody = {
    clientVersion: '1.4.0',
    deviceId: 'dev-02',
    deviceLabel: 'Spare handset',
    platform: 'web',
    appVersion: '1.4.0',
    events: [{
      stopId: 'T-1201-A:2',
      clientEventId: 'evt-late-2',
      localSeq: 1,
      occurredAt: '2026-12-01T12:35:00Z',
      kind: 'sale',
      paymentMode: 'cash',
      bags: 8,
    }],
  };
  const conflict = await call(base, dispatchRoute('/rider/sync'), {
    method: 'POST',
    session: rider,
    csrf: rider.csrf,
    body: lateBody,
  });
  assertEqual(conflict.status, 200, 'conflict status');
  assertEqual(conflict.body.accepted, 0, 'conflict accepted');
  assertEqual(conflict.body.conflicts, 1, 'conflict count');
  assertEqual(conflict.body.refused, 0, 'conflict refused');
  const late = conflict.body.results[0];
  assertEqual(late.conflict, true, 'late conflict flag');
  assertEqual(late.accepted, false, 'late accepted');
  assertEqual(late.duplicate, false, 'late duplicate');
  assertEqual(late.refused, false, 'late refused');
  assertEqual(late.resultCode, 'stop_outcome_conflict', 'late result code');
  assertEqual(late.resultLabel, 'Stop 2 · two devices', 'late result label');
  assertEqual(late.message, 'Earlier receipt wins · late one kept as a suggestion', 'late message');
  assertEqual(late.winnerDeviceId, 'dev-01', 'late winner device');
  assertEqual(late.winnerRecordedLabel, '8 bags · GH¢96.00 cash · stop 2', 'late winner label');
  assertEqual(late.winnerBags, 8, 'late winner bags');
  assertEqual(late.winnerPaymentMode, 'cash', 'late winner mode');
  assertEqual(late.winnerAmountMinor, 9600, 'late winner amount');
  assertEqual(late.customerName, 'Golden Spoon Chop Bar', 'late customer');
  assertEqual(late.sequence, 2, 'late sequence');
  assertEqual(conflict.body.today.recordedCount, 3, 'conflict today recorded');
  const conflictReplay = await call(base, dispatchRoute('/rider/sync'), {
    method: 'POST',
    session: rider,
    csrf: rider.csrf,
    body: lateBody,
  });
  assertEqual(conflictReplay.body.conflicts, 1, 'conflict replay conflicts');
  assertEqual(conflictReplay.body.duplicate, 1, 'conflict replay duplicate');
  const conflictDevices = await call(base, dispatchRoute('/devices'), { session: owner });
  assertEqual(conflictDevices.body.total, 2, 'devices after conflict total');
  assertEqual(conflictDevices.body.active, 2, 'devices after conflict active');
  console.log('PASS sync records, replays duplicate and keeps conflict as one suggestion');

  const riderRevoke = await call(base, dispatchRoute('/devices/dev-02/revoke'), {
    method: 'POST',
    session: rider,
    csrf: rider.csrf,
    body: { wipe: true },
  });
  assertState(riderRevoke, 403, 'Access · not permitted', 'rider revoke');
  const qaRevoke = await call(base, dispatchRoute('/devices/dev-02/revoke'), {
    method: 'POST',
    session: qa,
    csrf: qa.csrf,
    body: { wipe: true },
  });
  assertState(qaRevoke, 403, 'Access · not permitted', 'qa revoke');
  const noCsrfRevoke = await call(base, dispatchRoute('/devices/dev-02/revoke'), {
    method: 'POST',
    session: supervisor,
    body: { wipe: true },
  });
  assertState(noCsrfRevoke, 403, 'Access · not permitted', 'revoke without CSRF');
  const missingRevoke = await call(base, dispatchRoute('/devices/dev-nope/revoke'), {
    method: 'POST',
    session: supervisor,
    csrf: supervisor.csrf,
    body: { wipe: true },
  });
  assertState(missingRevoke, 404, 'Device · not found', 'revoke unknown device');
  const revoked = await call(base, dispatchRoute('/devices/dev-02/revoke'), {
    method: 'POST',
    session: supervisor,
    csrf: supervisor.csrf,
    body: { wipe: true },
  });
  assertEqual(revoked.status, 200, 'revoke status');
  assertEqual(revoked.body.status, 'revoked', 'revoke state');
  assertEqual(revoked.body.stateLabel, 'Revoked · wipe on next connection', 'revoke state label');
  assertEqual(revoked.body.wipeRequested, true, 'revoke wipe requested');
  assert(revoked.body.revokedAt, 'revoke timestamp');

  const revokedSync = await call(base, dispatchRoute('/rider/sync'), {
    method: 'POST',
    session: rider,
    csrf: rider.csrf,
    body: {
      clientVersion: '1.4.0',
      deviceId: 'dev-02',
      deviceLabel: 'Spare handset',
      platform: 'web',
      appVersion: '1.4.0',
      events: [{
        stopId: 'T-1201-A:9',
        clientEventId: 'evt-after-revoke',
        localSeq: 2,
        occurredAt: '2026-12-01T12:40:00Z',
        kind: 'sale',
        paymentMode: 'cash',
        bags: 5,
      }],
    },
  });
  assertEqual(revokedSync.status, 200, 'revoked sync status');
  assertEqual(revokedSync.body.deviceState, 'revoked', 'revoked sync state');
  assertEqual(revokedSync.body.wipe, true, 'revoked sync wipe');
  assertEqual(revokedSync.body.queueKept, false, 'revoked sync queue kept');
  assertEqual(revokedSync.body.paused, false, 'revoked sync paused');
  assertEqual(revokedSync.body.message, 'Device · revoked', 'revoked sync message');
  assertEqual(revokedSync.body.accepted, 0, 'revoked sync accepted');
  assertEqual(revokedSync.body.refused, 1, 'revoked sync refused');
  assertEqual(revokedSync.body.today, null, 'revoked sync today');
  const revokedResult = revokedSync.body.results[0];
  assertEqual(revokedResult.refused, true, 'revoked result refused');
  assertEqual(revokedResult.resultCode, 'device_revoked', 'revoked result code');
  assertEqual(revokedResult.resultLabel, 'Device · revoked', 'revoked result label');
  assertEqual(revokedResult.stopId, 'T-1201-A:9', 'revoked result stop');
  const afterRevoke = await call(base, dispatchRoute('/rider/today'), { session: rider });
  assertEqual(afterRevoke.body.recordedCount, 3, 'revoked sync wrote no stop');

  const activeWipeAck = await call(base, dispatchRoute('/rider/devices/dev-01/wiped'), {
    method: 'POST',
    session: rider,
    csrf: rider.csrf,
  });
  assertState(activeWipeAck, 409, 'Device · not revoked', 'wipe ack on active device');
  const wiped = await call(base, dispatchRoute('/rider/devices/dev-02/wiped'), {
    method: 'POST',
    session: rider,
    csrf: rider.csrf,
  });
  assertEqual(wiped.status, 200, 'wipe ack status');
  assertEqual(wiped.body.status, 'wiped', 'wipe ack state');
  assertEqual(wiped.body.stateLabel, 'Wiped', 'wipe ack state label');
  assert(wiped.body.wipedAt, 'wipe ack timestamp');
  const wipedAgain = await call(base, dispatchRoute('/rider/devices/dev-02/wiped'), {
    method: 'POST',
    session: rider,
    csrf: rider.csrf,
  });
  assertEqual(wipedAgain.status, 200, 'wipe ack repeat status');
  assertEqual(wipedAgain.body.status, 'wiped', 'wipe ack repeat state');
  const wipedSync = await call(base, dispatchRoute('/rider/sync'), {
    method: 'POST',
    session: rider,
    csrf: rider.csrf,
    body: { clientVersion: '1.4.0', deviceId: 'dev-02', events: [] },
  });
  assertEqual(wipedSync.body.deviceState, 'wiped', 'wiped sync state');
  assertEqual(wipedSync.body.wipe, false, 'wiped sync wipe');
  const revokedAgain = await call(base, dispatchRoute('/devices/dev-02/revoke'), {
    method: 'POST',
    session: owner,
    csrf: owner.csrf,
    body: { wipe: true },
  });
  assertState(revokedAgain, 409, 'Device · already wiped', 'revoke wiped device');
  const registerWiped = await call(base, dispatchRoute('/rider/devices'), {
    method: 'POST',
    session: rider,
    csrf: rider.csrf,
    body: { deviceId: 'dev-02', label: 'Spare handset' },
  });
  assertState(registerWiped, 422, 'Device · revoked', 'register wiped device');
  const registerNoId = await call(base, dispatchRoute('/rider/devices'), {
    method: 'POST',
    session: rider,
    csrf: rider.csrf,
    body: { label: 'No id' },
  });
  assertState(registerNoId, 422, 'Device · id required', 'register without id');
  const registerMalformed = await call(base, dispatchRoute('/rider/devices'), {
    method: 'POST',
    session: rider,
    csrf: rider.csrf,
    body: '{',
  });
  assertState(registerMalformed, 400, 'Device · unreadable', 'malformed device register');
  const registered = await call(base, dispatchRoute('/rider/devices'), {
    method: 'POST',
    session: rider,
    csrf: rider.csrf,
    body: { deviceId: 'dev-03', label: 'Spare handset', platform: 'web', appVersion: '1.4.0' },
  });
  assertEqual(registered.status, 201, 'device register status');
  assertEqual(registered.body.status, 'active', 'device register state');
  assertEqual(registered.body.deviceId, 'dev-03', 'device register id');

  const ownerRevoke = await call(base, dispatchRoute('/devices/dev-01/revoke'), {
    method: 'POST',
    session: owner,
    csrf: owner.csrf,
    body: { wipe: false },
  });
  assertEqual(ownerRevoke.status, 200, 'owner revoke status');
  assertEqual(ownerRevoke.body.status, 'revoked', 'owner revoke state');
  assertEqual(ownerRevoke.body.stateLabel, 'Revoked', 'owner revoke state label');
  assertEqual(ownerRevoke.body.wipeRequested, false, 'owner revoke no wipe');
  const noWipeSync = await call(base, dispatchRoute('/rider/sync'), {
    method: 'POST',
    session: rider,
    csrf: rider.csrf,
    body: {
      clientVersion: '1.4.0',
      deviceId: 'dev-01',
      events: [{
        stopId: 'T-1201-A:10',
        clientEventId: 'evt-after-no-wipe',
        localSeq: 8,
        kind: 'sale',
        paymentMode: 'cash',
        bags: 4,
      }],
    },
  });
  assertEqual(noWipeSync.body.deviceState, 'revoked', 'no-wipe sync state');
  assertEqual(noWipeSync.body.wipe, false, 'no-wipe sync wipe');
  assertEqual(noWipeSync.body.accepted, 0, 'no-wipe sync accepted');
  assertEqual(noWipeSync.body.refused, 1, 'no-wipe sync refused');
  const finalDevices = await call(base, dispatchRoute('/devices'), { session: owner });
  assertEqual(finalDevices.body.total, 3, 'final devices total');
  assertEqual(finalDevices.body.active, 1, 'final devices active');
  assertEqual(finalDevices.body.revoked, 1, 'final devices revoked');
  assertEqual(finalDevices.body.wiped, 1, 'final devices wiped');
  console.log('PASS device revoke, wipe ack, registration and device list');

  const health = await call(base, tenantRoute('/health'));
  assertEqual(health.status, 200, 'tenant health status');
  assertEqual(health.body.schema.applied, 29, 'schema applied');
  assertEqual(health.body.schema.pending, 0, 'schema pending');
  assertEqual(health.body.schema.latest, '0029 · ops request errors', 'schema latest');
  assertEqual(health.body.storage.tables, 97, 'schema tables');
  console.log(
    `PASS rider health · schema ${health.body.schema.applied}/${health.body.schema.pending}`
      + ` · ${health.body.storage.tables} tables`
      + ` · SQLite ${Math.round(health.body.storage.sqliteBytes / 1024)} KB`,
  );
  console.log('RIDER SMOKE PASS');
}

try {
  await main();
} catch (error) {
  console.error(error?.stack || String(error));
  process.exitCode = 1;
} finally {
  await stopWorker();
}
process.exit(process.exitCode ?? 0);
