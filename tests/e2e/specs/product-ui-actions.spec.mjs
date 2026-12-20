import { readFileSync } from 'node:fs';
import path from 'node:path';
import { fileURLToPath } from 'node:url';

import { expect, request as playwrightRequest, test } from '@playwright/test';

const BASE_URL = process.env.E2E_BASE_URL ?? 'http://127.0.0.1:8799';
const PASSWORD = 'NsuoSika2026!';
const ROOT = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '../../..');
const FIXTURE_PATH = path.join(ROOT, 'docs', 'product', 'fixtures', 'ashaiman-tuesday.json');
let sequence = 0;

function unique(prefix) {
    sequence += 1;
    return `${prefix}-${Date.now().toString(36)}-${sequence}`;
}

async function signInApi(tenant, login) {
    const context = await playwrightRequest.newContext({ baseURL: BASE_URL });
    const response = await context.post(`/api/v1/tenants/${tenant}/access/sessions`, {
        data: { login, password: PASSWORD },
    });
    expect(response.ok(), `sign in ${login}`).toBe(true);
    const body = await response.json();
    const request = async (method, path, data) => {
        const result = await context.fetch(`${BASE_URL}${path}`, {
            method,
            headers: { accept: 'application/json', 'x-csrf-token': body.csrfToken },
            data,
        });
        const text = await result.text();
        let parsed = null;
        if (text) {
            try {
                parsed = JSON.parse(text);
            } catch {
                parsed = text;
            }
        }
        return { status: result.status(), body: parsed };
    };
    return { context, csrf: body.csrfToken, request, tenant };
}

async function onboard(prefix) {
    const code = unique(prefix);
    const ownerLogin = `owner@${code}.local`;
    const anonymous = await playwrightRequest.newContext({ baseURL: BASE_URL });
    const response = await anonymous.post('/api/v1/public/onboarding', {
        data: {
            shopName: 'Action Water Shop',
            shopCode: code,
            manifestName: 'Action Water',
            ownerFirstName: 'Kojo',
            ownerLastName: 'Action',
            ownerLogin,
            ownerPassword: PASSWORD,
            unitsPerBag: 30,
            sachetVolumeMl: 500,
            shelfLifeDays: 90,
            productSku: 'SACHET-BAG',
            productName: 'Sachet water',
            bagPriceMinor: 1200,
            currency: 'GHS',
            cashAccountName: 'Cash box',
            momoWalletName: 'MTN MoMo',
            momoMsisdn: '0244000001',
            momoFloatTargetMinor: 50000,
        },
    });
    expect(response.status()).toBe(201);
    const tenant = (await response.json()).tenantId;
    await anonymous.dispose();
    const owner = await signInApi(tenant, ownerLogin);
    return { tenant, ownerLogin, owner };
}

async function addUser(owner, tenant, name, login, role) {
    const created = await owner.request('POST', `/api/v1/tenants/${tenant}/access/users`, {
        name,
        login,
        password: PASSWORD,
    });
    expect(created.status, JSON.stringify(created.body)).toBe(201);
    const assigned = await owner.request(
        'PUT',
        `/api/v1/tenants/${tenant}/access/roles/${role}/members/${created.body.id}`,
    );
    expect(assigned.status).toBe(200);
    return signInApi(tenant, login);
}

// A fresh live day refuses `Day close · no live events`; the sign-off flows
// run on the canonical Ashaiman Tuesday fixture day (local fixture route).
async function loadFixtureDay(owner, tenant) {
    const fixture = JSON.parse(readFileSync(FIXTURE_PATH, 'utf8'));
    const loaded = await owner.context.post(`${BASE_URL}/api/v1/tenants/${tenant}/fixture/load`, {
        headers: { accept: 'application/json', 'content-type': 'application/json' },
        data: fixture,
    });
    expect(loaded.ok(), `fixture load ${tenant}`).toBe(true);
    const body = await loaded.json();
    const dated = await owner.context.fetch(
        `${BASE_URL}/api/v1/tenants/${tenant}/meta/business_date`,
        {
            method: 'PUT',
            headers: { 'content-type': 'text/plain', 'x-csrf-token': owner.csrf },
            data: body.businessDate,
        },
    );
    expect(dated.ok(), `business date ${tenant}`).toBe(true);
    return body.businessDate;
}

async function signInUi(page, tenant, login) {
    await page.goto(`/login?tenant=${encodeURIComponent(tenant)}`, { waitUntil: 'domcontentloaded' });
    await page.locator('input[name="login"]').fill(login);
    await page.locator('input[name="password"]').fill(PASSWORD);
    await page.getByRole('button', { name: 'Sign in' }).click();
    await expect(page.locator('.app-shell')).toBeVisible();
}

async function openRail(page, label, options = {}) {
    if (options.setup) {
        const disclosure = page.locator('.setup-disclosure');
        if (await disclosure.count()) {
            await disclosure.click();
        }
    }
    await page.locator('.rail-item', { hasText: new RegExp(`^${label}$`) }).click();
}

function panelByTitle(scope, title) {
    return scope.locator('.panel')
        .filter({ has: scope.locator('.panel-title', { hasText: title }) })
        .first();
}

function escapeRegExp(text) {
    return text.replace(/[.*+?^${}()|[\]\\]/g, '\\$&');
}

function detailsBySummary(scope, summary) {
    const text = summary instanceof RegExp ? summary : new RegExp(`^${escapeRegExp(summary)}$`);
    return scope.locator('summary', { hasText: text }).first().locator('xpath=..');
}

async function openDetails(scope, summary) {
    const details = detailsBySummary(scope, summary);
    if (!(await details.evaluate((node) => node.hasAttribute('open')))) {
        await details.locator('summary').first().click();
    }
    return details;
}

async function submitAndWait(page, clickTarget, options) {
    const method = options.method ?? 'POST';
    const postResponse = page.waitForResponse((response) => response.request().method() === method
        && response.url().includes(options.post));
    const refreshResponse = page.waitForResponse((response) => response.request().method() === 'GET'
        && response.url().includes(options.get));
    await clickTarget.click();
    const response = await postResponse;
    expect(response.status(), await response.text()).toBeLessThan(300);
    await refreshResponse;
    await page.waitForTimeout(150);
}

async function createQcSpec(qa, tenant, productSku = 'SACHET-BAG') {
    const created = await qa.request('POST', `/api/v1/tenants/${tenant}/production/qc-specs`, {
        productSku,
        code: 'SACHET-01',
        name: 'Sachet 500 ml QC spec',
        tests: [
            {
                code: 'fill_volume',
                name: 'Fill volume',
                method: 'gravimetric · 10 bags',
                limit: '500 ± 10 ml',
                block: 'gate',
            },
            {
                code: 'e_coli',
                name: 'E. coli',
                method: 'membrane · 100 ml',
                limit: '0 per 100 ml',
                block: 'micro',
                incubationHours: 24,
            },
        ],
    });
    expect([201, 409], JSON.stringify(created.body)).toContain(created.status);
}

async function submitRun(supervisor, tenant, options) {
    const businessDate = new Date().toISOString().slice(0, 10);
    const created = await supervisor.request('POST', `/api/v1/tenants/${tenant}/production/runs`, {
        runNo: options.runNo,
        batchCode: options.batchCode,
        businessDate,
        machine: 'M-01',
        shift: 'A',
        operator: 'Yaw Mensah',
        productSku: 'SACHET-BAG',
        waterSource: 'borehole',
        bagsProduced: options.bagsProduced ?? 100,
        bagsRejected: options.bagsRejected ?? 4,
        rejects: [{ code: 'seal_leak', bags: options.bagsRejected ?? 4 }],
    });
    expect(created.status, JSON.stringify(created.body)).toBe(201);
    const issue = await supervisor.request('POST', `/api/v1/tenants/${tenant}/production/runs/${options.runNo}/issues`, {
        docNo: options.docNo ?? `MI-${options.runNo}`,
        fromLocation: 'depot',
        toLocation: 'production:M-01',
        businessDate,
        issuedBy: 'Yaw Mensah',
        lines: [{
            material: 'Film',
            lot: 'FL-2026-119',
            unit: 'kg',
            issuedQuantity: options.filmKg ?? 4,
            consumedQuantity: options.filmKg ?? 4,
            returnedQuantity: 0,
            unitCostMinor: 7200,
        }],
    });
    expect(issue.status, JSON.stringify(issue.body)).toBe(201);
    for (const stage of ['treated', 'filled', 'sealed', 'packed', 'submit']) {
        const moved = await supervisor.request(
            'POST',
            `/api/v1/tenants/${tenant}/production/runs/${options.runNo}/${stage}`,
        );
        expect(moved.status, `${stage} ${JSON.stringify(moved.body)}`).toBe(200);
    }
}

async function releaseBatch(supervisor, qa, tenant, options) {
    await submitRun(supervisor, tenant, options);
    await createQcSpec(qa, tenant);
    const released = await qa.request('POST', `/api/v1/tenants/${tenant}/production/runs/${options.runNo}/release`, {
        sampleRef: `LAB-${options.runNo}`,
        sampleTakenAt: new Date().toISOString(),
        qcSpecCode: 'SACHET-01',
        checks: [
            { code: 'fill_volume', block: 'gate', outcome: 'pass', result: '500 ml' },
            { code: 'e_coli', block: 'micro', outcome: 'pending' },
        ],
    });
    expect(released.status, JSON.stringify(released.body)).toBe(201);
}

test('Production run forms record, issue, cost and advance to QA hold', async ({ page }) => {
    const { tenant, owner } = await onboard('prod');
    const supervisor = await addUser(owner, tenant, 'Yaw Mensah', `supervisor@${tenant}.local`, 'supervisor');
    const pageErrors = [];
    page.on('pageerror', (error) => pageErrors.push(error.message));

    await signInUi(page, tenant, `supervisor@${tenant}.local`);
    await openRail(page, 'Production');
    await expect(page.locator('.panel-title', { hasText: 'Production runs' })).toBeVisible();

    const createForm = await openDetails(page, 'Record a production run');
    await createForm.getByLabel('Run number', { exact: true }).fill('R-9101');
    await createForm.getByLabel('Batch code', { exact: true }).fill('B-9101');
    await createForm.getByLabel('Machine', { exact: true }).fill('M-01');
    await createForm.getByLabel('Shift', { exact: true }).fill('A');
    await createForm.getByLabel('Operator', { exact: true }).fill('Yaw Mensah');
    await createForm.getByLabel('Product', { exact: true }).fill('SACHET-BAG');
    await createForm.getByLabel('Bags produced', { exact: true }).fill('100');
    await createForm.getByLabel('Rejected', { exact: true }).fill('4');
    await createForm.getByLabel('Reject reason', { exact: true }).selectOption('seal_leak');
    await createForm.getByRole('button', { name: 'Create the run' }).click();

    const runsPanel = panelByTitle(page, 'Production runs');
    const row = runsPanel.locator('tr', { hasText: 'R-9101' });
    await expect(row).toBeVisible();
    await expect(row).toContainText('Planned');

    const jump = await supervisor.request('POST', `/api/v1/tenants/${tenant}/production/runs/R-9101/sealed`);
    expect(jump.status).toBe(422);
    expect(jump.body.error).toBe('Run · stage transition invalid');

    await row.getByRole('button', { name: 'Open' }).click();
    const host = page.locator('.statement-host');
    await expect(host.locator('.panel-title', { hasText: 'Production run · R-9101' })).toBeVisible();

    const issueForm = await openDetails(host, 'Issue material');
    await issueForm.getByLabel('Document', { exact: true }).fill('MI-9101-1');
    await issueForm.getByLabel('Material', { exact: true }).fill('Film');
    await issueForm.getByLabel('Lot', { exact: true }).fill('FL-2026-119');
    await issueForm.getByLabel('Issued', { exact: true }).fill('4');
    await issueForm.getByLabel('Consumed', { exact: true }).fill('4');
    await issueForm.getByLabel('Unit', { exact: true }).fill('kg');
    await issueForm.getByLabel('Unit cost · GH¢', { exact: true }).fill('72');
    await issueForm.getByRole('button', { name: 'Issue material', exact: true }).click();
    await expect(host).toContainText('40.0');
    await expect(host).toContainText('GH¢3.00');

    await host.getByRole('button', { name: 'Cost from issues' }).click();
    await expect(host).toContainText('Run cost lines');
    await expect(host).toContainText('1 line');

    await host.getByRole('button', { name: 'Mark treated' }).click();
    await expect(host.locator('.stat-card', { hasText: 'Status' })).toContainText('Treated');

    const costForm = await openDetails(host, 'Add run cost line');
    await costForm.getByLabel('Cost kind', { exact: true }).selectOption('other');
    await costForm.getByLabel('Quantity', { exact: true }).fill('2');
    await costForm.getByLabel('Unit', { exact: true }).fill('lot');
    await costForm.getByLabel('Rate · GH¢', { exact: true }).fill('12.50');
    await costForm.getByRole('button', { name: 'Add the cost line' }).click();
    await expect(host).toContainText('GH¢313.00');
    await expect(host).toContainText('3.26');

    for (const [buttonLabel, status] of [
        ['Mark filled', 'Filled'],
        ['Mark sealed', 'Sealed'],
        ['Mark packed', 'Packed'],
        ['Submit for QA', 'QA hold'],
    ]) {
        await host.getByRole('button', { name: buttonLabel }).click();
        await expect(host.locator('.stat-card', { hasText: 'Status' })).toContainText(status);
    }
    await expect(host.getByRole('button', { name: 'Submit for QA' })).toHaveCount(0);
    await expect(host.locator('details', { hasText: 'Issue material' })).toHaveCount(0);

    const stored = await supervisor.request('GET', `/api/v1/tenants/${tenant}/production/runs/R-9101`);
    expect(stored.status).toBe(200);
    expect(stored.body.status).toBe('qa_hold');
    expect(stored.body.costLines.length).toBe(2);
    expect(stored.body.totalCostMinor).toBe(31300);
    expect(pageErrors).toEqual([]);
});

test('QA release checklist schedules a release, holds a second run and corrects the QC spec', async ({ page }) => {
    const { tenant, owner } = await onboard('qa');
    const supervisor = await addUser(owner, tenant, 'Yaw Mensah', `supervisor@${tenant}.local`, 'supervisor');
    const qa = await addUser(owner, tenant, 'Auntie Akos', `qa@${tenant}.local`, 'qa');
    await submitRun(supervisor, tenant, { runNo: 'R-9201', batchCode: 'B-9201', docNo: 'MI-9201-1' });
    await submitRun(supervisor, tenant, { runNo: 'R-9202', batchCode: 'B-9202', docNo: 'MI-9202-1' });
    const pageErrors = [];
    page.on('pageerror', (error) => pageErrors.push(error.message));

    await signInUi(page, tenant, `qa@${tenant}.local`);
    await openRail(page, 'Release queue');
    await expect(page.locator('.panel-title', { hasText: 'QC specs' })).toBeVisible();

    const specForm = await openDetails(page, 'Record a QC spec');
    await specForm.getByLabel('Product', { exact: true }).fill('SACHET-BAG');
    await specForm.getByLabel('Spec code', { exact: true }).fill('SACHET-01');
    await specForm.getByLabel('Spec name', { exact: true }).fill('Sachet 500 ml QC spec');
    const firstTest = specForm.locator('.inline-row').first();
    await firstTest.getByLabel('Code', { exact: true }).fill('fill_volume');
    await firstTest.getByLabel('Test', { exact: true }).fill('Fill volume');
    await firstTest.getByLabel('Method', { exact: true }).fill('gravimetric · 10 bags');
    await firstTest.getByLabel('Limit', { exact: true }).fill('500 ± 10 ml');
    await firstTest.getByLabel('Block', { exact: true }).selectOption('gate');
    await specForm.getByRole('button', { name: 'Add test' }).click();
    const secondTest = specForm.locator('.inline-row').nth(1);
    await secondTest.getByLabel('Code', { exact: true }).fill('e_coli');
    await secondTest.getByLabel('Test', { exact: true }).fill('E. coli');
    await secondTest.getByLabel('Method', { exact: true }).fill('membrane · 100 ml');
    await secondTest.getByLabel('Limit', { exact: true }).fill('0 per 100 ml');
    await secondTest.getByLabel('Block', { exact: true }).selectOption('micro');
    await secondTest.getByLabel('Hours', { exact: true }).fill('24');
    await specForm.getByRole('button', { name: 'Record the spec' }).click();
    const specsPanel = panelByTitle(page, 'QC specs');
    await expect(specsPanel).toContainText('SACHET-01');
    await expect(specsPanel.locator('tr', { hasText: 'SACHET-01' })).toContainText('2');

    const queue = panelByTitle(page, 'Release queue');
    await queue.locator('tr', { hasText: 'R-9201' }).getByRole('button', { name: 'Open' }).click();
    const detail = page.locator('.statement-host');
    await expect(detail.locator('.panel-title', { hasText: 'Release checklist · B-9201' })).toBeVisible();
    const releaseForm = await openDetails(detail, /^Release 96 bags$/);
    await releaseForm.getByLabel('Sample', { exact: true }).fill('LAB-2026-1218-01');
    await releaseForm.getByLabel('fill_volume · result', { exact: true }).fill('500 ml');
    await releaseForm.getByRole('button', { name: 'Release 96 bags' }).click();
    await expect(detail.locator('.stat-card', { hasText: 'Status' })).toContainText('Released');
    await expect(detail).toContainText('LAB-2026-1218-01');
    await expect(detail).toContainText('Fill volume');
    await expect(detail).toContainText('E. coli');
    await expect(detail).toContainText('pending');

    await queue.locator('tr', { hasText: 'R-9202' }).getByRole('button', { name: 'Open' }).click();
    await expect(detail.locator('.panel-title', { hasText: 'Release checklist · B-9202' })).toBeVisible();
    const holdForm = await openDetails(detail, 'Hold · choose a reason');
    await holdForm.getByLabel('Sample', { exact: true }).fill('LAB-2026-1218-02');
    await holdForm.getByLabel('Hold reason', { exact: true }).selectOption('turbidity');
    await holdForm.getByLabel('Note', { exact: true }).fill('Turbidity above limit');
    await holdForm.getByRole('button', { name: 'Hold and quarantine' }).click();
    await expect(detail.locator('.stat-card', { hasText: 'Status' })).toContainText('Held');
    await expect(detail).toContainText('Turbidity above limit');

    const correctForm = await openDetails(page, 'Correct a QC spec');
    await correctForm.getByLabel('Correction note', { exact: true }).fill('Tightened fill limit');
    await correctForm.locator('.inline-row').first().getByLabel('Limit', { exact: true }).fill('500 ± 5 ml');
    await correctForm.getByRole('button', { name: 'Correct the spec' }).click();
    await expect(specsPanel.locator('tr', { hasText: 'SACHET-01' })).toContainText(/\d{4}-\d{2}-\d{2}/);
    const specs = await qa.request('GET', `/api/v1/tenants/${tenant}/production/qc-specs`);
    expect(specs.status).toBe(200);
    expect(specs.body.items[0].tests[0].limit).toBe('500 ± 5 ml');
    expect(specs.body.items[0].correctionNote).toBe('Tightened fill limit');
    expect(pageErrors).toEqual([]);
});

