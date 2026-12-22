import test from 'node:test';
import assert from 'node:assert/strict';
import { createUi, panel, stat, openDetails, fill, submit, text, settle } from './harness.mjs';

// ------------------------------------------------------ R-53 platform tenants

const ASHAIMAN = {
    tenant: 'ashaiman',
    name: 'Ashaiman Pure Water',
    plan: 'standard',
    suspended: false,
    suspendedReason: null,
    suspendedAt: null,
    suspendedBy: null,
    updatedAt: '2026-12-15T08:00:00+00:00',
};

const TEMA = {
    tenant: 'tema',
    name: 'Tema Sachet Co',
    plan: 'pro',
    suspended: true,
    suspendedReason: 'non-payment',
    suspendedAt: '2026-12-20T09:00:00+00:00',
    suspendedBy: 'platform@nsuosika.local',
    updatedAt: '2026-12-20T09:00:00+00:00',
};

const PLATFORM_CTX = { platformCsrf: 'platform-csrf' };

function press(root, label) {
    const found = [...root.querySelectorAll('button')].find((node) => text(node) === label);
    assert.ok(found, `no button "${label}"`);
    found.click();
    return found;
}

test('platform tenants renders the registry and filters it with the chips and search', async () => {
    const ui = createUi({
        routes: {
            'GET /api/v1/ops/tenants': { count: 2, tenants: [ASHAIMAN, TEMA] },
        },
    });
    const { node } = await ui.render('Tenants', PLATFORM_CTX);

    assert.match(text(node), /Platform registry · every shop on this installation/);
    const registry = panel(node, 'Tenants');
    assert.match(text(registry), /Ashaiman Pure Water ashaiman standard Active 15 Dec 2026/);
    assert.match(text(registry), /Tema Sachet Co tema pro Suspended 20 Dec 2026/);
    assert.match(text(registry), /2 tenants 1 active · 1 suspended/);
    assert.match(text(registry), /Suspend refuses every shop sign-in · no tenant data is deleted/);
    assert.match(text(node), /All 2 Active 1 Suspended 1/);
    assert.equal(ui.calls.length, 1);
    assert.equal(ui.calls[0].method, 'GET');
    assert.equal(ui.calls[0].path, '/api/v1/ops/tenants');

    press(node, 'Suspended 1');
    assert.match(text(panel(node, 'Tenants')), /Tema Sachet Co tema pro Suspended 20 Dec 2026/);
    assert.doesNotMatch(text(panel(node, 'Tenants')), /Ashaiman Pure Water/);

    press(node, 'All 2');
    const search = node.querySelector('.search-input');
    search.value = 'ashaiman';
    search.dispatchEvent(new ui.window.Event('input', { bubbles: true }));
    assert.match(text(panel(node, 'Tenants')), /Ashaiman Pure Water ashaiman standard Active/);
    assert.doesNotMatch(text(panel(node, 'Tenants')), /Tema Sachet Co/);
    assert.equal(ui.calls.length, 1);
});

