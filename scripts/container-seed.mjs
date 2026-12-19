#!/usr/bin/env node
// Waits for the local worker to become healthy, then loads the canonical
// Ashaiman Tuesday fixture into the configured tenant and seeds the demo
// access accounts. Used by both the container entrypoint and scripts/dev.sh
// so the local stack comes up with demo data and a working sign-in. Safe to
// run on every start: the fixture loader replaces the same business day in
// place and existing accounts are looked up, never duplicated.

import { readFileSync } from 'node:fs';
import { fileURLToPath } from 'node:url';

const base = (process.env.CHIGA_BASE_URL ?? 'http://127.0.0.1:8787').replace(/\/$/, '');
const tenant = process.env.CHIGA_TENANT ?? 'ashaiman';
const fixturePath = process.env.CHIGA_FIXTURE
    ?? fileURLToPath(new URL('../docs/product/fixtures/ashaiman-tuesday.json', import.meta.url));
const ownerLogin = process.env.CHIGA_OWNER_LOGIN ?? 'owner@nsuosika.local';
const ownerPassword = process.env.CHIGA_OWNER_PASSWORD ?? 'NsuoSika2026!';
const ownerName = process.env.CHIGA_OWNER_NAME ?? 'Auntie Akos';
const demoPassword = process.env.CHIGA_DEMO_PASSWORD ?? 'NsuoSika2026!';
const demoUsers = [
    { name: 'Yaw Mensah', login: 'supervisor@nsuosika.local', role: 'supervisor' },
    { name: 'Auntie Akos', login: 'qa@nsuosika.local', role: 'qa' },
    { name: 'Comfort Boateng', login: 'accountant@nsuosika.local', role: 'accountant' },
];

const tenantBase = `${base}/api/v1/tenants/${encodeURIComponent(tenant)}`;

const sleep = (milliseconds) => new Promise((resolve) => setTimeout(resolve, milliseconds));

async function waitForHealth(timeoutMs = 180_000) {
    const deadline = Date.now() + timeoutMs;
    let lastError = null;
    while (Date.now() < deadline) {
        try {
            const response = await fetch(`${base}/health`);
            if (response.ok) {
                return true;
            }
            lastError = new Error(`health returned ${response.status}`);
        } catch (error) {
            lastError = error;
        }
        await sleep(500);
    }
    throw new Error(`worker did not become healthy: ${lastError?.message ?? 'timeout'}`);
}

async function readJson(response) {
    const text = await response.text();
    try {
        return text.length > 0 ? JSON.parse(text) : null;
    } catch {
        return { error: text.slice(0, 200) };
    }
}

async function api(path, { method = 'GET', cookie = '', csrf = '', body } = {}) {
    const headers = { accept: 'application/json' };
    if (cookie) {
        headers.cookie = cookie;
    }
    if (csrf) {
        headers['x-csrf-token'] = csrf;
    }
    if (body !== undefined) {
        headers['content-type'] = 'application/json';
    }
    const response = await fetch(`${tenantBase}${path}`, {
        method,
        headers,
        body: body === undefined ? undefined : JSON.stringify(body),
    });
    return { response, data: await readJson(response) };
}

async function seedFixture() {
    const fixture = readFileSync(fixturePath, 'utf8');
    const response = await fetch(`${tenantBase}/fixture/load`, {
        method: 'POST',
        headers: { accept: 'application/json', 'content-type': 'application/json' },
        body: fixture,
    });
    const text = await response.text();
    if (!response.ok) {
        throw new Error(`fixture load refused (${response.status}): ${text.slice(0, 300)}`);
    }
    console.log(`container seed loaded · tenant ${tenant} · ${text.slice(0, 220)}`);
    const loaded = text.length > 0 ? JSON.parse(text) : null;
    if (loaded?.businessDate) {
        await fetch(`${tenantBase}/meta/business_date`, {
            method: 'PUT',
            headers: { 'content-type': 'text/plain' },
            body: loaded.businessDate,
        });
    }
    try {
        return JSON.parse(fixture);
    } catch {
        return null;
    }
}

function titleCase(value) {
    const text = String(value || '').trim().toLowerCase();
    return text.length === 0 ? '' : text[0].toUpperCase() + text.slice(1);
}

