import { expect, test } from '@playwright/test';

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
            pendingValueLabel: 'GH¢0.00',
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
            pendingValueLabel: 'GH¢0.00',
            pendingLabel: '',
            pendingRequestNo: null,
            countedAsServed: false,
            reason: null,
        },
    ],
    skipReasons: ['Shop closed', 'Owner absent', 'Refused delivery'],
    money: {
        cashMinor: 0,
        cashLabel: 'GH¢0.00',
        momoMinor: 0,
        momoLabel: 'GH¢0.00',
        creditMinor: 0,
        creditLabel: 'GH¢0.00',
    },
};

async function unlockWithPin(page, pin) {
    await page.locator('input[aria-label="PIN"]').fill(pin);
    await page.getByRole('button', { name: 'Unlock', exact: true }).click();
}

async function vaultAtRest(page) {
    return page.evaluate(async () => {
        const db = await new Promise((resolve, reject) => {
            const request = indexedDB.open('chiga-rider', 1);
            request.onsuccess = () => resolve(request.result);
            request.onerror = () => reject(request.error);
        });
        const snapshot = await new Promise((resolve, reject) => {
            const tx = db.transaction(['meta', 'records'], 'readonly');
            const metaReq = tx.objectStore('meta').get('vault');
            const tripReq = tx.objectStore('records').get('trip.cache');
            const keysReq = tx.objectStore('records').getAllKeys();
            tx.oncomplete = () => resolve({
                meta: metaReq.result,
                trip: tripReq.result,
                recordKeys: keysReq.result,
            });
            tx.onerror = () => reject(tx.error);
        });
        const metaKeys = Object.keys(snapshot.meta ?? {}).sort();
        const tripKeys = Object.keys(snapshot.trip ?? {}).sort();
        const raw = JSON.stringify(snapshot);
        const cacheNames = await caches.keys();
        return {
            metaKeys,
            tripKeys,
            raw,
            recordKeys: snapshot.recordKeys,
            cacheNames,
        };
    });
}

