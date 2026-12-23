#!/usr/bin/env node
// W1-03 runtime smoke: effective-dated tiered price lists, one tax rate with
// ordered parts, and append-only credit terms through a fresh local workerd.
//
// Usage:
//   node scripts/smoke-pricing.mjs
//   CHIGA_PRICING_URL=http://127.0.0.1:8799 node scripts/smoke-pricing.mjs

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
const OWNER_NAME = 'Ama Mensah';
const CUSTOMER = 'Maame Serwaa Provisions';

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

function isoToday() {
  return new Date().toISOString().slice(0, 10);
}

function isoAdd(days) {
  const date = new Date();
  date.setUTCDate(date.getUTCDate() + days);
  return date.toISOString().slice(0, 10);
}

function dayBefore(iso) {
  const date = new Date(`${iso}T00:00:00Z`);
  date.setUTCDate(date.getUTCDate() - 1);
  return date.toISOString().slice(0, 10);
}

function configurationRoute(suffix = '') {
  return `/api/v1/tenants/${encodeURIComponent(SHOP_CODE)}/configuration${suffix}`;
}

function priceListsRoute() {
  return configurationRoute('/price-lists');
}

function taxRatesRoute(suffix = '') {
  return configurationRoute(`/tax-rates${suffix}`);
}

