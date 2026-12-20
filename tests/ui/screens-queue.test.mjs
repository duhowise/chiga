import test from 'node:test';
import assert from 'node:assert/strict';
import { createUi, panel, stat, openDetails, fill, select, submit, text, fieldLabels } from './harness.mjs';

// ------------------------------------------------------------ R-43 opening

test('opening balances renders the documents and the go-live lock', async () => {
    const ui = createUi({
        routes: {
            'GET /opening': {
                documents: [{
                    openingNo: 'OB-0001', kind: 'customer_debt', businessDate: '2026-11-30',
                    subject: 'T-1201-A', referenceNo: 'LEDGER-OPEN', quantity: 0,
                    amountMinor: 120000, evidence: 'trial balance 30 Nov', currency: 'GHS',
                }],
                count: 1, goLiveDate: '2026-12-01', amountMinor: 120000, locked: true,
                lockedAt: '2026-12-01T08:00:00Z', lockedBy: 'Auntie Akos',
            },
        },
    });
    const { node } = await ui.render('Opening balances');
    assert.match(text(stat(node, 'Opening documents')), /1 customer debt · supplier balance · cash · finished goods/);
    assert.match(text(stat(node, 'Opening value')), /1,200\.00 1 documents · GHS/);
    const documents = panel(node, 'Opening documents');
    assert.match(text(documents), /OB-0001/);
    assert.match(text(documents), /Customer debt/);
    assert.match(text(documents), /1,200\.00/);
    assert.match(text(documents), /Go-live · locked/);
});

test('opening balances renders its empty register', async () => {
    const ui = createUi({
        routes: {
            'GET /opening': {
                documents: [], count: 0, goLiveDate: '2026-12-01', amountMinor: 0, locked: false,
            },
        },
    });
    const { node } = await ui.render('Opening balances');
    assert.match(text(stat(node, 'Opening documents')), /0/);
    assert.match(text(node), /No opening documents/);
    assert.match(text(node), /Go-live · open/);
});

// -------------------------------------------------------- R-47 statement imports

test('statement imports renders its empty register and refuses nothing it cannot know', async () => {
    const ui = createUi({
        routes: {
            'GET /statement-imports': { items: [], count: 0, lineCount: 0 },
            'GET /money/accounts': { accounts: [] },
        },
    });
    const { node } = await ui.render('Statement imports');
    assert.match(text(stat(node, 'Batches')), /0 0 account · 0 source/);
    assert.match(text(node), /No statement batches/);
    assert.match(text(node), /No statement lines/);
});

// ------------------------------------------------------- R-48 replenishment

test('replenishment renders its empty dashboard, settings and orders', async () => {
    const ui = createUi({
        routes: {
            'GET /replenishment': { items: [], lowCount: 0 },
            'GET /replenishment/settings': { items: [] },
            'GET /replenishment/orders': { items: [] },
        },
    });
    const { node } = await ui.render('Replenishment');
    assert.match(text(panel(node, 'Materials watched') ?? node), /No materials watched/);
    assert.match(text(node), /No purchase orders/);
});

// ------------------------------------------------------------ R-49 finance

test('finance renders its empty registers and posts a recurring template with the exact body', async () => {
    const ui = createUi({
        routes: {
            'GET /recurring': { items: [], total: 0 },
            'GET /fixed-assets': { items: [] },
            'GET /loans': { items: [] },
            'GET /money/accounts': { accounts: [] },
            'POST /recurring': { status: 200, body: { templateNo: 'REC-0001' } },
        },
    });
    const { node, ctx } = await ui.render('Finance');
    assert.match(text(stat(node, 'Recurring')), /0/);
    assert.match(text(node), /No recurring templates/);
    assert.match(text(node), /No fixed assets/);
    assert.match(text(node), /No loans/);

    const form = openDetails(node, 'Raise a recurring template');
    assert.deepEqual(fieldLabels(form), [
        'Name', 'Category', 'Supplier code', 'Account ref', 'Expected · GH¢',
        'Frequency', 'Next due', 'Evidence',
    ]);
    fill(form, 'Name', 'Shop rent');
    fill(form, 'Category', 'rent');
    fill(form, 'Supplier code', 'SUP-RENT');
    fill(form, 'Expected · GH¢', '200');
    select(form, 'Frequency', 'monthly');
    fill(form, 'Next due', '2026-12-05');
    fill(form, 'Evidence', 'tenancy agreement');
    await submit(form);
    const call = ui.calls.at(-1);
    assert.equal(call.path, '/recurring');
    assert.deepEqual(call.body, {
        name: 'Shop rent',
        category: 'rent',
        supplierCode: 'SUP-RENT',
        accountRef: null,
        expectedMinor: 20000,
        frequency: 'monthly',
        nextDue: '2026-12-05',
        evidence: 'tenancy agreement',
    });
    assert.equal(ctx.refreshes, 1);
});

