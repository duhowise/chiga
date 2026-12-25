#!/usr/bin/env node
// Local workerd smoke for W0-03: bootstrap, cookie sessions, CSRF, the
// 401/403 permission matrix, roles, grants, members, sign-out and revocation,
// and the app origin boundary: the static shell is served by the asset store
// (static files directly, every client route through the single-page-
// application fallback) with the ShellPolicy headers from public/_headers,
// /index.html stays a direct 200 through public/_redirects, missing paths fall
// back to the shell document, and only the bypass prefixes run the Worker
// (CHIGA-D-157/159).
//
// Usage:
//   node scripts/smoke-access.mjs
//   CHIGA_SMOKE_URL=http://127.0.0.1:8799 node scripts/smoke-access.mjs

import { spawn } from 'node:child_process';
import { stopWranglerTree } from './wrangler-worker.mjs';
import { pbkdf2Sync } from 'node:crypto';
import { mkdtemp, rm } from 'node:fs/promises';
import { tmpdir } from 'node:os';
import net from 'node:net';
import path from 'node:path';
import { fileURLToPath } from 'node:url';

const ROOT = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '..');
const WORKER_DIR = path.join(ROOT, 'src', 'Chiga.Worker');
const COOKIE_NAME = '__Host-chiga_session';
const CSRF_HEADER = 'x-csrf-token';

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

function tenantPath(tenant, suffix) {
  return `/api/v1/tenants/${encodeURIComponent(tenant)}${suffix}`;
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
  const token = cookieHeader.slice(COOKIE_NAME.length + 1);
  return {
    rawSetCookie: raw,
    cookieHeader,
    token,
    csrf: response.body.csrfToken,
    body: response.body,
  };
}

async function signIn(base, tenant, login, password, extra = {}) {
  return call(base, tenantPath(tenant, '/access/sessions'), {
    method: 'POST',
    body: { login, password, ...extra },
  });
}

async function readMailSink(base) {
  const response = await call(base, '/api/v1/public/mail-sink');
  assertEqual(response.status, 200, 'mail sink status');
  assert(Array.isArray(response.body.mails), 'mail sink carries mails');
  return response.body.mails;
}