async function seedCustomers(session, fixtureDocument) {
    const fixtures = fixtureDocument?.master?.customers ?? [];
    if (fixtures.length === 0) {
        return;
    }
    const existing = await api('/dispatch/customers', { cookie: session.cookie });
    const codes = new Set(
        (existing.data?.items ?? []).map((row) => String(row.code).toUpperCase()),
    );
    let created = 0;
    for (const customer of fixtures) {
        const code = String(customer.code ?? '').trim();
        if (!code || codes.has(code.toUpperCase())) {
            continue;
        }
        const type = titleCase(customer.type || customer.channel || 'retailer');
        const tier = type === 'Institution' || type === 'Distributor' ? type : 'Retail';
        const result = await api('/dispatch/customers', {
            method: 'POST',
            cookie: session.cookie,
            csrf: session.csrf,
            body: {
                code,
                name: customer.name,
                area: customer.area || 'Ashaiman',
                phone: customer.phone || null,
                type,
                tier,
                creditLimitMinor: customer.creditLimitMinor ?? 0,
                creditDays: customer.creditTermsDays ?? 0,
            },
        });
        if (result.response.ok) {
            codes.add(code.toUpperCase());
            created += 1;
        } else if (result.response.status !== 409) {
            console.warn(
                `container seed customer ${code} skipped (${result.response.status})`,
            );
        }
    }
    if (created > 0) {
        console.log(`container seed customers ready · ${created} added`);
    }
}

async function ensureOwner() {
    const { response, data } = await api('/access/bootstrap', {
        method: 'POST',
        body: { name: ownerName, login: ownerLogin, password: ownerPassword },
    });
    if (response.status === 201) {
        console.log(`container seed owner created · ${ownerLogin}`);
        return;
    }
    if (response.status === 409) {
        console.log('container seed owner exists · retaining existing access');
        return;
    }
    console.warn(
        `container seed owner bootstrap skipped (${response.status}): ${data?.error ?? 'declined'}`,
    );
}

async function signInOwner() {
    const { response, data } = await api('/access/sessions', {
        method: 'POST',
        body: { login: ownerLogin, password: ownerPassword },
    });
    if (!response.ok || !data?.csrfToken) {
        console.warn('container seed demo users skipped · owner sign-in unavailable');
        return null;
    }
    const cookieHeader = response.headers.getSetCookie?.()[0]
        ?? response.headers.get('set-cookie')
        ?? '';
    const cookie = cookieHeader.split(';')[0];
    if (!cookie) {
        console.warn('container seed demo users skipped · no session cookie');
        return null;
    }
    return { cookie, csrf: data.csrfToken };
}

async function seedDemoUsers(session) {
    const users = await api('/access/users', { cookie: session.cookie });
    const byLogin = new Map(
        (users.data?.users ?? []).map((user) => [String(user.login).toLowerCase(), user]),
    );

    for (const demo of demoUsers) {
        let user = byLogin.get(demo.login.toLowerCase());
        if (!user) {
            const created = await api('/access/users', {
                method: 'POST',
                cookie: session.cookie,
                csrf: session.csrf,
                body: { name: demo.name, login: demo.login, password: demoPassword },
            });
            if (created.response.status === 201 && created.data?.id) {
                user = created.data;
                byLogin.set(demo.login.toLowerCase(), user);
            } else if (created.response.status !== 409) {
                console.warn(
                    `container seed user ${demo.login} skipped (${created.response.status}): `
                    + `${created.data?.error ?? 'declined'}`,
                );
                continue;
            } else {
                const refreshed = await api('/access/users', { cookie: session.cookie });
                user = (refreshed.data?.users ?? []).find(
                    (row) => String(row.login).toLowerCase() === demo.login.toLowerCase(),
                );
            }
        }
        if (!user?.id) {
            continue;
        }
        const member = await api(`/access/roles/${encodeURIComponent(demo.role)}/members/${user.id}`, {
            method: 'PUT',
            cookie: session.cookie,
            csrf: session.csrf,
        });
        if (!member.response.ok) {
            console.warn(
                `container seed role ${demo.role} for ${demo.login} refused (${member.response.status})`,
            );
        }
    }
    console.log(`container seed demo users ready · ${demoUsers.map((row) => row.login).join(', ')}`);
}

try {
    await waitForHealth();
    const fixtureDocument = await seedFixture();
    await ensureOwner();
    const session = await signInOwner();
    if (session) {
        await seedDemoUsers(session);
        await seedCustomers(session, fixtureDocument);
    }
} catch (error) {
    console.error(`container seed failed: ${error?.message ?? error}`);
    process.exitCode = 1;
}
