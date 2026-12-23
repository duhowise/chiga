#!/usr/bin/env node
// W4-04 runtime smoke: tax return from posted documents, tax register tie,
// ordered parts, input tax, filing lock and role/CSRF/refusal gates.
//
// Usage:
//   node scripts/smoke-tax.mjs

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
const SHOP_CODE = 'adom-nsuo';
const OWNER_LOGIN = 'owner@adomnsuo.gh';
const OWNER_PASSWORD = 'Str0ng!Pass2026';
const ACCOUNTANT_LOGIN = 'accountant@chiga.local';
const ACCOUNTANT_PASSWORD = 'accountant-pass-1';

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

function taxRoute(suffix = '') {
  return tenantRoute(`/tax${suffix}`);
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

function findCheck(checks, label) {
  const check = checks.find((item) => item.label === label);
  assert(check, `missing check ${label} in ${JSON.stringify(checks.map((item) => item.label))}`);
  return check;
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

async function main() {
  const port = await freePort();
  persistDir = await mkdtemp(path.join(tmpdir(), 'chiga-tax-smoke-'));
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
  assert(!owner.body.permissions.includes('Reporting.TaxReturn.Read'), 'owner cannot read tax return');
  assert(!owner.body.permissions.includes('Reporting.TaxReturn.File'), 'owner cannot file tax return');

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

  const accountant = await createRoleUser(
    'Comfort Boateng',
    ACCOUNTANT_LOGIN,
    ACCOUNTANT_PASSWORD,
    'accountant',
  );
  assert(accountant.body.permissions.includes('Reporting.TaxReturn.Read'), 'accountant tax read');
  assert(accountant.body.permissions.includes('Reporting.TaxReturn.File'), 'accountant tax file');

  const exemptRate = await call(base, configurationRoute('/tax-rates'), {
    method: 'POST',
    session: owner,
    csrf: owner.csrf,
    body: {
      code: 'SACHET-EXEMPT',
      name: 'Sachet water — excise exempt',
      lineCode: 'sachet',
      base: 'line_net',
      effectiveFrom: '2026-01-01',
      effectiveTo: null,
      parts: [
        {
          seq: 1, name: 'VAT', percent: 0, amountType: 'percent', direction: 'output',
          inclusive: false, postingKey: '2200', base: 'line_net',
        },
        {
          seq: 2, name: 'NHIL', percent: 0, amountType: 'percent', direction: 'output',
          inclusive: false, postingKey: '2201', base: 'line_net',
        },
        {
          seq: 3, name: 'GETFund', percent: 0, amountType: 'percent', direction: 'output',
          inclusive: false, postingKey: '2202', base: 'line_net',
        },
      ],
    },
  });
  assertEqual(exemptRate.status, 201, 'exempt tax rate status');

  const bottledLine = await call(base, configurationRoute('/product-lines'), {
    method: 'POST',
    session: owner,
    csrf: owner.csrf,
    body: {
      code: 'bottled',
      atomicUnit: 'bottle',
      unitsPerSellable: 24,
      unitVolumeMl: 500,
      returnable: false,
    },
  });
  assertEqual(bottledLine.status, 201, 'bottled line status');

  const standardRate = await call(base, configurationRoute('/tax-rates'), {
    method: 'POST',
    session: owner,
    csrf: owner.csrf,
    body: {
      code: 'BOTTLED-DISTILLED',
      name: 'Bottled distilled',
      lineCode: 'bottled',
      base: 'line_net',
      effectiveFrom: '2027-01-01',
      effectiveTo: null,
      parts: [
        {
          seq: 1, name: 'VAT', percent: 15, amountType: 'percent', direction: 'output',
          inclusive: false, postingKey: '2200', base: 'line_net',
        },
        {
          seq: 2, name: 'NHIL', percent: 2.5, amountType: 'percent', direction: 'output',
          inclusive: false, postingKey: '2201', base: 'line_net',
        },
        {
          seq: 3, name: 'GETFund', percent: 2.5, amountType: 'percent', direction: 'output',
          inclusive: false, postingKey: '2202', base: 'line_net',
        },
      ],
    },
  });
  assertEqual(standardRate.status, 201, 'standard tax rate status');

  const updatedProduct = await call(base, configurationRoute('/products/SACHET-500-30'), {
    method: 'PUT',
    session: owner,
    csrf: owner.csrf,
    body: {
      name: 'Sachet water, bag of 30',
      volumeMl: 15000,
      shelfLifeDays: 30,
      taxRateCode: 'SACHET-EXEMPT',
    },
  });
  assertEqual(updatedProduct.status, 200, 'product tax rate status');

  const loaded = await call(base, tenantRoute('/fixture/load'), {
    method: 'POST',
    headers: { 'content-type': 'application/json' },
    body: await readFile(FIXTURE, 'utf8'),
  });
  assertEqual(loaded.status, 200, 'fixture load status');
  console.log('PASS tax configuration, product rate and fixture documents');

  const anonymous = await call(base, taxRoute('/return?period=2026-12'));
  assertState(anonymous, 401, 'Session · signed out', 'anonymous tax return');
  const ownerRead = await call(base, taxRoute('/return?period=2026-12'), { session: owner });
  assertState(ownerRead, 403, 'Access · not permitted', 'owner tax return read');
  const badPeriod = await call(base, taxRoute('/return?period=2026-13'), { session: accountant });
  assertState(badPeriod, 422, 'Tax return · period invalid', 'invalid tax period');

  const ret = await call(base, taxRoute('/return?period=2026-12'), { session: accountant });
  assertEqual(ret.status, 200, 'tax return status');
  assertEqual(ret.body.period, '2026-12', 'tax return period');
  assertEqual(ret.body.periodName, 'December 2026', 'tax return period name');
  assertEqual(ret.body.periodLabel, '1 Dec – 31 Dec 2026', 'tax return period label');
  assertEqual(ret.body.basis, 'Documents as posted', 'tax return basis');
  assertEqual(ret.body.statusLabel, 'Open · not filed', 'tax return status label');
  assertEqual(ret.body.subtitle, 'Exempt supplies · one configured line', 'tax return subtitle');
  assertEqual(ret.body.lineCount, 1, 'tax return line count');
  const line = ret.body.lines[0];
  assertEqual(line.line, 'Sachet · 500 ml', 'tax return line label');
  assertEqual(line.rateCode, 'SACHET-EXEMPT', 'tax return rate code');
  assertEqual(line.designation, 'exempt', 'tax return designation');
  assertEqual(line.valueMinor, 570000, 'tax return value');
  assertEqual(line.taxableBaseMinor, 0, 'tax return taxable base');
  assertEqual(line.parts.length, 3, 'tax return part columns');
  assert(line.parts.every((part) => part.taxMinor === 0), 'exempt parts are zero');
  assertEqual(line.totalTaxMinor, 0, 'tax return line tax');
  assertEqual(ret.body.valueMinor, 570000, 'tax return total value');
  assertEqual(ret.body.taxableBaseMinor, 0, 'tax return total base');
  assertEqual(ret.body.outputTaxMinor, 0, 'tax return output tax');
  assertEqual(ret.body.input.chargedMinor, 0, 'input tax charged');
  assertEqual(ret.body.input.claimableMinor, 0, 'input tax claimable');
  assertEqual(ret.body.input.notClaimableMinor, 0, 'input tax not claimable');
  assertEqual(ret.body.input.holds, true, 'input check holds');
  assertEqual(ret.body.position.outputTaxMinor, 0, 'position output');
  assertEqual(ret.body.position.claimableInputMinor, 0, 'position claimable');
  assertEqual(ret.body.position.netPayableMinor, 0, 'position net payable');
  assertEqual(ret.body.position.withholdingMinor, 0, 'position withholding');
  assertEqual(ret.body.position.filedLabel, 'no · period open', 'position filed label');
  assertEqual(ret.body.regime.parts.length, 3, 'regime part count');
  assertEqual(ret.body.regime.parts.map((part) => part.name).join(','), 'VAT,NHIL,GETFund',
    'regime part order');
  assertEqual(ret.body.regime.parts.map((part) => part.percent).join(','), '15,2.5,2.5',
    'regime part percents');
  assertEqual(ret.body.regime.sumPercent, 20, 'regime sum percent');
  assertEqual(ret.body.regime.sumLabel, '20.0 %', 'regime sum label');
  assertEqual(ret.body.regime.rateInForceCode, 'SACHET-EXEMPT', 'regime rate code');
  assertEqual(ret.body.regime.rateInForceLabel, '0.0 % · exempt', 'regime rate label');
  assertEqual(ret.body.checks.length, 3, 'return check count');
  assert(ret.body.checks.every((check) => check.holds), 'return checks hold');
  assertEqual(findCheck(ret.body.checks, 'Check · supplies 5,700.00 · taxable base 0.00').holds,
    true, 'return supplies check');
  assertEqual(findCheck(ret.body.checks, 'Check · taxable base × the parts = output tax').holds,
    true, 'return parts check');
  assertEqual(findCheck(ret.body.checks, 'Check · register = return').holds,
    true, 'return register check');
  console.log('PASS tax return frame 39: supplies, ordered parts, input and position');

  const register = await call(base, taxRoute('/register?period=2026-12'), { session: accountant });
  assertEqual(register.status, 200, 'tax register status');
  assertEqual(register.body.periodLabel, '1 Dec – 31 Dec 2026', 'register period label');
  assertEqual(register.body.basis, 'Documents as posted', 'register basis');
  assertEqual(register.body.statusLabel, 'Open · ties to the return', 'register status');
  assertEqual(register.body.familyCount, 2, 'register family count');
  assertEqual(register.body.documentCount, 21, 'register document count');
  assertEqual(register.body.bags, 475, 'register bags');
  assertEqual(register.body.valueMinor, 570000, 'register value');
  assertEqual(register.body.taxableBaseMinor, 0, 'register taxable base');
  assertEqual(register.body.outputTaxMinor, 0, 'register output tax');
  assertEqual(register.body.returnOutputTaxMinor, 0, 'register return output tax');
  assertEqual(register.body.tiesToReturn, true, 'register ties to return');
  const receipts = register.body.families.find((family) => family.family === 'Sale receipts · cash');
  const invoices = register.body.families.find((family) => family.family === 'Credit invoices');
  assert(receipts && invoices, 'register has receipts and invoices');
  assertEqual(receipts.range, 'SR-1201-*', 'receipt range');
  assertEqual(receipts.designation, 'exempt', 'receipt designation');
  assertEqual(receipts.count, 19, 'receipt count');
  assertEqual(receipts.bags, 455, 'receipt bags');
  assertEqual(receipts.valueMinor, 546000, 'receipt value');
  assertEqual(receipts.taxableBaseMinor, 0, 'receipt base');
  assertEqual(receipts.totalTaxMinor, 0, 'receipt total tax');
  assertEqual(invoices.range, 'INV-0891 · INV-0892', 'invoice range');
  assertEqual(invoices.count, 2, 'invoice count');
  assertEqual(invoices.bags, 20, 'invoice bags');
  assertEqual(invoices.valueMinor, 24000, 'invoice value');
  assertEqual(register.body.checks.length, 3, 'register check count');
  assert(register.body.checks.every((check) => check.holds), 'register checks hold');
  assertEqual(findCheck(register.body.checks, 'Check · 455 + 20 bags = 475 sold').holds,
    true, 'register bags check');
  assertEqual(findCheck(register.body.checks, 'Check · 5,460.00 + 240.00 = 5,700.00').holds,
    true, 'register value check');
  assertEqual(findCheck(register.body.checks, 'Check · register tax = return tax').holds,
    true, 'register tax check');
  console.log('PASS tax register frame 41: 19 receipts + 2 invoices, 475 bags, 5,700.00');

  const noCsrf = await call(base, taxRoute('/filings'), {
    method: 'POST',
    session: accountant,
    body: { period: '2026-12' },
  });
  assertState(noCsrf, 403, 'Access · not permitted', 'tax filing missing CSRF');
  const ownerFile = await call(base, taxRoute('/filings'), {
    method: 'POST',
    session: owner,
    csrf: owner.csrf,
    body: { period: '2026-12' },
  });
  assertState(ownerFile, 403, 'Access · not permitted', 'owner tax filing');
  const malformed = await call(base, taxRoute('/filings'), {
    method: 'POST',
    session: accountant,
    csrf: accountant.csrf,
    body: '{',
  });
  assertState(malformed, 400, 'Tax return · unreadable', 'malformed tax filing');
  const missingPeriod = await call(base, taxRoute('/filings'), {
    method: 'POST',
    session: accountant,
    csrf: accountant.csrf,
    body: {},
  });
  assertState(missingPeriod, 422, 'Tax return · period required', 'tax filing missing period');

  const filing = await call(base, taxRoute('/filings'), {
    method: 'POST',
    session: accountant,
    csrf: accountant.csrf,
    body: { period: '2026-12', note: 'December return checked' },
  });
  assertEqual(filing.status, 201, 'tax filing status');
  assertEqual(filing.body.filingNo, 'TF-0001', 'tax filing number');
  assertEqual(filing.body.status, 'filed', 'tax filing state');
  assertEqual(filing.body.statusLabel, 'Filed · locked', 'tax filing label');
  assertEqual(filing.body.outputTaxMinor, 0, 'tax filing output');
  assertEqual(filing.body.netPayableMinor, 0, 'tax filing net payable');
  assertEqual(filing.body.lineCount, 1, 'tax filing line count');
  assertEqual(filing.body.filedBy, 'Comfort Boateng', 'tax filing actor');
  assertEqual(filing.body.note, 'December return checked', 'tax filing note');
  const duplicate = await call(base, taxRoute('/filings'), {
    method: 'POST',
    session: accountant,
    csrf: accountant.csrf,
    body: { period: '2026-12' },
  });
  assertState(duplicate, 409, 'Tax return · already filed', 'duplicate tax filing');
  const listed = await call(base, taxRoute('/filings'), { session: accountant });
  assertEqual(listed.status, 200, 'tax filings list status');
  assertEqual(listed.body.count, 1, 'tax filings list count');
  const one = await call(base, taxRoute('/filings/TF-0001'), { session: accountant });
  assertEqual(one.status, 200, 'tax filing get status');
  assertEqual(one.body.filingNo, 'TF-0001', 'tax filing get number');
  const filedReturn = await call(base, taxRoute('/return?period=2026-12'), { session: accountant });
  assertEqual(filedReturn.body.filed, true, 'tax return filed flag');
  assertEqual(filedReturn.body.statusLabel, 'Filed · locked', 'tax return filed label');
  assertEqual(filedReturn.body.position.filedLabel, 'yes · locked', 'tax return position filed');
  assertEqual(filedReturn.body.filing.filingNo, 'TF-0001', 'tax return filing link');
  const filedRegister = await call(base, taxRoute('/register?period=2026-12'), { session: accountant });
  assertEqual(filedRegister.body.filed, true, 'tax register filed flag');
  assertEqual(filedRegister.body.statusLabel, 'Filed · locked', 'tax register filed label');
  console.log('PASS filing lock: TF-0001, duplicate refusal and frozen period');

  const health = await call(base, tenantRoute('/health'));
  assertEqual(health.status, 200, 'health status');
  assertEqual(health.body.schema.applied, 29, 'schema applied');
  assertEqual(health.body.schema.pending, 0, 'schema pending');
  assertEqual(health.body.schema.latest, '0029 · ops request errors', 'schema latest');
  assertEqual(health.body.storage.tables, 97, 'schema tables');
  console.log(
    `PASS tax health · schema ${health.body.schema.applied}/${health.body.schema.pending}`
      + ` · ${health.body.storage.tables} tables`
      + ` · SQLite ${Math.round(health.body.storage.sqliteBytes / 1024)} KB`,
  );
  console.log('TAX SMOKE PASS');
}

main()
  .catch((error) => {
    console.error(`TAX SMOKE FAILED: ${error.message}`);
    if (logs.length) {
      console.error(logs.join(''));
    }
    process.exitCode = 1;
  })
  .finally(async () => {
    await stopWorker();
    process.exit(process.exitCode ?? 0);
  });