// ---------------------------------------------------------- R-50 tax filings

test('tax filings draws PAYE and corporate tax from the API and files both returns', async () => {
    const paye = {
        periodKey: '2026-12', periodStart: '2026-12-01', periodEnd: '2026-12-31',
        grossMinor: 100000, taxWithheldMinor: 12000, deductionMinor: 12000,
        employerCostMinor: 7500, runCount: 1, filed: true, filingNo: 'PAYE-0001',
    };
    const corporate = {
        year: '2026', periodStart: '2026-01-01', periodEnd: '2026-12-31',
        revenueMinor: 300000, expensesMinor: 107500, taxableProfitMinor: 192500,
        rateLabel: '25%', taxMinor: 48125, filed: true, filingNo: 'CIT-0001',
        note: 'annual return',
    };
    const ui = createUi({
        routes: {
            'GET /tax-breadth/paye': paye,
            'GET /tax-breadth/corporate': corporate,
            'GET /tax-breadth/filings': {
                payeFilings: [{
                    filingNo: 'PAYE-0001', periodKey: '2026-12', grossMinor: 100000,
                    taxWithheldMinor: 12000, filedBy: 'Comfort Boateng', filedAt: '2026-12-31',
                }],
                corporateFilings: [{
                    filingNo: 'CIT-0001', year: '2026', revenueMinor: 300000,
                    expensesMinor: 107500, taxableProfitMinor: 192500, taxRateBps: 2500,
                    taxMinor: 48125, note: 'annual return',
                }],
            },
            'POST /tax-breadth/paye': { status: 200, body: { filingNo: 'PAYE-0002' } },
            'POST /tax-breadth/corporate': { status: 200, body: { filingNo: 'CIT-0002' } },
        },
    });
    const { node } = await ui.render('Tax filings');
    assert.match(text(stat(node, 'PAYE tax withheld')), /120\.00/);
    assert.match(text(stat(node, 'Corporate tax')), /481\.25/);
    assert.match(text(stat(node, 'Filings')), /2 1 PAYE · 1 corporate/);
    const payePanel = panel(node, 'PAYE return');
    assert.match(text(payePanel), /1,000\.00/);
    assert.match(text(payePanel), /PAYE-0001 · filed/);
    const corporatePanel = panel(node, 'Corporate tax return');
    assert.match(text(corporatePanel), /1,925\.00/);
    assert.match(text(corporatePanel), /25%/);
    assert.match(text(corporatePanel), /CIT-0001 · filed/);
    assert.match(text(panel(node, 'PAYE filings')), /Comfort Boateng/);
    assert.match(text(panel(node, 'Corporate filings')), /annual return/);

    const payeForm = openDetails(node, 'File a PAYE return');
    assert.deepEqual(fieldLabels(payeForm), ['Period key']);
    await submit(payeForm);
    const payeCall = ui.calls.at(-1);
    assert.equal(payeCall.method, 'POST');
    assert.equal(payeCall.path, '/tax-breadth/paye');
    assert.equal(payeCall.query.period, '2026-12');
    assert.equal(payeCall.body, null);

    const corporateForm = openDetails(node, 'File a corporate tax return');
    assert.deepEqual(fieldLabels(corporateForm), ['Year', 'Rate (bps)', 'Note']);
    fill(corporateForm, 'Year', '2026');
    fill(corporateForm, 'Rate (bps)', '2500');
    fill(corporateForm, 'Note', 'annual return');
    await submit(corporateForm);
    const corporateCall = ui.calls.at(-1);
    assert.equal(corporateCall.path, '/tax-breadth/corporate');
    assert.deepEqual(corporateCall.body, { year: '2026', taxRateBps: 2500, note: 'annual return' });
});

