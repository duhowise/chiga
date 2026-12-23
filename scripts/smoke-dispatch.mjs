#!/usr/bin/env node
// W1-04 runtime smoke: customers, vehicles, riders and versioned routes with
// ordered stops through a fresh local workerd.
//
// Usage:
//   node scripts/smoke-dispatch.mjs
//   CHIGA_DISPATCH_URL=http://127.0.0.1:8799 node scripts/smoke-dispatch.mjs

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

function customerBody(mutate = {}) {
  return {
    code: 'C-014',
    name: 'Maame Serwaa Provisions',
    area: 'Ashaiman',
    phone: '0244 000 010',
    type: 'Retailer',
    tier: 'Retail',
    creditLimitMinor: 20000,
    creditDays: 7,
    ...mutate,
  };
}

function vehicleBody(mutate = {}) {
  return {
    plate: 'GT-4521-24',
    type: 'Tricycle',
    capacityBags: 500,
    ...mutate,
  };
}

function riderBody(code, name, mutate = {}) {
  return {
    code,
    name,
    phone: '0244 000 001',
    accountLogin: null,
    ...mutate,
  };
}

function routeBody(mutate = {}) {
  return {
    name: 'ASH-01 Ashaiman',
    weekday: 'Tuesday',
    riderCode: 'R-MUS',
    vehiclePlate: 'GT-4521-24',
    effectiveFrom: '2026-11-01',
    effectiveTo: null,
    stops: [
      { customerCode: 'C-014', defaultBags: 12 },
      { customerCode: 'C-002', defaultBags: 8 },
    ],
    ...mutate,
  };
}

function versionBody(mutate = {}) {
  return {
    riderCode: 'R-KOF',
    vehiclePlate: 'GT-8832-22',
    effectiveFrom: '2026-11-15',
    effectiveTo: null,
    stops: [
      { customerCode: 'C-002', defaultBags: 10 },
      { customerCode: 'C-014', defaultBags: 14 },
    ],
    ...mutate,
  };
}

