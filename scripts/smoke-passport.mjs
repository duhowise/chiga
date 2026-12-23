#!/usr/bin/env node
// W6-01 runtime smoke: the public batch passport on a fresh local workerd.
// Proves the read-only JSON and HTML surfaces need no session, cache in KV on
// a miss, carry no PII or ledger field, and re-project immediately when QA
// raises a recall.
//
// Usage:
//   node scripts/smoke-passport.mjs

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
const SHOP_CODE = 'adom-passport';
const OWNER_LOGIN = 'owner@adompassport.gh';
const OWNER_PASSWORD = 'Str0ng!Pass2026';
const SUPERVISOR_LOGIN = 'supervisor@chiga.local';
const SUPERVISOR_PASSWORD = 'supervisor-pass-1';
const QA_LOGIN = 'qa@chiga.local';
const QA_PASSWORD = 'qa-pass-1';
const ALLOWED_KEYS = [
  'shopCode', 'shopName', 'batchCode', 'productName', 'bestBefore',
  'bestBeforeLabel', 'status', 'statusLabel', 'releasedLabel',
  'recallNo', 'recallReason', 'recallRaisedOnLabel', 'actionLabel',
  'note', 'publicPath',
];
const FORBIDDEN = [
  'cost', 'money', 'cash', 'credit', 'receivable', 'bags',
  'customerCode', 'riderCode', 'releasedBy', 'GH¢',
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

function productionRoute(suffix = '') {
  return tenantRoute(`/production${suffix}`);
}

function stockRoute(suffix = '') {
  return tenantRoute(`/stock${suffix}`);
}

function configurationRoute(suffix = '') {
  return tenantRoute(`/configuration${suffix}`);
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
    contentType: response.headers.get('content-type') || '',
    cache: response.headers.get('x-passport-cache') || '',
    setCookies: setCookiesFrom(response),
  };
}

function assertState(response, expectedStatus, expectedState, label) {
  assertEqual(response.status, expectedStatus, `${label} status`);
  assertEqual(response.body?.error, expectedState, `${label} state`);
}

