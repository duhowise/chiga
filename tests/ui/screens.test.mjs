import test from 'node:test';
import assert from 'node:assert/strict';
import { createUi, panel, stat, openDetails, fill, select, submit, text, summaries, fieldLabels } from './harness.mjs';

test('pricing guardrails renders the guardrail and override tables from the API contract', async () => {
    const ui = createUi({
        routes: {
            'GET /pricing/guardrails': {
                items: [{
                    guardrailNo: 'GR-0001', productSku: 'SACHET-500', customerTier: 'retail',
                    scope: 'association', floorMinor: 1000, ceilingMinor: 1500,
                    effectiveFrom: '2026-12-01', effectiveTo: '2026-12-31',
                    evidence: 'association circular 12', createdBy: 'Auntie Akos',
                    createdAt: '2026-12-01T09:00:00Z', status: 'current',
                }],
                total: 1,
                current: 1,
            },
            'GET /pricing/overrides': {
                items: [{
                    overrideNo: 'PO-0001', businessDate: '2026-12-10', customerCode: 'C-01',
                    customerName: 'Maame Serwaa Provisions', productSku: 'SACHET-500',
                    customerTier: 'retail', scope: 'association', proposedPriceMinor: 900,
                    floorMinor: 1000, ceilingMinor: 1500, reason: 'market day promotion',
                    evidence: 'promo brief', status: 'pending', decisionNo: null,
                    decidedBy: null, decidedAt: null, decisionNote: null,
                    requestedBy: 'Yaw Mensah', requestedAt: '2026-12-10T10:00:00Z',
                }],
                total: 1,
                pending: 1,
            },
        },
    });
    const { node } = await ui.render('Pricing guardrails');
    assert.match(text(stat(node, 'Guardrails')), /1 1 current · 0 scheduled · 0 expired/);
    assert.match(text(stat(node, 'Overrides')), /1 0 approved · 0 rejected/);
    assert.match(text(stat(node, 'Pending')), /1 waits for a second actor/);

    const guardrails = panel(node, 'Guardrails');
    assert.ok(guardrails, 'guardrails panel exists');
    assert.match(text(guardrails), /GR-0001/);
    assert.match(text(guardrails), /SACHET-500/);
    assert.match(text(guardrails), /10\.00/);
    assert.match(text(guardrails), /15\.00/);
    assert.match(text(guardrails), /Current/);
    assert.match(text(guardrails.querySelector('tfoot')), /1 guardrail/);
    assert.match(text(guardrails.querySelector('tfoot')), /1 current/);

    const overrides = panel(node, 'Overrides');
    assert.match(text(overrides), /PO-0001/);
    assert.match(text(overrides), /Maame Serwaa Provisions/);
    assert.match(text(overrides), /Pending/);
    assert.match(text(overrides), /9\.00/);

    assert.match(text(panel(node, 'Floor rule')), /override approved by another actor/);
    assert.match(text(panel(node, 'Self-approval rule')), /requester can never decide their own override/);
});