test('rider PIN vault, offline launch, stop capture and wrong-PIN wipe', async ({ page, context }) => {
    const errors = [];
    page.on('pageerror', (error) => errors.push(`pageerror: ${error.message}`));
    page.on('console', (message) => {
        if (message.type() === 'error') {
            errors.push(`console: ${message.text()}`);
        }
    });

    await context.route(
        '**/api/v1/tenants/adom-nsuo/dispatch/rider/today*',
        (route) => route.fulfill({
            status: 200,
            contentType: 'application/json',
            body: JSON.stringify(TODAY),
        }),
    );

    await page.goto('/?role=rider&tenant=adom-nsuo');
    await expect(page.locator('.rider-pin-setup')).toBeVisible();
    await expect(page.locator('.rider-chip')).toHaveText('Signed in · PIN not set');
    await expect(page.locator('.rider-title')).toHaveText('Set PIN');
    await expect(page.getByText('6 digits · unlocks this handset offline')).toBeVisible();
    await expect(page.getByText('PIN stays on this phone · no PIN hash is stored')).toBeVisible();

    await page.locator('input[aria-label="New PIN"]').fill('123456');
    await page.locator('input[aria-label="Confirm PIN"]').fill('123456');
    await expect(page.locator('.rider-pin-box').first()).toHaveText('•');
    await page.getByRole('button', { name: 'Set PIN and unlock' }).click();
    await expect(page.locator('.rider-handset')).toBeVisible();
    await expect(page.locator('.rider-trip-title')).toHaveText('ASH-01 · T-1201-A');
    await expect(page.locator('.rider-identity')).toHaveText('Musah Ibrahim · GT-4521-24');
    await expect(page.locator('.rider-progress')).toHaveText('0 of 2 stops recorded');

    const sealed = await vaultAtRest(page);
    expect(sealed.metaKeys).toEqual(expect.arrayContaining([
        'failures', 'iterations', 'iv', 'salt', 'wrapped',
    ]));
    expect(sealed.metaKeys).not.toContain('pin');
    expect(sealed.tripKeys).toEqual(['data', 'id', 'iv']);
    expect(sealed.raw).not.toContain('Sister Efua');
    expect(sealed.raw).not.toContain('123456');

    await page.evaluate(async () => {
        await navigator.serviceWorker.ready;
    });
    await page.reload();
    await page.waitForFunction(() => navigator.serviceWorker.controller !== null);
    await expect(page.locator('.rider-pin-unlock')).toBeVisible();
    await expect(page.locator('.rider-shop')).toHaveText('Adom Nsuo Pure Water');
    await expect(page.locator('.rider-identity')).toHaveText('Musah Ibrahim · GT-4521-24');
    await expect(page.locator('.rider-chip')).toHaveText('Locked · 0 events queued');
    await unlockWithPin(page, '123456');
    await expect(page.locator('.rider-handset')).toBeVisible();

    await context.setOffline(true);
    await page.reload();
    await expect(page.locator('.rider-pin-unlock')).toBeVisible();
    await expect(page.locator('.rider-chip')).toHaveText('Locked · 0 events queued');
    await expect(page.locator('.rider-title')).toHaveText('Enter PIN');
    await unlockWithPin(page, '123456');
    await expect(page.locator('.rider-handset')).toBeVisible();
    await expect(page.locator('.rider-trip-title')).toHaveText('ASH-01 · T-1201-A');
    await expect(page.locator('.rider-progress')).toHaveText('0 of 2 stops recorded');

    const sister = page.locator('.rider-stop').filter({ hasText: 'Sister Efua' });
    await sister.getByRole('button', { name: 'Skip this stop' }).click();
    const skipSheet = page.locator('.rider-sheet');
    await expect(skipSheet).toContainText('Skip · Sister Efua');
    await expect(skipSheet).toContainText('Shop closed');
    await expect(skipSheet).toContainText('Owner absent');
    await expect(skipSheet).toContainText('Refused delivery');
    await expect(skipSheet).toContainText('Skipped · no document');
    await skipSheet.getByRole('button', { name: 'Cancel' }).click();

    await sister.getByRole('button', { name: 'Cash', exact: true }).click();
    const saleSheet = page.locator('.rider-sheet');
    await expect(saleSheet).toContainText('Record a sale');
    await expect(saleSheet).toContainText('Queued · 1 events');
    await expect(saleSheet).toContainText('Amount · cash');
    await expect(saleSheet).toContainText('GH¢120.00');
    await saleSheet.getByRole('button', { name: 'Record · queue offline' }).click();
    await expect(page.locator('.rider-handset')).toBeVisible();
    await expect(page.locator('.rider-progress')).toHaveText('1 of 2 stops recorded');
    await expect(sister).toContainText('Recorded');
    await expect(sister).toContainText('10 bags · GH¢120.00 cash · stop 1');
    await expect(page.locator('.rider-chip')).toContainText('offline · 1 events queued');

    const tema = page.locator('.rider-stop').filter({ hasText: 'Tema Station Kiosk' });
    await tema.getByRole('button', { name: 'Credit', exact: true }).click();
    const creditSheet = page.locator('.rider-sheet');
    await expect(creditSheet).toContainText('Queued · 2 events');
    await creditSheet.locator('.rider-bags-input').fill('12');
    await expect(creditSheet.locator('.rider-amount')).toHaveText('GH¢144.00');
    await creditSheet.getByRole('button', { name: 'Record · queue offline' }).click();
    await expect(page.locator('.rider-handset')).toBeVisible();
    const pending = page.locator('.rider-pending');
    await expect(pending).toBeVisible();
    await expect(pending).toContainText('Pending approval');
    await expect(pending).toContainText('Tema Station Kiosk');
    await expect(pending).toContainText('12 bags · GH¢144.00 credit · stop 2');
    await expect(pending).toContainText('Limit GH¢200.00 · available GH¢56.00');
    await expect(pending).toContainText('Stop stays open · not counted as served');
    await expect(page.locator('.rider-progress')).toHaveText('1 of 2 stops recorded');
    await expect(page.locator('.rider-foot')).toContainText('Settlement blocked · 2 events unsynced');
    await expect(page.locator('.rider-foot')).toContainText('In transit · closes on supervisor');
    await expect(page.locator('.rider-chip')).toContainText('offline · 2 events queued');

    await page.reload();
    await expect(page.locator('.rider-pin-unlock')).toBeVisible();
    await expect(page.locator('.rider-chip')).toHaveText('Locked · 2 events queued');
    await expect(page.locator('.rider-foot')).toContainText('2 events queued · trip in transit');
    await unlockWithPin(page, '123456');
    await expect(page.locator('.rider-handset')).toBeVisible();
    await expect(page.locator('.rider-pending')).toContainText('Stop stays open · not counted as served');
    await expect(page.locator('.rider-stop').filter({ hasText: 'Sister Efua' })).toContainText('Recorded');

    await page.reload();
    await expect(page.locator('.rider-pin-unlock')).toBeVisible();
    for (let attempt = 0; attempt < 5; attempt += 1) {
        await unlockWithPin(page, '000000');
        if (attempt < 4) {
            await expect(page.locator('.rider-error')).toHaveText(
                `PIN · ${4 - attempt} attempts left`,
            );
        }
    }
    await expect(page.locator('.rider-pin-unlock')).toHaveCount(0);
    const wiped = await vaultAtRest(page);
    expect(wiped.metaKeys).toEqual([]);
    expect(wiped.recordKeys).toEqual([]);
    expect(wiped.cacheNames).toEqual([]);
    expect(errors).toEqual([]);
});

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