test('Load-out wizard records from a route, confirms and blocks over-limit credit', async ({ page }) => {
    const { tenant, owner } = await onboard('load');
    const supervisor = await addUser(owner, tenant, 'Yaw Mensah', `supervisor@${tenant}.local`, 'supervisor');
    const qa = await addUser(owner, tenant, 'Auntie Akos', `qa@${tenant}.local`, 'qa');
    const businessDate = new Date().toISOString().slice(0, 10);
    for (const [code, name, limit] of [
        ['C-001', 'Maame Serwaa Provisions', 10000],
        ['C-002', 'Golden Spoon Chop Bar', 20000],
    ]) {
        const customer = await owner.request('POST', `/api/v1/tenants/${tenant}/dispatch/customers`, {
            code,
            name,
            area: 'Ashaiman',
            phone: '0244000001',
            type: 'Retailer',
            tier: 'Retail',
            creditLimitMinor: limit,
            creditDays: 7,
        });
        expect(customer.status, JSON.stringify(customer.body)).toBe(201);
    }
    const vehicle = await owner.request('POST', `/api/v1/tenants/${tenant}/dispatch/vehicles`, {
        plate: 'GT-4521-24',
        type: 'Kia truck',
        capacityBags: 500,
    });
    expect(vehicle.status).toBe(201);
    const rider = await owner.request('POST', `/api/v1/tenants/${tenant}/dispatch/riders`, {
        code: 'R-01',
        name: 'Musah Ibrahim',
        phone: '0244000002',
    });
    expect(rider.status).toBe(201);
    const route = await owner.request('POST', `/api/v1/tenants/${tenant}/dispatch/routes`, {
        name: 'ASH-01',
        weekday: 'Tuesday',
        riderCode: 'R-01',
        vehiclePlate: 'GT-4521-24',
        effectiveFrom: businessDate,
        stops: [
            { customerCode: 'C-001', defaultBags: 12 },
            { customerCode: 'C-002', defaultBags: 8 },
        ],
    });
    expect(route.status, JSON.stringify(route.body)).toBe(201);
    await releaseBatch(supervisor, qa, tenant, { runNo: 'R-9301', batchCode: 'B-9301' });
    const pageErrors = [];
    page.on('pageerror', (error) => pageErrors.push(error.message));

    await signInUi(page, tenant, `supervisor@${tenant}.local`);
    await openRail(page, 'Load-out');
    await expect(page.locator('.panel-title', { hasText: 'Load-outs' })).toBeVisible();

    const form = await openDetails(page, 'Record a load-out');
    await form.getByLabel('Trip', { exact: true }).fill('T-9301');
    await form.getByLabel('Route', { exact: true }).selectOption('ASH-01');
    await form.getByLabel('Product', { exact: true }).fill('SACHET-BAG');
    await expect(form.locator('.inline-row')).toHaveCount(2);
    await form.getByRole('button', { name: 'Record the load-out' }).click();
    const listPanel = panelByTitle(page, 'Load-outs');
    const firstRow = listPanel.locator('tr', { hasText: 'T-9301' });
    await expect(firstRow).toContainText('Ready');
    await firstRow.getByRole('button', { name: 'Confirm load-out' }).click();
    await expect(firstRow).toContainText('Loaded');
    const confirmed = await supervisor.request('GET', `/api/v1/tenants/${tenant}/dispatch/load-outs/T-9301`);
    expect(confirmed.status).toBe(200);
    expect(confirmed.body.status).toBe('loaded');
    expect(confirmed.body.plannedBags).toBe(20);

    await firstRow.getByRole('button', { name: 'Open' }).click();
    const detail = page.locator('.statement-host');
    await expect(detail.locator('.panel-title', { hasText: 'Load-out · T-9301' })).toBeVisible();
    await expect(detail).toContainText('Maame Serwaa Provisions');
    await expect(detail).toContainText('B-9301');
    await expect(detail).toContainText('Cash at stop');

    const secondForm = await openDetails(page, 'Record a load-out');
    await secondForm.getByLabel('Trip', { exact: true }).fill('T-9302');
    await secondForm.getByLabel('Route', { exact: true }).selectOption('ASH-01');
    await secondForm.locator('.inline-row').first().locator('input').nth(2).fill('12');
    await secondForm.getByRole('button', { name: 'Record the load-out' }).click();
    const secondRow = listPanel.locator('tr', { hasText: 'T-9302' });
    await expect(secondRow).toContainText('Pending approval');
    await expect(secondRow.getByRole('button', { name: 'Confirm load-out' })).toHaveCount(0);
    const blocked = await supervisor.request('GET', `/api/v1/tenants/${tenant}/dispatch/load-outs/T-9302`);
    expect(blocked.status).toBe(200);
    expect(blocked.body.status).toBe('pending_approval');
    expect(blocked.body.blockedBags).toBe(12);
    expect(pageErrors).toEqual([]);
});

test('Recall flow raises a recall, records notices and closes on the checks', async ({ page }) => {
    const { tenant, owner } = await onboard('recall');
    const supervisor = await addUser(owner, tenant, 'Yaw Mensah', `supervisor@${tenant}.local`, 'supervisor');
    const qa = await addUser(owner, tenant, 'Auntie Akos', `qa@${tenant}.local`, 'qa');
    for (const [code, name] of [
        ['C-001', 'Maame Serwaa Provisions'],
        ['C-002', 'Golden Spoon Chop Bar'],
    ]) {
        const customer = await owner.request('POST', `/api/v1/tenants/${tenant}/dispatch/customers`, {
            code,
            name,
            area: 'Ashaiman',
            phone: '0244000001',
            type: 'Retailer',
            tier: 'Retail',
            creditLimitMinor: 20000,
            creditDays: 7,
        });
        expect(customer.status).toBe(201);
    }
    await releaseBatch(supervisor, qa, tenant, { runNo: 'R-9401', batchCode: 'B-9401' });
    const allocations = [
        { kind: 'delivered', bags: 10, tripNo: 'T-1201-A', stopSeq: 1, customerCode: 'C-001', valueMinor: 12000, documents: 'SR-1' },
        { kind: 'delivered', bags: 5, tripNo: 'T-1201-A', stopSeq: 2, customerCode: 'C-002', valueMinor: 6000, documents: 'SR-2' },
    ];
    for (const allocation of allocations) {
        const recorded = await supervisor.request(
            'POST',
            `/api/v1/tenants/${tenant}/production/batches/B-9401/allocations`,
            allocation,
        );
        expect(recorded.status, JSON.stringify(recorded.body)).toBe(201);
    }
    const pageErrors = [];
    page.on('pageerror', (error) => pageErrors.push(error.message));

    await signInUi(page, tenant, `qa@${tenant}.local`);
    await openRail(page, 'Batches');
    await expect(page.locator('.panel-title', { hasText: 'Batches' })).toBeVisible();

    const recallForm = await openDetails(page, 'Start recall');
    await recallForm.getByLabel('Reason', { exact: true }).fill('Seal integrity check');
    await recallForm.getByRole('button', { name: 'Start recall' }).click();
    const batchesPanel = panelByTitle(page, 'Batches');
    const row = batchesPanel.locator('tr', { hasText: 'B-9401' });
    await expect(row).toContainText('RC-0001');
    await row.getByRole('button', { name: 'Open recall' }).click();
    const detail = page.locator('.statement-host');
    await expect(detail.locator('.panel-title', { hasText: 'Recall · RC-0001' })).toBeVisible();
    await expect(detail).toContainText('2 stops · 15 bags');
    await expect(detail).toContainText('0 told · 0 unreachable · 2 pending');

    const recordNotice = async (stopIndex, outcome, bags, note) => {
        const form = await openDetails(detail, 'Record a notice');
        await form.getByLabel('Stop', { exact: true }).selectOption({ index: stopIndex });
        await form.getByLabel('Outcome', { exact: true }).selectOption(outcome);
        if (bags !== null) {
            await form.getByLabel('Bags', { exact: true }).fill(String(bags));
        }
        if (note) {
            await form.getByLabel('Note', { exact: true }).fill(note);
        }
        await form.getByRole('button', { name: 'Record notice' }).click();
    };

    await recordNotice(0, 'returned', 10, 'Customer returned 10 bags');
    await expect(detail).toContainText('Customer returned 10 bags');
    await expect(detail).toContainText('0 told · 0 unreachable · 2 pending');
    await recordNotice(0, 'told', null, 'Called customer');
    await expect(detail).toContainText('1 told · 0 unreachable · 1 pending');
    await recordNotice(1, 'returned', 5, 'Returned on next visit');
    await expect(detail).toContainText('Returned on next visit');
    await recordNotice(1, 'unreachable', null, 'Phone off');
    await expect(detail).toContainText('1 told · 1 unreachable · 0 pending');
    await expect(detail).toContainText('Phone off');

    const closed = await Promise.all([
        page.waitForResponse((response) => response.request().method() === 'POST'
            && response.url().endsWith('/production/recalls/RC-0001/close')),
        detail.getByRole('button', { name: 'Close recall' }).click(),
    ]);
    expect(closed[0].status()).toBe(200);
    await expect(detail.locator('.stat-card', { hasText: 'Status' })).toContainText('Closed');
    const recall = await qa.request('GET', `/api/v1/tenants/${tenant}/production/recalls/RC-0001`);
    expect(recall.status).toBe(200);
    expect(recall.body.status).toBe('closed');
    expect(recall.body.checks.every((check) => check.holds)).toBe(true);
    expect(pageErrors).toEqual([]);
});

test('Tax rate authoring records a three-part rate and closes its window', async ({ page }) => {
    const { tenant, owner } = await onboard('tax');
    const pageErrors = [];
    page.on('pageerror', (error) => pageErrors.push(error.message));
    await signInUi(page, tenant, `owner@${tenant}.local`);
    await openRail(page, 'Tax rates', { setup: true });
    await expect(page.locator('.panel-title', { hasText: 'Tax rates' })).toBeVisible();

    const form = await openDetails(page, 'Record a tax rate');
    await form.getByLabel('Code', { exact: true }).fill('VAT-STD');
    await form.getByLabel('Name', { exact: true }).fill('Standard rate');
    await form.getByLabel('Product line', { exact: true }).selectOption({ index: 0 });
    await form.getByLabel('Effective from', { exact: true }).fill('2027-01-01');
    await form.getByRole('button', { name: 'Add part' }).click();
    await form.getByRole('button', { name: 'Add part' }).click();
    const rows = form.locator('.inline-row');
    await expect(rows).toHaveCount(3);
    const fillPart = async (index, part) => {
        const row = rows.nth(index);
        await row.getByLabel('Seq', { exact: true }).fill(String(part.seq));
        await row.getByLabel('Part', { exact: true }).fill(part.name);
        await row.getByLabel('Percent', { exact: true }).fill(String(part.percent));
        await row.getByLabel('Posting key', { exact: true }).fill(part.key);
    };
    await fillPart(0, { seq: 1, name: 'VAT', percent: 15, key: '2200' });
    await fillPart(1, { seq: 2, name: 'NHIL', percent: 2.5, key: '2201' });
    await fillPart(2, { seq: 3, name: 'GETFund', percent: 2.5, key: '2202' });
    await form.getByRole('button', { name: 'Record the rate' }).click();
    const table = panelByTitle(page, 'Tax rates');
    await expect(table.locator('tr', { hasText: 'VAT-STD' })).toContainText('20.00%');
    await expect(table.locator('tr', { hasText: 'VAT-STD' })).toContainText('Draft');

    let rates = await owner.request('GET', `/api/v1/tenants/${tenant}/configuration/tax-rates`);
    expect(rates.status).toBe(200);
    expect(rates.body.items[0].totalPercent).toBe(20);
    expect(rates.body.items[0].parts.length).toBe(3);
    expect(rates.body.items[0].state).toBe('Draft');

    const closeForm = await openDetails(page, 'Close a tax rate');
    await closeForm.getByLabel('Effective to', { exact: true }).fill('2027-12-31');
    await closeForm.getByRole('button', { name: 'Close the rate' }).click();
    await expect(table.locator('tr', { hasText: 'VAT-STD' })).toContainText('31 Dec 2027');
    rates = await owner.request('GET', `/api/v1/tenants/${tenant}/configuration/tax-rates`);
    expect(rates.body.items[0].effectiveTo).toBe('2027-12-31');
    expect(pageErrors).toEqual([]);
});

test('Stock forms record goods received, count the store and transfer stock', async ({ page }) => {
    const { tenant, owner } = await onboard('stock');
    const supervisor = await addUser(owner, tenant, 'Yaw Mensah', `supervisor@${tenant}.local`, 'supervisor');
    const pageErrors = [];
    page.on('pageerror', (error) => pageErrors.push(error.message));
    await signInUi(page, tenant, `supervisor@${tenant}.local`);

    await openRail(page, 'Goods received');
    const grn = await openDetails(page, 'Record goods received');
    await grn.getByLabel('Document', { exact: true }).fill('GR-9601');
    await grn.getByLabel('Delivery note', { exact: true }).fill('DN-2026-118');
    const grnLine = grn.locator('.inline-row').first();
    await grnLine.getByLabel('Material', { exact: true }).fill('Film');
    await grnLine.getByLabel('Description', { exact: true }).fill('Film');
    await grnLine.getByLabel('Lot', { exact: true }).fill('FL-9601');
    await grnLine.getByLabel('Quantity', { exact: true }).fill('20');
    await grnLine.getByLabel('Unit', { exact: true }).fill('kg');
    await grnLine.getByLabel('Unit cost · GH¢', { exact: true }).fill('72');
    await grn.getByRole('button', { name: 'Record the goods' }).click();
    const goodsPanel = panelByTitle(page, 'Goods received');
    const goodsRow = goodsPanel.locator('tr', { hasText: 'GR-9601' });
    await expect(goodsRow).toContainText('1,440.00');

    await openRail(page, 'Stock');
    await expect(page.locator('.panel-title', { hasText: 'Stock position' })).toBeVisible();
    const count = await openDetails(page, 'Count the store');
    await count.getByLabel('Document', { exact: true }).fill('SC-9601');
    const countLine = count.locator('.inline-row').first();
    await countLine.getByLabel('Item', { exact: true }).fill('Film');
    await countLine.getByLabel('Lot', { exact: true }).fill('FL-9601');
    await countLine.getByLabel('Counted', { exact: true }).fill('20');
    await count.getByRole('button', { name: 'Record the count' }).click();
    const countsPanel = panelByTitle(page, 'Stock counts');
    await expect(countsPanel.locator('tr', { hasText: 'SC-9601' })).toContainText('0.00');

    const transfer = await openDetails(page, 'Transfer stock');
    await transfer.getByLabel('Item', { exact: true }).fill('Film');
    await transfer.getByLabel('Lot', { exact: true }).fill('FL-9601');
    await transfer.getByLabel('To', { exact: true }).selectOption('quarantine');
    await transfer.getByLabel('Quantity', { exact: true }).fill('5');
    await transfer.getByLabel('Reason', { exact: true }).fill('Move to quarantine');
    await transfer.getByRole('button', { name: 'Post the transfer' }).click();
    const transfersPanel = panelByTitle(page, 'Stock transfers');
    await expect(transfersPanel.locator('tr', { hasText: 'Film' })).toContainText('quarantine');

    const counts = await supervisor.request('GET', `/api/v1/tenants/${tenant}/stock/counts`);
    expect(counts.status).toBe(200);
    expect(counts.body.items[0].totals.varianceValueMinor).toBe(0);
    expect(counts.body.items[0].lines[0].bookQuantity).toBe(20);
    const transfers = await supervisor.request('GET', `/api/v1/tenants/${tenant}/stock/transfers`);
    expect(transfers.status).toBe(200);
    expect(transfers.body.items.length).toBe(1);
    expect(transfers.body.items[0].fromLocation).toBe('depot');
    expect(transfers.body.items[0].toLocation).toBe('quarantine');
    expect(transfers.body.items[0].quantity).toBe(5);
    expect(pageErrors).toEqual([]);
});

test('Cash book forms open an account, post a movement, a transfer and lock a reconciliation', async ({ page }) => {
    const { tenant, owner } = await onboard('cash');
    const accountant = await addUser(
        owner,
        tenant,
        'Comfort Boateng',
        `accountant@${tenant}.local`,
        'accountant',
    );
    const pageErrors = [];
    page.on('pageerror', (error) => pageErrors.push(error.message));
    await signInUi(page, tenant, `accountant@${tenant}.local`);
    await expect(page.locator('.header-title')).toHaveText('Cash book');

    const openForm = await openDetails(page, 'Open a money account');
    await openForm.getByLabel('Code', { exact: true }).fill('BANK-01');
    await openForm.getByLabel('Name', { exact: true }).fill('GCB 0041');
    await openForm.getByLabel('Kind', { exact: true }).selectOption('bank');
    await openForm.getByRole('button', { name: 'Open the account' }).click();
    const accountsPanel = panelByTitle(page, 'Cash book');
    await expect(accountsPanel).toContainText('GCB 0041');

    const movement = await openDetails(page, 'Post a money movement');
    await movement.getByLabel('Account', { exact: true }).selectOption('cash');
    await movement.getByLabel('Reason', { exact: true }).fill('Opening float');
    await movement.getByLabel('Direction', { exact: true }).selectOption('in');
    await movement.getByLabel('Amount · GH¢', { exact: true }).fill('100');
    await movement.getByRole('button', { name: 'Post the movement' }).click();
    const movementsPanel = panelByTitle(page, 'Movements');
    await expect(movementsPanel).toContainText('Opening float');

    const transfer = await openDetails(page, 'Post a transfer');
    await transfer.getByLabel('From', { exact: true }).selectOption('cash');
    await transfer.getByLabel('To', { exact: true }).selectOption('BANK-01');
    await transfer.getByLabel('Amount · GH¢', { exact: true }).fill('40');
    await transfer.getByLabel('Reason', { exact: true }).fill('Banking');
    await transfer.getByRole('button', { name: 'Post the transfer' }).click();
    const transfersPanel = panelByTitle(page, 'Transfers');
    await expect(transfersPanel).toContainText('TR-0001');
    await expect(transfersPanel).toContainText('40.00');

    const reconcile = await openDetails(page, 'Reconcile a wallet');
    await reconcile.getByLabel('Account', { exact: true }).selectOption('cash');
    await reconcile.getByLabel('Counted · GH¢', { exact: true }).fill('60');
    await reconcile.getByRole('button', { name: 'Post the reconciliation' }).click();
    const recPanel = panelByTitle(page, 'Reconciliations');
    const recRow = recPanel.locator('tr', { hasText: 'RC-0001' });
    await expect(recRow).toContainText('GH¢0.00');
    await expect(recRow).toContainText('Open · counted');
    await recRow.getByRole('button', { name: 'Lock' }).click();
    await expect(recRow).toContainText('Locked · difference 0.00');
    await expect(recRow).toContainText('Comfort Boateng');

    const accounts = await accountant.request('GET', `/api/v1/tenants/${tenant}/money/accounts`);
    expect(accounts.status).toBe(200);
    expect(accounts.body.accounts.some((item) => item.code === 'BANK-01')).toBe(true);
    const cash = accounts.body.accounts.find((item) => item.code === 'cash');
    expect(cash.balanceMinor).toBe(6000);
    const reconciliations = await accountant.request(
        'GET',
        `/api/v1/tenants/${tenant}/money/reconciliations?account=cash`,
    );
    expect(reconciliations.status).toBe(200);
    expect(reconciliations.body.reconciliations[0].status).toBe('locked');
    expect(reconciliations.body.reconciliations[0].lockedBy).toBe('Comfort Boateng');
    expect(reconciliations.body.reconciliations[0].differenceMinor).toBe(0);
    expect(pageErrors).toEqual([]);
});

test('Payables forms record a supplier, a bill and a payout that clears it', async ({ page }) => {
    const { tenant, owner } = await onboard('payables');
    const accountant = await addUser(
        owner,
        tenant,
        'Comfort Boateng',
        `accountant@${tenant}.local`,
        'accountant',
    );
    const funded = await accountant.request('POST', `/api/v1/tenants/${tenant}/money/movements`, {
        accountCode: 'cash',
        reason: 'Opening float',
        direction: 'in',
        businessDate: new Date().toISOString().slice(0, 10),
        amountMinor: 50000,
    });
    expect(funded.status, JSON.stringify(funded.body)).toBe(201);
    const pageErrors = [];
    page.on('pageerror', (error) => pageErrors.push(error.message));
    await signInUi(page, tenant, `accountant@${tenant}.local`);
    await openRail(page, 'Payables');
    await expect(page.locator('.panel-title', { hasText: 'Bills' })).toBeVisible();

    const supplierForm = await openDetails(page, 'Record a supplier');
    await supplierForm.getByLabel('Code', { exact: true }).fill('SUP-9801');
    await supplierForm.getByLabel('Name', { exact: true }).fill('Polymer Ghana Ltd');
    await submitAndWait(page, supplierForm.getByRole('button', { name: 'Record the supplier' }), {
        post: '/payables/suppliers',
        get: '/payables/register',
    });

    const billForm = await openDetails(page, 'Record a supplier bill');
    await expect(billForm.getByLabel('Supplier', { exact: true })).toContainText('Polymer Ghana Ltd');
    await billForm.getByLabel('Document', { exact: true }).fill('FB-9850');
    await billForm.getByLabel('Supplier', { exact: true }).selectOption('SUP-9801');
    await billForm.getByLabel('Description', { exact: true }).fill('Film delivery');
    const billLine = billForm.locator('.inline-row').first();
    await billLine.getByLabel('Item', { exact: true }).fill('BOPP film 30 kg');
    await billLine.getByLabel('Cost kind', { exact: true }).fill('film');
    await billLine.getByLabel('Lot', { exact: true }).fill('FL-9801');
    await billLine.getByLabel('Quantity', { exact: true }).fill('20');
    await billLine.getByLabel('Unit', { exact: true }).fill('kg');
    await billLine.getByLabel('Unit price · GH¢', { exact: true }).fill('72');
    await submitAndWait(page, billForm.getByRole('button', { name: 'Record the bill' }), {
        post: '/payables/bills',
        get: '/payables/register',
    });
    const billsPanel = panelByTitle(page, 'Bills');
    const billRow = billsPanel.locator('tr', { hasText: 'FB-9850' });
    await expect(billRow).toContainText('1,440.00');

    const payoutForm = await openDetails(page, 'Post a payout');
    await payoutForm.getByLabel('Bill', { exact: true }).selectOption('FB-9850');
    await payoutForm.getByLabel('Reference', { exact: true }).fill('PV-9850');
    await submitAndWait(page, payoutForm.getByRole('button', { name: 'Post the payout' }), {
        post: '/payables/payouts',
        get: '/payables/register',
    });
    const payoutsPanel = panelByTitle(page, 'Payouts');
    await expect(payoutsPanel).toContainText('Polymer Ghana Ltd');
    await expect(payoutsPanel).toContainText('1,440.00');

    const bill = await accountant.request('GET', `/api/v1/tenants/${tenant}/payables/bills/FB-9850`);
    expect(bill.status).toBe(200);
    expect(bill.body.bill.status).toBe('paid');
    expect(bill.body.bill.paidMinor).toBe(144000);
    expect(bill.body.bill.outstandingMinor).toBe(0);
    expect(pageErrors).toEqual([]);
});