test('tax filings renders the empty registers when nothing is filed', async () => {
    const ui = createUi({
        routes: {
            'GET /tax-breadth/paye': {
                periodKey: '2026-12', periodStart: '2026-12-01', periodEnd: '2026-12-31',
                grossMinor: 0, taxWithheldMinor: 0, deductionMinor: 0, employerCostMinor: 0,
                runCount: 0, filed: false,
            },
            'GET /tax-breadth/corporate': {
                year: '2026', periodStart: '2026-01-01', periodEnd: '2026-12-31',
                revenueMinor: 0, expensesMinor: 0, taxableProfitMinor: 0, rateLabel: '0%',
                taxMinor: 0, filed: false, note: null,
            },
            'GET /tax-breadth/filings': { payeFilings: [], corporateFilings: [] },
        },
    });
    const { node } = await ui.render('Tax filings');
    assert.match(text(panel(node, 'PAYE return')), /Not filed/);
    assert.match(text(panel(node, 'PAYE filings')), /No PAYE filings/);
    assert.match(text(panel(node, 'Corporate filings')), /No corporate filings/);
});

// ------------------------------------------------------------- R-44 payroll

test('payroll renders its empty staff, advance and run registers', async () => {
    const ui = createUi({
        routes: {
            'GET /payroll/employees': { items: [], count: 0 },
            'GET /payroll/advances': { items: [], count: 0, outstandingMinor: 0 },
            'GET /payroll/runs': { items: [] },
            'GET /money/accounts': { accounts: [] },
        },
    });
    const { node } = await ui.render('Payroll');
    assert.match(text(stat(node, 'Staff on payroll')), /0 0 daily · 0 monthly/);
    assert.match(text(node), /No staff on payroll/);
    assert.match(text(node), /No advances/);
    assert.match(text(node), /No payroll runs/);
});

// --------------------------------------------------------- R-45 consignments

test('consignments draws the stock out and posts the send body the worker expects', async () => {
    const ui = createUi({
        routes: {
            'GET /consignments': {
                items: [{
                    consignmentNo: 'CON-0001', customerCode: 'C-CONS', customerName: 'Adenta Distributor',
                    businessDate: '2026-12-01', batchCode: 'B-CONS-01', quantitySent: 20,
                    quantitySold: 6, quantityReturned: 4, quantityOutstanding: 10,
                    unitPriceMinor: 1200, valueOutstandingMinor: 12000, dueDate: '2026-12-10',
                    status: 'part-settled',
                    movements: [
                        { kind: 'send', businessDate: '2026-12-01', quantity: 20, evidence: 'consignment note 01', createdBy: 'Kojo Action' },
                        { kind: 'settle', businessDate: '2026-12-06', quantity: 6, docNo: 'CON-0001-S1', evidence: '6 bags sold', createdBy: 'Kojo Action' },
                    ],
                }],
                total: 1, openQuantity: 10, valueOutstandingMinor: 12000,
            },
            'GET /consignments/aging': {
                rows: [{
                    consignmentNo: 'CON-0001', customerName: 'Adenta Distributor', dueDate: '2026-12-10',
                    daysOutstanding: 2, quantityOutstanding: 10, valueOutstandingMinor: 12000, bucket: '1-30',
                }],
                asOfDate: '2026-12-12', totalQuantity: 10, totalValueMinor: 12000,
            },
            'POST /consignments': { status: 200, body: { consignmentNo: 'CON-0002' } },
        },
    });
    const { node } = await ui.render('Consignments');
    assert.match(text(stat(node, 'Bags out')), /10 20 sent · 6 sold · 4 returned/);
    assert.match(text(stat(node, 'Value outstanding')), /120\.00/);
    assert.match(text(panel(node, 'Consignments')), /Part-settled/);
    assert.match(text(panel(node, 'Aging')), /1–30/);

    const form = openDetails(node, 'Send bags on consignment');
    assert.deepEqual(fieldLabels(form), [
        'Business date', 'Customer code', 'Customer name', 'Product SKU', 'Batch code',
        'Quantity · bags', 'Unit price · GH¢', 'Due days', 'Evidence',
    ]);
    fill(form, 'Business date', '2026-12-01');
    fill(form, 'Customer code', 'C-CONS');
    fill(form, 'Customer name', 'Adenta Distributor');
    fill(form, 'Product SKU', 'SACHET-BAG');
    fill(form, 'Batch code', 'B-CONS-01');
    fill(form, 'Quantity · bags', '20');
    fill(form, 'Unit price · GH¢', '12');
    fill(form, 'Due days', '9');
    fill(form, 'Evidence', 'consignment note 01');
    await submit(form);
    const call = ui.calls.at(-1);
    assert.equal(call.path, '/consignments');
    assert.deepEqual(call.body, {
        businessDate: '2026-12-01',
        customerCode: 'C-CONS',
        customerName: 'Adenta Distributor',
        productSku: 'SACHET-BAG',
        batchCode: 'B-CONS-01',
        quantity: 20,
        unitPriceMinor: 1200,
        settlementDueDays: 9,
        evidence: 'consignment note 01',
    });
});

