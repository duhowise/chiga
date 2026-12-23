import test from 'node:test';
import assert from 'node:assert/strict';
import { createUi, text, settle } from './harness.mjs';

// The Setup wizard (CHIGA-D-127 · CHIGA-D-128): the four steps live in one
// .setup-progress block — the only content of the wizard's aside, lifted above
// the form by the compact shell. The wordmark and the shop lines ("Runs ·
// Stock · Routes · Cash", "Access is issued by the owner") belong to the
// sign-in card.

function mount(ui) {
    const root = ui.document.getElementById('root');
    const navigated = [];
    const created = [];
    ui.window.ChigaScreens.renderSetup(root, {
        onNavigate: (path) => navigated.push(path),
        onCreated: (data) => created.push(data),
    });
    return { root, navigated, created };
}

function press(root, label) {
    const found = [...root.querySelectorAll('button')].find((node) => text(node) === label);
    assert.ok(found, `no button "${label}"`);
    found.click();
    return found;
}

function submitStep(root) {
    const form = root.querySelector('form.access-card');
    form.dispatchEvent(new form.ownerDocument.defaultView.Event('submit', {
        bubbles: true,
        cancelable: true,
    }));
}

function typeInto(root, label, value) {
    const field = [...root.querySelectorAll('form.access-card .access-field')]
        .find((node) => text(node.querySelector('.access-label')) === label);
    assert.ok(field, `no field "${label}"`);
    const input = field.querySelector('.access-input');
    input.value = value;
    input.dispatchEvent(new input.ownerDocument.defaultView.Event('input', { bubbles: true }));
    return input;
}

test('setup renders the four steps as one progress block and the shop form', () => {
    const ui = createUi();
    const { root } = mount(ui);

    assert.match(text(root.querySelector('.access-head')), /Setup New shop · step 1 of 4/);
    assert.match(text(root.querySelector('.access-status')), /Step 1 of 4/);

    const progress = root.querySelector('.access-shop > .setup-progress');
    assert.ok(progress, 'the steps sit in .setup-progress');
    assert.match(text(progress.querySelector('.setup-progress-title')), /Steps/);
    assert.deepEqual(
        [...progress.querySelectorAll('.setup-step')].map((node) => text(node)),
        ['1 Shop', '2 Owner', '3 Sachet line', '4 Money'],
    );
    assert.equal(text(progress.querySelector('[aria-current="step"]')), '1 Shop');
    assert.equal(progress.querySelectorAll('.setup-step[aria-current="step"]').length, 1);
    // The sign-up aside is only the steps: no wordmark, no shop card lines.
    assert.equal(root.querySelector('.access-shop').children.length, 1);
    assert.equal(root.querySelector('.access-shop > .setup-progress'), progress);
    assert.equal(root.querySelector('.access-shop .wordmark'), null);
    assert.doesNotMatch(text(root.querySelector('.access-shop')), /Runs · Stock · Routes · Cash/);
    assert.doesNotMatch(text(root.querySelector('.access-shop')), /Access is issued by the owner/);

    const card = root.querySelector('form.access-card');
    assert.equal(text(card.querySelector('.access-title')), 'Shop');
    assert.deepEqual(
        [...card.querySelectorAll('.access-label')].map((node) => text(node)),
        ['Trading name', 'Shop code', 'Manifest name', 'Payment instruction'],
    );
    assert.deepEqual(
        [...card.querySelectorAll('.access-actions button')].map((node) => text(node)),
        ['Access', 'Continue'],
    );
});

test('setup moves through the steps and back, and Access goes to the sign-in page', async () => {
    const ui = createUi();
    const { root, navigated } = mount(ui);

    submitStep(root);
    await settle(ui.window);
    assert.match(text(root.querySelector('.access-head')), /New shop · step 2 of 4/);
    assert.equal(text(root.querySelector('.setup-step[aria-current="step"]')), '2 Owner');
    assert.deepEqual(
        [...root.querySelectorAll('form.access-card .access-label')].map((node) => text(node)),
        ['First name', 'Last name', 'Phone or email', 'Email', 'Email code', 'Password'],
    );
    assert.deepEqual(
        [...root.querySelectorAll('form.access-card .access-actions button')].map((node) => text(node)),
        ['Back', 'Continue'],
    );

    press(root, 'Back');
    await settle(ui.window);
    assert.match(text(root.querySelector('.access-head')), /New shop · step 1 of 4/);
    assert.equal(text(root.querySelector('.setup-step[aria-current="step"]')), '1 Shop');

    press(root, 'Access');
    assert.deepEqual(navigated, ['/login']);
});

