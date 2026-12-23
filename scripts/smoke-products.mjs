#!/usr/bin/env node
// W1-02 runtime smoke: product-line grammar, product CRUD and form-control
// validation through a fresh local workerd.
//
// Usage:
//   node scripts/smoke-products.mjs
//   CHIGA_PRODUCTS_URL=http://127.0.0.1:8799 node scripts/smoke-products.mjs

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

function configurationRoute(suffix = '') {
  return `/api/v1/tenants/${encodeURIComponent(SHOP_CODE)}/configuration${suffix}`;
}

function productLinesRoute(suffix = '') {
  return configurationRoute(`/product-lines${suffix}`);
}

function productsRoute(suffix = '') {
  return configurationRoute(`/products${suffix}`);
}

function taxRatesRoute() {
  return configurationRoute('/tax-rates');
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

async function main() {
  let base = process.env.CHIGA_PRODUCTS_URL?.replace(/\/$/, '') ?? null;
  if (!base) {
    const port = await freePort();
    persistDir = await mkdtemp(path.join(tmpdir(), 'chiga-products-smoke-'));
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

  // 1. Open a shop, then sign in as its owner.
  const created = await call(base, '/api/v1/public/onboarding', {
    method: 'POST',
    body: await signupBody(base, call, onboarding()),
  });
  assertEqual(created.status, 201, 'onboarding status');
  assertEqual(created.body.productSku, 'SACHET-BAG', 'onboarding product');

  const anonymousLines = await call(base, productLinesRoute());
  assertState(anonymousLines, 401, 'Session · signed out', 'anonymous product lines');
  const anonymousProducts = await call(base, productsRoute());
  assertState(anonymousProducts, 401, 'Session · signed out', 'anonymous products');

  const signedIn = await call(base, `/api/v1/tenants/${SHOP_CODE}/access/sessions`, {
    method: 'POST',
    body: { login: OWNER_LOGIN, password: OWNER_PASSWORD },
  });
  assertEqual(signedIn.status, 200, 'owner sign-in status');
  const session = toSession(signedIn, 'owner sign-in');
  for (const permission of [
    'Configuration.ProductLines.Read',
    'Configuration.ProductLines.Write',
    'Configuration.Products.Read',
    'Configuration.Products.Write',
  ]) {
    assert(session.body.permissions.includes(permission), `owner missing ${permission}`);
  }
  const noCsrfLine = await call(base, productLinesRoute(), {
    method: 'POST',
    session,
    body: { code: 'bottled', atomicUnit: 'carton', unitsPerSellable: 24, unitVolumeMl: 500, returnable: false },
  });
  assertState(noCsrfLine, 403, 'Access · not permitted', 'product line without CSRF');
  const noCsrfProduct = await call(base, productsRoute(), {
    method: 'POST',
    session,
    body: { lineCode: 'sachet', sku: 'X', name: 'X', volumeMl: 15000, shelfLifeDays: 90 },
  });
  assertState(noCsrfProduct, 403, 'Access · not permitted', 'product without CSRF');
  console.log('PASS product auth gates');

  // 2. The onboarding sachet line carries the full grammar; bottled and 19 L
  // dispenser enter from the record form; capacity unit is derived.
  const initialLines = await call(base, productLinesRoute(), { session });
  assertEqual(initialLines.status, 200, 'initial product lines status');
  assertEqual(initialLines.body.total, 1, 'initial lines total');
  assertEqual(initialLines.body.inUse, 1, 'initial lines in use');
  const sachet = initialLines.body.items[0];
  assertEqual(sachet.code, 'sachet', 'sachet code');
  assertEqual(sachet.label, 'Sachet', 'sachet label');
  assertEqual(sachet.atomicUnit, 'bag', 'sachet atomic unit');
  assertEqual(sachet.unitsPerSellable, 30, 'sachet units');
  assertEqual(sachet.unitVolumeMl, 500, 'sachet unit volume');
  assertEqual(sachet.sellableVolumeMl, 15000, 'sachet sellable volume');
  assertEqual(sachet.capacityUnit, 'bags/hour', 'sachet capacity unit');
  assertEqual(sachet.returnable, false, 'sachet returnable');
  assertEqual(sachet.state, 'in use', 'sachet state');
  assertEqual(sachet.taxRateCode, null, 'sachet initial tax rate');

  const sachetLine = await call(base, productLinesRoute('/sachet'), { session });
  assertEqual(sachetLine.status, 200, 'get sachet line status');
  assertEqual(sachetLine.body.sellableVolumeMl, 15000, 'get sachet line volume');
  const missingLine = await call(base, productLinesRoute('/bottled'), { session });
  assertState(missingLine, 404, 'Product line · not found', 'missing line');

  const malformedLine = await call(base, productLinesRoute(), { method: 'POST', session, csrf: session.csrf, body: '{' });
  assertState(malformedLine, 400, 'Product line · unreadable', 'malformed line');
  const invalidLineCode = await call(base, productLinesRoute(), {
    method: 'POST',
    session,
    csrf: session.csrf,
    body: { code: 'bottle', atomicUnit: 'bottle', unitsPerSellable: 1, unitVolumeMl: 500, returnable: true },
  });
  assertState(invalidLineCode, 422, 'Product line · code invalid', 'invalid line code');
  const duplicateLine = await call(base, productLinesRoute(), {
    method: 'POST',
    session,
    csrf: session.csrf,
    body: { code: 'sachet', atomicUnit: 'bag', unitsPerSellable: 30, unitVolumeMl: 500, returnable: false },
  });
  assertState(duplicateLine, 409, 'Product line · code exists', 'duplicate line');
  const invalidUnits = await call(base, productLinesRoute(), {
    method: 'POST',
    session,
    csrf: session.csrf,
    body: { code: 'bottled', atomicUnit: 'carton', unitsPerSellable: 0, unitVolumeMl: 500, returnable: false },
  });
  assertState(invalidUnits, 422, 'Product line · units invalid', 'invalid line units');

  const bottled = await call(base, productLinesRoute(), {
    method: 'POST',
    session,
    csrf: session.csrf,
    body: { code: 'bottled', atomicUnit: 'carton', unitsPerSellable: 24, unitVolumeMl: 500, returnable: false },
  });
  assertEqual(bottled.status, 201, 'create bottled status');
  assertEqual(bottled.body.label, 'Bottled', 'bottled label');
  assertEqual(bottled.body.sellableVolumeMl, 12000, 'bottled sellable volume');
  assertEqual(bottled.body.capacityUnit, 'bottles/hour', 'bottled capacity unit');
  assertEqual(bottled.body.state, 'not configured', 'bottled state');

  const dispenser = await call(base, productLinesRoute(), {
    method: 'POST',
    session,
    csrf: session.csrf,
    body: { code: 'dispenser19l', atomicUnit: 'bottle', unitsPerSellable: 1, unitVolumeMl: 19000, returnable: true },
  });
  assertEqual(dispenser.status, 201, 'create dispenser status');
  assertEqual(dispenser.body.label, '19 L dispenser', 'dispenser label');
  assertEqual(dispenser.body.sellableVolumeMl, 19000, 'dispenser volume');
  assertEqual(dispenser.body.capacityUnit, 'fills/hour', 'dispenser capacity unit');
  assertEqual(dispenser.body.returnable, true, 'dispenser returnable');

  const threeLines = await call(base, productLinesRoute(), { session });
  assertEqual(threeLines.body.total, 3, 'three lines total');
  assertEqual(threeLines.body.inUse, 1, 'three lines in use');
  assertEqual(
    threeLines.body.items.map((line) => line.code).join(','),
    'sachet,bottled,dispenser19l',
    'line order',
  );
  assertEqual(
    threeLines.body.items.map((line) => line.capacityUnit).join(','),
    'bags/hour,bottles/hour,fills/hour',
    'capacity units',
  );

  const changedBottled = await call(base, productLinesRoute('/bottled'), {
    method: 'PUT',
    session,
    csrf: session.csrf,
    body: { atomicUnit: 'carton', unitsPerSellable: 12, unitVolumeMl: 1000, returnable: false },
  });
  assertEqual(changedBottled.status, 200, 'change bottled status');
  assertEqual(changedBottled.body.sellableVolumeMl, 12000, 'changed bottled volume');

  const inUseRefusal = await call(base, productLinesRoute('/sachet'), {
    method: 'PUT',
    session,
    csrf: session.csrf,
    body: { atomicUnit: 'bag', unitsPerSellable: 24, unitVolumeMl: 500, returnable: false },
  });
  assertState(inUseRefusal, 422, 'Product line · in use', 'change in-use grammar');
  const sachetStill = await call(base, productLinesRoute('/sachet'), { session });
  assertEqual(sachetStill.body.sellableVolumeMl, 15000, 'sachet grammar unchanged');

  const missingUpdate = await call(base, productLinesRoute('/unknown'), {
    method: 'PUT',
    session,
    csrf: session.csrf,
    body: { atomicUnit: 'bag', unitsPerSellable: 30, unitVolumeMl: 500, returnable: false },
  });
  assertState(missingUpdate, 404, 'Product line · not found', 'update missing line');
  console.log('PASS product line grammar and refusals');

  // 2b. Products may only carry a tax-rate code that exists in the catalogue.
  for (const [code, lineCode] of [['SACHET-EXEMPT', 'sachet'], ['BOTTLED-EXEMPT', 'bottled']]) {
    const rate = await call(base, taxRatesRoute(), {
      method: 'POST',
      session,
      csrf: session.csrf,
      body: {
        code,
        name: `${code} rate`,
        lineCode,
        base: 'line_net',
        effectiveFrom: '2026-01-01',
        effectiveTo: null,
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
      },
    });
    assertEqual(rate.status, 201, `create tax rate ${code}`);
  }

  // 3. Products: list/get, create against the line grammar, update mutable
  // fields, duplicate SKU and volume/shelf-life refusals.
  const initialProducts = await call(base, productsRoute(), { session });
  assertEqual(initialProducts.status, 200, 'initial products status');
  assertEqual(initialProducts.body.items.length, 1, 'initial products count');
  const onboardedProduct = initialProducts.body.items[0];
  assertEqual(onboardedProduct.sku, 'SACHET-BAG', 'onboarded product SKU');
  assertEqual(onboardedProduct.lineCode, 'sachet', 'onboarded product line');
  assertEqual(onboardedProduct.lineLabel, 'Sachet', 'onboarded product line label');
  assertEqual(onboardedProduct.volumeMl, 15000, 'onboarded product volume');
  assertEqual(onboardedProduct.shelfLifeDays, 90, 'onboarded product shelf life');

  const oneProduct = await call(base, productsRoute('/SACHET-BAG'), { session });
  assertEqual(oneProduct.status, 200, 'get product status');
  assertEqual(oneProduct.body.name, 'Sachet water · bag', 'get product name');
  const missingProduct = await call(base, productsRoute('/MISSING'), { session });
  assertState(missingProduct, 404, 'Product · not found', 'missing product');

  const malformedProduct = await call(base, productsRoute(), {
    method: 'POST', session, csrf: session.csrf, body: '{',
  });
  assertState(malformedProduct, 400, 'Product · unreadable', 'malformed product');
  const blankLine = await call(base, productsRoute(), {
    method: 'POST',
    session,
    csrf: session.csrf,
    body: { lineCode: ' ', sku: 'NEW', name: 'New', volumeMl: 15000, shelfLifeDays: 90 },
  });
  assertState(blankLine, 422, 'Product · product line required', 'blank product line');
  const unknownLine = await call(base, productsRoute(), {
    method: 'POST',
    session,
    csrf: session.csrf,
    body: { lineCode: 'unknown', sku: 'NEW', name: 'New', volumeMl: 15000, shelfLifeDays: 90 },
  });
  assertState(unknownLine, 404, 'Product · line not found', 'unknown product line');
  const duplicateProduct = await call(base, productsRoute(), {
    method: 'POST',
    session,
    csrf: session.csrf,
    body: { lineCode: 'sachet', sku: 'SACHET-BAG', name: 'Duplicate', volumeMl: 15000, shelfLifeDays: 90 },
  });
  assertState(duplicateProduct, 409, 'Product · SKU exists', 'duplicate product');
  const volumeMismatch = await call(base, productsRoute(), {
    method: 'POST',
    session,
    csrf: session.csrf,
    body: { lineCode: 'bottled', sku: 'BOTTLED-BAD', name: 'Bad', volumeMl: 11000, shelfLifeDays: 180 },
  });
  assertState(volumeMismatch, 422, 'Product · volume mismatch', 'product volume mismatch');
  const badShelfLife = await call(base, productsRoute(), {
    method: 'POST',
    session,
    csrf: session.csrf,
    body: { lineCode: 'bottled', sku: 'BOTTLED-BAD', name: 'Bad', volumeMl: 12000, shelfLifeDays: 0 },
  });
  assertState(badShelfLife, 422, 'Product · shelf life invalid', 'product shelf life');
  const unknownTaxRate = await call(base, productsRoute(), {
    method: 'POST',
    session,
    csrf: session.csrf,
    body: {
      lineCode: 'bottled',
      sku: 'BOTTLED-BAD',
      name: 'Bad',
      volumeMl: 12000,
      shelfLifeDays: 180,
      taxRateCode: 'MISSING-RATE',
    },
  });
  assertState(unknownTaxRate, 422, 'Product · tax rate not found', 'unknown product tax rate');

  const bottledProduct = await call(base, productsRoute(), {
    method: 'POST',
    session,
    csrf: session.csrf,
    body: {
      lineCode: 'bottled',
      sku: 'BOTTLED-500',
      name: 'Bottled water 500 ml',
      volumeMl: 12000,
      shelfLifeDays: 180,
      taxRateCode: 'BOTTLED-EXEMPT',
    },
  });
  assertEqual(bottledProduct.status, 201, 'create bottled product status');
  assertEqual(bottledProduct.body.lineLabel, 'Bottled', 'bottled product line label');
  assertEqual(bottledProduct.body.taxRateCode, 'BOTTLED-EXEMPT', 'bottled product tax rate');

  const updatedSachet = await call(base, productsRoute('/SACHET-BAG'), {
    method: 'PUT',
    session,
    csrf: session.csrf,
    body: {
      name: 'Sachet water · bag 500 ml',
      volumeMl: 15000,
      shelfLifeDays: 120,
      taxRateCode: 'SACHET-EXEMPT',
    },
  });
  assertEqual(updatedSachet.status, 200, 'update sachet product status');
  assertEqual(updatedSachet.body.name, 'Sachet water · bag 500 ml', 'updated product name');
  assertEqual(updatedSachet.body.shelfLifeDays, 120, 'updated product shelf life');
  assertEqual(updatedSachet.body.taxRateCode, 'SACHET-EXEMPT', 'updated product tax rate');

  const updateMismatch = await call(base, productsRoute('/SACHET-BAG'), {
    method: 'PUT',
    session,
    csrf: session.csrf,
    body: { name: 'Mismatch', volumeMl: 14000, shelfLifeDays: 120 },
  });
  assertState(updateMismatch, 422, 'Product · volume mismatch', 'update product volume mismatch');
  const updateMissing = await call(base, productsRoute('/MISSING'), {
    method: 'PUT',
    session,
    csrf: session.csrf,
    body: { name: 'Missing', volumeMl: 15000, shelfLifeDays: 120 },
  });
  assertState(updateMissing, 404, 'Product · not found', 'update missing product');
  console.log('PASS product CRUD and refusals');

  // 4. The line register resolves state and tax rate through its products.
  const finalLines = await call(base, productLinesRoute(), { session });
  assertEqual(finalLines.body.total, 3, 'final lines total');
  assertEqual(finalLines.body.inUse, 2, 'final lines in use');
  const finalSachet = finalLines.body.items.find((line) => line.code === 'sachet');
  const finalBottled = finalLines.body.items.find((line) => line.code === 'bottled');
  const finalDispenser = finalLines.body.items.find((line) => line.code === 'dispenser19l');
  assertEqual(finalSachet.state, 'in use', 'sachet final state');
  assertEqual(finalSachet.taxRateCode, 'SACHET-EXEMPT', 'sachet tax rate on line');
  assertEqual(finalBottled.state, 'in use', 'bottled final state');
  assertEqual(finalBottled.taxRateCode, 'BOTTLED-EXEMPT', 'bottled tax rate on line');
  assertEqual(finalDispenser.state, 'not configured', 'dispenser final state');
  assertEqual(finalDispenser.taxRateCode, null, 'dispenser tax rate');
  const finalProducts = await call(base, productsRoute(), { session });
  assertEqual(finalProducts.body.items.length, 2, 'final products count');
  assertEqual(
    finalProducts.body.items.map((product) => product.sku).join(','),
    'BOTTLED-500,SACHET-BAG',
    'product list order',
  );
  console.log('PASS product line state and tax resolution');

  console.log('PRODUCTS SMOKE PASS');
  return 0;
}

let exitCode = 0;
try {
  exitCode = await main();
} catch (error) {
  console.error(`PRODUCTS SMOKE FAIL — ${error?.message ?? error}`);
  if (logs.length > 0) {
    console.error('--- worker log tail ---');
    console.error(logs.join('').slice(-3000));
  }
  exitCode = 1;
} finally {
  await stopWorker();
}
process.exit(exitCode);
