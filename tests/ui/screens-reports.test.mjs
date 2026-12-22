import test from 'node:test';
import assert from 'node:assert/strict';
import { createUi, panel, stat, text } from './harness.mjs';

// ----------------------------------------------------- R-52 management reports

const COST_TREND = {
    fromDate: '2026-12-01', toDate: '2026-12-31',
    runCount: 2, goodBags: 150, totalCostMinor: 96000, blendedCostPerGoodBagMinor: 640,
    rows: [
        {
            runNo: 'R-M1', batchCode: 'B-M1', businessDate: '2026-12-01',
            productSku: 'SACHET-BAG', producedBags: 100, rejectedBags: 0,
            goodBags: 100, totalCostMinor: 60000, costPerGoodBagMinor: 600,
        },
        {
            runNo: 'R-M2', batchCode: 'B-M2', businessDate: '2026-12-01',
            productSku: 'SACHET-BAG', producedBags: 50, rejectedBags: 0,
            goodBags: 50, totalCostMinor: 36000, costPerGoodBagMinor: 720,
        },
    ],
};

const ROUTE_MARGIN = {
    fromDate: '2026-12-01', toDate: '2026-12-31',
    trips: 2, soldBags: 110, revenueMinor: 84000, cogsMinor: 42000, grossMarginMinor: 42000,
    rows: [
        {
            routeName: 'ASH-01', trips: 1, soldBags: 70, returnedBags: 10,
            revenueMinor: 84000, cogsMinor: 42000, grossMarginMinor: 42000,
            grossMarginPercent: 50,
        },
        {
            routeName: 'ASH-02', trips: 1, soldBags: 40, returnedBags: 0,
            revenueMinor: 0, cogsMinor: 0, grossMarginMinor: 0,
            grossMarginPercent: 0,
        },
    ],
};

const OPEN_VARIANCES = {
    asOfDate: '2026-12-31',
    varianceCount: 2, openCount: 1, openMinor: -5000, resolvedCount: 1, resolvedMinor: 2000,
    rows: [
        {
            tripNo: 'T-M1', businessDate: '2026-12-01', routeName: 'ASH-01',
            riderName: 'Musah Ibrahim', varianceMinor: -5000,
            reason: 'cash_short', reasonLabel: 'cash short',
            state: 'open', decisionNo: null, decidedBy: null, decidedAt: null,
        },
        {
            tripNo: 'T-M2', businessDate: '2026-12-02', routeName: 'ASH-02',
            riderName: 'Kofi Mensah', varianceMinor: 2000,
            reason: 'overage', reasonLabel: 'overage',
            state: 'resolved', decisionNo: 'AD-M2', decidedBy: 'Auntie Akos',
            decidedAt: '2026-12-02T18:00:00Z',
        },
    ],
};

