import test from 'node:test';
import assert from 'node:assert/strict';
import { createUi, panel, stat, openDetails, fill, select, submit, text, settle } from './harness.mjs';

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
    suspendedBy: 'platform@chiga.local',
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
            'GET /api/v1/ops/signup-attempts': { count: 0, attempts: [] },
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
    assert.match(text(panel(node, 'Setup attempts')), /No open setup attempts/);
    assert.equal(ui.calls.length, 2);
    assert.equal(ui.calls[0].method, 'GET');
    assert.equal(ui.calls[0].path, '/api/v1/ops/tenants');
    assert.equal(ui.calls[1].method, 'GET');
    assert.equal(ui.calls[1].path, '/api/v1/ops/signup-attempts');

    press(node, 'Suspended 1');
    assert.match(text(panel(node, 'Tenants')), /Tema Sachet Co tema pro Suspended 20 Dec 2026/);
    assert.doesNotMatch(text(panel(node, 'Tenants')), /Ashaiman Pure Water/);

    press(node, 'All 2');
    const search = node.querySelector('.search-input');
    search.value = 'ashaiman';
    search.dispatchEvent(new ui.window.Event('input', { bubbles: true }));
    assert.match(text(panel(node, 'Tenants')), /Ashaiman Pure Water ashaiman standard Active/);
    assert.doesNotMatch(text(panel(node, 'Tenants')), /Tema Sachet Co/);
    assert.equal(ui.calls.length, 2);
});

