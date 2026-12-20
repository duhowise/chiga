import { readFileSync, writeFileSync } from 'node:fs';
import { mkdtemp, rm } from 'node:fs/promises';
import { tmpdir } from 'node:os';
import path from 'node:path';
import { fileURLToPath } from 'node:url';

import { chromium, expect, test } from '@playwright/test';

const ROOT = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '../../..');
const SW_PATH = path.join(ROOT, 'src', 'Chiga.Worker', 'public', 'sw.js');
const BASE_URL = process.env.E2E_BASE_URL ?? 'http://127.0.0.1:8799';

const PRECACHED_PATHS = [
    '/',
    '/index.html',
    '/app.js',
    '/screens.js',
    '/app.css',
    '/manifest.webmanifest',
    '/icons/icon-192.png',
    '/icons/icon-512.png',
    '/icons/apple-touch-icon.png',
];

const BYPASS_PATHS = [
    '/api',
    '/bff',
    '/connect',
    '/.well-known',
    '/health',
];

async function waitForWorker(page) {
    await page.evaluate(async () => {
        await navigator.serviceWorker.ready;
    });
    await page.reload();
    await expect(page.locator('.app-shell')).toBeVisible();
    await page.waitForFunction(() => navigator.serviceWorker.controller !== null);
}

async function cacheEntries(page) {
    return page.evaluate(async () => {
        const names = await caches.keys();
        const entries = [];
        for (const name of names) {
            const cache = await caches.open(name);
            for (const request of await cache.keys()) {
                const url = new URL(request.url);
                entries.push({ cache: name, path: url.pathname, search: url.search });
            }
        }
        return { names, entries };
    });
}

function expectOriginHeaders(headers) {
    const csp = headers['content-security-policy'] ?? '';
    expect(csp).toContain("default-src 'self'");
    expect(csp).toContain("script-src 'self'");
    expect(csp).toContain("style-src 'self' 'unsafe-inline'");
    expect(csp).toContain("img-src 'self' data: blob:");
    expect(csp).toContain("connect-src 'self'");
    expect(csp).toContain("worker-src 'self'");
    expect(csp).toContain("manifest-src 'self'");
    expect(csp).toContain("object-src 'none'");
    expect(csp).toContain("base-uri 'self'");
    expect(csp).toContain("form-action 'self'");
    expect(csp).toContain("frame-ancestors 'none'");
    expect(csp).not.toContain('unsafe-eval');

    expect(headers['x-content-type-options']).toBe('nosniff');
    expect(headers['referrer-policy']).toBe('no-referrer');
    expect(headers['x-frame-options']).toBe('DENY');
    expect(headers['permissions-policy']).toBe('geolocation=(), microphone=()');
    expect(headers['strict-transport-security']).toBeUndefined();
}

