#!/usr/bin/env node
// W3-01 runtime smoke: route-version snapshot, FEFO batch allocation, load-out
// credit reservation, pending approval and the over-limit refusal through a
// fresh local workerd.
//
// Usage:
//   node scripts/smoke-loadout.mjs
//   CHIGA_LOADOUT_URL=http://127.0.0.1:8799 node scripts/smoke-loadout.mjs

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
const OWNER_NAME = 'Ama Mensah';
const OWNER_LOGIN = 'owner@adomnsuo.gh';
const OWNER_PASSWORD = 'Str0ng!Pass2026';
const SUPERVISOR_LOGIN = 'supervisor@chiga.local';
const SUPERVISOR_PASSWORD = 'supervisor-pass-1';
const QA_LOGIN = 'qa@chiga.local';
const QA_PASSWORD = 'qa-pass-1';

const FRAME_STOPS = [
  ['C-001', 'Maame Serwaa Provisions', 25, 20000],
  ['C-002', 'Golden Spoon Chop Bar', 30, 15000],
  ['C-003', 'Kiosk Ama', 20, 0],
  ['C-004', 'Market Stall 14', 24, 0],
  ['C-005', 'Nii Armah Provisions', 12, 0],
  ['C-006', 'Sister Efua', 10, 0],
  ['C-007', 'Tema Station Kiosk', 30, 0],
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
    { code: 'total_coliform', name: 'Total coliform', method: 'membrane · 100 ml', limit: '0 per 100 ml', block: 'micro', incubationHours: 24 },
    { code: 'e_coli', name: 'E. coli', method: 'membrane · 100 ml', limit: '0 per 100 ml', block: 'micro', incubationHours: 24 },
    { code: 'heterotrophic_count', name: 'Heterotrophic count', method: 'pour plate · 22 °C / 72 h', limit: '≤ 100 cfu/ml', block: 'micro', incubationHours: 72 },
  ];
}

function gateReading(code) {
  switch (code) {
    case 'fill_volume': return '498–502 ml';
    case 'seal_integrity': return '0 of 30';
    case 'appearance': return 'clear';
    case 'odour_taste': return 'none';
    case 'turbidity': return '0.8 NTU';
    case 'ph': return '7.2';
    case 'tds': return '86 mg/L';
    case 'residual_chlorine': return '0.31 mg/L';
    case 'batch_coding': return 'B-0412-A · 1 Mar 2027';
    case 'lot_traceability': return 'MI-R-0411 · FL-2026-118';
    default: return 'measured';
  }
}

function releaseBody() {
  return {
    sampleRef: 'LAB-2026-1201-01',
    sampleTakenAt: '2026-12-01T12:05:00Z',
    qcSpecCode: 'SACHET-01',
    checks: specTests().map((test) => ({
      code: test.code,
      block: test.block,
      outcome: test.block === 'gate' ? 'pass' : 'pending',
      ...(test.block === 'gate' ? { result: gateReading(test.code) } : {}),
    })),
  };
}

function runBody() {
  return {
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
  };
}

function issueBody() {
  return {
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
  };
}

function findCheck(checks, label) {
  const check = checks.find((item) => item.label === label);
  assert(check, `missing check ${label} in ${JSON.stringify(checks.map((item) => item.label))}`);
  return check;
}