function creditTermsRoute(suffix = '') {
  return configurationRoute(`/credit-terms${suffix}`);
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

function priceBody(mutate = {}) {
  return {
    sku: 'SACHET-BAG',
    customerTier: 'retail',
    scope: 'Opening',
    priceMinor: 1200,
    currency: 'GHS',
    effectiveFrom: isoToday(),
    effectiveTo: null,
    ...mutate,
  };
}

function rateBody(mutate = {}) {
  return {
    code: 'VAT-STD',
    name: 'Standard rate',
    lineCode: 'sachet',
    base: 'line_net',
    effectiveFrom: isoToday(),
    effectiveTo: null,
    parts: [{
      seq: 1,
      name: 'VAT',
      percent: 15,
      amountType: 'percent',
      direction: 'output',
      inclusive: false,
      postingKey: '2200',
      base: 'line_net',
    }],
    ...mutate,
  };
}

function termsBody(mutate = {}) {
  return {
    customer: CUSTOMER,
    limitMinor: 20000,
    currency: 'GHS',
    days: 7,
    effectiveFrom: isoAdd(-2),
    note: null,
    ...mutate,
  };
}

async function main() {
  let base = process.env.CHIGA_PRICING_URL?.replace(/\/$/, '') ?? null;
  if (!base) {
    const port = await freePort();
    persistDir = await mkdtemp(path.join(tmpdir(), 'chiga-pricing-smoke-'));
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

  const anonymousPrices = await call(base, priceListsRoute());
  assertState(anonymousPrices, 401, 'Session · signed out', 'anonymous price lists');
  const anonymousRates = await call(base, taxRatesRoute());
  assertState(anonymousRates, 401, 'Session · signed out', 'anonymous tax rates');
  const anonymousTerms = await call(base, creditTermsRoute());
  assertState(anonymousTerms, 401, 'Session · signed out', 'anonymous credit terms');

  const signedIn = await call(base, `/api/v1/tenants/${SHOP_CODE}/access/sessions`, {
    method: 'POST',
    body: { login: OWNER_LOGIN, password: OWNER_PASSWORD },
  });
  assertEqual(signedIn.status, 200, 'owner sign-in status');
  const session = toSession(signedIn, 'owner sign-in');
  for (const permission of [
    'Configuration.PriceLists.Read',
    'Configuration.PriceLists.Write',
    'Configuration.TaxRates.Read',
    'Configuration.TaxRates.Write',
    'Configuration.CreditTerms.Read',
    'Configuration.CreditTerms.Write',
  ]) {
    assert(session.body.permissions.includes(permission), `owner missing ${permission}`);
  }

  const noCsrfPrice = await call(base, priceListsRoute(), {
    method: 'POST',
    session,
    body: priceBody(),
  });
  assertState(noCsrfPrice, 403, 'Access · not permitted', 'price list without CSRF');
  const noCsrfRate = await call(base, taxRatesRoute(), {
    method: 'POST',
    session,
    body: rateBody(),
  });
  assertState(noCsrfRate, 403, 'Access · not permitted', 'tax rate without CSRF');
  const noCsrfTerms = await call(base, creditTermsRoute(), {
    method: 'POST',
    session,
    body: termsBody(),
  });
  assertState(noCsrfTerms, 403, 'Access · not permitted', 'credit terms without CSRF');
  console.log('PASS pricing auth gates');

  // 1. Price list: the onboarding opening price is the first effective-dated
  // row; a future price closes the prior open window and appends a scheduled
  // row; tiers and scopes are separate; a closed-window overlap is refused.
  const today = isoToday();
  const futureFrom = isoAdd(15);
  const initialPrices = await call(base, priceListsRoute(), { session });
  assertEqual(initialPrices.status, 200, 'initial price list status');
  assertEqual(initialPrices.body.total, 1, 'initial price count');
  assertEqual(initialPrices.body.current, 1, 'initial current count');
  const opening = initialPrices.body.items[0];
  assertEqual(opening.sku, 'SACHET-BAG', 'opening sku');
  assertEqual(opening.unitLabel, 'Bag · 30 × 500 ml', 'opening unit label');
  assertEqual(opening.customerTier, 'retail', 'opening tier');
  assertEqual(opening.scope, 'Opening', 'opening scope');
  assertEqual(opening.priceMinor, 1200, 'opening price');
  assertEqual(opening.currency, 'GHS', 'opening currency');
  assertEqual(opening.effectiveFrom, today, 'opening from');
  assertEqual(opening.effectiveTo, null, 'opening to');
  assertEqual(opening.createdBy, OWNER_NAME, 'opening recorded by');
  assertEqual(opening.usedBy, 'load-out · sale · credit', 'opening used by');
  assertEqual(opening.status, 'current', 'opening status');

  const malformedPrice = await call(base, priceListsRoute(), {
    method: 'POST', session, csrf: session.csrf, body: '{',
  });
  assertState(malformedPrice, 400, 'Price list · unreadable', 'malformed price');
  const missingPrice = await call(base, priceListsRoute(), {
    method: 'POST', session, csrf: session.csrf, body: priceBody({ sku: ' ' }),
  });
  assertState(missingPrice, 422, 'Price list · unit required', 'blank unit');
  const unknownPrice = await call(base, priceListsRoute(), {
    method: 'POST', session, csrf: session.csrf, body: priceBody({ sku: 'MISSING' }),
  });
  assertState(unknownPrice, 404, 'Price list · unit not found', 'unknown unit');
  const badTier = await call(base, priceListsRoute(), {
    method: 'POST', session, csrf: session.csrf, body: priceBody({ customerTier: 'wholesale' }),
  });
  assertState(badTier, 422, 'Price list · tier invalid', 'bad tier');
  const badScope = await call(base, priceListsRoute(), {
    method: 'POST', session, csrf: session.csrf, body: priceBody({ scope: ' ' }),
  });
  assertState(badScope, 422, 'Price list · scope required', 'blank scope');
  const badPrice = await call(base, priceListsRoute(), {
    method: 'POST', session, csrf: session.csrf, body: priceBody({ priceMinor: -1 }),
  });
  assertState(badPrice, 422, 'Price list · price invalid', 'negative price');
  const badCurrency = await call(base, priceListsRoute(), {
    method: 'POST', session, csrf: session.csrf, body: priceBody({ currency: 'cedis' }),
  });
  assertState(badCurrency, 422, 'Price list · currency invalid', 'bad price currency');
  const badPriceDate = await call(base, priceListsRoute(), {
    method: 'POST', session, csrf: session.csrf, body: priceBody({ effectiveFrom: '1 Dec 2026' }),
  });
  assertState(badPriceDate, 422, 'Price list · effective from invalid', 'bad price date');
  const badWindow = await call(base, priceListsRoute(), {
    method: 'POST',
    session,
    csrf: session.csrf,
    body: priceBody({ effectiveFrom: isoAdd(10), effectiveTo: isoAdd(1) }),
  });
  assertState(badWindow, 422, 'Price list · window invalid', 'bad price window');
  const badPriceDateQuery = await call(base, priceListsRoute() + '?as_of=bad', { session });
  assertState(badPriceDateQuery, 422, 'Price list · date invalid', 'bad price query date');

  const scheduled = await call(base, priceListsRoute(), {
    method: 'POST',
    session,
    csrf: session.csrf,
    body: priceBody({ priceMinor: 1250, effectiveFrom: futureFrom }),
  });
  assertEqual(scheduled.status, 201, 'schedule price status');
  assertEqual(scheduled.body.status, 'scheduled', 'scheduled status');
  assertEqual(scheduled.body.priceMinor, 1250, 'scheduled price');
  assertEqual(scheduled.body.createdBy, OWNER_NAME, 'scheduled recorded by');

  const afterSchedule = await call(base, priceListsRoute(), { session });
  assertEqual(afterSchedule.body.total, 2, 'two price rows');
  assertEqual(afterSchedule.body.current, 1, 'one current price');
  assertEqual(afterSchedule.body.scheduled, 1, 'one scheduled price');
  const closedOpening = afterSchedule.body.items.find(
    (item) => item.effectiveFrom === today && item.customerTier === 'retail',
  );
  assertEqual(closedOpening.effectiveTo, dayBefore(futureFrom), 'opening window closed');

  const distributor = await call(base, priceListsRoute(), {
    method: 'POST',
    session,
    csrf: session.csrf,
    body: priceBody({
      customerTier: 'distributor',
      priceMinor: 1100,
      effectiveFrom: futureFrom,
    }),
  });
  assertEqual(distributor.status, 201, 'distributor price status');
  assertEqual(distributor.body.customerTier, 'distributor', 'distributor tier');
  assertEqual(distributor.body.status, 'scheduled', 'distributor status');

  const otherScope = await call(base, priceListsRoute(), {
    method: 'POST',
    session,
    csrf: session.csrf,
    body: priceBody({
      scope: 'Tema',
      priceMinor: 1150,
      effectiveFrom: isoAdd(1),
      effectiveTo: isoAdd(10),
    }),
  });
  assertEqual(otherScope.status, 201, 'other scope price status');
  const overlapPrice = await call(base, priceListsRoute(), {
    method: 'POST',
    session,
    csrf: session.csrf,
    body: priceBody({
      scope: 'Tema',
      priceMinor: 1300,
      effectiveFrom: isoAdd(5),
      effectiveTo: isoAdd(20),
    }),
  });
  assertState(overlapPrice, 422, 'Price list · overlaps', 'overlapping price');

  const futureList = await call(
    base,
    priceListsRoute() + `?as_of=${encodeURIComponent(futureFrom)}`,
    { session },
  );
  assertEqual(futureList.status, 200, 'future price list status');
  const futureRow = futureList.body.items.find(
    (item) => item.customerTier === 'retail' && item.scope === 'Opening'
      && item.effectiveFrom === futureFrom,
  );
  const oldRow = futureList.body.items.find(
    (item) => item.customerTier === 'retail' && item.scope === 'Opening'
      && item.effectiveFrom === today,
  );
  assertEqual(futureRow.status, 'current', 'future row current on its date');
  assertEqual(oldRow.status, 'superseded', 'old row superseded on new date');
  console.log('PASS price list tiers, dating and overlap refusal');

  // 2. Tax rates: one rate with ordered parts on their bases, sum-of-parts
  // total, overlap refusal and closing a window before a replacement.
  const bottledLine = await call(base, configurationRoute('/product-lines'), {
    method: 'POST',
    session,
    csrf: session.csrf,
    body: { code: 'bottled', atomicUnit: 'carton', unitsPerSellable: 24, unitVolumeMl: 500, returnable: false },
  });
  assertEqual(bottledLine.status, 201, 'create bottled line for tax rate');

  const initialRates = await call(base, taxRatesRoute(), { session });
  assertEqual(initialRates.status, 200, 'initial tax rates status');
  assertEqual(initialRates.body.total, 0, 'initial tax rates total');
  assertEqual(initialRates.body.parts, 0, 'initial tax parts total');
  assertEqual(initialRates.body.inForce, 0, 'initial tax rates in force');

  const malformedRate = await call(base, taxRatesRoute(), {
    method: 'POST', session, csrf: session.csrf, body: '{',
  });
  assertState(malformedRate, 400, 'Tax rate · unreadable', 'malformed tax rate');
  const missingCode = await call(base, taxRatesRoute(), {
    method: 'POST', session, csrf: session.csrf, body: rateBody({ code: ' ' }),
  });
  assertState(missingCode, 422, 'Tax rate · code required', 'missing tax code');
  const unknownLine = await call(base, taxRatesRoute(), {
    method: 'POST', session, csrf: session.csrf, body: rateBody({ lineCode: 'unknown' }),
  });
  assertState(unknownLine, 404, 'Tax rate · product line not found', 'unknown tax line');
  const badBase = await call(base, taxRatesRoute(), {
    method: 'POST', session, csrf: session.csrf, body: rateBody({ base: 'gross' }),
  });
  assertState(badBase, 422, 'Tax rate · base invalid', 'bad tax base');
  const noParts = await call(base, taxRatesRoute(), {
    method: 'POST', session, csrf: session.csrf, body: rateBody({ parts: [] }),
  });
  assertState(noParts, 422, 'Tax rate · parts required', 'empty tax parts');
  const duplicateSeq = await call(base, taxRatesRoute(), {
    method: 'POST',
    session,
    csrf: session.csrf,
    body: rateBody({
      parts: [
        rateBody().parts[0],
        rateBody().parts[0],
      ],
    }),
  });
  assertState(duplicateSeq, 422, 'Tax rate · part sequence duplicate', 'duplicate part sequence');
  const badPercent = await call(base, taxRatesRoute(), {
    method: 'POST',
    session,
    csrf: session.csrf,
    body: rateBody({ parts: [{ ...rateBody().parts[0], percent: 101 }] }),
  });
  assertState(badPercent, 422, 'Tax rate · percent invalid', 'invalid tax percent');

  const exempt = await call(base, taxRatesRoute(), {
    method: 'POST',
    session,
    csrf: session.csrf,
    body: rateBody({
      code: 'SACHET-EXEMPT',
      name: 'Sachet exempt',
      lineCode: 'sachet',
      effectiveFrom: today,
      parts: [{
        seq: 1,
        name: 'Exempt',
        percent: 0,
        amountType: 'percent',
        direction: 'output',
        inclusive: false,
        postingKey: '2200',
        base: 'line_net',
      }],
    }),
  });
  assertEqual(exempt.status, 201, 'create sachet exempt status');
  assertEqual(exempt.body.state, 'in force', 'sachet exempt state');
  assertEqual(exempt.body.totalPercent, 0, 'sachet exempt total');
  assertEqual(exempt.body.createdBy, OWNER_NAME, 'tax rate recorded by');

  const bottledRate = await call(base, taxRatesRoute(), {
    method: 'POST',
    session,
    csrf: session.csrf,
    body: rateBody({
      code: 'BOTTLED-DISTILLED',
      name: 'Distilled bottled water',
      lineCode: 'bottled',
      effectiveFrom: isoAdd(30),
      parts: [
        { seq: 3, name: 'GETFund', percent: 2.5, amountType: 'percent', direction: 'output', inclusive: false, postingKey: '2202', base: 'line_net' },
        { seq: 1, name: 'VAT', percent: 15, amountType: 'percent', direction: 'output', inclusive: false, postingKey: '2200', base: 'line_net' },
        { seq: 4, name: 'Excise · distilled', percent: 17.5, amountType: 'percent', direction: 'output', inclusive: false, postingKey: '2203', base: 'ex_factory' },
        { seq: 2, name: 'NHIL', percent: 2.5, amountType: 'percent', direction: 'output', inclusive: false, postingKey: '2201', base: 'line_net' },
      ],
    }),
  });
  assertEqual(bottledRate.status, 201, 'create bottled rate status');
  assertEqual(bottledRate.body.state, 'Draft', 'bottled rate state');
  assertEqual(bottledRate.body.totalPercent, 37.5, 'bottled rate total percent');
  assertEqual(
    bottledRate.body.parts.map((part) => part.seq).join(','),
    '1,2,3,4',
    'tax part order',
  );
  assertEqual(
    bottledRate.body.parts.map((part) => part.name).join(','),
    'VAT,NHIL,GETFund,Excise · distilled',
    'tax part names',
  );
  const summedPercent = bottledRate.body.parts
    .filter((part) => part.amountType === 'percent')
    .reduce((total, part) => total + part.percent, 0);
  assertEqual(summedPercent, bottledRate.body.totalPercent, 'sum of parts check');
  assertEqual(bottledRate.body.parts[3].base, 'ex_factory', 'part base carried');

  const oneRate = await call(base, taxRatesRoute(`/${bottledRate.body.id}`), { session });
  assertEqual(oneRate.status, 200, 'get tax rate status');
  assertEqual(oneRate.body.code, 'BOTTLED-DISTILLED', 'get tax rate code');

  const twoRates = await call(base, taxRatesRoute(), { session });
  assertEqual(twoRates.body.total, 2, 'two tax rates');
  assertEqual(twoRates.body.parts, 5, 'five tax parts');
  assertEqual(twoRates.body.inForce, 1, 'one tax rate in force');

  const overlapRate = await call(base, taxRatesRoute(), {
    method: 'POST',
    session,
    csrf: session.csrf,
    body: rateBody({ code: 'SACHET-STD', lineCode: 'sachet' }),
  });
  assertState(overlapRate, 422, 'Tax rate · overlaps', 'overlapping tax rate');

  const closeMissing = await call(base, taxRatesRoute('/9999/close'), {
    method: 'POST',
    session,
    csrf: session.csrf,
    body: { effectiveTo: isoAdd(30) },
  });
  assertState(closeMissing, 404, 'Tax rate · not found', 'close missing tax rate');
  const closeBefore = await call(base, taxRatesRoute(`/${exempt.body.id}/close`), {
    method: 'POST',
    session,
    csrf: session.csrf,
    body: { effectiveTo: isoAdd(-30) },
  });
  assertState(closeBefore, 422, 'Tax rate · window invalid', 'close before start');
  const closed = await call(base, taxRatesRoute(`/${exempt.body.id}/close`), {
    method: 'POST',
    session,
    csrf: session.csrf,
    body: { effectiveTo: isoAdd(30) },
  });
  assertEqual(closed.status, 200, 'close tax rate status');
  assertEqual(closed.body.effectiveTo, isoAdd(30), 'closed effective to');
  const replacement = await call(base, taxRatesRoute(), {
    method: 'POST',
    session,
    csrf: session.csrf,
    body: rateBody({
      code: 'SACHET-STD',
      lineCode: 'sachet',
      effectiveFrom: isoAdd(31),
    }),
  });
  assertEqual(replacement.status, 201, 'replacement tax rate status');
  assertEqual(replacement.body.state, 'Draft', 'replacement tax rate state');
  console.log('PASS tax rate ordered parts, sum-of-parts and overlap refusal');

  // 3. Credit terms: a forward-dated row is a change; a same-date row is a
  // correction and needs its reason; earlier rows stay on the record.
  const initialTerms = await call(base, creditTermsRoute(), { session });
  assertEqual(initialTerms.status, 200, 'initial credit terms status');
  assertEqual(initialTerms.body.total, 0, 'initial credit terms total');

  const malformedTerms = await call(base, creditTermsRoute(), {
    method: 'POST', session, csrf: session.csrf, body: '{',
  });
  assertState(malformedTerms, 400, 'Credit terms · unreadable', 'malformed credit terms');
  const missingCustomer = await call(base, creditTermsRoute(), {
    method: 'POST', session, csrf: session.csrf, body: termsBody({ customer: ' ' }),
  });
  assertState(missingCustomer, 422, 'Credit terms · customer required', 'missing customer');
  const missingLimit = await call(base, creditTermsRoute(), {
    method: 'POST', session, csrf: session.csrf, body: termsBody({ limitMinor: null }),
  });
  assertState(missingLimit, 422, 'Credit terms · limit required', 'missing credit limit');
  const badLimit = await call(base, creditTermsRoute(), {
    method: 'POST', session, csrf: session.csrf, body: termsBody({ limitMinor: -1 }),
  });
  assertState(badLimit, 422, 'Credit terms · limit invalid', 'negative credit limit');
  const badTermsCurrency = await call(base, creditTermsRoute(), {
    method: 'POST', session, csrf: session.csrf, body: termsBody({ currency: 'cedis' }),
  });
  assertState(badTermsCurrency, 422, 'Credit terms · currency invalid', 'bad credit currency');
  const badDays = await call(base, creditTermsRoute(), {
    method: 'POST', session, csrf: session.csrf, body: termsBody({ days: -1 }),
  });
  assertState(badDays, 422, 'Credit terms · days invalid', 'invalid credit days');
  const badTermsDate = await call(base, creditTermsRoute(), {
    method: 'POST', session, csrf: session.csrf, body: termsBody({ effectiveFrom: '1 Dec 2026' }),
  });
  assertState(badTermsDate, 422, 'Credit terms · effective from invalid', 'bad terms date');
  const longNote = await call(base, creditTermsRoute(), {
    method: 'POST', session, csrf: session.csrf, body: termsBody({ note: 'n'.repeat(501) }),
  });
  assertState(longNote, 422, 'Credit terms · note too long', 'long credit note');

  const firstTerms = await call(base, creditTermsRoute(), {
    method: 'POST',
    session,
    csrf: session.csrf,
    body: termsBody(),
  });
  assertEqual(firstTerms.status, 201, 'first credit terms status');
  assertEqual(firstTerms.body.customer, CUSTOMER, 'credit customer');
  assertEqual(firstTerms.body.limitMinor, 20000, 'credit limit');
  assertEqual(firstTerms.body.currency, 'GHS', 'credit currency');
  assertEqual(firstTerms.body.days, 7, 'credit days');
  assertEqual(firstTerms.body.approvedBy, OWNER_NAME, 'credit approved by');
  assertEqual(firstTerms.body.createdBy, OWNER_NAME, 'credit recorded by');
  assertEqual(firstTerms.body.note, null, 'first credit note');

  const forward = await call(base, creditTermsRoute(), {
    method: 'POST',
    session,
    csrf: session.csrf,
    body: termsBody({ limitMinor: 30000, effectiveFrom: isoAdd(-1) }),
  });
  assertEqual(forward.status, 201, 'forward credit terms status');
  assertEqual(forward.body.note, null, 'forward change needs no note');

  const unexplained = await call(base, creditTermsRoute(), {
    method: 'POST',
    session,
    csrf: session.csrf,
    body: termsBody({ limitMinor: 25000, effectiveFrom: isoAdd(-1) }),
  });
  assertState(unexplained, 422, 'Credit terms · reason required', 'unexplained correction');
  const corrected = await call(base, creditTermsRoute(), {
    method: 'POST',
    session,
    csrf: session.csrf,
    body: termsBody({ limitMinor: 25000, effectiveFrom: isoAdd(-1), note: 'limit review' }),
  });
  assertEqual(corrected.status, 201, 'corrected credit terms status');
  assertEqual(corrected.body.note, 'limit review', 'correction note');

  const history = await call(
    base,
    creditTermsRoute(`?customer=${encodeURIComponent(CUSTOMER)}`),
    { session },
  );
  assertEqual(history.status, 200, 'credit history status');
  assertEqual(history.body.total, 3, 'credit history rows');
  assertEqual(
    history.body.items.map((item) => item.id).join(','),
    [corrected.body.id, forward.body.id, firstTerms.body.id].join(','),
    'credit history order',
  );
  const inForce = await call(
    base,
    creditTermsRoute(
      `?customer=${encodeURIComponent(CUSTOMER)}&as_of=${encodeURIComponent(isoAdd(-1))}`,
    ),
    { session },
  );
  assertEqual(inForce.status, 200, 'credit in-force status');
  assertEqual(inForce.body.total, 1, 'one credit row in force');
  assertEqual(inForce.body.items[0].id, corrected.body.id, 'latest correction wins');
  assertEqual(inForce.body.items[0].limitMinor, 25000, 'corrected limit in force');
  console.log('PASS credit terms append-only history and correction reason');

  const health = await call(base, `/api/v1/tenants/${SHOP_CODE}/health`);
  assertEqual(health.status, 200, 'health status');
  assertEqual(health.body.schema.applied, 29, 'schema applied');
  assertEqual(health.body.schema.pending, 0, 'schema pending');
  assertEqual(health.body.schema.latest, '0029 · ops request errors', 'schema latest');
  assertEqual(health.body.storage.tables, 97, 'schema tables');
  console.log(
    `PASS pricing health · schema ${health.body.schema.applied}/${health.body.schema.pending}`
      + ` · ${health.body.storage.tables} tables · SQLite ${Math.round(health.body.storage.sqliteBytes / 1024)} KB`,
  );

  console.log('PRICING SMOKE PASS');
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