test('Settlement posts live trips, records allocations and a signed variance', async ({ page }) => {
    const { tenant, owner } = await onboard('settle');
    const supervisor = await addUser(owner, tenant, 'Yaw Mensah', `supervisor@${tenant}.local`, 'supervisor');
    const qa = await addUser(owner, tenant, 'Auntie Akos', `qa@${tenant}.local`, 'qa');
    const today = new Date().toISOString().slice(0, 10);
    for (const [code, name, limit] of [
        ['C-001', 'Maame Serwaa Provisions', 20000],
        ['C-002', 'Golden Spoon Chop Bar', 20000],
    ]) {
        const customer = await owner.request('POST', `/api/v1/tenants/${tenant}/dispatch/customers`, {
            code,
            name,
            area: 'Ashaiman',
            phone: '0244000001',
            type: 'Retailer',
            tier: 'Retail',
            creditLimitMinor: limit,
            creditDays: 7,
        });
        expect(customer.status, JSON.stringify(customer.body)).toBe(201);
    }
    const vehicle = await owner.request('POST', `/api/v1/tenants/${tenant}/dispatch/vehicles`, {
        plate: 'GT-4521-24',
        type: 'Kia truck',
        capacityBags: 500,
    });
    expect(vehicle.status).toBe(201);
    const rider = await owner.request('POST', `/api/v1/tenants/${tenant}/dispatch/riders`, {
        code: 'R-01',
        name: 'Musah Ibrahim',
        phone: '0244000002',
    });
    expect(rider.status).toBe(201);
    const route = await owner.request('POST', `/api/v1/tenants/${tenant}/dispatch/routes`, {
        name: 'ASH-01',
        weekday: 'Tuesday',
        riderCode: 'R-01',
        vehiclePlate: 'GT-4521-24',
        effectiveFrom: today,
        stops: [
            { customerCode: 'C-001', defaultBags: 12 },
            { customerCode: 'C-002', defaultBags: 8 },
        ],
    });
    expect(route.status, JSON.stringify(route.body)).toBe(201);
    await releaseBatch(supervisor, qa, tenant, { runNo: 'R-9501', batchCode: 'B-9501' });
    for (const tripNo of ['T-9501', 'T-9502']) {
        const loadOut = await supervisor.request('POST', `/api/v1/tenants/${tenant}/dispatch/load-outs`, {
            tripNo,
            businessDate: today,
            routeName: 'ASH-01',
            productSku: 'SACHET-BAG',
            stops: [
                { seq: 1, customerCode: 'C-001', plannedBags: 12, creditBags: 0, creditRequestBags: 0 },
                { seq: 2, customerCode: 'C-002', plannedBags: 8, creditBags: 0, creditRequestBags: 0 },
            ],
        });
        expect(loadOut.status, JSON.stringify(loadOut.body)).toBe(201);
        const confirmed = await supervisor.request(
            'POST',
            `/api/v1/tenants/${tenant}/dispatch/load-outs/${tripNo}/confirm`,
        );
        expect(confirmed.status, JSON.stringify(confirmed.body)).toBe(200);
    }
    const allocate = async (body) => {
        const created = await supervisor.request(
            'POST',
            `/api/v1/tenants/${tenant}/production/batches/B-9501/allocations`,
            { occurredOn: today, ...body },
        );
        expect(created.status, JSON.stringify(created.body)).toBe(201);
    };
    await allocate({
        kind: 'delivered',
        bags: 8,
        tripNo: 'T-9501',
        stopSeq: 2,
        customerCode: 'C-002',
        documents: 'SR-9501-2',
        valueMinor: 9600,
    });
    await allocate({
        kind: 'delivered',
        bags: 12,
        tripNo: 'T-9502',
        stopSeq: 1,
        customerCode: 'C-001',
        documents: 'SR-9502-1',
        valueMinor: 14400,
    });
    await allocate({
        kind: 'delivered',
        bags: 8,
        tripNo: 'T-9502',
        stopSeq: 2,
        customerCode: 'C-002',
        documents: 'SR-9502-2',
        valueMinor: 9600,
    });
    const pageErrors = [];
    page.on('pageerror', (error) => pageErrors.push(error.message));

    await signInUi(page, tenant, `supervisor@${tenant}.local`);
    await openRail(page, 'Batches');
    const allocationForm = await openDetails(page, 'Record an allocation');
    await allocationForm.getByLabel('Batch', { exact: true }).selectOption('B-9501');
    await allocationForm.getByLabel('Kind', { exact: true }).selectOption('delivered');
    await allocationForm.getByLabel('Bags', { exact: true }).fill('12');
    await allocationForm.getByLabel('Trip', { exact: true }).fill('T-9501');
    await allocationForm.getByLabel('Stop', { exact: true }).fill('1');
    await allocationForm.getByLabel('Customer', { exact: true }).fill('C-001');
    await allocationForm.getByLabel('Documents', { exact: true }).fill('SR-9501-1');
    await allocationForm.getByLabel('Value · GH¢', { exact: true }).fill('144');
    await submitAndWait(page, allocationForm.getByRole('button', { name: 'Record the allocation' }), {
        post: '/allocations',
        get: '/production/batches',
    });

    await openRail(page, 'Settlement');
    const trips = panelByTitle(page, 'Trips');
    const firstTrip = trips.locator('tr', { hasText: 'T-9501' });
    await expect(firstTrip).toContainText('loaded');
    await firstTrip.getByRole('button', { name: 'Open' }).click();
    const host = page.locator('.statement-host');
    await expect(host.locator('.panel-title', { hasText: 'Settlement · T-9501' })).toBeVisible();
    const firstForm = await openDetails(host, 'Post settlement');
    await expect(firstForm.locator('.inline-row')).toHaveCount(2);
    await firstForm.getByRole('button', { name: 'Post the settlement' }).click();
    await expect(host).toContainText('Check · 20 loaded = 20 sold');
    await expect(host).toContainText('Statussettled');
    await expect(host).toContainText('Maame Serwaa Provisions');
    const settled = await supervisor.request('GET', `/api/v1/tenants/${tenant}/settlement/trips/T-9501`);
    expect(settled.status).toBe(200);
    expect(settled.body.status).toBe('settled');
    expect(settled.body.soldBags).toBe(20);
    expect(settled.body.varianceMinor).toBe(0);

    await trips.locator('tr', { hasText: 'T-9502' }).getByRole('button', { name: 'Open' }).click();
    await expect(host.locator('.panel-title', { hasText: 'Settlement · T-9502' })).toBeVisible();
    const secondForm = await openDetails(host, 'Post settlement');
    await secondForm.locator('.inline-row').first().locator('input').nth(2).fill('139.00');
    await secondForm.getByLabel('Variance reason', { exact: true }).selectOption('cash_short');
    await secondForm.getByLabel('Variance note', { exact: true }).fill('Cash short GH¢5.00');
    await secondForm.getByRole('button', { name: 'Post the settlement' }).click();
    await expect(host).toContainText('variance pending');
    await expect(host).toContainText('Cash short GH¢5.00');
    await expect(host).toContainText('−GH¢5.00');
    const short = await supervisor.request('GET', `/api/v1/tenants/${tenant}/settlement/trips/T-9502`);
    expect(short.status).toBe(200);
    expect(short.body.status).toBe('variance pending');
    expect(short.body.varianceMinor).toBe(-500);
    expect(short.body.varianceReason).toBe('cash_short');
    expect(short.body.varianceNote).toBe('Cash short GH¢5.00');
    expect(pageErrors).toEqual([]);
});

test('Day close sign-off is prepared by the accountant and approved by the owner', async ({ page }) => {
    const { tenant, ownerLogin } = await onboard('signoff');
    const owner = await signInApi(tenant, ownerLogin);
    const fixtureDate = await loadFixtureDay(owner, tenant);
    const accountant = await addUser(
        owner,
        tenant,
        'Comfort Boateng',
        `accountant@${tenant}.local`,
        'accountant',
    );
    const pageErrors = [];
    page.on('pageerror', (error) => pageErrors.push(error.message));

    await signInUi(page, tenant, ownerLogin);
    await openRail(page, 'Day close');
    await expect(page.locator('.panel-title', { hasText: 'Blockers' })).toBeVisible();
    const closeButton = page.getByRole('button', { name: 'Close day' });
    await submitAndWait(page, closeButton, {
        post: '/close/day-close/',
        get: '/close/day-close/',
    });
    await expect(page.locator('.status-line', { hasText: 'Closed' })).toBeVisible();
    const ownerSignOff = panelByTitle(page, 'Sign-off');
    await expect(ownerSignOff).toContainText('Not raised');
    await expect(ownerSignOff.getByRole('button', { name: 'Prepare sign-off' })).toHaveCount(0);

    await page.getByRole('button', { name: 'Sign out' }).click();
    await expect(page.locator('input[name="login"]')).toBeVisible();
    await signInUi(page, tenant, `accountant@${tenant}.local`);
    await openRail(page, 'Day close');
    const accountantSignOff = panelByTitle(page, 'Sign-off');
    await expect(accountantSignOff).toContainText('Not raised');
    const prepare = accountantSignOff.getByRole('button', { name: 'Prepare sign-off' });
    await expect(prepare).toBeVisible();
    await submitAndWait(page, prepare, {
        post: '/signatures/prepare',
        get: '/signatures',
    });
    await expect(accountantSignOff).toContainText('Awaiting owner approval');
    await expect(accountantSignOff).toContainText('Comfort Boateng');
    await expect(accountantSignOff.getByRole('button', { name: 'Approve sign-off' })).toHaveCount(0);
    const prepared = await accountant.request(
        'GET',
        `/api/v1/tenants/${tenant}/close/day-close/${fixtureDate}/signatures`,
    );
    expect(prepared.status).toBe(200);
    expect(prepared.body.status).toBe('prepared');
    expect(prepared.body.prepared.actor).toBe('Comfort Boateng');

    await page.getByRole('button', { name: 'Sign out' }).click();
    await expect(page.locator('input[name="login"]')).toBeVisible();
    await signInUi(page, tenant, ownerLogin);
    await openRail(page, 'Day close');
    const ownerApprove = panelByTitle(page, 'Sign-off');
    const approve = ownerApprove.getByRole('button', { name: 'Approve sign-off' });
    await expect(approve).toBeVisible();
    await submitAndWait(page, approve, {
        post: '/signatures/approve',
        get: '/signatures',
    });
    await expect(ownerApprove).toContainText('Signed off');
    await expect(ownerApprove).toContainText('Kojo Action');
    await expect(ownerApprove.locator('tr', { hasText: 'prepared' })).toContainText('Comfort Boateng');
    await expect(ownerApprove.locator('tr', { hasText: 'approved' })).toContainText('Kojo Action');
    const signed = await owner.request(
        'GET',
        `/api/v1/tenants/${tenant}/close/day-close/${fixtureDate}/signatures`,
    );
    expect(signed.status).toBe(200);
    expect(signed.body.signedOff).toBe(true);
    expect(signed.body.history.length).toBe(2);
    expect(pageErrors).toEqual([]);
});

test('Utilities forms record a schedule and an accrual from the last bill', async ({ page }) => {
    const { tenant, owner } = await onboard('utility');
    const accountant = await addUser(
        owner,
        tenant,
        'Comfort Boateng',
        `accountant@${tenant}.local`,
        'accountant',
    );
    const supplier = await accountant.request('POST', `/api/v1/tenants/${tenant}/payables/suppliers`, {
        code: 'GWCL',
        name: 'GWCL',
        type: 'utility',
    });
    expect(supplier.status, JSON.stringify(supplier.body)).toBe(201);
    const now = new Date();
    const year = now.getUTCFullYear();
    const monthIndex = now.getUTCMonth();
    const iso = (value) => value.toISOString().slice(0, 10);
    const currentStart = iso(new Date(Date.UTC(year, monthIndex, 1)));
    const currentEnd = iso(new Date(Date.UTC(year, monthIndex + 1, 0)));
    const previousStart = iso(new Date(Date.UTC(year, monthIndex - 1, 1)));
    const previousEnd = iso(new Date(Date.UTC(year, monthIndex, 0)));
    const nextStart = iso(new Date(Date.UTC(year, monthIndex + 1, 1)));
    const today = iso(now);
    const pageErrors = [];
    page.on('pageerror', (error) => pageErrors.push(error.message));

    await signInUi(page, tenant, `accountant@${tenant}.local`);
    await openRail(page, 'Payables');
    const billForm = await openDetails(page, 'Record a supplier bill');
    await billForm.getByLabel('Document', { exact: true }).fill('FB-8890');
    await billForm.getByLabel('Supplier', { exact: true }).selectOption('GWCL');
    await billForm.getByLabel('Description', { exact: true }).fill('Water supply');
    await billForm.getByLabel('Issued date', { exact: true }).fill(today);
    await billForm.getByLabel('Due date', { exact: true }).fill(today);
    await billForm.getByLabel('Service from', { exact: true }).fill(previousStart);
    await billForm.getByLabel('Service to', { exact: true }).fill(previousEnd);
    const line = billForm.locator('.inline-row').first();
    await line.getByLabel('Item', { exact: true }).fill('Water supply');
    await line.getByLabel('Cost kind', { exact: true }).fill('water');
    await line.getByLabel('Quantity', { exact: true }).fill('16');
    await line.getByLabel('Unit', { exact: true }).fill('m³');
    await line.getByLabel('Unit price · GH¢', { exact: true }).fill('4');
    await submitAndWait(page, billForm.getByRole('button', { name: 'Record the bill' }), {
        post: '/payables/bills',
        get: '/payables/register',
    });

    await openRail(page, 'Utilities');
    await expect(page.locator('.panel-title', { hasText: 'Schedules' })).toBeVisible();
    const scheduleForm = await openDetails(page, 'Record a utility schedule');
    await scheduleForm.getByLabel('Supplier', { exact: true }).selectOption('GWCL');
    await scheduleForm.getByLabel('Account', { exact: true }).fill('GWCL 04-1182');
    await scheduleForm.getByLabel('Cost kind', { exact: true }).selectOption('water');
    await scheduleForm.getByLabel('Next due', { exact: true }).fill(nextStart);
    await scheduleForm.getByLabel('Frequency', { exact: true }).selectOption('monthly');
    await scheduleForm.getByLabel('State', { exact: true }).selectOption('active');
    await submitAndWait(page, scheduleForm.getByRole('button', { name: 'Record the schedule' }), {
        post: '/utilities/schedules',
        get: '/utilities/schedules',
    });
    const schedulesPanel = panelByTitle(page, 'Schedules');
    const scheduleRow = schedulesPanel.locator('tr', { hasText: 'US-0001' });
    await expect(scheduleRow).toContainText('GWCL');
    await expect(scheduleRow).toContainText('GWCL 04-1182');
    await expect(scheduleRow).toContainText('water');
    await expect(scheduleRow).toContainText('active');

    const accrualForm = await openDetails(page, 'Record a utility accrual');
    await accrualForm.getByLabel('Supplier', { exact: true }).selectOption('GWCL');
    await accrualForm.getByLabel('Account', { exact: true }).fill('GWCL 04-1182');
    await accrualForm.getByLabel('Cost kind', { exact: true }).selectOption('water');
    await accrualForm.getByLabel('Period start', { exact: true }).fill(currentStart);
    await accrualForm.getByLabel('Period end', { exact: true }).fill(currentEnd);
    await submitAndWait(page, accrualForm.getByRole('button', { name: 'Record the accrual' }), {
        post: '/utilities/accruals',
        get: '/utilities?month=',
    });
    const accrualsPanel = panelByTitle(page, 'Accruals');
    const accrualRow = accrualsPanel.locator('tr', { hasText: 'UA-0001' });
    await expect(accrualRow).toContainText('GWCL');
    await expect(accrualRow).toContainText('last_bill');
    await expect(accrualRow).toContainText('FB-8890');
    await expect(accrualRow).toContainText('64.00');
    await expect(page.locator('.stat-card', { hasText: '1 accrued' })).toContainText('GH¢64.00');

    const schedules = await accountant.request('GET', `/api/v1/tenants/${tenant}/utilities/schedules`);
    expect(schedules.status).toBe(200);
    expect(schedules.body.items[0].scheduleNo).toBe('US-0001');
    expect(schedules.body.items[0].accountRef).toBe('GWCL 04-1182');
    const accruals = await accountant.request('GET', `/api/v1/tenants/${tenant}/utilities/accruals`);
    expect(accruals.status).toBe(200);
    expect(accruals.body.items[0].accrualNo).toBe('UA-0001');
    expect(accruals.body.items[0].amountMinor).toBe(6400);
    expect(accruals.body.items[0].basis).toBe('last_bill');
    expect(accruals.body.items[0].sourceBillDoc).toBe('FB-8890');
    const duplicate = await accountant.request('POST', `/api/v1/tenants/${tenant}/utilities/accruals`, {
        supplierCode: 'GWCL',
        accountRef: 'GWCL 04-1182',
        costKind: 'water',
        periodStart: currentStart,
        periodEnd: currentEnd,
    });
    expect(duplicate.status).toBe(409);
    expect(duplicate.body.error).toBe('Utility accrual · already raised');
    expect(pageErrors).toEqual([]);
});

