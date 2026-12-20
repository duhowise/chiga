import { readFileSync } from 'node:fs';
import { createRequire } from 'node:module';
import path from 'node:path';
import { fileURLToPath } from 'node:url';

import { expect, request as playwrightRequest, test } from '@playwright/test';

const require = createRequire(import.meta.url);
const AXE = readFileSync(require.resolve('axe-core/axe.min.js'), 'utf8');
const ROOT = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '../../..');
const FIXTURE_PATH = path.join(ROOT, 'docs', 'product', 'fixtures', 'ashaiman-tuesday.json');
const BASE_URL = process.env.E2E_BASE_URL ?? 'http://127.0.0.1:8799';
const TENANT = 'ashaiman';
const TENANT_BASE = `/api/v1/tenants/${TENANT}`;
const PASSWORD = 'NsuoSika2026!';
const DEMO_USERS = [
    { name: 'Comfort Boateng', login: 'accountant@nsuosika.local', role: 'accountant' },
    { name: 'Yaw Mensah', login: 'supervisor@nsuosika.local', role: 'supervisor' },
    { name: 'Auntie Akos', login: 'qa@nsuosika.local', role: 'qa' },
];

async function seedAccess() {
    const api = await playwrightRequest.newContext({ baseURL: BASE_URL });
    try {
        const fixture = readFileSync(FIXTURE_PATH, 'utf8');
        const loaded = await api.post(`${TENANT_BASE}/fixture/load`, {
            headers: { accept: 'application/json', 'content-type': 'application/json' },
            data: fixture,
        });
        expect(loaded.ok()).toBe(true);
        const loadedBody = await loaded.json();
        await api.put(`${TENANT_BASE}/meta/business_date`, {
            headers: { 'content-type': 'text/plain' },
            data: loadedBody.businessDate,
        });

        const bootstrap = await api.post(`${TENANT_BASE}/access/bootstrap`, {
            data: { name: 'Auntie Akos', login: 'owner@nsuosika.local', password: PASSWORD },
        });
        expect([201, 409]).toContain(bootstrap.status());

        const signedIn = await api.post(`${TENANT_BASE}/access/sessions`, {
            data: { login: 'owner@nsuosika.local', password: PASSWORD },
        });
        expect(signedIn.ok()).toBe(true);
        const session = await signedIn.json();

        const usersResponse = await api.get(`${TENANT_BASE}/access/users`);
        const usersBody = await usersResponse.json();
        for (const demo of DEMO_USERS) {
            let existing = usersBody.users.find((row) => row.login === demo.login);
            if (!existing) {
                const created = await api.post(`${TENANT_BASE}/access/users`, {
                    headers: { 'x-csrf-token': session.csrfToken },
                    data: { name: demo.name, login: demo.login, password: PASSWORD },
                });
                expect([201, 409]).toContain(created.status());
                const nextUsers = await api.get(`${TENANT_BASE}/access/users`);
                const nextBody = await nextUsers.json();
                existing = nextBody.users.find((row) => row.login === demo.login);
            }
            expect(existing).toBeTruthy();
            const assigned = await api.put(
                `${TENANT_BASE}/access/roles/${demo.role}/members/${existing.id}`,
                { headers: { 'x-csrf-token': session.csrfToken } },
            );
            expect([200, 409]).toContain(assigned.status());
        }
    } finally {
        await api.dispose();
    }
}

async function signIn(page, login, password = PASSWORD) {
    await page.goto('/login', { waitUntil: 'domcontentloaded' });
    await expect(page.locator('.access-card')).toBeVisible();
    await page.locator('input[name="login"]').fill(login);
    await page.locator('input[name="password"]').fill(password);
    await page.getByRole('button', { name: 'Sign in' }).click();
}

async function axe(page, label) {
    await page.evaluate(AXE);
    const result = await page.evaluate(async () => window.axe.run(document, {
        runOnly: {
            type: 'tag',
            values: ['wcag2a', 'wcag2aa', 'wcag21a', 'wcag21aa', 'best-practice'],
        },
    }));
    const violations = result.violations.map((item) => ({
        id: item.id,
        impact: item.impact,
        targets: item.nodes.map((node) => node.target.join(' ')),
    }));
    expect(violations, `${label}: blocking axe findings`).toEqual([]);
}

test.beforeAll(async () => {
    await seedAccess();
});