// --------------------------------------------------------- R-46 returnables

test('returnables draws custody and the deposit ledger and collects a deposit with the exact body', async () => {
    const customer = { customerCode: 'C-10', customerName: 'Ashaiman Lorry Station Kiosk #4', productSku: 'DISP-19L', productName: '19 L dispenser', containerKind: 'bottle' };
    const ui = createUi({
        routes: {
            'GET /returnables': {
                custody: [{ ...customer, quantityWithCustomer: 2, depositHeldMinor: 10000 }],
                movements: [
                    { ...customer, entryNo: 'RET-0001', kind: 'collect', businessDate: '2026-12-20', quantity: 10, missingQuantity: 0, depositChangeMinor: 50000, refundMinor: 0, forfeitMinor: 0, movementNo: 'DEP-0001', refundMovementNo: null, evidence: '10 bottles signed out', createdBy: 'Comfort Boateng', createdAt: '2026-12-20T09:00:00Z' },
                    { ...customer, entryNo: 'RET-0002', kind: 'return', businessDate: '2026-12-20', quantity: 6, missingQuantity: 2, depositChangeMinor: -40000, refundMinor: 30000, forfeitMinor: 10000, movementNo: null, refundMovementNo: 'DRF-0002', evidence: '6 returned, 2 missing', createdBy: 'Comfort Boateng', createdAt: '2026-12-20T10:00:00Z' },
                ],
                containersWithCustomers: 2, depositHeldMinor: 10000, currency: 'GHS',
            },
            'POST /returnables/deposits': { status: 200, body: { containersWithCustomers: 12 } },
        },
    });
    const { node } = await ui.render('Returnables');
    assert.match(text(stat(node, 'Containers with customers')), /2 1 customer · 1 container kind/);
    assert.match(text(stat(node, 'Deposit held')), /100\.00 2 bottle · customer liability/);
    assert.match(text(stat(node, 'Entries')), /2 1 collect · 1 return/);
    const custody = panel(node, 'Custody');
    assert.match(text(custody), /Ashaiman Lorry Station Kiosk #4/);
    assert.match(text(custody), /100\.00/);
    const ledger = panel(node, 'Ledger');
    assert.match(text(ledger), /RET-0001/);
    assert.match(text(ledger), /DEP-0001/);
    assert.match(text(ledger), /−400\.00/);
    assert.match(text(ledger), /300\.00/);
    assert.match(text(ledger), /DRF-0002/);

    const form = openDetails(node, 'Collect a container deposit');
    assert.deepEqual(fieldLabels(form), [
        'Business date', 'Customer code', 'Customer name', 'Product SKU', 'Container kind',
        'Quantity', 'Deposit · GH¢', 'Account code', 'Reference', 'Evidence',
    ]);
    fill(form, 'Business date', '2026-12-20');
    fill(form, 'Customer code', 'C-10');
    fill(form, 'Customer name', 'Ashaiman Lorry Station Kiosk #4');
    fill(form, 'Product SKU', 'DISP-19L');
    fill(form, 'Container kind', 'bottle');
    fill(form, 'Quantity', '10');
    fill(form, 'Deposit · GH¢', '500');
    fill(form, 'Account code', 'CASH-01');
    fill(form, 'Reference', 'DEP-20-01');
    fill(form, 'Evidence', '10 bottles signed out');
    await submit(form);
    const call = ui.calls.at(-1);
    assert.equal(call.path, '/returnables/deposits');
    assert.deepEqual(call.body, {
        businessDate: '2026-12-20',
        customerCode: 'C-10',
        customerName: 'Ashaiman Lorry Station Kiosk #4',
        productSku: 'DISP-19L',
        containerKind: 'bottle',
        quantity: 10,
        depositMinor: 50000,
        accountCode: 'CASH-01',
        reference: 'DEP-20-01',
        evidence: '10 bottles signed out',
    });
});

test('returnables renders the sachet-only empty state', async () => {
    const ui = createUi({
        routes: {
            'GET /returnables': {
                custody: [], movements: [], containersWithCustomers: 0, depositHeldMinor: 0, currency: 'GHS',
            },
        },
    });
    const { node } = await ui.render('Returnables');
    assert.match(text(stat(node, 'Containers with customers')), /0/);
    assert.match(text(panel(node, 'Custody')), /No containers with customers/);
    assert.match(text(panel(node, 'Ledger')), /No returnable movements/);
});