test('Routes and Riders forms record vehicles, routes, versions and rider lifecycle', async ({ page }) => {
    const { tenant, owner } = await onboard('dispatchcfg');
    const today = new Date().toISOString().slice(0, 10);
    const tomorrow = new Date(Date.now() + 86400000).toISOString().slice(0, 10);
    for (const [code, name] of [
        ['C-001', 'Maame Serwaa Provisions'],
        ['C-002', 'Golden Spoon Chop Bar'],
    ]) {
        const customer = await owner.request('POST', `/api/v1/tenants/${tenant}/dispatch/customers`, {
            code,
            name,
            area: 'Ashaiman',
            phone: '0244000001',
            type: 'Retailer',
            tier: 'Retail',
            creditLimitMinor: 20000,
            creditDays: 7,
        });
        expect(customer.status, JSON.stringify(customer.body)).toBe(201);
    }
    const riderLogin = `rider@${tenant}.local`;
    const riderUser = await owner.request('POST', `/api/v1/tenants/${tenant}/access/users`, {
        name: 'Musah Ibrahim',
        login: riderLogin,
        password: PASSWORD,
    });
    expect(riderUser.status, JSON.stringify(riderUser.body)).toBe(201);
    const pageErrors = [];
    page.on('pageerror', (error) => pageErrors.push(error.message));

    await signInUi(page, tenant, `owner@${tenant}.local`);
    await openRail(page, 'Riders', { setup: true });
    const hire = await openDetails(page, 'Hire a rider');
    await hire.getByLabel('Code', { exact: true }).fill('R-01');
    await hire.getByLabel('Name', { exact: true }).fill('Musah Ibrahim');
    await hire.getByLabel('Phone', { exact: true }).fill('0244000002');
    await submitAndWait(page, hire.getByRole('button', { name: 'Hire the rider' }), {
        post: '/dispatch/riders',
        get: '/dispatch/riders',
    });
    const ridersPanel = panelByTitle(page, 'Riders');
    const riderRow = ridersPanel.locator('tr', { hasText: 'R-01' });
    await expect(riderRow).toContainText('Musah Ibrahim');
    await expect(riderRow).toContainText('0244000002');

    const link = await openDetails(page, 'Link a rider account');
    await link.getByLabel('Rider', { exact: true }).selectOption('R-01');
    await link.getByLabel('Login', { exact: true }).fill(riderLogin);
    await submitAndWait(page, link.getByRole('button', { name: 'Link the account' }), {
        method: 'PUT',
        post: '/dispatch/riders/R-01/account',
        get: '/dispatch/riders',
    });
    await expect(riderRow).toContainText(riderLogin);

    const correct = await openDetails(page, 'Correct a rider');
    await correct.getByLabel('Rider', { exact: true }).selectOption('R-01');
    await correct.getByLabel('Name', { exact: true }).fill('Musah Ibrahim');
    await correct.getByLabel('Phone', { exact: true }).fill('0244000099');
    await submitAndWait(page, correct.getByRole('button', { name: 'Correct the rider' }), {
        method: 'PUT',
        post: '/dispatch/riders/R-01',
        get: '/dispatch/riders',
    });
    await expect(riderRow).toContainText('0244000099');

    const retire = await openDetails(page, 'Retire a rider');
    await retire.getByLabel('Rider', { exact: true }).selectOption('R-01');
    await retire.getByLabel('Reason', { exact: true }).fill('Left the route');
    await submitAndWait(page, retire.getByRole('button', { name: 'Retire the rider' }), {
        post: '/dispatch/riders/R-01/active',
        get: '/dispatch/riders',
    });
    await expect(riderRow).toContainText('Inactive');
    const retired = await owner.request('GET', `/api/v1/tenants/${tenant}/dispatch/riders/R-01`);
    expect(retired.status).toBe(200);
    expect(retired.body.active).toBe(false);
    expect(retired.body.inactiveReason).toBe('Left the route');

    const reinstate = await openDetails(page, 'Reinstate a rider');
    await reinstate.getByLabel('Rider', { exact: true }).selectOption('R-01');
    await submitAndWait(page, reinstate.getByRole('button', { name: 'Reinstate the rider' }), {
        post: '/dispatch/riders/R-01/active',
        get: '/dispatch/riders',
    });
    await expect(riderRow).toContainText('Active');

    await openRail(page, 'Routes', { setup: true });
    const vehicleForm = await openDetails(page, 'Record a vehicle');
    await vehicleForm.getByLabel('Plate', { exact: true }).fill('GT-4521-24');
    await vehicleForm.getByLabel('Type', { exact: true }).fill('Tricycle');
    await vehicleForm.getByLabel('Capacity bags', { exact: true }).fill('320');
    await submitAndWait(page, vehicleForm.getByRole('button', { name: 'Record the vehicle' }), {
        post: '/dispatch/vehicles',
        get: '/dispatch/vehicles',
    });

    const routeForm = await openDetails(page, 'Record a route');
    await routeForm.getByLabel('Name', { exact: true }).fill('ASH-01');
    await routeForm.getByLabel('Weekday', { exact: true }).selectOption('Tuesday');
    await routeForm.getByLabel('Rider', { exact: true }).selectOption('R-01');
    await routeForm.getByLabel('Vehicle', { exact: true }).selectOption('GT-4521-24');
    await routeForm.getByLabel('Effective from', { exact: true }).fill(today);
    const firstStop = routeForm.locator('.inline-row').first();
    await firstStop.getByLabel('Customer', { exact: true }).selectOption('C-001');
    await firstStop.getByLabel('Default bags', { exact: true }).fill('12');
    await routeForm.getByRole('button', { name: 'Add stop' }).click();
    const secondStop = routeForm.locator('.inline-row').nth(1);
    await secondStop.getByLabel('Customer', { exact: true }).selectOption('C-002');
    await secondStop.getByLabel('Default bags', { exact: true }).fill('8');
    await submitAndWait(page, routeForm.getByRole('button', { name: 'Record the route' }), {
        post: '/dispatch/routes',
        get: '/dispatch/routes',
    });
    const routesPanel = panelByTitle(page, 'Routes');
    const routeRow = routesPanel.locator('tr', { hasText: 'ASH-01' });
    await expect(routeRow).toContainText('Musah Ibrahim');
    await expect(routeRow).toContainText('GT-4521-24');
    await expect(routeRow).toContainText('Tuesday');
    await expect(routeRow).toContainText('v1 ·');
    const stopsPanel = panelByTitle(page, 'ASH-01 · ordered stops');
    await expect(stopsPanel).toContainText('Maame Serwaa Provisions');
    await expect(stopsPanel).toContainText('Golden Spoon Chop Bar');
    await expect(stopsPanel).toContainText('2 ordered list');

    const versionForm = await openDetails(page, 'Record a route version');
    await versionForm.getByLabel('Route', { exact: true }).selectOption('ASH-01');
    await versionForm.getByLabel('Rider', { exact: true }).selectOption('R-01');
    await versionForm.getByLabel('Vehicle', { exact: true }).selectOption('GT-4521-24');
    await versionForm.getByLabel('Effective from', { exact: true }).fill(tomorrow);
    const versionFirst = versionForm.locator('.inline-row').first();
    await versionFirst.getByLabel('Customer', { exact: true }).selectOption('C-001');
    await versionFirst.getByLabel('Default bags', { exact: true }).fill('10');
    await versionForm.getByRole('button', { name: 'Add stop' }).click();
    const versionSecond = versionForm.locator('.inline-row').nth(1);
    await versionSecond.getByLabel('Customer', { exact: true }).selectOption('C-002');
    await versionSecond.getByLabel('Default bags', { exact: true }).fill('5');
    await submitAndWait(page, versionForm.getByRole('button', { name: 'Record the version' }), {
        post: '/dispatch/routes/ASH-01/versions',
        get: '/dispatch/routes',
    });
    await expect(routeRow).toContainText('v2 ·');
    const stored = await owner.request('GET', `/api/v1/tenants/${tenant}/dispatch/routes/ASH-01`);
    expect(stored.status).toBe(200);
    expect(stored.body.versions.length).toBe(2);
    expect(stored.body.versions[0].version).toBe(2);
    expect(stored.body.versions[0].stops.map((stop) => stop.defaultBags)).toEqual([10, 5]);
    expect(stored.body.versions[1].effectiveTo).toBe(today);
    expect(pageErrors).toEqual([]);
});

test('Credit terms, credit notes and write-offs update the debtor balance', async ({ page }) => {
    const { tenant, ownerLogin, owner } = await onboard('receivables');
    const supervisor = await addUser(owner, tenant, 'Yaw Mensah', `supervisor@${tenant}.local`, 'supervisor');
    const qa = await addUser(owner, tenant, 'Auntie Akos', `qa@${tenant}.local`, 'qa');
    const accountant = await addUser(
        owner,
        tenant,
        'Comfort Boateng',
        `accountant@${tenant}.local`,
        'accountant',
    );
    const today = new Date().toISOString().slice(0, 10);
    for (const [code, name] of [
        ['C-001', 'Maame Serwaa Provisions'],
        ['C-002', 'Golden Spoon Chop Bar'],
    ]) {
        const customer = await owner.request('POST', `/api/v1/tenants/${tenant}/dispatch/customers`, {
            code,
            name,
            area: 'Ashaiman',
            phone: '0244000001',
            type: 'Retailer',
            tier: 'Retail',
            creditLimitMinor: 20000,
            creditDays: 7,
        });
        expect(customer.status, JSON.stringify(customer.body)).toBe(201);
    }
    const vehicle = await owner.request('POST', `/api/v1/tenants/${tenant}/dispatch/vehicles`, {
        plate: 'GT-4521-24',
        type: 'Tricycle',
        capacityBags: 320,
    });
    expect(vehicle.status).toBe(201);
    const rider = await owner.request('POST', `/api/v1/tenants/${tenant}/dispatch/riders`, {
        code: 'R-01',
        name: 'Musah Ibrahim',
        phone: '0244000002',
    });
    expect(rider.status).toBe(201);
    const route = await owner.request('POST', `/api/v1/tenants/${tenant}/dispatch/routes`, {
        name: 'ASH-01',
        weekday: 'Tuesday',
        riderCode: 'R-01',
        vehiclePlate: 'GT-4521-24',
        effectiveFrom: today,
        stops: [
            { customerCode: 'C-001', defaultBags: 12 },
            { customerCode: 'C-002', defaultBags: 8 },
        ],
    });
    expect(route.status, JSON.stringify(route.body)).toBe(201);
    await releaseBatch(supervisor, qa, tenant, { runNo: 'R-9601', batchCode: 'B-9601' });
    const loadOut = await supervisor.request('POST', `/api/v1/tenants/${tenant}/dispatch/load-outs`, {
        tripNo: 'T-9601',
        businessDate: today,
        routeName: 'ASH-01',
        productSku: 'SACHET-BAG',
        stops: [
            { seq: 1, customerCode: 'C-001', plannedBags: 12, creditBags: 0, creditRequestBags: 12 },
            { seq: 2, customerCode: 'C-002', plannedBags: 8, creditBags: 0, creditRequestBags: 0 },
        ],
    });
    expect(loadOut.status, JSON.stringify(loadOut.body)).toBe(201);
    const confirmed = await supervisor.request(
        'POST',
        `/api/v1/tenants/${tenant}/dispatch/load-outs/T-9601/confirm`,
    );
    expect(confirmed.status, JSON.stringify(confirmed.body)).toBe(200);
    const loaded = await supervisor.request('GET', `/api/v1/tenants/${tenant}/dispatch/load-outs/T-9601`);
    expect(loaded.status).toBe(200);
    expect(loaded.body.stops[0].creditBags).toBe(12);
    expect(loaded.body.stops[0].creditMinor).toBe(14400);
    for (const allocation of [
        { bags: 12, seq: 1, customer: 'C-001', documents: 'SR-9601-1', value: 14400 },
        { bags: 8, seq: 2, customer: 'C-002', documents: 'SR-9601-2', value: 9600 },
    ]) {
        const recorded = await supervisor.request(
            'POST',
            `/api/v1/tenants/${tenant}/production/batches/B-9601/allocations`,
            {
                kind: 'delivered',
                bags: allocation.bags,
                tripNo: 'T-9601',
                stopSeq: allocation.seq,
                customerCode: allocation.customer,
                documents: allocation.documents,
                valueMinor: allocation.value,
                occurredOn: today,
            },
        );
        expect(recorded.status, JSON.stringify(recorded.body)).toBe(201);
    }
    const settled = await supervisor.request(
        'POST',
        `/api/v1/tenants/${tenant}/settlement/trips/T-9601/post`,
        {
            stops: [
                {
                    seq: 1,
                    outcome: 'served',
                    deliveredBags: 12,
                    returnedBags: 0,
                    cashMinor: 0,
                    momoMinor: 0,
                    creditMinor: 14400,
                },
                {
                    seq: 2,
                    outcome: 'served',
                    deliveredBags: 8,
                    returnedBags: 0,
                    cashMinor: 9600,
                    momoMinor: 0,
                    creditMinor: 0,
                },
            ],
        },
    );
    expect(settled.status, JSON.stringify(settled.body)).toBe(201);
    const invoices = await supervisor.request('GET', `/api/v1/tenants/${tenant}/sales/documents?docType=invoice`);
    expect(invoices.status).toBe(200);
    expect(invoices.body.items.length).toBe(1);
    const invoiceDocNo = invoices.body.items[0].docNo;
    expect(invoices.body.items[0].totalMinor).toBe(14400);
    const pageErrors = [];
    page.on('pageerror', (error) => pageErrors.push(error.message));

    await signInUi(page, tenant, ownerLogin);
    await openRail(page, 'Customers', { setup: true });
    const limitForm = await openDetails(page, 'Set a credit limit');
    await limitForm.getByLabel('Customer', { exact: true }).selectOption('Maame Serwaa Provisions');
    await limitForm.getByLabel('New limit · GH¢', { exact: true }).fill('300');
    await limitForm.getByLabel('Terms · days', { exact: true }).fill('7');
    await limitForm.getByLabel('Effective from', { exact: true }).fill(today);
    await limitForm.getByLabel('Note', { exact: true }).fill('limit review');
    await submitAndWait(page, limitForm.getByRole('button', { name: 'Set the limit' }), {
        post: '/configuration/credit-terms',
        get: '/configuration/credit-terms',
    });
    const termsPanel = panelByTitle(page, 'Credit terms');
    const termsRow = termsPanel.locator('tr', { hasText: 'Maame Serwaa Provisions' });
    await expect(termsRow).toContainText('300.00');
    await expect(termsRow).toContainText('limit review');
    const terms = await owner.request(
        'GET',
        `/api/v1/tenants/${tenant}/configuration/credit-terms?customer=Maame%20Serwaa%20Provisions`,
    );
    expect(terms.status).toBe(200);
    expect(terms.body.items[0].limitMinor).toBe(30000);
    expect(terms.body.items[0].days).toBe(7);
    expect(terms.body.items[0].note).toBe('limit review');

    await page.getByRole('button', { name: 'Sign out' }).click();
    await expect(page.locator('input[name="login"]')).toBeVisible();
    await signInUi(page, tenant, `accountant@${tenant}.local`);
    await openRail(page, 'Debtors');
    const debtorsPanel = panelByTitle(page, 'Debtors');
    const debtorRow = debtorsPanel.locator('tr', { hasText: 'Maame Serwaa Provisions' });
    await expect(debtorRow).toContainText('144.00');
    const creditNoteForm = await openDetails(page, 'Record a credit note');
    await creditNoteForm.getByLabel('Invoice', { exact: true }).selectOption(invoiceDocNo);
    await creditNoteForm.getByLabel('Bags', { exact: true }).fill('2');
    await creditNoteForm.getByLabel('Date', { exact: true }).fill(today);
    await creditNoteForm.getByLabel('Reason', { exact: true }).fill('Torn bags');
    await creditNoteForm.getByLabel('Note', { exact: true }).fill('Customer returned 2 bags');
    await submitAndWait(page, creditNoteForm.getByRole('button', { name: 'Post the credit note' }), {
        post: '/credit-notes',
        get: '/receivables/debtors',
    });
    await expect(debtorRow).toContainText('120.00');
    const creditNote = await accountant.request('GET', `/api/v1/tenants/${tenant}/credit-notes/CN-0001`);
    expect(creditNote.status).toBe(200);
    expect(creditNote.body.bags).toBe(2);
    expect(creditNote.body.creditNoteTotalMinor).toBe(2400);
    expect(creditNote.body.invoiceDocNo).toBe(invoiceDocNo);
    const afterCredit = await accountant.request('GET', `/api/v1/tenants/${tenant}/receivables/debtors`);
    expect(afterCredit.body.rows[0].balanceMinor).toBe(12000);

    await page.getByRole('button', { name: 'Sign out' }).click();
    await expect(page.locator('input[name="login"]')).toBeVisible();
    await signInUi(page, tenant, ownerLogin);
    await openRail(page, 'Debtors');
    const ownerDebtors = panelByTitle(page, 'Debtors');
    const ownerDebtorRow = ownerDebtors.locator('tr', { hasText: 'Maame Serwaa Provisions' });
    await expect(ownerDebtorRow).toContainText('120.00');
    const writeOffForm = await openDetails(page, 'Record a write-off');
    await writeOffForm.getByLabel('Invoice', { exact: true }).selectOption(invoiceDocNo);
    await writeOffForm.getByLabel('Amount · GH¢', { exact: true }).fill('20');
    await writeOffForm.getByLabel('Date', { exact: true }).fill(today);
    await writeOffForm.getByLabel('Reason', { exact: true }).fill('Uncollectible balance');
    await writeOffForm.getByLabel('Note', { exact: true }).fill('Owner approved');
    await submitAndWait(page, writeOffForm.getByRole('button', { name: 'Post the write-off' }), {
        post: '/receivables/write-offs',
        get: '/receivables/debtors',
    });
    await expect(ownerDebtorRow).toContainText('100.00');
    const writeOffsPanel = panelByTitle(page, 'Write-offs');
    const writeOffRow = writeOffsPanel.locator('tr', { hasText: 'WO-0001' });
    await expect(writeOffRow).toContainText('Uncollectible balance');
    await expect(writeOffRow).toContainText('20.00');
    const writeOff = await owner.request('GET', `/api/v1/tenants/${tenant}/receivables/write-offs/WO-0001`);
    expect(writeOff.status).toBe(200);
    expect(writeOff.body.amountMinor).toBe(2000);
    expect(writeOff.body.outstandingAfterMinor).toBe(10000);
    expect(pageErrors).toEqual([]);
});

test('Production rate cards price run cost lines and reject reasons relabel', async ({ page }) => {
    const { tenant, ownerLogin, owner } = await onboard('factorycfg');
    await addUser(owner, tenant, 'Yaw Mensah', `supervisor@${tenant}.local`, 'supervisor');
    const today = new Date().toISOString().slice(0, 10);
    const pageErrors = [];
    page.on('pageerror', (error) => pageErrors.push(error.message));

    await signInUi(page, tenant, ownerLogin);
    await openRail(page, 'Production');
    const rateCardsPanel = panelByTitle(page, 'Rate cards');
    const rateCardForm = await openDetails(page, 'Record a rate card');
    await rateCardForm.getByLabel('Code', { exact: true }).fill('ECG-KWH');
    await rateCardForm.getByLabel('Unit', { exact: true }).fill('kWh');
    await rateCardForm.getByLabel('Rate · GH¢', { exact: true }).fill('1.40');
    await rateCardForm.getByLabel('Currency', { exact: true }).fill('GHS');
    await rateCardForm.getByLabel('Effective from', { exact: true }).fill(today);
    await submitAndWait(page, rateCardForm.getByRole('button', { name: 'Record the rate card' }), {
        post: '/configuration/rate-cards',
        get: '/configuration/rate-cards',
    });
    const rateCardRow = rateCardsPanel.locator('tr', { hasText: 'ECG-KWH' });
    await expect(rateCardRow).toContainText('kWh');
    await expect(rateCardRow).toContainText('1.40');
    await expect(rateCardRow).toContainText('GHS');
    const rateCards = await owner.request('GET', `/api/v1/tenants/${tenant}/configuration/rate-cards`);
    expect(rateCards.status).toBe(200);
    expect(rateCards.body.items[0].code).toBe('ECG-KWH');
    expect(rateCards.body.items[0].rateMinor).toBe(140);

    await page.getByRole('button', { name: 'Sign out' }).click();
    await expect(page.locator('input[name="login"]')).toBeVisible();
    await signInUi(page, tenant, `supervisor@${tenant}.local`);
    await openRail(page, 'Production');
    const reasonsPanel = panelByTitle(page, 'Reject reasons');
    const sealRow = reasonsPanel.locator('tr', { hasText: 'seal_leak' });
    const labelInput = sealRow.getByLabel('Label for seal_leak', { exact: true });
    await labelInput.fill('Seal leak (verified)');
    await submitAndWait(page, sealRow.getByRole('button', { name: 'Save' }), {
        method: 'PUT',
        post: '/production/reject-reasons/seal_leak',
        get: '/production/reject-reasons',
    });
    await expect(reasonsPanel.getByLabel('Label for seal_leak', { exact: true }))
        .toHaveValue('Seal leak (verified)');
    const reasons = await owner.request('GET', `/api/v1/tenants/${tenant}/production/reject-reasons`);
    expect(reasons.status).toBe(200);
    expect(reasons.body.items.find((item) => item.code === 'seal_leak').label)
        .toBe('Seal leak (verified)');

    const supervisor = await signInApi(tenant, `supervisor@${tenant}.local`);
    const created = await supervisor.request('POST', `/api/v1/tenants/${tenant}/production/runs`, {
        runNo: 'R-9701',
        batchCode: 'B-9701',
        businessDate: today,
        machine: 'M-01',
        shift: 'A',
        operator: 'Yaw Mensah',
        productSku: 'SACHET-BAG',
        waterSource: 'borehole',
        bagsProduced: 100,
        bagsRejected: 4,
        rejects: [{ code: 'seal_leak', bags: 4 }],
    });
    expect(created.status, JSON.stringify(created.body)).toBe(201);
    const costLine = await supervisor.request(
        'POST',
        `/api/v1/tenants/${tenant}/production/runs/R-9701/cost-lines`,
        { kind: 'electricity', quantity: 100, rateCardCode: 'ECG-KWH' },
    );
    expect(costLine.status, JSON.stringify(costLine.body)).toBe(201);
    const run = await supervisor.request('GET', `/api/v1/tenants/${tenant}/production/runs/R-9701`);
    expect(run.status).toBe(200);
    expect(run.body.totalCostMinor).toBe(14000);
    expect(run.body.costLines.some((line) => line.rateCardCode === 'ECG-KWH')).toBe(true);
    expect(pageErrors).toEqual([]);
});

