#!/usr/bin/env node
// W6-04 runtime smoke: full tenant export, restore into a fresh Durable Object
// and both day identities preserved; retention blank refuses purge and import,
// retention set allows the purge gate; audit export JSON/CSV with checksum;
// platform Ops backup overview rows and counts.
//
// Usage:
//   node scripts/smoke-backup-admin.mjs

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
const SHOP_CODE = 'adom-backup';
const OWNER_LOGIN = 'owner@adombackup.gh';
const OWNER_PASSWORD = 'Str0ng!Pass2026';
const PLATFORM_LOGIN = 'platform@chiga.local';
const PLATFORM_PASSWORD = 'platform-local-2026';
const PLATFORM_COOKIE = '__Host-chiga_platform_session';
const ACCOUNTANT_LOGIN = 'accountant@chiga.local';
const ACCOUNTANT_PASSWORD = 'accountant-pass-1';
const NOTE = 'Restore preserves both identities · blank retention withholds purge';
const BAGS_CHECK = 'Check · 475 + 45 + 22 + 0 + 458 = 1,000 bags';
const MONEY_CHECK = 'Check · 6,155.00 + 85.00 short = 6,240.00 value loaded';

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
    disposition: response.headers.get('content-disposition') || '',
    checksumHeader: response.headers.get('x-audit-checksum') || '',
    rowsHeader: response.headers.get('x-audit-rows') || '',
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