test('platform tenants opens the detail, suspends with a reason and reactivates', async () => {
    let suspended = false;
    let reason = null;
    let by = null;
    let at = null;
    const current = () => ({
        ...ASHAIMAN,
        suspended,
        suspendedReason: reason,
        suspendedAt: at,
        suspendedBy: by,
    });
    const ui = createUi({
        routes: {
            'GET /api/v1/ops/tenants': () => ({ count: 1, tenants: [current()] }),
            'GET /api/v1/ops/tenants/ashaiman': () => current(),
            'POST /api/v1/ops/tenants/ashaiman/suspend': (call) => {
                suspended = true;
                reason = call.body.reason;
                by = 'platform@nsuosika.local';
                at = '2026-12-20T09:00:00+00:00';
                return current();
            },
            'POST /api/v1/ops/tenants/ashaiman/resume': () => {
                suspended = false;
                reason = '';
                at = '';
                by = 'platform@nsuosika.local';
                return current();
            },
        },
    });
    const { node } = await ui.render('Tenants', PLATFORM_CTX);

    press(node, 'Ashaiman Pure Water');
    await settle(ui.window);

    let detail = panel(node, 'Tenant · Ashaiman Pure Water');
    assert.ok(detail, 'detail panel missing');
    assert.match(text(detail), /Platform registry · ashaiman · Active/);
    assert.match(text(detail), /Active · plan standard/);
    assert.match(text(detail), /Trading name Ashaiman Pure Water Shop code ashaiman Plan standard State Active Last change 15 Dec 2026/);
    let suspension = panel(node, 'Suspension');
    assert.match(text(suspension), /Suspended reason — Suspended at — Suspended by —/);
    assert.match(text(suspension), /Suspend refuses every shop sign-in · no tenant data is deleted/);

    const suspendPanel = panel(node, 'Suspend tenant');
    assert.ok(suspendPanel, 'suspend panel missing');
    const suspendDetails = openDetails(suspendPanel, 'Suspend tenant');
    fill(suspendDetails, 'Reason', 'non-payment');
    await submit(suspendDetails);

    const suspendCall = ui.calls.find((call) => call.path === '/api/v1/ops/tenants/ashaiman/suspend');
    assert.ok(suspendCall, 'suspend POST missing');
    assert.equal(suspendCall.method, 'POST');
    assert.deepEqual(suspendCall.body, { reason: 'non-payment' });
    assert.equal(suspendCall.csrf, 'platform-csrf');

    detail = panel(node, 'Tenant · Ashaiman Pure Water');
    assert.match(text(detail), /Platform registry · ashaiman · Suspended/);
    assert.match(text(detail), /Suspended · plan standard/);
    assert.match(text(detail), /State Suspended/);
    suspension = panel(node, 'Suspension');
    assert.match(text(suspension), /Suspended reason non-payment Suspended at 20 Dec 2026 Suspended by platform@nsuosika.local/);
    assert.match(text(suspension), /Suspended tenant · every shop request is refused until reactivated/);
    assert.equal(panel(node, 'Suspend tenant'), undefined);

    press(node, 'Reactivate tenant');
    await settle(ui.window);
    const resumeCall = ui.calls.find((call) => call.path === '/api/v1/ops/tenants/ashaiman/resume');
    assert.ok(resumeCall, 'resume POST missing');
    assert.equal(resumeCall.method, 'POST');
    assert.equal(resumeCall.csrf, 'platform-csrf');

    detail = panel(node, 'Tenant · Ashaiman Pure Water');
    assert.match(text(detail), /State Active/);
    assert.ok(panel(node, 'Suspend tenant'), 'suspend panel did not return');

    press(node, 'Close');
    await settle(ui.window);
    assert.equal(panel(node, 'Tenant · Ashaiman Pure Water'), undefined);
    assert.match(text(panel(node, 'Tenants')), /Ashaiman Pure Water ashaiman standard Active/);
});