test('platform tenants refreshes every registry row in one call', async () => {
    const ui = createUi({
        routes: {
            'GET /api/v1/ops/tenants': { count: 2, tenants: [ASHAIMAN, TEMA] },
            'GET /api/v1/ops/signup-attempts': { count: 0, attempts: [] },
            'POST /api/v1/ops/tenants/refresh-all': {
                total: 2,
                refreshed: 1,
                failed: 1,
                remaining: 0,
            },
        },
    });
    const { node } = await ui.render('Tenants', PLATFORM_CTX);

    press(node, 'Refresh all');
    await settle(ui.window);

    const call = ui.calls.find((entry) => entry.path === '/api/v1/ops/tenants/refresh-all');
    assert.ok(call, 'refresh all POST missing');
    assert.equal(call.method, 'POST');
    assert.equal(call.csrf, 'platform-csrf');
    assert.match(text(node), /Refreshed 1 of 2 tenants · 1 unreachable/);
    const reloads = ui.calls.filter(
        (entry) => entry.method === 'GET' && entry.path === '/api/v1/ops/tenants',
    );
    assert.equal(reloads.length, 2);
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
            'GET /api/v1/ops/signup-attempts': { count: 0, attempts: [] },
            'GET /api/v1/ops/tenants/ashaiman': () => current(),
            'POST /api/v1/ops/tenants/ashaiman/refresh': () => current(),
            'POST /api/v1/ops/tenants/ashaiman/suspend': (call) => {
                suspended = true;
                reason = call.body.reason;
                by = 'platform@chiga.local';
                at = '2026-12-20T09:00:00+00:00';
                return current();
            },
            'POST /api/v1/ops/tenants/ashaiman/resume': () => {
                suspended = false;
                reason = '';
                at = '';
                by = 'platform@chiga.local';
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

    press(node, 'Refresh tenant');
    await settle(ui.window);
    const refreshCall = ui.calls.find((call) => call.path === '/api/v1/ops/tenants/ashaiman/refresh');
    assert.ok(refreshCall, 'refresh POST missing');
    assert.equal(refreshCall.method, 'POST');
    assert.equal(refreshCall.csrf, 'platform-csrf');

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
    assert.match(text(suspension), /Suspended reason non-payment Suspended at 20 Dec 2026 Suspended by platform@chiga.local/);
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
            'GET /api/v1/ops/signup-attempts': { count: 0, attempts: [] },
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
            'GET /api/v1/ops/signup-attempts': { count: 0, attempts: [] },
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

// -------------------------------------------- CHIGA-D-142 setup attempts

test('platform tenants lists abandoned setup attempts and sends one follow-up a day', async () => {
    let followed = false;
    const attempt = () => ({
        id: 'a1b2c3d4',
        maskedEmail: 'a***@adomnsuo.gh',
        shopName: 'Adom Nsuo Pure Water',
        stateLabel: followed ? 'Expired' : 'Waiting',
        firstSeenAt: '2026-12-22T09:00:00Z',
        lastCodeAt: '2026-12-22T09:00:00Z',
        codeSends: 1,
        lastFollowUpAt: followed ? '2026-12-23T10:00:00Z' : '',
        followUpCount: followed ? 1 : 0,
        canFollowUp: !followed,
    });
    const ui = createUi({
        routes: {
            'GET /api/v1/ops/tenants': { count: 1, tenants: [ASHAIMAN] },
            'GET /api/v1/ops/signup-attempts': () => ({ count: 1, attempts: [attempt()] }),
            'POST /api/v1/ops/signup-attempts/a1b2c3d4/follow-up': () => {
                followed = true;
                return attempt();
            },
        },
    });
    const { node } = await ui.render('Tenants', PLATFORM_CTX);

    let attempts = panel(node, 'Setup attempts');
    assert.ok(attempts, 'attempts panel missing');
    assert.match(text(attempts), /Code requested · shop not opened/);
    assert.match(text(attempts), /a\*\*\*@adomnsuo\.gh Adom Nsuo Pure Water 22 Dec 2026 1 Waiting — Send follow-up/);
    assert.match(text(attempts), /1 attempt 1 waiting/);

    press(attempts, 'Send follow-up');
    await settle(ui.window);

    const followCall = ui.calls.find((call) => call.path === '/api/v1/ops/signup-attempts/a1b2c3d4/follow-up');
    assert.ok(followCall, 'follow-up POST missing');
    assert.equal(followCall.method, 'POST');
    assert.equal(followCall.csrf, 'platform-csrf');

    const feedback = node.querySelector('.screen-feedback');
    assert.equal(feedback.hidden, false);
    assert.match(text(feedback), /Follow-up sent · a\*\*\*@adomnsuo\.gh/);

    attempts = panel(node, 'Setup attempts');
    assert.match(text(attempts), /23 Dec 2026/);
    const followedButton = [...attempts.querySelectorAll('button')].find((item) => text(item) === 'Followed up');
    assert.ok(followedButton, 'followed-up button missing');
    assert.equal(followedButton.disabled, true);
    assert.equal(ui.calls.filter((call) => call.path === '/api/v1/ops/tenants').length, 2);
});

test('platform tenants says when setup attempts cannot be read', async () => {
    const ui = createUi({
        routes: {
            'GET /api/v1/ops/tenants': { count: 1, tenants: [ASHAIMAN] },
            'GET /api/v1/ops/signup-attempts': { status: 503, body: { error: 'Attempts · unreadable' } },
        },
    });
    const { node } = await ui.render('Tenants', PLATFORM_CTX);
    assert.match(text(panel(node, 'Setup attempts')), /Attempts · unreadable/);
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
    source: 'fixture',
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
                        source: 'live',
                        summary: 'no live day on 2026-12-02',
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
    assert.match(text(day), /20 checked · 0 failed · 0 not evaluable · Fixture day/);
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
    assert.match(text(empty), /no live day on 2026-12-02/);
    assert.match(text(empty), /No day loaded for this tenant/);
    assert.equal(stat(node, 'Checked'), undefined);
});

test('platform verification marks a live-books run and the fleet panel shows the fleet checks', async () => {
    const ui = createUi({
        routes: {
            'GET /api/v1/ops/tenants': { count: 1, tenants: [ASHAIMAN] },
            'GET /api/v1/ops/tenants/ashaiman/verification': {
                ...VERIFIED_DAY,
                source: 'live',
                businessDate: '2026-12-21',
            },
            'GET /api/v1/ops/health': {
                state: 'degraded',
                stateLabel: 'Degraded',
                checkedAtLabel: '22 Dec 06:10',
                healthTarget: 'tenant:ashaiman',
                tenants: 1,
                tenantsHealthy: 1,
                openAlerts: 0,
                checks: [
                    { check: 'Worker', target: 'chiga-worker', observed: '22 Dec 06:10', stateLabel: 'Healthy', ok: true },
                ],
                fleet: [
                    { check: 'Backup', target: 'daily backup', observed: '1 of 1 fresh', stateLabel: 'Passing', ok: true },
                    { check: 'Verification', target: 'daily day checks', observed: '0 of 1 hold', stateLabel: 'Failing', ok: false },
                ],
                note: 'External watchdog · health and SSL checks · no ledger writes',
                cron: { schedule: '0 6 * * *', lastRunLabel: '22 Dec 06:00', stateLabel: 'Current' },
                ssl: { host: 'ashaiman.example.test', expiresOnLabel: '14 Mar 2027', daysLeft: 82, stateLabel: 'Valid' },
            },
            'GET /api/v1/ops/errors': {
                asOf: '2026-12-22',
                asOfLabel: '22 Dec 2026',
                days: 7,
                total: 5,
                tenants: 1,
                checks: [{ label: 'Check · 2 rows · 5 occurrences', value: '5', holds: true }],
                note: 'Counts only · route class · no body or person',
                rows: [
                    { tenant: 'ashaiman', day: '2026-12-22', route: 'settlement', status: 409, statusLabel: '409', count: 3, lastAt: '2026-12-22T08:00:00Z', lastAtLabel: '22 Dec 08:00', lastRef: 'abcd' },
                    { tenant: 'ashaiman', day: '2026-12-22', route: 'client:day-close', status: 0, statusLabel: 'Client', count: 2, lastAt: '2026-12-22T08:05:00Z', lastAtLabel: '22 Dec 08:05', lastRef: 'exception' },
                ],
            },
        },
    });

    const verification = await ui.render('Verification', PLATFORM_CTX);
    press(verification.node, 'Run the checks');
    await settle(ui.window);
    const day = panel(verification.node, 'Day checks · ashaiman · 2026-12-21');
    assert.ok(day, 'live day-checks panel missing');
    assert.match(text(day), /Live books/);

    const health = await ui.render('Health', PLATFORM_CTX);
    assert.match(text(health.node), /State Degraded/);
    const fleet = panel(health.node, 'Fleet');
    assert.ok(fleet, 'fleet panel missing');
    assert.match(text(fleet), /Backup daily backup 1 of 1 fresh Passing/);
    assert.match(text(fleet), /Verification daily day checks 0 of 1 hold Failing/);

    const errors = await ui.render('Errors', PLATFORM_CTX);
    assert.match(text(errors.node), /Errors · refused and failed requests by shop/);
    assert.match(text(stat(errors.node, 'Occurrences')), /Occurrences 5/);
    assert.match(text(stat(errors.node, 'Tenants')), /Tenants 1/);
    const list = panel(errors.node, 'Errors');
    assert.ok(list, 'errors panel missing');
    assert.match(text(list), /ashaiman settlement 409 3 22 Dec 08:00 abcd/);
    assert.match(text(list), /ashaiman client:day-close Client 2 22 Dec 08:05 exception/);
    assert.match(text(errors.node), /Check · 2 rows · 5 occurrences/);
    assert.equal(ui.calls.at(-1).path, '/api/v1/ops/errors');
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

// ----------------------------------------------------- R-136 platform mail

test('platform mail shows delivery status, saves sender and key, clears and sends a test', async () => {
    let settings = {
        mode: 'resend',
        ready: true,
        source: 'platform',
        from: 'Chiga <no-reply@chiga.app>',
        fromSource: 'platform',
        saved: true,
        updatedAt: '2026-12-22T10:00:00+00:00',
        updatedBy: 'platform@chiga.local',
        lastSend: {
            at: '2026-12-22T09:30:00+00:00',
            ok: false,
            status: 403,
            detail: 'The chiga.app domain is not verified',
        },
    };
    const ui = createUi({
        routes: {
            'GET /api/v1/ops/mail': () => settings,
            'PUT /api/v1/ops/mail': (call) => {
                settings = {
                    ...settings,
                    from: call.body.from,
                    fromSource: 'platform',
                    source: 'platform',
                    saved: true,
                    updatedAt: '2026-12-22T11:00:00+00:00',
                    updatedBy: 'platform@chiga.local',
                };
                return settings;
            },
            'DELETE /api/v1/ops/mail': () => {
                settings = {
                    mode: 'sink',
                    ready: true,
                    source: 'sink',
                    from: 'Chiga <onboarding@resend.dev>',
                    fromSource: 'default',
                    saved: false,
                    updatedAt: '',
                    updatedBy: '',
                    lastSend: {
                        at: '2026-12-22T11:15:00+00:00',
                        ok: true,
                        status: 0,
                        detail: '',
                    },
                };
                return settings;
            },
            'POST /api/v1/ops/mail/test': (call) => ({ to: call.body.to, mode: 'sink', sent: true }),
        },
    });
    const { node, ctx } = await ui.render('Mail', PLATFORM_CTX);

    assert.match(text(node), /Access mail · verification codes and password reset/);
    assert.match(text(stat(node, 'Mode')), /Mode Resend Ready/);
    assert.match(text(stat(node, 'Credential')), /Credential Platform/);
    assert.match(text(stat(node, 'Sender')), /Sender Chiga <no-reply@chiga.app> Platform/);
    assert.match(text(panel(node, 'Access mail')),
        /Mode Resend Credential Platform Sender Chiga <no-reply@chiga.app> Sender from Platform Saved 22 Dec 2026 Saved by platform@chiga.local/);
    assert.match(text(panel(node, 'Access mail')), /Last send Failed ·/);
    assert.match(text(panel(node, 'Access mail')),
        /Provider reply The chiga\.app domain is not verified/);

    const form = openDetails(node, 'Mail settings');
    assert.equal(form.open, true, 'mail settings form starts open');
    fill(form, 'Sender', 'Chiga <access@chiga.app>');
    fill(form, 'Provider key', 're_test_key');
    await submit(form);

    const put = ui.calls.find((call) => call.method === 'PUT' && call.path === '/api/v1/ops/mail');
    assert.ok(put, 'PUT /api/v1/ops/mail missing');
    assert.deepEqual(put.body, { from: 'Chiga <access@chiga.app>', apiKey: 're_test_key' });
    assert.equal(put.csrf, 'platform-csrf');
    assert.equal(ctx.refreshes, 1);
    assert.doesNotMatch(text(node), /re_test_key/);

    press(node, 'Clear saved settings');
    await settle(ui.window);
    const del = ui.calls.find((call) => call.method === 'DELETE' && call.path === '/api/v1/ops/mail');
    assert.ok(del, 'DELETE /api/v1/ops/mail missing');
    assert.equal(del.csrf, 'platform-csrf');

    // A clean send shows only the outcome, without a provider reply line.
    const after = await ui.render('Mail', PLATFORM_CTX);
    assert.match(text(panel(after.node, 'Access mail')), /Last send Sent ·/);
    assert.doesNotMatch(text(panel(after.node, 'Access mail')), /Provider reply/);

    const testPanel = panel(node, 'Test email');
    assert.ok(testPanel, 'test email panel missing');
    testPanel.querySelector('input.inline-input').value = 'owner@adomnsuo.gh';
    press(testPanel, 'Send test email');
    await settle(ui.window);
    const testCall = ui.calls.find((call) => call.path === '/api/v1/ops/mail/test');
    assert.ok(testCall, 'POST /api/v1/ops/mail/test missing');
    assert.deepEqual(testCall.body, { to: 'owner@adomnsuo.gh' });
    assert.equal(testCall.csrf, 'platform-csrf');
    assert.match(text(node.querySelector('.screen-feedback')), /Test email sent · Dev sink/);
});

// -------------------------------------------------- R-138 platform settings

const SETTINGS = {
    onboardingMode: 'open',
    inviteCode: '',
    defaultPlan: 'standard',
    plans: ['standard', 'pro'],
    maintenance: false,
    maintenanceNotice: '',
    announcement: '',
    tlsHost: '',
    tlsExpiresOn: '',
    updatedAt: '2026-12-22T10:00:00+00:00',
    updatedBy: 'platform@chiga.local',
};

test('platform settings manages operators, onboarding, monitoring and maintenance', async () => {
    let settings = { ...SETTINGS };
    const operators = [{
        login: 'owner@chiga.app',
        name: 'Ama Mensah',
        active: true,
        createdAt: '2026-12-20T09:00:00+00:00',
        updatedAt: '2026-12-22T10:00:00+00:00',
        updatedBy: 'platform@chiga.local',
    }];
    const ui = createUi({
        routes: {
            'GET /api/v1/ops/settings': () => settings,
            'PUT /api/v1/ops/settings': (call) => {
                settings = { ...settings, ...call.body };
                return settings;
            },
            'GET /api/v1/ops/operators': () => ({
                count: operators.length,
                environmentOperator: true,
                operators,
            }),
            'POST /api/v1/ops/operators': (call) => ({
                login: call.body.login,
                name: call.body.name,
                active: true,
                createdAt: '2026-12-23T06:00:00+00:00',
                updatedAt: '2026-12-23T06:00:00+00:00',
                updatedBy: 'platform@chiga.local',
            }),
            'PUT /api/v1/ops/operators/owner%40chiga.app': () => ({
                ...operators[0],
                active: false,
            }),
            'POST /api/v1/ops/sessions/sign-out-all': { status: 204, body: null },
        },
    });
    Object.defineProperty(ui.window, 'crypto', {
        configurable: true,
        value: {
            subtle: {
                importKey: async () => ({}),
                deriveBits: async () => new Uint8Array(32).buffer,
            },
        },
    });
    const { node } = await ui.render('Settings', PLATFORM_CTX);

    assert.match(text(node), /Platform settings · operators · onboarding · monitoring/);
    const operatorPanel = panel(node, 'Operators');
    assert.ok(operatorPanel, 'operators panel missing');
    assert.match(text(operatorPanel), /owner@chiga\.app Ama Mensah Active 22 Dec 2026 Disable/);
    assert.match(text(operatorPanel), /Deploy operator still signs in · add a named operator before rotating the deploy secret/);

    press(operatorPanel, 'Disable');
    await settle(ui.window);
    const disable = ui.calls.find((call) => call.method === 'PUT' && call.path === '/api/v1/ops/operators/owner%40chiga.app');
    assert.ok(disable, 'disable operator PUT missing');
    assert.deepEqual(disable.body, { active: false });
    assert.equal(disable.csrf, 'platform-csrf');

    const add = openDetails(operatorPanel, 'Add operator');
    fill(add, 'Login', 'second@chiga.app');
    fill(add, 'Name', 'Kofi Boateng');
    fill(add, 'Initial password', 'Second pass 2026');
    await submit(add);
    const created = ui.calls.find((call) => call.method === 'POST' && call.path === '/api/v1/ops/operators');
    assert.ok(created, 'create operator POST missing');
    assert.equal(created.body.login, 'second@chiga.app');
    assert.equal(created.body.name, 'Kofi Boateng');
    assert.match(created.body.prehash, /^[0-9a-f]{64}$/);
    assert.equal(created.csrf, 'platform-csrf');

    const onboarding = panel(node, 'Onboarding');
    assert.match(text(onboarding), /Mode Open Invite code — Default plan standard Plans standard · pro/);
    const onboardingForm = openDetails(onboarding, 'Onboarding policy');
    select(onboardingForm, 'Mode', 'invite');
    fill(onboardingForm, 'Invite code', 'ASH-2026');
    fill(onboardingForm, 'Default plan', 'starter');
    fill(onboardingForm, 'Plans', 'starter, pro');
    await submit(onboardingForm);
    const onboardingPut = ui.calls.find((call) => call.method === 'PUT' && call.path === '/api/v1/ops/settings' && call.body.onboardingMode);
    assert.ok(onboardingPut, 'onboarding PUT missing');
    assert.deepEqual(onboardingPut.body, {
        onboardingMode: 'invite',
        inviteCode: 'ASH-2026',
        defaultPlan: 'starter',
        plans: ['starter', 'pro'],
    });

    const monitoring = panel(node, 'Monitoring');
    const monitoringForm = openDetails(monitoring, 'Watchdog certificate');
    fill(monitoringForm, 'TLS host', 'shop.example.com');
    fill(monitoringForm, 'Certificate expires', '2027-01-31');
    await submit(monitoringForm);
    const monitoringPut = ui.calls.find((call) => call.method === 'PUT' && call.path === '/api/v1/ops/settings' && call.body.tlsHost !== undefined);
    assert.ok(monitoringPut, 'monitoring PUT missing');
    assert.deepEqual(monitoringPut.body, { tlsHost: 'shop.example.com', tlsExpiresOn: '2027-01-31' });

    const maintenance = panel(node, 'Maintenance and notice');
    const maintenanceForm = openDetails(maintenance, 'Maintenance and notice');
    fill(maintenanceForm, 'Announcement', 'Tax filing closes Friday');
    await submit(maintenanceForm);
    const maintenancePut = ui.calls.find((call) => call.method === 'PUT' && call.path === '/api/v1/ops/settings' && call.body.maintenance !== undefined);
    assert.ok(maintenancePut, 'maintenance PUT missing');
    assert.deepEqual(maintenancePut.body, {
        maintenance: false,
        maintenanceNotice: '',
        announcement: 'Tax filing closes Friday',
    });

    press(node, 'Sign out all sessions');
    await settle(ui.window);
    const signOutAll = ui.calls.find((call) => call.method === 'POST' && call.path === '/api/v1/ops/sessions/sign-out-all');
    assert.ok(signOutAll, 'sign-out-all POST missing');
    assert.equal(signOutAll.csrf, 'platform-csrf');
    assert.match(text(node.querySelector('.screen-feedback')), /Sessions cleared · sign in again/);
});
