#!/usr/bin/env node
// R-31 runtime smoke: consignment custody (send, settle, return), stock custody
// split, receivables on settlement, aging and refusals through a fresh local workerd.
//
// Usage:
//   node scripts/smoke-consignment.mjs
//   CHIGA_CONSIGNMENT_URL=http://127.0.0.1:8799 node scripts/smoke-consignment.mjs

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
const SHOP_CODE = 'consignment-shop';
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

function productionRoute(suffix = '') {
  return tenantRoute(`/production${suffix}`);
}

function configurationRoute(suffix = '') {
  return tenantRoute(`/configuration${suffix}`);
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
    case 'lot_traceability': return 'MI-1201-1 · FL-2026-118';
    default: return 'measured';
  }
}

function validChecks() {
  return specTests().map((test) => ({
    code: test.code,
    block: test.block,
    outcome: test.block === 'gate' ? 'pass' : 'pending',
    ...(test.block === 'gate' ? { result: gateReading(test.code) } : {}),
  }));
}

function releaseBody() {
  return {
    sampleRef: 'LAB-2026-1201-01',
    sampleTakenAt: '2026-12-01T12:05:00Z',
    qcSpecCode: 'SACHET-01',
    checks: validChecks(),
  };
}

function runBody(runNo, batchCode, machine, shift) {
  return {
    runNo,
    batchCode,
    businessDate: '2026-12-01',
    machine,
    shift,
    operator: 'Yaw Mensah',
    productSku: 'SACHET-BAG',
    waterSource: 'borehole',
    waterDrawnLitres: 7335,
    bagsProduced: 495,
    bagsRejected: 6,
    rejects: [{ code: 'seal_leak', bags: 6 }],
  };
}

