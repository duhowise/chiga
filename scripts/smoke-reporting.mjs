#!/usr/bin/env node
// W4-06 runtime smoke: owner view, report catalogue, derived general ledger,
// trial balance and statements, plus HTML/CSV/PDF report documents and
// signatures through a fresh local workerd.
//
// Usage:
//   node scripts/smoke-reporting.mjs

import { spawn } from 'node:child_process';
import { stopWranglerTree } from './wrangler-worker.mjs';
import { mkdtemp, readFile, rm } from 'node:fs/promises';
import { tmpdir } from 'node:os';
import net from 'node:net';
import path from 'node:path';
import { fileURLToPath } from 'node:url';
import { signupBody } from './smoke-signup.mjs';

const ROOT = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '..');
const WORKER_DIR = path.join(ROOT, 'src', 'Chiga.Worker');
const FIXTURE = path.join(ROOT, 'docs', 'product', 'fixtures', 'ashaiman-tuesday.json');
const COOKIE_NAME = '__Host-chiga_session';
const CSRF_HEADER = 'x-csrf-token';
const SHOP_CODE = 'adom-reporting';
const OWNER_LOGIN = 'owner@adomreport.gh';
const OWNER_PASSWORD = 'Str0ng!Pass2026';
const ACCOUNTANT_LOGIN = 'accountant@chiga.local';
const ACCOUNTANT_PASSWORD = 'accountant-pass-1';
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