async function main() {
  let base = process.env.CHIGA_DISPATCH_URL?.replace(/\/$/, '') ?? null;
  if (!base) {
    const port = await freePort();
    persistDir = await mkdtemp(path.join(tmpdir(), 'chiga-dispatch-smoke-'));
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

  const anonymousCustomers = await call(base, dispatchRoute('/customers'));
  assertState(anonymousCustomers, 401, 'Session · signed out', 'anonymous customers');

  const signedIn = await call(base, tenantRoute('/access/sessions'), {
    method: 'POST',
    body: { login: OWNER_LOGIN, password: OWNER_PASSWORD },
  });
  assertEqual(signedIn.status, 200, 'owner sign-in status');
  const session = toSession(signedIn, 'owner sign-in');
  for (const permission of [
    'Dispatch.LoadOut.Read',
    'Dispatch.Customers.Write',
    'Dispatch.Vehicles.Write',
    'Dispatch.Routes.Write',
    'Dispatch.Riders.Write',
  ]) {
    assert(session.body.permissions.includes(permission), `owner missing ${permission}`);
  }

  const noCsrf = await call(base, dispatchRoute('/customers'), {
    method: 'POST',
    session,
    body: customerBody(),
  });
  assertState(noCsrf, 403, 'Access · not permitted', 'customer without CSRF');

  async function createUser(name, login, password) {
    const response = await call(base, tenantRoute('/access/users'), {
      method: 'POST',
      session,
      csrf: session.csrf,
      body: { name, login, password },
    });
    assertEqual(response.status, 201, `create user ${login} status`);
    return response.body;
  }

  await createUser('Musah Abdulai', 'musah@chiga.local', 'musah-pass-1');
  await createUser('Kofi Ansah', 'kofi@chiga.local', 'kofi-pass-1');
  console.log('PASS dispatch auth gates and rider accounts');

  // 1. Customers.
  const maame = await call(base, dispatchRoute('/customers'), {
    method: 'POST',
    session,
    csrf: session.csrf,
    body: customerBody({ type: 'retailer', tier: 'retail' }),
  });
  assertEqual(maame.status, 201, 'create Maame status');
  assertEqual(maame.body.code, 'C-014', 'customer code');
  assertEqual(maame.body.type, 'Retailer', 'canonical customer type');
  assertEqual(maame.body.tier, 'Retail', 'canonical customer tier');
  assertEqual(maame.body.creditLimitMinor, 20000, 'customer limit');
  assertEqual(maame.body.creditDays, 7, 'customer days');
  assertEqual(maame.body.createdBy, OWNER_NAME, 'customer created by');

  const golden = await call(base, dispatchRoute('/customers'), {
    method: 'POST',
    session,
    csrf: session.csrf,
    body: customerBody({
      code: 'C-002',
      name: 'Golden Spoon Chop Bar',
      phone: null,
      creditLimitMinor: 15000,
    }),
  });
  assertEqual(golden.status, 201, 'create Golden Spoon status');

  const duplicateCustomer = await call(base, dispatchRoute('/customers'), {
    method: 'POST',
    session,
    csrf: session.csrf,
    body: customerBody(),
  });
  assertState(duplicateCustomer, 409, 'Customer · code exists', 'duplicate customer');
  const badCustomer = await call(base, dispatchRoute('/customers'), {
    method: 'POST',
    session,
    csrf: session.csrf,
    body: customerBody({ code: 'C-900', type: 'market' }),
  });
  assertState(badCustomer, 422, 'Customer · type invalid', 'invalid customer type');

  const customerList = await call(base, dispatchRoute('/customers'), { session });
  assertEqual(customerList.status, 200, 'customer list status');
  assertEqual(customerList.body.total, 2, 'customer total');
  assertEqual(customerList.body.limitsMinor, 35000, 'customer limits total');
  const customerGet = await call(
    base,
    dispatchRoute(`/customers/${encodeURIComponent('C-014')}`),
    { session },
  );
  assertEqual(customerGet.status, 200, 'customer get status');
  assertEqual(customerGet.body.name, 'Maame Serwaa Provisions', 'customer get name');
  const missingCustomer = await call(base, dispatchRoute('/customers/C-999'), { session });
  assertState(missingCustomer, 404, 'Customer · not found', 'missing customer');
  console.log('PASS customers create, list, get and refusals');

  // 2. Vehicles.
  const tricycle = await call(base, dispatchRoute('/vehicles'), {
    method: 'POST',
    session,
    csrf: session.csrf,
    body: vehicleBody(),
  });
  assertEqual(tricycle.status, 201, 'create tricycle status');
  assertEqual(tricycle.body.capacityBags, 500, 'tricycle capacity');
  const motorKing = await call(base, dispatchRoute('/vehicles'), {
    method: 'POST',
    session,
    csrf: session.csrf,
    body: vehicleBody({ plate: 'GT-8832-22', type: 'Motor king', capacityBags: 300 }),
  });
  assertEqual(motorKing.status, 201, 'create motor king status');
  const duplicateVehicle = await call(base, dispatchRoute('/vehicles'), {
    method: 'POST',
    session,
    csrf: session.csrf,
    body: vehicleBody(),
  });
  assertState(duplicateVehicle, 409, 'Vehicle · plate exists', 'duplicate vehicle');
  const badVehicle = await call(base, dispatchRoute('/vehicles'), {
    method: 'POST',
    session,
    csrf: session.csrf,
    body: vehicleBody({ plate: 'GT-9000-00', capacityBags: 0 }),
  });
  assertState(badVehicle, 422, 'Vehicle · capacity invalid', 'invalid vehicle capacity');
  const vehicleList = await call(base, dispatchRoute('/vehicles'), { session });
  assertEqual(vehicleList.body.total, 2, 'vehicle total');
  assertEqual(vehicleList.body.active, 2, 'vehicle active');
  console.log('PASS vehicles create, list and refusals');

  // 3. Riders: a person first, an account linked later.
  const musah = await call(base, dispatchRoute('/riders'), {
    method: 'POST',
    session,
    csrf: session.csrf,
    body: riderBody('R-MUS', 'Musah Abdulai', {
      phone: '0244 000 001',
      accountLogin: 'musah@chiga.local',
    }),
  });
  assertEqual(musah.status, 201, 'hire Musah status');
  assertEqual(musah.body.code, 'R-MUS', 'Musah code');
  assertEqual(musah.body.accountLogin, 'musah@chiga.local', 'Musah account');
  assertEqual(musah.body.active, true, 'Musah active');

  const kofi = await call(base, dispatchRoute('/riders'), {
    method: 'POST',
    session,
    csrf: session.csrf,
    body: riderBody('R-KOF', 'Kofi Ansah', { phone: '0244 000 002' }),
  });
  assertEqual(kofi.status, 201, 'hire Kofi status');
  assertEqual(kofi.body.accountLogin, null, 'Kofi has no account at first');

  const duplicateRider = await call(base, dispatchRoute('/riders'), {
    method: 'POST',
    session,
    csrf: session.csrf,
    body: riderBody('R-MUS', 'Another Musah'),
  });
  assertState(duplicateRider, 409, 'Rider · code exists', 'duplicate rider code');
  const unknownAccount = await call(base, dispatchRoute('/riders'), {
    method: 'POST',
    session,
    csrf: session.csrf,
    body: riderBody('R-BAD', 'No Account', { accountLogin: 'nobody@chiga.local' }),
  });
  assertState(unknownAccount, 404, 'Rider · account not found', 'unknown rider account');
  const takenAccount = await call(base, dispatchRoute('/riders'), {
    method: 'POST',
    session,
    csrf: session.csrf,
    body: riderBody('R-BAD', 'Taken Account', { accountLogin: 'musah@chiga.local' }),
  });
  assertState(takenAccount, 409, 'Rider · account taken', 'taken rider account');

  const corrected = await call(
    base,
    dispatchRoute(`/riders/${encodeURIComponent('R-KOF')}`),
    {
      method: 'PUT',
      session,
      csrf: session.csrf,
      body: { name: 'Kofi Ansah Jr', phone: '0244 000 002' },
    },
  );
  assertEqual(corrected.status, 200, 'correct Kofi status');
  assertEqual(corrected.body.name, 'Kofi Ansah Jr', 'Kofi corrected name');

  const takenLink = await call(
    base,
    dispatchRoute(`/riders/${encodeURIComponent('R-KOF')}/account`),
    {
      method: 'PUT',
      session,
      csrf: session.csrf,
      body: { accountLogin: 'musah@chiga.local' },
    },
  );
  assertState(takenLink, 409, 'Rider · account taken', 'link taken rider account');
  const linked = await call(
    base,
    dispatchRoute(`/riders/${encodeURIComponent('R-KOF')}/account`),
    {
      method: 'PUT',
      session,
      csrf: session.csrf,
      body: { accountLogin: 'kofi@chiga.local' },
    },
  );
  assertEqual(linked.status, 200, 'link Kofi account status');
  assertEqual(linked.body.accountLogin, 'kofi@chiga.local', 'Kofi linked account');

  const reasonless = await call(
    base,
    dispatchRoute(`/riders/${encodeURIComponent('R-KOF')}/active`),
    {
      method: 'POST',
      session,
      csrf: session.csrf,
      body: { active: false, reason: ' ' },
    },
  );
  assertState(reasonless, 422, 'Rider · reason required', 'retire without reason');
  const retired = await call(
    base,
    dispatchRoute(`/riders/${encodeURIComponent('R-KOF')}/active`),
    {
      method: 'POST',
      session,
      csrf: session.csrf,
      body: { active: false, reason: 'Left for another shop' },
    },
  );
  assertEqual(retired.status, 200, 'retire Kofi status');
  assertEqual(retired.body.active, false, 'Kofi inactive');
  assertEqual(retired.body.accountLogin, null, 'retiring clears account');
  assertEqual(retired.body.inactiveReason, 'Left for another shop', 'retire reason');

  const inactiveLink = await call(
    base,
    dispatchRoute(`/riders/${encodeURIComponent('R-KOF')}/account`),
    {
      method: 'PUT',
      session,
      csrf: session.csrf,
      body: { accountLogin: 'kofi@chiga.local' },
    },
  );
  assertState(inactiveLink, 422, 'Rider · inactive', 'link while inactive');
  const reactivated = await call(
    base,
    dispatchRoute(`/riders/${encodeURIComponent('R-KOF')}/active`),
    {
      method: 'POST',
      session,
      csrf: session.csrf,
      body: { active: true, reason: null },
    },
  );
  assertEqual(reactivated.status, 200, 'reactivate Kofi status');
  assertEqual(reactivated.body.active, true, 'Kofi active again');
  assertEqual(reactivated.body.inactiveReason, null, 'reactivation clears reason');
  const relinked = await call(
    base,
    dispatchRoute(`/riders/${encodeURIComponent('R-KOF')}/account`),
    {
      method: 'PUT',
      session,
      csrf: session.csrf,
      body: { accountLogin: 'kofi@chiga.local' },
    },
  );
  assertEqual(relinked.status, 200, 'relink Kofi account status');

  const riderList = await call(base, dispatchRoute('/riders'), { session });
  assertEqual(riderList.body.total, 2, 'rider total');
  assertEqual(riderList.body.active, 2, 'rider active');
  assertEqual(riderList.body.trips, 0, 'rider trips');
  assertEqual(riderList.body.openVarianceMinor, 0, 'rider open variance');
  console.log('PASS riders hire, correct, link, retire, reactivate and refusals');

  // 4. Routes and ordered stops.
  const route = await call(base, dispatchRoute('/routes'), {
    method: 'POST',
    session,
    csrf: session.csrf,
    body: routeBody(),
  });
  assertEqual(route.status, 201, 'create route status');
  assertEqual(route.body.name, 'ASH-01 Ashaiman', 'route name');
  assertEqual(route.body.weekday, 'tuesday', 'route weekday');
  assertEqual(route.body.versions.length, 1, 'route v1 count');
  const v1 = route.body.versions[0];
  assertEqual(v1.version, 1, 'route v1 number');
  assertEqual(v1.riderName, 'Musah Abdulai', 'route v1 rider');
  assertEqual(v1.vehiclePlate, 'GT-4521-24', 'route v1 vehicle');
  assertEqual(v1.effectiveFrom, '2026-11-01', 'route v1 from');
  assertEqual(v1.effectiveTo, null, 'route v1 open window');
  assertEqual(v1.stops.map((stop) => stop.sequence).join(','), '1,2', 'route v1 sequence');
  assertEqual(
    v1.stops.map((stop) => stop.customerName).join(','),
    'Maame Serwaa Provisions,Golden Spoon Chop Bar',
    'route v1 stop names',
  );
  assertEqual(v1.stops[0].defaultBags, 12, 'route v1 first bags');

  const customerAfterRoute = await call(base, dispatchRoute('/customers/C-014'), { session });
  assertEqual(customerAfterRoute.body.routeName, 'ASH-01 Ashaiman', 'customer route name');

  const versioned = await call(
    base,
    dispatchRoute(`/routes/${encodeURIComponent('ASH-01 Ashaiman')}/versions`),
    {
      method: 'POST',
      session,
      csrf: session.csrf,
      body: versionBody(),
    },
  );
  assertEqual(versioned.status, 201, 'append route version status');
  assertEqual(versioned.body.versions.length, 2, 'route version count');
  const v2 = versioned.body.versions[0];
  assertEqual(v2.version, 2, 'route v2 number');
  assertEqual(v2.riderCode, 'R-KOF', 'route v2 rider');
  assertEqual(v2.vehiclePlate, 'GT-8832-22', 'route v2 vehicle');
  assertEqual(v2.effectiveFrom, '2026-11-15', 'route v2 from');
  assertEqual(versioned.body.versions[1].effectiveTo, '2026-11-14', 'route v1 closed');
  assertEqual(
    v2.stops.map((stop) => stop.customerCode).join(','),
    'C-002,C-014',
    'route v2 stop order',
  );

  const windowInvalid = await call(
    base,
    dispatchRoute(`/routes/${encodeURIComponent('ASH-01 Ashaiman')}/versions`),
    {
      method: 'POST',
      session,
      csrf: session.csrf,
      body: versionBody({ effectiveFrom: '2026-11-15' }),
    },
  );
  assertState(windowInvalid, 422, 'Route · version window invalid', 'route version window');

  const duplicateStop = await call(base, dispatchRoute('/routes'), {
    method: 'POST',
    session,
    csrf: session.csrf,
    body: routeBody({
      name: 'ASH-09 Dup',
      stops: [
        { customerCode: 'C-014', defaultBags: 1 },
        { customerCode: 'c-014', defaultBags: 2 },
      ],
    }),
  });
  assertState(duplicateStop, 422, 'Route · stop duplicate', 'duplicate route stop');
  const badWeekday = await call(base, dispatchRoute('/routes'), {
    method: 'POST',
    session,
    csrf: session.csrf,
    body: routeBody({ name: 'ASH-09 Day', weekday: 'Funday' }),
  });
  assertState(badWeekday, 422, 'Route · weekday invalid', 'invalid route weekday');
  const missingStopCustomer = await call(base, dispatchRoute('/routes'), {
    method: 'POST',
    session,
    csrf: session.csrf,
    body: routeBody({
      name: 'ASH-09 Stop',
      stops: [{ customerCode: 'C-999', defaultBags: 1 }],
    }),
  });
  assertState(missingStopCustomer, 404, 'Route · customer not found', 'missing stop customer');
  const duplicateRoute = await call(base, dispatchRoute('/routes'), {
    method: 'POST',
    session,
    csrf: session.csrf,
    body: routeBody(),
  });
  assertState(duplicateRoute, 409, 'Route · name exists', 'duplicate route name');

  const secondRoute = await call(base, dispatchRoute('/routes'), {
    method: 'POST',
    session,
    csrf: session.csrf,
    body: routeBody({
      name: 'ASH-02 Afienya',
      stops: [{ customerCode: 'C-014', defaultBags: 12 }],
    }),
  });
  assertEqual(secondRoute.status, 201, 'create second route status');

  const routeList = await call(base, dispatchRoute('/routes'), { session });
  assertEqual(routeList.status, 200, 'route list status');
  assertEqual(routeList.body.total, 2, 'route total');
  assertEqual(routeList.body.stops, 3, 'route stops total');
  assertEqual(routeList.body.vehicles, 2, 'route distinct vehicles');
  assertEqual(routeList.body.plannedBags, 36, 'route planned bags');
  const routeGet = await call(
    base,
    dispatchRoute(`/routes/${encodeURIComponent('ASH-01 Ashaiman')}`),
    { session },
  );
  assertEqual(routeGet.status, 200, 'route get status');
  assertEqual(routeGet.body.versions[0].version, 2, 'route get latest version');
  const missingRoute = await call(
    base,
    dispatchRoute(`/routes/${encodeURIComponent('ASH-99 Missing')}`),
    { session },
  );
  assertState(missingRoute, 404, 'Route · not found', 'missing route');
  console.log('PASS routes versioned stops and refusals');

  const health = await call(base, `/api/v1/tenants/${SHOP_CODE}/health`);
  assertEqual(health.status, 200, 'health status');
  assertEqual(health.body.schema.applied, 29, 'schema applied');
  assertEqual(health.body.schema.pending, 0, 'schema pending');
  assertEqual(health.body.schema.latest, '0029 · ops request errors', 'schema latest');
  assertEqual(health.body.storage.tables, 97, 'schema tables');
  console.log(
    `PASS dispatch health · schema ${health.body.schema.applied}/${health.body.schema.pending}`
      + ` · ${health.body.storage.tables} tables · SQLite ${Math.round(health.body.storage.sqliteBytes / 1024)} KB`,
  );

  console.log('DISPATCH SMOKE PASS');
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