function issueBody(runNo, machine) {
  return {
    docNo: `MI-${runNo}`,
    fromLocation: 'depot',
    toLocation: `production:${machine}`,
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

function addDays(dateText, days) {
  const date = new Date(`${dateText}T00:00:00Z`);
  date.setUTCDate(date.getUTCDate() + days);
  return date.toISOString().slice(0, 10);
}

async function main() {
  let base = process.env.CHIGA_CONSIGNMENT_URL?.replace(/\/$/, '') ?? null;
  if (!base) {
    const port = await freePort();
    persistDir = await mkdtemp(path.join(tmpdir(), 'chiga-consignment-smoke-'));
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

  const created = await call(base, '/api/v1/public/onboarding', {
    method: 'POST',
    body: await signupBody(base, call, onboarding()),
  });
  assertEqual(created.status, 201, 'onboarding status');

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
      body: { value, effectiveFrom: '2026-11-01' },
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

  const supervisor = await createRoleUser('Yaw Mensah', SUPERVISOR_LOGIN, SUPERVISOR_PASSWORD, 'supervisor');
  const qa = await createRoleUser('Auntie Akos', QA_LOGIN, QA_PASSWORD, 'qa');
  assert(supervisor.body.permissions.includes('Dispatch.LoadOut.Write'),
    'supervisor holds Dispatch.LoadOut.Write');
  assert(!owner.body.permissions.includes('Dispatch.LoadOut.Write'),
    'owner must not hold Dispatch.LoadOut.Write');
  console.log('PASS consignment role gates');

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

  async function createAndRelease(runNo, batchCode, machine, shift, costLine) {
    const run = await call(base, productionRoute('/runs'), {
      method: 'POST',
      session: supervisor,
      csrf: supervisor.csrf,
      body: runBody(runNo, batchCode, machine, shift),
    });
    assertEqual(run.status, 201, `create ${runNo} status`);
    const issue = await call(base, productionRoute(`/runs/${runNo}/issues`), {
      method: 'POST',
      session: supervisor,
      csrf: supervisor.csrf,
      body: issueBody(runNo, machine),
    });
    assertEqual(issue.status, 201, `issue ${runNo} status`);
    const cost = await call(base, productionRoute(`/runs/${runNo}/cost-lines`), {
      method: 'POST',
      session: supervisor,
      csrf: supervisor.csrf,
      body: { kind: 'other', quantity: 1, unit: 'lump_sum', rateMinor: costLine, currency: 'GHS' },
    });
    assertEqual(cost.status, 201, `cost line ${runNo} status`);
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
      body: releaseBody(),
    });
    assertEqual(released.status, 201, `release ${runNo} status`);
    assertEqual(released.body.status, 'released', `release ${runNo} result`);
    return released.body;
  }

  const release = await createAndRelease('R-0411', 'B-0412-A', 'M-01', 'A', 52740);
  assertEqual(release.expiryDate, addDays(release.decidedAt.slice(0, 10), 90), 'batch expiry');

  const ownerSend = await call(base, tenantRoute('/consignments'), {
    method: 'POST',
    session: owner,
    csrf: owner.csrf,
    body: { businessDate: '2026-12-02', customerCode: 'C-CONS',
      customerName: 'Adenta Distributor', productSku: 'SACHET-BAG', batchCode: 'B-0412-A',
      quantity: 20, unitPriceMinor: 1200, settlementDueDays: 9,
      evidence: 'consignment note 01' },
  });
  assertState(ownerSend, 403, 'Access · not permitted', 'owner consignment send');

  const emptyList = await call(base, tenantRoute('/consignments'), { session: supervisor });
  assertEqual(emptyList.status, 200, 'consignment list status');
  assertEqual(emptyList.body.total, 0, 'consignment list empty');

  const sent = await call(base, tenantRoute('/consignments'), {
    method: 'POST',
    session: supervisor,
    csrf: supervisor.csrf,
    body: { businessDate: '2026-12-02', customerCode: 'C-CONS',
      customerName: 'Adenta Distributor', productSku: 'SACHET-BAG', batchCode: 'B-0412-A',
      quantity: 20, unitPriceMinor: 1200, settlementDueDays: 9,
      evidence: 'consignment note 01' },
  });
  assertEqual(sent.status, 200, 'consignment send status');
  assertEqual(sent.body.consignmentNo, 'CON-0001', 'consignment number');
  assertEqual(sent.body.status, 'open', 'consignment status');
  assertEqual(sent.body.quantityOutstanding, 20, 'consignment outstanding');
  assertEqual(sent.body.valueOutstandingMinor, 24000, 'consignment value');

  const afterSend = await call(base, tenantRoute('/stock/position?date=2026-12-02'), { session: supervisor });
  assertEqual(afterSend.status, 200, 'stock position after send status');
  const sentBatch = afterSend.body.rows.find((row) => row.batchLot === 'B-0412-A');
  assert(sentBatch, 'batch row missing after send');
  assertEqual(sentBatch.quantity, 489, 'batch quantity after send');
  assertEqual(afterSend.body.custody.consignmentBags, 20, 'consignment custody after send');
  assertEqual(afterSend.body.custody.depotBags, 469, 'depot custody after send');

  const debtorsBefore = await call(base, tenantRoute('/receivables/debtors?date=2026-12-02'), { session: owner });
  assertEqual(debtorsBefore.status, 200, 'debtors before status');
  assertEqual(debtorsBefore.body.totalOwedMinor, 0, 'consignment is not a receivable');

  const settled = await call(base, tenantRoute('/consignments/CON-0001/settle'), {
    method: 'POST',
    session: supervisor,
    csrf: supervisor.csrf,
    body: { businessDate: '2026-12-06', quantity: 6, evidence: '6 bags sold' },
  });
  assertEqual(settled.status, 200, 'consignment settle status');
  assertEqual(settled.body.invoiceDocNo, 'CON-0001-S1', 'settlement invoice');
  assertEqual(settled.body.totalMinor, 7200, 'settlement total');
  assertEqual(settled.body.consignment.quantityOutstanding, 14, 'outstanding after settle');

  const debtorsAfter = await call(base, tenantRoute('/receivables/debtors?date=2026-12-06'), { session: owner });
  assertEqual(debtorsAfter.status, 200, 'debtors after status');
  assertEqual(debtorsAfter.body.totalOwedMinor, 7200, 'settled consignment becomes debt');
  assert(debtorsAfter.body.rows.some((row) => row.customerCode === 'C-CONS'), 'consignment customer debt missing');

  const returned = await call(base, tenantRoute('/consignments/CON-0001/return'), {
    method: 'POST',
    session: supervisor,
    csrf: supervisor.csrf,
    body: { businessDate: '2026-12-08', quantity: 4, evidence: '4 unsold returned' },
  });
  assertEqual(returned.status, 200, 'consignment return status');
  assertEqual(returned.body.quantityOutstanding, 10, 'outstanding after return');
  assertEqual(returned.body.status, 'part-settled', 'status after return');

  const afterReturn = await call(base, tenantRoute('/stock/position?date=2026-12-08'), { session: supervisor });
  assertEqual(afterReturn.status, 200, 'stock position after return status');
  const returnedBatch = afterReturn.body.rows.find((row) => row.batchLot === 'B-0412-A');
  assertEqual(returnedBatch.quantity, 483, 'batch quantity after sale');
  assertEqual(afterReturn.body.custody.consignmentBags, 10, 'consignment custody after return');
  assertEqual(afterReturn.body.custody.depotBags, 473, 'depot custody after return');

  const aging = await call(
    base,
    tenantRoute('/consignments/aging?asOf=2026-12-20&customer=C-CONS'),
    { session: supervisor },
  );
  assertEqual(aging.status, 200, 'consignment aging status');
  assertEqual(aging.body.totalQuantity, 10, 'aging quantity');
  assertEqual(aging.body.totalValueMinor, 12000, 'aging value');
  assertEqual(aging.body.rows[0].bucket, '1-30', 'aging bucket');

  const tooMany = await call(base, tenantRoute('/consignments/CON-0001/return'), {
    method: 'POST',
    session: supervisor,
    csrf: supervisor.csrf,
    body: { businessDate: '2026-12-09', quantity: 11, evidence: 'more than outstanding' },
  });
  assertEqual(tooMany.status, 422, 'over-return status');
  assertEqual(tooMany.body.error, 'Consignment · quantity exceeds custody', 'over-return state');

  const list = await call(base, tenantRoute('/consignments?customer=C-CONS'), { session: supervisor });
  assertEqual(list.status, 200, 'consignment list status');
  assertEqual(list.body.total, 1, 'consignment list total');
  assertEqual(list.body.openQuantity, 10, 'consignment open quantity');
  assertEqual(list.body.valueOutstandingMinor, 12000, 'consignment open value');

  const header = await call(base, tenantRoute('/consignments/CON-0001'), { session: supervisor });
  assertEqual(header.status, 200, 'consignment read status');
  assertEqual(header.body.quantitySent, 20, 'consignment sent');
  assertEqual(header.body.quantitySold, 6, 'consignment sold');
  assertEqual(header.body.quantityReturned, 4, 'consignment returned');

  const missing = await call(base, tenantRoute('/consignments/CON-NOPE'), { session: supervisor });
  assertEqual(missing.status, 404, 'consignment missing status');
  assertEqual(missing.body.error, 'Consignment · not found', 'consignment missing state');

  console.log('PASS consignment custody, settlement, return, aging and refusals');
  console.log('CONSIGNMENT SMOKE PASS');
  return 0;
}

let exitCode = 0;
try {
  exitCode = await main();
} catch (error) {
  console.error(`CONSIGNMENT SMOKE FAIL — ${error?.message ?? error}`);
  if (logs.length > 0) console.error(logs.join('').slice(-2000));
  exitCode = 1;
} finally {
  await stopWorker();
}
process.exit(exitCode);