test('shell rail, install prompt and update prompt follow frames 111, 112 and 113', async ({ page }) => {
    const errors = [];
    page.on('pageerror', (error) => errors.push(`pageerror: ${error.message}`));
    page.on('console', (message) => {
        if (message.type() === 'error') {
            errors.push(`console: ${message.text()}`);
        }
    });

    await page.goto('/?role=owner');
    await expect(page).toHaveTitle('NsuoSika');
    await expect(page.locator('.wordmark')).toHaveText('NsuoSika');
    await expect(page.locator('.wordmark-sub')).toHaveText('nsuo · sika');
    await expect(page.locator('.role-badge')).toContainText('Owner');
    await expect(page.locator('.role-badge')).toContainText('Auntie Akos');
    await expect(page.locator('.rail-pinned')).toHaveText('Approvals');
    await expect(page.locator('.rail-withheld')).toHaveText('Not in this role · ledger reports · accountant');
    await expect(page.locator('.rail-signout')).toHaveText('Sign out');
    await expect(page.locator('.header-title')).toHaveText('Overview');
    expect((await page.locator('.header-top').boundingBox()).height).toBe(56);

    const setup = page.locator('.setup-disclosure');
    await expect(setup).toHaveAttribute('aria-expanded', 'false');
    await expect(setup).toContainText('Setup · 10');
    await expect(page.locator('.rail-item', { hasText: 'Product lines' })).toHaveCount(0);
    await expect(page.locator('.rail-item')).toHaveCount(17);

    await setup.click();
    await expect(setup).toHaveAttribute('aria-expanded', 'true');
    await expect(setup).toContainText('Setup · 10');
    await expect(page.locator('.rail-item')).toHaveCount(27);
    await expect(page.locator('.rail-item', { hasText: 'Product lines' })).toBeVisible();

    await page.locator('.rail-item', { hasText: 'Product lines' }).click();
    await expect(page.locator('.header-title')).toHaveText('Product lines');
    await expect(setup).toHaveAttribute('aria-expanded', 'true');
    // Active inside Setup stays open.
    await setup.click();
    await expect(setup).toHaveAttribute('aria-expanded', 'true');

    await page.locator('.rail-item', { hasText: 'Overview' }).click();
    await expect(setup).toHaveAttribute('aria-expanded', 'false');
    await expect(page.locator('.header-title')).toHaveText('Overview');

    await page.goto('/?role=supervisor');
    await expect(page.locator('.role-badge')).toContainText('Supervisor');
    await expect(page.locator('.rail-pinned')).toHaveText('Load-out');
    await expect(page.locator('.setup-disclosure')).toHaveCount(0);

    await page.goto('/?role=qa');
    await expect(page.locator('.rail-pinned')).toHaveText('Release queue');

    await page.goto('/?role=accountant');
    await expect(page.locator('.rail-pinned')).toHaveText('Day close');

    await page.goto('/?role=rider');
    await expect(page.locator('.rail')).toHaveCount(0);
    await expect(page.locator('.phone-tab')).toHaveCount(3);
    await expect(page.locator('.phone-tab[aria-current="page"]')).toHaveText('Today');
    await expect(page.locator('.phone-tab', { hasText: 'Stops' })).toBeVisible();
    await expect(page.locator('.phone-tab', { hasText: 'Cash' })).toBeVisible();
    await page.context().setOffline(true);
    await expect(page.locator('.phone-offline-chip')).toHaveText('Offline');
    await page.context().setOffline(false);
    await expect(page.locator('.phone-offline-chip')).toHaveCount(0);

    await page.goto('/?role=owner');
    await expect(page.locator('.rail-pinned')).toHaveText('Approvals');
    await expect(page.locator('select')).toHaveCount(0);

    await waitForWorker(page);

    // The browser's install event is captured and waits for the operator.
    const install = await page.evaluate(() => {
        const event = new Event('beforeinstallprompt', { cancelable: true });
        event.prompt = async () => {
            window.__e2eInstallPrompted = true;
        };
        event.userChoice = Promise.resolve({ outcome: 'accepted' });
        window.dispatchEvent(event);
        return { prevented: event.defaultPrevented, prompted: window.__e2eInstallPrompted ?? false };
    });
    expect(install.prevented).toBe(true);
    expect(install.prompted).toBe(false);

    const strip = page.locator('.header-status-strip');
    await expect(strip).toBeVisible();
    await expect(strip).toHaveAttribute('role', 'status');
    expect((await strip.boundingBox()).height).toBe(44);
    await expect(strip).toContainText('Installable');
    await expect(strip).toContainText('Install · home screen');
    const installCard = page.locator('.shell-state[data-state="installable"]');
    await expect(installCard).toContainText('Installable');
    await expect(installCard).toContainText('Install · home screen');
    await expect(installCard).not.toContainText('Installed');
    await strip.getByRole('button', { name: 'Install' }).click();
    await expect(page.locator('.header-status-strip')).toHaveCount(0);
    await expect(installCard).toHaveCount(0);
    expect((await page.locator('.header-top').boundingBox()).height).toBe(56);
    expect(await page.evaluate(() => window.__e2eInstallPrompted)).toBe(true);

    // A changed worker waits; Update available shows first, Update required
    // outranks it, and the operator's Reload is the only thing that reloads.
    const original = readFileSync(SW_PATH, 'utf8');
    await page.evaluate(() => {
        window.__e2eNoAutoReload = 'same-document';
    });
    try {
        writeFileSync(SW_PATH, `${original}\n// e2e update ${Date.now()}\n`);
        await page.evaluate(async () => {
            const registration = await navigator.serviceWorker.getRegistration();
            await registration?.update();
        });

        await expect(page.locator('.header-status-strip')).toContainText('Update available', { timeout: 20_000 });
        await expect(page.locator('.header-status-strip')).toContainText('Update · available');
        await expect(page.locator('.header-status-strip').getByRole('button', { name: 'Reload' })).toBeVisible();
        await expect(page.locator('.shell-state[data-state="updateAvailable"]')).toContainText('Update available');

        await page.waitForTimeout(500);
        expect(await page.evaluate(() => window.__e2eNoAutoReload)).toBe('same-document');

        await page.evaluate(() => window.dispatchEvent(new Event('chiga:update-required')));
        const stripForReload = page.locator('.header-status-strip');
        await expect(stripForReload).toContainText('Update required');
        await expect(stripForReload).toContainText('Update · required');
        await expect(page.locator('.shell-state[data-state="updateRequired"]')).toContainText('Update required');

        await Promise.all([
            page.waitForEvent('load'),
            stripForReload.getByRole('button', { name: 'Reload' }).click(),
        ]);

        await expect(page.locator('.app-shell')).toBeVisible();
        expect(await page.evaluate(() => window.__e2eNoAutoReload)).toBeUndefined();
        await expect(page.locator('.header-status-strip')).toHaveCount(0);
        await expect(page.locator('.shell-state[data-state="updateRequired"]')).toHaveCount(0);
        await page.waitForFunction(() => navigator.serviceWorker.controller !== null);
        const workerState = await page.evaluate(async () => {
            await navigator.serviceWorker.ready;
            const registration = await navigator.serviceWorker.getRegistration();
            return { waiting: registration?.waiting !== null };
        });
        expect(workerState.waiting).toBe(false);
    } finally {
        writeFileSync(SW_PATH, original);
    }

    expect(errors).toEqual([]);
});

