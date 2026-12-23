#!/usr/bin/env node
// W3-03 runtime smoke: stop outcomes, cash/MoMo/credit/unsold, posted trip
// settlement, signed reason-coded variance, locked document and daily projection.
//
// Usage:
//   node scripts/smoke-settlement.mjs
//   CHIGA_SETTLEMENT_URL=http://127.0.0.1:8799 node scripts/smoke-settlement.mjs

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
const OWNER_LOGIN = 'owner@adomnsuo.gh';
const OWNER_PASSWORD = 'Str0ng!Pass2026';
const SUPERVISOR_LOGIN = 'supervisor@chiga.local';
const SUPERVISOR_PASSWORD = 'supervisor-pass-1';
const QA_LOGIN = 'qa@chiga.local';
const QA_PASSWORD = 'qa-pass-1';

const A_STOPS = [
  ['C-001', 'Maame Serwaa Provisions', 25, 12, 20000],
  ['C-002', 'Golden Spoon Chop Bar', 30, 8, 15000],
  ['C-003', 'Kiosk Ama', 20, 0, 100000],
  ['C-004', 'Market Stall 14', 24, 0, 100000],
  ['C-005', 'Nii Armah Provisions', 12, 0, 100000],
  ['C-006', 'Sister Efua', 10, 0, 100000],
  ['C-007', 'Tema Station Kiosk', 30, 0, 100000],
  ['C-008', 'Alhaji Fuseini', 25, 0, 100000],
  ['C-009', 'Mama Adjei', 20, 0, 100000],
  ['C-010', 'Official Town Shop', 40, 0, 100000],
  ['C-011', 'Zongo Junction Store', 36, 0, 100000],
  ['C-012', 'Community 22 Kiosk', 28, 0, 100000],
];