async function riderIdbKeys(page) {
    return page.evaluate(async () => {
        const db = await new Promise((resolve, reject) => {
            const request = indexedDB.open('chiga-rider', 1);
            request.onsuccess = () => resolve(request.result);
            request.onerror = () => reject(request.error);
        });
        const read = (store) => new Promise((resolve, reject) => {
            const request = db.transaction(store, 'readonly').objectStore(store).getAllKeys();
            request.onsuccess = () => resolve(request.result);
            request.onerror = () => reject(request.error);
        });
        return {
            metaKeys: (await read('meta')).map(String),
            recordKeys: (await read('records')).map(String),
        };
    });
}

async function setupRiderHandset(page, context) {
    await context.route(
        '**/api/v1/tenants/adom-nsuo/dispatch/rider/today*',
        (route) => route.fulfill({
            status: 200,
            contentType: 'application/json',
            body: JSON.stringify(TODAY),
        }),
    );
    await page.goto('/?role=rider&tenant=adom-nsuo');
    await expect(page.locator('.rider-pin-setup')).toBeVisible();
    await page.locator('input[aria-label="New PIN"]').fill('123456');
    await page.locator('input[aria-label="Confirm PIN"]').fill('123456');
    await page.getByRole('button', { name: 'Set PIN and unlock' }).click();
    await expect(page.locator('.rider-handset')).toBeVisible();
}

async function captureOfflineCashStop(page, customerName, bagCount) {
    const stop = page.locator('.rider-stop').filter({ hasText: customerName });
    await stop.getByRole('button', { name: 'Cash', exact: true }).click();
    const sheet = page.locator('.rider-sheet');
    await expect(sheet).toBeVisible();
    if (bagCount && bagCount !== 10) {
        await sheet.locator('.rider-bags-input').fill(String(bagCount));
    }
    await sheet.getByRole('button', { name: 'Record · queue offline' }).click();
    await expect(page.locator('.rider-handset')).toBeVisible();
}

async function openSyncAndSend(page, count) {
    await page.locator('.rider-foot').getByRole('button', { name: `Sync ${count} events` }).click();
    const sheet = page.locator('.rider-sheet');
    await expect(sheet).toContainText(`Sync · ${count} events`);
    await sheet.getByRole('button', { name: `Send ${count} events` }).click();
}

