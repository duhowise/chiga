#!/usr/bin/env node
// W3-04 runtime smoke: credit-override approve/decline, load-out projection,
// self-approval refusal, variance resolution as charged/written_off/resolved,
// append-only decisions and daily status projection.
//
// Usage:
//   node scripts/smoke-approvals.mjs
//   CHIGA_APPROVALS_URL=http://127.0.0.1:8799 node scripts/smoke-approvals.mjs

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

function approvalRoute(suffix = '') {
  return tenantRoute(`/approvals${suffix}`);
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

function findCheck(checks, label) {
  const check = checks.find((item) => item.label === label);
  assert(check, `missing check ${label} in ${JSON.stringify(checks.map((item) => item.label))}`);
  return check;
}

async function main() {
  let base = process.env.CHIGA_APPROVALS_URL?.replace(/\/$/, '') ?? null;
  if (!base) {
    const port = await freePort();
    persistDir = await mkdtemp(path.join(tmpdir(), 'chiga-approvals-smoke-'));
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

  const anonymous = await call(base, approvalRoute());
  assertState(anonymous, 401, 'Session · signed out', 'anonymous approvals');
  const ownerSignIn = await call(base, tenantRoute('/access/sessions'), {
    method: 'POST',
    body: { login: OWNER_LOGIN, password: OWNER_PASSWORD },
  });
  assertEqual(ownerSignIn.status, 200, 'owner sign-in status');
  const owner = toSession(ownerSignIn, 'owner sign-in');
  assert(owner.body.permissions.includes('Approvals.Read'), 'owner approvals read');
  assert(owner.body.permissions.includes('Dispatch.CreditOverride.Decide'), 'owner credit decide');
  assert(owner.body.permissions.includes('Settlement.Variance.Approve'), 'owner variance approve');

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

  for (const [code, name, limit] of [
    ['C-001', 'Maame Serwaa Provisions', 20000],
    ['C-003', 'Kiosk Ama', 1000],
  ]) {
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
      stops: [
        { customerCode: 'C-001', defaultBags: 25 },
        { customerCode: 'C-003', defaultBags: 10 },
      ],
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
    const session = toSession(signedIn, `${role} sign-in`);
    session.userId = user.body.id;
    return session;
  }

  let supervisor = await createRoleUser(
    'Yaw Mensah', SUPERVISOR_LOGIN, SUPERVISOR_PASSWORD, 'supervisor');
  const qa = await createRoleUser('Auntie Akos', QA_LOGIN, QA_PASSWORD, 'qa');
  const qaApprovals = await call(base, approvalRoute(), { session: qa });
  assertState(qaApprovals, 403, 'Access · not permitted', 'qa approvals');
  console.log('PASS approvals auth and role gates');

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
  const cost = await call(base, productionRoute('/runs/R-0411/cost-lines'), {
    method: 'POST',
    session: supervisor,
    csrf: supervisor.csrf,
    body: { kind: 'other', quantity: 1, unit: 'lump_sum', rateMinor: 50000, currency: 'GHS' },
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
    body: releaseBody('LAB-2026-1201-01'),
  });
  assertEqual(released.status, 201, 'release status');

  const loadOutA = await call(base, dispatchRoute('/load-outs'), {
    method: 'POST',
    session: supervisor,
    csrf: supervisor.csrf,
    body: {
      tripNo: 'T-1201-A',
      businessDate: '2026-12-01',
      routeName: 'ASH-01 Ashaiman',
      stops: [
        { customerCode: 'C-001', creditBags: 12, creditRequestBags: 13 },
        { customerCode: 'C-003', plannedBags: 0, creditBags: 0, creditRequestBags: 0 },
      ],
    },
  });
  assertEqual(loadOutA.status, 201, 'T-1201-A load-out status');
  assertEqual(loadOutA.body.status, 'pending_approval', 'T-1201-A pending');
  assertEqual(loadOutA.body.plannedBags, 25, 'T-1201-A planned');
  assertEqual(loadOutA.body.creditBags, 12, 'T-1201-A credit bags');
  assertEqual(loadOutA.body.creditMinor, 14400, 'T-1201-A credit');
  assertEqual(loadOutA.body.blockedBags, 13, 'T-1201-A blocked bags');
  assertEqual(loadOutA.body.blockedMinor, 15600, 'T-1201-A blocked');
  assertEqual(loadOutA.body.creditRequests.length, 1, 'T-1201-A requests');
  assertEqual(loadOutA.body.creditRequests[0].requestNo, 'CR-0001', 'CR-0001 number');

  const loadOutB = await call(base, dispatchRoute('/load-outs'), {
    method: 'POST',
    session: supervisor,
    csrf: supervisor.csrf,
    body: {
      tripNo: 'T-1201-B',
      businessDate: '2026-12-01',
      routeName: 'ASH-01 Ashaiman',
      stops: [
        { customerCode: 'C-001', plannedBags: 0, creditBags: 0, creditRequestBags: 0 },
        { customerCode: 'C-003', plannedBags: 10, creditBags: 0, creditRequestBags: 1 },
      ],
    },
  });
  assertEqual(loadOutB.status, 201, 'T-1201-B load-out status');
  assertEqual(loadOutB.body.status, 'pending_approval', 'T-1201-B pending');
  assertEqual(loadOutB.body.blockedBags, 1, 'T-1201-B blocked bags');
  assertEqual(loadOutB.body.creditRequests[0].requestNo, 'CR-0002', 'CR-0002 number');
  console.log('PASS pending credit requests CR-0001 and CR-0002');

  const listBefore = await call(base, approvalRoute(), { session: owner });
  assertEqual(listBefore.status, 200, 'approvals list status');
  assertEqual(listBefore.body.pending, 2, 'approvals pending');
  assertEqual(listBefore.body.held, 2, 'approvals held');
  assertEqual(listBefore.body.items.length, 2, 'approvals items');
  const firstItem = listBefore.body.items[0];
  assertEqual(firstItem.kind, 'credit_override', 'first item kind');
  assertEqual(firstItem.reference, 'CR-0001', 'first item reference');
  assertEqual(firstItem.title, 'Credit override · Maame Serwaa Provisions', 'first item title');
  assertEqual(firstItem.detail, '13 bags · 100.00 over the limit', 'first item detail');
  assert(firstItem.askedBy.startsWith('Yaw Mensah · '), 'first item asked by');
  assertEqual(firstItem.amountMinor, 15600, 'first item amount');
  assertEqual(firstItem.limitMinor, 20000, 'first item limit');
  assertEqual(firstItem.overLimitMinor, 10000, 'first item over limit');
  assertEqual(findCheck(listBefore.body.checks,
    'Check · 2 waiting + 0 decided = 2 requests').holds, true, 'approvals count check');

  const noCsrf = await call(base, approvalRoute('/credit/CR-0001/decision'), {
    method: 'POST',
    session: owner,
    body: { outcome: 'approve' },
  });
  assertState(noCsrf, 403, 'Access · not permitted', 'credit decision without CSRF');
  const qaDecide = await call(base, approvalRoute('/credit/CR-0001/decision'), {
    method: 'POST',
    session: qa,
    csrf: qa.csrf,
    body: { outcome: 'approve' },
  });
  assertState(qaDecide, 403, 'Access · not permitted', 'qa credit decision');
  const malformed = await call(base, approvalRoute('/credit/CR-0001/decision'), {
    method: 'POST',
    session: owner,
    csrf: owner.csrf,
    body: '{',
  });
  assertState(malformed, 400, 'Approval · unreadable', 'malformed decision');

  const approved = await call(base, approvalRoute('/credit/CR-0001/decision'), {
    method: 'POST',
    session: owner,
    csrf: owner.csrf,
    body: { outcome: 'approve' },
  });
  assertEqual(approved.status, 201, 'CR-0001 approve status');
  assertEqual(approved.body.decisionNo, 'AD-0001', 'AD-0001 number');
  assertEqual(approved.body.kind, 'credit_override', 'AD-0001 kind');
  assertEqual(approved.body.outcome, 'approved', 'AD-0001 outcome');
  assertEqual(approved.body.effect, 'cash at the stop', 'AD-0001 effect');
  assertEqual(approved.body.overrideUsed, true, 'AD-0001 override used');
  assertEqual(approved.body.limitMinor, 20000, 'AD-0001 limit');
  assertEqual(approved.body.headroomMinor, 5600, 'AD-0001 headroom');
  assertEqual(approved.body.overLimitMinor, 10000, 'AD-0001 over limit');
  assertEqual(findCheck(approved.body.checks,
    'Check · 156.00 − 56.00 = 100.00 over limit').holds, true, 'AD-0001 over check');
  assertEqual(findCheck(approved.body.checks,
    'Check · limit 200.00 unchanged').holds, true, 'AD-0001 limit check');

  const loadAfterApprove = await call(base, dispatchRoute('/load-outs/T-1201-A'), { session: owner });
  assertEqual(loadAfterApprove.status, 200, 'T-1201-A after approve status');
  assertEqual(loadAfterApprove.body.status, 'ready', 'T-1201-A ready');
  assertEqual(loadAfterApprove.body.confirmable, true, 'T-1201-A confirmable');
  assertEqual(loadAfterApprove.body.blockedBags, 0, 'T-1201-A blocked cleared');
  assertEqual(loadAfterApprove.body.cashBags, 13, 'T-1201-A cash bags');
  assertEqual(loadAfterApprove.body.cashMinor, 15600, 'T-1201-A cash');
  assertEqual(loadAfterApprove.body.stops[0].gateStatus, 'approved', 'T-1201-A stop gate');
  assertEqual(loadAfterApprove.body.stops[0].pendingRequestNo, null, 'T-1201-A pending cleared');
  assertEqual(loadAfterApprove.body.creditRequests[0].status, 'approved', 'CR-0001 status');
  assertEqual(findCheck(loadAfterApprove.body.checks,
    'Check 144.00 + 156.00 = 300.00 · 25 bags').holds, true, 'T-1201-A value check');
  const confirmed = await call(base, dispatchRoute('/load-outs/T-1201-A/confirm'), {
    method: 'POST',
    session: supervisor,
    csrf: supervisor.csrf,
  });
  assertEqual(confirmed.status, 200, 'T-1201-A confirm status');
  assertEqual(confirmed.body.status, 'loaded', 'T-1201-A loaded');
  console.log('PASS credit override AD-0001 approved and load-out confirmed');

  const declineMissing = await call(base, approvalRoute('/credit/CR-0002/decision'), {
    method: 'POST',
    session: owner,
    csrf: owner.csrf,
    body: { outcome: 'decline' },
  });
  assertState(declineMissing, 422, 'Approval · reason required', 'decline without reason');
  const declined = await call(base, approvalRoute('/credit/CR-0002/decision'), {
    method: 'POST',
    session: owner,
    csrf: owner.csrf,
    body: { outcome: 'decline', reason: 'Unpaid invoice' },
  });
  assertEqual(declined.status, 201, 'CR-0002 decline status');
  assertEqual(declined.body.decisionNo, 'AD-0002', 'AD-0002 number');
  assertEqual(declined.body.outcome, 'declined', 'AD-0002 outcome');
  assertEqual(declined.body.reason, 'Unpaid invoice', 'AD-0002 reason');
  assertEqual(declined.body.overrideUsed, false, 'AD-0002 override used');
  assertEqual(declined.body.limitMinor, 1000, 'AD-0002 limit');
  assertEqual(declined.body.headroomMinor, 1000, 'AD-0002 headroom');
  assertEqual(declined.body.overLimitMinor, 200, 'AD-0002 over limit');
  const decisionGet = await call(base, approvalRoute('/decisions/AD-0002'), { session: owner });
  assertEqual(decisionGet.status, 200, 'AD-0002 get status');
  assertEqual(decisionGet.body.reason, 'Unpaid invoice', 'AD-0002 get reason');
  const missingDecision = await call(base, approvalRoute('/decisions/AD-9999'), { session: owner });
  assertState(missingDecision, 404, 'Approval · not found', 'missing decision');
  const loadAfterDecline = await call(base, dispatchRoute('/load-outs/T-1201-B'), { session: owner });
  assertEqual(loadAfterDecline.body.status, 'ready', 'T-1201-B ready after decline');
  assertEqual(loadAfterDecline.body.blockedBags, 0, 'T-1201-B blocked cleared');
  assertEqual(loadAfterDecline.body.cashBags, 10, 'T-1201-B cash bags');
  assertEqual(loadAfterDecline.body.cashMinor, 12000, 'T-1201-B cash');
  assertEqual(loadAfterDecline.body.stops[1].gateStatus, 'cash_at_stop', 'T-1201-B stop gate');
  assertEqual(loadAfterDecline.body.creditRequests[0].status, 'declined', 'CR-0002 status');
  const repeatDecision = await call(base, approvalRoute('/credit/CR-0002/decision'), {
    method: 'POST',
    session: owner,
    csrf: owner.csrf,
    body: { outcome: 'approve' },
  });
  assertState(repeatDecision, 409, 'Approval · already decided', 'repeat decision');
  console.log('PASS credit override AD-0002 declined with limit unchanged');

  const customRole = await call(base, tenantRoute('/access/roles'), {
    method: 'POST',
    session: owner,
    csrf: owner.csrf,
    body: { name: 'credit-approver', description: 'Delegate for self-approval test' },
  });
  assertEqual(customRole.status, 201, 'create credit-approver role');
  const grant = await call(
    base,
    tenantRoute('/access/roles/credit-approver/grants/Dispatch.CreditOverride.Decide'),
    { method: 'PUT', session: owner, csrf: owner.csrf },
  );
  assertEqual(grant.status, 200, 'grant credit decide');
  const assign = await call(
    base,
    tenantRoute(`/access/roles/credit-approver/members/${supervisor.userId}`),
    { method: 'PUT', session: owner, csrf: owner.csrf },
  );
  assertEqual(assign.status, 200, 'assign supervisor to credit-approver');
  const supervisorResign = await call(base, tenantRoute('/access/sessions'), {
    method: 'POST',
    body: { login: SUPERVISOR_LOGIN, password: SUPERVISOR_PASSWORD },
  });
  assertEqual(supervisorResign.status, 200, 'supervisor re-sign-in status');
  supervisor = toSession(supervisorResign, 'supervisor re-sign-in');
  assert(supervisor.body.permissions.includes('Dispatch.CreditOverride.Decide'),
    'supervisor now holds credit decide');
  assert(supervisor.body.permissions.includes('Dispatch.LoadOut.Write'),
    'supervisor still holds load-out write');

  const selfLoadOut = await call(base, dispatchRoute('/load-outs'), {
    method: 'POST',
    session: supervisor,
    csrf: supervisor.csrf,
    body: {
      tripNo: 'T-1201-SELF',
      businessDate: '2026-12-01',
      routeName: 'ASH-01 Ashaiman',
      stops: [
        { customerCode: 'C-001', plannedBags: 25, creditBags: 0, creditRequestBags: 25 },
        { customerCode: 'C-003', plannedBags: 0, creditBags: 0, creditRequestBags: 0 },
      ],
    },
  });
  assertEqual(selfLoadOut.status, 201, 'T-1201-SELF load-out status');
  assertEqual(selfLoadOut.body.status, 'pending_approval', 'T-1201-SELF pending');
  assertEqual(selfLoadOut.body.creditRequests[0].requestNo, 'CR-0003', 'CR-0003 number');
  const selfDecision = await call(base, approvalRoute('/credit/CR-0003/decision'), {
    method: 'POST',
    session: supervisor,
    csrf: supervisor.csrf,
    body: { outcome: 'approve' },
  });
  assertState(selfDecision, 422, 'Approval · self approval', 'self approval refused');
  const stillPending = await call(base, approvalRoute('/decisions/AD-0003'), { session: owner });
  assertState(stillPending, 404, 'Approval · not found', 'self-approval wrote no decision');
  console.log('PASS self-approval refused on CR-0003');

  const allocation = await call(
    base,
    productionRoute('/batches/B-0412-A/allocations'),
    {
      method: 'POST',
      session: supervisor,
      csrf: supervisor.csrf,
      body: {
        kind: 'delivered',
        bags: 25,
        tripNo: 'T-1201-A',
        stopSeq: 1,
        customerCode: 'C-001',
        vehiclePlate: 'GT-4521-24',
        riderName: 'Musah Ibrahim',
        documents: 'SR-1201-A01',
        valueMinor: 30000,
        occurredOn: '2026-12-01',
      },
    },
  );
  assertEqual(allocation.status, 201, 'allocation status');
  const settlement = await call(base, settlementRoute('/trips/T-1201-A/post'), {
    method: 'POST',
    session: supervisor,
    csrf: supervisor.csrf,
    body: {
      varianceReason: 'cash_short',
      varianceNote: 'Collected 120.00 of 300.00 value',
      stops: [
        {
          seq: 1,
          outcome: 'served',
          deliveredBags: 25,
          returnedBags: 0,
          cashMinor: 12000,
          momoMinor: 0,
          creditMinor: 14400,
        },
        {
          seq: 2,
          outcome: 'skipped',
          deliveredBags: 0,
          returnedBags: 0,
          cashMinor: 0,
          momoMinor: 0,
          creditMinor: 0,
          skipReason: 'shop_closed',
        },
      ],
    },
  });
  assertEqual(settlement.status, 201, 'settlement post status');
  assertEqual(settlement.body.varianceMinor, -3600, 'settlement signed variance');
  assertEqual(settlement.body.status, 'variance pending', 'settlement pending status');

  const varianceMissing = await call(base, approvalRoute('/variance/T-1201-A/resolve'), {
    method: 'POST',
    session: owner,
    csrf: owner.csrf,
    body: { resolution: 'charged' },
  });
  assertState(varianceMissing, 422, 'Variance · reason required', 'variance without reason');
  const varianceInvalid = await call(base, approvalRoute('/variance/T-1201-A/resolve'), {
    method: 'POST',
    session: owner,
    csrf: owner.csrf,
    body: { resolution: 'ignore', reason: 'x' },
  });
  assertState(varianceInvalid, 422, 'Variance · resolution invalid', 'invalid resolution');
  const resolved = await call(base, approvalRoute('/variance/T-1201-A/resolve'), {
    method: 'POST',
    session: owner,
    csrf: owner.csrf,
    body: {
      resolution: 'charged',
      reason: 'Recover from the rider',
      note: 'Payroll deduction agreed',
    },
  });
  assertEqual(resolved.status, 201, 'variance resolve status');
  assertEqual(resolved.body.decisionNo, 'AD-0003', 'AD-0003 number');
  assertEqual(resolved.body.kind, 'variance', 'AD-0003 kind');
  assertEqual(resolved.body.subject, 'T-1201-A', 'AD-0003 subject');
  assertEqual(resolved.body.outcome, 'charged', 'AD-0003 outcome');
  assertEqual(resolved.body.effect, 'Charged to the rider', 'AD-0003 effect');
  assertEqual(resolved.body.amountMinor, -3600, 'AD-0003 amount');
  assertEqual(findCheck(resolved.body.checks,
    'Check · −36.00 variance unchanged').holds, true, 'AD-0003 variance check');
  assertEqual(findCheck(resolved.body.checks,
    'Check · 264.00 accounted unchanged').holds, true, 'AD-0003 accounted check');
  const settlementAfter = await call(base, settlementRoute('/trips/T-1201-A'), { session: owner });
  assertEqual(settlementAfter.status, 200, 'settlement after resolve status');
  assertEqual(settlementAfter.body.status, 'variance approved', 'settlement approved status');
  assertEqual(settlementAfter.body.varianceState, 'approved', 'settlement variance state');
  assertEqual(settlementAfter.body.varianceDecisionNo, 'AD-0003', 'settlement decision number');
  assertEqual(settlementAfter.body.resolution, 'charged', 'settlement resolution');
  assertEqual(settlementAfter.body.varianceMinor, -3600, 'settlement variance unchanged');
  assertEqual(settlementAfter.body.accountedMinor, 26400, 'settlement accounted unchanged');
  assertEqual(settlementAfter.body.approvedBy, 'Ama Mensah', 'settlement approved by');
  const daily = await call(base, dispatchRoute('/daily?date=2026-12-01'), { session: owner });
  assertEqual(daily.status, 200, 'daily after resolution status');
  const dailyA = daily.body.rows.find((row) => row.tripNo === 'T-1201-A');
  assert(dailyA, 'daily T-1201-A row');
  assertEqual(dailyA.status, 'variance approved', 'daily T-1201-A status');
  assertEqual(dailyA.varianceMinor, -3600, 'daily T-1201-A variance');
  assertEqual(dailyA.cashMinor, 12000, 'daily T-1201-A cash');
  const repeatResolve = await call(base, approvalRoute('/variance/T-1201-A/resolve'), {
    method: 'POST',
    session: owner,
    csrf: owner.csrf,
    body: { resolution: 'resolved', reason: 'again' },
  });
  assertState(repeatResolve, 409, 'Variance · already resolved', 'repeat resolution');
  console.log('PASS variance resolved AD-0003 as charged without netting');

  const listAfter = await call(base, approvalRoute(), { session: owner });
  assertEqual(listAfter.status, 200, 'final approvals status');
  assertEqual(listAfter.body.pending, 1, 'final pending');
  assertEqual(listAfter.body.decided, 3, 'final decided');
  assertEqual(listAfter.body.held, 1, 'final held');
  const varianceItem = listAfter.body.items.find((item) => item.reference === 'T-1201-A');
  assert(varianceItem, 'final variance item');
  assertEqual(varianceItem.kind, 'variance', 'final variance kind');
  assertEqual(varianceItem.state, 'charged', 'final variance state');
  assertEqual(varianceItem.amountMinor, 3600, 'final variance amount');
  assertEqual(findCheck(listAfter.body.checks,
    'Check · 1 waiting + 3 decided = 4 requests').holds, true, 'final count check');
  console.log('PASS approvals queue reflects decisions and checks hold');

  const health = await call(base, tenantRoute('/health'));
  assertEqual(health.status, 200, 'tenant health status');
  assertEqual(health.body.schema.applied, 29, 'schema applied');
  assertEqual(health.body.schema.pending, 0, 'schema pending');
  assertEqual(health.body.schema.latest, '0029 · ops request errors', 'schema latest');
  assertEqual(health.body.storage.tables, 97, 'schema tables');
  console.log(
    `PASS approvals health · schema ${health.body.schema.applied}/${health.body.schema.pending}`
      + ` · ${health.body.storage.tables} tables`
      + ` · SQLite ${Math.round(health.body.storage.sqliteBytes / 1024)} KB`,
  );
  console.log('APPROVALS SMOKE PASS');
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