async function platformSignIn(base) {
  const response = await call(base, '/api/v1/ops/sessions', {
    method: 'POST',
    body: { login: PLATFORM_LOGIN, password: PLATFORM_PASSWORD },
  });
  assertEqual(response.status, 200, 'platform sign-in status');
  const raw = response.setCookies.find((cookie) => cookie.startsWith(`${PLATFORM_COOKIE}=`));
  assert(raw, 'platform sign-in: missing platform cookie');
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

async function startWorker(label) {
  const port = await freePort();
  persistDir = await mkdtemp(path.join(tmpdir(), `chiga-${label}-`));
  const base = `http://127.0.0.1:${port}`;
  child = spawn('npx', [
    '--yes', 'wrangler', 'dev',
    '--config', 'wrangler.jsonc',
    '--ip', '127.0.0.1',
    '--port', String(port),
    '--log-level', 'error',
    '--show-interactive-dev-session=false',
    '--var', `PLATFORM_OPERATOR_LOGIN:${PLATFORM_LOGIN}`,
    '--var', `PLATFORM_OPERATOR_PASSWORD:${PLATFORM_PASSWORD}`,
    '--var', 'PLATFORM_OPERATOR_NAME:Platform Operator',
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
  console.log(`fresh workerd ready on ${base} (${label})`);
  return base;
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
  let base = await startWorker('backup-admin-a');
  let platform = await platformSignIn(base);
  const onboarded = await call(base, '/api/v1/public/onboarding', {
    method: 'POST',
    body: await signupBody(base, call, onboarding()),
  });
  assertEqual(onboarded.status, 201, 'onboarding status');
  const fixtureText = await readFile(FIXTURE, 'utf8');
  const loaded = await call(base, tenantRoute('/fixture/load'), {
    method: 'POST',
    headers: { 'content-type': 'application/json' },
    body: fixtureText,
  });
  assertEqual(loaded.status, 200, 'fixture load status');
  assertEqual(loaded.body.bagsBalanced, true, 'fixture bags balanced');
  assertEqual(loaded.body.moneyBalanced, true, 'fixture money balanced');

  const ownerSignIn = await call(base, tenantRoute('/access/sessions'), {
    method: 'POST',
    body: { login: OWNER_LOGIN, password: OWNER_PASSWORD },
  });
  assertEqual(ownerSignIn.status, 200, 'owner sign-in status');
  const owner = toSession(ownerSignIn, 'owner sign-in');
  const accountantUser = await call(base, tenantRoute('/access/users'), {
    method: 'POST',
    session: owner,
    csrf: owner.csrf,
    body: { name: 'Comfort Boateng', login: ACCOUNTANT_LOGIN, password: ACCOUNTANT_PASSWORD },
  });
  assertEqual(accountantUser.status, 201, 'create accountant status');
  const accountantRole = await call(
    base,
    tenantRoute(`/access/roles/accountant/members/${accountantUser.body.id}`),
    { method: 'PUT', session: owner, csrf: owner.csrf },
  );
  assertEqual(accountantRole.status, 200, 'assign accountant status');
  const accountantSignIn = await call(base, tenantRoute('/access/sessions'), {
    method: 'POST',
    body: { login: ACCOUNTANT_LOGIN, password: ACCOUNTANT_PASSWORD },
  });
  assertEqual(accountantSignIn.status, 200, 'accountant sign-in status');
  const accountant = toSession(accountantSignIn, 'accountant sign-in');
  assert(!owner.body.permissions.includes('Reporting.Ledger.Read'),
    'owner lacks ledger read');
  console.log('PASS fixture loaded and owner/accountant sessions opened');

  const blankPurge = await call(base, tenantRoute('/retention/purge'), {
    method: 'POST',
    session: owner,
    csrf: owner.csrf,
  });
  assertState(blankPurge, 409, 'Retention · not configured', 'blank retention purge');
  const blankRegister = await call(base, tenantRoute('/configuration/retention'), {
    session: owner,
  });
  assertEqual(blankRegister.status, 200, 'blank retention register status');
  assertEqual(blankRegister.body.importBlocked, true, 'blank register import blocked');
  assertEqual(blankRegister.body.classesUnconfigured, 6, 'blank register unconfigured');
  const blankExport = await call(base, tenantRoute('/backup/export'), { session: owner });
  assertEqual(blankExport.status, 200, 'blank retention export status');
  assertEqual(blankExport.body.format, 2, 'blank export format');
  assertEqual(blankExport.body.tableCount, 97, 'blank export tables');
  assertEqual(blankExport.body.tables.length, 97, 'blank export table rows');
  assertEqual(blankExport.disposition, `attachment; filename="${SHOP_CODE}-export.json"`,
    'export disposition');
  assertEqual(blankExport.body.checksum.length, 64, 'blank export checksum');
  console.log('PASS blank retention refuses purge and still exports');

  for (const recordClass of ['production', 'quality', 'stock', 'sales', 'money', 'identity']) {
    const set = await call(base, tenantRoute('/configuration/retention'), {
      method: 'POST',
      session: owner,
      csrf: owner.csrf,
      body: {
        recordClass,
        periodMonths: 72,
        effectiveFrom: '2026-11-01',
        authority: 'counsel',
      },
    });
    assertEqual(set.status, 201, `set retention ${recordClass} status`);
  }
  const register = await call(base, tenantRoute('/configuration/retention'), { session: owner });
  assertEqual(register.body.importBlocked, false, 'retention register unblocked');
  assertEqual(register.body.classesUnconfigured, 0, 'retention classes configured');
  const purge = await call(base, tenantRoute('/retention/purge'), {
    method: 'POST',
    session: owner,
    csrf: owner.csrf,
  });
  assertEqual(purge.status, 200, 'configured retention purge status');
  assertEqual(purge.body.blocked, false, 'configured purge blocked');
  assertEqual(purge.body.state, 'ready', 'configured purge state');
  assertEqual(purge.body.stateLabel, 'Ready', 'configured purge label');
  assertEqual(purge.body.classes.length, 6, 'configured purge classes');
  assert(purge.body.classes.every((item) => item.periodMonths === 72 && item.cutoffDate),
    'configured purge has period and cutoff');
  assertEqual(purge.body.note, 'Retention gate · no rows removed', 'purge note');
  console.log('PASS retention blank refuses purge, six 72-month classes allow the gate');

  const anonymousBackup = await call(base, tenantRoute('/backup'), { method: 'POST' });
  assertState(anonymousBackup, 401, 'Platform · signed out', 'anonymous tenant backup');
  const backup = await call(base, tenantRoute('/backup'), {
    method: 'POST',
    session: platform,
    csrf: platform.csrf,
  });
  assertEqual(backup.status, 200, 'R2 backup status');
  const restore = await call(base, tenantRoute('/restore'), {
    method: 'POST',
    session: platform,
    csrf: platform.csrf,
  });
  assertEqual(restore.status, 200, 'R2 restore status');
  assertEqual(restore.body.ok, true, 'R2 restore ok');

  const exported = await call(base, tenantRoute('/backup/export'), { session: owner });
  assertEqual(exported.status, 200, 'full export status');
  const packageBody = exported.body;
  assertEqual(packageBody.format, 2, 'full export format');
  assertEqual(packageBody.tenant, SHOP_CODE, 'full export tenant');
  assertEqual(packageBody.schemaVersion, 29, 'full export schema version');
  assertEqual(packageBody.tableCount, 97, 'full export table count');
  assertEqual(packageBody.tables.length, 97, 'full export tables');
  assert(packageBody.rowCount > 0, 'full export rows');
  assertEqual(packageBody.checksum.length, 64, 'full export checksum');
  for (const table of ['fixture_days', 'production_runs', 'trip_settlements', 'configuration_retention_policies']) {
    assert(packageBody.tables.some((item) => item.name === table), `export table ${table}`);
  }
  console.log('PASS full tenant export carries 97 tables and a checksum');

  const anonymousAudit = await call(base, tenantRoute('/audit/export'));
  assertState(anonymousAudit, 401, 'Session · signed out', 'anonymous audit export');
  const ownerAudit = await call(base, tenantRoute('/audit/export'), { session: owner });
  assertState(ownerAudit, 403, 'Access · not permitted', 'owner audit export');
  const badAuditFormat = await call(base, tenantRoute('/audit/export?format=xml'), {
    session: accountant,
  });
  assertState(badAuditFormat, 422, 'Audit export · format invalid', 'audit export format');
  const badAuditPeriod = await call(base, tenantRoute('/audit/export?from=2026-12-02&to=2026-12-01'), {
    session: accountant,
  });
  assertState(badAuditPeriod, 422, 'Audit export · period invalid', 'audit export period');
  const auditJson = await call(base, tenantRoute('/audit/export'), { session: accountant });
  assertEqual(auditJson.status, 200, 'audit export json status');
  assertEqual(auditJson.body.exportNo, 'AUD-0001', 'audit export number');
  assertEqual(auditJson.body.tenant, SHOP_CODE, 'audit export tenant');
  assert(auditJson.body.rowCount > 0, 'audit export rows');
  assertEqual(auditJson.body.rows.length, auditJson.body.rowCount, 'audit export row count');
  assertEqual(auditJson.body.checksum.length, 64, 'audit export checksum');
  const auditCsv = await call(base, tenantRoute('/audit/export?format=csv'), { session: accountant });
  assertEqual(auditCsv.status, 200, 'audit export csv status');
  assert(auditCsv.contentType.startsWith('text/csv'), 'audit export csv content type');
  assertEqual(auditCsv.disposition, 'attachment; filename="AUD-0001.csv"', 'audit csv disposition');
  assert(auditCsv.text.startsWith('recorded_at,recorded_label,actor,object,action,reason,document,kind,source\n'),
    'audit csv header');
  assertEqual(auditCsv.text.split('\n').filter((line) => line.length > 0).length,
    auditJson.body.rowCount + 1, 'audit csv line count');
  assertEqual(auditCsv.checksumHeader, auditJson.body.checksum, 'audit csv checksum header');
  assertEqual(auditCsv.rowsHeader, String(auditJson.body.rowCount), 'audit csv rows header');
  console.log('PASS audit export JSON/CSV rows, checksum and role gates');

  const overview = await call(base, '/api/v1/ops/backup', { session: platform });
  assertEqual(overview.status, 200, 'ops backup status');
  assertEqual(overview.body.tenantCount, 1, 'ops backup tenant count');
  assertEqual(overview.body.backupCount, 1, 'ops backup backup count');
  assertEqual(overview.body.verifiedCount, 1, 'ops backup verified count');
  assertEqual(overview.body.auditExportCount, 1, 'ops backup audit export count');
  assertEqual(overview.body.retentionSetCount, 1, 'ops backup retention set count');
  assertEqual(overview.body.blockedCount, 0, 'ops backup blocked count');
  assertEqual(overview.body.note, NOTE, 'ops backup note');
  const row = overview.body.rows[0];
  assertEqual(row.tenant, `tenant:${SHOP_CODE}`, 'ops backup row tenant');
  assertEqual(row.snapshotLabel, 'format 2 · 97 tables', 'ops backup snapshot label');
  assert(row.backupLabel.endsWith(' · format 2'), 'ops backup backup label');
  assert(row.restoreLabel.endsWith(' · Verified'), 'ops backup restore label');
  assert(row.auditExportLabel.startsWith('AUD-0001 · '), 'ops backup audit label');
  assert(row.auditExportLabel.endsWith(' rows'), 'ops backup audit rows label');
  assertEqual(row.retentionLabel, '6 of 6 set', 'ops backup retention label');
  assertEqual(row.purgeLabel, 'Allowed', 'ops backup purge label');
  assertEqual(row.state, 'verified', 'ops backup row state');
  assertEqual(row.stateLabel, 'Verified', 'ops backup row state label');
  assertEqual(row.checks.length, 2, 'ops backup identity checks');
  assertEqual(row.checks[0].label, BAGS_CHECK, 'ops backup bags check');
  assertEqual(row.checks[0].holds, true, 'ops backup bags check holds');
  assertEqual(row.checks[1].label, MONEY_CHECK, 'ops backup money check');
  assertEqual(row.checks[1].holds, true, 'ops backup money check holds');
  console.log('PASS platform ops backup shows verified tenant and both identity checks');

  await stopWorker();
  base = await startWorker('backup-admin-b');
  platform = await platformSignIn(base);
  const freshClose = await call(base, tenantRoute('/close/day-close/2026-12-01'));
  assertState(freshClose, 404, 'Fixture · not loaded', 'fresh object has no fixture day');

  const blankImport = await call(base, `/api/v1/ops/backup/${SHOP_CODE}/import`, {
    method: 'POST',
    session: platform,
    csrf: platform.csrf,
    body: blankExport.body,
  });
  assertState(blankImport, 409, 'Retention · not configured', 'blank retention import');
  const tampered = { ...packageBody, checksum: '0'.repeat(64) };
  const tamperedImport = await call(base, `/api/v1/ops/backup/${SHOP_CODE}/import`, {
    method: 'POST',
    session: platform,
    csrf: platform.csrf,
    body: tampered,
  });
  assertState(tamperedImport, 422, 'Backup · checksum mismatch', 'tampered import');
  const other = await call(base, '/api/v1/ops/backup/tema-restore/import', {
    method: 'POST',
    session: platform,
    csrf: platform.csrf,
    body: packageBody,
  });
  assertState(other, 409, 'Backup · tenant mismatch', 'wrong tenant import');

  const imported = await call(base, `/api/v1/ops/backup/${SHOP_CODE}/import`, {
    method: 'POST',
    session: platform,
    csrf: platform.csrf,
    body: packageBody,
  });
  assertEqual(imported.status, 201, `import status (${imported.text})`);
  assertEqual(imported.body.tenant, SHOP_CODE, 'import tenant');
  assertEqual(imported.body.sourceTenant, SHOP_CODE, 'import source tenant');
  assertEqual(imported.body.format, 2, 'import format');
  assertEqual(imported.body.tables, 96, 'import tables');
  assert(imported.body.rows > 0, 'import rows');
  assertEqual(imported.body.verified, true, 'import verified');
  assertEqual(imported.body.checks.length, 2, 'import identity checks');
  assertEqual(imported.body.checks[0].label, BAGS_CHECK, 'import bags check');
  assertEqual(imported.body.checks[0].holds, true, 'import bags check holds');
  assertEqual(imported.body.checks[1].label, MONEY_CHECK, 'import money check');
  assertEqual(imported.body.checks[1].holds, true, 'import money check holds');

  const restoredDay = await call(base, tenantRoute('/close/day-close/2026-12-01'));
  assertEqual(restoredDay.status, 200, 'restored day close status');
  assertEqual(restoredDay.body.producedBags, 1000, 'restored produced bags');
  assertEqual(restoredDay.body.bags.balanced, true, 'restored bags identity');
  assertEqual(restoredDay.body.bags.differenceMinorOrQty, 0, 'restored bags difference');
  assertEqual(restoredDay.body.money.balanced, true, 'restored money identity');
  assertEqual(restoredDay.body.money.differenceMinorOrQty, 0, 'restored money difference');
  assertEqual(restoredDay.body.money.leftMinorOrQty, 624000, 'restored value loaded');
  assertEqual(restoredDay.body.positions.inStockMinor, 424340, 'restored in stock');
  assertEqual(restoredDay.body.positions.inCashMinor, 537500, 'restored in cash');
  assertEqual(restoredDay.body.positions.inDebtMinor, 24000, 'restored in debt');
  assertEqual(restoredDay.body.debtorsRowsTotalMinor, 24000, 'restored debtors');
  const restoredName = await call(base, tenantRoute('/meta/name'));
  assertEqual(restoredName.body.value, 'Ashaiman Pure Water', 'restored shop name');
  const health = await call(base, tenantRoute('/health'));
  assertEqual(health.status, 200, 'fresh object health status');
  assertEqual(health.body.schema.applied, 29, 'fresh object schema applied');
  assertEqual(health.body.schema.pending, 0, 'fresh object schema pending');
  assertEqual(health.body.storage.tables, 97, 'fresh object tables');
  assertEqual(health.body.backup.restoreOk, true, 'fresh object restore ok');
  console.log(`PASS restore into fresh object preserves both identities · schema ${health.body.schema.applied}/0 · ${health.body.storage.tables} tables · SQLite ${Math.round(health.body.storage.sqliteBytes / 1024)} KB`);

  const overviewAfter = await call(base, '/api/v1/ops/backup', { session: platform });
  assertEqual(overviewAfter.status, 200, 'ops backup after import status');
  assertEqual(overviewAfter.body.tenantCount, 1, 'ops backup after import tenant count');
  assertEqual(overviewAfter.body.verifiedCount, 1, 'ops backup after import verified');
  assertEqual(overviewAfter.body.rows[0].tenant, `tenant:${SHOP_CODE}`, 'ops backup after import row');
  assertEqual(overviewAfter.body.rows[0].stateLabel, 'Verified', 'ops backup after import state');
  assertEqual(overviewAfter.body.rows[0].retentionLabel, '6 of 6 set', 'ops backup after import retention');
  assertEqual(overviewAfter.body.rows[0].checks[0].holds, true, 'ops backup after import bags check');
  assertEqual(overviewAfter.body.rows[0].checks[1].holds, true, 'ops backup after import money check');
  console.log('PASS platform ops backup reports the restored tenant verified');

  const repeat = await call(base, `/api/v1/ops/backup/${SHOP_CODE}/import`, {
    method: 'POST',
    session: platform,
    csrf: platform.csrf,
    body: packageBody,
  });
  assertState(repeat, 409, 'Backup · target not empty', 'repeat import');
  console.log('PASS import refusals for repeat, mismatch, checksum and blank retention');

  console.log('BACKUP ADMIN SMOKE PASS — export/import fresh object, identities, retention gate, audit export');
  return 0;
}

let exitCode = 0;
try {
  exitCode = await main();
} catch (error) {
  console.error(String(error?.stack ?? error));
  if (logs.length > 0) {
    console.error('--- wrangler logs ---');
    console.error(logs.join('').slice(-4000));
  }
} finally {
  await stopWorker();
}
process.exit(exitCode);
