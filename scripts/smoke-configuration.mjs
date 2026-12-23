#!/usr/bin/env node
// W1-01 runtime smoke: public onboarding, duplicate/validation refusals,
// effective-dated shop settings, the blank retention register and the import
// block, all through a fresh local workerd.
//
// Usage:
//   node scripts/smoke-configuration.mjs
//   CHIGA_CONFIGURATION_URL=http://127.0.0.1:8799 node scripts/smoke-configuration.mjs

import { spawn } from 'node:child_process';
import { stopWranglerTree } from './wrangler-worker.mjs';
import { mkdtemp, rm } from 'node:fs/promises';
import { tmpdir } from 'node:os';
import net from 'node:net';
import path from 'node:path';
import { fileURLToPath } from 'node:url';
import { signupBody, signupEmailCode } from './smoke-signup.mjs';

const ROOT = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '..');
const WORKER_DIR = path.join(ROOT, 'src', 'Chiga.Worker');
const COOKIE_NAME = '__Host-chiga_session';
const CSRF_HEADER = 'x-csrf-token';
const SHOP_CODE = 'adom-nsuo';
const OWNER_LOGIN = 'owner@adomnsuo.gh';
const OWNER_PASSWORD = 'Str0ng!Pass2026';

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

function shiftDate(isoDate, days) {
  const date = new Date(`${isoDate}T00:00:00.000Z`);
  date.setUTCDate(date.getUTCDate() + days);
  return date.toISOString().slice(0, 10);
}

function settingsRoute(suffix = '') {
  return `/api/v1/tenants/${encodeURIComponent(SHOP_CODE)}/configuration/settings${suffix}`;
}

function retentionRoute() {
  return `/api/v1/tenants/${encodeURIComponent(SHOP_CODE)}/configuration/retention`;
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

function validOnboarding(overrides = {}) {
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
    ...overrides,
  };
}