test('Roles screen creates a custom bundle, toggles grants and assigns members', async ({ page }) => {
    const { tenant, ownerLogin, owner } = await onboard('roles');
    const reader = await owner.request('POST', `/api/v1/tenants/${tenant}/access/users`, {
        name: 'Batch Reader',
        login: `reader@${tenant}.local`,
        password: PASSWORD,
    });
    expect(reader.status, JSON.stringify(reader.body)).toBe(201);
    const pageErrors = [];
    page.on('pageerror', (error) => pageErrors.push(error.message));

    await signInUi(page, tenant, ownerLogin);
    await openRail(page, 'Roles', { setup: true });
    const roleForm = await openDetails(page, 'Create a custom role');
    await roleForm.getByLabel('Name', { exact: true }).fill('batch-reader');
    await roleForm.getByLabel('Description', { exact: true }).fill('Reads batch lineage');
    await submitAndWait(page, roleForm.getByRole('button', { name: 'Create the role' }), {
        post: '/access/roles',
        get: '/access/roles',
    });
    const rolesPanel = panelByTitle(page, 'Roles');
    const roleRow = rolesPanel.locator('tr', { hasText: 'batch-reader' });
    await expect(roleRow).toContainText('Reads batch lineage');
    await roleRow.getByRole('button', { name: 'Open' }).click();
    const host = page.locator('.statement-host');
    await expect(host.locator('.panel-title', { hasText: 'batch-reader' })).toBeVisible();
    await expect(host).toContainText('Custom · 0 grants');

    const grantPut = page.waitForResponse((response) => response.request().method() === 'PUT'
        && response.url().includes('/access/roles/batch-reader/grants/Production.Batches.Read'));
    await host.locator('label.check-row', { hasText: 'Production · Batches · read' })
        .locator('input[type="checkbox"]')
        .check();
    expect((await grantPut).status()).toBe(200);
    await expect(host).toContainText('Custom · 1 grant');

    const userSelect = host.getByLabel('User', { exact: true });
    await userSelect.selectOption(String(reader.body.id));
    const memberPut = page.waitForResponse((response) => response.request().method() === 'PUT'
        && response.url().includes(`/access/roles/batch-reader/members/${reader.body.id}`));
    await host.getByRole('button', { name: 'Assign' }).click();
    expect((await memberPut).status()).toBe(200);
    await expect(host).toContainText('Batch Reader');

    const stored = await owner.request('GET', `/api/v1/tenants/${tenant}/access/roles`);
    expect(stored.status).toBe(200);
    const custom = stored.body.roles.find((role) => role.name === 'batch-reader');
    expect(custom.grants).toContain('Production.Batches.Read');
    expect(custom.members.map((member) => member.id)).toContain(reader.body.id);

    const memberDelete = page.waitForResponse((response) => response.request().method() === 'DELETE'
        && response.url().includes(`/access/roles/batch-reader/members/${reader.body.id}`));
    await host.getByRole('button', { name: 'Remove' }).click();
    expect((await memberDelete).status()).toBe(200);
    await expect(host).toContainText('No member assigned');
    const afterRemove = await owner.request('GET', `/api/v1/tenants/${tenant}/access/roles`);
    const updated = afterRemove.body.roles.find((role) => role.name === 'batch-reader');
    expect(updated.members.length).toBe(0);
    expect(pageErrors).toEqual([]);
});

test('Trial balance sign-off prepares as accountant and approves as owner after period close', async ({ page }) => {
    const { tenant, ownerLogin, owner } = await onboard('signofftb');
    await loadFixtureDay(owner, tenant);
    const accountant = await addUser(
        owner,
        tenant,
        'Comfort Boateng',
        `accountant@${tenant}.local`,
        'accountant',
    );
    const now = new Date();
    const year = now.getUTCFullYear();
    const monthIndex = now.getUTCMonth();
    const month = `${year}-${String(monthIndex + 1).padStart(2, '0')}`;
    const daysInMonth = new Date(Date.UTC(year, monthIndex + 1, 0)).getUTCDate();
    for (let day = 1; day <= daysInMonth; day += 1) {
        const date = `${month}-${String(day).padStart(2, '0')}`;
        const closed = await owner.request(
            'POST',
            `/api/v1/tenants/${tenant}/close/day-close/${date}/close`,
        );
        expect(closed.status, `close ${date} ${JSON.stringify(closed.body)}`).toBe(200);
    }
    const monthStart = `${month}-01`;
    const monthEnd = `${month}-${String(daysInMonth).padStart(2, '0')}`;
    const accounts = await accountant.request('GET', `/api/v1/tenants/${tenant}/money/accounts`);
    expect(accounts.status).toBe(200);
    for (const account of accounts.body.accounts.filter((item) => item.kind !== 'bank')) {
        const reconciled = await accountant.request(
            'POST',
            `/api/v1/tenants/${tenant}/money/reconciliations`,
            {
                accountCode: account.code,
                periodStart: monthStart,
                periodEnd: monthEnd,
                countedMinor: account.balanceMinor,
            },
        );
        if (reconciled.status === 409
            && String(reconciled.body?.error ?? '').includes('period overlaps')) {
            // The loaded fixture day already carries this account's count.
            continue;
        }
        expect(reconciled.status, JSON.stringify(reconciled.body)).toBe(201);
    }
    const filed = await accountant.request('POST', `/api/v1/tenants/${tenant}/tax/return/file`, { period: month });
    expect(filed.status, JSON.stringify(filed.body)).toBe(201);
    const periodClosed = await owner.request(
        'POST',
        `/api/v1/tenants/${tenant}/close/period/close?month=${encodeURIComponent(month)}`,
    );
    expect(periodClosed.status, JSON.stringify(periodClosed.body)).toBe(200);
    expect(periodClosed.body.status).toBe('closed');
    const pageErrors = [];
    page.on('pageerror', (error) => pageErrors.push(error.message));

    await signInUi(page, tenant, `accountant@${tenant}.local`);
    await openRail(page, 'Reports');
    const signOff = panelByTitle(page, 'Trial balance sign-off');
    await expect(signOff).toContainText('Not raised');
    const prepare = signOff.getByRole('button', { name: 'Prepare sign-off' });
    await expect(prepare).toBeVisible();
    await submitAndWait(page, prepare, {
        post: '/close/signatures/prepare',
        get: '/reports?date=',
    });
    await expect(signOff).toContainText('Awaiting owner approval');
    await expect(signOff).toContainText('Comfort Boateng');
    await expect(signOff.getByRole('button', { name: 'Approve sign-off' })).toHaveCount(0);

    await page.getByRole('button', { name: 'Sign out' }).click();
    await expect(page.locator('input[name="login"]')).toBeVisible();
    await signInUi(page, tenant, ownerLogin);
    await openRail(page, 'Reports');
    const ownerSignOff = panelByTitle(page, 'Trial balance sign-off');
    const approve = ownerSignOff.getByRole('button', { name: 'Approve sign-off' });
    await expect(approve).toBeVisible();
    await submitAndWait(page, approve, {
        post: '/close/signatures/approve',
        get: '/reports?date=',
    });
    await expect(ownerSignOff).toContainText('Signed off');
    await expect(ownerSignOff).toContainText('Kojo Action');
    await expect(ownerSignOff.locator('tr', { hasText: 'prepared' })).toContainText('Comfort Boateng');
    await expect(ownerSignOff.locator('tr', { hasText: 'approved' })).toContainText('Kojo Action');
    const signatures = await owner.request(
        'GET',
        `/api/v1/tenants/${tenant}/close/signatures?kind=trial_balance&month=${month}`,
    );
    expect(signatures.status).toBe(200);
    expect(signatures.body.signedOff).toBe(true);
    expect(signatures.body.history.length).toBe(2);
    expect(pageErrors).toEqual([]);
});

test('Product lines screen changes a product line and a product', async ({ page }) => {
    const { tenant, ownerLogin, owner } = await onboard('prodchange');
    const pageErrors = [];
    page.on('pageerror', (error) => pageErrors.push(error.message));

    await signInUi(page, tenant, ownerLogin);
    await openRail(page, 'Product lines', { setup: true });
    const linesPanel = panelByTitle(page, 'Product lines');
    const changeLine = await openDetails(page, 'Change a product line');
    await changeLine.getByLabel('Line', { exact: true }).selectOption('sachet');
    await changeLine.getByLabel('Atomic unit', { exact: true }).fill('bag');
    await changeLine.getByLabel('Units per sellable', { exact: true }).fill('30');
    await changeLine.getByLabel('Unit volume · mL', { exact: true }).fill('500');
    await submitAndWait(page, changeLine.getByRole('button', { name: 'Change the line' }), {
        method: 'PUT',
        post: '/configuration/product-lines/sachet',
        get: '/configuration/product-lines',
    });
    await expect(linesPanel.locator('tr', { hasText: 'sachet' })).toContainText('bag');
    const line = await owner.request('GET', `/api/v1/tenants/${tenant}/configuration/product-lines/sachet`);
    expect(line.status).toBe(200);
    expect(line.body.atomicUnit).toBe('bag');
    expect(line.body.unitsPerSellable).toBe(30);

    const productsPanel = panelByTitle(page, 'Products');
    const changeProduct = await openDetails(page, 'Change a product');
    await changeProduct.getByLabel('Product', { exact: true }).selectOption('SACHET-BAG');
    await changeProduct.getByLabel('Name', { exact: true }).fill('Sachet water 500 ml × 30 · revised');
    await changeProduct.getByLabel('Volume · mL', { exact: true }).fill('15000');
    await changeProduct.getByLabel('Shelf life · days', { exact: true }).fill('45');
    await submitAndWait(page, changeProduct.getByRole('button', { name: 'Change the product' }), {
        method: 'PUT',
        post: '/configuration/products/SACHET-BAG',
        get: '/configuration/products',
    });
    const productRow = productsPanel.locator('tr', { hasText: 'SACHET-BAG' });
    await expect(productRow).toContainText('Sachet water 500 ml × 30 · revised');
    await expect(productRow).toContainText('45');
    const product = await owner.request('GET', `/api/v1/tenants/${tenant}/configuration/products/SACHET-BAG`);
    expect(product.status).toBe(200);
    expect(product.body.name).toBe('Sachet water 500 ml × 30 · revised');
    expect(product.body.shelfLifeDays).toBe(45);
    expect(pageErrors).toEqual([]);
});

test('Retention purge gate and tenant backup export are reachable from setup screens', async ({ page }) => {
    const { tenant, ownerLogin, owner } = await onboard('retentiongate');
    const today = new Date().toISOString().slice(0, 10);
    const register = await owner.request('GET', `/api/v1/tenants/${tenant}/configuration/retention`);
    expect(register.status).toBe(200);
    for (const item of register.body.classes) {
        const configured = await owner.request('POST', `/api/v1/tenants/${tenant}/configuration/retention`, {
            recordClass: item.recordClass,
            periodMonths: 72,
            effectiveFrom: today,
            authority: 'Ghana FDA',
            note: 'class retention',
        });
        expect([200, 201], JSON.stringify(configured.body)).toContain(configured.status);
    }
    const pageErrors = [];
    page.on('pageerror', (error) => pageErrors.push(error.message));

    await signInUi(page, tenant, ownerLogin);
    await openRail(page, 'Retention', { setup: true });
    const purgeResponse = page.waitForResponse((response) => response.request().method() === 'POST'
        && response.url().includes('/retention/purge'));
    await page.getByRole('button', { name: 'Check purge' }).click();
    expect((await purgeResponse).status()).toBe(200);
    const purgeGate = panelByTitle(page, 'Purge gate');
    await expect(purgeGate).toContainText('Ready');
    await expect(purgeGate.locator('tbody tr')).toHaveCount(6);
    await expect(purgeGate.locator('tbody tr').first()).toContainText('Dec 2020');
    const purge = await owner.request('POST', `/api/v1/tenants/${tenant}/retention/purge`);
    expect(purge.status).toBe(200);
    expect(purge.body.blocked).toBe(false);
    expect(purge.body.classes.every((item) => item.cutoffDate)).toBe(true);

    await openRail(page, 'Shop settings', { setup: true });
    const exportLink = page.getByRole('link', { name: 'Export backup' });
    await expect(exportLink).toBeVisible();
    expect(await exportLink.getAttribute('href')).toContain('/backup/export');
    const exported = await owner.request('GET', `/api/v1/tenants/${tenant}/backup/export`);
    expect(exported.status).toBe(200);
    expect(exported.body.format).toBe(2);
    expect(exported.body.tables.length).toBeGreaterThan(0);
    expect(exported.body.checksum).toBeTruthy();
    expect(pageErrors).toEqual([]);
});

test('Opening balances post, refuse a date mismatch and lock go-live from the Setup rail', async ({ page }) => {
    const { tenant, ownerLogin, owner } = await onboard('opening');
    const pageErrors = [];
    page.on('pageerror', (error) => pageErrors.push(error.message));

    await signInUi(page, tenant, ownerLogin);
    await openRail(page, 'Opening balances', { setup: true });
    await expect(page.locator('.stat-card', { hasText: 'Opening documents' })).toContainText('0');
    await expect(page.locator('.stat-card', { hasText: 'Go-live date' })).toContainText('—');
    await expect(page.locator('.state-chip', { hasText: 'Go-live · open' })).toBeVisible();

    const debtForm = await openDetails(page, 'Record opening customer debt');
    await debtForm.getByLabel('Business date', { exact: true }).fill('2026-12-01');
    await debtForm.getByLabel('Customer code', { exact: true }).fill('C-001');
    await debtForm.getByLabel('Customer name', { exact: true }).fill('Maame Serwaa Provisions');
    await debtForm.getByLabel('Amount · GH¢', { exact: true }).fill('144');
    await debtForm.getByLabel('Due date', { exact: true }).fill('2026-12-08');
    await debtForm.getByLabel('Evidence', { exact: true }).fill('Notebook page 4');
    await submitAndWait(page, debtForm.getByRole('button', { name: 'Post customer debt' }), {
        post: '/opening/customer-debt',
        get: '/opening',
    });
    const documentsPanel = panelByTitle(page, 'Opening documents');
    const debtRow = documentsPanel.locator('tbody tr', { hasText: 'OB-CUST-0001' });
    await expect(debtRow).toContainText('Customer debt');
    await expect(debtRow).toContainText('Maame Serwaa Provisions');
    await expect(debtRow).toContainText('144.00');
    await expect(page.locator('.stat-card', { hasText: 'Go-live date' })).toContainText('1 Dec 2026');

    const supplierForm = await openDetails(page, 'Record an opening supplier balance');
    await supplierForm.getByLabel('Business date', { exact: true }).fill('2026-12-02');
    await supplierForm.getByLabel('Supplier code', { exact: true }).fill('SUP-001');
    await supplierForm.getByLabel('Supplier name', { exact: true }).fill('PolyPack Ghana');
    await supplierForm.getByLabel('Amount · GH¢', { exact: true }).fill('2304');
    await supplierForm.getByLabel('Due date', { exact: true }).fill('2026-12-08');
    await supplierForm.getByLabel('Evidence', { exact: true }).fill('Invoice FB-8841');
    const mismatchResponse = page.waitForResponse((response) => response.request().method() === 'POST'
        && response.url().includes('/opening/supplier-balance'));
    await supplierForm.getByRole('button', { name: 'Post supplier balance' }).click();
    expect((await mismatchResponse).status()).toBe(422);
    await expect(page.locator('.screen-feedback')).toBeVisible();
    await expect(page.locator('.screen-feedback')).toContainText('Opening · date mismatch');

    await supplierForm.getByLabel('Business date', { exact: true }).fill('2026-12-01');
    await submitAndWait(page, supplierForm.getByRole('button', { name: 'Post supplier balance' }), {
        post: '/opening/supplier-balance',
        get: '/opening',
    });
    await expect(documentsPanel.locator('tbody tr', { hasText: 'Supplier balance' }))
        .toContainText('PolyPack Ghana');
    await expect(documentsPanel.locator('tbody tr', { hasText: 'Supplier balance' }))
        .toContainText('2,304.00');

    const cashForm = await openDetails(page, 'Record opening cash');
    await cashForm.getByLabel('Account code', { exact: true }).fill('cash');
    await cashForm.getByLabel('Account kind', { exact: true }).selectOption('cash');
    await cashForm.getByLabel('Amount · GH¢', { exact: true }).fill('500');
    await cashForm.getByLabel('Evidence', { exact: true }).fill('Physical cash count');
    await submitAndWait(page, cashForm.getByRole('button', { name: 'Post opening cash' }), {
        post: '/opening/cash',
        get: '/opening',
    });
    const cashRow = documentsPanel.locator('tbody tr', { hasText: 'Cash box' });
    await expect(cashRow).toContainText('Cash');
    await expect(cashRow).toContainText('500.00');

    const goodsForm = await openDetails(page, 'Record opening finished goods');
    await goodsForm.getByLabel('Batch code', { exact: true }).fill('B-OPEN-01');
    await goodsForm.getByLabel('Product SKU', { exact: true }).fill('SACHET-BAG');
    await goodsForm.getByLabel('Product name', { exact: true }).fill('Sachet water · bag');
    await goodsForm.getByLabel('Good bags', { exact: true }).fill('120');
    await goodsForm.getByLabel('Cost per good bag · GH¢', { exact: true }).fill('6');
    await goodsForm.getByLabel('Expiry date', { exact: true }).fill('2027-06-30');
    await goodsForm.getByLabel('Evidence', { exact: true }).fill('Opening stock count sheet');
    await submitAndWait(page, goodsForm.getByRole('button', { name: 'Post finished goods' }), {
        post: '/opening/finished-goods',
        get: '/opening',
    });
    const goodsRow = documentsPanel.locator('tbody tr', { hasText: 'B-OPEN-01' });
    await expect(goodsRow).toContainText('Finished goods');
    await expect(goodsRow).toContainText('120');
    await expect(goodsRow).toContainText('720.00');

    const summary = await owner.request('GET', `/api/v1/tenants/${tenant}/opening`);
    expect(summary.status).toBe(200);
    expect(summary.body.goLiveDate).toBe('2026-12-01');
    expect(summary.body.locked).toBe(false);
    expect(summary.body.count).toBe(4);
    expect(summary.body.amountMinor).toBe(14400 + 230400 + 50000 + 72000);
    expect(summary.body.documents.map((doc) => doc.openingNo)).toEqual([
        'OB-CUST-0001', 'OB-SUP-0002', 'OB-CASH-0003', 'OB-STK-0004',
    ]);

    const lockForm = await openDetails(page, 'Lock the go-live date');
    await lockForm.getByLabel('Evidence', { exact: true }).fill('Go-live checklist signed');
    const lockResponse = page.waitForResponse((response) => response.request().method() === 'POST'
        && response.url().includes('/opening/lock'));
    const refreshAfterLock = page.waitForResponse((response) => response.request().method() === 'GET'
        && response.url().includes('/opening') && response.status() === 200);
    await lockForm.getByRole('button', { name: 'Lock go-live' }).click();
    expect((await lockResponse).status()).toBe(200);
    await refreshAfterLock;
    await expect(page.locator('.state-chip', { hasText: 'Go-live · locked' })).toBeVisible();
    const lockPanel = panelByTitle(page, 'Go-live lock');
    await expect(lockPanel).toContainText('Locked');
    await expect(lockPanel).toContainText('Kojo Action');
    await expect(page.getByRole('button', { name: 'Post customer debt' })).toHaveCount(0);

    const locked = await owner.request('GET', `/api/v1/tenants/${tenant}/opening`);
    expect(locked.body.locked).toBe(true);
    expect(locked.body.lockedBy).toBe('Kojo Action');
    const afterLock = await owner.request('POST', `/api/v1/tenants/${tenant}/opening/cash`, {
        businessDate: '2026-12-01',
        accountCode: 'cash',
        amountMinor: 100,
        evidence: 'late count',
    });
    expect(afterLock.status).toBe(409);
    expect(afterLock.body.error).toBe('Opening · already locked');
    expect(pageErrors).toEqual([]);
});