const B_STOPS = [
  ['C-013', 'Sebrepor Cold Store', 30, 0, 100000],
  ['C-014', 'Kwame Asare', 25, 0, 100000],
  ['C-015', 'Afienya Junction Shop', 20, 0, 100000],
  ['C-016', 'Michel Camp Canteen', 35, 0, 100000],
  ['C-017', 'Gbetsile Kiosk', 25, 0, 100000],
  ['C-018', 'Katamanso Store', 20, 0, 100000],
  ['C-019', 'Oyibi Market Stall', 15, 0, 100000],
  ['C-020', 'Adjei Kojo Provisions', 40, 0, 100000],
  ['C-021', 'Santeo Kiosk', 10, 0, 100000],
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

function settlementRoute(suffix = '') {
  return tenantRoute(`/settlement${suffix}`);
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

function releaseBody(sampleRef) {
  return {
    sampleRef,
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

function runBody(runNo, batchCode, bagsProduced, bagsRejected, rejects) {
  return {
    runNo,
    batchCode,
    businessDate: '2026-12-01',
    machine: 'M-01',
    shift: 'A',
    operator: 'Yaw Mensah',
    productSku: 'SACHET-BAG',
    waterSource: 'borehole',
    waterDrawnLitres: 7335,
    bagsProduced,
    bagsRejected,
    rejects,
  };
}

function findCheck(checks, label) {
  const check = checks.find((item) => item.label === label);
  assert(check, `missing check ${label} in ${JSON.stringify(checks.map((item) => item.label))}`);
  return check;
}

function stopBody(seq, outcome, delivered, returned, cash, momo, credit, extra = {}) {
  return {
    seq,
    outcome,
    deliveredBags: delivered,
    returnedBags: returned,
    cashMinor: cash,
    momoMinor: momo,
    creditMinor: credit,
    ...extra,
  };
}

function settlementA() {
  return {
    stops: [
      stopBody(1, 'served', 25, 0, 12000, 3600, 14400),
      stopBody(2, 'partial', 28, 2, 24000, 0, 9600, { returnReason: 'unsold' }),
      stopBody(3, 'served', 20, 0, 0, 24000, 0),
      stopBody(4, 'served', 24, 0, 28800, 0, 0),
      stopBody(5, 'served', 12, 0, 14400, 0, 0),
      stopBody(6, 'served', 10, 0, 12000, 0, 0),
      stopBody(7, 'served', 30, 0, 36000, 0, 0),
      stopBody(8, 'served', 25, 0, 30000, 0, 0),
      stopBody(9, 'served', 20, 0, 24000, 0, 0),
      stopBody(10, 'served', 40, 0, 0, 48000, 0),
      stopBody(11, 'served', 36, 0, 16800, 26400, 0),
      stopBody(12, 'skipped', 0, 28, 0, 0, 0, { skipReason: 'shop_closed' }),
    ],
  };
}

function settlementB(reason = 'cash_short', note = 'GH¢85 short on cash; owner accepted the shortage') {
  return {
    varianceReason: reason,
    varianceNote: note,
    stops: [
      stopBody(1, 'served', 30, 0, 0, 36000, 0),
      stopBody(2, 'served', 25, 0, 18500, 11500, 0),
      stopBody(3, 'served', 20, 0, 24000, 0, 0),
      stopBody(4, 'served', 35, 0, 42000, 0, 0),
      stopBody(5, 'served', 25, 0, 30000, 0, 0),
      stopBody(6, 'served', 20, 0, 24000, 0, 0),
      stopBody(7, 'served', 15, 0, 18000, 0, 0),
      stopBody(8, 'partial', 35, 5, 33500, 0, 0, { returnReason: 'unsold' }),
      stopBody(9, 'skipped', 0, 10, 0, 0, 0, { skipReason: 'owner_absent' }),
    ],
  };
}

async function main() {
  let base = process.env.CHIGA_SETTLEMENT_URL?.replace(/\/$/, '') ?? null;
  if (!base) {
    const port = await freePort();
    persistDir = await mkdtemp(path.join(tmpdir(), 'chiga-settlement-smoke-'));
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

  const anonymousGet = await call(base, settlementRoute('/trips/T-1201-A'));
  assertState(anonymousGet, 401, 'Session · signed out', 'anonymous settlement');
  const ownerSignIn = await call(base, tenantRoute('/access/sessions'), {
    method: 'POST',
    body: { login: OWNER_LOGIN, password: OWNER_PASSWORD },
  });
  assertEqual(ownerSignIn.status, 200, 'owner sign-in status');
  const owner = toSession(ownerSignIn, 'owner sign-in');
  assert(owner.body.permissions.includes('Settlement.Trips.Read.All'), 'owner settlement read all');
  assert(owner.body.permissions.includes('Settlement.Variance.Approve'), 'owner variance approve');
  assert(!owner.body.permissions.includes('Settlement.Trips.Write'), 'owner cannot post settlement');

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
  assertEqual(price.status, 201, 'price list status');

  for (const [code, name, , , limit] of [...A_STOPS, ...B_STOPS]) {
    const made = await call(base, dispatchRoute('/customers'), {
      method: 'POST',
      session: owner,
      csrf: owner.csrf,
      body: customerBody(code, name, limit),
    });
    assertEqual(made.status, 201, `create customer ${code} status`);
  }
  for (const [plate, capacity] of [['GT-4521-24', 1000], ['GT-8832-22', 800]]) {
    const vehicle = await call(base, dispatchRoute('/vehicles'), {
      method: 'POST',
      session: owner,
      csrf: owner.csrf,
      body: { plate, type: 'Kia truck', capacityBags: capacity },
    });
    assertEqual(vehicle.status, 201, `create vehicle ${plate} status`);
  }
  for (const [code, name, phone] of [
    ['R-001', 'Musah Ibrahim', '024 400 0002'],
    ['R-002', 'Kofi Ansah', '024 400 0003'],
  ]) {
    const rider = await call(base, dispatchRoute('/riders'), {
      method: 'POST',
      session: owner,
      csrf: owner.csrf,
      body: { code, name, phone },
    });
    assertEqual(rider.status, 201, `create rider ${code} status`);
  }
  for (const [name, riderCode, plate, stops] of [
    ['ASH-01 Ashaiman', 'R-001', 'GT-4521-24', A_STOPS],
    ['ASH-02 Afienya', 'R-002', 'GT-8832-22', B_STOPS],
  ]) {
    const route = await call(base, dispatchRoute('/routes'), {
      method: 'POST',
      session: owner,
      csrf: owner.csrf,
      body: {
        name,
        weekday: 'tuesday',
        riderCode,
        vehiclePlate: plate,
        effectiveFrom: '2026-11-01',
        effectiveTo: null,
        stops: stops.map(([code, , bags]) => ({ customerCode: code, defaultBags: bags })),
      },
    });
    assertEqual(route.status, 201, `create route ${name} status`);
  }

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
  assert(supervisor.body.permissions.includes('Dispatch.LoadOut.Write'), 'supervisor settlement bridge');
  assert(!qa.body.permissions.includes('Settlement.Trips.Read'), 'qa has no settlement read');
  const qaGet = await call(base, settlementRoute('/trips/T-1201-A'), { session: qa });
  assertState(qaGet, 403, 'Access · not permitted', 'qa settlement read');
  const ownerPost = await call(base, settlementRoute('/trips/T-1201-A/post'), {
    method: 'POST',
    session: owner,
    csrf: owner.csrf,
    body: settlementA(),
  });
  assertState(ownerPost, 403, 'Access · not permitted', 'owner settlement post');
  const noCsrf = await call(base, settlementRoute('/trips/T-1201-A/post'), {
    method: 'POST',
    session: supervisor,
    body: settlementA(),
  });
  assertState(noCsrf, 403, 'Access · not permitted', 'settlement post without CSRF');
  const malformed = await call(base, settlementRoute('/trips/T-1201-A/post'), {
    method: 'POST',
    session: supervisor,
    csrf: supervisor.csrf,
    body: '{',
  });
  assertState(malformed, 400, 'Settlement · unreadable', 'malformed settlement');
  const missingTrip = await call(base, settlementRoute('/trips/T-NOPE'), { session: owner });
  assertState(missingTrip, 404, 'Settlement · not found', 'missing settlement trip');
  console.log('PASS settlement auth, role bridge, CSRF and unreadable gates');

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

  async function releaseBatch(runNo, batchCode, bagsProduced, bagsRejected, rejects, sampleRef) {
    const run = await call(base, productionRoute('/runs'), {
      method: 'POST',
      session: supervisor,
      csrf: supervisor.csrf,
      body: runBody(runNo, batchCode, bagsProduced, bagsRejected, rejects),
    });
    assertEqual(run.status, 201, `${runNo} run status`);
    const cost = await call(base, productionRoute(`/runs/${runNo}/cost-lines`), {
      method: 'POST',
      session: supervisor,
      csrf: supervisor.csrf,
      body: { kind: 'other', quantity: 1, unit: 'lump_sum', rateMinor: 50000, currency: 'GHS' },
    });
    assertEqual(cost.status, 201, `${runNo} cost line status`);
    for (const stage of ['treated', 'filled', 'sealed', 'packed', 'submit']) {
      const moved = await call(base, productionRoute(`/runs/${runNo}/${stage}`), {
        method: 'POST',
        session: supervisor,
        csrf: supervisor.csrf,
      });
      assertEqual(moved.status, 200, `${runNo} ${stage} status`);
    }
    const released = await call(base, productionRoute(`/runs/${runNo}/release`), {
      method: 'POST',
      session: qa,
      csrf: qa.csrf,
      body: releaseBody(sampleRef),
    });
    assertEqual(released.status, 201, `${runNo} release status`);
    const batch = await call(base, productionRoute(`/batches/${batchCode}`), { session: qa });
    assertEqual(batch.status, 200, `${batchCode} batch status`);
    return batch.body;
  }

  const batchA = await releaseBatch(
    'R-0411', 'B-0412-A', 495, 6, [{ code: 'seal_leak', bags: 6 }], 'LAB-2026-1201-01');
  assertEqual(batchA.goodBags, 489, 'B-0412-A good bags');
  const batchB = await releaseBatch('R-0412', 'B-0412-B', 31, 0, [], 'LAB-2026-1201-02');
  assertEqual(batchB.goodBags, 31, 'B-0412-B good bags');

  const loadOutA = await call(base, dispatchRoute('/load-outs'), {
    method: 'POST',
    session: supervisor,
    csrf: supervisor.csrf,
    body: {
      tripNo: 'T-1201-A',
      businessDate: '2026-12-01',
      routeName: 'ASH-01 Ashaiman',
      stops: [
        { customerCode: 'C-001', creditBags: 12 },
        { customerCode: 'C-002', creditBags: 8 },
      ],
    },
  });
  assertEqual(loadOutA.status, 201, 'T-1201-A load-out status');
  assertEqual(loadOutA.body.plannedBags, 300, 'T-1201-A planned bags');
  assertEqual(loadOutA.body.creditBags, 20, 'T-1201-A credit bags');
  assertEqual(loadOutA.body.creditMinor, 24000, 'T-1201-A credit');
  assertEqual(loadOutA.body.status, 'ready', 'T-1201-A ready');
  const loadOutB = await call(base, dispatchRoute('/load-outs'), {
    method: 'POST',
    session: supervisor,
    csrf: supervisor.csrf,
    body: {
      tripNo: 'T-1201-B',
      businessDate: '2026-12-01',
      routeName: 'ASH-02 Afienya',
    },
  });
  assertEqual(loadOutB.status, 201, 'T-1201-B load-out status');
  assertEqual(loadOutB.body.plannedBags, 220, 'T-1201-B planned bags');
  assertEqual(loadOutB.body.batches.length, 2, 'T-1201-B batches');
  assertEqual(loadOutB.body.batches[0].batchCode, 'B-0412-A', 'T-1201-B first batch');
  assertEqual(loadOutB.body.batches[0].bags, 189, 'T-1201-B first batch bags');
  assertEqual(loadOutB.body.batches[1].batchCode, 'B-0412-B', 'T-1201-B second batch');
  assertEqual(loadOutB.body.batches[1].bags, 31, 'T-1201-B second batch bags');
  for (const tripNo of ['T-1201-A', 'T-1201-B']) {
    const confirmed = await call(base, dispatchRoute(`/load-outs/${tripNo}/confirm`), {
      method: 'POST',
      session: supervisor,
      csrf: supervisor.csrf,
    });
    assertEqual(confirmed.status, 200, `${tripNo} confirm status`);
    assertEqual(confirmed.body.status, 'loaded', `${tripNo} loaded`);
  }

  async function allocate(batchCode, body, label) {
    const response = await call(
      base,
      productionRoute(`/batches/${encodeURIComponent(batchCode)}/allocations`),
      { method: 'POST', session: supervisor, csrf: supervisor.csrf, body },
    );
    assertEqual(response.status, 201, `allocation ${label}`);
  }

  const allocation = (kind, bags, tripNo, stopSeq, code, plate, rider, documents = null) => ({
    kind,
    bags,
    tripNo,
    stopSeq,
    customerCode: code,
    vehiclePlate: plate,
    riderName: rider,
    documents,
    valueMinor: kind === 'delivered' ? bags * 1200 : null,
    occurredOn: '2026-12-01',
  });

  const aDelivered = [25, 28, 20, 24, 12, 10, 30, 25, 20, 40, 36];
  for (let index = 0; index < aDelivered.length; index += 1) {
    const [code] = A_STOPS[index];
    await allocate('B-0412-A', allocation(
      'delivered', aDelivered[index], 'T-1201-A', index + 1, code, 'GT-4521-24', 'Musah Ibrahim',
      `SR-1201-A${String(index + 1).padStart(2, '0')}`), `A/${index + 1}`);
  }
  await allocate('B-0412-A', allocation(
    'unsold_return', 2, 'T-1201-A', 2, 'C-002', 'GT-4521-24', 'Musah Ibrahim'), 'A return 2');
  await allocate('B-0412-A', allocation(
    'unsold_return', 28, 'T-1201-A', 12, 'C-012', 'GT-4521-24', 'Musah Ibrahim'), 'A return 12');

  const bADelivered = [30, 25, 20, 35, 25, 20, 15, 19];
  for (let index = 0; index < bADelivered.length; index += 1) {
    const [code] = B_STOPS[index];
    await allocate('B-0412-A', allocation(
      'delivered', bADelivered[index], 'T-1201-B', index + 1, code, 'GT-8832-22', 'Kofi Ansah',
      `SR-1201-B${String(index + 1).padStart(2, '0')}`), `B-A/${index + 1}`);
  }
  await allocate('B-0412-B', allocation(
    'delivered', 16, 'T-1201-B', 8, 'C-020', 'GT-8832-22', 'Kofi Ansah', 'SR-1201-B08'), 'B-B/8');
  await allocate('B-0412-B', allocation(
    'unsold_return', 5, 'T-1201-B', 8, 'C-020', 'GT-8832-22', 'Kofi Ansah'), 'B-B return 8');
  await allocate('B-0412-B', allocation(
    'unsold_return', 10, 'T-1201-B', 9, 'C-021', 'GT-8832-22', 'Kofi Ansah'), 'B-B return 9');
  console.log('PASS two loaded trips with frame batch allocations');

  const beforeA = await call(base, settlementRoute('/trips/T-1201-A'), { session: owner });
  assertState(beforeA, 404, 'Settlement · not posted', 'unposted T-1201-A');
  const postedA = await call(base, settlementRoute('/trips/T-1201-A/post'), {
    method: 'POST',
    session: supervisor,
    csrf: supervisor.csrf,
    body: settlementA(),
  });
  assertEqual(postedA.status, 201, 'T-1201-A settlement post status');
  assertEqual(postedA.body.tripNo, 'T-1201-A', 'T-1201-A settlement trip');
  assertEqual(postedA.body.status, 'settled', 'T-1201-A settlement status');
  assertEqual(postedA.body.posted, true, 'T-1201-A posted');
  assertEqual(postedA.body.varianceState, 'none', 'T-1201-A variance state');
  assertEqual(postedA.body.varianceMinor, 0, 'T-1201-A variance');
  assertEqual(postedA.body.loadedBags, 300, 'T-1201-A loaded');
  assertEqual(postedA.body.soldBags, 270, 'T-1201-A sold');
  assertEqual(postedA.body.returnedBags, 30, 'T-1201-A returned');
  assertEqual(postedA.body.creditBags, 20, 'T-1201-A credit bags');
  assertEqual(postedA.body.damagedBags, 0, 'T-1201-A damaged');
  assertEqual(postedA.body.partialReturnedBags, 2, 'T-1201-A partial returned');
  assertEqual(postedA.body.skippedReturnedBags, 28, 'T-1201-A skipped returned');
  assertEqual(postedA.body.valueLoadedMinor, 360000, 'T-1201-A value loaded');
  assertEqual(postedA.body.cashMinor, 198000, 'T-1201-A cash');
  assertEqual(postedA.body.momoMinor, 102000, 'T-1201-A momo');
  assertEqual(postedA.body.creditMinor, 24000, 'T-1201-A credit');
  assertEqual(postedA.body.unsoldMinor, 36000, 'T-1201-A unsold');
  assertEqual(postedA.body.discountsMinor, 0, 'T-1201-A discounts');
  assertEqual(postedA.body.priceOverridesMinor, 0, 'T-1201-A price overrides');
  assertEqual(postedA.body.taxMinor, 0, 'T-1201-A tax');
  assertEqual(postedA.body.accountedMinor, 360000, 'T-1201-A accounted');
  assertEqual(postedA.body.settledBy, 'Yaw Mensah', 'T-1201-A settled by');
  assertEqual(postedA.body.stops.length, 12, 'T-1201-A stops');
  assertEqual(postedA.body.stops[0].outcome, 'served', 'T-1201-A stop 1 outcome');
  assertEqual(postedA.body.stops[0].creditMinor, 14400, 'T-1201-A stop 1 credit');
  assertEqual(postedA.body.stops[1].outcome, 'partial', 'T-1201-A stop 2 outcome');
  assertEqual(postedA.body.stops[1].returnedBags, 2, 'T-1201-A stop 2 returned');
  assertEqual(postedA.body.stops[1].batches.length, 1, 'T-1201-A stop 2 batches');
  assertEqual(postedA.body.stops[11].outcome, 'skipped', 'T-1201-A stop 12 outcome');
  assertEqual(postedA.body.stops[11].returnedBags, 28, 'T-1201-A stop 12 returned');
  assertEqual(postedA.body.stops[11].skipReason, 'shop_closed', 'T-1201-A skip reason');
  assertEqual(postedA.body.loadBatches.length, 1, 'T-1201-A load batches');
  assertEqual(postedA.body.loadBatches[0].batchCode, 'B-0412-A', 'T-1201-A load batch code');
  assertEqual(postedA.body.loadBatches[0].bags, 300, 'T-1201-A load batch bags');
  assertEqual(findCheck(postedA.body.checks, 'Check · 300 loaded = 270 sold + 30 returned').holds, true,
    'T-1201-A bags check');
  assertEqual(findCheck(postedA.body.checks,
    'Check · 1,980.00 + 1,020.00 + 240.00 + 360.00 = 3,600.00 accounted').holds, true,
  'T-1201-A accounted check');
  const identityA = findCheck(postedA.body.checks,
    'Check · 3,600.00 accounted = 3,600.00 loaded');
  assertEqual(identityA.value, '3,600.00', 'T-1201-A identity value');
  assertEqual(identityA.holds, true, 'T-1201-A identity check');

  const fetchedA = await call(base, settlementRoute('/trips/T-1201-A'), { session: owner });
  assertEqual(fetchedA.status, 200, 'T-1201-A settlement get status');
  assertEqual(fetchedA.body.accountedMinor, 360000, 'T-1201-A get accounted');
  assertEqual(fetchedA.body.stops.length, 12, 'T-1201-A get stops');
  const repeatA = await call(base, settlementRoute('/trips/T-1201-A/post'), {
    method: 'POST',
    session: supervisor,
    csrf: supervisor.csrf,
    body: settlementA(),
  });
  assertState(repeatA, 409, 'Settlement · already posted', 'T-1201-A repeat post');
  console.log('PASS zero-variance settlement T-1201-A and locked document');

  const missingReason = await call(base, settlementRoute('/trips/T-1201-B/post'), {
    method: 'POST',
    session: supervisor,
    csrf: supervisor.csrf,
    body: settlementB(null, null),
  });
  assertState(missingReason, 422, 'Settlement · variance reason required', 'T-1201-B missing reason');
  const stillUnposted = await call(base, settlementRoute('/trips/T-1201-B'), { session: owner });
  assertState(stillUnposted, 404, 'Settlement · not posted', 'T-1201-B refused post leaves no document');

  const postedB = await call(base, settlementRoute('/trips/T-1201-B/post'), {
    method: 'POST',
    session: supervisor,
    csrf: supervisor.csrf,
    body: settlementB(),
  });
  assertEqual(postedB.status, 201, 'T-1201-B settlement post status');
  assertEqual(postedB.body.tripNo, 'T-1201-B', 'T-1201-B settlement trip');
  assertEqual(postedB.body.status, 'variance pending', 'T-1201-B settlement status');
  assertEqual(postedB.body.varianceState, 'pending_approval', 'T-1201-B variance state');
  assertEqual(postedB.body.varianceMinor, -8500, 'T-1201-B signed variance');
  assertEqual(postedB.body.varianceReason, 'cash_short', 'T-1201-B variance reason');
  assertEqual(postedB.body.varianceLabel, 'Cash short', 'T-1201-B variance label');
  assertEqual(postedB.body.approvedBy, null, 'T-1201-B approval deferred to W3-04');
  assertEqual(postedB.body.loadedBags, 220, 'T-1201-B loaded');
  assertEqual(postedB.body.soldBags, 205, 'T-1201-B sold');
  assertEqual(postedB.body.returnedBags, 15, 'T-1201-B returned');
  assertEqual(postedB.body.creditBags, 0, 'T-1201-B credit bags');
  assertEqual(postedB.body.damagedBags, 0, 'T-1201-B damaged');
  assertEqual(postedB.body.partialReturnedBags, 5, 'T-1201-B partial returned');
  assertEqual(postedB.body.skippedReturnedBags, 10, 'T-1201-B skipped returned');
  assertEqual(postedB.body.valueLoadedMinor, 264000, 'T-1201-B value loaded');
  assertEqual(postedB.body.cashMinor, 190000, 'T-1201-B cash');
  assertEqual(postedB.body.momoMinor, 47500, 'T-1201-B momo');
  assertEqual(postedB.body.creditMinor, 0, 'T-1201-B credit');
  assertEqual(postedB.body.unsoldMinor, 18000, 'T-1201-B unsold');
  assertEqual(postedB.body.accountedMinor, 255500, 'T-1201-B accounted');
  assertEqual(postedB.body.riderName, 'Kofi Ansah', 'T-1201-B rider');
  assertEqual(postedB.body.vehiclePlate, 'GT-8832-22', 'T-1201-B vehicle');
  assertEqual(postedB.body.stops.length, 9, 'T-1201-B stops');
  assertEqual(postedB.body.loadBatches.length, 2, 'T-1201-B load batches');
  assertEqual(postedB.body.loadBatches[0].batchCode, 'B-0412-A', 'T-1201-B load batch 1');
  assertEqual(postedB.body.loadBatches[0].bags, 189, 'T-1201-B load batch 1 bags');
  assertEqual(postedB.body.loadBatches[1].batchCode, 'B-0412-B', 'T-1201-B load batch 2');
  assertEqual(postedB.body.loadBatches[1].bags, 31, 'T-1201-B load batch 2 bags');
  const stop8 = postedB.body.stops[7];
  assertEqual(stop8.outcome, 'partial', 'T-1201-B stop 8 outcome');
  assertEqual(stop8.deliveredBags, 35, 'T-1201-B stop 8 delivered');
  assertEqual(stop8.returnedBags, 5, 'T-1201-B stop 8 returned');
  assertEqual(stop8.shortfallMinor, -8500, 'T-1201-B stop 8 signed shortfall');
  assertEqual(stop8.batches.length, 2, 'T-1201-B stop 8 batches');
  assertEqual(stop8.batches[0].batchCode, 'B-0412-A', 'T-1201-B stop 8 first batch');
  assertEqual(stop8.batches[0].deliveredBags, 19, 'T-1201-B stop 8 first batch delivered');
  assertEqual(stop8.batches[1].batchCode, 'B-0412-B', 'T-1201-B stop 8 second batch');
  assertEqual(stop8.batches[1].deliveredBags, 16, 'T-1201-B stop 8 second batch delivered');
  assertEqual(stop8.batches[1].returnedBags, 5, 'T-1201-B stop 8 second batch returned');
  const stop9 = postedB.body.stops[8];
  assertEqual(stop9.outcome, 'skipped', 'T-1201-B stop 9 outcome');
  assertEqual(stop9.skipReason, 'owner_absent', 'T-1201-B stop 9 skip reason');
  assertEqual(stop9.batches.length, 1, 'T-1201-B stop 9 batches');
  assertEqual(stop9.batches[0].batchCode, 'B-0412-B', 'T-1201-B stop 9 batch');
  assertEqual(stop9.batches[0].returnedBags, 10, 'T-1201-B stop 9 batch returned');
  assertEqual(findCheck(postedB.body.checks, 'Check · 220 loaded = 205 sold + 15 returned').holds, true,
    'T-1201-B bags check');
  const identityB = findCheck(postedB.body.checks,
    'Check · 2,555.00 accounted + 85.00 short = 2,640.00 loaded');
  assertEqual(identityB.value, '2,640.00', 'T-1201-B identity value');
  assertEqual(identityB.holds, true, 'T-1201-B identity check');
  console.log('PASS signed variance T-1201-B and no-netting money identity');

  const daily = await call(base, dispatchRoute('/daily?date=2026-12-01'), { session: owner });
  assertEqual(daily.status, 200, 'daily after settlement status');
  assertEqual(daily.body.rows.length, 2, 'daily rows after settlement');
  const tripA = daily.body.rows[0];
  assertEqual(tripA.tripNo, 'T-1201-A', 'daily T-1201-A trip');
  assertEqual(tripA.status, 'settled', 'daily T-1201-A status');
  assertEqual(tripA.cashMinor, 198000, 'daily T-1201-A cash');
  assertEqual(tripA.momoMinor, 102000, 'daily T-1201-A momo');
  assertEqual(tripA.creditMinor, 24000, 'daily T-1201-A credit');
  assertEqual(tripA.varianceMinor, 0, 'daily T-1201-A variance');
  const tripB = daily.body.rows[1];
  assertEqual(tripB.tripNo, 'T-1201-B', 'daily T-1201-B trip');
  assertEqual(tripB.status, 'variance pending', 'daily T-1201-B status');
  assertEqual(tripB.cashMinor, 190000, 'daily T-1201-B cash');
  assertEqual(tripB.momoMinor, 47500, 'daily T-1201-B momo');
  assertEqual(tripB.creditMinor, 0, 'daily T-1201-B credit');
  assertEqual(tripB.varianceMinor, -8500, 'daily T-1201-B variance');
  assertEqual(daily.body.cashMinor, 388000, 'daily cash total');
  assertEqual(daily.body.momoMinor, 149500, 'daily momo total');
  assertEqual(daily.body.creditMinor, 24000, 'daily credit total');
  assertEqual(daily.body.varianceMinor, -8500, 'daily variance total');
  assertEqual(findCheck(daily.body.checks, 'Check · 19 served + 2 skipped = 21 stops').holds, true,
    'daily stops check after settlement');
  assertEqual(findCheck(daily.body.checks, 'Check · 475 delivered + 45 returned = 520 loaded').holds, true,
    'daily bags check after settlement');
  console.log('PASS daily dispatch projects posted cash, MoMo, credit and signed variance');

  const health = await call(base, tenantRoute('/health'));
  assertEqual(health.status, 200, 'tenant health status');
  assertEqual(health.body.schema.applied, 29, 'schema applied');
  assertEqual(health.body.schema.pending, 0, 'schema pending');
  assertEqual(health.body.schema.latest, '0029 · ops request errors', 'schema latest');
  assertEqual(health.body.storage.tables, 97, 'schema tables');
  console.log(
    `PASS settlement health · schema ${health.body.schema.applied}/${health.body.schema.pending}`
      + ` · ${health.body.storage.tables} tables`
      + ` · SQLite ${Math.round(health.body.storage.sqliteBytes / 1024)} KB`,
  );
  console.log('SETTLEMENT SMOKE PASS');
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