test('rider sync pauses on 401 and unsupported client version keeping the queue', async ({ page, context }) => {
    const errors = [];
    page.on('pageerror', (error) => errors.push(`pageerror: ${error.message}`));

    await setupRiderHandset(page, context);
    await context.setOffline(true);
    await captureOfflineCashStop(page, 'Sister Efua', 10);
    const tema = page.locator('.rider-stop').filter({ hasText: 'Tema Station Kiosk' });
    await tema.getByRole('button', { name: 'Skip this stop' }).click();
    await page.locator('.rider-sheet').getByRole('button', { name: 'Skip and record reason' }).click();
    await expect(page.locator('.rider-chip')).toContainText('offline · 2 events queued');

    await page.evaluate(() => sessionStorage.setItem('chiga.csrf', 'test-csrf'));
    let syncMode = 'auth';
    const syncRequests = [];
    await context.route(
        '**/api/v1/tenants/adom-nsuo/dispatch/rider/sync',
        (route) => {
            syncRequests.push(route.request().postDataJSON());
            if (syncMode === 'auth') {
                return route.fulfill({
                    status: 401,
                    contentType: 'application/json',
                    body: JSON.stringify({ error: 'Session · expired' }),
                });
            }
            return route.fulfill({
                status: 200,
                contentType: 'application/json',
                body: JSON.stringify({
                    clientVersion: '1.4.0',
                    clientVersionSupported: false,
                    supportedVersions: '1.3.0, 1.4.0',
                    paused: true,
                    pauseReason: 'version',
                    wipe: false,
                    deviceId: 'dev-test',
                    deviceState: '',
                    queueKept: true,
                    accepted: 0,
                    duplicate: 0,
                    pending: 0,
                    conflicts: 0,
                    refused: 0,
                    message: 'Update · required',
                    results: [],
                    today: null,
                }),
            });
        },
    );

    await context.setOffline(false);
    await page.waitForFunction(() => navigator.onLine === true);
    await openSyncAndSend(page, 2);
    await expect(page.locator('.rider-sync-paused')).toBeVisible();
    await expect(page.locator('.rider-chip')).toHaveText('Sync · paused · 2 queued');
    await expect(page.locator('.rider-title')).toHaveText('Sync paused');
    await expect(page.locator('.rider-pause-card')).toContainText('Session · expired');
    await expect(page.locator('.rider-pause-card')).toContainText('Queue kept · 2 events · nothing dropped');
    await expect(page.locator('.rider-pause-card').getByRole('button', { name: 'Sign in' })).toBeVisible();
    await expect(page.locator('.rider-foot')).toContainText('2 events queued · paused');
    expect(syncRequests.length).toBe(1);
    expect(syncRequests[0].clientVersion).toBe('1.4.0');
    expect(syncRequests[0].deviceId).toMatch(/^dev-/);
    expect(syncRequests[0].events).toHaveLength(2);
    expect((await riderIdbKeys(page)).recordKeys.filter((key) => key !== 'trip.cache')).toHaveLength(2);

    syncMode = 'version';
    await page.reload();
    await expect(page.locator('.rider-pin-unlock')).toBeVisible();
    await unlockWithPin(page, '123456');
    await expect(page.locator('.rider-handset')).toBeVisible();
    await page.evaluate(() => sessionStorage.setItem('chiga.csrf', 'test-csrf'));
    await openSyncAndSend(page, 2);
    await expect(page.locator('.rider-sync-paused')).toBeVisible();
    await expect(page.locator('.rider-pause-card')).toContainText('Update · required');
    await expect(page.locator('.rider-pause-card')).toContainText('Reload accepts the new build · queue kept');
    await expect(page.locator('.rider-pause-card').getByRole('button', { name: 'Reload' })).toBeVisible();
    await expect(page.locator('.rider-chip')).toHaveText('Sync · paused · 2 queued');
    expect(syncRequests.length).toBe(2);
    expect((await riderIdbKeys(page)).recordKeys.filter((key) => key !== 'trip.cache')).toHaveLength(2);
    expect(errors).toEqual([]);
});