test('Payroll adds staff, pays an advance, posts a two-line run and refuses a duplicate period', async ({ page }) => {
    const { tenant, ownerLogin, owner } = await onboard('payroll');
    const pageErrors = [];
    page.on('pageerror', (error) => pageErrors.push(error.message));

    await signInUi(page, tenant, ownerLogin);
    await openRail(page, 'Payroll');
    await expect(page.locator('.header-title')).toHaveText('Payroll');
    await expect(page.locator('.stat-card', { hasText: 'Staff on payroll' })).toContainText('0');
    await expect(page.locator('.stat-card', { hasText: 'Advances outstanding' })).toContainText('0.00');
    await expect(page.locator('.stat-card', { hasText: 'Net paid' })).toContainText('0.00');
    await expect(panelByTitle(page, 'Staff')).toContainText('No staff on payroll');
    await expect(panelByTitle(page, 'Payroll runs')).toContainText('No payroll runs');

    const addEmployee = async (code, name, basis, rate) => {
        const form = await openDetails(page, 'Add an employee');
        await form.getByLabel('Code', { exact: true }).fill(code);
        await form.getByLabel('Name', { exact: true }).fill(name);
        await form.getByLabel('Pay basis', { exact: true }).selectOption(basis);
        await form.getByLabel('Rate · GH¢', { exact: true }).fill(rate);
        await submitAndWait(page, form.getByRole('button', { name: 'Add employee' }), {
            post: '/payroll/employees',
            get: '/payroll/employees',
        });
    };
    await addEmployee('E-DAILY', 'Ama Packer', 'daily', '40');
    await addEmployee('E-MONTH', 'Yaw Supervisor', 'monthly', '800');
    const staffPanel = panelByTitle(page, 'Staff');
    const dailyRow = staffPanel.locator('tbody tr', { hasText: 'E-DAILY' });
    await expect(dailyRow).toContainText('Ama Packer');
    await expect(dailyRow).toContainText('Daily');
    await expect(dailyRow).toContainText('40.00');
    await expect(staffPanel.locator('tbody tr', { hasText: 'E-MONTH' })).toContainText('800.00');
    await expect(page.locator('.stat-card', { hasText: 'Staff on payroll' })).toContainText('2');

    const accounts = await owner.request('GET', `/api/v1/tenants/${tenant}/money/accounts`);
    expect(accounts.status).toBe(200);
    const payAccount = (accounts.body.accounts ?? [])[0]?.code;
    expect(payAccount, 'a money account exists').toBeTruthy();

    const advanceForm = await openDetails(page, 'Pay an advance');
    await advanceForm.getByLabel('Employee', { exact: true }).selectOption('E-DAILY');
    await advanceForm.getByLabel('Business date', { exact: true }).fill('2026-12-15');
    await advanceForm.getByLabel('Amount · GH¢', { exact: true }).fill('100');
    await advanceForm.getByLabel('Pay account', { exact: true }).selectOption(payAccount);
    await advanceForm.getByLabel('Evidence', { exact: true }).fill('signed advance slip');
    await submitAndWait(page, advanceForm.getByRole('button', { name: 'Post advance' }), {
        post: '/payroll/advances',
        get: '/payroll/advances',
    });
    const advanceRow = panelByTitle(page, 'Advances').locator('tbody tr', { hasText: 'ADV-0001' });
    await expect(advanceRow).toContainText('Ama Packer');
    await expect(advanceRow).toContainText('100.00');
    await expect(advanceRow).toContainText('signed advance slip');
    await expect(page.locator('.stat-card', { hasText: 'Advances outstanding' })).toContainText('100.00');

    const runForm = await openDetails(page, 'Post a run');
    await runForm.getByLabel('Run no', { exact: true }).fill('PAY-2026-12');
    await runForm.getByLabel('Period key', { exact: true }).fill('2026-12');
    await runForm.getByLabel('Business date', { exact: true }).fill('2026-12-31');
    await runForm.getByLabel('Pay account', { exact: true }).selectOption(payAccount);
    await runForm.getByLabel('Note', { exact: true }).fill('December payroll');
    const lines = runForm.locator('.inline-row');
    await lines.nth(0).getByLabel('Employee', { exact: true }).selectOption('E-DAILY');
    await lines.nth(0).getByLabel('Days worked', { exact: true }).fill('5');
    await lines.nth(0).getByLabel('Advance repayment · GH¢', { exact: true }).fill('50');
    await lines.nth(0).getByLabel('Deductions', { exact: true }).fill('PAYE 20.00; SSNIT-EE 10.00');
    await lines.nth(0).getByLabel('Employer', { exact: true }).fill('SSNIT-ER 25.00');
    await runForm.getByRole('button', { name: 'Add line' }).click();
    await lines.nth(1).getByLabel('Employee', { exact: true }).selectOption('E-MONTH');
    await lines.nth(1).getByLabel('Gross override · GH¢', { exact: true }).fill('800');
    await lines.nth(1).getByLabel('Deductions', { exact: true }).fill('PAYE 100.00');
    await lines.nth(1).getByLabel('Employer', { exact: true }).fill('SSNIT-ER 50.00');
    await submitAndWait(page, runForm.getByRole('button', { name: 'Post run' }), {
        post: '/payroll/runs',
        get: '/payroll/runs',
    });
    const runRow = panelByTitle(page, 'Payroll runs').locator('tbody tr', { hasText: 'PAY-2026-12' });
    await expect(runRow).toContainText('2026-12');
    await expect(runRow).toContainText('1,000.00');
    await expect(runRow).toContainText('130.00');
    await expect(runRow).toContainText('50.00');
    await expect(runRow).toContainText('820.00');
    await expect(runRow).toContainText('75.00');
    await expect(runRow).toContainText('120.00');
    await expect(runRow).toContainText('Posted');
    await expect(page.locator('.stat-card', { hasText: 'Net paid' })).toContainText('820.00');
    await expect(page.locator('.stat-card', { hasText: 'Advances outstanding' })).toContainText('50.00');
    await expect(panelByTitle(page, 'Staff').locator('tbody tr', { hasText: 'E-DAILY' }))
        .toContainText('50.00');

    const runs = await owner.request('GET', `/api/v1/tenants/${tenant}/payroll/runs`);
    expect(runs.status).toBe(200);
    expect(runs.body.count).toBe(1);
    expect(runs.body.grossMinor).toBe(100000);
    expect(runs.body.netMinor).toBe(82000);
    const employees = await owner.request('GET', `/api/v1/tenants/${tenant}/payroll/employees`);
    expect(employees.body.items.find((item) => item.code === 'E-DAILY').advanceBalanceMinor).toBe(5000);

    const secondRun = await openDetails(page, 'Post a run');
    await secondRun.getByLabel('Run no', { exact: true }).fill('PAY-2026-12-B');
    await secondRun.getByLabel('Period key', { exact: true }).fill('2026-12');
    await secondRun.getByLabel('Business date', { exact: true }).fill('2026-12-31');
    await secondRun.getByLabel('Pay account', { exact: true }).selectOption(payAccount);
    const secondLine = secondRun.locator('.inline-row').nth(0);
    await secondLine.getByLabel('Employee', { exact: true }).selectOption('E-MONTH');
    await secondLine.getByLabel('Gross override · GH¢', { exact: true }).fill('800');
    const refusal = page.waitForResponse((response) => response.request().method() === 'POST'
        && response.url().includes('/payroll/runs'));
    await secondRun.getByRole('button', { name: 'Post run' }).click();
    expect((await refusal).status()).toBe(409);
    await expect(page.locator('.screen-feedback')).toBeVisible();
    await expect(page.locator('.screen-feedback')).toContainText('Payroll · already posted');
    expect(pageErrors).toEqual([]);
});

test('Consignments send, settle and return bags from the supervisor rail and never book stock as debtors', async ({ page }) => {
    const { tenant, owner } = await onboard('consign');
    const supervisorLogin = `supervisor@${unique('yaw')}.local`;
    const supervisor = await addUser(owner, tenant, 'Yaw Mensah', supervisorLogin, 'supervisor');
    const qa = await addUser(owner, tenant, 'Auntie Akos', `qa@${unique('qa')}.local`, 'qa');
    await releaseBatch(supervisor, qa, tenant, {
        runNo: 'R-9801', batchCode: 'B-CONS-01', bagsProduced: 100, bagsRejected: 4,
    });
    const today = new Date().toISOString().slice(0, 10);
    const pageErrors = [];
    page.on('pageerror', (error) => pageErrors.push(error.message));

    await signInUi(page, tenant, supervisorLogin);
    await openRail(page, 'Consignments');
    await expect(page.locator('.header-title')).toHaveText('Consignments');
    await expect(page.locator('.stat-card', { hasText: 'Bags out' })).toContainText('0');
    await expect(panelByTitle(page, 'Consignments')).toContainText('No consignments');
    await expect(panelByTitle(page, 'Aging')).toContainText('Nothing outstanding');

    const sendForm = await openDetails(page, 'Send bags on consignment');
    await sendForm.getByLabel('Business date', { exact: true }).fill(today);
    await sendForm.getByLabel('Customer code', { exact: true }).fill('C-CONS');
    await sendForm.getByLabel('Customer name', { exact: true }).fill('Adenta Distributor');
    await sendForm.getByLabel('Product SKU', { exact: true }).fill('SACHET-BAG');
    await sendForm.getByLabel('Batch code', { exact: true }).fill('B-CONS-01');
    await sendForm.getByLabel('Quantity · bags', { exact: true }).fill('20');
    await sendForm.getByLabel('Unit price · GH¢', { exact: true }).fill('12');
    await sendForm.getByLabel('Due days', { exact: true }).fill('9');
    await sendForm.getByLabel('Evidence', { exact: true }).fill('consignment note 01');
    await submitAndWait(page, sendForm.getByRole('button', { name: 'Send consignment' }), {
        post: '/consignments',
        get: '/consignments',
    });
    const listPanel = panelByTitle(page, 'Consignments');
    const row = listPanel.locator('tbody tr', { hasText: 'CON-0001' });
    await expect(row).toContainText('Adenta Distributor');
    await expect(row).toContainText('20');
    await expect(row).toContainText('240.00');
    await expect(row).toContainText('Open');
    await expect(page.locator('.stat-card', { hasText: 'Bags out' })).toContainText('20');
    await expect(page.locator('.stat-card', { hasText: 'Value outstanding' })).toContainText('240.00');
    await expect(panelByTitle(page, 'Aging')).toContainText('Current');

    const settleForm = await openDetails(page, 'Settle bags sold');
    await settleForm.getByLabel('Consignment', { exact: true }).selectOption('CON-0001');
    await settleForm.getByLabel('Business date', { exact: true }).fill(today);
    await settleForm.getByLabel('Quantity · bags', { exact: true }).fill('6');
    await settleForm.getByLabel('Evidence', { exact: true }).fill('6 bags sold');
    await submitAndWait(page, settleForm.getByRole('button', { name: 'Settle consignment' }), {
        post: '/consignments/CON-0001/settle',
        get: '/consignments',
    });
    await expect(row).toContainText('Part-settled');
    await expect(row).toContainText('168.00');
    const movements = panelByTitle(page, 'Movements');
    await expect(movements).toContainText('CON-0001-S1');
    await expect(movements).toContainText('6 bags sold');

    const returnForm = await openDetails(page, 'Return unsold bags');
    await returnForm.getByLabel('Consignment', { exact: true }).selectOption('CON-0001');
    await returnForm.getByLabel('Business date', { exact: true }).fill(today);
    await returnForm.getByLabel('Quantity · bags', { exact: true }).fill('4');
    await returnForm.getByLabel('Evidence', { exact: true }).fill('4 unsold returned');
    await submitAndWait(page, returnForm.getByRole('button', { name: 'Return bags' }), {
        post: '/consignments/CON-0001/return',
        get: '/consignments',
    });
    await expect(row).toContainText('120.00');
    await expect(page.locator('.stat-card', { hasText: 'Bags out' })).toContainText('10');
    await expect(page.locator('.stat-card', { hasText: 'Value outstanding' })).toContainText('120.00');
    await expect(movements).toContainText('4 unsold returned');

    const list = await supervisor.request('GET', `/api/v1/tenants/${tenant}/consignments`);
    expect(list.status).toBe(200);
    expect(list.body.total).toBe(1);
    expect(list.body.openQuantity).toBe(10);
    expect(list.body.valueOutstandingMinor).toBe(12000);
    const debtors = await owner.request('GET', `/api/v1/tenants/${tenant}/receivables/debtors?date=${today}`);
    expect(debtors.status).toBe(200);
    expect(debtors.body.totalOwedMinor).toBe(7200);
    expect(pageErrors).toEqual([]);
});

test('Returnables collect a bottle deposit, return part with a missing bottle, and never touch debtors', async ({ page }) => {
    const { tenant, owner } = await onboard('returns');
    const line = await owner.request('POST', `/api/v1/tenants/${tenant}/configuration/product-lines`, {
        code: 'dispenser19l', atomicUnit: 'bottle', unitsPerSellable: 1, unitVolumeMl: 19000, returnable: true,
    });
    expect(line.status, JSON.stringify(line.body)).toBe(201);
    const product = await owner.request('POST', `/api/v1/tenants/${tenant}/configuration/products`, {
        lineCode: 'dispenser19l', sku: 'DISP-19L', name: '19 L dispenser', volumeMl: 19000, shelfLifeDays: 180,
    });
    expect(product.status, JSON.stringify(product.body)).toBe(201);
    const accountantLogin = `accountant@${unique('comfort')}.local`;
    const accountant = await addUser(owner, tenant, 'Comfort Boateng', accountantLogin, 'accountant');
    const accounts = await accountant.request('GET', `/api/v1/tenants/${tenant}/money/accounts`);
    expect(accounts.status).toBe(200);
    const payAccount = (accounts.body.accounts ?? [])[0]?.code;
    expect(payAccount, 'a money account exists').toBeTruthy();
    const today = new Date().toISOString().slice(0, 10);
    const pageErrors = [];
    page.on('pageerror', (error) => pageErrors.push(error.message));

    await signInUi(page, tenant, accountantLogin);
    await openRail(page, 'Returnables');
    await expect(page.locator('.header-title')).toHaveText('Returnables');
    await expect(page.locator('.stat-card', { hasText: 'Containers with customers' })).toContainText('0');
    await expect(panelByTitle(page, 'Custody')).toContainText('No containers with customers');
    await expect(panelByTitle(page, 'Ledger')).toContainText('No returnable movements');

    const collectForm = await openDetails(page, 'Collect a container deposit');
    await collectForm.getByLabel('Business date', { exact: true }).fill(today);
    await collectForm.getByLabel('Customer code', { exact: true }).fill('C-10');
    await collectForm.getByLabel('Customer name', { exact: true }).fill('Ashaiman Lorry Station Kiosk #4');
    await collectForm.getByLabel('Product SKU', { exact: true }).fill('DISP-19L');
    await collectForm.getByLabel('Container kind', { exact: true }).fill('bottle');
    await collectForm.getByLabel('Quantity', { exact: true }).fill('10');
    await collectForm.getByLabel('Deposit · GH¢', { exact: true }).fill('500');
    await collectForm.getByLabel('Account code', { exact: true }).fill(payAccount);
    await collectForm.getByLabel('Reference', { exact: true }).fill('DEP-20-01');
    await collectForm.getByLabel('Evidence', { exact: true }).fill('10 bottles signed out');
    await submitAndWait(page, collectForm.getByRole('button', { name: 'Collect deposit' }), {
        post: '/returnables/deposits',
        get: '/returnables',
    });
    const custodyPanel = panelByTitle(page, 'Custody');
    const custodyRow = custodyPanel.locator('tbody tr', { hasText: 'Ashaiman Lorry Station Kiosk #4' });
    await expect(custodyRow).toContainText('19 L dispenser');
    await expect(custodyRow.locator('td').nth(2)).toHaveText('bottle');
    await expect(custodyRow.locator('td').nth(3)).toHaveText('10');
    await expect(custodyRow.locator('td').nth(4)).toHaveText('500.00');
    const ledgerPanel = panelByTitle(page, 'Ledger');
    const collectRow = ledgerPanel.locator('tbody tr', { hasText: 'RET-0001' });
    await expect(collectRow.locator('td').nth(1)).toHaveText('Collect');
    await expect(collectRow).toContainText('500.00');
    await expect(collectRow.locator('td').nth(10)).toHaveText('DEP-0001');
    await expect(page.locator('.stat-card', { hasText: 'Deposit held' })).toContainText('500.00');
    await expect(page.locator('.stat-card', { hasText: 'Containers with customers' })).toContainText('10');

    const returnForm = await openDetails(page, 'Return containers · refund or forfeit the deposit');
    await returnForm.getByLabel('Business date', { exact: true }).fill(today);
    await returnForm.getByLabel('Customer code', { exact: true }).fill('C-10');
    await returnForm.getByLabel('Product SKU', { exact: true }).fill('DISP-19L');
    await returnForm.getByLabel('Container kind', { exact: true }).fill('bottle');
    await returnForm.getByLabel('Quantity', { exact: true }).fill('6');
    await returnForm.getByLabel('Missing quantity', { exact: true }).fill('2');
    await returnForm.getByLabel('Refund · GH¢', { exact: true }).fill('300');
    await returnForm.getByLabel('Account code', { exact: true }).fill(payAccount);
    await returnForm.getByLabel('Reference', { exact: true }).fill('RET-20-01');
    await returnForm.getByLabel('Evidence', { exact: true }).fill('6 returned, 2 missing');
    await submitAndWait(page, returnForm.getByRole('button', { name: 'Return containers' }), {
        post: '/returnables/returns',
        get: '/returnables',
    });
    await expect(custodyRow.locator('td').nth(3)).toHaveText('2');
    await expect(custodyRow.locator('td').nth(4)).toHaveText('100.00');
    const returnRow = ledgerPanel.locator('tbody tr', { hasText: 'RET-0002' });
    await expect(returnRow.locator('td').nth(1)).toHaveText('Return');
    await expect(returnRow.locator('td').nth(5)).toHaveText('6');
    await expect(returnRow.locator('td').nth(6)).toHaveText('2');
    await expect(returnRow.locator('td').nth(7)).toHaveText('−400.00');
    await expect(returnRow.locator('td').nth(8)).toHaveText('300.00');
    await expect(returnRow.locator('td').nth(9)).toHaveText('100.00');
    await expect(returnRow.locator('td').nth(10)).toHaveText('DRF-0002');
    await expect(page.locator('.stat-card', { hasText: 'Deposit held' })).toContainText('100.00');
    await expect(page.locator('.stat-card', { hasText: 'Containers with customers' })).toContainText('2');

    const summary = await accountant.request('GET', `/api/v1/tenants/${tenant}/returnables`);
    expect(summary.status).toBe(200);
    expect(summary.body.containersWithCustomers).toBe(2);
    expect(summary.body.depositHeldMinor).toBe(10000);
    expect(summary.body.custody.length).toBe(1);
    expect(summary.body.movements.length).toBe(2);
    const debtors = await owner.request('GET', `/api/v1/tenants/${tenant}/receivables/debtors?date=${today}`);
    expect(debtors.status).toBe(200);
    expect(debtors.body.totalOwedMinor).toBe(0);
    const sachet = await accountant.request('POST', `/api/v1/tenants/${tenant}/returnables/deposits`, {
        businessDate: today, customerCode: 'C-10', customerName: 'Ashaiman Lorry Station Kiosk #4',
        productSku: 'SACHET-BAG', containerKind: 'bag', quantity: 10, depositMinor: 5000,
        accountCode: payAccount, reference: 'DEP-20-02', evidence: 'sachet line has no deposit',
    });
    expect(sachet.status).toBe(422);
    expect(sachet.body.error).toBe('Returnables · line not returnable');
    expect(pageErrors).toEqual([]);
});