test('installed display mode shows Installed with no strip', async ({ browser }) => {
    const context = await browser.newContext({ baseURL: BASE_URL });
    await context.addInitScript(() => {
        const original = window.matchMedia.bind(window);
        window.matchMedia = (query) => {
            if (query === '(display-mode: standalone)') {
                return {
                    matches: true,
                    media: query,
                    onchange: null,
                    addEventListener() {},
                    removeEventListener() {},
                    addListener() {},
                    removeListener() {},
                    dispatchEvent() { return false; },
                };
            }
            return original(query);
        };
    });
    const page = await context.newPage();
    await page.goto('/?role=owner');
    await expect(page.locator('.shell-state[data-state="installed"]')).toContainText('Installed');
    await expect(page.locator('.shell-state[data-state="installed"]')).toContainText('Installed · home screen');
    await expect(page.locator('.header-status-strip')).toHaveCount(0);
    await context.close();
});

test('offline cold start serves the shell and keeps API, auth and health out of Cache Storage', async ({ page, context }) => {
    await page.goto('/?role=owner');
    await waitForWorker(page);

    const online = await page.evaluate(async () => {
        const probe = async (url) => {
            const response = await fetch(url, { credentials: 'include', headers: { accept: 'application/json' } });
            return { status: response.status, contentType: response.headers.get('content-type') ?? '' };
        };
        return {
            branding: await probe('/api/v1/tenants/tema/branding'),
            health: await probe('/health'),
            bff: await probe('/bff/user'),
            wellKnown: await probe('/.well-known/openid-configuration'),
            connect: await probe('/connect/authorize'),
        };
    });
    expect(online.branding.status).toBe(200);
    expect(online.branding.contentType).toContain('application/json');
    expect(online.health.status).toBe(200);
    expect(online.bff.status).toBe(404);
    expect(online.bff.contentType).not.toContain('text/html');
    expect(online.wellKnown.status).toBe(404);
    expect(online.wellKnown.contentType).not.toContain('text/html');
    expect(online.connect.status).toBe(404);
    expect(online.connect.contentType).not.toContain('text/html');

    const cachedOnline = await cacheEntries(page);
    expect(cachedOnline.names.length).toBeGreaterThan(0);
    expect(cachedOnline.names.every((name) => name.startsWith('chiga-shell-'))).toBe(true);
    const pathsOnline = cachedOnline.entries.map((entry) => entry.path);
    for (const bypass of BYPASS_PATHS) {
        expect(pathsOnline.some((entryPath) => entryPath === bypass || entryPath.startsWith(`${bypass}/`))).toBe(false);
    }
    for (const path of ['/api/v1/tenants/tema/branding', '/health', '/bff/user', '/.well-known/openid-configuration', '/connect/authorize']) {
        expect(pathsOnline).not.toContain(path);
    }
    for (const path of PRECACHED_PATHS) {
        expect(pathsOnline).toContain(path);
    }
    expect(pathsOnline.every((entryPath) => PRECACHED_PATHS.includes(entryPath))).toBe(true);

    await context.setOffline(true);
    await page.reload();
    await expect(page.locator('.app-shell')).toBeVisible();
    await expect(page).toHaveTitle('NsuoSika');
    await expect(page.locator('.wordmark')).toHaveText('NsuoSika');
    await expect(page.locator('.header-status-strip')).toContainText('Offline · other roles');
    await expect(page.locator('.header-status-strip')).toContainText('Connection required');
    await expect(page.locator('.shell-state[data-state="offline"]')).toContainText('Connection required');

    // A fresh navigation while offline must still cold-start the shell.
    await page.goto('/?role=owner&cold-start=1');
    await expect(page.locator('.app-shell')).toBeVisible();
    await expect(page.locator('.wordmark')).toHaveText('NsuoSika');
    await expect(page.locator('.header-status-strip')).toContainText('Offline · other roles');

    // Offline outranks install; API and auth fetches fail and were never cached.
    await page.evaluate(() => {
        const event = new Event('beforeinstallprompt', { cancelable: true });
        event.prompt = async () => {};
        event.userChoice = Promise.resolve({ outcome: 'dismissed' });
        window.dispatchEvent(event);
    });
    await expect(page.locator('.header-status-strip')).toContainText('Offline · other roles');
    await expect(page.locator('.shell-state[data-state="offline"]')).toBeVisible();

    const offline = await page.evaluate(async () => {
        const probe = async (url) => {
            try {
                const response = await fetch(url, { credentials: 'include' });
                return { status: response.status };
            } catch {
                return { failed: true };
            }
        };
        const cached = await Promise.all([
            caches.match('/api/v1/tenants/tema/branding'),
            caches.match('/health'),
            caches.match('/bff/user'),
            caches.match('/manifest.webmanifest'),
        ]);
        return {
            branding: await probe('/api/v1/tenants/tema/branding'),
            health: await probe('/health'),
            bff: await probe('/bff/user'),
            cached: cached.map((entry) => entry !== undefined),
        };
    });
    expect(offline.branding.failed).toBe(true);
    expect(offline.health.failed).toBe(true);
    expect(offline.bff.failed).toBe(true);
    expect(offline.cached).toEqual([false, false, false, true]);

    await context.setOffline(false);
    await page.waitForFunction(() => navigator.onLine === true);
    await expect(page.locator('.header-status-strip')).toContainText('Installable');
    await expect(page.locator('.header-status-strip')).toContainText('Install · home screen');
    await page.locator('.header-status-strip').getByRole('button', { name: 'Install' }).click();
    await expect(page.locator('.header-status-strip')).toHaveCount(0);

    const cachedAfter = await cacheEntries(page);
    const pathsAfter = cachedAfter.entries.map((entry) => entry.path);
    expect(pathsAfter.every((entryPath) => PRECACHED_PATHS.includes(entryPath))).toBe(true);
});

