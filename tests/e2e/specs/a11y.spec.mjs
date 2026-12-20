import { readFileSync } from 'node:fs';
import { createRequire } from 'node:module';
import { expect, test } from '@playwright/test';

const require = createRequire(import.meta.url);
const AXE = readFileSync(require.resolve('axe-core/axe.min.js'), 'utf8');
const TENANT = 'adom-nsuo';
const TODAY_ROUTE = `**/api/v1/tenants/${TENANT}/dispatch/rider/today*`;

const TODAY = {
    businessDate: '2026-12-01',
    dateLabel: '1 December 2026',
    shopName: 'Adom Nsuo Pure Water',
    riderCode: 'R-001',
    riderName: 'Musah Ibrahim',
    vehiclePlate: 'GT-4521-24',
    tripNo: 'T-1201-A',
    routeName: 'ASH-01 Ashaiman',
    routeCode: 'ASH-01',
    headerLabel: 'ASH-01 · T-1201-A',
    tripStatus: 'open',
    tripOpen: true,
    asOf: '2026-12-01T12:20:00Z',
    asOfLabel: '12:20',
    stopCount: 2,
    recordedCount: 0,
    skippedCount: 0,
    pendingCount: 0,
    progressLabel: '0 of 2 stops recorded',
    stops: [
        {
            stopId: 'T-1201-A:1',
            sequence: 1,
            customerCode: 'C-006',
            customerName: 'Sister Efua',
            plannedBags: 10,
            unitPriceMinor: 1200,
            unitPriceLabel: 'GH¢12.00',
            plannedValueMinor: 12000,
            plannedValueLabel: 'GH¢120.00',
            creditLimitMinor: 0,
            creditLimitLabel: 'GH¢0.00',
            creditAvailableMinor: 0,
            creditAvailableLabel: 'GH¢0.00',
            status: 'to_record',
            statusLabel: 'To record',
            recordedBags: 0,
            paymentMode: '',
            paymentModeLabel: '',
            recordedValueMinor: 0,
            recordedValueLabel: 'GH¢0.00',
            recordedLabel: '',
            pendingBags: 0,
            pendingValueMinor: 0,
            pendingValueLabel: '',
            pendingLabel: '',
            pendingRequestNo: null,
            countedAsServed: false,
            reason: null,
        },
        {
            stopId: 'T-1201-A:2',
            sequence: 2,
            customerCode: 'C-001',
            customerName: 'Tema Station Kiosk',
            plannedBags: 30,
            unitPriceMinor: 1200,
            unitPriceLabel: 'GH¢12.00',
            plannedValueMinor: 36000,
            plannedValueLabel: 'GH¢360.00',
            creditLimitMinor: 20000,
            creditLimitLabel: 'GH¢200.00',
            creditAvailableMinor: 5600,
            creditAvailableLabel: 'GH¢56.00',
            status: 'to_record',
            statusLabel: 'To record',
            recordedBags: 0,
            paymentMode: '',
            paymentModeLabel: '',
            recordedValueMinor: 0,
            recordedValueLabel: 'GH¢0.00',
            recordedLabel: '',
            pendingBags: 0,
            pendingValueMinor: 0,
            pendingValueLabel: '',
            pendingLabel: '',
            pendingRequestNo: null,
            countedAsServed: false,
            reason: null,
        },
    ],
    skipReasons: ['Shop closed', 'Owner absent', 'Refused delivery'],
    money: {
        cashMinor: 0, cashLabel: 'GH¢0.00',
        momoMinor: 0, momoLabel: 'GH¢0.00',
        creditMinor: 0, creditLabel: 'GH¢0.00',
    },
};

function todayWithRecordedSister() {
    const copy = JSON.parse(JSON.stringify(TODAY));
    const sister = copy.stops[0];
    sister.status = 'recorded';
    sister.statusLabel = 'Recorded';
    sister.recordedBags = 10;
    sister.paymentMode = 'cash';
    sister.recordedValueMinor = 12000;
    sister.recordedValueLabel = 'GH¢120.00';
    sister.recordedLabel = '10 bags · GH¢120.00 cash · stop 1';
    sister.countedAsServed = true;
    copy.recordedCount = 1;
    copy.progressLabel = '1 of 2 stops recorded';
    copy.money.cashMinor = 12000;
    copy.money.cashLabel = 'GH¢120.00';
    return copy;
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
        help: item.help,
        targets: item.nodes.map((node) => node.target.join(' ')),
    }));
    expect(violations, `${label}: blocking axe findings`).toEqual([]);
    return result;
}