test('Access, setup and signed-in screens pass axe with zero findings', async ({ page }) => {
    await page.goto('/login', { waitUntil: 'domcontentloaded' });
    await expect(page.locator('.access-card')).toBeVisible();
    await axe(page, 'Access · sign in');

    await page.getByRole('button', { name: 'New shop · Set up' }).click();
    await expect(page.locator('.access-title')).toHaveText('Shop');
    await axe(page, 'Setup · shop');
    await page.getByRole('button', { name: 'Access' }).click();
    await expect(page.locator('.access-title')).toHaveText('Access');

    await signIn(page, 'owner@nsuosika.local');
    await expect(page.locator('.app-shell')).toBeVisible();
    await axe(page, 'Overview');
    for (const screen of ['Debtors', 'Cash book', 'Day close', 'Reports', 'Settlement', 'Rider variance', 'Statements', 'Payroll']) {
        await page.locator('.rail-item', { hasText: new RegExp(`^${screen}$`) }).click();
        await expect(page.locator('.panel-title').first()).toBeVisible();
        await axe(page, screen);
    }
    await page.locator('.setup-disclosure').click();
    for (const screen of ['Product lines', 'Roles', 'Opening balances']) {
        await page.locator('.rail-item', { hasText: new RegExp(`^${screen}$`) }).click();
        await expect(page.locator('.panel-title').first()).toBeVisible();
        await axe(page, screen);
    }
});

test('Access frame signs in, renders the owner money view and signs out', async ({ page }) => {
    const pageErrors = [];
    page.on('pageerror', (error) => pageErrors.push(error.message));

    await page.goto('/login', { waitUntil: 'domcontentloaded' });
    await expect(page.locator('.access-title')).toHaveText('Access');
    await expect(page.locator('.header-subtitle')).toContainText('factory operations');
    await expect(page.locator('.access-status')).toHaveText('Session · signed out');
    await expect(page.locator('.access-card-shop')).toHaveText('Ashaiman Pure Water');
    await expect(page.getByRole('button', { name: 'New shop · Set up' })).toBeVisible();

    await page.locator('input[name="login"]').fill('owner@nsuosika.local');
    await page.locator('input[name="password"]').fill('wrong-password');
    await page.getByRole('button', { name: 'Sign in' }).click();
    await expect(page.locator('.access-error')).toBeVisible();
    await expect(page.locator('.app-shell')).toHaveCount(0);

    await page.locator('input[name="password"]').fill(PASSWORD);
    await page.getByRole('button', { name: 'Sign in' }).click();
    await expect(page.locator('.app-shell')).toBeVisible();
    await expect(page.locator('.role-badge')).toContainText('Owner');
    await expect(page.locator('.role-badge')).toContainText('Auntie Akos');
    await expect(page.locator('.header-title')).toHaveText('Overview');
    await expect(page.locator('.header-subtitle')).toHaveText('Ashaiman Pure Water · 1 Dec 2026');

    const statValues = await page.locator('.stat-card').allTextContents();
    expect(statValues.join('\n')).toContain('In stock');
    expect(statValues.join('\n')).toContain('GH¢4,243.40');
    expect(statValues.join('\n')).toContain('In cash');
    expect(statValues.join('\n')).toContain('GH¢5,375.00');
    expect(statValues.join('\n')).toContain('In debt');
    expect(statValues.join('\n')).toContain('GH¢240.00');
    await expect(page.locator('.panel-title', { hasText: 'Production' })).toBeVisible();
    await expect(page.locator('.panel-title', { hasText: 'Money in today' })).toBeVisible();
    await expect(page.locator('.panel-title', { hasText: 'Blockers' })).toBeVisible();
    const blockers = page.locator('.panel', { hasText: 'Blockers' });
    await expect(blockers).toContainText('Trips settled');
    await expect(blockers).toContainText('2 of 2');

    await page.locator('.rail-signout').click();
    await expect(page.locator('.access-card')).toBeVisible();
    await expect(page.locator('.access-status')).toHaveText('Session · signed out');
    expect(new URL(page.url()).pathname).toBe('/login');
    const sessionStatus = await page.evaluate(async () => {
        const response = await fetch('/api/v1/tenants/ashaiman/access/session', {
            credentials: 'include',
            headers: { accept: 'application/json' },
        });
        return response.status;
    });
    expect(sessionStatus).toBe(401);
    expect(pageErrors).toEqual([]);
});