async function main() {
  let base = process.env.CHIGA_LOADOUT_URL?.replace(/\/$/, '') ?? null;
  if (!base) {
    const port = await freePort();
    persistDir = await mkdtemp(path.join(tmpdir(), 'chiga-loadout-smoke-'));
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

  const onboarded = await call(base, '/api/v1/public/onboarding', {
    method: 'POST',
    body: await signupBody(base, call, onboarding()),
  });
  assertEqual(onboarded.status, 201, 'onboarding status');

  const anonymousLoadOuts = await call(base, dispatchRoute('/load-outs'));
  assertState(anonymousLoadOuts, 401, 'Session · signed out', 'anonymous load-outs');
  const anonymousLoadOutPost = await call(base, dispatchRoute('/load-outs'), {
    method: 'POST',
    body: { tripNo: 'T-NOPE' },
  });
  assertState(anonymousLoadOutPost, 401, 'Session · signed out', 'anonymous load-out post');

  const ownerSignIn = await call(base, tenantRoute('/access/sessions'), {
    method: 'POST',
    body: { login: OWNER_LOGIN, password: OWNER_PASSWORD },
  });
  assertEqual(ownerSignIn.status, 200, 'owner sign-in status');
  const owner = toSession(ownerSignIn, 'owner sign-in');
  assert(owner.body.permissions.includes('Dispatch.LoadOut.Read'), 'owner load-out read');
  assert(!owner.body.permissions.includes('Dispatch.LoadOut.Write'), 'owner cannot write load-out');
  assert(owner.body.permissions.includes('Dispatch.CreditOverride.Read'), 'owner credit override read');
  assert(owner.body.permissions.includes('Dispatch.CreditOverride.Decide'), 'owner credit override decide');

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
  const loadOutPrice = await call(base, configurationRoute('/price-lists'), {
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
  assertEqual(loadOutPrice.status, 201, 'load-out price status');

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
  assert(supervisor.body.permissions.includes('Dispatch.LoadOut.Read'), 'supervisor load-out read');
  assert(supervisor.body.permissions.includes('Dispatch.LoadOut.Write'), 'supervisor load-out write');
  assert(!supervisor.body.permissions.includes('Dispatch.CreditOverride.Read'), 'supervisor has no override read');
  assert(qa.body.permissions.includes('Production.Releases.Manage'), 'qa releases manage');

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
    body: runBody(),
  });
  assertEqual(run.status, 201, 'run status');
  const issue = await call(base, productionRoute('/runs/R-0411/issues'), {
    method: 'POST',
    session: supervisor,
    csrf: supervisor.csrf,
    body: issueBody(),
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
  const batch = await call(base, productionRoute('/batches/B-0412-A'), { session: qa });
  assertEqual(batch.status, 200, 'batch status');
  assertEqual(batch.body.goodBags, 489, 'batch good bags');
  assertEqual(batch.body.costPerGoodBagMinor, 560, 'batch CPGB');
  const batchExpiry = batch.body.expiryDate;

  const ownerPost = await call(base, dispatchRoute('/load-outs'), {
    method: 'POST',
    session: owner,
    csrf: owner.csrf,
    body: { tripNo: 'T-1201-A', businessDate: '2026-12-01', routeName: 'ASH-01 Ashaiman' },
  });
  assertState(ownerPost, 403, 'Access · not permitted', 'owner load-out write');
  const noCsrf = await call(base, dispatchRoute('/load-outs'), {
    method: 'POST',
    session: supervisor,
    body: { tripNo: 'T-1201-A', businessDate: '2026-12-01', routeName: 'ASH-01 Ashaiman' },
  });
  assertState(noCsrf, 403, 'Access · not permitted', 'load-out without CSRF');
  const malformed = await call(base, dispatchRoute('/load-outs'), {
    method: 'POST',
    session: supervisor,
    csrf: supervisor.csrf,
    body: '{',
  });
  assertState(malformed, 400, 'Load-out · unreadable', 'malformed load-out');
  console.log('PASS load-out auth, CSRF and malformed refusals');

  const pending = await call(base, dispatchRoute('/load-outs'), {
    method: 'POST',
    session: supervisor,
    csrf: supervisor.csrf,
    body: {
      tripNo: 'T-1201-A',
      businessDate: '2026-12-01',
      routeName: 'ASH-01 Ashaiman',
      stops: [
        { customerCode: 'C-001', creditBags: 12, creditRequestBags: 13 },
        { customerCode: 'C-002', creditBags: 8 },
      ],
    },
  });
  assertEqual(pending.status, 201, 'pending load-out status');
  assertEqual(pending.body.status, 'pending_approval', 'pending load-out state');
  assertEqual(pending.body.confirmable, false, 'pending load-out confirmable');
  assertEqual(pending.body.routeVersion, 1, 'pending route version');
  assertEqual(pending.body.riderName, 'Musah Ibrahim', 'pending rider');
  assertEqual(pending.body.vehiclePlate, 'GT-4521-24', 'pending vehicle');
  assertEqual(pending.body.vehicleCapacityBags, 1000, 'pending capacity');
  assertEqual(pending.body.plannedBags, 300, 'pending planned bags');
  assertEqual(pending.body.creditBags, 20, 'pending credit bags');
  assertEqual(pending.body.creditMinor, 24000, 'pending credit minor');
  assertEqual(pending.body.cashBags, 267, 'pending cash bags');
  assertEqual(pending.body.blockedBags, 13, 'pending blocked bags');
  assertEqual(pending.body.blockedMinor, 15600, 'pending blocked minor');
  assertEqual(pending.body.totalValueMinor, 360000, 'pending total value');
  assertEqual(pending.body.stops.length, 12, 'pending stops');
  assertEqual(pending.body.batches.length, 1, 'pending batches');
  assertEqual(pending.body.batches[0].batchCode, 'B-0412-A', 'pending batch');
  assertEqual(pending.body.batches[0].bags, 300, 'pending batch bags');
  assertEqual(pending.body.batches[0].expiryDate, batchExpiry, 'pending batch expiry');

  const maame = pending.body.stops[0];
  assertEqual(maame.customerCode, 'C-001', 'Maame stop code');
  assertEqual(maame.plannedBags, 25, 'Maame planned bags');
  assertEqual(maame.creditBags, 12, 'Maame credit bags');
  assertEqual(maame.creditMinor, 14400, 'Maame credit');
  assertEqual(maame.cashBags, 0, 'Maame cash bags');
  assertEqual(maame.creditLimitMinor, 20000, 'Maame limit');
  assertEqual(maame.creditDays, 7, 'Maame terms days');
  assertEqual(maame.creditRequestBags, 13, 'Maame credit request');
  assertEqual(maame.blockedBags, 13, 'Maame blocked bags');
  assertEqual(maame.blockedMinor, 15600, 'Maame blocked value');
  assertEqual(maame.overLimitMinor, 10000, 'Maame over limit');
  assertEqual(maame.stillAvailableMinor, 5600, 'Maame still available');
  assertEqual(maame.gateStatus, 'pending_approval', 'Maame gate state');
  assertEqual(maame.pendingRequestNo, 'CR-0001', 'Maame pending request');
  const golden = pending.body.stops[1];
  assertEqual(golden.creditBags, 8, 'Golden credit bags');
  assertEqual(golden.creditMinor, 9600, 'Golden credit');
  assertEqual(golden.cashBags, 22, 'Golden cash bags');
  assertEqual(golden.cashMinor, 26400, 'Golden cash');
  assertEqual(golden.stillAvailableMinor, 5400, 'Golden still available');
  assertEqual(golden.gateStatus, 'approved', 'Golden gate state');
  assertEqual(pending.body.creditRequests.length, 1, 'credit request count');
  const creditRequest = pending.body.creditRequests[0];
  assertEqual(creditRequest.requestNo, 'CR-0001', 'credit request number');
  assertEqual(creditRequest.status, 'pending', 'credit request status');
  assertEqual(creditRequest.source, 'load_out', 'credit request source');
  assertEqual(creditRequest.alreadyOnCreditBags, 12, 'credit request already bags');
  assertEqual(creditRequest.alreadyOnCreditMinor, 14400, 'credit request already minor');
  assertEqual(creditRequest.requestedBags, 13, 'credit request requested bags');
  assertEqual(creditRequest.requestedMinor, 15600, 'credit request requested minor');
  assertEqual(creditRequest.limitUsedAfterMinor, 30000, 'credit request limit after');
  assertEqual(creditRequest.overLimitMinor, 10000, 'credit request over limit');
  assert(findCheck(pending.body.checks, 'Check · 300 planned = 300 bags allocated').holds,
    'load-out planned check holds');
  assert(findCheck(pending.body.checks, 'Check 144.00 + 156.00 = 300.00 · 25 bags').holds,
    'load-out stop value check holds');
  const confirmPending = await call(base, dispatchRoute('/load-outs/T-1201-A/confirm'), {
    method: 'POST',
    session: supervisor,
    csrf: supervisor.csrf,
  });
  assertState(confirmPending, 422, 'Load-out · approval pending', 'pending load-out confirm');
  const stored = await call(base, dispatchRoute('/load-outs/T-1201-A'), { session: owner });
  assertEqual(stored.status, 200, 'stored load-out status');
  assertEqual(stored.body.status, 'pending_approval', 'stored load-out state');
  const list = await call(base, dispatchRoute('/load-outs?date=2026-12-01'), { session: owner });
  assertEqual(list.status, 200, 'load-out list status');
  assertEqual(list.body.total, 1, 'load-out list total');
  assertEqual(list.body.plannedBags, 300, 'load-out list planned');
  assertEqual(list.body.creditMinor, 24000, 'load-out list credit');
  assertEqual(list.body.pendingApproval, 1, 'load-out list pending');
  console.log('PASS load-out credit gate, pending approval and FEFO batch');

  const overLimit = await call(base, dispatchRoute('/load-outs'), {
    method: 'POST',
    session: supervisor,
    csrf: supervisor.csrf,
    body: {
      tripNo: 'T-OVER',
      businessDate: '2026-12-01',
      routeName: 'ASH-01 Ashaiman',
      stops: FRAME_STOPS.map(([code]) => ({
        customerCode: code,
        plannedBags: code === 'C-001' ? 20 : 0,
        creditBags: code === 'C-001' ? 20 : 0,
      })),
    },
  });
  assertState(overLimit, 422, 'Load-out · credit limit exceeded', 'over-limit load-out');
  const missingOver = await call(base, dispatchRoute('/load-outs/T-OVER'), { session: owner });
  assertState(missingOver, 404, 'Load-out · not found', 'over-limit not written');

  const vehicle2 = await call(base, dispatchRoute('/vehicles'), {
    method: 'POST',
    session: owner,
    csrf: owner.csrf,
    body: { plate: 'GT-8832-22', type: 'Kia truck', capacityBags: 800 },
  });
  assertEqual(vehicle2.status, 201, 'create second vehicle status');
  const rider2 = await call(base, dispatchRoute('/riders'), {
    method: 'POST',
    session: owner,
    csrf: owner.csrf,
    body: { code: 'R-002', name: 'Kofi Ansah', phone: '024 400 0003' },
  });
  assertEqual(rider2.status, 201, 'create second rider status');
  const version2 = await call(
    base,
    dispatchRoute(`/routes/${encodeURIComponent('ASH-01 Ashaiman')}/versions`),
    {
      method: 'POST',
      session: owner,
      csrf: owner.csrf,
      body: {
        riderCode: 'R-002',
        vehiclePlate: 'GT-8832-22',
        effectiveFrom: '2026-11-15',
        effectiveTo: null,
        stops: [
          { customerCode: 'C-001', defaultBags: 25 },
          { customerCode: 'C-002', defaultBags: 30 },
        ],
      },
    },
  );
  assertEqual(version2.status, 201, 'route version 2 status');
  const preserved = await call(base, dispatchRoute('/load-outs/T-1201-A'), { session: owner });
  assertEqual(preserved.status, 200, 'preserved load-out status');
  assertEqual(preserved.body.routeVersion, 1, 'preserved route version');
  assertEqual(preserved.body.riderName, 'Musah Ibrahim', 'preserved rider');
  assertEqual(preserved.body.vehiclePlate, 'GT-4521-24', 'preserved vehicle');
  assertEqual(preserved.body.stops.length, 12, 'preserved stops');
  assertEqual(preserved.body.plannedBags, 300, 'preserved planned bags');
  console.log('PASS over-limit refusal and route-version snapshot preserved');

  const ready = await call(base, dispatchRoute('/load-outs'), {
    method: 'POST',
    session: supervisor,
    csrf: supervisor.csrf,
    body: {
      tripNo: 'T-1201-B',
      businessDate: '2026-12-01',
      routeName: 'ASH-01 Ashaiman',
    },
  });
  assertEqual(ready.status, 201, 'ready load-out status');
  assertEqual(ready.body.routeVersion, 2, 'ready route version');
  assertEqual(ready.body.riderName, 'Kofi Ansah', 'ready rider');
  assertEqual(ready.body.vehiclePlate, 'GT-8832-22', 'ready vehicle');
  assertEqual(ready.body.plannedBags, 55, 'ready planned bags');
  assertEqual(ready.body.status, 'ready', 'ready state');
  assertEqual(ready.body.confirmable, true, 'ready confirmable');
  const confirmed = await call(base, dispatchRoute('/load-outs/T-1201-B/confirm'), {
    method: 'POST',
    session: supervisor,
    csrf: supervisor.csrf,
  });
  assertEqual(confirmed.status, 200, 'confirm load-out status');
  assertEqual(confirmed.body.status, 'loaded', 'confirmed state');
  assertEqual(confirmed.body.confirmedBy, 'Yaw Mensah', 'confirmed by');
  const confirmAgain = await call(base, dispatchRoute('/load-outs/T-1201-B/confirm'), {
    method: 'POST',
    session: supervisor,
    csrf: supervisor.csrf,
  });
  assertState(confirmAgain, 409, 'Load-out · already loaded', 'confirm loaded again');

  const offline = await call(base, dispatchRoute('/load-outs'), {
    method: 'POST',
    session: supervisor,
    csrf: supervisor.csrf,
    body: {
      tripNo: 'T-OFFLINE',
      businessDate: '2026-12-01',
      routeName: 'ASH-01 Ashaiman',
      stops: [{
        customerCode: 'C-001',
        creditBags: 4,
        creditRequestBags: 1,
        offline: true,
      }],
    },
  });
  assertEqual(offline.status, 201, 'offline load-out status');
  assertEqual(offline.body.status, 'pending_approval', 'offline pending state');
  const offlineStop = offline.body.stops[0];
  assertEqual(offlineStop.offline, true, 'offline stop flag');
  assertEqual(offlineStop.creditMinor, 4800, 'offline credit');
  assertEqual(offlineStop.blockedMinor, 1200, 'offline blocked');
  assertEqual(offlineStop.overLimitMinor, 400, 'offline over limit');
  assertEqual(offlineStop.stillAvailableMinor, 800, 'offline still available');
  assertEqual(offline.body.creditRequests[0].source, 'offline', 'offline request source');
  assertEqual(offline.body.creditRequests[0].requestNo, 'CR-0002', 'offline request number');
  const offlineConfirm = await call(base, dispatchRoute('/load-outs/T-OFFLINE/confirm'), {
    method: 'POST',
    session: supervisor,
    csrf: supervisor.csrf,
  });
  assertState(offlineConfirm, 422, 'Load-out · approval pending', 'offline confirm');
  console.log('PASS ready load-out confirm, online/offline pending approval and credit reservations');

  const health = await call(base, tenantRoute('/health'));
  assertEqual(health.status, 200, 'tenant health status');
  assertEqual(health.body.schema.applied, 29, 'schema applied');
  assertEqual(health.body.schema.pending, 0, 'schema pending');
  assertEqual(health.body.schema.latest, '0029 · ops request errors', 'schema latest');
  assertEqual(health.body.storage.tables, 97, 'schema tables');
  console.log(
    `PASS load-out health · schema ${health.body.schema.applied}/${health.body.schema.pending}`
      + ` · ${health.body.storage.tables} tables`
      + ` · SQLite ${Math.round(health.body.storage.sqliteBytes / 1024)} KB`,
  );
  console.log('LOADOUT SMOKE PASS');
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