async function openRider(page, context) {
    await context.route(TODAY_ROUTE, (route) => route.fulfill({
        status: 200,
        contentType: 'application/json',
        body: JSON.stringify(TODAY),
    }));
    await page.goto(`/?role=rider&tenant=${TENANT}`);
    await expect(page.locator('.rider-pin-setup')).toBeVisible();
    await page.locator('input[aria-label="New PIN"]').fill('123456');
    await page.locator('input[aria-label="Confirm PIN"]').fill('123456');
    await page.getByRole('button', { name: 'Set PIN and unlock' }).click();
    await expect(page.locator('.rider-handset')).toBeVisible();
}

async function captureOfflineCash(page, context) {
    await context.setOffline(true);
    const sister = page.locator('.rider-stop').filter({ hasText: 'Sister Efua' });
    await sister.getByRole('button', { name: 'Cash', exact: true }).click();
    await page.locator('.rider-sheet').getByRole('button', { name: 'Record · queue offline' }).click();
    await expect(page.locator('.rider-handset')).toBeVisible();
    await context.setOffline(false);
    await page.waitForFunction(() => navigator.onLine === true);
    await page.evaluate(() => sessionStorage.setItem('chiga.csrf', 'test-csrf'));
}

async function sendQueued(page, count) {
    await page.locator('.rider-foot').getByRole('button', { name: `Sync ${count} events` }).click();
    await page.locator('.rider-sheet').getByRole('button', { name: `Send ${count} events` }).click();
}

test('shell roles and states pass axe with zero blocking findings', async ({ page, context }) => {
    for (const role of ['owner', 'supervisor', 'qa', 'accountant', 'platform', 'rider']) {
        await page.goto(`/?role=${role}`);
        await expect(page.locator('.app-shell')).toBeVisible();
        await axe(page, `shell ${role}`);
    }

    await page.goto('/?role=platform');
    const platformItems = await page.locator('.rail-item').allTextContents();
    expect(platformItems).toEqual([
        'Tenants', 'Tenant health', 'Alerts', 'Health', 'Telemetry', 'Backup',
    ]);
    await expect(page.locator('.rail-withheld')).toHaveText('Not in this role · shop ledgers · shop users');

    await page.goto('/?role=owner');
    await expect(page.locator('.setup-disclosure')).toHaveAttribute('aria-expanded', 'false');
    await page.locator('.setup-disclosure').click();
    await expect(page.locator('.setup-disclosure')).toHaveAttribute('aria-expanded', 'true');
    await axe(page, 'shell owner setup expanded');

    await page.evaluate(() => {
        const event = new Event('beforeinstallprompt', { cancelable: true });
        event.prompt = async () => {};
        event.userChoice = Promise.resolve({ outcome: 'accepted' });
        window.dispatchEvent(event);
    });
    await expect(page.locator('.header-status-strip')).toContainText('Installable');
    await axe(page, 'shell installable strip');
    await context.setOffline(true);
    await expect(page.locator('.header-status-strip')).toContainText('Offline · other roles');
    await axe(page, 'shell offline strip');
    await context.setOffline(false);
    await page.waitForFunction(() => navigator.onLine === true);
    await page.evaluate(() => window.dispatchEvent(new Event('chiga:update-required')));
    await expect(page.locator('.header-status-strip')).toContainText('Update required');
    await axe(page, 'shell update required strip');
});