test('pricing guardrails posts the guardrail, the override and the decision to their routes', async () => {
    const routes = {
        'GET /pricing/guardrails': { items: [], total: 0, current: 0 },
        'GET /pricing/overrides': {
            items: [{
                overrideNo: 'PO-0001', businessDate: '2026-12-10', customerCode: 'C-01',
                customerName: 'Maame Serwaa Provisions', productSku: 'SACHET-500',
                customerTier: 'retail', scope: 'association', proposedPriceMinor: 900,
                floorMinor: 1000, ceilingMinor: 1500, reason: 'market day promotion',
                evidence: 'promo brief', status: 'pending', decisionNo: null,
                decidedBy: null, decidedAt: null, decisionNote: null,
                requestedBy: 'Yaw Mensah', requestedAt: '2026-12-10T10:00:00Z',
            }],
            total: 1,
            pending: 1,
        },
        'POST /pricing/guardrails': { status: 200, body: { guardrailNo: 'GR-0001' } },
        'POST /pricing/overrides': { status: 200, body: { overrideNo: 'PO-0002' } },
        'POST /pricing/overrides/PO-0001/decide': { status: 200, body: { overrideNo: 'PO-0001', status: 'approved' } },
    };
    const ui = createUi({ routes });
    const { node, ctx } = await ui.render('Pricing guardrails');

    // Record guardrail: labels and the posted body.
    const guardForm = openDetails(node, 'Record a price guardrail');
    assert.deepEqual(fieldLabels(guardForm), [
        'Product SKU', 'Customer tier', 'Scope', 'Floor · GH¢', 'Ceiling · GH¢',
        'Effective from', 'Effective to', 'Evidence',
    ]);
    fill(guardForm, 'Product SKU', 'SACHET-500');
    fill(guardForm, 'Customer tier', 'retail');
    fill(guardForm, 'Scope', 'association');
    fill(guardForm, 'Floor · GH¢', '10');
    fill(guardForm, 'Ceiling · GH¢', '15');
    fill(guardForm, 'Effective from', '2026-12-01');
    fill(guardForm, 'Effective to', '2026-12-31');
    fill(guardForm, 'Evidence', 'association circular 12');
    await submit(guardForm);
    const guardCall = ui.calls.at(-1);
    assert.equal(guardCall.method, 'POST');
    assert.equal(guardCall.path, '/pricing/guardrails');
    assert.equal(guardCall.csrf, 'csrf-token');
    assert.deepEqual(guardCall.body, {
        productSku: 'SACHET-500',
        customerTier: 'retail',
        scope: 'association',
        floorMinor: 1000,
        ceilingMinor: 1500,
        effectiveFrom: '2026-12-01',
        effectiveTo: '2026-12-31',
        evidence: 'association circular 12',
    });
    assert.equal(ctx.refreshes, 1);

    // Request override.
    const requestForm = openDetails(node, 'Request a price override');
    assert.deepEqual(fieldLabels(requestForm), [
        'Business date', 'Customer code', 'Customer name', 'Product SKU',
        'Customer tier', 'Scope', 'Proposed price · GH¢', 'Reason', 'Evidence',
    ]);
    fill(requestForm, 'Business date', '2026-12-10');
    fill(requestForm, 'Customer code', 'C-01');
    fill(requestForm, 'Customer name', 'Maame Serwaa Provisions');
    fill(requestForm, 'Product SKU', 'SACHET-500');
    fill(requestForm, 'Proposed price · GH¢', '9');
    fill(requestForm, 'Reason', 'market day promotion');
    fill(requestForm, 'Evidence', 'promo brief');
    await submit(requestForm);
    const requestCall = ui.calls.at(-1);
    assert.equal(requestCall.path, '/pricing/overrides');
    assert.deepEqual(requestCall.body, {
        businessDate: '2026-12-10',
        customerCode: 'C-01',
        customerName: 'Maame Serwaa Provisions',
        productSku: 'SACHET-500',
        customerTier: null,
        scope: null,
        proposedPriceMinor: 900,
        reason: 'market day promotion',
        evidence: 'promo brief',
    });

    // Decide override.
    const decideForm = openDetails(node, 'Decide a price override');
    select(decideForm, 'Override', 'PO-0001');
    select(decideForm, 'Outcome', 'Approved');
    fill(decideForm, 'Note', 'approved for market day');
    await submit(decideForm);
    const decideCall = ui.calls.at(-1);
    assert.equal(decideCall.path, '/pricing/overrides/PO-0001/decide');
    assert.deepEqual(decideCall.body, {
        outcome: 'approved',
        note: 'approved for market day',
    });
    assert.equal(ctx.refreshes, 3);
});

test('pricing guardrails gates each card by its own grant and surfaces a refusal in the banner', async () => {
    const routes = {
        'GET /pricing/guardrails': { items: [], total: 0, current: 0 },
        'GET /pricing/overrides': { items: [], total: 0, pending: 0 },
        'POST /pricing/guardrails': { status: 409, body: { error: 'Pricing · guardrail overlaps' } },
    };
    const ownerGrants = ['Configuration.PriceLists.Read', 'Configuration.PriceLists.Write',
        'Dispatch.CreditOverride.Read', 'Dispatch.CreditOverride.Decide'];
    const ui = createUi({ routes, grants: ownerGrants });
    const { node } = await ui.render('Pricing guardrails');
    assert.deepEqual(summaries(node), ['Record a price guardrail']);
    assert.equal(panel(node, 'Request override'), undefined);
    assert.equal(panel(node, 'Decide override'), undefined);

    const guardForm = openDetails(node, 'Record a price guardrail');
    fill(guardForm, 'Product SKU', 'SACHET-500');
    fill(guardForm, 'Customer tier', 'retail');
    fill(guardForm, 'Scope', 'association');
    fill(guardForm, 'Floor · GH¢', '10');
    fill(guardForm, 'Ceiling · GH¢', '15');
    fill(guardForm, 'Effective from', '2026-12-01');
    fill(guardForm, 'Evidence', 'overlapping window');
    await submit(guardForm);
    const banner = node.querySelector('.screen-feedback');
    assert.equal(banner.hidden, false);
    assert.match(text(banner), /Pricing · guardrail overlaps/);
});