test('the sign-in card keeps the wordmark, the shop lines and the new-shop button', () => {
    const ui = createUi();
    const root = ui.document.getElementById('root');
    const navigated = [];
    ui.window.ChigaScreens.renderLogin(root, {
        tenant: 'ashaiman',
        tenantLabel: 'Ashaiman',
        shopName: 'Ashaiman Pure Water',
        ownerLogin: 'owner@chiga.local',
        notice: '',
        onSignedIn: () => {},
        onNavigate: (path) => navigated.push(path),
    });

    const shop = root.querySelector('.access-shop');
    assert.match(text(shop), /Chiga Shop Ashaiman Pure Water Ashaiman · sachet water/);
    assert.match(text(shop), /Runs · Stock · Routes · Cash/);
    assert.match(text(shop), /Access is issued by the owner/);
    assert.equal(text(shop.querySelector('.setup-progress')), '', 'no wizard steps on the sign-in card');

    press(root, 'New shop · Set up');
    assert.deepEqual(navigated, ['/setup']);
});

test('setup sends and posts the sign-up email code', async () => {
    const ui = createUi({
        routes: {
            'POST /api/v1/public/onboarding/email': (call) => ({
                email: call.body.email.toLowerCase(),
                masked: 'o***@adomnsuo.gh',
                expiresInMinutes: 15,
            }),
            'POST /api/v1/public/onboarding': {
                tenantId: 'adom-nsuo',
                shopCode: 'adom-nsuo',
                shopName: 'Adom Nsuo Pure Water',
            },
        },
    });
    const { root, created } = mount(ui);
    typeInto(root, 'Trading name', 'Adom Nsuo Pure Water');
    typeInto(root, 'Shop code', 'adom-nsuo');
    submitStep(root);
    await settle(ui.window);

    typeInto(root, 'First name', 'Ama');
    typeInto(root, 'Last name', 'Mensah');
    typeInto(root, 'Phone or email', 'owner@adomnsuo.gh');
    typeInto(root, 'Email', 'Owner@Adomnsuo.gh');
    typeInto(root, 'Password', 'Str0ng!Pass2026');

    press(root, 'Send code');
    await settle(ui.window);
    const sent = ui.calls.find((call) => call.method === 'POST'
        && call.path === '/api/v1/public/onboarding/email');
    assert.ok(sent, 'send code POST missing');
    assert.deepEqual(sent.body, {
        email: 'Owner@Adomnsuo.gh',
        shopName: 'Adom Nsuo Pure Water',
    });
    assert.match(text(root.querySelector('.screen-feedback')), /Code sent · check o\*\*\*@adomnsuo\.gh/);

    typeInto(root, 'Email code', '418207');
    submitStep(root);
    await settle(ui.window);
    assert.match(text(root.querySelector('.access-head')), /New shop · step 3 of 4/);
    submitStep(root);
    await settle(ui.window);
    assert.match(text(root.querySelector('.access-head')), /New shop · step 4 of 4/);
    submitStep(root);
    await settle(ui.window);

    const posted = ui.calls.find((call) => call.method === 'POST'
        && call.path === '/api/v1/public/onboarding');
    assert.ok(posted, 'onboarding POST missing');
    assert.equal(posted.body.ownerEmail, 'Owner@Adomnsuo.gh');
    assert.equal(posted.body.emailCode, '418207');
    assert.equal(posted.body.shopName, 'Adom Nsuo Pure Water');
    assert.equal(created.length, 1);
});

test('setup asks for an invite code when the platform requires one', async () => {
    const ui = createUi({
        routes: {
            'GET /api/v1/public/onboarding-policy': { mode: 'invite', inviteRequired: true },
        },
    });
    const { root } = mount(ui);
    await settle(ui.window);
    const labels = [...root.querySelectorAll('form.access-card .access-label')].map((node) => text(node));
    assert.deepEqual(labels, ['Trading name', 'Shop code', 'Manifest name', 'Payment instruction', 'Invite code']);
});

test('setup shows a closed card when onboarding is closed', async () => {
    const ui = createUi({
        routes: {
            'GET /api/v1/public/onboarding-policy': { mode: 'closed', inviteRequired: false },
        },
    });
    const { root, navigated } = mount(ui);
    await settle(ui.window);
    assert.match(text(root.querySelector('.access-head')), /Setup New shop · closed/);
    assert.equal(root.querySelector('form.access-card'), null);
    assert.match(text(root.querySelector('.access-card')), /Ask the platform operator for an invite/);
    press(root, 'Access');
    assert.deepEqual(navigated, ['/login']);
});