test('shell keyboard navigation keeps focus, visible outline and ARIA state', async ({ page }) => {
    await page.goto('/?role=owner');
    await expect(page.locator('.app-shell')).toBeVisible();

    await page.keyboard.press('Tab');
    const focused = async () => page.evaluate(() => ({
        tag: document.activeElement?.tagName,
        text: document.activeElement?.textContent?.trim(),
        focus: document.activeElement?.dataset?.focus ?? null,
        outline: document.activeElement ? getComputedStyle(document.activeElement).outlineWidth : null,
    }));
    let current = await focused();
    expect(current.text).toBe('Approvals');
    expect(current.focus).toBe('pinned');
    expect(current.outline).toBe('2px');

    await page.keyboard.press('Enter');
    await expect(page.locator('.header-title')).toHaveText('Approvals');
    await expect(page.locator('.rail-pinned')).toHaveAttribute('aria-current', 'page');
    current = await focused();
    expect(current.text).toBe('Approvals');
    expect(current.focus).toBe('pinned');

    await page.keyboard.press('Tab');
    current = await focused();
    expect(current.text).toBe('Overview');
    expect(current.focus).toBe('screen:Overview');
    expect(current.outline).toBe('2px');
    await page.keyboard.press('Enter');
    await expect(page.locator('.header-title')).toHaveText('Overview');
    await expect(page.locator('.rail-item[aria-current="page"]')).toHaveText('Overview');
    current = await focused();
    expect(current.focus).toBe('screen:Overview');

    await page.locator('.setup-disclosure').focus();
    await page.keyboard.press('Enter');
    await expect(page.locator('.setup-disclosure')).toHaveAttribute('aria-expanded', 'true');
    await expect(page.locator('.rail-item')).toHaveCount(26);
    current = await focused();
    expect(current.focus).toBe('setup-disclosure');
    expect(current.outline).toBe('2px');

    await page.keyboard.press('Tab');
    current = await focused();
    expect(current.text).toBe('Product lines');
    expect(current.focus).toBe('screen:Product lines');
    await page.keyboard.press('Enter');
    await expect(page.locator('.header-title')).toHaveText('Product lines');
    await expect(page.locator('.setup-disclosure')).toHaveAttribute('aria-expanded', 'true');
    const activeItem = page.locator('.rail-item[aria-current="page"]');
    await expect(activeItem).toHaveText('Product lines');
    current = await focused();
    expect(current.focus).toBe('screen:Product lines');

    const ownerRail = await page.evaluate(() => ({
        pinned: document.querySelector('.rail-pinned')?.textContent,
        active: document.querySelector('.rail-item[aria-current="page"]')?.textContent,
    }));
    expect(ownerRail).toEqual({ pinned: 'Approvals', active: 'Product lines' });
});

test('rider handset, PIN gate and sale sheet pass axe and keyboard focus', async ({ page, context }) => {
    await context.route(TODAY_ROUTE, (route) => route.fulfill({
        status: 200,
        contentType: 'application/json',
        body: JSON.stringify(TODAY),
    }));
    await page.goto(`/?role=rider&tenant=${TENANT}`);
    await expect(page.locator('.rider-pin-setup')).toBeVisible();
    await axe(page, 'rider PIN setup');

    await page.locator('input[aria-label="New PIN"]').fill('123456');
    await page.locator('input[aria-label="Confirm PIN"]').fill('123456');
    await page.getByRole('button', { name: 'Set PIN and unlock' }).click();
    await expect(page.locator('.rider-handset')).toBeVisible();
    await axe(page, 'rider handset');

    const sister = page.locator('.rider-stop').filter({ hasText: 'Sister Efua' });
    const cashButton = sister.getByRole('button', { name: 'Cash', exact: true });
    await cashButton.focus();
    await page.keyboard.press('Enter');
    await expect(page.locator('.rider-sheet')).toBeVisible();
    const sheetFocus = await page.evaluate(() => document.activeElement?.className ?? '');
    expect(sheetFocus).toContain('rider-sheet');
    await axe(page, 'rider sale sheet');

    await page.keyboard.press('Tab');
    const insideSheet = await page.evaluate(() => Boolean(document.activeElement?.closest('.rider-sheet')));
    expect(insideSheet).toBe(true);
    await page.keyboard.press('Escape');
    await expect(page.locator('.rider-sheet')).toHaveCount(0);
    const restored = await page.evaluate(() => ({
        cls: document.activeElement?.className ?? '',
        text: document.activeElement?.textContent?.trim() ?? '',
    }));
    expect(restored.text).toBe('Cash');
    expect(restored.cls).toContain('rider-pay');

    await page.reload();
    await expect(page.locator('.rider-pin-unlock')).toBeVisible();
    await axe(page, 'rider PIN unlock');
});

