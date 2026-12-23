#!/usr/bin/env node
// W3-02 runtime smoke: daily dispatch, 19 of 21 stops served, loaded/delivered/
// returned arithmetic and the batch delivery list through a fresh local workerd.
//
// Usage:
//   node scripts/smoke-dispatch-day.mjs
//   CHIGA_DISPATCH_DAY_URL=http://127.0.0.1:8799 node scripts/smoke-dispatch-day.mjs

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

const FRAME_STOPS = [
  ['C-001', 'Maame Serwaa Provisions', 25],
  ['C-002', 'Golden Spoon Chop Bar', 28],
  ['C-003', 'Kiosk Ama', 20],
  ['C-004', 'Market Stall 14', 24],
  ['C-005', 'Nii Armah Provisions', 12],
  ['C-006', 'Sister Efua', 10],
  ['C-007', 'Tema Station Kiosk', 30],
  ['C-008', 'Alhaji Fuseini', 25],
  ['C-009', 'Mama Adjei', 20],
  ['C-010', 'Official Town Shop', 40],
  ['C-011', 'Zongo Junction Store', 36],
  ['C-012', 'Community 22 Kiosk', 30],
];

const AFIENYA_STOPS = [
  ['C-013', 'Sebrepor Cold Store', 30],
  ['C-014', 'Kwame Asare', 25],
  ['C-015', 'Afienya Junction Shop', 20],
  ['C-016', 'Michel Camp Canteen', 35],
  ['C-017', 'Gbetsile Kiosk', 25],
  ['C-018', 'Katamanso Store', 20],
  ['C-019', 'Oyibi Market Stall', 15],
  ['C-020', 'Adjei Kojo Provisions', 19],
  ['C-021', 'Doryumu Junction Kiosk', 31],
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

function documentRef(prefix, sequence) {
  return `${prefix}${String(sequence).padStart(2, '0')}`;
}

async function main() {
  let base = process.env.CHIGA_DISPATCH_DAY_URL?.replace(/\/$/, '') ?? null;
  if (!base) {
    const port = await freePort();
    persistDir = await mkdtemp(path.join(tmpdir(), 'chiga-dispatch-day-smoke-'));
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

  const anonymousDaily = await call(base, dispatchRoute('/daily?date=2026-12-01'));
  assertState(anonymousDaily, 401, 'Session · signed out', 'anonymous daily');
  const anonymousList = await call(base, dispatchRoute('/delivery-list/B-0412-A'));
  assertState(anonymousList, 401, 'Session · signed out', 'anonymous delivery list');

  const ownerSignIn = await call(base, tenantRoute('/access/sessions'), {
    method: 'POST',
    body: { login: OWNER_LOGIN, password: OWNER_PASSWORD },
  });
  assertEqual(ownerSignIn.status, 200, 'owner sign-in status');
  const owner = toSession(ownerSignIn, 'owner sign-in');
  assert(owner.body.permissions.includes('Dispatch.Summary.Read'), 'owner dispatch summary read');
  assert(owner.body.permissions.includes('Production.Batches.Read'), 'owner batches read');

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

  for (const [code, name] of [...FRAME_STOPS, ...AFIENYA_STOPS]) {
    const made = await call(base, dispatchRoute('/customers'), {
      method: 'POST',
      session: owner,
      csrf: owner.csrf,
      body: customerBody(code, name, 100000),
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
  for (const [name, weekday, riderCode, plate, stops] of [
    ['ASH-01 Ashaiman', 'tuesday', 'R-001', 'GT-4521-24', FRAME_STOPS],
    ['ASH-02 Afienya', 'tuesday', 'R-002', 'GT-8832-22', AFIENYA_STOPS],
  ]) {
    const route = await call(base, dispatchRoute('/routes'), {
      method: 'POST',
      session: owner,
      csrf: owner.csrf,
      body: {
        name,
        weekday,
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
  assert(!qa.body.permissions.includes('Dispatch.Summary.Read'),
    'qa must not hold Dispatch.Summary.Read');
  const qaDaily = await call(base, dispatchRoute('/daily?date=2026-12-01'), { session: qa });
  assertState(qaDaily, 403, 'Access · not permitted', 'qa daily');
  console.log('PASS daily dispatch auth and role gates');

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
      stops: [{ customerCode: 'C-001', creditBags: 20 }],
    },
  });
  assertEqual(loadOutA.status, 201, 'T-1201-A load-out status');
  assertEqual(loadOutA.body.status, 'ready', 'T-1201-A ready');
  assertEqual(loadOutA.body.routeVersion, 1, 'T-1201-A route version');
  assertEqual(loadOutA.body.riderName, 'Musah Ibrahim', 'T-1201-A rider');
  assertEqual(loadOutA.body.vehiclePlate, 'GT-4521-24', 'T-1201-A vehicle');
  assertEqual(loadOutA.body.plannedBags, 300, 'T-1201-A planned bags');
  assertEqual(loadOutA.body.creditBags, 20, 'T-1201-A credit bags');
  assertEqual(loadOutA.body.creditMinor, 24000, 'T-1201-A credit');
  assertEqual(loadOutA.body.totalValueMinor, 360000, 'T-1201-A value');
  assertEqual(loadOutA.body.batches.length, 1, 'T-1201-A batches');
  assertEqual(loadOutA.body.batches[0].batchCode, 'B-0412-A', 'T-1201-A batch code');
  assertEqual(loadOutA.body.batches[0].bags, 300, 'T-1201-A batch bags');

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
  assertEqual(loadOutB.body.status, 'ready', 'T-1201-B ready');
  assertEqual(loadOutB.body.riderName, 'Kofi Ansah', 'T-1201-B rider');
  assertEqual(loadOutB.body.vehiclePlate, 'GT-8832-22', 'T-1201-B vehicle');
  assertEqual(loadOutB.body.plannedBags, 220, 'T-1201-B planned bags');
  assertEqual(loadOutB.body.batches.length, 2, 'T-1201-B FEFO batches');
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
  console.log('PASS two loaded trips with FEFO batch split');

  async function allocate(batchCode, body) {
    const response = await call(
      base,
      productionRoute(`/batches/${encodeURIComponent(batchCode)}/allocations`),
      {
        method: 'POST',
        session: supervisor,
        csrf: supervisor.csrf,
        body,
      },
    );
    assertEqual(response.status, 201, `allocation ${batchCode} ${body.kind} ${body.tripNo}/${body.stopSeq}`);
    return response.body;
  }

  for (let index = 0; index < 11; index += 1) {
    const [code, , bags] = FRAME_STOPS[index];
    await allocate('B-0412-A', {
      kind: 'delivered',
      bags,
      tripNo: 'T-1201-A',
      stopSeq: index + 1,
      customerCode: code,
      vehiclePlate: 'GT-4521-24',
      riderName: 'Musah Ibrahim',
      documents: documentRef('SR-1201-A', index + 1),
      valueMinor: bags * 1200,
      occurredOn: '2026-12-02',
    });
  }
  await allocate('B-0412-A', {
    kind: 'unsold_return',
    bags: 30,
    tripNo: 'T-1201-A',
    stopSeq: 12,
    customerCode: 'C-012',
    vehiclePlate: 'GT-4521-24',
    riderName: 'Musah Ibrahim',
    occurredOn: '2026-12-02',
  });
  for (let index = 0; index < 8; index += 1) {
    const [code, , bags] = AFIENYA_STOPS[index];
    await allocate('B-0412-A', {
      kind: 'delivered',
      bags,
      tripNo: 'T-1201-B',
      stopSeq: index + 1,
      customerCode: code,
      vehiclePlate: 'GT-8832-22',
      riderName: 'Kofi Ansah',
      documents: documentRef('SR-1201-B', index + 1),
      valueMinor: bags * 1200,
      occurredOn: '2026-12-02',
    });
  }
  await allocate('B-0412-B', {
    kind: 'delivered',
    bags: 16,
    tripNo: 'T-1201-B',
    stopSeq: 1,
    customerCode: 'C-013',
    vehiclePlate: 'GT-8832-22',
    riderName: 'Kofi Ansah',
    documents: 'SR-1201-B09',
    valueMinor: 16 * 1200,
    occurredOn: '2026-12-02',
  });
  await allocate('B-0412-B', {
    kind: 'unsold_return',
    bags: 15,
    tripNo: 'T-1201-B',
    stopSeq: 9,
    customerCode: 'C-021',
    vehiclePlate: 'GT-8832-22',
    riderName: 'Kofi Ansah',
    occurredOn: '2026-12-02',
  });

  const badDate = await call(base, dispatchRoute('/daily?date=nope'), { session: owner });
  assertState(badDate, 422, 'Dispatch · date invalid', 'bad daily date');
  const missingBatch = await call(base, dispatchRoute('/delivery-list/B-9999'), { session: owner });
  assertState(missingBatch, 404, 'Batch · not found', 'missing batch delivery list');

  const daily = await call(base, dispatchRoute('/daily?date=2026-12-01'), { session: owner });
  assertEqual(daily.status, 200, 'daily status');
  assertEqual(daily.body.businessDate, '2026-12-01', 'daily business date');
  assertEqual(daily.body.trips, 2, 'daily trips');
  assertEqual(daily.body.vehiclesActive, 2, 'daily vehicles');
  assertEqual(daily.body.stopsPlanned, 21, 'daily stops planned');
  assertEqual(daily.body.stopsServed, 19, 'daily stops served');
  assertEqual(daily.body.stopsSkipped, 2, 'daily stops skipped');
  assertEqual(daily.body.bagsLoaded, 520, 'daily loaded');
  assertEqual(daily.body.bagsDelivered, 475, 'daily delivered');
  assertEqual(daily.body.bagsReturned, 45, 'daily returned');
  assertEqual(daily.body.valueLoadedMinor, 624000, 'daily value loaded');
  assertEqual(daily.body.cashMinor, 0, 'daily cash pending settlement');
  assertEqual(daily.body.momoMinor, 0, 'daily momo pending settlement');
  assertEqual(daily.body.creditMinor, 24000, 'daily credit');
  assertEqual(daily.body.varianceMinor, 0, 'daily variance pending settlement');
  assertEqual(daily.body.rows.length, 2, 'daily rows');

  const tripA = daily.body.rows[0];
  assertEqual(tripA.tripNo, 'T-1201-A', 'T-1201-A row trip');
  assertEqual(tripA.rider, 'Musah Ibrahim', 'T-1201-A row rider');
  assertEqual(tripA.vehicle, 'GT-4521-24', 'T-1201-A row vehicle');
  assertEqual(tripA.routeName, 'ASH-01 Ashaiman', 'T-1201-A row route');
  assertEqual(tripA.routeVersion, 1, 'T-1201-A row route version');
  assertEqual(tripA.status, 'loaded', 'T-1201-A row status');
  assertEqual(tripA.stopsPlanned, 12, 'T-1201-A row planned stops');
  assertEqual(tripA.stopsServed, 11, 'T-1201-A row served stops');
  assertEqual(tripA.stopsSkipped, 1, 'T-1201-A row skipped stops');
  assertEqual(tripA.loaded, 300, 'T-1201-A row loaded');
  assertEqual(tripA.delivered, 270, 'T-1201-A row delivered');
  assertEqual(tripA.returned, 30, 'T-1201-A row returned');
  assertEqual(tripA.valueLoadedMinor, 360000, 'T-1201-A row value');
  assertEqual(tripA.creditMinor, 24000, 'T-1201-A row credit');

  const tripB = daily.body.rows[1];
  assertEqual(tripB.tripNo, 'T-1201-B', 'T-1201-B row trip');
  assertEqual(tripB.rider, 'Kofi Ansah', 'T-1201-B row rider');
  assertEqual(tripB.vehicle, 'GT-8832-22', 'T-1201-B row vehicle');
  assertEqual(tripB.routeName, 'ASH-02 Afienya', 'T-1201-B row route');
  assertEqual(tripB.stopsPlanned, 9, 'T-1201-B row planned stops');
  assertEqual(tripB.stopsServed, 8, 'T-1201-B row served stops');
  assertEqual(tripB.stopsSkipped, 1, 'T-1201-B row skipped stops');
  assertEqual(tripB.loaded, 220, 'T-1201-B row loaded');
  assertEqual(tripB.delivered, 205, 'T-1201-B row delivered');
  assertEqual(tripB.returned, 15, 'T-1201-B row returned');
  assertEqual(tripB.valueLoadedMinor, 264000, 'T-1201-B row value');
  assertEqual(tripB.creditMinor, 0, 'T-1201-B row credit');

  assertEqual(findCheck(daily.body.checks, 'Check · 19 served + 2 skipped = 21 stops').holds, true,
    'daily stops check');
  assertEqual(findCheck(daily.body.checks, 'Check · 475 delivered + 45 returned = 520 loaded').holds, true,
    'daily bags check');
  const tripsCheck = findCheck(daily.body.checks, 'Check · 2 trips · 520 bags loaded');
  assertEqual(tripsCheck.value, '520', 'daily trips check value');
  assertEqual(tripsCheck.holds, true, 'daily trips check');
  console.log('PASS daily dispatch 19 of 21 stops and loaded/delivered/returned arithmetic');

  const deliveryList = await call(base, dispatchRoute('/delivery-list/B-0412-A'), { session: owner });
  assertEqual(deliveryList.status, 200, 'delivery list status');
  assertEqual(deliveryList.body.batchCode, 'B-0412-A', 'delivery list batch');
  assertEqual(deliveryList.body.runNo, 'R-0411', 'delivery list run');
  assertEqual(deliveryList.body.productName, 'Sachet water · bag', 'delivery list product');
  assertEqual(deliveryList.body.expiryDate, batchA.expiryDate, 'delivery list expiry');
  assertEqual(deliveryList.body.deliveredBags, 459, 'delivery list delivered bags');
  assertEqual(deliveryList.body.customers, 19, 'delivery list customers');
  assertEqual(deliveryList.body.recallNo, null, 'delivery list no recall');
  assertEqual(deliveryList.body.purpose, 'Distribution record', 'delivery list purpose');
  assertEqual(deliveryList.body.generatedBy, 'Ama Mensah', 'delivery list generated by');
  assertEqual(deliveryList.body.rows.length, 19, 'delivery list rows');
  assertEqual(deliveryList.body.totals.customers, 19, 'delivery list total customers');
  assertEqual(deliveryList.body.totals.trips, 2, 'delivery list total trips');
  assertEqual(deliveryList.body.totals.vehicles, 2, 'delivery list total vehicles');
  assertEqual(deliveryList.body.totals.bags, 459, 'delivery list total bags');
  assertEqual(deliveryList.body.totals.documents, 19, 'delivery list total documents');

  const first = deliveryList.body.rows[0];
  assertEqual(first.sequence, 1, 'first delivery row sequence');
  assertEqual(first.customerCode, 'C-001', 'first delivery row code');
  assertEqual(first.customerName, 'Maame Serwaa Provisions', 'first delivery row customer');
  assertEqual(first.routeName, 'ASH-01 Ashaiman', 'first delivery row route');
  assertEqual(first.tripNo, 'T-1201-A', 'first delivery row trip');
  assertEqual(first.vehiclePlate, 'GT-4521-24', 'first delivery row vehicle');
  assertEqual(first.riderName, 'Musah Ibrahim', 'first delivery row rider');
  assertEqual(first.occurredOn, '2026-12-02', 'first delivery row date');
  assertEqual(first.bags, 25, 'first delivery row bags');
  assertEqual(first.documents, 'SR-1201-A01', 'first delivery row document');

  const last = deliveryList.body.rows[18];
  assertEqual(last.sequence, 19, 'last delivery row sequence');
  assertEqual(last.customerCode, 'C-020', 'last delivery row code');
  assertEqual(last.customerName, 'Adjei Kojo Provisions', 'last delivery row customer');
  assertEqual(last.routeName, 'ASH-02 Afienya', 'last delivery row route');
  assertEqual(last.tripNo, 'T-1201-B', 'last delivery row trip');
  assertEqual(last.vehiclePlate, 'GT-8832-22', 'last delivery row vehicle');
  assertEqual(last.riderName, 'Kofi Ansah', 'last delivery row rider');
  assertEqual(last.bags, 19, 'last delivery row bags');
  assertEqual(last.documents, 'SR-1201-B08', 'last delivery row document');

  assertEqual(findCheck(deliveryList.body.checks, 'Check · 459 bags listed = 459 delivered').holds, true,
    'delivery list bags check');
  const documentsCheck = findCheck(deliveryList.body.checks, 'Check · 19 documents = 19 served stops');
  assertEqual(documentsCheck.value, '19', 'delivery list documents check value');
  assertEqual(documentsCheck.holds, true, 'delivery list documents check');
  console.log('PASS batch delivery list 459 bags to 19 customers and tie-out checks');

  const raised = await call(base, productionRoute('/batches/B-0412-A/recalls'), {
    method: 'POST',
    session: qa,
    csrf: qa.csrf,
    body: { reason: 'Coliform after release' },
  });
  assertEqual(raised.status, 201, 'recall status');
  assertEqual(raised.body.recallNo, 'RC-0001', 'recall number');
  const recalledList = await call(base, dispatchRoute('/delivery-list/B-0412-A'), { session: owner });
  assertEqual(recalledList.status, 200, 'recalled delivery list status');
  assertEqual(recalledList.body.recallNo, 'RC-0001', 'recalled delivery list number');
  assertEqual(recalledList.body.purpose, 'Recall · RC-0001', 'recalled delivery list purpose');
  assertEqual(recalledList.body.rows.length, 19, 'recalled delivery list rows');
  assertEqual(recalledList.body.totals.bags, 459, 'recalled delivery list bags');
  console.log('PASS delivery list recall purpose');

  const health = await call(base, tenantRoute('/health'));
  assertEqual(health.status, 200, 'tenant health status');
  assertEqual(health.body.schema.applied, 29, 'schema applied');
  assertEqual(health.body.schema.pending, 0, 'schema pending');
  assertEqual(health.body.schema.latest, '0029 · ops request errors', 'schema latest');
  assertEqual(health.body.storage.tables, 97, 'schema tables');
  console.log(
    `PASS dispatch day health · schema ${health.body.schema.applied}/${health.body.schema.pending}`
      + ` · ${health.body.storage.tables} tables`
      + ` · SQLite ${Math.round(health.body.storage.sqliteBytes / 1024)} KB`,
  );
  console.log('DISPATCH DAY SMOKE PASS');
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