function assertNoLeak(text, label) {
  for (const word of FORBIDDEN) {
    assert(!text.includes(word), `${label}: leaked ${word}`);
  }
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
  persistDir = await mkdtemp(path.join(tmpdir(), 'chiga-passport-smoke-'));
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

  const publicJson = `/api/v1/public/tenants/${encodeURIComponent(SHOP_CODE)}/batches/B-0412-A/passport`;
  const publicPage = `/passport/${encodeURIComponent(SHOP_CODE)}/B-0412-A`;

  const unknownJson = await call(
    base,
    `/api/v1/public/tenants/${encodeURIComponent(SHOP_CODE)}/batches/B-NOPE/passport`,
  );
  assertState(unknownJson, 404, 'Passport · not found', 'unknown batch passport');
  const unknownPage = await call(
    base,
    `/passport/${encodeURIComponent(SHOP_CODE)}/B-NOPE`,
  );
  assertEqual(unknownPage.status, 404, 'unknown passport page status');

  const first = await call(base, publicJson);
  assertEqual(first.status, 200, 'passport first status');
  assertEqual(first.cache, 'miss', 'passport first cache');
  assertEqual(first.body.shopCode, SHOP_CODE, 'passport shop code');
  assertEqual(first.body.shopName, 'Adom Nsuo Pure Water', 'passport shop name');
  assertEqual(first.body.batchCode, 'B-0412-A', 'passport batch');
  assertEqual(first.body.productName, 'Sachet water · bag', 'passport product');
  assertEqual(first.body.status, 'released', 'passport released status');
  assertEqual(first.body.statusLabel, 'Released', 'passport released label');
  assert(/^\d{4}-\d{2}-\d{2}$/.test(first.body.bestBefore), 'passport best before iso');
  assert(first.body.bestBeforeLabel.length > 0, 'passport best before label');
  assert(first.body.releasedLabel.includes(' · '), 'passport released label');
  assertEqual(first.body.recallNo, null, 'passport released recall');
  assertEqual(first.body.recallReason, null, 'passport released reason');
  assertEqual(first.body.recallRaisedOnLabel, null, 'passport released raised');
  assertEqual(first.body.actionLabel, null, 'passport released action');
  assertEqual(first.body.publicPath, `/passport/${SHOP_CODE}/B-0412-A`, 'passport path');
  assertEqual(
    first.body.note,
    'No customer · rider · price · ledger field · status updates on QA release and recall',
    'passport note',
  );
  assertEqual(
    JSON.stringify(Object.keys(first.body).sort()),
    JSON.stringify([...ALLOWED_KEYS].sort()),
    'passport field allow-list',
  );
  assertNoLeak(first.text, 'passport json');

  const second = await call(base, publicJson);
  assertEqual(second.status, 200, 'passport second status');
  assertEqual(second.cache, 'hit', 'passport second cache');
  assertEqual(second.text, first.text, 'passport cached body identical');
  assertNoLeak(second.text, 'passport cached json');

  const page = await call(base, publicPage);
  assertEqual(page.status, 200, 'passport page status');
  assert(page.contentType.startsWith('text/html'), 'passport page content type');
  assert(page.text.includes('Batch passport'), 'passport page title');
  assert(page.text.includes('Adom Nsuo Pure Water'), 'passport page shop');
  assert(page.text.includes('B-0412-A'), 'passport page batch');
  assert(page.text.includes('Public · no sign-in'), 'passport page chip');
  assert(page.text.includes('Released'), 'passport page released');
  assert(page.text.includes('No customer · rider · price · ledger field'), 'passport page note');
  assert(!page.text.includes('<script'), 'passport page has no script');
  assertNoLeak(page.text, 'passport page');
  console.log('PASS public passport released, KV miss then hit, HTML page and no PII/ledger');

  const recalled = await call(base, productionRoute('/batches/B-0412-A/recalls'), {
    method: 'POST',
    session: qa,
    csrf: qa.csrf,
    body: { reason: 'Coliform after release' },
  });
  assertEqual(recalled.status, 201, 'recall raise status');
  assertEqual(recalled.body.recallNo, 'RC-0001', 'recall number');

  const afterRaise = await call(base, publicJson);
  assertEqual(afterRaise.status, 200, 'recalled passport status');
  assertEqual(afterRaise.cache, 'miss', 'recalled passport cache miss');
  assertEqual(afterRaise.body.status, 'recalled', 'recalled passport status');
  assertEqual(afterRaise.body.statusLabel, 'Recalled', 'recalled passport label');
  assertEqual(afterRaise.body.recallNo, 'RC-0001', 'recalled passport recall no');
  assertEqual(afterRaise.body.recallReason, 'Coliform after release', 'recalled passport reason');
  assert(afterRaise.body.recallRaisedOnLabel.length > 0, 'recalled passport raised label');
  assertEqual(
    afterRaise.body.actionLabel,
    'Do not sell · return to the shop',
    'recalled passport action',
  );
  assertNoLeak(afterRaise.text, 'recalled passport json');
  const afterRaiseHit = await call(base, publicJson);
  assertEqual(afterRaiseHit.cache, 'hit', 'recalled passport hit');
  assertEqual(afterRaiseHit.body.status, 'recalled', 'recalled passport cached status');

  const recalledPage = await call(base, publicPage);
  assertEqual(recalledPage.status, 200, 'recalled page status');
  assert(recalledPage.text.includes('Recalled'), 'recalled page state');
  assert(recalledPage.text.includes('RC-0001'), 'recalled page recall');
  assert(recalledPage.text.includes('Coliform after release'), 'recalled page reason');
  assert(recalledPage.text.includes('Do not sell · return to the shop'), 'recalled page action');
  assertNoLeak(recalledPage.text, 'recalled page');
  console.log('PASS recall invalidates the passport cache and updates on the next read');

  const health = await call(base, tenantRoute('/health'));
  assertEqual(health.status, 200, 'tenant health status');
  assertEqual(health.body.schema.applied, 29, 'schema applied');
  assertEqual(health.body.schema.pending, 0, 'schema pending');
  assertEqual(health.body.schema.latest, '0029 · ops request errors', 'schema latest');
  assertEqual(health.body.storage.tables, 97, 'schema tables');
  console.log(
    `PASS passport health · schema ${health.body.schema.applied}/${health.body.schema.pending}`
      + ` · ${health.body.storage.tables} tables`
      + ` · SQLite ${Math.round(health.body.storage.sqliteBytes / 1024)} KB`,
  );
  console.log('PASSPORT SMOKE PASS');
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
