#!/usr/bin/env node
// W2-02 runtime smoke: effective rate cards, typed cost lines, cost from
// issues, reject-reason relabel and submit lock through a fresh local workerd.
//
// Usage:
//   node scripts/smoke-costing.mjs
//   CHIGA_COSTING_URL=http://127.0.0.1:8799 node scripts/smoke-costing.mjs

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
  const cookieHeader = raw.split(';')[0];
  return {
    cookieHeader,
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

function rateCardBody(code, unit, rateMinor, effectiveFrom, effectiveTo = null) {
  return {
    code,
    unit,
    rateMinor,
    currency: 'GHS',
    effectiveFrom,
    effectiveTo,
  };
}

function runBody(runNo, batchCode, produced, rejected, rejects, mutate = {}) {
  return {
    runNo,
    batchCode,
    businessDate: mutate.businessDate ?? '2026-12-01',
    machine: mutate.machine ?? 'M-02',
    shift: mutate.shift ?? 'B',
    operator: 'Yaw Mensah',
    productSku: 'SACHET-BAG',
    waterSource: 'borehole',
    waterDrawnLitres: 7335,
    bagsProduced: produced,
    bagsRejected: rejected,
    ...(rejects ? { rejects } : {}),
    ...mutate,
  };
}

function issueBody(docNo, filmLot, filmKg, saltKg) {
  return {
    docNo,
    fromLocation: 'depot',
    toLocation: 'production:M-02',
    businessDate: '2026-12-01',
    issuedBy: 'Yaw Mensah',
    lines: [
      {
        material: 'Film',
        lot: filmLot,
        unit: 'kg',
        issuedQuantity: filmKg,
        consumedQuantity: filmKg,
        returnedQuantity: 0,
        unitCostMinor: 7200,
      },
      {
        material: 'Salt',
        lot: 'SALT-2026-11',
        unit: 'kg',
        issuedQuantity: saltKg,
        consumedQuantity: saltKg,
        returnedQuantity: 0,
        unitCostMinor: 50,
      },
    ],
  };
}

function rateLine(kind, rateCardCode, quantity, unit) {
  return { kind, rateCardCode, quantity, unit };
}

function allocation(kind, rateMinor, quantity = 1, unit = 'lump_sum') {
  return { kind, quantity, unit, rateMinor, currency: 'GHS' };
}

async function main() {
  let base = process.env.CHIGA_COSTING_URL?.replace(/\/$/, '') ?? null;
  if (!base) {
    const port = await freePort();
    persistDir = await mkdtemp(path.join(tmpdir(), 'chiga-costing-smoke-'));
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

  const anonymousCards = await call(base, configurationRoute('/rate-cards'));
  assertState(anonymousCards, 401, 'Session · signed out', 'anonymous rate cards');
  const anonymousReasons = await call(base, productionRoute('/reject-reasons'));
  assertState(anonymousReasons, 401, 'Session · signed out', 'anonymous reject reasons');

  const signedIn = await call(base, tenantRoute('/access/sessions'), {
    method: 'POST',
    body: { login: OWNER_LOGIN, password: OWNER_PASSWORD },
  });
  assertEqual(signedIn.status, 200, 'owner sign-in status');
  const owner = toSession(signedIn, 'owner sign-in');
  for (const permission of ['Configuration.RateCards.Read', 'Configuration.RateCards.Write']) {
    assert(owner.body.permissions.includes(permission), `owner missing ${permission}`);
  }
  assert(!owner.body.permissions.includes('Production.Runs.Write'),
    'owner must not hold Production.Runs.Write');
  console.log('PASS costing auth gates');

  const noCsrfCard = await call(base, configurationRoute('/rate-cards'), {
    method: 'POST',
    session: owner,
    body: rateCardBody('ECG-KWH', 'kWh', 140, '2026-10-01'),
  });
  assertState(noCsrfCard, 403, 'Access · not permitted', 'rate card without CSRF');
  const badCardJson = await call(base, configurationRoute('/rate-cards'), {
    method: 'POST',
    session: owner,
    csrf: owner.csrf,
    body: '{',
  });
  assertState(badCardJson, 400, 'Rate card · unreadable', 'rate card malformed JSON');

  const emptyCards = await call(base, configurationRoute('/rate-cards'), { session: owner });
  assertEqual(emptyCards.status, 200, 'empty rate-card list status');
  assertEqual(emptyCards.body.total, 0, 'empty rate-card total');

  const cards = [
    ['FILM-KG', 'kg', 7200, '2026-11-15', null],
    ['ECG-KWH', 'kWh', 140, '2026-10-01', '2026-12-01'],
    ['DIESEL-L', 'litre', 328, '2026-11-01', null],
    ['SALT-KG', 'kg', 50, '2026-09-01', null],
    ['BOREHOLE-KWH', 'kWh', 12, '2026-10-01', null],
    ['PACKER-DAY', 'person_day', 4000, '2026-11-01', null],
    ['TRANSPORT-LUMP', 'lump_sum', 6000, '2026-01-01', null],
    ['SPARES-LUMP', 'lump_sum', 2000, '2026-01-01', null],
  ];
  for (const [code, unit, rateMinor, from, to] of cards) {
    const response = await call(base, configurationRoute('/rate-cards'), {
      method: 'POST',
      session: owner,
      csrf: owner.csrf,
      body: rateCardBody(code, unit, rateMinor, from, to),
    });
    assertEqual(response.status, 201, `create rate card ${code} status`);
    assertEqual(response.body.code, code, `create rate card ${code} code`);
    assertEqual(response.body.rateMinor, rateMinor, `create rate card ${code} rate`);
    assertEqual(response.body.currency, 'GHS', `create rate card ${code} currency`);
  }

  const overlapCard = await call(base, configurationRoute('/rate-cards'), {
    method: 'POST',
    session: owner,
    csrf: owner.csrf,
    body: rateCardBody('ECG-KWH', 'kWh', 150, '2026-11-15', null),
  });
  assertState(overlapCard, 422, 'Rate card · overlaps', 'overlapping rate card');
  const badDateCard = await call(base, configurationRoute('/rate-cards'), {
    method: 'POST',
    session: owner,
    csrf: owner.csrf,
    body: rateCardBody('NEW-CARD', 'kg', 1, '01/01/2026'),
  });
  assertState(badDateCard, 422, 'Rate card · effective from invalid', 'bad rate card date');

  const asOfFirst = await call(
    base,
    configurationRoute('/rate-cards?as_of=2026-12-01'),
    { session: owner },
  );
  assertEqual(asOfFirst.status, 200, 'rate cards as_of 12-01 status');
  assertEqual(asOfFirst.body.total, 8, 'rate cards as_of 12-01 total');
  const ecgFirst = asOfFirst.body.items.find((item) => item.code === 'ECG-KWH');
  assertEqual(ecgFirst.rateMinor, 140, 'ECG rate on 12-01');
  assertEqual(ecgFirst.effectiveTo, '2026-12-01', 'ECG first window end');

  const secondEcg = await call(base, configurationRoute('/rate-cards'), {
    method: 'POST',
    session: owner,
    csrf: owner.csrf,
    body: rateCardBody('ECG-KWH', 'kWh', 150, '2026-12-02', null),
  });
  assertEqual(secondEcg.status, 201, 'create next ECG rate card status');
  const asOfNext = await call(
    base,
    configurationRoute('/rate-cards?as_of=2026-12-02'),
    { session: owner },
  );
  assertEqual(asOfNext.body.total, 8, 'rate cards as_of 12-02 total');
  assertEqual(
    asOfNext.body.items.find((item) => item.code === 'ECG-KWH').rateMinor,
    150,
    'ECG rate on 12-02',
  );
  console.log('PASS effective-dated rate cards, overlap and field refusals');

  const reasons = await call(base, productionRoute('/reject-reasons'), { session: owner });
  assertEqual(reasons.status, 200, 'reject reasons status');
  assertEqual(reasons.body.total, 4, 'reject reasons total');
  assertEqual(reasons.body.countAsLoss, 4, 'reject reasons count as loss');
  assertEqual(
    reasons.body.items.map((item) => item.code).join(','),
    'seal_leak,underfill,puncture,other',
    'reject reasons codes',
  );
  const ownerRelabel = await call(base, productionRoute('/reject-reasons/underfill'), {
    method: 'PUT',
    session: owner,
    csrf: owner.csrf,
    body: { label: 'Short fill', countsAsLoss: true },
  });
  assertState(ownerRelabel, 403, 'Access · not permitted', 'owner cannot relabel reject reasons');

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

  const user = await call(base, tenantRoute('/access/users'), {
    method: 'POST',
    session: owner,
    csrf: owner.csrf,
    body: { name: 'Yaw Mensah', login: SUPERVISOR_LOGIN, password: SUPERVISOR_PASSWORD },
  });
  assertEqual(user.status, 201, 'create supervisor status');
  const assigned = await call(
    base,
    tenantRoute(`/access/roles/supervisor/members/${user.body.id}`),
    { method: 'PUT', session: owner, csrf: owner.csrf },
  );
  assertEqual(assigned.status, 200, 'assign supervisor status');
  const supervisorSignIn = await call(base, tenantRoute('/access/sessions'), {
    method: 'POST',
    body: { login: SUPERVISOR_LOGIN, password: SUPERVISOR_PASSWORD },
  });
  assertEqual(supervisorSignIn.status, 200, 'supervisor sign-in status');
  const supervisor = toSession(supervisorSignIn, 'supervisor sign-in');
  for (const permission of ['Production.Runs.Read', 'Production.Runs.Write', 'Production.Runs.Submit']) {
    assert(supervisor.body.permissions.includes(permission), `supervisor missing ${permission}`);
  }
  console.log('PASS reject vocabulary defaults and supervisor sign-in');

  const missingReasons = await call(base, productionRoute('/runs'), {
    method: 'POST',
    session: supervisor,
    csrf: supervisor.csrf,
    body: runBody('R-9000', 'B-9000', 505, 16, null),
  });
  assertState(missingReasons, 422, 'Run · reject reason required', 'run without reject reasons');
  const disagreeReasons = await call(base, productionRoute('/runs'), {
    method: 'POST',
    session: supervisor,
    csrf: supervisor.csrf,
    body: runBody('R-9000', 'B-9000', 505, 16, [{ code: 'underfill', bags: 15 }]),
  });
  assertState(disagreeReasons, 422, 'Run · rejects disagree', 'run rejects disagree');

  const second = await call(base, productionRoute('/runs'), {
    method: 'POST',
    session: supervisor,
    csrf: supervisor.csrf,
    body: runBody('R-0412', 'B-0412-B', 505, 16, [{ code: 'underfill', bags: 16 }]),
  });
  assertEqual(second.status, 201, 'create R-0412 status');
  assertEqual(second.body.goodBags, 489, 'R-0412 good bags');
  assertEqual(second.body.rejects.length, 1, 'R-0412 reject rows');
  assertEqual(second.body.rejects[0].label, 'Underfill', 'R-0412 reject label');
  assertEqual(second.body.costLines.length, 0, 'R-0412 cost lines before append');
  assertEqual(second.body.totalCostMinor, 0, 'R-0412 cost before issues');

  const noCsrfRelabel = await call(base, productionRoute('/reject-reasons/underfill'), {
    method: 'PUT',
    session: supervisor,
    body: { label: 'Short fill', countsAsLoss: false },
  });
  assertState(noCsrfRelabel, 403, 'Access · not permitted', 'relabel without CSRF');
  const badRelabel = await call(base, productionRoute('/reject-reasons/underfill'), {
    method: 'PUT',
    session: supervisor,
    csrf: supervisor.csrf,
    body: '{',
  });
  assertState(badRelabel, 400, 'Reject reason · unreadable', 'relabel malformed JSON');
  const unknownRelabel = await call(base, productionRoute('/reject-reasons/bogus'), {
    method: 'PUT',
    session: supervisor,
    csrf: supervisor.csrf,
    body: { label: 'Bogus', countsAsLoss: true },
  });
  assertState(unknownRelabel, 404, 'Reject reason · not found', 'relabel unknown code');

  const relabel = await call(base, productionRoute('/reject-reasons/underfill'), {
    method: 'PUT',
    session: supervisor,
    csrf: supervisor.csrf,
    body: { label: 'Short fill', countsAsLoss: false },
  });
  assertEqual(relabel.status, 200, 'relabel underfill status');
  assertEqual(relabel.body.label, 'Short fill', 'relabel underfill label');
  assertEqual(relabel.body.countsAsLoss, false, 'relabel counts as loss');
  const relabeledList = await call(base, productionRoute('/reject-reasons'), { session: owner });
  assertEqual(relabeledList.body.countAsLoss, 3, 'relabel changes count as loss');
  const snapshot = await call(base, productionRoute('/runs/R-0412'), { session: supervisor });
  assertEqual(snapshot.body.rejects[0].label, 'Underfill', 'posted run keeps its label snapshot');

  const third = await call(base, productionRoute('/runs'), {
    method: 'POST',
    session: supervisor,
    csrf: supervisor.csrf,
    body: runBody('R-0413', 'B-0413', 100, 2, [{ code: 'underfill', bags: 2 }], {
      businessDate: '2026-12-02',
      machine: 'M-01',
      shift: 'A',
    }),
  });
  assertEqual(third.status, 201, 'create R-0413 status');
  assertEqual(third.body.rejects[0].label, 'Short fill', 'new run reads relabeled reason');

  const restoreReason = await call(base, productionRoute('/reject-reasons/underfill'), {
    method: 'PUT',
    session: supervisor,
    csrf: supervisor.csrf,
    body: { label: 'Underfill', countsAsLoss: true },
  });
  assertEqual(restoreReason.status, 200, 'restore underfill status');
  const stillSnapshot = await call(base, productionRoute('/runs/R-0413'), { session: supervisor });
  assertEqual(stillSnapshot.body.rejects[0].label, 'Short fill', 'relabel keeps old snapshot');
  console.log('PASS reject reason relabel, snapshot and refusals');

  const first = await call(base, productionRoute('/runs'), {
    method: 'POST',
    session: supervisor,
    csrf: supervisor.csrf,
    body: runBody('R-0411', 'B-0412-A', 495, 6, [{ code: 'seal_leak', bags: 6 }], {
      machine: 'M-01',
      shift: 'A',
    }),
  });
  assertEqual(first.status, 201, 'create R-0411 status');
  const firstIssue = await call(base, productionRoute('/runs/R-0411/issues'), {
    method: 'POST',
    session: supervisor,
    csrf: supervisor.csrf,
    body: issueBody('MI-1201-1', 'FL-2026-118', 30.5, 30.0),
  });
  assertEqual(firstIssue.status, 201, 'issue MI-1201-1 status');
  const secondIssue = await call(base, productionRoute('/runs/R-0412/issues'), {
    method: 'POST',
    session: supervisor,
    csrf: supervisor.csrf,
    body: issueBody('MI-1201-2', 'FL-2026-119', 31.0, 30.0),
  });
  assertEqual(secondIssue.status, 201, 'issue MI-1201-2 status');

  const noCsrfCost = await call(base, productionRoute('/runs/R-0411/cost-lines'), {
    method: 'POST',
    session: supervisor,
    body: rateLine('periodic_fee', null, 1, 'lump_sum'),
  });
  assertState(noCsrfCost, 403, 'Access · not permitted', 'cost line without CSRF');
  const badCostJson = await call(base, productionRoute('/runs/R-0411/cost-lines'), {
    method: 'POST',
    session: supervisor,
    csrf: supervisor.csrf,
    body: '{',
  });
  assertState(badCostJson, 400, 'Run cost · unreadable', 'cost line malformed JSON');
  const stockedCost = await call(base, productionRoute('/runs/R-0411/cost-lines'), {
    method: 'POST',
    session: supervisor,
    csrf: supervisor.csrf,
    body: { kind: 'film', quantity: 1, unit: 'kg', rateMinor: 7200, currency: 'GHS' },
  });
  assertState(stockedCost, 422, 'Run cost · issue required', 'stocked typed cost line');
  const missingCard = await call(base, productionRoute('/runs/R-0411/cost-lines'), {
    method: 'POST',
    session: supervisor,
    csrf: supervisor.csrf,
    body: { kind: 'electricity', quantity: 1 },
  });
  assertState(missingCard, 422, 'Run cost · rate card required', 'rate line without card');

  const fromIssues = await call(
    base,
    productionRoute('/runs/R-0411/cost-lines/from-issues'),
    { method: 'POST', session: supervisor, csrf: supervisor.csrf },
  );
  assertEqual(fromIssues.status, 200, 'R-0411 from-issues status');
  assertEqual(fromIssues.body.costLines.length, 2, 'R-0411 cost lines after from-issues');
  assertEqual(fromIssues.body.totalCostMinor, 221100, 'R-0411 cost after from-issues');
  const repeatedFromIssues = await call(
    base,
    productionRoute('/runs/R-0411/cost-lines/from-issues'),
    { method: 'POST', session: supervisor, csrf: supervisor.csrf },
  );
  assertEqual(repeatedFromIssues.body.costLines.length, 2, 'repeat from-issues is idempotent');
  assertEqual(repeatedFromIssues.body.totalCostMinor, 221100, 'repeat from-issues keeps total');

  const firstTyped = [
    rateLine('electricity', 'ECG-KWH', 150, 'kWh'),
    rateLine('diesel', 'DIESEL-L', 10, 'litre'),
    rateLine('labour', 'PACKER-DAY', 4, 'person_day'),
    rateLine('raw_water', 'BOREHOLE-KWH', 250, 'kWh'),
    rateLine('transport', 'TRANSPORT-LUMP', 1, 'lump_sum'),
    rateLine('spares', 'SPARES-LUMP', 1, 'lump_sum'),
    allocation('periodic_fee', 1460),
  ];
  for (const line of firstTyped) {
    const response = await call(base, productionRoute('/runs/R-0411/cost-lines'), {
      method: 'POST',
      session: supervisor,
      csrf: supervisor.csrf,
      body: line,
    });
    assertEqual(response.status, 201, `R-0411 add ${line.kind} status`);
  }
  const firstRun = await call(base, productionRoute('/runs/R-0411'), { session: supervisor });
  assertEqual(firstRun.body.costLines.length, 9, 'R-0411 nine cost lines');
  assertEqual(firstRun.body.totalCostMinor, 273840, 'R-0411 total cost');
  assertEqual(firstRun.body.costPerGoodBagMinor, 560, 'R-0411 cost per good bag');
  assertEqual(firstRun.body.goodBags, 489, 'R-0411 good bags');
  assertEqual(firstRun.body.filmConsumedKg, 30.5, 'R-0411 film consumed');
  assertEqual(firstRun.body.filmGramsPerBag, 61.616, 'R-0411 film g/bag');
  const electricity = firstRun.body.costLines.find((line) => line.kind === 'electricity');
  assertEqual(electricity.label, 'Electricity', 'electricity label');
  assertEqual(electricity.rateMinor, 140, 'electricity rate');
  assertEqual(electricity.amountMinor, 21000, 'electricity amount');
  assertEqual(electricity.rateCardCode, 'ECG-KWH', 'electricity rate card snapshot');
  assertEqual(electricity.rateCardFrom, '2026-10-01', 'electricity card start');
  assertEqual(electricity.source, 'rate_card', 'electricity source');

  const secondFromIssues = await call(
    base,
    productionRoute('/runs/R-0412/cost-lines/from-issues'),
    { method: 'POST', session: supervisor, csrf: supervisor.csrf },
  );
  assertEqual(secondFromIssues.status, 200, 'R-0412 from-issues status');
  const secondTyped = [
    rateLine('electricity', 'ECG-KWH', 150, 'kWh'),
    rateLine('diesel', 'DIESEL-L', 10, 'litre'),
    rateLine('labour', 'PACKER-DAY', 5, 'person_day'),
    rateLine('raw_water', 'BOREHOLE-KWH', 250, 'kWh'),
    rateLine('transport', 'TRANSPORT-LUMP', 1, 'lump_sum'),
    rateLine('spares', 'SPARES-LUMP', 1, 'lump_sum'),
    allocation('periodic_fee', 3640),
  ];
  for (const line of secondTyped) {
    const response = await call(base, productionRoute('/runs/R-0412/cost-lines'), {
      method: 'POST',
      session: supervisor,
      csrf: supervisor.csrf,
      body: line,
    });
    assertEqual(response.status, 201, `R-0412 add ${line.kind} status`);
  }
  const secondRun = await call(base, productionRoute('/runs/R-0412'), { session: supervisor });
  assertEqual(secondRun.body.costLines.length, 9, 'R-0412 nine cost lines');
  assertEqual(secondRun.body.totalCostMinor, 283620, 'R-0412 total cost');
  assertEqual(secondRun.body.costPerGoodBagMinor, 580, 'R-0412 cost per good bag');

  const nextDayLine = await call(base, productionRoute('/runs/R-0413/cost-lines'), {
    method: 'POST',
    session: supervisor,
    csrf: supervisor.csrf,
    body: rateLine('electricity', 'ECG-KWH', 100, 'kWh'),
  });
  assertEqual(nextDayLine.status, 201, 'R-0413 next-day electricity status');
  assertEqual(nextDayLine.body.rateMinor, 150, 'R-0413 uses next-day rate card');
  assertEqual(nextDayLine.body.amountMinor, 15000, 'R-0413 electricity amount');
  assertEqual(nextDayLine.body.rateCardFrom, '2026-12-02', 'R-0413 card start');

  const list = await call(base, productionRoute('/runs?date=2026-12-01'), { session: supervisor });
  assertEqual(list.body.total, 2, 'December 1 run list total');
  assertEqual(list.body.totalCostMinor, 557460, 'December 1 run list total cost');
  console.log('PASS typed cost lines, cost from issues and 560/580 cost per good bag');

  for (const stage of ['treated', 'filled', 'sealed', 'packed', 'submit']) {
    const moved = await call(base, productionRoute(`/runs/R-0412/${stage}`), {
      method: 'POST',
      session: supervisor,
      csrf: supervisor.csrf,
    });
    assertEqual(moved.status, 200, `R-0412 ${stage} status`);
  }
  const closedCost = await call(base, productionRoute('/runs/R-0412/cost-lines'), {
    method: 'POST',
    session: supervisor,
    csrf: supervisor.csrf,
    body: allocation('other', 100),
  });
  assertState(closedCost, 422, 'Run · submitted', 'cost line after submit');
  const closedFromIssues = await call(
    base,
    productionRoute('/runs/R-0412/cost-lines/from-issues'),
    { method: 'POST', session: supervisor, csrf: supervisor.csrf },
  );
  assertState(closedFromIssues, 422, 'Run · submitted', 'from-issues after submit');
  const closed = await call(base, productionRoute('/runs/R-0412'), { session: supervisor });
  assertEqual(closed.body.status, 'qa_hold', 'R-0412 submitted status');
  assertEqual(closed.body.costLines.length, 9, 'R-0412 cost lines stay intact');
  assertEqual(closed.body.totalCostMinor, 283620, 'R-0412 total cost stays intact');
  console.log('PASS submit lock refuses cost append');

  const health = await call(base, `/api/v1/tenants/${SHOP_CODE}/health`);
  assertEqual(health.status, 200, 'health status');
  assertEqual(health.body.schema.applied, 29, 'schema applied');
  assertEqual(health.body.schema.pending, 0, 'schema pending');
  assertEqual(health.body.schema.latest, '0029 · ops request errors', 'schema latest');
  assertEqual(health.body.storage.tables, 97, 'schema tables');
  console.log(
    `PASS costing health · schema ${health.body.schema.applied}/${health.body.schema.pending}`
      + ` · ${health.body.storage.tables} tables · SQLite ${Math.round(health.body.storage.sqliteBytes / 1024)} KB`,
  );

  console.log('COSTING SMOKE PASS');
  return 0;
}

let exitCode = 0;
try {
  exitCode = await main();
} catch (error) {
  console.error(error instanceof Error ? error.stack ?? error.message : String(error));
  exitCode = 1;
} finally {
  await stopWorker();
}
process.exit(exitCode);