function assertIncludes(value, expected, label) {
  if (!String(value).includes(expected)) {
    throw new Error(`${label}: expected to include ${JSON.stringify(expected)}`);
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

function tenantRoute(shop, suffix = '') {
  return `/api/v1/tenants/${encodeURIComponent(shop)}${suffix}`;
}

function reportRoute(shop, suffix = '') {
  return tenantRoute(shop, `/reports${suffix}`);
}

function setCookiesFrom(response) {
  if (typeof response.headers.getSetCookie === 'function') {
    const list = response.headers.getSetCookie();
    if (list && list.length > 0) return list;
  }
  const single = response.headers.get('set-cookie');
  return single ? [single] : [];
}

async function call(base, route, options = {}) {
  const { method = 'GET', session = null, csrf = null, body, headers = {} } = options;
  const finalHeaders = { ...headers };
  if (session) finalHeaders.cookie = session.cookieHeader;
  if (csrf) finalHeaders[CSRF_HEADER] = csrf;
  let payload;
  if (body !== undefined) {
    finalHeaders['content-type'] = finalHeaders['content-type'] ?? 'application/json';
    payload = typeof body === 'string' ? body : JSON.stringify(body);
  }
  const response = await fetch(base + route, { method, headers: finalHeaders, body: payload, redirect: 'manual' });
  const text = await response.text();
  let parsed = null;
  if (text) {
    try { parsed = JSON.parse(text); } catch { parsed = text; }
  }
  return {
    status: response.status,
    ok: response.ok,
    body: parsed,
    text,
    contentType: response.headers.get('content-type') ?? '',
    setCookies: setCookiesFrom(response),
  };
}

async function callBytes(base, route, options = {}) {
  const finalHeaders = {};
  if (options.session) finalHeaders.cookie = options.session.cookieHeader;
  const response = await fetch(base + route, { headers: finalHeaders });
  const bytes = new Uint8Array(await response.arrayBuffer());
  return {
    status: response.status,
    contentType: response.headers.get('content-type') ?? '',
    disposition: response.headers.get('content-disposition') ?? '',
    bytes,
    latin1: Buffer.from(bytes).toString('latin1'),
  };
}

function assertState(response, expectedStatus, expectedState, label) {
  assertEqual(response.status, expectedStatus, `${label} status`);
  assertEqual(response.body?.error, expectedState, `${label} state`);
}

function toSession(response, label) {
  const raw = response.setCookies.find((cookie) => cookie.startsWith(`${COOKIE_NAME}=`));
  assert(raw, `${label}: missing ${COOKIE_NAME} Set-Cookie`);
  return { cookieHeader: raw.split(';')[0], csrf: response.body.csrfToken, body: response.body };
}

async function waitForHealth(base, child, logs, timeoutMs = 480000) {
  const deadline = Date.now() + timeoutMs;
  let lastError = null;
  while (Date.now() < deadline) {
    if (child && child.exitCode !== null) {
      throw new Error(`wrangler dev exited early (${child.exitCode})\n${logs.join('')}`);
    }
    try {
      const response = await fetch(base + '/health');
      if (response.ok) return;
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
        proc.once('exit', () => { clearTimeout(timer); resolve(); });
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
    ownerFirstName: 'Auntie',
    ownerLastName: 'Akos',
    ownerLogin: OWNER_LOGIN,
    ownerPassword: OWNER_PASSWORD,
    unitsPerBag: 30,
    sachetVolumeMl: 500,
    shelfLifeDays: 30,
    productSku: 'SACHET-500-30',
    productName: 'Sachet water, bag of 30',
    bagPriceMinor: 1200,
    currency: 'GHS',
    cashAccountName: 'Cash box',
    momoWalletName: 'MTN MoMo',
    momoMsisdn: '024 400 0001',
    momoFloatTargetMinor: 50000,
  };
}

async function createRoleUser(base, owner, name, login, password, role) {
  const user = await call(base, tenantRoute(SHOP_CODE, '/access/users'), {
    method: 'POST', session: owner, csrf: owner.csrf,
    body: { name, login, password },
  });
  assertEqual(user.status, 201, `create ${role} status`);
  const assigned = await call(base, tenantRoute(SHOP_CODE, `/access/roles/${role}/members/${user.body.id}`), {
    method: 'PUT', session: owner, csrf: owner.csrf,
  });
  assertEqual(assigned.status, 200, `assign ${role} status`);
  const signIn = await call(base, tenantRoute(SHOP_CODE, '/access/sessions'), {
    method: 'POST', body: { login, password },
  });
  assertEqual(signIn.status, 200, `${role} sign-in status`);
  return toSession(signIn, `${role} sign-in`);
}

async function main() {
  const port = await freePort();
  persistDir = await mkdtemp(path.join(tmpdir(), 'chiga-reporting-smoke-'));
  const base = `http://127.0.0.1:${port}`;
  child = spawn('npx', [
    '--yes', 'wrangler', 'dev', '--config', 'wrangler.jsonc',
    '--ip', '127.0.0.1', '--port', String(port), '--log-level', 'error',
    '--show-interactive-dev-session=false', '--persist-to', persistDir,
  ], {
    cwd: WORKER_DIR,
    env: { ...process.env, WRANGLER_SEND_METRICS: 'false', WRANGLER_HIDE_BANNER: 'true' },
    stdio: ['ignore', 'pipe', 'pipe'],
  });
  child.stdout.on('data', (chunk) => logs.push(chunk.toString()));
  child.stderr.on('data', (chunk) => logs.push(chunk.toString()));
  await waitForHealth(base, child, logs);
  console.log(`fresh workerd ready on ${base}`);

  const onboarded = await call(base, '/api/v1/public/onboarding', { method: 'POST', body: await signupBody(base, call, onboarding()) });
  assertEqual(onboarded.status, 201, 'onboarding status');
  const ownerSignIn = await call(base, tenantRoute(SHOP_CODE, '/access/sessions'), {
    method: 'POST', body: { login: OWNER_LOGIN, password: OWNER_PASSWORD },
  });
  assertEqual(ownerSignIn.status, 200, 'owner sign-in status');
  const owner = toSession(ownerSignIn, 'owner sign-in');
  assert(owner.body.permissions.includes('Overview.Read'), 'owner overview read');
  assert(owner.body.permissions.includes('Reporting.Reports.Read'), 'owner reports read');
  assert(!owner.body.permissions.includes('Reporting.Ledger.Read'), 'owner has no ledger read');
  const accountant = await createRoleUser(base, owner, 'Comfort Boateng', ACCOUNTANT_LOGIN, ACCOUNTANT_PASSWORD, 'accountant');
  const supervisor = await createRoleUser(base, owner, 'Yaw Mensah', SUPERVISOR_LOGIN, SUPERVISOR_PASSWORD, 'supervisor');
  assert(accountant.body.permissions.includes('Reporting.TrialBalance.Read'), 'accountant trial balance read');
  assert(!supervisor.body.permissions.includes('Reporting.Reports.Read'), 'supervisor has no reports read');

  const loaded = await call(base, tenantRoute(SHOP_CODE, '/fixture/load'), {
    method: 'POST', headers: { 'content-type': 'application/json' },
    body: await readFile(FIXTURE, 'utf8'),
  });
  assertEqual(loaded.status, 200, 'fixture load status');
  console.log('PASS reporting auth roles and canonical fixture loaded');

  const anonymousOverview = await call(base, tenantRoute(SHOP_CODE, '/overview'));
  assertState(anonymousOverview, 401, 'Session · signed out', 'anonymous overview');
  const anonymousReports = await call(base, reportRoute(SHOP_CODE));
  assertState(anonymousReports, 401, 'Session · signed out', 'anonymous reports');
  const anonymousLedger = await call(base, tenantRoute(SHOP_CODE, '/ledger/accounts'));
  assertState(anonymousLedger, 401, 'Session · signed out', 'anonymous ledger');

  const overview = await call(base, tenantRoute(SHOP_CODE, '/reporting/overview?date=2026-12-01'), {
    session: owner,
  });
  assertEqual(overview.status, 200, 'owner overview status');
  assertEqual(overview.body.bannerTitle, 'Bags and money check out', 'owner banner');
  assert(/^1 Dec 2026 · checked \d{2}:\d{2} · ready to close$/.test(overview.body.bannerDetail), 'owner banner detail');
  assertEqual(overview.body.positions.find((row) => row.key === 'stock').valueMinor, 424340, 'owner in stock');
  assertEqual(overview.body.positions.find((row) => row.key === 'cash').valueMinor, 537500, 'owner in cash');
  assertEqual(overview.body.positions.find((row) => row.key === 'debt').valueMinor, 24000, 'owner in debt');
  assertEqual(overview.body.production.goodBags, 978, 'owner good bags');
  assertEqual(overview.body.moneyIn.netMinor, 295180, 'owner net profit');
  assert(overview.body.blockers.every((row) => row.clear), 'owner blockers clear');
  const ownerLedger = await call(base, tenantRoute(SHOP_CODE, '/ledger/accounts'), { session: owner });
  assertState(ownerLedger, 403, 'Access · not permitted', 'owner ledger refusal');
  const ownerTrial = await call(base, tenantRoute(SHOP_CODE, '/trial-balance?date=2026-12-01'), { session: owner });
  assertState(ownerTrial, 403, 'Access · not permitted', 'owner trial balance refusal');
  const supervisorReports = await call(base, reportRoute(SHOP_CODE), { session: supervisor });
  assertState(supervisorReports, 403, 'Access · not permitted', 'supervisor reports refusal');
  const supervisorTrial = await call(base, tenantRoute(SHOP_CODE, '/trial-balance?date=2026-12-01'), { session: supervisor });
  assertState(supervisorTrial, 403, 'Access · not permitted', 'supervisor trial balance refusal');
  const accountantOverview = await call(base, tenantRoute(SHOP_CODE, '/overview'), { session: accountant });
  assertState(accountantOverview, 403, 'Access · not permitted', 'accountant overview refusal');
  console.log('PASS owner view and role gates');

  const catalogue = await call(base, reportRoute(SHOP_CODE, '?date=2026-12-01'), { session: owner });
  assertEqual(catalogue.status, 200, 'catalogue status');
  assertEqual(catalogue.body.count, 6, 'catalogue count');
  assertEqual(catalogue.body.reports[5].kind, 'cash_flow', 'catalogue last of six');
  assertEqual(catalogue.body.title, 'Reports · 1 December 2026', 'catalogue title');
  assertEqual(catalogue.body.chip, '6 report documents', 'catalogue chip');
  assertEqual(catalogue.body.reports[0].kind, 'customer_statement', 'catalogue first document');
  assertEqual(catalogue.body.reports[2].kind, 'trial_balance', 'catalogue last document');
  const invalidCatalogueDate = await call(base, reportRoute(SHOP_CODE, '?date=2026-02-31'), { session: owner });
  assertState(invalidCatalogueDate, 422, 'Report · date invalid', 'invalid catalogue date');

  const accounts = await call(base, tenantRoute(SHOP_CODE, '/ledger/accounts?asOf=2026-12-01'), { session: accountant });
  assertEqual(accounts.status, 200, 'ledger accounts status');
  assertEqual(accounts.body.count, 9, 'ledger account count');
  const ledger = await call(base, tenantRoute(SHOP_CODE, '/reporting/ledger/accounts/1200?from=2026-12-01&to=2026-12-01'), {
    session: accountant,
  });
  assertEqual(ledger.status, 200, 'ledger account status');
  assertEqual(ledger.body.title, 'General ledger · 1200 Receivables', 'ledger title');
  assertEqual(ledger.body.rows.length, 2, 'ledger row count');
  assertEqual(ledger.body.rows[0].document, 'INV-0891', 'ledger first document');
  assertEqual(ledger.body.rows[0].debitMinor, 14400, 'ledger first debit');
  assertEqual(ledger.body.rows[1].document, 'INV-0892', 'ledger second document');
  assertEqual(ledger.body.rows[1].balanceMinor, 24000, 'ledger second balance');
  assertEqual(ledger.body.partyLabel, 'All 2', 'ledger party label');
  assertEqual(ledger.body.closingMinor, 24000, 'ledger closing');
  assertEqual(ledger.body.typeLabel, 'asset · control', 'ledger type');
  assert(ledger.body.controls.some((row) => row.label === 'Sum of open items' && row.value === '240.00' && row.holds), 'ledger control tie');
  assert(ledger.body.controls.some((row) => row.label === 'Aging · oldest open' && row.value === '7 days'), 'ledger oldest due');
  const emptyLedger = await call(base, tenantRoute(SHOP_CODE, '/ledger/accounts/2200?from=2026-12-01&to=2026-12-01'), {
    session: accountant,
  });
  assertEqual(emptyLedger.status, 200, 'empty ledger account status');
  assertEqual(emptyLedger.body.rows.length, 0, 'empty ledger row count');
  assertEqual(emptyLedger.body.emptyNote, '— no movement · 0.00 moved nothing', 'empty ledger note');
  const badAccount = await call(base, tenantRoute(SHOP_CODE, '/ledger/accounts/9999'), { session: accountant });
  assertState(badAccount, 404, 'Report · account not found', 'unknown ledger account');

  const trial = await call(base, tenantRoute(SHOP_CODE, '/trial-balance?date=2026-12-01'), { session: accountant });
  assertEqual(trial.status, 200, 'trial balance status');
  assertEqual(trial.body.accountCount, 9, 'trial balance accounts');
  assertEqual(trial.body.totalDebitsMinor, 1260660, 'trial balance debits');
  assertEqual(trial.body.totalCreditsMinor, 1260660, 'trial balance credits');
  assertEqual(trial.body.differenceMinor, 0, 'trial balance difference');
  assertEqual(trial.body.statusLabel, 'Balanced', 'trial balance label');
  assertEqual(trial.body.mappingVersion, 'v3', 'trial balance mapping');
  assertEqual(trial.body.mapping.length, 7, 'trial balance mapping rules');
  assertEqual(trial.body.rows.find((row) => row.code === '1200').closingMinor, 24000, 'trial receivables');
  assertEqual(trial.body.rows.find((row) => row.code === '1300').closingMinor, 291140, 'trial finished goods');
  assertEqual(trial.body.rows.find((row) => row.code === '1310').closingMinor, 133200, 'trial film');
  assertEqual(trial.body.rows.find((row) => row.code === '2100').closingMinor, -690660, 'trial payables');
  assert(trial.body.checks.some((row) => row.label === 'Revenue · from sale documents' && row.value === '5,700.00' && row.holds), 'trial revenue check');
  assert(trial.body.checks.some((row) => row.label === 'Payables · bills less payouts' && row.value === '6,906.60' && row.holds), 'trial payables check');
  const invalidTrialMonth = await call(base, tenantRoute(SHOP_CODE, '/trial-balance?month=2026-13'), { session: accountant });
  assertState(invalidTrialMonth, 422, 'Report · month invalid', 'invalid trial balance month');

  const statements = await call(base, tenantRoute(SHOP_CODE, '/statements?date=2026-12-01'), { session: accountant });
  assertEqual(statements.status, 200, 'statements status');
  assertEqual(statements.body.salesMinor, 570000, 'statement sales');
  assertEqual(statements.body.cogsMinor, 266320, 'statement cogs');
  assertEqual(statements.body.grossMinor, 303680, 'statement gross');
  assertEqual(statements.body.riderVarianceMinor, -8500, 'statement variance');
  assertEqual(statements.body.netMinor, 295180, 'statement net');
  assertEqual(statements.body.costOfBagsSoldCheck, 'Cost of bags sold · 459 × 5.60 + 16 × 5.80 = 2,663.20', 'statement cogs note');
  assertEqual(statements.body.totalAssetsMinor, 985840, 'statement assets');
  assertEqual(statements.body.totalLiabilitiesEquityMinor, 985840, 'statement liabilities and equity');
  assertEqual(statements.body.balanceSheetDifferenceMinor, 0, 'statement balance sheet difference');
  assertEqual(statements.body.cashClosingMinor, 537500, 'statement cash closing');
  assertEqual(statements.body.cashFlowDifferenceMinor, 0, 'statement cash flow difference');
  assert(statements.body.checks.every((row) => row.balanced), 'statement checks hold');
  console.log('PASS ledger, trial balance and statements tie');

  const packJson = await call(base, reportRoute(SHOP_CODE, '/day-close-pack/2026-12-01'), { session: owner });
  assertEqual(packJson.status, 200, 'pack json status');
  assertEqual(packJson.body.kind, 'day_close_pack', 'pack kind');
  assert(packJson.body.sections.some((section) => section.title === 'Money · GH¢'
    && section.totals.includes('6,155.00')), 'pack accounted total');
  assertEqual(packJson.body.signOff.find((row) => row.label === 'Prepared by').value, 'Not recorded', 'pack unsigned prepared');
  const packCsv = await call(base, reportRoute(SHOP_CODE, '/day-close-pack/2026-12-01?format=csv'), { session: owner });
  assertEqual(packCsv.status, 200, 'pack csv status');
  assertIncludes(packCsv.contentType, 'text/csv', 'pack csv content type');
  assertIncludes(packCsv.text, '6,155.00', 'pack csv accounted');
  assertIncludes(packCsv.text, '6,240.00', 'pack csv loaded');
  assertIncludes(packCsv.text, 'Variance · 85.00 short', 'pack csv variance');
  const packHtml = await call(base, reportRoute(SHOP_CODE, '/day-close-pack/2026-12-01?format=html'), { session: owner });
  assertEqual(packHtml.status, 200, 'pack html status');
  assertIncludes(packHtml.contentType, 'text/html', 'pack html content type');
  assertIncludes(packHtml.text, '<table>', 'pack html table');
  assertIncludes(packHtml.text, '6,155.00', 'pack html accounted');
  const packPdf = await callBytes(base, reportRoute(SHOP_CODE, '/day-close-pack/2026-12-01?format=pdf'), { session: owner });
  assertEqual(packPdf.status, 200, 'pack pdf status');
  assertIncludes(packPdf.contentType, 'application/pdf', 'pack pdf content type');
  assertIncludes(packPdf.disposition, 'day-close-2026-12-01.pdf', 'pack pdf filename');
  assertEqual(packPdf.latin1.slice(0, 8), '%PDF-1.4', 'pack pdf header');
  assertIncludes(packPdf.latin1, '6,155.00', 'pack pdf accounted');

  const trialCsv = await call(base, reportRoute(SHOP_CODE, '/trial-balance?month=2026-12&format=csv'), { session: accountant });
  assertEqual(trialCsv.status, 200, 'trial csv status');
  assertIncludes(trialCsv.text, '12,606.60', 'trial csv total');
  assertIncludes(trialCsv.text, '6,906.60', 'trial csv payables');
  const trialHtml = await call(base, reportRoute(SHOP_CODE, '/trial-balance?month=2026-12&format=html'), { session: accountant });
  assertIncludes(trialHtml.text, '12,606.60', 'trial html total');
  const trialPdf = await callBytes(base, reportRoute(SHOP_CODE, '/trial-balance?month=2026-12&format=pdf'), { session: accountant });
  assertEqual(trialPdf.status, 200, 'trial pdf status');
  assertEqual(trialPdf.latin1.slice(0, 8), '%PDF-1.4', 'trial pdf header');
  assertIncludes(trialPdf.latin1, '12,606.60', 'trial pdf total');
  assertIncludes(trialPdf.latin1, '6,906.60', 'trial pdf payables');
  assertIncludes(trialPdf.disposition, 'trial-balance-2026-12-31.pdf', 'trial pdf filename');

  const statementCsv = await call(base, reportRoute(SHOP_CODE, '/customer-statement/C-001?from=2026-12-01&to=2026-12-13&format=csv'), { session: owner });
  assertEqual(statementCsv.status, 200, 'statement csv status');
  assertIncludes(statementCsv.text, 'INV-0891', 'statement csv invoice');
  assertIncludes(statementCsv.text, '144.00', 'statement csv closing');
  const namedStatement = await call(base, reportRoute(SHOP_CODE, '/documents/customer_statement?customer=Maame%20Serwaa%20Provisions&from=2026-12-01&to=2026-12-13&format=json'), { session: owner });
  assertEqual(namedStatement.status, 200, 'statement by customer name status');
  assert(namedStatement.body.sections.some((section) => section.title === 'Account'
    && section.rows.some((row) => row.cells[0] === 'Code' && row.cells[1] === 'C-001')), 'statement by customer name code');
  const statementPdf = await callBytes(base, reportRoute(SHOP_CODE, '/customer-statement/C-001?from=2026-12-01&to=2026-12-13&format=pdf'), { session: owner });
  assertEqual(statementPdf.status, 200, 'statement pdf status');
  assertEqual(statementPdf.latin1.slice(0, 8), '%PDF-1.4', 'statement pdf header');
  assertIncludes(statementPdf.latin1, 'INV-0891', 'statement pdf invoice');
  const badFormat = await call(base, reportRoute(SHOP_CODE, '/trial-balance?month=2026-12&format=xml'), { session: accountant });
  assertState(badFormat, 422, 'Report · format invalid', 'invalid report format');
  const unknownDocument = await call(base, reportRoute(SHOP_CODE, '/documents/bogus'), { session: owner });
  assertState(unknownDocument, 404, 'Report · document not found', 'unknown report document');
  console.log('PASS HTML, CSV and PDF report documents');

  const closed = await call(base, tenantRoute(SHOP_CODE, '/close/day-close/2026-12-01/close'), {
    method: 'POST', session: owner, csrf: owner.csrf,
  });
  assertEqual(closed.status, 200, 'close day status');
  const prepared = await call(base, tenantRoute(SHOP_CODE, '/close/day-close/2026-12-01/signatures/prepare'), {
    method: 'POST', session: accountant, csrf: accountant.csrf,
  });
  assertEqual(prepared.status, 200, 'prepare pack signature');
  const approved = await call(base, tenantRoute(SHOP_CODE, '/close/day-close/2026-12-01/signatures/approve'), {
    method: 'POST', session: owner, csrf: owner.csrf,
  });
  assertEqual(approved.status, 200, 'approve pack signature');
  const signedPack = await call(base, reportRoute(SHOP_CODE, '/day-close-pack/2026-12-01'), { session: owner });
  assertEqual(signedPack.body.status, 'Closed', 'signed pack status');
  assertEqual(signedPack.body.signOff.find((row) => row.label === 'Closed by').value, 'Auntie Akos', 'pack closed by');
  assertEqual(signedPack.body.signOff.find((row) => row.label === 'Prepared by').value, 'Comfort Boateng', 'pack prepared by');
  assertEqual(signedPack.body.signOff.find((row) => row.label === 'Approved by').value, 'Auntie Akos', 'pack approved by');
  const signedPdf = await callBytes(base, reportRoute(SHOP_CODE, '/day-close-pack/2026-12-01?format=pdf'), { session: owner });
  assertIncludes(signedPdf.latin1, 'Comfort Boateng', 'pack pdf prepared by');
  const closedStatements = await call(base, tenantRoute(SHOP_CODE, '/statements?date=2026-12-01'), { session: accountant });
  assertEqual(closedStatements.body.periodStatus, 'closed period', 'statements closed period');
  const health = await call(base, tenantRoute(SHOP_CODE, '/health'));
  assertEqual(health.body.schema.applied, 29, 'schema applied');
  assertEqual(health.body.storage.tables, 97, 'schema tables');
  console.log(`PASS reporting health · schema ${health.body.schema.applied}/${health.body.schema.pending}`
    + ` · ${health.body.storage.tables} tables`
    + ` · SQLite ${Math.round(health.body.storage.sqliteBytes / 1024)} KB`);
  console.log('REPORTING SMOKE PASS');
}

try {
  await main();
} catch (error) {
  console.error(error?.stack ?? String(error));
  if (logs.length > 0) {
    console.error('--- wrangler output ---');
    console.error(logs.join('').slice(-4000));
  }
  process.exitCode = 1;
} finally {
  await stopWorker();
}
process.exit(process.exitCode ?? 0);