test('management reports draws cost trend, route margin and open variances from the report endpoints', async () => {
    const ui = createUi({
        routes: {
            'GET /reports/cost-trend': COST_TREND,
            'GET /reports/route-margin': ROUTE_MARGIN,
            'GET /reports/open-variances': OPEN_VARIANCES,
        },
    });
    const { node } = await ui.render('Management reports', { businessDate: '2026-12-31' });

    assert.match(text(stat(node, 'Cost per good bag')), /6\.40 2 runs · 150 good bags/);
    assert.match(text(stat(node, 'Route gross margin')), /420\.00 2 routes · revenue 840\.00/);
    assert.match(text(stat(node, 'Open variance')), /−50\.00 1 open · 1 resolved/);

    const trend = panel(node, 'Cost trend');
    assert.match(text(trend), /Cost trend · 1–31 Dec 2026/);
    assert.match(text(trend), /R-M1 B-M1 1 Dec 2026 SACHET-BAG 100 0 100 600\.00 6\.00/);
    assert.match(text(trend), /R-M2 B-M2 1 Dec 2026 SACHET-BAG 50 0 50 360\.00 7\.20/);
    assert.match(text(trend), /2 runs 150 0 150 960\.00 6\.40/);

    const margin = panel(node, 'Route margin');
    assert.match(text(margin), /Route margin · 1–31 Dec 2026/);
    assert.match(text(margin), /ASH-01 1 70 10 840\.00 420\.00 420\.00 50\.00%/);
    assert.match(text(margin), /ASH-02 1 40 0 0\.00 0\.00 0\.00 0\.00%/);
    assert.match(text(margin), /2 routes 2 110 10 840\.00 420\.00 420\.00/);

    const variances = panel(node, 'Open variances');
    assert.match(text(variances), /Open variances · as of 31 Dec 2026/);
    assert.match(text(variances), /T-M1 1 Dec 2026 ASH-01 Musah Ibrahim −50\.00 cash short open — —/);
    assert.match(text(variances), /T-M2 2 Dec 2026 ASH-02 Kofi Mensah 20\.00 overage resolved AD-M2 Auntie Akos/);
    assert.match(text(variances), /2 variances 1 open/);

    assert.match(text(node), /Cost trend reads production runs and their cost lines; route margin reads posted sale documents and their batch costs/);
    assert.match(text(node), /An open variance has no approval decision; a resolved variance names the decision that closed it/);

    assert.equal(ui.calls.length, 3);
    const byPath = Object.fromEntries(ui.calls.map((call) => [call.path, call]));
    assert.deepEqual(ui.calls.map((call) => call.method), ['GET', 'GET', 'GET']);
    assert.deepEqual(byPath['/reports/cost-trend'].query, { from: '2026-12-01', to: '2026-12-31' });
    assert.deepEqual(byPath['/reports/route-margin'].query, { from: '2026-12-01', to: '2026-12-31' });
    assert.deepEqual(byPath['/reports/open-variances'].query, { asOf: '2026-12-31' });
});

test('management reports renders its empty registers when there is nothing to report', async () => {
    const ui = createUi({
        routes: {
            'GET /reports/cost-trend': {
                fromDate: '2026-12-01', toDate: '2026-12-31', runCount: 0,
                goodBags: 0, totalCostMinor: 0, blendedCostPerGoodBagMinor: 0, rows: [],
            },
            'GET /reports/route-margin': {
                fromDate: '2026-12-01', toDate: '2026-12-31', trips: 0, soldBags: 0,
                revenueMinor: 0, cogsMinor: 0, grossMarginMinor: 0, rows: [],
            },
            'GET /reports/open-variances': {
                asOfDate: '2026-12-31', varianceCount: 0, openCount: 0, openMinor: 0,
                resolvedCount: 0, resolvedMinor: 0, rows: [],
            },
        },
    });
    const { node } = await ui.render('Management reports', { businessDate: '2026-12-31' });

    assert.match(text(stat(node, 'Cost per good bag')), /0\.00 0 runs · 0 good bags/);
    assert.match(text(stat(node, 'Route gross margin')), /0\.00 0 routes · revenue 0\.00/);
    assert.match(text(stat(node, 'Open variance')), /0\.00 0 open · 0 resolved/);
    assert.match(text(node), /No production runs/);
    assert.match(text(node), /No routes with settlements/);
    assert.match(text(node), /No variances/);
});

test('the business-date stepper moves the day back and forward by one', async () => {
    const shifts = [];
    const ui = createUi({
        routes: {
            'GET /reports/cost-trend': COST_TREND,
            'GET /reports/route-margin': ROUTE_MARGIN,
            'GET /reports/open-variances': OPEN_VARIANCES,
        },
    });
    const { node } = await ui.render('Management reports', {
        businessDate: '2026-12-31',
        setBusinessDate(day) {
            shifts.push(day);
            this.businessDate = day;
        },
    });

    const previous = node.querySelector('[aria-label="Previous day"]');
    const next = node.querySelector('[aria-label="Next day"]');
    assert.ok(previous, 'previous-day button missing');
    assert.ok(next, 'next-day button missing');
    next.click();
    previous.click();
    previous.click();
    assert.deepEqual(shifts, ['2027-01-01', '2026-12-31', '2026-12-30']);
});