test('Owner rail opens API-backed ledger screens', async ({ page }) => {
    const pageErrors = [];
    page.on('pageerror', (error) => pageErrors.push(error.message));
    await signIn(page, 'owner@nsuosika.local');
    await expect(page.locator('.app-shell')).toBeVisible();

    await page.locator('.rail-item', { hasText: /^Debtors$/ }).click();
    await expect(page.locator('.panel-title', { hasText: 'Debtors' })).toBeVisible();
    await expect(page.locator('.data-table')).toContainText('Maame Serwaa Provisions');
    await expect(page.locator('.data-table')).toContainText('Golden Spoon Chop Bar');
    await expect(page.locator('.stat-card')).toContainText('GH¢ 240.00 owed by 2 customers');
    await page.locator('.data-table').getByRole('button', { name: 'Statement' }).first().click();
    await expect(page.locator('.statement-host .panel-title').first()).toContainText('Statement · Maame Serwaa Provisions');
    await expect(page.locator('.statement-host')).toContainText('INV-0891');

    await page.locator('.rail-item', { hasText: /^Cash book$/ }).click();
    await expect(page.locator('.panel-title', { hasText: 'Cash book' })).toBeVisible();
    await expect(page.locator('.data-table').first()).toContainText('Cash box');
    await expect(page.locator('.data-table').first()).toContainText('MTN MoMo');
    await expect(page.locator('.checks', { hasText: 'Check · Cash box' })).toContainText('Check · Cash box');

    await page.locator('.rail-item', { hasText: /^Day close$/ }).click();
    await expect(page.locator('.panel-title', { hasText: 'Bags · this day' })).toBeVisible();
    await expect(page.locator('.panel-title', { hasText: 'Money · GH¢' })).toBeVisible();
    await expect(page.locator('.identity-total').first()).toContainText('1,000');
    await expect(page.locator('.screen')).toContainText('Sold to customers');
    await expect(page.locator('.screen')).toContainText('Value loaded out');
    await expect(page.getByRole('button', { name: 'Close day' })).toBeVisible();

    await page.locator('.rail-item', { hasText: /^Reports$/ }).click();
    await expect(page.locator('.panel-title', { hasText: 'Customer statement' })).toBeVisible();
    await expect(page.locator('.panel-title', { hasText: 'Day-close pack' })).toBeVisible();
    await expect(page.locator('.panel-title', { hasText: /^Trial balance$/ })).toBeVisible();
    expect(await page.locator('.panel .action-row a', { hasText: 'PDF' }).count()).toBeGreaterThanOrEqual(3);
    expect(await page.locator('.panel .action-row a', { hasText: 'CSV' }).count()).toBeGreaterThanOrEqual(3);

    await page.locator('.rail-item', { hasText: /^Production$/ }).click();
    const productionRuns = page.locator('.panel', { hasText: 'Production runs' }).first().locator('.data-table');
    await expect(productionRuns).toContainText('R-0411');
    await expect(productionRuns).toContainText('B-0412-A');

    await page.locator('.rail-item', { hasText: /^Dispatch$/ }).click();
    await expect(page.locator('.data-table')).toContainText('GT-8832-22');
    await expect(page.locator('.screen')).toContainText('19 of 21');
    await expect(page.locator('.screen')).toContainText('475');

    await page.locator('.rail-item', { hasText: /^Settlement$/ }).click();
    await expect(page.locator('.data-table')).toContainText('T-1201-B');
    await expect(page.locator('.data-table')).toContainText('Kofi Ansah');
    await expect(page.locator('.data-table')).toContainText('−GH¢85.00');

    await page.locator('.setup-disclosure').click();
    await page.locator('.rail-item', { hasText: /^Product lines$/ }).click();
    await expect(page.locator('.panel-title', { hasText: 'Product lines' })).toBeVisible();
    await expect(page.locator('.screen')).toContainText('No product lines');

    await page.locator('.setup-disclosure').click();
    await page.locator('.rail-item', { hasText: /^Roles$/ }).click();
    await expect(page.locator('.panel-title', { hasText: 'Roles' })).toBeVisible();
    const usersTable = page.locator('.data-table', { hasText: 'owner@nsuosika.local' });
    await expect(usersTable).toContainText('owner@nsuosika.local');
    await expect(usersTable).toContainText('accountant@nsuosika.local');

    expect(pageErrors).toEqual([]);
});