test('platform tenants edits the trading name and plan and cancels without a write', async () => {
    let name = ASHAIMAN.name;
    let plan = ASHAIMAN.plan;
    const current = () => ({ ...ASHAIMAN, name, plan });
    const ui = createUi({
        routes: {
            'GET /api/v1/ops/tenants': () => ({ count: 1, tenants: [current()] }),
            'GET /api/v1/ops/tenants/ashaiman': () => current(),
            'PUT /api/v1/ops/tenants/ashaiman': (call) => {
                name = call.body.name;
                plan = call.body.plan;
                return current();
            },
        },
    });
    const { node } = await ui.render('Tenants', PLATFORM_CTX);

    press(node, 'Ashaiman Pure Water');
    await settle(ui.window);
    press(node, 'Edit tenant');

    let edit = panel(node, 'Edit tenant');
    assert.ok(edit, 'edit panel missing');
    assert.match(text(edit), /Platform registry · ashaiman · draft/);
    assert.match(text(edit), /Draft · nothing posted/);
    assert.match(text(edit), /Shop code ashaiman State Active/);
    assert.match(text(edit), /Shop code and state are not edited here · suspension is its own act/);

    const callsBeforeCancel = ui.calls.length;
    let details = openDetails(edit, 'Edit tenant');
    press(details, 'Cancel');
    await settle(ui.window);
    const writesAfterCancel = ui.calls
        .slice(callsBeforeCancel)
        .filter((call) => call.method !== 'GET');
    assert.deepEqual(writesAfterCancel, []);
    assert.ok(panel(node, 'Tenant · Ashaiman Pure Water'), 'cancel did not return to the detail');

    press(node, 'Edit tenant');
    edit = panel(node, 'Edit tenant');
    details = openDetails(edit, 'Edit tenant');
    fill(details, 'Trading name', 'Ashaiman Pure Water Ltd');
    fill(details, 'Plan', 'pro');
    await submit(details);

    const putCall = ui.calls.find((call) => call.method === 'PUT');
    assert.ok(putCall, 'edit PUT missing');
    assert.equal(putCall.path, '/api/v1/ops/tenants/ashaiman');
    assert.deepEqual(putCall.body, { name: 'Ashaiman Pure Water Ltd', plan: 'pro' });
    assert.equal(putCall.csrf, 'platform-csrf');

    const detail = panel(node, 'Tenant · Ashaiman Pure Water Ltd');
    assert.ok(detail, 'detail did not re-read the edited tenant');
    assert.match(text(detail), /Trading name Ashaiman Pure Water Ltd Shop code ashaiman Plan pro State Active/);
});

test('platform tenants surfaces a refused suspension in the feedback banner', async () => {
    const ui = createUi({
        routes: {
            'GET /api/v1/ops/tenants': { count: 1, tenants: [ASHAIMAN] },
            'GET /api/v1/ops/tenants/ashaiman': ASHAIMAN,
            'POST /api/v1/ops/tenants/ashaiman/suspend': {
                status: 422,
                body: { error: 'Tenant · reason too long' },
            },
        },
    });
    const { node } = await ui.render('Tenants', PLATFORM_CTX);
    press(node, 'Ashaiman Pure Water');
    await settle(ui.window);

    const details = openDetails(panel(node, 'Suspend tenant'), 'Suspend tenant');
    fill(details, 'Reason', 'x'.repeat(501));
    await submit(details);

    const feedback = node.querySelector('.screen-feedback');
    assert.equal(feedback.hidden, false);
    assert.match(text(feedback), /Tenant · reason too long/);
    assert.ok(panel(node, 'Tenant · Ashaiman Pure Water'), 'detail disappeared after a refusal');
});

// ------------------------------------------------ R-54 platform verification

const VERIFIED_DAY = {
    tenant: 'ashaiman',
    businessDate: '2026-12-01',
    evaluated: true,
    checked: 20,
    failed: 0,
    skipped: 0,
    holds: true,
    summary: '20 checked · 0 failed · 0 not evaluable',
    rows: [
        { label: 'Bags check · bags left', value: '489', expected: '489', state: 'PASS' },
        { label: 'Money check · terms add up', value: '624000', expected: '624000', state: 'PASS' },
        { label: 'Money check · variance direction', value: 'short 8500', expected: 'short adds · over subtracts', state: 'PASS' },
        { label: 'Cost per good bag', value: 'no run dated 2026-12-02', expected: null, state: 'n/a' },
    ],
};