test('manifest is installable and every origin response carries the security policy', async ({ request }) => {
    // Chrome reports `in-incognito` for Playwright's default incognito context;
    // a persistent profile exercises the real installability criteria.
    const profileDir = await mkdtemp(path.join(tmpdir(), 'chiga-pwa-profile-'));
    const context = await chromium.launchPersistentContext(profileDir, {
        channel: process.env.E2E_CHANNEL ?? 'chrome',
        headless: true,
        baseURL: BASE_URL,
    });
    try {
        const page = await context.newPage();
        await page.goto('/?role=owner');
        await waitForWorker(page);
        await expect(page.locator('link[rel="manifest"]')).toHaveAttribute('href', '/manifest.webmanifest');

        const cdp = await context.newCDPSession(page);
        const manifest = await cdp.send('Page.getAppManifest');
        expect(manifest.errors).toEqual([]);
        expect(manifest.url).toContain('/manifest.webmanifest');
        const parsed = JSON.parse(manifest.data);
        expect(parsed.name).toBe('NsuoSika');
        expect(parsed.short_name).toBe('NsuoSika');
        expect(parsed.display).toBe('standalone');
        expect(parsed.start_url).toBe('/');
        expect(parsed.scope).toBe('/');
        expect(parsed.icons).toHaveLength(2);
        expect(parsed.icons.map((icon) => icon.sizes)).toEqual(['192x192', '512x512']);

        const installability = await cdp.send('Page.getInstallabilityErrors');
        expect(installability.installabilityErrors).toEqual([]);
    } finally {
        await context.close();
        await rm(profileDir, { recursive: true, force: true });
    }

    const shell = await request.get('/');
    expect(shell.status()).toBe(200);
    expect(shell.headers()['content-type']).toContain('text/html');
    expect(shell.headers()['cache-control']).toBe('no-cache, must-revalidate');
    expectOriginHeaders(shell.headers());
    expect(await shell.text()).toContain('<div id="root"></div>');

    const login = await request.get('/login');
    expect(login.status()).toBe(200);
    expect(login.headers()['content-type']).toContain('text/html');
    expect(login.headers()['cache-control']).toBe('no-cache, must-revalidate');
    expectOriginHeaders(login.headers());
    expect(await login.text()).toContain('<div id="root"></div>');

    const missing = await request.get('/missing.js');
    expect(missing.status()).toBe(404);
    expect(missing.headers()['content-type'] ?? '').not.toContain('text/html');
    expectOrgHeadersOn404(missing.headers());

    const sw = await request.get('/sw.js');
    expect(sw.status()).toBe(200);
    expect(sw.headers()['content-type']).toContain('javascript');
    expect(sw.headers()['cache-control']).toBe('no-cache, must-revalidate');
    expectOriginHeaders(sw.headers());
    const swBody = await sw.text();
    expect(swBody).toContain('chiga-shell-');
    for (const bypass of BYPASS_PATHS) {
        expect(swBody).toContain(`'${bypass}'`);
    }

    const manifestResponse = await request.get('/manifest.webmanifest');
    expect(manifestResponse.status()).toBe(200);
    expect(manifestResponse.headers()['content-type']).toContain('application/manifest+json');
    expect(manifestResponse.headers()['cache-control']).toBe('no-cache, must-revalidate');
    expectOriginHeaders(manifestResponse.headers());
    expect(JSON.parse(await manifestResponse.text()).name).toBe('NsuoSika');

    const appJs = await request.get('/app.js');
    expect(appJs.status()).toBe(200);
    expect(appJs.headers()['cache-control']).toBe('no-cache, must-revalidate');
    expectOriginHeaders(appJs.headers());

    const icon = await request.get('/icons/icon-192.png');
    expect(icon.status()).toBe(200);
    expect(icon.headers()['content-type']).toContain('image/png');
    expect(icon.headers()['cache-control']).toBe('public, max-age=31536000, immutable');
    expectOriginHeaders(icon.headers());

    const health = await request.get('/health');
    expect(health.status()).toBe(200);
    expect(health.headers()['content-type']).toContain('application/json');
    expect(health.headers()['cache-control']).toBe('no-store');
    expectOriginHeaders(health.headers());

    const branding = await request.get('/api/v1/tenants/tema/branding');
    expect(branding.status()).toBe(200);
    expect(branding.headers()['content-type']).toContain('application/json');
    expect(branding.headers()['cache-control']).toBe('no-store');
    expectOriginHeaders(branding.headers());

    for (const path of ['/api/unknown', '/bff/user', '/.well-known/openid-configuration', '/connect/authorize']) {
        const response = await request.get(path);
        expect(response.status(), path).toBe(404);
        expect(response.headers()['content-type'] ?? '', path).not.toContain('text/html');
        expect(response.headers()['cache-control'], path).toBe('no-store');
        expectOriginHeaders(response.headers());
        expect(await response.text(), path).not.toContain('<div id="root"></div>');
    }
});

function expectOrgHeadersOn404(headers) {
    expectOriginHeaders(headers);
    expect(headers['cache-control']).toBe('no-cache, must-revalidate');
}