test('Accountant signs in to ledger, payables, utilities, close and tax screens', async ({ page }) => {
    const pageErrors = [];
    page.on('pageerror', (error) => pageErrors.push(error.message));
    await signIn(page, 'accountant@nsuosika.local');
    await expect(page.locator('.app-shell')).toBeVisible();
    await expect(page.locator('.role-badge')).toContainText('Accountant');
    await expect(page.locator('.role-badge')).toContainText('Comfort Boateng');
    await expect(page.locator('.header-title')).toHaveText('Cash book');

    for (const [item, expectedPanel] of [
        ['Payables', 'Bills'],
        ['Utilities', 'Bills'],
        ['Period close', 'Blockers'],
        ['Ledger', 'General ledger'],
        ['Trial balance', 'Trial balance'],
        ['Audit trail', 'Audit trail'],
        ['Tax return', 'Return lines'],
        ['Tax register', 'Families'],
    ]) {
        await page.locator('.rail-item', { hasText: new RegExp(`^${item}$`) }).click();
        await expect(page.locator('.panel-title', { hasText: expectedPanel }).first()).toBeVisible();
        await expect(page.locator('.panel-title', { hasText: 'Screen · unavailable' })).toHaveCount(0);
    }

    await page.locator('.rail-item', { hasText: /^Payables$/ }).click();
    await expect(page.locator('.screen')).toContainText('6,906.60');

    await page.locator('.rail-item', { hasText: /^Trial balance$/ }).click();
    await expect(page.locator('.screen')).toContainText('Balanced');
    await expect(page.locator('.data-table').first()).toContainText('Cash on hand');

    await page.locator('.rail-item', { hasText: /^Ledger$/ }).click();
    await page.locator('.data-table').getByRole('button', { name: 'Open' }).first().click();
    await expect(page.locator('.statement-host .panel-title').first()).toContainText('General ledger');

    await page.locator('.rail-signout').click();
    await expect(page.locator('.access-card')).toBeVisible();
    expect(pageErrors).toEqual([]);
});

test('A freshly onboarded shop signs in to empty-day Overview and Settlement without errors', async ({ page }) => {
    const code = `fresh-${Date.now().toString(36)}`;
    const login = `owner@${code}.local`;
    const api = await playwrightRequest.newContext({ baseURL: BASE_URL });
    let tenantId;
    try {
        const response = await api.post('/api/v1/public/onboarding', {
            data: {
                shopName: 'Fresh Water Shop',
                shopCode: code,
                manifestName: 'Fresh Water',
                ownerFirstName: 'Kojo',
                ownerLastName: 'Fresh',
                ownerLogin: login,
                ownerPassword: PASSWORD,
                unitsPerBag: 30,
                sachetVolumeMl: 500,
                shelfLifeDays: 90,
                productSku: 'SACHET-BAG',
                productName: 'Sachet water',
                bagPriceMinor: 1200,
                currency: 'GHS',
                cashAccountName: 'Cash box',
                momoWalletName: null,
                momoMsisdn: null,
                momoFloatTargetMinor: 0,
            },
        });
        expect(response.status()).toBe(201);
        tenantId = (await response.json()).tenantId;
    } finally {
        await api.dispose();
    }

    const pageErrors = [];
    page.on('pageerror', (error) => pageErrors.push(error.message));
    await page.goto(`/login?tenant=${encodeURIComponent(tenantId)}`, { waitUntil: 'domcontentloaded' });
    await expect(page.locator('.access-card-shop')).toHaveText('Fresh Water Shop');
    await page.locator('input[name="login"]').fill(login);
    await page.locator('input[name="password"]').fill(PASSWORD);
    await page.getByRole('button', { name: 'Sign in' }).click();
    await expect(page.locator('.app-shell')).toBeVisible();
    await expect(page.locator('.panel-title', { hasText: 'Screen · unavailable' })).toHaveCount(0);
    const firstStats = await page.locator('.stat-card').allTextContents();
    expect(firstStats.slice(0, 3).join('\n')).toContain('GH¢0.00');
    await expect(page.locator('.screen')).toContainText('synced events only');
    await expect(page.locator('.screen')).toContainText('not ready to close');

    await page.locator('.rail-item', { hasText: /^Settlement$/ }).click();
    await expect(page.locator('.data-table')).toContainText('No trips');
    await page.locator('.rail-item', { hasText: /^Rider variance$/ }).click();
    await expect(page.locator('.panel-title', { hasText: 'Rider variance' })).toBeVisible();
    await expect(page.locator('.panel-title', { hasText: 'Screen · unavailable' })).toHaveCount(0);
    await page.locator('.rail-signout').click();
    await expect(page.locator('.access-card')).toBeVisible();
    expect(pageErrors).toEqual([]);
});