test('Statement imports match a bank charge, accept an unmatched fuel line and reject an unknown transfer', async ({ page }) => {
    const { tenant, ownerLogin, owner } = await onboard('stmtimports');
    const accountant = await addUser(owner, tenant, 'Comfort Boateng', `accountant@${unique('comfort')}.local`, 'accountant');
    const accounts = await owner.request('GET', `/api/v1/tenants/${tenant}/money/accounts`);
    expect(accounts.status).toBe(200);
    const payAccount = (accounts.body.accounts ?? [])[0]?.code;
    expect(payAccount, 'a money account exists').toBeTruthy();
    const today = new Date().toISOString().slice(0, 10);
    const charge = await accountant.request('POST', `/api/v1/tenants/${tenant}/money/movements`, {
        accountCode: payAccount,
        reason: 'Bank charges',
        direction: 'out',
        businessDate: today,
        amountMinor: 5000,
    });
    expect(charge.status, JSON.stringify(charge.body)).toBe(201);
    const pageErrors = [];
    page.on('pageerror', (error) => pageErrors.push(error.message));

    await signInUi(page, tenant, ownerLogin);
    await openRail(page, 'Statement imports');
    await expect(page.locator('.header-title')).toHaveText('Statement imports');
    await expect(page.locator('.stat-card', { hasText: 'Batches' })).toContainText('0');
    await expect(panelByTitle(page, 'Batches')).toContainText('No statement batches');
    await expect(panelByTitle(page, 'Lines')).toContainText('No statement lines');

    const openImport = async (source, statementRef) => {
        const form = await openDetails(page, 'Import a statement');
        await form.getByLabel('Account code', { exact: true }).selectOption(payAccount);
        await form.getByLabel('Source name', { exact: true }).fill(source);
        await form.getByLabel('Statement ref', { exact: true }).fill(statementRef);
        return form;
    };
    const fillLine = async (row, values) => {
        await row.getByLabel('Value date', { exact: true }).fill(today);
        await row.getByLabel('Narration', { exact: true }).fill(values.narration);
        await row.getByLabel('Payee', { exact: true }).fill(values.payee);
        await row.getByLabel('Amount · GH¢', { exact: true }).fill(values.amount);
        await row.getByLabel('Direction', { exact: true }).selectOption('out');
        await row.getByLabel('Reference', { exact: true }).fill(values.reference);
    };

    const importForm = await openImport('GCB statement', 'ST-12');
    await importForm.getByRole('button', { name: 'Add line' }).click();
    await importForm.getByRole('button', { name: 'Add line' }).click();
    const editRows = importForm.locator('.inline-row');
    await expect(editRows).toHaveCount(3);
    await fillLine(editRows.nth(0), { narration: 'Bank charges', payee: 'GCB', amount: '50', reference: 'ST-12-1' });
    await fillLine(editRows.nth(1), { narration: 'Diesel for generator', payee: 'GOIL', amount: '20', reference: 'ST-12-2' });
    await fillLine(editRows.nth(2), { narration: 'Fuel top-up', payee: 'GOIL', amount: '30', reference: 'ST-12-3' });
    await submitAndWait(page, importForm.getByRole('button', { name: 'Import statement' }), {
        post: '/statement-imports',
        get: '/statement-imports',
    });
    const batches = panelByTitle(page, 'Batches');
    const firstBatch = batches.locator('tbody tr', { hasText: 'STMT-0001' });
    await expect(firstBatch).toContainText('GCB statement');
    await expect(firstBatch).toContainText('ST-12');
    const linesPanel = panelByTitle(page, 'Lines');
    const bankRow = linesPanel.locator('tbody tr', { hasText: 'Bank charges' });
    await expect(bankRow.locator('td').nth(7)).toHaveText('Matched');
    await expect(bankRow.locator('td').nth(8)).toHaveText('MV-0001');
    const dieselRow = linesPanel.locator('tbody tr', { hasText: 'Diesel for generator' });
    await expect(dieselRow.locator('td').nth(7)).toHaveText('Unmatched');
    const fuelRow = linesPanel.locator('tbody tr', { hasText: 'Fuel top-up' });
    await expect(fuelRow.locator('td').nth(7)).toHaveText('Unmatched');
    await expect(fuelRow.getByRole('button', { name: 'Reject' })).toBeVisible();
    await expect(page.locator('.stat-card', { hasText: 'Lines' })).toContainText('3');

    await submitAndWait(page, bankRow.getByRole('button', { name: 'Accept' }), {
        post: '/statement-imports/STMT-0001/lines/1/accept',
        get: '/statement-imports',
    });
    await expect(bankRow.locator('td').nth(7)).toHaveText('Accepted');
    await expect(bankRow.locator('td').nth(8)).toHaveText('MV-0001');
    await submitAndWait(page, dieselRow.getByRole('button', { name: 'Accept' }), {
        post: '/statement-imports/STMT-0001/lines/2/accept',
        get: '/statement-imports',
    });
    await expect(dieselRow.locator('td').nth(7)).toHaveText('Accepted');
    await expect(dieselRow.locator('td').nth(8)).toHaveText('SI-0002');
    await expect(fuelRow.locator('td').nth(7)).toHaveText('Unmatched');
    await expect(page.locator('.stat-card', { hasText: 'Accepted' })).toContainText('2');
    await expect(page.locator('.stat-card', { hasText: 'Accepted' })).toContainText('1 linked · 1 posted');

    const secondForm = await openImport('GCB statement', 'ST-12b');
    await fillLine(secondForm.locator('.inline-row').first(), {
        narration: 'Unknown transfer', payee: 'Unknown', amount: '10', reference: '',
    });
    await submitAndWait(page, secondForm.getByRole('button', { name: 'Import statement' }), {
        post: '/statement-imports',
        get: '/statement-imports',
    });
    const rejectedRow = linesPanel.locator('tbody tr', { hasText: 'Unknown transfer' });
    await expect(batches.locator('tbody tr', { hasText: 'STMT-0003' })).toContainText('ST-12b');
    await expect(rejectedRow.locator('td').nth(0)).toHaveText('STMT-0003');
    await rejectedRow.getByLabel('Reject reason · line 1').fill('Not ours');
    await submitAndWait(page, rejectedRow.getByRole('button', { name: 'Reject' }), {
        post: '/statement-imports/STMT-0003/lines/1/reject',
        get: '/statement-imports',
    });
    await expect(rejectedRow.locator('td').nth(7)).toHaveText('Rejected');
    await expect(rejectedRow.locator('td').nth(9)).toHaveText('Not ours');
    await expect(rejectedRow.locator('td').nth(8)).toHaveText('—');
    await expect(page.locator('.stat-card', { hasText: 'Batches' })).toContainText('2');
    await expect(page.locator('.stat-card', { hasText: 'Lines' })).toContainText('4');

    const list = await owner.request('GET', `/api/v1/tenants/${tenant}/statement-imports`);
    expect(list.status).toBe(200);
    expect(list.body.count).toBe(2);
    expect(list.body.lineCount).toBe(4);
    expect(list.body.items[0].batchNo).toBe('STMT-0001');
    expect(list.body.items[0].acceptedCount).toBe(2);
    expect(list.body.items[1].batchNo).toBe('STMT-0003');
    expect(list.body.items[1].rejectedCount).toBe(1);
    expect(list.body.items[1].lines[0].rejectReason).toBe('Not ours');
    const movements = await owner.request('GET', `/api/v1/tenants/${tenant}/money/movements`);
    expect(movements.status).toBe(200);
    expect(movements.body.count).toBe(2);
    expect(movements.body.movements.map((row) => row.movementNo)).toContain('MV-0001');
    expect(movements.body.movements.map((row) => row.movementNo)).toContain('SI-0002');
    expect(pageErrors).toEqual([]);
});

test('Replenishment sets cover, raises, sends and receives a purchase order and never posts stock', async ({ page }) => {
    const { tenant, owner } = await onboard('replen');
    const supervisorLogin = `supervisor@${unique('yaw')}.local`;
    const supervisor = await addUser(owner, tenant, 'Yaw Mensah', supervisorLogin, 'supervisor');
    const accountant = await addUser(owner, tenant, 'Comfort Boateng', `accountant@${unique('comfort')}.local`, 'accountant');
    const today = new Date().toISOString().slice(0, 10);
    const expected = new Date(Date.now() + 5 * 86400000).toISOString().slice(0, 10);
    const supplier = await accountant.request('POST', `/api/v1/tenants/${tenant}/payables/suppliers`, {
        code: 'SUP-FILM', name: 'PolyPack Ghana', type: 'Film supplier',
    });
    expect(supplier.status, JSON.stringify(supplier.body)).toBe(201);
    const received = await supervisor.request('POST', `/api/v1/tenants/${tenant}/stock/goods-received`, {
        docNo: 'GR-0002', businessDate: today, supplierCode: 'SUP-FILM', deliveryNote: 'DN-GR-0002',
        receivedBy: 'Ama Mensah', location: 'depot', currency: 'GHS',
        lines: [{
            materialCode: 'film', description: 'LDPE film', lot: 'FL-GR-0002',
            quantity: 100, unit: 'kg', unitCostMinor: 7200, currency: 'GHS',
        }],
    });
    expect(received.status, JSON.stringify(received.body)).toBe(201);
    const pageErrors = [];
    page.on('pageerror', (error) => pageErrors.push(error.message));

    await signInUi(page, tenant, supervisorLogin);
    await openRail(page, 'Replenishment');
    await expect(page.locator('.header-title')).toHaveText('Replenishment');
    await expect(page.locator('.stat-card', { hasText: 'Materials' })).toContainText('0');
    await expect(panelByTitle(page, 'Materials')).toContainText('No materials watched');
    await expect(panelByTitle(page, 'Purchase orders')).toContainText('No purchase orders');

    const coverForm = await openDetails(page, 'Set a material cover');
    await coverForm.getByLabel('Material', { exact: true }).fill('film');
    await coverForm.getByLabel('Reorder point', { exact: true }).fill('10');
    await coverForm.getByLabel('Cover days', { exact: true }).fill('7');
    await coverForm.getByLabel('Unit', { exact: true }).fill('kg');
    await submitAndWait(page, coverForm.getByRole('button', { name: 'Save cover' }), {
        post: '/replenishment/settings',
        get: '/replenishment',
    });
    const materialsPanel = panelByTitle(page, 'Materials');
    const filmRow = materialsPanel.locator('tbody tr', { hasText: 'film' });
    await expect(filmRow.locator('td').nth(1)).toHaveText('kg');
    await expect(filmRow.locator('td').nth(2)).toHaveText('100.00');
    await expect(filmRow.locator('td').nth(4)).toHaveText('7');
    await expect(filmRow.locator('td').nth(7)).toHaveText('0.00');
    await expect(filmRow.locator('td').nth(8)).toHaveText('Covered');
    await expect(page.locator('.stat-card', { hasText: 'Materials' })).toContainText('1');

    const raiseForm = await openDetails(page, 'Raise a purchase order');
    await raiseForm.getByLabel('PO no', { exact: true }).fill('PO-0001');
    await raiseForm.getByLabel('Supplier code', { exact: true }).fill('SUP-FILM');
    await raiseForm.getByLabel('Supplier name', { exact: true }).fill('PolyPack Ghana');
    await raiseForm.getByLabel('Material', { exact: true }).fill('film');
    await raiseForm.getByLabel('Quantity', { exact: true }).fill('100');
    await raiseForm.getByLabel('Unit', { exact: true }).fill('kg');
    await raiseForm.getByLabel('Unit cost · GH¢', { exact: true }).fill('72');
    await raiseForm.getByLabel('Order date', { exact: true }).fill(today);
    await raiseForm.getByLabel('Expected date', { exact: true }).fill(expected);
    await raiseForm.getByLabel('Note', { exact: true }).fill('Restock film');
    await submitAndWait(page, raiseForm.getByRole('button', { name: 'Raise order' }), {
        post: '/replenishment/orders',
        get: '/replenishment',
    });
    const ordersPanel = panelByTitle(page, 'Purchase orders');
    const orderRow = ordersPanel.locator('tbody tr', { hasText: 'PO-0001' });
    await expect(orderRow).toContainText('PolyPack Ghana');
    await expect(orderRow).toContainText('100.00 kg');
    await expect(orderRow).toContainText('72.00');
    await expect(orderRow.locator('td').nth(7)).toHaveText('Draft');
    await expect(page.locator('.stat-card', { hasText: 'Open orders' })).toContainText('1');
    await expect(filmRow.locator('td').nth(7)).toHaveText('100.00');

    const sendForm = await openDetails(page, 'Send the order to the supplier');
    await sendForm.getByLabel('Purchase order', { exact: true }).selectOption('PO-0001');
    await submitAndWait(page, sendForm.getByRole('button', { name: 'Send order' }), {
        post: '/replenishment/orders/PO-0001/send',
        get: '/replenishment',
    });
    await expect(orderRow.locator('td').nth(7)).toHaveText('Sent');
    const missing = await supervisor.request('POST', `/api/v1/tenants/${tenant}/replenishment/orders/PO-0001/receive`, {
        goodsReceivedDocNo: 'GR-NOPE',
    });
    expect(missing.status).toBe(422);
    expect(missing.body.error).toBe('Replenishment · goods received not found');

    const receiveForm = await openDetails(page, 'Receive against a goods received');
    await receiveForm.getByLabel('Purchase order', { exact: true }).selectOption('PO-0001');
    await receiveForm.getByLabel('Goods received', { exact: true }).fill('GR-0002');
    await submitAndWait(page, receiveForm.getByRole('button', { name: 'Receive order' }), {
        post: '/replenishment/orders/PO-0001/receive',
        get: '/replenishment',
    });
    await expect(orderRow.locator('td').nth(7)).toHaveText('Received');
    await expect(orderRow.locator('td').nth(8)).toHaveText('GR-0002');
    await expect(page.locator('.stat-card', { hasText: 'Open orders' })).toContainText('0');
    await expect(filmRow.locator('td').nth(2)).toHaveText('100.00');
    await expect(filmRow.locator('td').nth(8)).toHaveText('Covered');

    const orders = await supervisor.request('GET', `/api/v1/tenants/${tenant}/replenishment/orders`);
    expect(orders.status).toBe(200);
    expect(orders.body.count).toBe(1);
    expect(orders.body.items[0].status).toBe('received');
    expect(orders.body.items[0].goodsReceivedDocNo).toBe('GR-0002');
    const dashboard = await supervisor.request('GET', `/api/v1/tenants/${tenant}/replenishment?date=${today}`);
    expect(dashboard.status).toBe(200);
    expect(dashboard.body.items[0].onHandQuantity).toBe(100);
    expect(dashboard.body.items[0].openOrderQuantity).toBe(0);
    expect(dashboard.body.items[0].state).toBe('covered');
    expect(pageErrors).toEqual([]);
});

test('Finance raises a recurring rent, registers an asset, posts depreciation and pays the first loan instalment', async ({ page }) => {
    const { tenant, owner } = await onboard('finance');
    const accountantLogin = `accountant@${unique('comfort')}.local`;
    const accountant = await addUser(owner, tenant, 'Comfort Boateng', accountantLogin, 'accountant');
    const supplier = await accountant.request('POST', `/api/v1/tenants/${tenant}/payables/suppliers`, {
        code: 'SUP-RENT', name: 'Ashaiman Landlord', type: 'landlord',
    });
    expect(supplier.status, JSON.stringify(supplier.body)).toBe(201);
    const accounts = await accountant.request('GET', `/api/v1/tenants/${tenant}/money/accounts`);
    expect(accounts.status).toBe(200);
    const payAccount = (accounts.body.accounts ?? [])[0]?.code;
    expect(payAccount, 'a money account exists').toBeTruthy();
    const today = new Date().toISOString().slice(0, 10);
    const pageErrors = [];
    page.on('pageerror', (error) => pageErrors.push(error.message));

    await signInUi(page, tenant, accountantLogin);
    await openRail(page, 'Finance');
    await expect(page.locator('.header-title')).toHaveText('Finance');
    await expect(page.locator('.stat-card', { hasText: 'Recurring' })).toContainText('0');
    await expect(panelByTitle(page, 'Recurring templates')).toContainText('No recurring templates');
    await expect(panelByTitle(page, 'Fixed assets')).toContainText('No fixed assets');
    await expect(panelByTitle(page, 'Loans')).toContainText('No loans');

    const templateForm = await openDetails(page, 'Raise a recurring template');
    await templateForm.getByLabel('Name', { exact: true }).fill('Shop rent');
    await templateForm.getByLabel('Category', { exact: true }).fill('rent');
    await templateForm.getByLabel('Supplier code', { exact: true }).fill('SUP-RENT');
    await templateForm.getByLabel('Expected · GH¢', { exact: true }).fill('200');
    await templateForm.getByLabel('Frequency', { exact: true }).selectOption('monthly');
    await templateForm.getByLabel('Next due', { exact: true }).fill(today);
    await templateForm.getByLabel('Evidence', { exact: true }).fill('tenancy agreement');
    await submitAndWait(page, templateForm.getByRole('button', { name: 'Raise template' }), {
        post: '/recurring',
        get: '/recurring',
    });
    const recurringPanel = panelByTitle(page, 'Recurring templates');
    const templateRow = recurringPanel.locator('tbody tr', { hasText: 'REC-0001' });
    await expect(templateRow).toContainText('Shop rent');
    await expect(templateRow.locator('td').nth(5)).toHaveText('Monthly');
    await expect(templateRow.locator('td').nth(7)).toHaveText('Active');
    await expect(templateRow.locator('td').nth(8)).toHaveText('—');

    const occurrenceForm = await openDetails(page, 'Post a recurring occurrence');
    await occurrenceForm.getByLabel('Template', { exact: true }).selectOption('REC-0001');
    await occurrenceForm.getByLabel('Business date', { exact: true }).fill(today);
    await occurrenceForm.getByLabel('Actual · GH¢', { exact: true }).fill('200');
    await occurrenceForm.getByLabel('Evidence', { exact: true }).fill('December rent invoice');
    await submitAndWait(page, occurrenceForm.getByRole('button', { name: 'Post occurrence' }), {
        post: '/recurring/REC-0001/post',
        get: '/recurring',
    });
    await expect(templateRow.locator('td').nth(8)).toHaveText('RECB-0001');
    await expect(templateRow.locator('td').nth(6)).not.toHaveText(today);

    const assetForm = await openDetails(page, 'Register a fixed asset');
    await assetForm.getByLabel('Acquisition date', { exact: true }).fill(today);
    await assetForm.getByLabel('Name', { exact: true }).fill('Sealing machine #3');
    await assetForm.getByLabel('Category', { exact: true }).fill('machinery');
    await assetForm.getByLabel('Cost · GH¢', { exact: true }).fill('1200');
    await assetForm.getByLabel('Residual · GH¢', { exact: true }).fill('0');
    await assetForm.getByLabel('Useful life months', { exact: true }).fill('12');
    await assetForm.getByLabel('Account code', { exact: true }).selectOption(payAccount);
    await assetForm.getByLabel('Evidence', { exact: true }).fill('supplier invoice 991');
    await submitAndWait(page, assetForm.getByRole('button', { name: 'Register asset' }), {
        post: '/fixed-assets',
        get: '/fixed-assets',
    });
    const assetsPanel = panelByTitle(page, 'Fixed assets');
    const assetRow = assetsPanel.locator('tbody tr', { hasText: 'FA-0001' });
    await expect(assetRow).toContainText('Sealing machine #3');
    await expect(assetRow.locator('td').nth(6)).toHaveText('100.00');
    await expect(assetRow.locator('td').nth(7)).toHaveText('0.00');
    await expect(assetRow.locator('td').nth(8)).toHaveText('1,200.00');
    await expect(assetRow.locator('td').nth(9)).toHaveText('Active');

    const depreciationForm = await openDetails(page, 'Post the period depreciation');
    await depreciationForm.getByLabel('Period key', { exact: true }).fill(today.slice(0, 7));
    await depreciationForm.getByLabel('Business date', { exact: true }).fill(today);
    await depreciationForm.getByLabel('Evidence', { exact: true }).fill('December depreciation');
    await submitAndWait(page, depreciationForm.getByRole('button', { name: 'Post depreciation' }), {
        post: '/fixed-assets/depreciation',
        get: '/fixed-assets',
    });
    await expect(assetRow.locator('td').nth(7)).toHaveText('100.00');
    await expect(assetRow.locator('td').nth(8)).toHaveText('1,100.00');

    const loanForm = await openDetails(page, 'Raise a loan');
    await loanForm.getByLabel('Lender', { exact: true }).fill('Ghana SME Bank');
    await loanForm.getByLabel('Principal · GH¢', { exact: true }).fill('1000');
    await loanForm.getByLabel('Annual rate (bps)', { exact: true }).fill('1200');
    await loanForm.getByLabel('Term months', { exact: true }).fill('2');
    await loanForm.getByLabel('Start date', { exact: true }).fill(today);
    await loanForm.getByLabel('Account code', { exact: true }).selectOption(payAccount);
    await loanForm.getByLabel('Evidence', { exact: true }).fill('facility letter');
    await submitAndWait(page, loanForm.getByRole('button', { name: 'Raise loan' }), {
        post: '/loans',
        get: '/loans',
    });
    const loansPanel = panelByTitle(page, 'Loans');
    const loanRow = loansPanel.locator('tbody tr', { hasText: 'LN-0001' });
    await expect(loanRow).toContainText('Ghana SME Bank');
    await expect(loanRow.locator('td').nth(3)).toHaveText('12.00%');
    await expect(loanRow.locator('td').nth(6)).toHaveText('1,000.00');
    await expect(loanRow.locator('td').nth(7)).toHaveText('Active');
    const schedulePanel = panelByTitle(page, 'Schedule');
    await expect(schedulePanel).toContainText('Schedule · LN-0001');
    await expect(schedulePanel.locator('tbody tr')).toHaveCount(2);

    const installmentForm = await openDetails(page, 'Pay a loan instalment');
    await installmentForm.getByLabel('Loan', { exact: true }).selectOption('LN-0001');
    await installmentForm.getByLabel('Installment', { exact: true }).fill('1');
    await installmentForm.getByLabel('Business date', { exact: true }).fill(today);
    await installmentForm.getByLabel('Account code', { exact: true }).selectOption(payAccount);
    await installmentForm.getByLabel('Evidence', { exact: true }).fill('direct debit 1');
    await submitAndWait(page, installmentForm.getByRole('button', { name: 'Pay installment' }), {
        post: '/loans/LN-0001/payments',
        get: '/loans',
    });
    await expect(loanRow.locator('td').nth(6)).toHaveText('500.00');
    await expect(loanRow.locator('td').nth(7)).toHaveText('Repaying');
    await expect(schedulePanel.locator('tbody tr').first().locator('td').nth(5)).toHaveText('Paid');

    const recurringAgain = await accountant.request('POST', `/api/v1/tenants/${tenant}/recurring/REC-0001/post`, {
        businessDate: today, actualMinor: 20000, evidence: 'duplicate',
    });
    expect(recurringAgain.status).toBe(409);
    expect(recurringAgain.body.error).toBe('Recurring · already posted');
    const depreciationAgain = await accountant.request('POST', `/api/v1/tenants/${tenant}/fixed-assets/depreciation`, {
        periodKey: today.slice(0, 7), businessDate: today, evidence: 'duplicate',
    });
    expect(depreciationAgain.status).toBe(409);
    expect(depreciationAgain.body.error).toBe('Depreciation · already posted');
    const paymentAgain = await accountant.request('POST', `/api/v1/tenants/${tenant}/loans/LN-0001/payments`, {
        installmentNo: 1, businessDate: today, accountCode: payAccount, evidence: 'duplicate',
    });
    expect(paymentAgain.status).toBe(409);
    expect(paymentAgain.body.error).toBe('Loan · installment already paid');

    const loans = await accountant.request('GET', `/api/v1/tenants/${tenant}/loans`);
    expect(loans.status).toBe(200);
    expect(loans.body.items[0].loanNo).toBe('LN-0001');
    expect(loans.body.items[0].status).toBe('repaying');
    expect(loans.body.items[0].outstandingPrincipalMinor).toBe(50000);
    expect(loans.body.items[0].schedule[0].state).toBe('paid');
    expect(loans.body.items[0].schedule[1].state).toBe('due');
    const assets = await accountant.request('GET', `/api/v1/tenants/${tenant}/fixed-assets`);
    expect(assets.body.items[0].accumulatedDepreciationMinor).toBe(10000);
    expect(assets.body.items[0].netBookValueMinor).toBe(110000);
    const recurring = await accountant.request('GET', `/api/v1/tenants/${tenant}/recurring`);
    expect(recurring.body.total).toBe(1);
    expect(recurring.body.items[0].lastBillDocNo).toBe('RECB-0001');
    expect(recurring.body.items[0].nextDue).not.toBe(today);
    expect(pageErrors).toEqual([]);
});