function sixDigitCode(mail) {
  const match = /(\d{6})/.exec(mail?.text ?? '');
  assert(match, `no six-digit code in mail: ${JSON.stringify(mail)}`);
  return match[1];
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

async function main() {
  let base = process.env.CHIGA_SMOKE_URL?.replace(/\/$/, '') ?? null;

  if (!base) {
    const port = await freePort();
    persistDir = await mkdtemp(path.join(tmpdir(), 'chiga-access-wrangler-'));
    base = `http://127.0.0.1:${port}`;
    const args = [
      '--yes', 'wrangler', 'dev',
      '--config', 'wrangler.jsonc',
      '--ip', '127.0.0.1',
      '--port', String(port),
      '--test-scheduled',
      '--log-level', 'error',
      '--show-interactive-dev-session=false',
      '--persist-to', persistDir,
    ];
    child = spawn('npx', args, {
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
    console.log(`workerd ready on ${base}`);
  } else {
    await waitForHealth(base, null, logs);
    console.log(`using running workerd on ${base}`);
  }

  const tenant = 'ashaiman';
  const ownerLogin = 'owner@chiga.local';
  const ownerPassword = 'owner-pass-1';
  const tenantRoute = (suffix) => tenantPath(tenant, suffix);

  // 1. Branding read is anonymous and falls back to Chiga without a name.
  const defaultBranding = await call(base, tenantPath('tema', '/branding'));
  assertEqual(defaultBranding.status, 200, 'default branding status');
  assertEqual(defaultBranding.body.name, 'Chiga', 'default branding name');
  await call(base, tenantPath(tenant, '/meta/name'), { method: 'PUT', body: 'Ashaiman Pure Water' });
  const branding = await call(base, tenantRoute('/branding'));
  assertEqual(branding.status, 200, 'branding status');
  assertEqual(branding.body.tenant, tenant, 'branding tenant');
  assertEqual(branding.body.name, 'Ashaiman Pure Water', 'branding name');
  console.log('PASS anonymous branding');

  // 2. Bootstrap the first owner once; a second bootstrap is refused.
  const bootstrap = await call(base, tenantRoute('/access/bootstrap'), {
    method: 'POST',
    body: { name: 'Auntie Akos', login: ownerLogin, password: ownerPassword },
  });
  assertEqual(bootstrap.status, 201, 'bootstrap status');
  assertEqual(bootstrap.body.name, 'Auntie Akos', 'bootstrap name');
  assertEqual(bootstrap.body.login, ownerLogin, 'bootstrap login');
  assertEqual(bootstrap.body.roles.length, 1, 'bootstrap roles count');
  assertEqual(bootstrap.body.roles[0], 'owner', 'bootstrap role');

  const secondBootstrap = await call(base, tenantRoute('/access/bootstrap'), {
    method: 'POST',
    body: { name: 'Second Owner', login: 'second@chiga.local', password: 'second-pass-1' },
  });
  assertState(secondBootstrap, 409, 'Access · already set up', 'second bootstrap');
  console.log('PASS bootstrap first owner');

  // 3. Failed sign-in states never set a cookie and share one state word.
  const wrongPassword = await signIn(base, tenant, ownerLogin, 'not-the-password');
  assertState(wrongPassword, 401, 'Credentials · invalid', 'wrong password');
  assertEqual(wrongPassword.setCookies.length, 0, 'wrong password set-cookie');

  const unknownLogin = await signIn(base, tenant, 'nobody@chiga.local', ownerPassword);
  assertState(unknownLogin, 401, 'Credentials · invalid', 'unknown login');
  assertEqual(unknownLogin.setCookies.length, 0, 'unknown login set-cookie');
  console.log('PASS invalid credentials refusal');

  // 4. Sign-in issues the same-origin, HttpOnly, Secure, SameSite=Lax cookie.
  const ownerSignIn = await signIn(base, tenant, ownerLogin, ownerPassword);
  assertEqual(ownerSignIn.status, 200, 'owner sign-in status');
  const owner = toSession(ownerSignIn, 'owner sign-in');
  assertEqual(owner.token.length, 64, 'session token length');
  assertEqual(owner.csrf.length, 64, 'csrf token length');
  assert(owner.body.csrfToken !== owner.token, 'csrf token must differ from session token');
  assert(!ownerSignIn.text.includes(owner.token), 'session token must not appear in body');
  assertEqual(owner.body.user.name, 'Auntie Akos', 'session user name');
  assertEqual(owner.body.user.login, ownerLogin, 'session user login');
  assertEqual(owner.body.user.roles[0], 'owner', 'session user role');
  assertEqual(owner.body.permissions.length, 53, 'owner permissions count');
  assertEqual(owner.body.permissions.includes('Configuration.Products.Write'), true, 'owner configures products');
  assertEqual(owner.body.permissions.includes('Configuration.CreditTerms.Write'), true, 'owner configures credit terms');
  assertEqual(owner.body.permissions.includes('Production.Runs.Write'), false, 'supervisor posts production runs');
  assertEqual(owner.body.permissions.includes('Production.Releases.Manage'), false, 'owner has no QA release grant');
  assertEqual(owner.body.permissions.includes('Reporting.Ledger.Read'), false, 'owner has no ledger grant');
  const expiresAtMs = Date.parse(owner.body.expiresAt);
  assert(Number.isFinite(expiresAtMs), 'session expiresAt must be a timestamp');
  assert(expiresAtMs > Date.now() + 11 * 3600 * 1000, 'session expiry should be about 12 hours ahead');
  assert(expiresAtMs < Date.now() + 13 * 3600 * 1000, 'session expiry should not exceed 12 hours');

  const setCookieLower = owner.rawSetCookie.toLowerCase();
  assert(setCookieLower.startsWith(`${COOKIE_NAME.toLowerCase()}=`), 'cookie name is __Host-chiga_session');
  for (const attribute of ['httponly', 'secure', 'samesite=lax', 'path=/', 'max-age=43200']) {
    assert(setCookieLower.includes(attribute), `session cookie missing ${attribute}: ${owner.rawSetCookie}`);
  }
  assert(!setCookieLower.includes('domain='), 'session cookie must not set Domain');

  const signedOutProbe = await call(base, tenantRoute('/access/session'));
  assertState(signedOutProbe, 401, 'Session · signed out', 'no session probe');

  const ownerSessionRead = await call(base, tenantRoute('/access/session'), { session: owner });
  assertEqual(ownerSessionRead.status, 200, 'owner session read status');
  assertEqual(ownerSessionRead.body.csrfToken, owner.csrf, 'owner session csrf');
  assertEqual(ownerSessionRead.body.permissions.length, 53, 'owner session permissions');

  const crossTenant = await call(base, tenantPath('tema', '/access/session'), { session: owner });
  assertState(crossTenant, 401, 'Session · signed out', 'cross-tenant session');
  console.log('PASS cookie session flags and tenant scoping');

  // 5. Owner creates users, assigns default bundles and reads the catalog.
  async function createUser(name, login, password) {
    const response = await call(base, tenantRoute('/access/users'), {
      method: 'POST',
      session: owner,
      csrf: owner.csrf,
      body: { name, login, password },
    });
    assertEqual(response.status, 201, `create user ${login} status`);
    return response.body;
  }

  const supervisorUser = await createUser('Yaw Mensah', 'supervisor@chiga.local', 'supervisor-pass-1');
  const qaUser = await createUser('Ama Owusu', 'qa@chiga.local', 'qa-pass-1');
  const accountantUser = await createUser('Comfort Boateng', 'accountant@chiga.local', 'accountant-pass-1');
  const riderUser = await createUser('Musah Ibrahim', 'rider@chiga.local', 'rider-pass-1');
  const batchUser = await createUser('Kofi Batch', 'batch@chiga.local', 'batch-pass-1');

  const duplicateUser = await call(base, tenantRoute('/access/users'), {
    method: 'POST',
    session: owner,
    csrf: owner.csrf,
    body: { name: 'Duplicate', login: 'SUPERVISOR@chiga.local', password: 'duplicate-pass-1' },
  });
  assertState(duplicateUser, 409, 'User · exists', 'duplicate user');

  async function assign(role, userId) {
    const response = await call(base, tenantRoute(`/access/roles/${role}/members/${userId}`), {
      method: 'PUT',
      session: owner,
      csrf: owner.csrf,
    });
    assertEqual(response.status, 200, `assign ${role} status`);
    return response.body;
  }

  await assign('supervisor', supervisorUser.id);
  await assign('qa', qaUser.id);
  await assign('accountant', accountantUser.id);
  await assign('rider', riderUser.id);

  const missingMember = await call(base, tenantRoute('/access/roles/rider/members/99999'), {
    method: 'PUT',
    session: owner,
    csrf: owner.csrf,
  });
  assert(missingMember.status === 404, `missing member status: ${missingMember.status}`);

  const initialRoles = await call(base, tenantRoute('/access/roles'), { session: owner });
  assertEqual(initialRoles.status, 200, 'owner roles status');
  assertEqual(initialRoles.body.defaultCount, 5, 'default roles count');
  assertEqual(initialRoles.body.customCount, 0, 'custom roles count');
  assertEqual(initialRoles.body.catalog.length, 75, 'catalog count');
  assertEqual(initialRoles.body.roles.length, 5, 'role list count');
  assertEqual(
    initialRoles.body.roles.map((role) => role.name).join(','),
    'owner,supervisor,qa,accountant,rider',
    'default role order',
  );
  assertEqual(
    initialRoles.body.roles.map((role) => role.grantCount).join(','),
    '53,12,3,12,3',
    'default grant counts',
  );
  assertEqual(
    initialRoles.body.roles.map((role) => role.memberCount).join(','),
    '1,1,1,1,1',
    'default member counts after assignment',
  );
  assert(
    initialRoles.body.catalog.some((permission) => permission.label === 'Production · Runs · read'),
    'catalog labels must use the frame words',
  );
  console.log('PASS owner users, default bundles and catalog');

  // 5b. Prehash credential: a browser-stretched secret (PBKDF2-SHA256, 600,000
  // iterations, salt = normalized login) signs in with no server-side KDF; a
  // legacy PBKDF2 row upgrades when the sign-in carries both credentials, and a
  // row stored under the retired browser salt upgrades when the sign-in carries
  // the retired prehash beside the current one.
  const PREHASH_SALT = 'chiga-prehash:v2:';
  const RETIRED_PREHASH_SALT = 'nsuosika-prehash:v1:';
  const stretchWith = (salt, login, password) => pbkdf2Sync(
    password,
    `${salt}${login.trim().toLowerCase()}`,
    600000,
    32,
    'sha256',
  ).toString('hex');
  const stretch = (login, password) => stretchWith(PREHASH_SALT, login, password);
  const stretchLegacy = (login, password) => stretchWith(RETIRED_PREHASH_SALT, login, password);

  const prehashLogin = 'prehash@chiga.local';
  const prehashSecret = stretch(prehashLogin, 'prehash-pass-1');
  const prehashUser = await call(base, tenantRoute('/access/users'), {
    method: 'POST',
    session: owner,
    csrf: owner.csrf,
    body: { name: 'Efua Prehash', login: prehashLogin, prehash: prehashSecret },
  });
  assertEqual(prehashUser.status, 201, 'create prehash user status');
  const prehashSignIn = await call(base, tenantRoute('/access/sessions'), {
    method: 'POST',
    body: { login: prehashLogin, prehash: prehashSecret },
  });
  assertEqual(prehashSignIn.status, 200, 'prehash sign-in status');
  assertEqual(prehashSignIn.body.user.login, prehashLogin, 'prehash sign-in login');

  const wrongPrehash = await call(base, tenantRoute('/access/sessions'), {
    method: 'POST',
    body: { login: prehashLogin, prehash: stretch(prehashLogin, 'wrong-pass-1') },
  });
  assertState(wrongPrehash, 401, 'Credentials · invalid', 'wrong prehash');

  const plainOnPrehash = await signIn(base, tenant, prehashLogin, 'prehash-pass-1');
  assertState(plainOnPrehash, 401, 'Credentials · invalid', 'plain password on a prehash row');

  await createUser('Kojo Legacy', 'legacy@chiga.local', 'legacy-pass-1');
  const legacySecret = stretch('legacy@chiga.local', 'legacy-pass-1');
  const upgradeSignIn = await call(base, tenantRoute('/access/sessions'), {
    method: 'POST',
    body: { login: 'legacy@chiga.local', password: 'legacy-pass-1', prehash: legacySecret },
  });
  assertEqual(upgradeSignIn.status, 200, 'legacy sign-in with prehash status');
  const afterUpgrade = await call(base, tenantRoute('/access/sessions'), {
    method: 'POST',
    body: { login: 'legacy@chiga.local', prehash: legacySecret },
  });
  assertEqual(afterUpgrade.status, 200, 'upgraded user prehash-only sign-in status');
  const plainAfterUpgrade = await signIn(base, tenant, 'legacy@chiga.local', 'legacy-pass-1');
  assertState(plainAfterUpgrade, 401, 'Credentials · invalid', 'plain password after upgrade');

  const oldSaltLogin = 'oldsalt@chiga.local';
  const oldSaltSecret = stretchLegacy(oldSaltLogin, 'oldsalt-pass-1');
  const newSaltSecret = stretch(oldSaltLogin, 'oldsalt-pass-1');
  const oldSaltUser = await call(base, tenantRoute('/access/users'), {
    method: 'POST',
    session: owner,
    csrf: owner.csrf,
    body: { name: 'Ama Old Salt', login: oldSaltLogin, prehash: oldSaltSecret },
  });
  assertEqual(oldSaltUser.status, 201, 'create old-salt prehash user status');
  const oldSaltClient = await call(base, tenantRoute('/access/sessions'), {
    method: 'POST',
    body: { login: oldSaltLogin, prehash: oldSaltSecret },
  });
  assertEqual(oldSaltClient.status, 200, 'old-salt prehash sign-in status');
  const newSaltOnly = await call(base, tenantRoute('/access/sessions'), {
    method: 'POST',
    body: { login: oldSaltLogin, prehash: newSaltSecret },
  });
  assertState(newSaltOnly, 401, 'Credentials · invalid', 'new-salt prehash on an old-salt row');
  const oldSaltMigrate = await call(base, tenantRoute('/access/sessions'), {
    method: 'POST',
    body: {
      login: oldSaltLogin,
      password: 'oldsalt-pass-1',
      prehash: newSaltSecret,
      legacyPrehash: oldSaltSecret,
    },
  });
  assertEqual(oldSaltMigrate.status, 200, 'old-salt prehash migration sign-in status');
  const oldSaltRetired = await call(base, tenantRoute('/access/sessions'), {
    method: 'POST',
    body: { login: oldSaltLogin, prehash: oldSaltSecret },
  });
  assertState(oldSaltRetired, 401, 'Credentials · invalid', 'retired prehash after migration');
  const newSaltAfter = await call(base, tenantRoute('/access/sessions'), {
    method: 'POST',
    body: { login: oldSaltLogin, prehash: newSaltSecret },
  });
  assertEqual(newSaltAfter.status, 200, 'new-salt prehash after migration status');
  console.log('PASS prehash credential, legacy upgrade and retired-salt migration');

  // 6. Custom role, grant refusal and member assignment.
  const createRole = await call(base, tenantRoute('/access/roles'), {
    method: 'POST',
    session: owner,
    csrf: owner.csrf,
    body: { name: 'batch-reader', description: 'Reads batches only' },
  });
  assertEqual(createRole.status, 201, 'create custom role status');
  assertEqual(createRole.body.name, 'batch-reader', 'custom role name');
  assertEqual(createRole.body.system, false, 'custom role system flag');
  assertEqual(createRole.body.grantCount, 0, 'custom role initial grants');

  const duplicateRole = await call(base, tenantRoute('/access/roles'), {
    method: 'POST',
    session: owner,
    csrf: owner.csrf,
    body: { name: 'Batch-Reader', description: 'duplicate' },
  });
  assertState(duplicateRole, 409, 'Role · exists', 'duplicate custom role');

  const badRole = await call(base, tenantRoute('/access/roles'), {
    method: 'POST',
    session: owner,
    csrf: owner.csrf,
    body: { name: 'bad role!', description: 'invalid' },
  });
  assertState(badRole, 400, 'Role · refused', 'invalid custom role');

  const grant = await call(base, tenantRoute('/access/roles/batch-reader/grants/Production.Batches.Read'), {
    method: 'PUT',
    session: owner,
    csrf: owner.csrf,
  });
  assertEqual(grant.status, 200, 'grant batch read status');
  assertEqual(grant.body.grantCount, 1, 'grant batch read count');
  assertEqual(grant.body.grants[0], 'Production.Batches.Read', 'grant batch read value');

  const unheldGrant = await call(base, tenantRoute('/access/roles/batch-reader/grants/Reporting.Ledger.Read'), {
    method: 'PUT',
    session: owner,
    csrf: owner.csrf,
  });
  assertState(unheldGrant, 403, 'Access · not permitted', 'owner cannot grant unheld permission');

  const unknownPermission = await call(
    base,
    tenantRoute('/access/roles/batch-reader/grants/Production.NotARealPermission'),
    { method: 'PUT', session: owner, csrf: owner.csrf },
  );
  assertState(unknownPermission, 400, 'Permission · not found', 'unknown permission grant');

  const missingRole = await call(base, tenantRoute('/access/roles/missing-role/grants/Production.Runs.Read'), {
    method: 'PUT',
    session: owner,
    csrf: owner.csrf,
  });
  assertState(missingRole, 404, 'Role · not found', 'grant to missing role');

  const revokeGrant = await call(base, tenantRoute('/access/roles/batch-reader/grants/Production.Batches.Read'), {
    method: 'DELETE',
    session: owner,
    csrf: owner.csrf,
  });
  assertEqual(revokeGrant.status, 200, 'revoke grant status');
  assertEqual(revokeGrant.body.grantCount, 0, 'revoke grant count');

  const regrant = await call(base, tenantRoute('/access/roles/batch-reader/grants/Production.Batches.Read'), {
    method: 'PUT',
    session: owner,
    csrf: owner.csrf,
  });
  assertEqual(regrant.status, 200, 'regrant status');
  assertEqual(regrant.body.grantCount, 1, 'regrant count');

  const batchAssignment = await assign('batch-reader', batchUser.id);
  assertEqual(batchAssignment.memberCount, 1, 'batch-reader member count');
  assertEqual(batchAssignment.members[0].name, 'Kofi Batch', 'batch-reader member name');

  const finalRoles = await call(base, tenantRoute('/access/roles'), { session: owner });
  assertEqual(finalRoles.status, 200, 'roles after custom status');
  assertEqual(finalRoles.body.defaultCount, 5, 'roles after custom defaults');
  assertEqual(finalRoles.body.customCount, 1, 'roles after custom count');
  assertEqual(finalRoles.body.roles.length, 6, 'roles after custom length');
  const batchRole = finalRoles.body.roles.find((role) => role.name === 'batch-reader');
  assertEqual(batchRole.system, false, 'batch role system');
  assertEqual(batchRole.grantCount, 1, 'batch role grant count');
  assertEqual(batchRole.memberCount, 1, 'batch role member count');
  assertEqual(finalRoles.body.roles.find((role) => role.name === 'owner').grantCount, 53, 'owner count final');
  console.log('PASS custom role, grant refusal and member assignment');

  // 7. Sign in each role and prove the 401/403 permission matrix.
  const supervisorSignIn = await signIn(base, tenant, 'supervisor@chiga.local', 'supervisor-pass-1');
  assertEqual(supervisorSignIn.status, 200, 'supervisor sign-in');
  const supervisor = toSession(supervisorSignIn, 'supervisor');
  assertEqual(supervisor.body.user.roles[0], 'supervisor', 'supervisor role');
  assertEqual(supervisor.body.permissions.length, 12, 'supervisor permission count');
  assert(supervisor.body.permissions.includes('Production.Runs.Write'), 'supervisor runs write');
  assert(!supervisor.body.permissions.includes('Reporting.Ledger.Read'), 'supervisor no ledger');

  const qaSignIn = await signIn(base, tenant, 'qa@chiga.local', 'qa-pass-1');
  assertEqual(qaSignIn.status, 200, 'qa sign-in');
  const qa = toSession(qaSignIn, 'qa');
  assertEqual(qa.body.user.roles[0], 'qa', 'qa role');
  assertEqual(qa.body.permissions.length, 3, 'qa permission count');
  assert(qa.body.permissions.includes('Production.Releases.Manage'), 'qa release manage');

  const accountantSignIn = await signIn(base, tenant, 'accountant@chiga.local', 'accountant-pass-1');
  assertEqual(accountantSignIn.status, 200, 'accountant sign-in');
  const accountant = toSession(accountantSignIn, 'accountant');
  assertEqual(accountant.body.user.roles[0], 'accountant', 'accountant role');
  assertEqual(accountant.body.permissions.length, 12, 'accountant permission count');
  assert(accountant.body.permissions.includes('Reporting.Ledger.Read'), 'accountant ledger read');

  const riderSignIn = await signIn(base, tenant, 'rider@chiga.local', 'rider-pass-1', { role: 'owner' });
  assertEqual(riderSignIn.status, 200, 'rider sign-in');
  const rider = toSession(riderSignIn, 'rider');
  assertEqual(rider.body.user.roles[0], 'rider', 'rider role ignores role picker field');
  assertEqual(rider.body.user.roles.length, 1, 'rider has one role');
  assertEqual(rider.body.permissions.length, 3, 'rider permission count');
  assert(rider.body.permissions.includes('Rider.Today.Read'), 'rider today read');
  assert(!rider.body.permissions.includes('Settlement.Trips.Write'), 'rider no settlement write');
  assert(!rider.body.permissions.includes('Production.Runs.Write'), 'rider cannot select owner bundle');

  const batchSignIn = await signIn(base, tenant, 'batch@chiga.local', 'batch-pass-1');
  assertEqual(batchSignIn.status, 200, 'batch sign-in');
  const batch = toSession(batchSignIn, 'batch');
  assertEqual(batch.body.user.roles[0], 'batch-reader', 'batch role');
  assertEqual(batch.body.permissions.length, 1, 'batch permission count');
  assertEqual(batch.body.permissions[0], 'Production.Batches.Read', 'batch permission');

  const nonOwners = [
    ['supervisor', supervisor],
    ['qa', qa],
    ['accountant', accountant],
    ['rider', rider],
    ['batch-reader', batch],
  ];

  for (const [label, session] of nonOwners) {
    const rolesProbe = await call(base, tenantRoute('/access/roles'), { session });
    assertState(rolesProbe, 403, 'Access · not permitted', `${label} reads roles`);

    const usersProbe = await call(base, tenantRoute('/access/users'), { session });
    assertState(usersProbe, 403, 'Access · not permitted', `${label} reads users`);

    const catalogProbe = await call(base, tenantRoute('/access/catalog'), { session });
    assertState(catalogProbe, 403, 'Access · not permitted', `${label} reads catalog`);

    const createRoleProbe = await call(base, tenantRoute('/access/roles'), {
      method: 'POST',
      session,
      csrf: session.csrf,
      body: { name: `probe-${label}`, description: 'should not create' },
    });
    assertState(createRoleProbe, 403, 'Access · not permitted', `${label} creates role`);

    const sessionProbe = await call(base, tenantRoute('/access/session'), { session });
    assertEqual(sessionProbe.status, 200, `${label} reads own session`);
  }

  const supervisorGrantAttempt = await call(
    base,
    tenantRoute('/access/roles/batch-reader/grants/Production.Runs.Read'),
    { method: 'PUT', session: supervisor, csrf: supervisor.csrf },
  );
  assertState(supervisorGrantAttempt, 403, 'Access · not permitted', 'supervisor cannot edit grants');

  const qaGrantAttempt = await call(
    base,
    tenantRoute('/access/roles/batch-reader/grants/Production.Releases.Manage'),
    { method: 'PUT', session: qa, csrf: qa.csrf },
  );
  assertState(qaGrantAttempt, 403, 'Access · not permitted', 'qa cannot edit grants');

  const accountantCreateUser = await call(base, tenantRoute('/access/users'), {
    method: 'POST',
    session: accountant,
    csrf: accountant.csrf,
    body: { name: 'Not Allowed', login: 'nope@chiga.local', password: 'nope-pass-1' },
  });
  assertState(accountantCreateUser, 403, 'Access · not permitted', 'accountant cannot create user');

  const anonymousRoles = await call(base, tenantRoute('/access/roles'));
  assertState(anonymousRoles, 401, 'Session · signed out', 'anonymous roles read');

  const anonymousCreate = await call(base, tenantRoute('/access/users'), {
    method: 'POST',
    body: { name: 'Anonymous', login: 'anon@chiga.local', password: 'anon-pass-1' },
  });
  assertState(anonymousCreate, 401, 'Session · signed out', 'anonymous mutation');
  console.log('PASS 401/403 permission matrix and no role picker');

  // 8. CSRF is required on authenticated mutations.
  const noCsrf = await call(base, tenantRoute('/access/users'), {
    method: 'POST',
    session: owner,
    body: { name: 'No CSRF', login: 'nocsrf@chiga.local', password: 'nocsrf-pass-1' },
  });
  assertState(noCsrf, 403, 'Access · not permitted', 'mutation without csrf');

  const wrongCsrf = await call(base, tenantRoute('/access/users'), {
    method: 'POST',
    session: owner,
    csrf: '0'.repeat(64),
    body: { name: 'Wrong CSRF', login: 'wrongcsrf@chiga.local', password: 'wrongcsrf-pass-1' },
  });
  assertState(wrongCsrf, 403, 'Access · not permitted', 'mutation with wrong csrf');

  const withCsrf = await call(base, tenantRoute('/access/users'), {
    method: 'POST',
    session: owner,
    csrf: owner.csrf,
    body: { name: 'Extra User', login: 'extra@chiga.local', password: 'extra-pass-1' },
  });
  assertEqual(withCsrf.status, 201, 'mutation with csrf');

  const readWithoutCsrf = await call(base, tenantRoute('/access/users'), { session: owner });
  assertEqual(readWithoutCsrf.status, 200, 'GET does not require csrf');
  assertEqual(readWithoutCsrf.body.users.length, 10, 'users count after csrf test');

  const signOutNoCsrf = await call(base, tenantRoute('/access/sign-out'), {
    method: 'POST',
    session: owner,
  });
  assertState(signOutNoCsrf, 403, 'Access · not permitted', 'sign-out without csrf');

  const stillValid = await call(base, tenantRoute('/access/session'), { session: owner });
  assertEqual(stillValid.status, 200, 'session survives refused sign-out');
  console.log('PASS csrf on authenticated mutations');

  // 9. Sign-out clears the cookie and revokes the session.
  const signOut = await call(base, tenantRoute('/access/sign-out'), {
    method: 'POST',
    session: owner,
    csrf: owner.csrf,
  });
  assertEqual(signOut.status, 204, 'sign-out status');
  const cleared = signOut.setCookies.find((cookie) => cookie.startsWith(`${COOKIE_NAME}=`));
  assert(cleared, 'sign-out must clear the session cookie');
  assert(cleared.toLowerCase().includes('max-age=0'), `sign-out clear header: ${cleared}`);

  const afterSignOut = await call(base, tenantRoute('/access/session'), { session: owner });
  assertState(afterSignOut, 401, 'Session · expired', 'session after sign-out');
  console.log('PASS sign-out clears cookie and expires session');

  // 10. Revoking a user's sessions invalidates existing cookies immediately.
  const ownerAgainResponse = await signIn(base, tenant, ownerLogin, ownerPassword);
  assertEqual(ownerAgainResponse.status, 200, 'owner second sign-in');
  const ownerAgain = toSession(ownerAgainResponse, 'owner again');

  const revoke = await call(base, tenantRoute(`/access/users/${supervisorUser.id}/revoke`), {
    method: 'POST',
    session: ownerAgain,
    csrf: ownerAgain.csrf,
  });
  assertEqual(revoke.status, 200, 'revoke sessions status');
  assertEqual(revoke.body.revoked, 1, 'revoked session count');

  const revokedProbe = await call(base, tenantRoute('/access/session'), { session: supervisor });
  assertState(revokedProbe, 401, 'Session · expired', 'revoked supervisor session');

  const revokeAgain = await call(base, tenantRoute(`/access/users/${supervisorUser.id}/revoke`), {
    method: 'POST',
    session: ownerAgain,
    csrf: ownerAgain.csrf,
  });
  assertEqual(revokeAgain.status, 200, 'second revoke status');
  assertEqual(revokeAgain.body.revoked, 0, 'second revoke count');

  const supervisorAgainSignIn = await signIn(base, tenant, 'supervisor@chiga.local', 'supervisor-pass-1');
  assertEqual(supervisorAgainSignIn.status, 200, 'supervisor signs in again');
  const supervisorAgain = toSession(supervisorAgainSignIn, 'supervisor again');
  const supervisorAgainRead = await call(base, tenantRoute('/access/session'), { session: supervisorAgain });
  assertEqual(supervisorAgainRead.status, 200, 'new supervisor session valid');

  const oldSupervisorStillDead = await call(base, tenantRoute('/access/session'), { session: supervisor });
  assertState(oldSupervisorStillDead, 401, 'Session · expired', 'old supervisor session stays expired');

  const missingRevoke = await call(base, tenantRoute('/access/users/99999/revoke'), {
    method: 'POST',
    session: ownerAgain,
    csrf: ownerAgain.csrf,
  });
  assertState(missingRevoke, 404, 'User · not found', 'revoke missing user');

  const forbiddenRevoke = await call(base, tenantRoute(`/access/users/${ownerAgain.body.user.id}/revoke`), {
    method: 'POST',
    session: supervisorAgain,
    csrf: supervisorAgain.csrf,
  });
  assertState(forbiddenRevoke, 403, 'Access · not permitted', 'supervisor cannot revoke users');
  console.log('PASS user session revocation');

  // 11. Email verification: the owner sets an address, reads the code from the
  // dev mail sink and verifies it.
  const signedOutEmail = await call(base, tenantRoute('/access/email'));
  assertState(signedOutEmail, 401, 'Session · signed out', 'anonymous email state');
  const emailState = await call(base, tenantRoute('/access/email'), { session: ownerAgain });
  assertEqual(emailState.status, 200, 'email state status');
  assertEqual(emailState.body.email, null, 'email starts empty');
  assertEqual(emailState.body.verified, false, 'email starts unverified');
  assertEqual(emailState.body.mailReady, true, 'dev mail sink is ready');

  const noCsrfEmail = await call(base, tenantRoute('/access/email'), {
    method: 'POST',
    session: ownerAgain,
    body: { email: 'owner@ashaiman.water' },
  });
  assertState(noCsrfEmail, 403, 'Access · not permitted', 'email without csrf');

  const badEmail = await call(base, tenantRoute('/access/email'), {
    method: 'POST',
    session: ownerAgain,
    csrf: ownerAgain.csrf,
    body: { email: 'not-an-email' },
  });
  assertState(badEmail, 400, 'Email · invalid', 'invalid email');

  const asked = await call(base, tenantRoute('/access/email'), {
    method: 'POST',
    session: ownerAgain,
    csrf: ownerAgain.csrf,
    body: { email: 'Owner@Ashaiman.Water' },
  });
  assertEqual(asked.status, 200, 'email code status');
  assertEqual(asked.body.email, 'owner@ashaiman.water', 'email normalized');
  assertEqual(asked.body.masked, 'o***@ashaiman.water', 'email masked');
  assertEqual(asked.body.verified, false, 'email not yet verified');
  assertEqual(asked.body.notice, 'Code sent', 'code sent notice');

  const verifyMail = (await readMailSink(base))
    .find((mail) => mail.to === 'owner@ashaiman.water' && mail.subject === 'Chiga · Verify email');
  assert(verifyMail, 'verify mail in the sink');
  assert(verifyMail.text.includes('Ashaiman Pure Water'), 'verify mail names the shop');
  assert(verifyMail.html.startsWith('<!doctype html>'), 'verify mail carries the HTML template');
  assert(verifyMail.html.includes('<title>Verify your email</title>'), 'verify mail template title');
  assert(verifyMail.html.includes('Ashaiman Pure Water'), 'verify mail html names the shop');
  assert(!verifyMail.html.includes('href=') && !verifyMail.html.includes('<script'),
    'verify mail template carries no link or script');

  const verifyCode = sixDigitCode(verifyMail);
  assert(verifyMail.html.includes(verifyCode), 'verify mail html carries the code');
  const wrongVerify = await call(base, tenantRoute('/access/email/verify'), {
    method: 'POST',
    session: ownerAgain,
    csrf: ownerAgain.csrf,
    body: { code: verifyCode === '000000' ? '111111' : '000000' },
  });
  assertState(wrongVerify, 422, 'Email code · invalid', 'wrong email code');

  const verified = await call(base, tenantRoute('/access/email/verify'), {
    method: 'POST',
    session: ownerAgain,
    csrf: ownerAgain.csrf,
    body: { code: verifyCode },
  });
  assertEqual(verified.status, 200, 'verify email status');
  assertEqual(verified.body.verified, true, 'email verified');
  assertEqual(verified.body.notice, 'Email verified', 'email verified notice');
  const afterVerify = await call(base, tenantRoute('/access/email'), { session: ownerAgain });
  assertEqual(afterVerify.body.verified, true, 'email state verified');
  assertEqual(afterVerify.body.masked, 'o***@ashaiman.water', 'masked email stays');
  console.log('PASS email verification through the mail sink');

  // 12. Forgot password: an unknown login is accepted without a mail; the
  // owner's verified address receives a code that resets the password, signs
  // every session out and cannot be spent twice.
  const beforeForgot = (await readMailSink(base)).length;
  const unknownForgot = await call(base, tenantRoute('/access/password/forgot'), {
    method: 'POST',
    body: { login: 'nobody@ashaiman.water' },
  });
  assertEqual(unknownForgot.status, 200, 'unknown forgot status');
  assertEqual(unknownForgot.body.accepted, true, 'unknown forgot accepted');
  assertEqual((await readMailSink(base)).length, beforeForgot, 'unknown login sends no mail');

  const forgot = await call(base, tenantRoute('/access/password/forgot'), {
    method: 'POST',
    body: { login: ownerLogin },
  });
  assertEqual(forgot.status, 200, 'forgot status');
  assertEqual(forgot.body.accepted, true, 'forgot accepted');
  const resetMail = (await readMailSink(base))
    .find((mail) => mail.to === 'owner@ashaiman.water' && mail.subject === 'Chiga · Reset password');
  assert(resetMail, 'reset mail in the sink');
  assert(resetMail.text.includes(ownerLogin), 'reset mail names the login');
  assert(resetMail.html.startsWith('<!doctype html>'), 'reset mail carries the HTML template');
  assert(resetMail.html.includes('Reset your password'), 'reset mail template heading');
  assert(resetMail.html.includes(ownerLogin), 'reset mail html names the login');
  assert(!resetMail.html.includes('href=') && !resetMail.html.includes('<script'),
    'reset mail template carries no link or script');
  const resetCode = sixDigitCode(resetMail);
  assert(resetMail.html.includes(resetCode), 'reset mail html carries the code');

  const wrongReset = await call(base, tenantRoute('/access/password/reset'), {
    method: 'POST',
    body: { login: ownerLogin, code: resetCode === '000000' ? '111111' : '000000', password: 'owner-pass-2' },
  });
  assertState(wrongReset, 422, 'Reset code · invalid', 'wrong reset code');

  const reset = await call(base, tenantRoute('/access/password/reset'), {
    method: 'POST',
    body: { login: ownerLogin, code: resetCode, password: 'owner-pass-2' },
  });
  assertEqual(reset.status, 200, 'reset status');
  assertEqual(reset.body.reset, true, 'reset done');

  const oldPassword = await signIn(base, tenant, ownerLogin, ownerPassword);
  assertState(oldPassword, 401, 'Credentials · invalid', 'old password refused');
  const newPassword = await signIn(base, tenant, ownerLogin, 'owner-pass-2');
  assertEqual(newPassword.status, 200, 'new password sign-in');
  const resetSession = toSession(newPassword, 'reset sign-in');
  const resetProbe = await call(base, tenantRoute('/access/session'), { session: resetSession });
  assertEqual(resetProbe.status, 200, 'new session valid');
  const oldSessionDead = await call(base, tenantRoute('/access/session'), { session: ownerAgain });
  assertState(oldSessionDead, 401, 'Session · expired', 'old session after reset');

  const spentReset = await call(base, tenantRoute('/access/password/reset'), {
    method: 'POST',
    body: { login: ownerLogin, code: resetCode, password: 'owner-pass-3' },
  });
  assertState(spentReset, 422, 'Reset code · invalid', 'spent reset code');
  console.log('PASS forgot and reset through the mail sink');

  // 13. The fourth forgot request in the hour is refused, and an unknown login
  // is refused on the same count — the throttle never says whether a login
  // exists (CHIGA-D-150).
  async function assertForgotThrottle(login, label) {
    for (let attempt = 0; attempt < 2; attempt++) {
      const repeat = await call(base, tenantRoute('/access/password/forgot'), {
        method: 'POST',
        body: { login },
      });
      assertEqual(repeat.status, 200, `${label} forgot repeat status`);
      assertEqual(repeat.body.accepted, true, `${label} forgot repeat accepted`);
    }
    const throttled = await call(base, tenantRoute('/access/password/forgot'), {
      method: 'POST',
      body: { login },
    });
    assertState(throttled, 429, 'Reset · too many codes', `${label} fourth forgot in an hour`);
  }
  await assertForgotThrottle(ownerLogin, 'owner');
  await assertForgotThrottle('nobody@ashaiman.water', 'unknown');
  console.log('PASS forgot throttle · 429 for a real and an unknown login');

  // 14. The app origin's shell is served by Cloudflare's asset store
  // (CHIGA-D-157/159): static files directly, every client route through the
  // single-page-application fallback, with the ShellPolicy headers from
  // public/_headers — no x-request-id on any of them, so no page load invokes
  // the Worker. public/_redirects keeps /index.html a direct 200 (no redirect
  // into the service worker precache). Only the bypass prefixes run the Worker.
  async function originProbe(path, headers = {}) {
    const response = await fetch(base + path, { headers, redirect: 'manual' });
    return {
      status: response.status,
      headers: response.headers,
      body: await response.text(),
    };
  }
  const shellBody = '<div id="root"></div>';
  const originCsp = "default-src 'self'; script-src 'self'; style-src 'self' 'unsafe-inline'; "
    + "img-src 'self' data: blob:; font-src 'self'; connect-src 'self'; worker-src 'self'; "
    + "manifest-src 'self'; object-src 'none'; base-uri 'self'; form-action 'self'; "
    + "frame-ancestors 'none'";
  function assertOriginSecurity(response, label) {
    assertEqual(response.headers.get('content-security-policy'), originCsp, `${label} CSP`);
    assertEqual(response.headers.get('x-content-type-options'), 'nosniff', `${label} nosniff`);
    assertEqual(response.headers.get('referrer-policy'), 'no-referrer', `${label} referrer policy`);
    assertEqual(response.headers.get('x-frame-options'), 'DENY', `${label} frame options`);
    assertEqual(
      response.headers.get('permissions-policy'),
      'geolocation=(), microphone=()',
      `${label} permissions policy`,
    );
  }
  function assertAssetServed(response, label) {
    assertEqual(response.headers.get('x-request-id'), null, `${label} must be served by the asset store`);
  }
  function assertWorkerServed(response, label) {
    assert(response.headers.get('x-request-id') !== null, `${label} must be served by the Worker`);
  }
  function assertShellDocument(response, label) {
    const contentType = response.headers.get('content-type') || '';
    assert(contentType.startsWith('text/html'), `${label} content-type: ${contentType}`);
    assertEqual(response.headers.get('cache-control'), 'no-cache, must-revalidate', `${label} cache`);
    assert(response.body.includes(shellBody), `${label} carries the shell document`);
  }

  const rootDocument = await originProbe('/');
  assertEqual(rootDocument.status, 200, 'app origin / status');
  assertOriginSecurity(rootDocument, 'app origin /');
  assertAssetServed(rootDocument, 'app origin /');
  assertShellDocument(rootDocument, 'app origin /');

  const indexDocument = await originProbe('/index.html');
  assertEqual(indexDocument.status, 200, '/index.html is a direct 200, never a redirect');
  assertEqual(indexDocument.headers.get('location'), null, '/index.html has no Location header');
  assertAssetServed(indexDocument, '/index.html');
  assertOriginSecurity(indexDocument, '/index.html');
  assertShellDocument(indexDocument, '/index.html');

  const staticAssets = [
    ['/app.js', 'text/javascript; charset=utf-8', 100000],
    ['/screens.js', 'text/javascript; charset=utf-8', 400000],
    ['/app.css', 'text/css; charset=utf-8', 30000],
    ['/sw.js', 'text/javascript; charset=utf-8', 1000],
    ['/manifest.webmanifest', 'application/manifest+json; charset=utf-8', 300],
  ];
  for (const [assetPath, contentType, minLength] of staticAssets) {
    const asset = await originProbe(assetPath);
    assertEqual(asset.status, 200, `${assetPath} status`);
    assertAssetServed(asset, assetPath);
    assertOriginSecurity(asset, assetPath);
    assertEqual(asset.headers.get('content-type'), contentType, `${assetPath} content-type`);
    assertEqual(asset.headers.get('cache-control'), 'no-cache, must-revalidate', `${assetPath} cache`);
    assert(asset.body.length >= minLength, `${assetPath} body length ${asset.body.length}`);
  }

  const icon = await originProbe('/icons/icon-192.png');
  assertEqual(icon.status, 200, 'icon status');
  assertAssetServed(icon, '/icons/icon-192.png');
  assertOriginSecurity(icon, '/icons/icon-192.png');
  assertEqual(icon.headers.get('content-type'), 'image/png', 'icon content-type');
  assertEqual(icon.headers.get('cache-control'), 'public, max-age=31536000, immutable', 'icon cache');

  // Every client route — including the retired identity-server prefixes
  // (CHIGA-D-158) — answers the shell document from the asset store: no Worker
  // invocation, no x-request-id, headers from public/_headers.
  const clientRoutes = [
    '/login',
    '/roles',
    '/owner/overview',
    '/platform',
    '/setup',
    '/bff/user',
    '/connect/authorize',
    '/.well-known/openid-configuration',
  ];
  for (const clientRoute of clientRoutes) {
    const shellRoute = await originProbe(clientRoute, { 'sec-fetch-mode': 'navigate', accept: 'text/html' });
    assertEqual(shellRoute.status, 200, `${clientRoute} shell status`);
    assertAssetServed(shellRoute, clientRoute);
    assertOriginSecurity(shellRoute, clientRoute);
    assertShellDocument(shellRoute, clientRoute);
  }

  // The SPA fallback answers every unmatched path with the shell document (not
  // a 404). A missing /icons/* path must keep the /* no-cache policy — the
  // immutable rule names the shipped icon files exactly.
  for (const missingPath of ['/missing.js', '/icons/missing.png']) {
    const missing = await originProbe(missingPath, { accept: '*/*' });
    assertEqual(missing.status, 200, `${missingPath} falls back to the shell document`);
    assertAssetServed(missing, missingPath);
    assertOriginSecurity(missing, missingPath);
    assertShellDocument(missing, missingPath);
  }

  const originApi = await originProbe('/api/v1/public/platform-notice');
  assertEqual(originApi.status, 200, 'public notice status');
  assertWorkerServed(originApi, '/api/v1/public/platform-notice');
  assertOriginSecurity(originApi, '/api/v1/public/platform-notice');
  assertEqual(originApi.headers.get('cache-control'), 'no-store', 'public notice cache');
  assertEqual(JSON.parse(originApi.body).maintenance, false, 'public notice body');

  const apiRoot = await originProbe('/api', { accept: '*/*' });
  assertEqual(apiRoot.status, 404, '/api exact still runs the Worker (bypass prefix)');
  assertWorkerServed(apiRoot, '/api');
  assertEqual(apiRoot.headers.get('cache-control'), 'no-store', '/api cache');

  const originHealth = await originProbe('/health');
  assertEqual(originHealth.status, 200, '/health status');
  assertWorkerServed(originHealth, '/health');
  assertEqual(JSON.parse(originHealth.body).status, 'ok', '/health body');

  const passportBypass = await originProbe('/passport/tema/B-0001-A', {
    'sec-fetch-mode': 'navigate',
    accept: 'text/html',
  });
  assertEqual(passportBypass.status, 404, 'unknown passport is not the shell (bypass prefix)');
  assertWorkerServed(passportBypass, '/passport/*');
  assertEqual(JSON.parse(passportBypass.body).error, 'Passport · not found', 'passport bypass refusal');
  console.log('PASS app origin · SPA-fallback shell from the asset store, _headers policy, _redirects 200, bypass prefixes run the Worker');

  console.log('SMOKE PASS — bootstrap, cookie session, CSRF, 401/403 matrix, roles, grants, members, logout, revoke, email verification, password reset and the app origin boundary');
  return 0;
}

let exitCode = 0;
try {
  exitCode = await main();
} catch (error) {
  console.error(`SMOKE FAIL — ${error?.message ?? error}`);
  if (logs.length > 0) {
    console.error('--- worker log tail ---');
    console.error(logs.join('').slice(-3000));
  }
  exitCode = 1;
} finally {
  await stopWorker();
}
process.exit(exitCode);
