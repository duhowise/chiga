import test from 'node:test';
import assert from 'node:assert/strict';
import { createUi, panel, openDetails, fill, submit, text, settle, summaries } from './harness.mjs';

function submitCard(root) {
    const form = root.querySelector('form.access-card');
    form.dispatchEvent(new form.ownerDocument.defaultView.Event('submit', {
        bubbles: true,
        cancelable: true,
    }));
}

function signInOptions(overrides = {}) {
    return {
        tenant: 'ashaiman',
        tenantLabel: 'Ashaiman',
        shopName: 'Ashaiman Pure Water',
        ownerLogin: 'owner@adomops.gh',
        notice: '',
        onSignedIn: () => {},
        onNavigate: () => {},
        ...overrides,
    };
}

test('sign-in forgot password sends a code and resets with a new password', async () => {
    const ui = createUi({
        routes: {
            'POST /access/password/forgot': { accepted: true },
            'POST /access/password/reset': { reset: true },
        },
    });
    const root = ui.document.getElementById('root');
    ui.window.ChigaScreens.renderLogin(root, signInOptions());

    const card = root.querySelector('form.access-card');
    assert.doesNotMatch(text(card), /Reset · ask the owner/);
    const forgot = [...card.querySelectorAll('button')]
        .find((node) => text(node) === 'Forgot password?');
    assert.ok(forgot, 'forgot password button exists');

    forgot.click();
    assert.equal(text(root.querySelector('.access-title')), 'Reset password');
    assert.deepEqual(
        [...root.querySelectorAll('form.access-card .access-label')].map((node) => text(node)),
        ['Phone or email'],
    );
    const loginInput = root.querySelector('input[name="login"]');
    loginInput.value = 'owner@adomops.gh';
    submitCard(root);
    await settle(ui.window);

    const forgotCall = ui.calls.find((call) => call.method === 'POST' && call.path === '/access/password/forgot');
    assert.ok(forgotCall, 'forgot posted');
    assert.deepEqual(forgotCall.body, { login: 'owner@adomops.gh' });

    assert.equal(text(root.querySelector('.access-title')), 'Reset password');
    assert.match(text(root.querySelector('.access-notice')), /If that login has a verified email on file/);
    assert.deepEqual(
        [...root.querySelectorAll('form.access-card .access-label')].map((node) => text(node)),
        ['Code', 'New password'],
    );

    root.querySelector('input[name="code"]').value = '123456';
    root.querySelector('input[name="password"]').value = 'new-owner-pass';
    submitCard(root);
    await settle(ui.window);

    const resetCall = ui.calls.find((call) => call.method === 'POST' && call.path === '/access/password/reset');
    assert.ok(resetCall, 'reset posted');
    assert.equal(resetCall.body.login, 'owner@adomops.gh');
    assert.equal(resetCall.body.code, '123456');
    assert.ok(resetCall.body.prehash || resetCall.body.password === 'new-owner-pass',
        'reset carries a prehash or the plain password');

    assert.equal(text(root.querySelector('.access-title')), 'Access');
    assert.match(text(root.querySelector('.access-notice')), /Password reset · sign in/);
});

test('roles email card sends a code, asks for the code and verifies the address', async () => {
    const email = {
        email: null,
        masked: null,
        verified: false,
        verifiedAt: null,
        mailReady: true,
        notice: null,
    };
    const ui = createUi({
        routes: {
            'GET /access/roles': { defaultCount: 5, customCount: 0, catalog: [], roles: [] },
            'GET /access/users': { users: [] },
            'GET /access/email': () => ({ ...email }),
            'POST /access/email': (call) => {
                email.email = 'owner@adomops.gh';
                email.masked = 'o***@adomops.gh';
                email.notice = 'Code sent';
                return { ...email, notice: 'Code sent' };
            },
            'POST /access/email/verify': (call) => {
                email.verified = true;
                email.notice = 'Email verified';
                return { ...email, notice: 'Email verified' };
            },
        },
    });

    const first = await ui.render('Roles');
    const firstCard = panel(first.node, 'Email');
    assert.ok(firstCard, 'email panel exists');
    assert.match(text(firstCard), /No email on file/);
    const sendForm = openDetails(firstCard, 'Email address');
    fill(sendForm, 'Email address', 'Owner@AdomOps.gh');
    await submit(sendForm);
    assert.equal(first.ctx.refreshes, 1);
    const sendCall = ui.calls.find((call) => call.method === 'POST' && call.path === '/access/email');
    assert.ok(sendCall, 'email posted');
    assert.deepEqual(sendCall.body, { email: 'Owner@AdomOps.gh' });

    const second = await ui.render('Roles');
    const secondCard = panel(second.node, 'Email');
    assert.match(text(secondCard), /o\*\*\*@adomops\.gh · Not verified/);
    assert.match(text(secondCard), /Code sent · check the inbox/);
    const verifyForm = openDetails(secondCard, 'Verify code');
    fill(verifyForm, 'Code', '123456');
    await submit(verifyForm);
    assert.equal(second.ctx.refreshes, 1);
    const verifyCall = ui.calls.find((call) => call.method === 'POST' && call.path === '/access/email/verify');
    assert.ok(verifyCall, 'verify posted');
    assert.deepEqual(verifyCall.body, { code: '123456' });
});

test('roles email card hides the send form when mail is not set up', async () => {
    const ui = createUi({
        routes: {
            'GET /access/roles': { defaultCount: 5, customCount: 0, catalog: [], roles: [] },
            'GET /access/users': { users: [] },
            'GET /access/email': {
                email: 'owner@adomops.gh',
                masked: 'o***@adomops.gh',
                verified: false,
                verifiedAt: null,
                mailReady: false,
                notice: null,
            },
        },
    });
    const { node } = await ui.render('Roles');
    const card = panel(node, 'Email');
    assert.match(text(card), /o\*\*\*@adomops\.gh · Not verified/);
    assert.match(text(card), /Email sending is not set up for this shop yet/);
    assert.deepEqual(summaries(card), []);
});
