#!/usr/bin/env node
// W3-05 runtime smoke: sale documents with batch allocation lines, credit
// invoice links, credit note, payment allocation and repeat lookup.
//
// Usage:
//   node scripts/smoke-sale-documents.mjs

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
const ACCOUNTANT_LOGIN = 'accountant@chiga.local';
const ACCOUNTANT_PASSWORD = 'accountant-pass-1';

const DOC_STOPS = [
  ['C-001', 'Maame Serwaa Provisions', 25, 12, 20000],
  ['C-002', 'Golden Spoon Chop Bar', 30, 8, 15000],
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

function salesRoute(suffix = '') {
  return tenantRoute(`/sales${suffix}`);
}

function creditNotesRoute(suffix = '') {
  return tenantRoute(`/credit-notes${suffix}`);
}

function paymentsRoute(suffix = '') {
  return tenantRoute(`/payments${suffix}`);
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
    productName: 'Sachet bag · 500 ml',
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

function saleSettlement() {
  return {
    stops: [
      stopBody(1, 'served', 25, 0, 12000, 3600, 14400),
      stopBody(2, 'partial', 28, 2, 24000, 0, 9600, { returnReason: 'unsold' }),
    ],
  };
}

async function main() {
  const port = await freePort();
  persistDir = await mkdtemp(path.join(tmpdir(), 'chiga-sale-documents-smoke-'));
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

  const anonymous = await call(base, salesRoute('/documents/SR-1201-A02'));
  assertState(anonymous, 401, 'Session · signed out', 'anonymous sale document');
  const ownerSignIn = await call(base, tenantRoute('/access/sessions'), {
    method: 'POST',
    body: { login: OWNER_LOGIN, password: OWNER_PASSWORD },
  });
  assertEqual(ownerSignIn.status, 200, 'owner sign-in status');
  const owner = toSession(ownerSignIn, 'owner sign-in');
  assert(owner.body.permissions.includes('Settlement.Trips.Read.All'), 'owner sale read');
  assert(!owner.body.permissions.includes('Receivables.CreditNotes.Write'), 'owner cannot post credit notes');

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

  for (const [code, name, , , limit] of DOC_STOPS) {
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
      stops: DOC_STOPS.map(([code, , bags]) => ({ customerCode: code, defaultBags: bags })),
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
  const accountant = await createRoleUser('Comfort Boateng', ACCOUNTANT_LOGIN, ACCOUNTANT_PASSWORD, 'accountant');
  assert(accountant.body.permissions.includes('Receivables.CreditNotes.Write'), 'accountant credit note write');
  assert(accountant.body.permissions.includes('Receivables.Payments.Write'), 'accountant payment write');
  assert(!supervisor.body.permissions.includes('Receivables.Payments.Write'), 'supervisor cannot record payments');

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
    body: runBody('R-0411', 'B-0412-A', 495, 6, [{ code: 'seal_leak', bags: 6 }]),
  });
  assertEqual(run.status, 201, 'run status');
  const cost = await call(base, productionRoute('/runs/R-0411/cost-lines'), {
    method: 'POST',
    session: supervisor,
    csrf: supervisor.csrf,
    body: { kind: 'other', quantity: 1, unit: 'lump_sum', rateMinor: 273840, currency: 'GHS' },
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
  const batch = await call(base, productionRoute('/batches/B-0412-A'), { session: qa });
  assertEqual(batch.status, 200, 'batch status');
  assertEqual(batch.body.costPerGoodBagMinor, 560, 'B-0412-A cost per good bag');

  const loadOut = await call(base, dispatchRoute('/load-outs'), {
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
  assertEqual(loadOut.status, 201, 'load-out status');
  assertEqual(loadOut.body.plannedBags, 55, 'load-out planned bags');
  assertEqual(loadOut.body.creditMinor, 24000, 'load-out credit');
  const confirmed = await call(base, dispatchRoute('/load-outs/T-1201-A/confirm'), {
    method: 'POST',
    session: supervisor,
    csrf: supervisor.csrf,
  });
  assertEqual(confirmed.status, 200, 'load-out confirm status');
  assertEqual(confirmed.body.status, 'loaded', 'load-out loaded');

  async function allocate(kind, bags, seq, code, documents = null) {
    const response = await call(
      base,
      productionRoute('/batches/B-0412-A/allocations'),
      {
        method: 'POST',
        session: supervisor,
        csrf: supervisor.csrf,
        body: {
          kind,
          bags,
          tripNo: 'T-1201-A',
          stopSeq: seq,
          customerCode: code,
          vehiclePlate: 'GT-4521-24',
          riderName: 'Musah Ibrahim',
          documents,
          valueMinor: kind === 'delivered' ? bags * 1200 : null,
          occurredOn: '2026-12-01',
        },
      },
    );
    assertEqual(response.status, 201, `allocation ${kind} stop ${seq}`);
  }

  await allocate('delivered', 25, 1, 'C-001');
  await allocate('delivered', 28, 2, 'C-002');
  await allocate('unsold_return', 2, 2, 'C-002');

  const posted = await call(base, settlementRoute('/trips/T-1201-A/post'), {
    method: 'POST',
    session: supervisor,
    csrf: supervisor.csrf,
    body: saleSettlement(),
  });
  assertEqual(posted.status, 201, 'settlement post status');
  assertEqual(posted.body.soldBags, 53, 'settlement sold bags');
  assertEqual(posted.body.creditMinor, 24000, 'settlement credit');
  assertEqual(posted.body.varianceMinor, 0, 'settlement variance');
  console.log('PASS two sales posted with batch allocations');

  const list = await call(base, salesRoute('/documents'), { session: owner });
  assertEqual(list.status, 200, 'sale documents list status');
  assertEqual(list.body.totalDocuments, 4, 'sale documents total');
  assertEqual(list.body.receiptDocuments, 2, 'sale documents receipts');
  assertEqual(list.body.invoiceDocuments, 2, 'sale documents invoices');
  assertEqual(list.body.bags, 53, 'sale documents bags');
  assertEqual(list.body.valueMinor, 63600, 'sale documents value');
  assertEqual(
    list.body.items.map((item) => item.docNo).join(','),
    'SR-1201-A01,INV-0891,SR-1201-A02,INV-0892',
    'sale document numbers',
  );
  assertEqual(findCheck(list.body.checks, 'Check · 2 receipts + 2 invoices = 4 documents').holds, true,
    'list document count check');
  assertEqual(findCheck(list.body.checks, 'Check · 53 bags documented = 53 sold').holds, true,
    'list bag tie check');

  const receipt = await call(base, salesRoute('/documents/SR-1201-A02'), { session: owner });
  assertEqual(receipt.status, 200, 'receipt get status');
  assertEqual(receipt.body.docType, 'sale_receipt', 'receipt type');
  assertEqual(receipt.body.docLabel, 'Sale receipt', 'receipt label');
  assertEqual(receipt.body.customerName, 'Golden Spoon Chop Bar', 'receipt customer');
  assertEqual(receipt.body.tripNo, 'T-1201-A', 'receipt trip');
  assertEqual(receipt.body.stopSeq, 2, 'receipt stop');
  assertEqual(receipt.body.productName, 'Sachet bag · 500 ml', 'receipt product');
  assertEqual(receipt.body.totalMinor, 24000, 'receipt total');
  assertEqual(receipt.body.paidCashMinor, 24000, 'receipt cash');
  assertEqual(receipt.body.paidMomoMinor, 0, 'receipt momo');
  assertEqual(receipt.body.creditMinor, 0, 'receipt credit');
  assertEqual(receipt.body.varianceMinor, 0, 'receipt variance');
  assertEqual(receipt.body.costMinor, 11200, 'receipt batch cost');
  assertEqual(receipt.body.grossMarginMinor, 12800, 'receipt gross margin');
  assertEqual(receipt.body.lines[0].quantity, 20, 'receipt line qty');
  assertEqual(receipt.body.lines[0].batchAllocations[0].batchCode, 'B-0412-A', 'receipt batch');
  assertEqual(receipt.body.lines[0].batchAllocations[0].quantity, 20, 'receipt batch qty');
  assertEqual(receipt.body.batchCodes.join(','), 'B-0412-A', 'receipt batch codes');
  assertEqual(receipt.body.invoiceDocNo, 'INV-0892', 'receipt invoice link');
  assertEqual(receipt.body.receiptDocNo, 'SR-1201-A02', 'receipt self link');
  assertEqual(findCheck(receipt.body.checks, 'Check · 20 bags × 12.00 = 240.00').holds, true,
    'receipt line check');
  assertEqual(findCheck(receipt.body.checks, 'Check · 20 bags allocated = 20 sold').holds, true,
    'receipt allocation check');
  assertEqual(findCheck(receipt.body.checks, 'Check · 240.00 + 0.00 = 240.00').holds, true,
    'receipt tender check');
  assert(receipt.body.checks.every((check) => check.holds), 'receipt checks hold');

  const invoice = await call(base, salesRoute('/documents/INV-0891'), { session: owner });
  assertEqual(invoice.status, 200, 'invoice get status');
  assertEqual(invoice.body.docType, 'invoice', 'invoice type');
  assertEqual(invoice.body.docLabel, 'Credit invoice', 'invoice label');
  assertEqual(invoice.body.customerName, 'Maame Serwaa Provisions', 'invoice customer');
  assertEqual(invoice.body.totalMinor, 14400, 'invoice total');
  assertEqual(invoice.body.creditMinor, 14400, 'invoice credit');
  assertEqual(invoice.body.creditLimitMinor, 20000, 'invoice limit');
  assertEqual(invoice.body.limitAfterMinor, 5600, 'invoice limit after');
  assertEqual(invoice.body.lines[0].quantity, 12, 'invoice line qty');
  assertEqual(invoice.body.lines[0].batchAllocations[0].batchCode, 'B-0412-A', 'invoice batch');
  assertEqual(invoice.body.receiptDocNo, 'SR-1201-A01', 'invoice receipt link');
  assertEqual(invoice.body.invoiceDocNo, 'INV-0891', 'invoice self link');
  assertEqual(findCheck(invoice.body.checks, 'Check · 200.00 − 144.00 = 56.00').holds, true,
    'invoice limit check');
  assertEqual(findCheck(invoice.body.checks, 'Check · 12 bags allocated = 12 credited').holds, true,
    'invoice allocation check');
  assert(invoice.body.checks.every((check) => check.holds), 'invoice checks hold');
  console.log('PASS sale receipt and credit invoice frames with allocation ties');

  const repeat = await call(base, salesRoute('/documents'), {
    method: 'POST',
    session: supervisor,
    csrf: supervisor.csrf,
    body: { tripNo: 'T-1201-A', stopSeq: 2, docType: 'sale_receipt' },
  });
  assertEqual(repeat.status, 200, 'repeat sale document status');
  assertEqual(repeat.body.docNo, 'SR-1201-A02', 'repeat returns first document');
  assertEqual((await call(base, salesRoute('/documents'), { session: owner })).body.totalDocuments, 4,
    'repeat document count unchanged');
  const ownerPost = await call(base, salesRoute('/documents'), {
    method: 'POST',
    session: owner,
    csrf: owner.csrf,
    body: { tripNo: 'T-1201-A', stopSeq: 2, docType: 'sale_receipt' },
  });
  assertState(ownerPost, 403, 'Access · not permitted', 'owner sale document post');
  const malformed = await call(base, salesRoute('/documents'), {
    method: 'POST',
    session: supervisor,
    csrf: supervisor.csrf,
    body: '{',
  });
  assertState(malformed, 400, 'Sale document · unreadable', 'malformed sale document');
  const notSale = await call(base, salesRoute('/documents'), {
    method: 'POST',
    session: supervisor,
    csrf: supervisor.csrf,
    body: { tripNo: 'T-1201-A', stopSeq: 99, docType: 'sale_receipt' },
  });
  assertState(notSale, 422, 'Sale document · not a sale', 'not a sale');
  console.log('PASS one document per sale and repeat returns first document');

  const ownerCreditNote = await call(base, creditNotesRoute(), {
    method: 'POST',
    session: owner,
    csrf: owner.csrf,
    body: { invoiceDocNo: 'INV-0891', bags: 2, businessDate: '2026-12-02' },
  });
  assertState(ownerCreditNote, 403, 'Access · not permitted', 'owner credit note');
  const noCsrf = await call(base, creditNotesRoute(), {
    method: 'POST',
    session: accountant,
    body: { invoiceDocNo: 'INV-0891', bags: 2, businessDate: '2026-12-02' },
  });
  assertState(noCsrf, 403, 'Access · not permitted', 'credit note no CSRF');
  const malformedNote = await call(base, creditNotesRoute(), {
    method: 'POST',
    session: accountant,
    csrf: accountant.csrf,
    body: '{',
  });
  assertState(malformedNote, 400, 'Credit note · unreadable', 'malformed credit note');
  const creditNote = await call(base, creditNotesRoute(), {
    method: 'POST',
    session: accountant,
    csrf: accountant.csrf,
    body: { invoiceDocNo: 'INV-0891', bags: 2, businessDate: '2026-12-02' },
  });
  assertEqual(creditNote.status, 201, 'credit note status');
  assertEqual(creditNote.body.docNo, 'CN-0001', 'credit note number');
  assertEqual(creditNote.body.customerName, 'Maame Serwaa Provisions', 'credit note customer');
  assertEqual(creditNote.body.invoiceDocNo, 'INV-0891', 'credit note invoice link');
  assertEqual(creditNote.body.invoiceInvoicedMinor, 14400, 'credit note invoice total');
  assertEqual(creditNote.body.invoiceLeftOpenMinor, 12000, 'credit note invoice left open');
  assertEqual(creditNote.body.bags, 2, 'credit note bags');
  assertEqual(creditNote.body.unitPriceMinor, 1200, 'credit note price');
  assertEqual(creditNote.body.creditNoteTotalMinor, 2400, 'credit note total');
  assertEqual(creditNote.body.creditBalanceMinor, 12000, 'credit note credit balance');
  assertEqual(creditNote.body.paymentDueMinor, 12000, 'credit note payment due');
  assertEqual(creditNote.body.receivablesAfterMinor, 12000, 'credit note receivables after');
  assertEqual(creditNote.body.openDebtorsCount, 2, 'credit note open debtors');
  assertEqual(creditNote.body.openDebtorsMinor, 21600, 'credit note open debtors minor');
  assertEqual(creditNote.body.otherDebtorsCount, 1, 'credit note other debtors');
  assertEqual(creditNote.body.otherDebtorsMinor, 9600, 'credit note other debtors minor');
  assertEqual(creditNote.body.cashMovedMinor, 0, 'credit note cash moved');
  assertEqual(findCheck(creditNote.body.checks, 'Check · 144.00 − 24.00 = 120.00').holds, true,
    'credit note invoice check');
  assertEqual(findCheck(creditNote.body.checks, 'Check · 2 bags × 12.00 = 24.00').holds, true,
    'credit note bag check');
  assertEqual(findCheck(creditNote.body.checks, 'Check · payment due = 120.00').holds, true,
    'credit note payment due check');
  assert(creditNote.body.checks.every((check) => check.holds), 'credit note checks hold');
  const fetchedNote = await call(base, creditNotesRoute('/CN-0001'), { session: owner });
  assertEqual(fetchedNote.status, 200, 'credit note get status');
  assertEqual(fetchedNote.body.docNo, 'CN-0001', 'credit note repeat lookup');
  const invoiceWithNote = await call(base, salesRoute('/documents/INV-0891'), { session: owner });
  assertEqual(invoiceWithNote.body.creditNotes.length, 1, 'invoice credit note link count');
  assertEqual(invoiceWithNote.body.creditNotes[0].docNo, 'CN-0001', 'invoice credit note link');
  assertEqual(invoiceWithNote.body.outstandingMinor, 12000, 'invoice outstanding after note');
  console.log('PASS credit note CN-0001 links invoice and keeps cash moved zero');

  const supervisorPayment = await call(base, paymentsRoute(), {
    method: 'POST',
    session: supervisor,
    csrf: supervisor.csrf,
    body: { customerCode: 'C-001', amountMinor: 12000, method: 'momo', reference: 'MM-4502' },
  });
  assertState(supervisorPayment, 403, 'Access · not permitted', 'supervisor payment');
  const paymentNoCsrf = await call(base, paymentsRoute(), {
    method: 'POST',
    session: owner,
    body: { customerCode: 'C-001', amountMinor: 12000, method: 'momo', reference: 'MM-4502' },
  });
  assertState(paymentNoCsrf, 403, 'Access · not permitted', 'payment no CSRF');
  const paymentMalformed = await call(base, paymentsRoute(), {
    method: 'POST',
    session: owner,
    csrf: owner.csrf,
    body: '{',
  });
  assertState(paymentMalformed, 400, 'Payment · unreadable', 'malformed payment');
  const noReference = await call(base, paymentsRoute(), {
    method: 'POST',
    session: owner,
    csrf: owner.csrf,
    body: { customerCode: 'C-001', amountMinor: 12000, method: 'momo' },
  });
  assertState(noReference, 422, 'Payment · reference required', 'momo without reference');
  const wrongAccount = await call(base, paymentsRoute(), {
    method: 'POST',
    session: owner,
    csrf: owner.csrf,
    body: { customerCode: 'C-001', amountMinor: 12000, method: 'cash', accountCode: 'momo' },
  });
  assertState(wrongAccount, 422, 'Payment · account kind invalid', 'wrong account kind');
  const payment = await call(base, paymentsRoute(), {
    method: 'POST',
    session: owner,
    csrf: owner.csrf,
    body: {
      customerCode: 'C-001',
      amountMinor: 12000,
      method: 'momo',
      accountCode: 'momo',
      reference: 'MM-4502',
      businessDate: '2026-12-02',
    },
  });
  assertEqual(payment.status, 201, 'payment status');
  assertEqual(payment.body.paymentNo, 'PAY-0001', 'payment number');
  assertEqual(payment.body.customerName, 'Maame Serwaa Provisions', 'payment customer');
  assertEqual(payment.body.invoiceOpenMinor, 14400, 'payment invoice open');
  assertEqual(payment.body.creditedMinor, 2400, 'payment credited');
  assertEqual(payment.body.owesBeforeMinor, 12000, 'payment owes before');
  assertEqual(payment.body.owesAfterMinor, 0, 'payment owes after');
  assertEqual(payment.body.oldestDueDate, '2026-12-08', 'payment oldest due');
  assertEqual(payment.body.openInvoiceCount, 1, 'payment open invoice count');
  assertEqual(payment.body.openInvoiceDocNos.join(','), 'INV-0891', 'payment open invoice');
  assertEqual(payment.body.amountMinor, 12000, 'payment amount');
  assertEqual(payment.body.appliedMinor, 12000, 'payment applied');
  assertEqual(payment.body.unappliedMinor, 0, 'payment unapplied');
  assertEqual(payment.body.method, 'momo', 'payment method');
  assertEqual(payment.body.accountName, 'MTN MoMo', 'payment account');
  assertEqual(payment.body.accountMsisdn, '024 400 0001', 'payment wallet');
  assertEqual(payment.body.reference, 'MM-4502', 'payment reference');
  assertEqual(payment.body.businessDate, '2026-12-02', 'payment date');
  assertEqual(payment.body.receivableEffectMinor, 12000, 'payment receivable effect');
  assertEqual(payment.body.cashEffectMinor, 12000, 'payment cash effect');
  assertEqual(payment.body.debtorsBeforeCount, 2, 'payment debtors before count');
  assertEqual(payment.body.debtorsBeforeMinor, 21600, 'payment debtors before minor');
  assertEqual(payment.body.debtorsAfterCount, 1, 'payment debtors after count');
  assertEqual(payment.body.debtorsAfterMinor, 9600, 'payment debtors after minor');
  assertEqual(payment.body.allocations[0].invoiceDocNo, 'INV-0891', 'payment allocation invoice');
  assertEqual(payment.body.allocations[0].appliedMinor, 12000, 'payment allocation amount');
  assertEqual(findCheck(payment.body.checks, 'Check · 144.00 − 24.00 = 120.00').holds, true,
    'payment invoice check');
  assertEqual(findCheck(payment.body.checks,
    'Check · 120.00 allocated + 0.00 unapplied = 120.00 paid').holds, true, 'payment allocation check');
  assertEqual(findCheck(payment.body.checks, 'Check · 216.00 debtors − 120.00 = 96.00').holds, true,
    'payment debtors check');
  assert(payment.body.checks.every((check) => check.holds), 'payment checks hold');
  const fetchedPayment = await call(base, paymentsRoute('/PAY-0001'), { session: owner });
  assertEqual(fetchedPayment.status, 200, 'payment get status');
  assertEqual(fetchedPayment.body.paymentNo, 'PAY-0001', 'payment repeat lookup');
  const invoicePaid = await call(base, salesRoute('/documents/INV-0891'), { session: owner });
  assertEqual(invoicePaid.body.payments.length, 1, 'invoice payment link count');
  assertEqual(invoicePaid.body.payments[0].paymentNo, 'PAY-0001', 'invoice payment link');
  assertEqual(invoicePaid.body.outstandingMinor, 0, 'invoice outstanding after payment');
  assert(invoicePaid.body.checks.every((check) => check.holds), 'paid invoice checks hold');
  const notePaid = await call(base, creditNotesRoute('/CN-0001'), { session: owner });
  assertEqual(notePaid.body.invoiceLeftOpenMinor, 0, 'credit note left open after payment');
  assertEqual(notePaid.body.paymentDocNos.join(','), 'PAY-0001', 'credit note payment link');
  console.log('PASS payment PAY-0001 allocates oldest invoice and closes debtors to 96.00');

  const delivery = await call(base, dispatchRoute('/delivery-list/B-0412-A'), { session: owner });
  assertEqual(delivery.status, 200, 'delivery list status');
  assertEqual(delivery.body.rows[0].documents, 'SR-1201-A01', 'delivery list live receipt link');
  assertEqual(delivery.body.rows[1].documents, 'SR-1201-A02', 'delivery list second receipt link');
  assertEqual(findCheck(delivery.body.checks, 'Check · 2 documents = 2 served stops').holds, true,
    'delivery list live document tie');

  const health = await call(base, tenantRoute('/health'));
  assertEqual(health.status, 200, 'tenant health status');
  assertEqual(health.body.schema.applied, 29, 'schema applied');
  assertEqual(health.body.schema.pending, 0, 'schema pending');
  assertEqual(health.body.schema.latest, '0029 · ops request errors', 'schema latest');
  assertEqual(health.body.storage.tables, 97, 'schema tables');
  console.log(
    `PASS sale documents health · schema ${health.body.schema.applied}/${health.body.schema.pending}`
      + ` · ${health.body.storage.tables} tables`
      + ` · SQLite ${Math.round(health.body.storage.sqliteBytes / 1024)} KB`,
  );
  console.log('SALE DOCUMENTS SMOKE PASS');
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