test('Tax filings draw PAYE from the payroll runs and corporate tax from profit, then file and lock both returns', async ({ page }) => {
    const { tenant, owner } = await onboard('taxfile');
    const accountantLogin = `accountant@${unique('comfort')}.local`;
    const accountant = await addUser(owner, tenant, 'Comfort Boateng', accountantLogin, 'accountant');
    const accounts = await accountant.request('GET', `/api/v1/tenants/${tenant}/money/accounts`);
    expect(accounts.status).toBe(200);
    const payAccount = (accounts.body.accounts ?? [])[0]?.code;
    expect(payAccount, 'a money account exists').toBeTruthy();
    const today = new Date().toISOString().slice(0, 10);
    const periodKey = today.slice(0, 7);
    const year = today.slice(0, 4);
    const employee = await owner.request('POST', `/api/v1/tenants/${tenant}/payroll/employees`, {
        code: 'E-01', name: 'Yaw Supervisor', payBasis: 'monthly', rateMinor: 100000,
    });
    expect(employee.status, JSON.stringify(employee.body)).toBe(200);
    const run = await owner.request('POST', `/api/v1/tenants/${tenant}/payroll/runs`, {
        runNo: 'PR-0001', periodKey, businessDate: today, payAccountCode: payAccount,
        note: 'December payroll',
        lines: [{
            employeeCode: 'E-01', daysWorked: 22, grossMinor: 100000,
            deductions: [{ code: 'PAYE', label: 'PAYE', amountMinor: 12000 }],
            employerContributions: [{ code: 'SSNIT-ER', label: 'Employer SSNIT', amountMinor: 7500 }],
        }],
    });
    expect(run.status, JSON.stringify(run.body)).toBe(200);
    const pageErrors = [];
    page.on('pageerror', (error) => pageErrors.push(error.message));

    await signInUi(page, tenant, accountantLogin);
    await openRail(page, 'Tax filings');
    await expect(page.locator('.header-title')).toHaveText('Tax filings');
    await expect(page.locator('.stat-card', { hasText: 'PAYE tax withheld' })).toContainText('120.00');
    await expect(page.locator('.stat-card', { hasText: 'Corporate tax' })).toContainText('0.00');
    await expect(page.locator('.stat-card', { hasText: 'Filings' })).toContainText('0');
    const payePanel = panelByTitle(page, 'PAYE return');
    await expect(payePanel).toContainText('1,000.00');
    await expect(payePanel).toContainText('120.00');
    await expect(payePanel).toContainText('75.00');
    await expect(payePanel).toContainText('Not filed');
    const corporatePanel = panelByTitle(page, 'Corporate tax return');
    await expect(corporatePanel).toContainText('1,075.00');
    await expect(corporatePanel).toContainText('Not filed');
    await expect(panelByTitle(page, 'PAYE filings')).toContainText('No PAYE filings');
    await expect(panelByTitle(page, 'Corporate filings')).toContainText('No corporate filings');

    const payeForm = await openDetails(page, 'File a PAYE return');
    await payeForm.getByLabel('Period key', { exact: true }).fill(periodKey);
    await submitAndWait(page, payeForm.getByRole('button', { name: 'File PAYE' }), {
        post: '/tax-breadth/paye',
        get: '/tax-breadth/paye',
    });
    await expect(payePanel).toContainText('PAYE-0001 · filed');
    const payeFilings = panelByTitle(page, 'PAYE filings');
    const payeRow = payeFilings.locator('tbody tr', { hasText: 'PAYE-0001' });
    await expect(payeRow.locator('td').nth(1)).toHaveText(periodKey);
    await expect(payeRow.locator('td').nth(2)).toHaveText('1,000.00');
    await expect(payeRow.locator('td').nth(3)).toHaveText('120.00');
    await expect(page.locator('.stat-card', { hasText: 'Filings' })).toContainText('1');

    const corporateForm = await openDetails(page, 'File a corporate tax return');
    await corporateForm.getByLabel('Year', { exact: true }).fill(year);
    await corporateForm.getByLabel('Rate (bps)', { exact: true }).fill('2500');
    await corporateForm.getByLabel('Note', { exact: true }).fill('annual return');
    await submitAndWait(page, corporateForm.getByRole('button', { name: 'File corporate tax' }), {
        post: '/tax-breadth/corporate',
        get: '/tax-breadth/corporate',
    });
    await expect(corporatePanel).toContainText('25%');
    await expect(corporatePanel).toContainText('CIT-0001 · filed');
    await expect(corporatePanel).toContainText('annual return');
    const corporateFilings = panelByTitle(page, 'Corporate filings');
    const corporateRow = corporateFilings.locator('tbody tr', { hasText: 'CIT-0001' });
    await expect(corporateRow.locator('td').nth(1)).toHaveText(year);
    await expect(corporateRow.locator('td').nth(5)).toHaveText('25%');
    await expect(corporateRow.locator('td').nth(7)).toHaveText('annual return');
    await expect(page.locator('.stat-card', { hasText: 'Filings' })).toContainText('2');

    const payeAgain = await accountant.request('POST', `/api/v1/tenants/${tenant}/tax-breadth/paye?period=${periodKey}`);
    expect(payeAgain.status).toBe(409);
    expect(payeAgain.body.error).toBe('Payroll tax · already filed');
    const corporateAgain = await accountant.request('POST', `/api/v1/tenants/${tenant}/tax-breadth/corporate`, {
        year, taxRateBps: 1000, note: 'second attempt',
    });
    expect(corporateAgain.status).toBe(409);
    expect(corporateAgain.body.error).toBe('Corporate tax · already filed');

    const paye = await accountant.request('GET', `/api/v1/tenants/${tenant}/tax-breadth/paye?period=${periodKey}`);
    expect(paye.status).toBe(200);
    expect(paye.body.filed).toBe(true);
    expect(paye.body.filingNo).toBe('PAYE-0001');
    expect(paye.body.grossMinor).toBe(100000);
    expect(paye.body.taxWithheldMinor).toBe(12000);
    expect(paye.body.runCount).toBe(1);
    const corporate = await accountant.request('GET', `/api/v1/tenants/${tenant}/tax-breadth/corporate?year=${year}`);
    expect(corporate.status).toBe(200);
    expect(corporate.body.filed).toBe(true);
    expect(corporate.body.filingNo).toBe('CIT-0001');
    expect(corporate.body.taxRateBps).toBe(2500);
    expect(corporate.body.rateLabel).toBe('25%');
    expect(corporate.body.expensesMinor).toBe(107500);
    expect(corporate.body.taxableProfitMinor).toBe(-107500);
    expect(corporate.body.taxMinor).toBe(0);
    const filings = await accountant.request('GET', `/api/v1/tenants/${tenant}/tax-breadth/filings`);
    expect(filings.status).toBe(200);
    expect(filings.body.payeFilings.length).toBe(1);
    expect(filings.body.corporateFilings.length).toBe(1);
    expect(pageErrors).toEqual([]);
});

test('Pricing guardrails record a floor and ceiling and approve an override requested by another actor', async ({ page }) => {
    const { tenant, ownerLogin, owner } = await onboard('prguard');
    const supervisorLogin = `supervisor@${unique('yaw')}.local`;
    const supervisor = await addUser(owner, tenant, 'Yaw Mensah', supervisorLogin, 'supervisor');
    const today = new Date().toISOString().slice(0, 10);
    const pageErrors = [];
    page.on('pageerror', (error) => pageErrors.push(error.message));

    await signInUi(page, tenant, ownerLogin);
    await openRail(page, 'Pricing guardrails', { setup: true });
    await expect(page.locator('.header-title')).toHaveText('Pricing guardrails');
    await expect(page.locator('.stat-card', { hasText: 'Guardrails' })).toContainText('0');
    await expect(page.locator('.stat-card', { hasText: 'Overrides' })).toContainText('0');
    await expect(page.locator('.stat-card', { hasText: 'Pending' })).toContainText('0');
    await expect(panelByTitle(page, 'Guardrails')).toContainText('No guardrails');
    await expect(panelByTitle(page, 'Overrides')).toContainText('No overrides');
    await expect(page.locator('.panel-title', { hasText: /^Request override$/ })).toHaveCount(0);
    await expect(page.locator('.panel-title', { hasText: /^Decide override$/ })).toHaveCount(0);

    const guardForm = await openDetails(page, 'Record a price guardrail');
    await guardForm.getByLabel('Product SKU', { exact: true }).fill('SACHET-500');
    await guardForm.getByLabel('Customer tier', { exact: true }).fill('retail');
    await guardForm.getByLabel('Scope', { exact: true }).fill('association');
    await guardForm.getByLabel('Floor · GH¢', { exact: true }).fill('10');
    await guardForm.getByLabel('Ceiling · GH¢', { exact: true }).fill('15');
    await guardForm.getByLabel('Effective from', { exact: true }).fill(today);
    await guardForm.getByLabel('Evidence', { exact: true }).fill('association circular 12');
    await submitAndWait(page, guardForm.getByRole('button', { name: 'Record guardrail' }), {
        post: '/pricing/guardrails',
        get: '/pricing/guardrails',
    });
    const guardPanel = panelByTitle(page, 'Guardrails');
    const guardRow = guardPanel.locator('tbody tr', { hasText: 'GR-0001' });
    await expect(guardRow).toContainText('SACHET-500');
    await expect(guardRow.locator('td').nth(4)).toHaveText('10.00');
    await expect(guardRow.locator('td').nth(5)).toHaveText('15.00');
    await expect(guardRow.locator('td').nth(7)).toHaveText('—');
    await expect(guardRow.locator('td').nth(9)).toHaveText('Current');
    await expect(page.locator('.stat-card', { hasText: 'Guardrails' })).toContainText('1');

    const requested = await supervisor.request('POST', `/api/v1/tenants/${tenant}/pricing/overrides`, {
        businessDate: today, customerCode: 'C-01', customerName: 'Maame Serwaa Provisions',
        productSku: 'SACHET-500', customerTier: 'retail', scope: 'association',
        proposedPriceMinor: 900, reason: 'market day promotion', evidence: 'promo brief',
    });
    expect(requested.status, JSON.stringify(requested.body)).toBe(200);
    expect(requested.body.overrideNo).toBe('PO-0001');
    expect(requested.body.status).toBe('pending');

    await openRail(page, 'Overview');
    await openRail(page, 'Pricing guardrails', { setup: true });
    await expect(page.locator('.stat-card', { hasText: 'Pending' })).toContainText('1');
    const overridePanel = panelByTitle(page, 'Overrides');
    const overrideRow = overridePanel.locator('tbody tr', { hasText: 'PO-0001' });
    await expect(overrideRow).toContainText('Maame Serwaa Provisions');
    await expect(overrideRow.locator('td').nth(4)).toHaveText('9.00');
    await expect(overrideRow.locator('td').nth(8)).toHaveText('Pending');
    await expect(overrideRow.locator('td').nth(9)).toHaveText('—');
    await expect(overrideRow.locator('td').nth(10)).toHaveText('—');

    const decideForm = await openDetails(page, 'Decide a price override');
    await decideForm.getByLabel('Override', { exact: true }).selectOption('PO-0001');
    await decideForm.getByLabel('Outcome', { exact: true }).selectOption('Approved');
    await decideForm.getByLabel('Note', { exact: true }).fill('approved for market day');
    await submitAndWait(page, decideForm.getByRole('button', { name: 'Decide override' }), {
        post: '/pricing/overrides/PO-0001/decide',
        get: '/pricing/overrides',
    });
    await expect(overrideRow.locator('td').nth(8)).toHaveText('Approved');
    await expect(overrideRow.locator('td').nth(9)).toHaveText('PD-0001');
    await expect(overrideRow.locator('td').nth(10)).toHaveText('Kojo Action');
    await expect(page.locator('.stat-card', { hasText: 'Pending' })).toContainText('0');
    await expect(page.locator('.stat-card', { hasText: 'Overrides' })).toContainText('1');
    await expect(page.locator('.panel-title', { hasText: /^Decide override$/ })).toHaveCount(0);

    const overlap = await owner.request('POST', `/api/v1/tenants/${tenant}/pricing/guardrails`, {
        productSku: 'SACHET-500', customerTier: 'retail', scope: 'association',
        floorMinor: 500, ceilingMinor: 700, effectiveFrom: today, evidence: 'overlapping window',
    });
    expect(overlap.status).toBe(409);
    expect(overlap.body.error).toBe('Pricing · guardrail overlaps');
    const forbidden = await supervisor.request('POST', `/api/v1/tenants/${tenant}/pricing/overrides/PO-0001/decide`, {
        outcome: 'rejected', note: 'not mine to decide',
    });
    expect(forbidden.status).toBe(403);
    expect(forbidden.body.error).toBe('Access · not permitted');

    const guardrails = await owner.request('GET', `/api/v1/tenants/${tenant}/pricing/guardrails`);
    expect(guardrails.status).toBe(200);
    expect(guardrails.body.total).toBe(1);
    expect(guardrails.body.current).toBe(1);
    const overrides = await owner.request('GET', `/api/v1/tenants/${tenant}/pricing/overrides`);
    expect(overrides.status).toBe(200);
    expect(overrides.body.total).toBe(1);
    expect(overrides.body.pending).toBe(0);
    expect(overrides.body.items[0].decisionNo).toBe('PD-0001');
    expect(overrides.body.items[0].decidedBy).toBe('Kojo Action');
    expect(pageErrors).toEqual([]);
});

test('Platform operators sign in, back up and restore a tenant, and sign out', async ({ page }) => {
    const { tenant } = await onboard('platformops');
    const pageErrors = [];
    page.on('pageerror', (error) => pageErrors.push(error.message));
    const platformLogin = 'platform@nsuosika.local';
    const platformPassword = 'platform-local-2026';

    await page.goto('/platform', { waitUntil: 'domcontentloaded' });
    await expect(page.getByRole('heading', { name: 'Platform access' }).first()).toBeVisible();
    await expect(page.locator('.access-status')).toHaveText('Session · signed out');

    await page.locator('input[name="login"]').fill(platformLogin);
    await page.locator('input[name="password"]').fill('wrong-password');
    await page.getByRole('button', { name: 'Sign in' }).click();
    await expect(page.locator('.access-error')).toContainText('Platform · credentials invalid');

    await page.locator('input[name="password"]').fill(platformPassword);
    await page.getByRole('button', { name: 'Sign in' }).click();
    await expect(page.locator('.app-shell')).toBeVisible();
    expect(await page.locator('.rail-item').allTextContents()).toEqual([
        'Tenants', 'Tenant health', 'Alerts', 'Health', 'Telemetry', 'Backup',
    ]);

    const tenantsPanel = page.locator('.panel', { has: page.getByRole('heading', { name: 'Tenants' }) });
    const row = tenantsPanel.locator('tr', { hasText: tenant });
    await expect(row).toBeVisible();
    await expect(row).toContainText('—');

    const backupResponse = page.waitForResponse((response) => response.request().method() === 'POST'
        && response.url().includes(`/api/v1/tenants/${tenant}/backup`));
    const refreshAfterBackup = page.waitForResponse((response) => response.request().method() === 'GET'
        && response.url().includes('/api/v1/ops/backup') && response.status() === 200);
    await row.getByRole('button', { name: 'Backup', exact: true }).click();
    expect((await backupResponse).status()).toBe(200);
    await refreshAfterBackup;
    await expect(row).toContainText('format 2');

    const restoreResponse = page.waitForResponse((response) => response.request().method() === 'POST'
        && response.url().includes(`/api/v1/tenants/${tenant}/restore`));
    const refreshAfterRestore = page.waitForResponse((response) => response.request().method() === 'GET'
        && response.url().includes('/api/v1/ops/backup') && response.status() === 200);
    await row.getByRole('button', { name: 'Restore', exact: true }).click();
    expect((await restoreResponse).status()).toBe(200);
    await refreshAfterRestore;
    await expect(row).toContainText('Verified');

    const importPanel = page.locator('.panel', { has: page.getByRole('heading', { name: 'Import backup' }) });
    await expect(importPanel.locator('#platform-import-tenant')).toBeVisible();
    await expect(importPanel.locator('#platform-import-file')).toBeVisible();
    await expect(importPanel.getByRole('button', { name: 'Import the package' })).toBeVisible();

    await page.getByRole('button', { name: 'Sign out' }).click();
    await expect(page.getByRole('heading', { name: 'Platform access' }).first()).toBeVisible();
    await expect(page.locator('.access-status')).toHaveText('Session · signed out');
    const anonymous = await page.request.get('/api/v1/ops/backup');
    expect(anonymous.status()).toBe(401);
    expect(pageErrors).toEqual([]);
});
