#!/usr/bin/env node
// R-27 runtime smoke: staff register, advance, payroll run posting net pay,
// deductions and employer cost, duplicate refusal, trial balance and P&L tie.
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
const SHOP = 'payroll-shop';
const LOGIN = 'owner@payroll.gh';
const PASSWORD = 'Str0ng!Pass2026';
const COOKIE = '__Host-chiga_session';
const ACCOUNTANT_LOGIN = 'accountant@payroll.gh';
const ACCOUNTANT_PASSWORD = 'Accountant-pass-1';

const assert = (condition, message) => {
  if (!condition) throw new Error(message);
};
const assertEqual = (actual, expected, label) => {
  if (actual !== expected) {
    throw new Error(`${label}: expected ${JSON.stringify(expected)}, got ${JSON.stringify(actual)}`);
  }
};
const freePort = () => new Promise((resolve, reject) => {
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
const tenant = (suffix = '') => `/api/v1/tenants/${SHOP}${suffix}`;
const sleep = (ms) => new Promise((resolve) => setTimeout(resolve, ms));

async function call(base, route, { method = 'GET', session = null, csrf = null, body } = {}) {
  const headers = {};
  if (session) headers.cookie = session.cookie;
  if (csrf) headers['x-csrf-token'] = csrf;
  let payload;
  if (body !== undefined) {
    headers['content-type'] = 'application/json';
    payload = JSON.stringify(body);
  }
  const response = await fetch(base + route, { method, headers, body: payload });
  const text = await response.text();
  let parsed = null;
  if (text) {
    try { parsed = JSON.parse(text); } catch { parsed = text; }
  }
  const raw = typeof response.headers.getSetCookie === 'function'
    ? response.headers.getSetCookie()
    : [response.headers.get('set-cookie')];
  return { status: response.status, body: parsed, cookies: raw.filter(Boolean) };
}

let child = null;
let persistDir = null;
const logs = [];
async function stopWorker() {
  if (child) {
    const proc = child;
    child = null;
    stopWranglerTree(proc, 'SIGTERM');
    await sleep(500);
    stopWranglerTree(proc, 'SIGKILL');
  }
  if (persistDir) {
    await rm(persistDir, { recursive: true, force: true }).catch(() => {});
  }
}

async function main() {
  const port = await freePort();
  persistDir = await mkdtemp(path.join(tmpdir(), 'chiga-payroll-smoke-'));
  const base = `http://127.0.0.1:${port}`;
  child = spawn('npx', [
    '--yes', 'wrangler', 'dev',
    '--config', 'wrangler.jsonc',
    '--ip', '127.0.0.1',
    '--port', String(port),
    '--log-level', 'error',
    '--show-interactive-dev-session=false',
    '--var', 'PLATFORM_OPERATOR_LOGIN:platform@chiga.local',
    '--var', 'PLATFORM_OPERATOR_PASSWORD:platform-local-2026',
    '--var', 'PLATFORM_OPERATOR_NAME:Platform Operator',
    '--persist-to', persistDir,
  ], {
    cwd: WORKER_DIR,
    env: { ...process.env, WRANGLER_SEND_METRICS: 'false', WRANGLER_HIDE_BANNER: 'true' },
    stdio: ['ignore', 'pipe', 'pipe'],
  });
  child.stdout.on('data', (chunk) => logs.push(chunk.toString()));
  child.stderr.on('data', (chunk) => logs.push(chunk.toString()));
  const deadline = Date.now() + 240000;
  let ready = false;
  while (Date.now() < deadline) {
    if (child.exitCode !== null) {
      throw new Error(`wrangler dev exited early (${child.exitCode})\n${logs.join('').slice(-2000)}`);
    }
    try {
      const response = await fetch(base + '/health');
      if (response.ok) { ready = true; break; }
    } catch { /* worker starting */ }
    await sleep(500);
  }
  if (!ready) throw new Error(`worker did not become ready\n${logs.join('').slice(-2000)}`);
  console.log(`fresh workerd ready on ${base}`);

  const onboarded = await call(base, '/api/v1/public/onboarding', {
    method: 'POST',
    body: await signupBody(base, call, {
      shopName: 'Payroll Pure Water', shopCode: SHOP, manifestName: 'Payroll',
      paymentInstruction: 'Pay MoMo', ownerFirstName: 'Ama', ownerLastName: 'Mensah',
      ownerLogin: LOGIN, ownerPassword: PASSWORD, unitsPerBag: 30, sachetVolumeMl: 500,
      shelfLifeDays: 90, productSku: 'SACHET-BAG', productName: 'Sachet water · bag',
      bagPriceMinor: 1200, currency: 'GHS', cashAccountName: 'Cash box',
      momoWalletName: 'MTN MoMo', momoMsisdn: '0244000001', momoFloatTargetMinor: 0,
    }),
  });
  assertEqual(onboarded.status, 201, 'onboarding status');
  const signedIn = await call(base, tenant('/access/sessions'), {
    method: 'POST', body: { login: LOGIN, password: PASSWORD },
  });
  assertEqual(signedIn.status, 200, 'owner sign-in');
  const raw = signedIn.cookies.find((cookie) => cookie.startsWith(`${COOKIE}=`));
  assert(raw, 'missing session cookie');
  const session = { cookie: raw.split(';')[0] };
  const csrf = signedIn.body.csrfToken;

  const accountantUser = await call(base, tenant('/access/users'), {
    method: 'POST', session, csrf,
    body: { name: 'Comfort Boateng', login: ACCOUNTANT_LOGIN, password: ACCOUNTANT_PASSWORD },
  });
  assertEqual(accountantUser.status, 201, 'accountant user status');
  const accountantRole = await call(
    base, tenant(`/access/roles/accountant/members/${accountantUser.body.id}`),
    { method: 'PUT', session, csrf },
  );
  assertEqual(accountantRole.status, 200, 'accountant role status');
  const accountantSignIn = await call(base, tenant('/access/sessions'), {
    method: 'POST', body: { login: ACCOUNTANT_LOGIN, password: ACCOUNTANT_PASSWORD },
  });
  assertEqual(accountantSignIn.status, 200, 'accountant sign-in');
  assert(accountantSignIn.body.permissions.includes('Reporting.TrialBalance.Read'),
    'accountant trial balance read');
  const accountantRaw = accountantSignIn.cookies.find((cookie) => cookie.startsWith(`${COOKIE}=`));
  assert(accountantRaw, 'missing accountant session cookie');
  const accountant = { cookie: accountantRaw.split(';')[0] };

  const accounts = await call(base, tenant('/money/accounts'), { session });
  assertEqual(accounts.status, 200, 'accounts status');
  const cash = accounts.body.accounts.find((item) => item.kind === 'cash');
  assert(cash, 'cash account missing');
  const opening = await call(base, tenant('/opening/cash'), {
    method: 'POST', session, csrf,
    body: {
      businessDate: '2026-12-01', accountCode: cash.code, amountMinor: 500000,
      currency: 'GHS', evidence: 'opening count 30 November',
    },
  });
  assertEqual(opening.status, 200, 'opening cash status');
  const daily = await call(base, tenant('/payroll/employees'), {
    method: 'POST', session, csrf,
    body: { code: 'E-DAILY', name: 'Ama Packer', payBasis: 'daily', rateMinor: 4000 },
  });
  assertEqual(daily.status, 200, 'daily employee status');
  const monthly = await call(base, tenant('/payroll/employees'), {
    method: 'POST', session, csrf,
    body: { code: 'E-MONTH', name: 'Yaw Supervisor', payBasis: 'monthly', rateMinor: 80000 },
  });
  assertEqual(monthly.status, 200, 'monthly employee status');
  const advance = await call(base, tenant('/payroll/advances'), {
    method: 'POST', session, csrf,
    body: {
      employeeCode: 'E-DAILY', businessDate: '2026-12-15', amountMinor: 10000,
      payAccountCode: cash.code, evidence: 'signed advance slip',
    },
  });
  assertEqual(advance.status, 200, 'advance status');
  assertEqual(advance.body.advanceNo, 'ADV-0001', 'advance number');

  const runBody = {
    runNo: 'PAY-2026-12', periodKey: '2026-12', businessDate: '2026-12-31',
    payAccountCode: cash.code, note: 'December payroll',
    lines: [
      {
        employeeCode: 'E-DAILY', daysWorked: 5, advanceRepaymentMinor: 5000,
        deductions: [
          { code: 'PAYE', label: 'PAYE', amountMinor: 2000 },
          { code: 'SSNIT-EE', label: 'SSNIT employee', amountMinor: 1000 },
        ],
        employerContributions: [
          { code: 'SSNIT-ER', label: 'SSNIT employer', amountMinor: 2500 },
        ],
      },
      {
        employeeCode: 'E-MONTH',
        deductions: [{ code: 'PAYE', label: 'PAYE', amountMinor: 10000 }],
        employerContributions: [
          { code: 'SSNIT-ER', label: 'SSNIT employer', amountMinor: 5000 },
        ],
      },
    ],
  };
  const posted = await call(base, tenant('/payroll/runs'), {
    method: 'POST', session, csrf, body: runBody,
  });
  assertEqual(posted.status, 200, 'payroll run status');
  assertEqual(posted.body.grossMinor, 100000, 'payroll gross');
  assertEqual(posted.body.deductionMinor, 13000, 'payroll deductions');
  assertEqual(posted.body.advanceRepaymentMinor, 5000, 'payroll advance');
  assertEqual(posted.body.netMinor, 82000, 'payroll net');
  assertEqual(posted.body.employerCostMinor, 7500, 'payroll employer cost');
  assertEqual(posted.body.taxWithheldMinor, 12000, 'payroll tax withheld');
  const duplicate = await call(base, tenant('/payroll/runs'), {
    method: 'POST', session, csrf, body: runBody,
  });
  assertEqual(duplicate.status, 409, 'duplicate payroll status');
  assertEqual(duplicate.body.error, 'Payroll · already posted', 'duplicate payroll state');
  const list = await call(base, tenant('/payroll/runs'), { session });
  assertEqual(list.body.count, 1, 'payroll run count');
  assertEqual(list.body.items[0].netMinor, 82000, 'listed net pay');
  const run = await call(base, tenant('/payroll/runs/PAY-2026-12'), { session });
  assertEqual(run.status, 200, 'payroll run read');
  const employees = await call(base, tenant('/payroll/employees'), { session });
  assertEqual(employees.body.items.find((item) => item.code === 'E-DAILY').advanceBalanceMinor,
    5000, 'advance balance after payroll');
  const trial = await call(base, tenant('/trial-balance?date=2026-12-31'), { session: accountant });
  assertEqual(trial.status, 200, 'trial balance status');
  assertEqual(trial.body.differenceMinor, 0, 'trial balance difference');
  assertEqual(trial.body.rows.find((row) => row.code === '5300' || row.code === '5320')?.closingMinor,
    100000, 'salaries in trial balance');
  const statements = await call(base, tenant('/statements?date=2026-12-31'), { session: accountant });
  assertEqual(statements.status, 200, 'statements status');
  assertEqual(statements.body.netMinor, -107500, 'statements net');
  assertEqual(statements.body.balanceSheetBalanced, true, 'balance sheet balanced');
  assertEqual(statements.body.cashFlowBalanced, true, 'cash flow balanced');
  assertEqual(statements.body.cashClosingMinor, 408000, 'cash closing');
  console.log('PASS payroll employee, advance and run posting');
  console.log('PASS duplicate payroll refused and single cash movement kept');
  console.log('PASS payroll feeds trial balance, net profit and cash flow');
  console.log('PAYROLL SMOKE PASS');
  return 0;
}

let exitCode = 0;
try {
  exitCode = await main();
} catch (error) {
  console.error(`PAYROLL SMOKE FAIL — ${error?.message ?? error}`);
  if (logs.length > 0) console.error(logs.join('').slice(-2000));
  exitCode = 1;
} finally {
  await stopWorker();
}
process.exit(exitCode);