test('rider skip and sync paused states pass axe', async ({ page, context }) => {
    await openRider(page, context);
    const sister = page.locator('.rider-stop').filter({ hasText: 'Sister Efua' });
    await sister.getByRole('button', { name: 'Skip this stop' }).click();
    await expect(page.locator('.rider-sheet')).toContainText('Skip · Sister Efua');
    await axe(page, 'rider skip sheet');
    await page.locator('.rider-sheet').getByRole('button', { name: 'Cancel' }).click();

    await page.reload();
    await expect(page.locator('.rider-pin-unlock')).toBeVisible();
    await page.locator('input[aria-label="PIN"]').fill('123456');
    await page.getByRole('button', { name: 'Unlock', exact: true }).click();
    await expect(page.locator('.rider-handset')).toBeVisible();

    await context.route(`**/api/v1/tenants/${TENANT}/dispatch/rider/sync`, (route) => route.fulfill({
        status: 401,
        contentType: 'application/json',
        body: JSON.stringify({ error: 'Session · expired' }),
    }));
    await captureOfflineCash(page, context);
    await sendQueued(page, 1);
    await expect(page.locator('.rider-sync-paused')).toBeVisible();
    await axe(page, 'rider sync paused');
});

test('rider conflict and revoked states pass axe', async ({ page, context }) => {
    await openRider(page, context);
    await captureOfflineCash(page, context);
    await context.route(`**/api/v1/tenants/${TENANT}/dispatch/rider/sync`, (route) => {
        const request = route.request().postDataJSON();
        const event = request.events[0];
        return route.fulfill({
            status: 200,
            contentType: 'application/json',
            body: JSON.stringify({
                clientVersion: '1.4.0',
                clientVersionSupported: true,
                supportedVersions: '1.3.0, 1.4.0',
                paused: false,
                pauseReason: null,
                wipe: false,
                deviceId: request.deviceId,
                deviceState: 'active',
                queueKept: false,
                accepted: 0,
                duplicate: 0,
                pending: 0,
                conflicts: 1,
                refused: 0,
                message: null,
                results: [{
                    stopId: event.stopId,
                    clientEventId: event.clientEventId,
                    sequence: 1,
                    customerCode: 'C-006',
                    customerName: 'Sister Efua',
                    accepted: false,
                    duplicate: false,
                    pending: false,
                    conflict: true,
                    refused: false,
                    resultCode: 'stop_outcome_conflict',
                    resultLabel: 'Stop 1 · two devices',
                    bags: 10,
                    paymentMode: 'cash',
                    amountMinor: 12000,
                    amountLabel: 'GH¢120.00',
                    reason: null,
                    pendingRequestNo: null,
                    message: 'Earlier receipt wins · late one kept as a suggestion',
                    winnerDeviceId: 'dev-other',
                    winnerRecordedLabel: '10 bags · GH¢120.00 cash · stop 1',
                    winnerBags: 10,
                    winnerPaymentMode: 'cash',
                    winnerAmountMinor: 12000,
                }],
                today: todayWithRecordedSister(),
            }),
        });
    });
    await sendQueued(page, 1);
    await expect(page.locator('.rider-stop-conflict')).toBeVisible();
    await axe(page, 'rider stop conflict');
    await page.getByRole('button', { name: 'Dismiss' }).click();
    await expect(page.locator('.rider-handset')).toBeVisible();

    await context.setOffline(true);
    const tema = page.locator('.rider-stop').filter({ hasText: 'Tema Station Kiosk' });
    await tema.getByRole('button', { name: 'Skip this stop' }).click();
    await page.locator('.rider-sheet').getByRole('button', { name: 'Skip and record reason' }).click();
    await expect(page.locator('.rider-chip')).toContainText('offline · 1 events queued');
    await context.setOffline(false);
    await page.waitForFunction(() => navigator.onLine === true);
    await page.evaluate(() => sessionStorage.setItem('chiga.csrf', 'test-csrf'));
    await context.unroute(`**/api/v1/tenants/${TENANT}/dispatch/rider/sync`);
    let revokedDeviceId = '';
    await context.route(`**/api/v1/tenants/${TENANT}/dispatch/rider/sync`, (route) => {
        const request = route.request().postDataJSON();
        const event = request.events[0];
        revokedDeviceId = request.deviceId;
        return route.fulfill({
            status: 200,
            contentType: 'application/json',
            body: JSON.stringify({
                clientVersion: '1.4.0',
                clientVersionSupported: true,
                supportedVersions: '1.3.0, 1.4.0',
                paused: false,
                pauseReason: null,
                wipe: true,
                deviceId: request.deviceId,
                deviceState: 'revoked',
                queueKept: false,
                accepted: 0,
                duplicate: 0,
                pending: 0,
                conflicts: 0,
                refused: 1,
                message: 'Device · revoked',
                results: [{
                    stopId: event.stopId,
                    clientEventId: event.clientEventId,
                    sequence: 2,
                    customerCode: 'C-001',
                    customerName: 'Tema Station Kiosk',
                    accepted: false,
                    duplicate: false,
                    pending: false,
                    conflict: false,
                    refused: true,
                    resultCode: 'device_revoked',
                    resultLabel: 'Device · revoked',
                    bags: 0,
                    paymentMode: '',
                    amountMinor: 0,
                    amountLabel: 'GH¢0.00',
                    reason: 'Shop closed',
                    pendingRequestNo: null,
                    message: 'Device · revoked',
                    winnerDeviceId: null,
                    winnerRecordedLabel: null,
                    winnerBags: null,
                    winnerPaymentMode: null,
                    winnerAmountMinor: null,
                }],
                today: null,
            }),
        });
    });
    await context.route(`**/api/v1/tenants/${TENANT}/dispatch/rider/devices/*/wiped`, (route) => route.fulfill({
        status: 200,
        contentType: 'application/json',
        body: JSON.stringify({ deviceId: revokedDeviceId, status: 'wiped', stateLabel: 'Wiped' }),
    }));
    await sendQueued(page, 1);
    await expect(page.locator('.rider-device-revoked')).toBeVisible();
    await axe(page, 'rider device revoked');
});