async function main() {
  let base = process.env.CHIGA_CONFIGURATION_URL?.replace(/\/$/, '') ?? null;
  if (!base) {
    const port = await freePort();
    persistDir = await mkdtemp(path.join(tmpdir(), 'chiga-configuration-smoke-'));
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

  const today = new Date().toISOString().slice(0, 10);
  const future = shiftDate(today, 1);
  const yesterday = shiftDate(today, -1);

  // 1. Onboarding validation refuses malformed and incomplete shops before
  // creating a tenant.
  const malformed = await call(base, '/api/v1/public/onboarding', {
    method: 'POST',
    body: '{',
  });
  assertState(malformed, 400, 'Setup · unreadable', 'malformed onboarding');

  const badCases = [
    [{ shopName: '' }, 'Setup · trading name required'],
    [{ shopCode: 'Adom Nsuo!' }, 'Setup · shop code invalid'],
    [{ bagPriceMinor: 0 }, 'Setup · bag price invalid'],
    [{ momoMsisdn: null }, 'Setup · wallet number required'],
    [{ currency: 'cedis' }, 'Setup · currency invalid'],
    [{ unitsPerBag: 0 }, 'Setup · units per bag invalid'],
  ];
  for (const [overrides, state] of badCases) {
    const refused = await call(base, '/api/v1/public/onboarding', {
      method: 'POST',
      body: validOnboarding(overrides),
    });
    assertState(refused, 422, state, `onboarding refusal ${state}`);
  }
  console.log('PASS onboarding validation refusals');

  // Sign-up email confirmation (CHIGA-D-140): the code route validates the
  // address, mails a branded template code and the shop opens only with it.
  const emailBad = await call(base, '/api/v1/public/onboarding/email', {
    method: 'POST',
    body: { email: 'not-an-email', shopName: 'Adom Nsuo Pure Water' },
  });
  assertState(emailBad, 422, 'Email · invalid', 'onboarding email invalid');
  const emailNoCode = await call(base, '/api/v1/public/onboarding', {
    method: 'POST',
    body: { ...validOnboarding(), ownerEmail: OWNER_LOGIN },
  });
  assertState(emailNoCode, 422, 'Email code · required', 'onboarding without email code');
  const emailCode = await signupEmailCode(call, base, OWNER_LOGIN, 'Adom Nsuo Pure Water');
  const codeMail = (await call(base, '/api/v1/public/mail-sink')).body.mails
    .find((mail) => mail.to === OWNER_LOGIN && mail.subject === 'Chiga · Verify email');
  assert(codeMail && codeMail.html.startsWith('<!doctype html>') && codeMail.html.includes(emailCode),
    'sign-up code mail carries the branded template and the code');
  const emailWrongCode = await call(base, '/api/v1/public/onboarding', {
    method: 'POST',
    body: {
      ...validOnboarding(),
      ownerEmail: OWNER_LOGIN,
      emailCode: emailCode === '000000' ? '111111' : '000000',
    },
  });
  assertState(emailWrongCode, 422, 'Email code · invalid', 'onboarding wrong email code');
  const emailBadAddress = await call(base, '/api/v1/public/onboarding', {
    method: 'POST',
    body: { ...validOnboarding(), ownerEmail: 'not-an-email', emailCode },
  });
  assertState(emailBadAddress, 422, 'Setup · email invalid', 'onboarding invalid email');
  const emailMissingAddress = await call(base, '/api/v1/public/onboarding', {
    method: 'POST',
    body: { ...validOnboarding(), ownerEmail: '', emailCode },
  });
  assertState(emailMissingAddress, 422, 'Setup · email required', 'onboarding missing email');
  console.log('PASS sign-up email confirmation refusals and code mail');

  // 2. A valid onboarding creates the owner, settings, sachet product/price
  // and the cash plus MoMo accounts. The same shop code is refused once.
  const created = await call(base, '/api/v1/public/onboarding', {
    method: 'POST',
    body: await signupBody(base, call, validOnboarding()),
  });
  assertEqual(created.status, 201, 'onboarding status');
  assertEqual(created.body.tenantId, SHOP_CODE, 'onboarding tenantId');
  assertEqual(created.body.shopCode, SHOP_CODE, 'onboarding shopCode');
  assertEqual(created.body.shopName, 'Adom Nsuo Pure Water', 'onboarding shopName');
  assertEqual(created.body.ownerLogin, OWNER_LOGIN, 'onboarding ownerLogin');
  assertEqual(created.body.productSku, 'SACHET-BAG', 'onboarding productSku');
  assertEqual(created.body.cashAccountCode, 'cash', 'onboarding cash account');
  assertEqual(created.body.momoAccountCode, 'momo', 'onboarding momo account');

  const duplicate = await call(base, '/api/v1/public/onboarding', {
    method: 'POST',
    body: await signupBody(base, call, validOnboarding()),
  });
  assertState(duplicate, 409, 'Setup · shop code exists', 'duplicate onboarding');
  console.log('PASS public onboarding');

  const health = await call(base, `/api/v1/tenants/${SHOP_CODE}/health`);
  assertEqual(health.status, 200, 'tenant health status');
  assertEqual(health.body.name, 'Adom Nsuo Pure Water', 'tenant health name');
  assertEqual(health.body.schema.applied, 29, 'tenant schema applied');
  assertEqual(health.body.schema.latest, '0029 · ops request errors', 'tenant schema latest');
  assertEqual(health.body.storage.tables, 97, 'tenant tables');
  console.log(
    `PASS tenant health · schema ${health.body.schema.applied}/${health.body.schema.pending}`
      + ` · ${health.body.storage.tables} tables · SQLite ${Math.round(health.body.storage.sqliteBytes / 1024)} KB`,
  );

  // 3. Configuration routes refuse an anonymous request and mutations without
  // the session CSRF token.
  const anonymousSettings = await call(base, settingsRoute());
  assertState(anonymousSettings, 401, 'Session · signed out', 'anonymous settings');
  const anonymousRetention = await call(base, retentionRoute());
  assertState(anonymousRetention, 401, 'Session · signed out', 'anonymous retention');

  const signedIn = await call(base, `/api/v1/tenants/${SHOP_CODE}/access/sessions`, {
    method: 'POST',
    body: { login: OWNER_LOGIN, password: OWNER_PASSWORD },
  });
  assertEqual(signedIn.status, 200, 'owner sign-in status');
  const session = toSession(signedIn, 'owner sign-in');
  for (const permission of [
    'Configuration.Settings.Read',
    'Configuration.Settings.Write',
    'Configuration.Retention.Read',
    'Configuration.Retention.Write',
  ]) {
    assert(session.body.permissions.includes(permission), `owner missing ${permission}`);
  }
  const ownerEmail = await call(base, `/api/v1/tenants/${SHOP_CODE}/access/email`, { session });
  assertEqual(ownerEmail.status, 200, 'owner email state status');
  assertEqual(ownerEmail.body.email, OWNER_LOGIN, 'owner email confirmed');
  assertEqual(ownerEmail.body.verified, true, 'owner email verified at sign-up');
  console.log('PASS configuration auth gates');

  // 4. Shop settings are effective dated; a blank value is real; same-date
  // writes correct the row instead of duplicating it.
  const initialSettings = await call(base, settingsRoute(), { session });
  assertEqual(initialSettings.status, 200, 'settings list status');
  assertEqual(initialSettings.body.items.length, 3, 'initial settings count');
  const initialByName = Object.fromEntries(initialSettings.body.items.map((item) => [item.key, item]));
  assertEqual(initialByName['shop.name'].value, 'Adom Nsuo Pure Water', 'shop.name value');
  assertEqual(initialByName['shop.name'].effectiveFrom, today, 'shop.name effectiveFrom');
  assertEqual(initialByName['shop.name'].authority, 'Owner', 'shop.name authority');
  assertEqual(initialByName['shop.manifest_name'].value, 'Adom Nsuo', 'shop.manifest_name value');
  assertEqual(initialByName['shop.payment_instruction'].value, 'Pay MTN MoMo · 024 400 0001',
    'shop.payment_instruction value');

  const todayName = await call(base, settingsRoute('/shop.name?as_of=' + today), { session });
  assertEqual(todayName.status, 200, 'today setting status');
  assertEqual(todayName.body.value, 'Adom Nsuo Pure Water', 'today setting value');
  const beforeName = await call(base, settingsRoute('/shop.name?as_of=' + yesterday), { session });
  assertState(beforeName, 404, 'Settings · not found', 'setting before effective date');
  const missingName = await call(base, settingsRoute('/not.a.setting'), { session });
  assertState(missingName, 404, 'Settings · not found', 'missing setting');

  const noCsrf = await call(base, settingsRoute('/shop.name'), {
    method: 'PUT',
    session,
    body: { value: 'Should be refused', effectiveFrom: today },
  });
  assertState(noCsrf, 403, 'Access · not permitted', 'settings put without CSRF');

  const futurePut = await call(base, settingsRoute('/shop.name'), {
    method: 'PUT',
    session,
    csrf: session.csrf,
    body: { value: 'Adom Nsuo Ltd', effectiveFrom: future },
  });
  assertEqual(futurePut.status, 200, 'future setting status');
  assertEqual(futurePut.body.effectiveFrom, future, 'future setting effectiveFrom');
  const stillToday = await call(base, settingsRoute('/shop.name?as_of=' + today), { session });
  assertEqual(stillToday.body.value, 'Adom Nsuo Pure Water', 'today unchanged by future setting');
  const onFuture = await call(base, settingsRoute('/shop.name?as_of=' + future), { session });
  assertEqual(onFuture.body.value, 'Adom Nsuo Ltd', 'future setting takes effect');

  const correction = await call(base, settingsRoute('/shop.name'), {
    method: 'PUT',
    session,
    csrf: session.csrf,
    body: { value: 'Adom Nsuo Limited', effectiveFrom: today },
  });
  assertEqual(correction.status, 200, 'same-date correction status');
  assertEqual(correction.body.value, 'Adom Nsuo Limited', 'same-date correction value');
  const listAfterCorrection = await call(base, settingsRoute(), { session });
  assertEqual(listAfterCorrection.body.items.length, 4, 'same-date correction did not add a row');

  const blankValue = await call(base, settingsRoute('/shop.manifest_name'), {
    method: 'PUT',
    session,
    csrf: session.csrf,
    body: { value: '', effectiveFrom: today },
  });
  assertEqual(blankValue.status, 200, 'blank setting status');
  assertEqual(blankValue.body.value, '', 'blank setting value');
  const blankRead = await call(base, settingsRoute('/shop.manifest_name?as_of=' + today), { session });
  assertEqual(blankRead.body.value, '', 'blank setting reads back');

  const invalidDate = await call(base, settingsRoute('/shop.name'), {
    method: 'PUT',
    session,
    csrf: session.csrf,
    body: { value: 'Adom', effectiveFrom: '17/12/2026' },
  });
  assertState(invalidDate, 422, 'Settings · effective from invalid', 'setting invalid date');
  const blankKey = await call(base, settingsRoute('/%20'), {
    method: 'PUT',
    session,
    csrf: session.csrf,
    body: { value: 'Adom', effectiveFrom: today },
  });
  assertState(blankKey, 422, 'Settings · key required', 'setting blank key');
  console.log('PASS effective-dated shop settings');

  // 5. Retention ships blank and import-blocked; a blank row is a real record;
  // invalid periods and silent shortening are refused; every class at or above
  // the 72-month floor releases the import block.
  const initialRetention = await call(base, retentionRoute(), { session });
  assertEqual(initialRetention.status, 200, 'retention status');
  assertEqual(initialRetention.body.importBlocked, true, 'retention importBlocked');
  assertEqual(initialRetention.body.blockCode, 'retention_unconfigured', 'retention blockCode');
  assertEqual(initialRetention.body.classesUnconfigured, 6, 'retention unconfigured count');
  assertEqual(
    initialRetention.body.classes.map((row) => row.recordClass).join(','),
    'production,quality,stock,sales,money,identity',
    'retention record classes',
  );
  assertEqual(
    initialRetention.body.classes.map((row) => row.recordClassLabel).join(','),
    'Production,Quality,Stock,Sales,Money,Identity',
    'retention record class labels',
  );
  assert(initialRetention.body.classes.every((row) =>
    row.periodMonths === null && row.effectiveFrom === null && row.state === 'unconfigured'),
  'retention starts blank');

  const retentionNoCsrf = await call(base, retentionRoute(), {
    method: 'POST',
    session,
    body: { recordClass: 'production', periodMonths: 72, effectiveFrom: today },
  });
  assertState(retentionNoCsrf, 403, 'Access · not permitted', 'retention post without CSRF');

  const retentionRefusals = [
    [{ recordClass: 'production', periodMonths: 0, effectiveFrom: today },
      422, 'Retention · period invalid'],
    [{ recordClass: 'production', periodMonths: 36, effectiveFrom: today },
      422, 'Retention · below statutory floor'],
    [{ recordClass: 'everything', periodMonths: 84, effectiveFrom: today },
      422, 'Retention · record class unknown'],
    [{ recordClass: 'production', periodMonths: 72, effectiveFrom: '17/12/2026' },
      422, 'Retention · effective from invalid'],
  ];
  for (const [body, status, state] of retentionRefusals) {
    const refused = await call(base, retentionRoute(), {
      method: 'POST',
      session,
      csrf: session.csrf,
      body,
    });
    assertState(refused, status, state, `retention refusal ${state}`);
  }

  const blankRow = await call(base, retentionRoute(), {
    method: 'POST',
    session,
    csrf: session.csrf,
    body: {
      recordClass: 'production',
      periodMonths: null,
      effectiveFrom: today,
      authority: 'counsel',
      note: 'counsel has not answered',
    },
  });
  assertEqual(blankRow.status, 201, 'blank retention row status');
  assertEqual(blankRow.body.importBlocked, true, 'blank row keeps import blocked');
  const blankProduction = blankRow.body.classes.find((row) => row.recordClass === 'production');
  assertEqual(blankProduction.periodMonths, null, 'blank retention period');
  assertEqual(blankProduction.effectiveFrom, today, 'blank retention effectiveFrom');
  assertEqual(blankProduction.authority, 'counsel', 'blank retention authority');
  assertEqual(blankProduction.state, 'unconfigured', 'blank retention state');

  let complete = null;
  for (const recordClass of ['production', 'quality', 'stock', 'sales', 'money', 'identity']) {
    const answered = await call(base, retentionRoute(), {
      method: 'POST',
      session,
      csrf: session.csrf,
      body: { recordClass, periodMonths: 72, effectiveFrom: today, authority: 'counsel' },
    });
    assertEqual(answered.status, 201, `retention set ${recordClass} status`);
    complete = answered.body;
  }
  assertEqual(complete.importBlocked, false, 'complete retention importBlocked');
  assertEqual(complete.blockCode, null, 'complete retention blockCode');
  assertEqual(complete.classesUnconfigured, 0, 'complete retention unconfigured');
  assert(complete.classes.every((row) => row.state === 'set' && row.periodMonths === 72),
    'complete retention classes set');

  const longer = await call(base, retentionRoute(), {
    method: 'POST',
    session,
    csrf: session.csrf,
    body: { recordClass: 'sales', periodMonths: 96, effectiveFrom: today, authority: 'counsel' },
  });
  assertEqual(longer.status, 201, 'longer retention status');
  assertEqual(
    longer.body.classes.find((row) => row.recordClass === 'sales').periodMonths,
    96,
    'longer retention period',
  );
  const shortenRefused = await call(base, retentionRoute(), {
    method: 'POST',
    session,
    csrf: session.csrf,
    body: { recordClass: 'sales', periodMonths: 84, effectiveFrom: today, authority: 'counsel' },
  });
  assertState(shortenRefused, 422, 'Retention · reason required', 'shorten without note');
  const shortenWithNote = await call(base, retentionRoute(), {
    method: 'POST',
    session,
    csrf: session.csrf,
    body: {
      recordClass: 'sales',
      periodMonths: 84,
      effectiveFrom: today,
      authority: 'counsel',
      note: 'the authority revised the period down',
    },
  });
  assertEqual(shortenWithNote.status, 201, 'shorten with note status');
  assertEqual(
    shortenWithNote.body.classes.find((row) => row.recordClass === 'sales').periodMonths,
    84,
    'shorten with note period',
  );
  console.log('PASS retention register and import block');

  console.log('CONFIGURATION SMOKE PASS');
  return 0;
}

let exitCode = 0;
try {
  exitCode = await main();
} catch (error) {
  console.error(`CONFIGURATION SMOKE FAIL — ${error?.message ?? error}`);
  if (logs.length > 0) {
    console.error('--- worker log tail ---');
    console.error(logs.join('').slice(-3000));
  }
  exitCode = 1;
} finally {
  await stopWorker();
}
process.exit(exitCode);