test('platform verification runs the day checks for a shop and shows every row', async () => {
    const ui = createUi({
        routes: {
            'GET /api/v1/ops/tenants': { count: 1, tenants: [ASHAIMAN] },
            'GET /api/v1/ops/tenants/ashaiman/verification': (call) => (
                call.query.date === '2026-12-02'
                    ? {
                        tenant: 'ashaiman',
                        businessDate: '2026-12-02',
                        evaluated: false,
                        checked: 0,
                        failed: 0,
                        skipped: 0,
                        holds: false,
                        summary: 'no fixture day loaded for this tenant',
                        rows: [],
                    }
                    : VERIFIED_DAY
            ),
        },
    });
    const { node } = await ui.render('Verification', PLATFORM_CTX);

    assert.match(text(node), /Verification · the day checks on a shop’s own books/);
    const setup = panel(node, 'Verification');
    assert.ok(setup, 'setup panel missing');
    assert.match(text(setup), /The checks read the shop’s own figures back/);
    const tenantSelect = node.querySelector('#platform-verification-tenant');
    assert.deepEqual([...tenantSelect.options].map((option) => option.value), ['ashaiman']);
    assert.equal(text(tenantSelect.options[0]), 'Ashaiman Pure Water · ashaiman');

    press(node, 'Run the checks');
    await settle(ui.window);

    const first = ui.calls.find((call) => call.path === '/api/v1/ops/tenants/ashaiman/verification');
    assert.ok(first, 'verification GET missing');
    assert.equal(first.method, 'GET');
    assert.deepEqual(first.query, {});

    assert.match(text(stat(node, 'Checked')), /Checked 20 2026-12-01/);
    assert.match(text(stat(node, 'Failed')), /Failed 0/);
    assert.match(text(stat(node, 'Not evaluable')), /Not evaluable 0/);
    const day = panel(node, 'Day checks · ashaiman · 2026-12-01');
    assert.ok(day, 'day-checks panel missing');
    assert.match(text(day), /20 checked · 0 failed · 0 not evaluable/);
    assert.match(text(day), /Bags check · bags left 489 489 PASS/);
    assert.match(text(day), /Money check · terms add up 624000 624000 PASS/);
    assert.match(text(day), /Money check · variance direction short 8500 short adds · over subtracts PASS/);
    assert.match(text(day), /Cost per good bag no run dated 2026-12-02 — n\/a/);

    const dateInput = node.querySelector('#platform-verification-date');
    dateInput.value = '2026-12-02';
    press(node, 'Run the checks');
    await settle(ui.window);

    const second = ui.calls.filter((call) => call.path === '/api/v1/ops/tenants/ashaiman/verification');
    assert.equal(second.length, 2);
    assert.deepEqual(second[1].query, { date: '2026-12-02' });
    const empty = panel(node, 'Day checks');
    assert.ok(empty, 'empty day panel missing');
    assert.match(text(empty), /no fixture day loaded for this tenant/);
    assert.match(text(empty), /No day loaded for this tenant/);
    assert.equal(stat(node, 'Checked'), undefined);
});

test('platform verification surfaces a refused run in the feedback banner', async () => {
    const ui = createUi({
        routes: {
            'GET /api/v1/ops/tenants': { count: 1, tenants: [ASHAIMAN] },
            'GET /api/v1/ops/tenants/ashaiman/verification': {
                status: 404,
                body: { error: 'Tenant · not found' },
            },
        },
    });
    const { node } = await ui.render('Verification', PLATFORM_CTX);
    press(node, 'Run the checks');
    await settle(ui.window);

    const feedback = node.querySelector('.screen-feedback');
    assert.equal(feedback.hidden, false);
    assert.match(text(feedback), /Tenant · not found/);
    assert.equal(panel(node, 'Day checks'), undefined);
});

test('table cells carry their column label for the phone card layout', async () => {
    const ui = createUi({
        routes: {
            'GET /api/v1/ops/tenants': { count: 1, tenants: [ASHAIMAN] },
            'GET /api/v1/ops/tenants/ashaiman/verification': VERIFIED_DAY,
        },
    });
    const { node } = await ui.render('Verification', PLATFORM_CTX);
    press(node, 'Run the checks');
    await settle(ui.window);

    const table = node.querySelector('.data-table');
    assert.ok(table, 'verification table missing');
    const firstRow = table.querySelector('tbody tr');
    assert.deepEqual(
        [...firstRow.querySelectorAll('td')].map((td) => td.dataset.label),
        ['Check', 'Value', 'Expected', 'State'],
    );
});