test('prefers-reduced-motion disables animation, transition and smooth scroll', async ({ page }) => {
    await page.goto('/?role=owner');
    await expect(page.locator('.app-shell')).toBeVisible();

    const probe = async () => page.evaluate(() => {
        const existing = document.getElementById('motion-probe');
        if (existing) existing.remove();
        const node = document.createElement('div');
        node.id = 'motion-probe';
        node.style.animation = 'chiga-probe 1s linear infinite';
        node.style.transition = 'opacity 1s ease';
        document.body.append(node);
        const style = getComputedStyle(node);
        return {
            animationName: style.animationName,
            transitionDuration: style.transitionDuration,
            scrollBehavior: getComputedStyle(document.documentElement).scrollBehavior,
        };
    });

    await page.emulateMedia({ reducedMotion: 'reduce' });
    const reduced = await probe();
    expect(reduced.animationName).toBe('none');
    expect(reduced.transitionDuration).toBe('0s');
    expect(reduced.scrollBehavior).toBe('auto');

    await page.emulateMedia({ reducedMotion: 'no-preference' });
    const normal = await probe();
    expect(normal.animationName).toBe('chiga-probe');
});

test('CSS colour tokens clear WCAG AA contrast on their surfaces', async ({ page }) => {
    await page.goto('/?role=owner');
    await expect(page.locator('.app-shell')).toBeVisible();
    const ratios = await page.evaluate(() => {
        const style = getComputedStyle(document.documentElement);
        const token = (name) => style.getPropertyValue(name).trim();
        const luminance = (hex) => {
            const channels = [1, 3, 5].map((index) => parseInt(hex.slice(index, index + 2), 16) / 255);
            const linear = channels.map((value) => value <= 0.03928
                ? value / 12.92
                : ((value + 0.055) / 1.055) ** 2.4);
            return 0.2126 * linear[0] + 0.7152 * linear[1] + 0.0722 * linear[2];
        };
        const contrast = (first, second) => {
            const high = Math.max(luminance(first), luminance(second));
            const low = Math.min(luminance(first), luminance(second));
            return (high + 0.05) / (low + 0.05);
        };
        const pairs = [
            ['--fg', '--bg'],
            ['--muted-fg', '--bg'],
            ['--muted-fg', '--muted'],
            ['--primary-fg', '--primary'],
            ['--warning', '--bg'],
        ];
        return pairs.map(([foreground, background]) => ({
            pair: `${foreground} on ${background}`,
            ratio: contrast(token(foreground), token(background)),
        }));
    });
    for (const { pair, ratio } of ratios) {
        expect(ratio, pair).toBeGreaterThanOrEqual(4.5);
    }
});