test('rider conflict keeps the late stop as a suggestion and revoke wipes queue, trip and device id', async ({ page, context }) => {
    const errors = [];
    page.on('pageerror', (error) => errors.push(`pageerror: ${error.message}`));
    await setupRiderHandset(page, context);
    await context.setOffline(true);
    await captureOfflineCashStop(page, 'Sister Efua', 10);
    await expect(page.locator('.rider-chip')).toContainText('offline · 1 events queued');
    await page.evaluate(() => sessionStorage.setItem('chiga.csrf', 'test-csrf'));

    let capturedDeviceId = '';
    await context.route(
        '**/api/v1/tenants/adom-nsuo/dispatch/rider/sync',
        (route) => {
            const request = route.request().postDataJSON();
            const event = request.events[0];
            capturedDeviceId = request.deviceId;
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
        },
    );
    await context.setOffline(false);
    await page.waitForFunction(() => navigator.onLine === true);
    await openSyncAndSend(page, 1);
    await expect(page.locator('.rider-stop-conflict')).toBeVisible();
    await expect(page.locator('.rider-chip')).toHaveText('Conflict · Stop 1');
    await expect(page.locator('.rider-title')).toHaveText('Stop 1 · two devices');
    await expect(page.locator('.rider-stop-conflict')).toContainText('Sister Efua');
    await expect(page.locator('.rider-stop-conflict')).toContainText('Recorded');
    await expect(page.locator('.rider-stop-conflict')).toContainText('10 bags · GH¢120.00 cash · stop 1');
    await expect(page.locator('.rider-stop-conflict')).toContainText('Earlier receipt wins · late one kept as a suggestion');
    await expect(page.locator('.rider-foot')).toContainText('Kept as a suggestion');
    const withConflict = await riderIdbKeys(page);
    expect(withConflict.recordKeys.some((key) => key.startsWith('conflict.'))).toBe(true);
    expect(withConflict.recordKeys.filter((key) => key !== 'trip.cache' && !key.startsWith('conflict.'))).toHaveLength(0);
    await page.getByRole('button', { name: 'Dismiss' }).click();
    await expect(page.locator('.rider-handset')).toBeVisible();
    await expect(page.locator('.rider-progress')).toHaveText('1 of 2 stops recorded');
    await expect(page.locator('.rider-stop').filter({ hasText: 'Sister Efua' })).toContainText('Recorded');
    expect((await riderIdbKeys(page)).recordKeys.some((key) => key.startsWith('conflict.'))).toBe(false);

    await context.setOffline(true);
    const tema = page.locator('.rider-stop').filter({ hasText: 'Tema Station Kiosk' });
    await tema.getByRole('button', { name: 'Skip this stop' }).click();
    await page.locator('.rider-sheet').getByRole('button', { name: 'Skip and record reason' }).click();
    await expect(page.locator('.rider-chip')).toContainText('offline · 1 events queued');
    await page.evaluate(() => sessionStorage.setItem('chiga.csrf', 'test-csrf'));

    let revokedDeviceId = '';
    const wipeAcks = [];
    await context.unroute('**/api/v1/tenants/adom-nsuo/dispatch/rider/sync');
    await context.route(
        '**/api/v1/tenants/adom-nsuo/dispatch/rider/sync',
        (route) => {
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
        },
    );
    await context.route(
        '**/api/v1/tenants/adom-nsuo/dispatch/rider/devices/*/wiped',
        (route) => {
            wipeAcks.push(route.request().url());
            return route.fulfill({
                status: 200,
                contentType: 'application/json',
                body: JSON.stringify({ deviceId: revokedDeviceId, status: 'wiped', stateLabel: 'Wiped' }),
            });
        },
    );
    await context.setOffline(false);
    await page.waitForFunction(() => navigator.onLine === true);
    await openSyncAndSend(page, 1);
    await expect(page.locator('.rider-device-revoked')).toBeVisible();
    await expect(page.locator('.rider-chip')).toHaveText('Device · revoked');
    await expect(page.locator('.rider-title')).toHaveText('Device revoked');
    await expect(page.locator('.rider-revoked-card')).toContainText('Queue');
    await expect(page.locator('.rider-revoked-card')).toContainText('Cleared');
    await expect(page.locator('.rider-revoked-card')).toContainText('Cached trip');
    await expect(page.locator('.rider-revoked-card')).toContainText('Device id');
    await expect(page.locator('.rider-revoked-card')).toContainText('Dropped');
    await expect(page.locator('.rider-revoked-card')).toContainText('Posted events stand');
    await expect(page.locator('.rider-foot')).toContainText('Revoked · wipe on next connection');
    await expect(page.locator('.rider-foot')).toContainText('1 events unsynced · device_loss');
    await expect(page.getByRole('button', { name: 'Sign in' })).toBeVisible();
    expect(capturedDeviceId).toMatch(/^dev-/);
    expect(wipeAcks).toHaveLength(1);
    expect(wipeAcks[0]).toContain(revokedDeviceId);
    const afterWipe = await riderIdbKeys(page);
    expect(afterWipe.metaKeys).toEqual([]);
    expect(afterWipe.recordKeys).toEqual([]);
    expect(errors).toEqual([]);
});
