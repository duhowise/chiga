using Chiga.Core;
using Xunit;

namespace Chiga.Tests;

public class ExpenseReportingTests
{
    private static readonly DateTimeOffset FixedNow = new(2026, 12, 15, 18, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Operating_Expenses_Bills_Cash_Movements_And_Write_Offs_Reach_Profit_And_Trial_Balance()
    {
        using var db = new SqliteTenantDatabase();
        var now = FixedNow;
        TenantMigrations.ApplyPending(db, () => now);
        var cashBook = new CashBookStore(db, () => now);
        cashBook.OpenAccount(new MoneyAccountOpenRequest
        {
            Code = "CASH-01",
            Name = "Cash box",
            Kind = "Cash",
            Currency = "GHS",
            FloatTargetMinor = 0,
        }, "owner");
        cashBook.PostMovement(new MoneyMovementPostRequest
        {
            AccountCode = "CASH-01",
            Reason = "Opening float",
            Direction = "In",
            BusinessDate = "2026-12-15",
            AmountMinor = 200_000,
        }, "owner");
        cashBook.PostMovement(new MoneyMovementPostRequest
        {
            AccountCode = "CASH-01",
            Reason = "Rent payment",
            Direction = "Out",
            BusinessDate = "2026-12-15",
            AmountMinor = 10_000,
        }, "owner");
        cashBook.PostMovement(new MoneyMovementPostRequest
        {
            AccountCode = "CASH-01",
            Reason = "Bank charges",
            Direction = "Out",
            BusinessDate = "2026-12-15",
            AmountMinor = 1_000,
        }, "owner");
        cashBook.PostMovement(new MoneyMovementPostRequest
        {
            AccountCode = "CASH-01",
            Reason = "Diesel for generator",
            Direction = "Out",
            BusinessDate = "2026-12-15",
            AmountMinor = 2_000,
        }, "owner");

        var stock = new StockStore(db, () => now);
        stock.CreateSupplier(new SupplierCreateRequest
        {
            Code = "SUP-RENT",
            Name = "Adom Properties",
            Type = "Landlord",
        }, "owner");
        stock.RecordBill(new SupplierBillCreateRequest
        {
            DocNo = "SB-RENT-1",
            SupplierCode = "SUP-RENT",
            Description = "Shop rent · December",
            IssuedDate = "2026-12-15",
            DueDate = "2026-12-31",
            Basis = "actual",
            Currency = "GHS",
            Lines = new List<SupplierBillLineCreateRequest>
            {
                new()
                {
                    Item = "Shop rent",
                    CostKind = "rent",
                    Quantity = 1m,
                    Unit = "month",
                    UnitPriceMinor = 20_000,
                    Currency = "GHS",
                },
            },
        }, "owner");

        var postedAt = "2026-12-15T12:00:00Z";
        SeedSaleDocument(db, "SR-1", "sale_receipt", "Walk-in", 100_000, 100_000, 0, postedAt);
        db.Exec(
            "INSERT INTO money_movements(" +
            "movement_no, leg, account_code, account_name, account_kind, business_date, kind, " +
            "direction, amount_minor, delta_minor, balance_before_minor, balance_after_minor, " +
            "currency, reference, reason, note, counterparty, label, transfer_no, source_type, " +
            "source_ref, posted_at, posted_by, created_at) " +
            "VALUES ('RC-9001', 0, 'CASH-01', 'Cash box', 'cash', '2026-12-15', 'sale_cash', 'in', " +
            "100000, 100000, 0, 100000, 'GHS', 'SR-1', 'sale', NULL, 'Walk-in', 'RC-9001', NULL, " +
            "'sale', 'SR-1', ?, 'owner', ?)",
            postedAt, postedAt);
        SeedSaleDocument(db, "INV-1", "invoice", "Maame Serwaa Provisions", 4_000, 0, 4_000, postedAt);
        db.Exec(
            "INSERT INTO receivable_write_offs(" +
            "doc_no, invoice_doc_no, customer_code, customer_name, amount_minor, currency, " +
            "business_date, reason, note, outstanding_before_minor, outstanding_after_minor, " +
            "debtors_before_minor, debtors_after_minor, written_off_by, written_off_at, created_at) " +
            "VALUES ('WO-1', 'INV-1', 'C-001', 'Maame Serwaa Provisions', 4000, 'GHS', " +
            "'2026-12-15', 'bad debt', NULL, 4000, 0, 4000, 0, 'owner', ?, ?)",
            postedAt, postedAt);

        var reporting = new ReportingStore(db, () => now);
        var trial = reporting.GetTrialBalance("2026-12-15", null);
        Assert.Equal(0, trial.DifferenceMinor);
        Assert.Equal(287_000, Balance(trial, "11" + "00"));
        Assert.Equal(30_000, Balance(trial, "53" + "10"));
        Assert.Equal(1_000, Balance(trial, "53" + "50"));
        Assert.Equal(2_000, Balance(trial, "53" + "60"));
        Assert.Equal(4_000, Balance(trial, "52" + "00"));
        Assert.Equal(-20_000, Balance(trial, "21" + "00"));
        Assert.Equal(-104_000, Balance(trial, "40" + "00"));
        Assert.Equal(-200_000, Balance(trial, "30" + "00"));

        var statements = reporting.GetStatements("2026-12-15", null);
        Assert.Equal(104_000, statements.SalesMinor);
        Assert.Equal(0, statements.CogsMinor);
        Assert.Equal(104_000, statements.GrossMinor);
        Assert.Equal(0, statements.RiderVarianceMinor);
        Assert.Equal(67_000, statements.NetMinor);
        Assert.True(statements.ProfitAndLossBalanced);
        Assert.Contains(statements.ProfitAndLossLines, line => line.Label == "Rent" && line.AmountMinor == -30_000);
        Assert.Contains(statements.ProfitAndLossLines,
            line => line.Label == "Professional and financial fees" && line.AmountMinor == -1_000);
        Assert.Contains(statements.ProfitAndLossLines,
            line => line.Label == "Utilities" && line.AmountMinor == -2_000);
        Assert.Contains(statements.ProfitAndLossLines,
            line => line.Label == "Write-offs" && line.AmountMinor == -4_000);
        Assert.True(statements.BalanceSheetBalanced);
        Assert.True(statements.CashFlowBalanced);
        Assert.Equal(287_000, statements.CashClosingMinor);

        var owner = reporting.GetOwnerOverview("2026-12-15");
        Assert.Equal(67_000, owner.MoneyIn.NetMinor);
        Assert.Equal(104_000, owner.MoneyIn.RevenueMinor);
        Assert.Equal(33_000, owner.MoneyIn.GrossMinor - owner.MoneyIn.NetMinor - 4_000);
    }

    [Fact]
    public void Live_Run_Cost_Flows_Through_Cost_Of_Sales_To_Net_Profit_And_Trial_Balance()
    {
        using var db = new SqliteTenantDatabase();
        var now = FixedNow;
        TenantMigrations.ApplyPending(db, () => now);
        var at = now.ToString("O");
        db.Exec(
            "INSERT INTO production_runs(" +
            "run_no, batch_code, business_date, machine, shift, operator_name, product_sku, " +
            "product_name, shelf_life_days, expiry_date, water_source, water_drawn_litres, " +
            "bags_produced, bags_rejected, status, submitted_at, created_by, created_at) " +
            "VALUES ('R-COST-1', 'B-COST-1', '2026-12-15', 'M-01', 'A', 'Yaw Mensah', " +
            "'SACHET-BAG', 'Sachet water · bag', 90, '2027-03-01', 'borehole', '100', " +
            "10, 0, 'released', ?, 'Yaw Mensah', ?)",
            at, at);
        db.Exec(
            "INSERT INTO production_run_cost_lines(" +
            "run_no, seq, kind, quantity, unit, rate_minor, amount_minor, currency, " +
            "source, created_by, created_at) " +
            "VALUES ('R-COST-1', 1, 'electricity', '10', 'kWh', 1000, 10000, 'GHS', " +
            "'manual', 'Yaw Mensah', ?)", at);
        db.Exec(
            "INSERT INTO production_batches(" +
            "batch_code, run_no, product_sku, product_name, good_bags, " +
            "cost_per_good_bag_minor, currency, expiry_date, shelf_life_days, " +
            "released_at, released_by, film_lot, created_at) " +
            "VALUES ('B-COST-1', 'R-COST-1', 'SACHET-BAG', 'Sachet water · bag', 10, " +
            "1000, 'GHS', '2027-03-01', 90, ?, 'Auntie Akos', NULL, ?)",
            at, at);
        db.Exec(
            "INSERT INTO production_batch_allocations(" +
            "batch_code, kind, bags, trip_no, stop_seq, customer_code, customer_name, " +
            "vehicle_plate, rider_name, documents, value_minor, occurred_on, created_by, created_at) " +
            "VALUES ('B-COST-1', 'delivered', 2, 'T-COST', 1, 'WALKIN', 'Walk-in', '', '', " +
            "'SR-COST', 2400, '2026-12-15', 'owner', ?)", at);
        SeedSaleDocument(db, "SR-COST", "sale_receipt", "Walk-in", 2_400, 2_400, 0, at);
        db.Exec(
            "INSERT INTO sale_document_lines(" +
            "doc_no, seq, product_sku, product_name, quantity, unit_price_minor, " +
            "discount_minor, tax_minor, line_total_minor) " +
            "VALUES ('SR-COST', 1, 'SACHET-BAG', 'Sachet water · bag', 2, 1200, 0, 0, 2400)");
        db.Exec(
            "INSERT INTO sale_document_batches(" +
            "doc_no, line_seq, seq, batch_code, quantity, unit_cost_minor) " +
            "VALUES ('SR-COST', 1, 1, 'B-COST-1', 2, 1000)");
        db.Exec(
            "INSERT INTO money_movements(" +
            "movement_no, leg, account_code, account_name, account_kind, business_date, kind, " +
            "direction, amount_minor, delta_minor, balance_before_minor, balance_after_minor, " +
            "currency, reference, reason, note, counterparty, label, transfer_no, source_type, " +
            "source_ref, posted_at, posted_by, created_at) " +
            "VALUES ('RC-COST', 0, 'CASH-01', 'Cash box', 'cash', '2026-12-15', 'sale_cash', 'in', " +
            "2400, 2400, 0, 2400, 'GHS', 'SR-COST', 'sale', NULL, 'Walk-in', 'RC-COST', NULL, " +
            "'sale', 'SR-COST', ?, 'owner', ?)",
            at, at);

        var reporting = new ReportingStore(db, () => now);
        var trial = reporting.GetTrialBalance("2026-12-15", null);
        Assert.Equal(0, trial.DifferenceMinor);
        Assert.Equal(2_400, Balance(trial, "11" + "00"));
        Assert.Equal(8_000, Balance(trial, "13" + "00"));
        Assert.Equal(2_000, Balance(trial, "50" + "00"));
        Assert.Equal(-10_000, Balance(trial, "21" + "50"));
        Assert.Equal(-2_400, Balance(trial, "40" + "00"));
        var statements = reporting.GetStatements("2026-12-15", null);
        Assert.Equal(2_400, statements.SalesMinor);
        Assert.Equal(2_000, statements.CogsMinor);
        Assert.Equal(400, statements.GrossMinor);
        Assert.Equal(400, statements.NetMinor);
        Assert.True(statements.ProfitAndLossBalanced);
        Assert.True(statements.BalanceSheetBalanced);
        var owner = reporting.GetOwnerOverview("2026-12-15");
        Assert.Equal(400, owner.MoneyIn.NetMinor);
        Assert.Equal(8_000, owner.Positions.Single(row => row.Key == "stock").ValueMinor);
    }

    private static void SeedSaleDocument(
        SqliteTenantDatabase db,
        string docNo,
        string docType,
        string customerName,
        long total,
        long cash,
        long credit,
        string postedAt)
    {
        db.Exec(
            "INSERT INTO sale_documents(" +
            "doc_no, doc_type, status, business_date, due_date, customer_code, customer_name, " +
            "trip_no, stop_seq, rider_name, vehicle_plate, currency, product_sku, product_name, " +
            "subtotal_minor, discount_minor, tax_minor, tax_code, total_minor, cash_minor, " +
            "momo_minor, credit_minor, variance_minor, credit_limit_minor, limit_after_minor, " +
            "posted_at, posted_by, created_at) " +
            "VALUES (?, ?, 'posted', '2026-12-15', ?, 'C-001', ?, '', 0, '', '', 'GHS', " +
            "'SACHET-BAG', 'Sachet water · bag', ?, 0, 0, '', ?, ?, 0, ?, 0, ?, ?, ?, 'owner', ?)",
            docNo,
            docType,
            docType == "invoice" ? "2026-12-22" : null,
            customerName,
            total,
            total,
            cash,
            credit,
            docType == "invoice" ? 100_000L : (long?)null,
            docType == "invoice" ? 96_000L : (long?)null,
            postedAt,
            postedAt);
    }

    private static long Balance(TrialBalanceResponse trial, string code)
        => trial.Rows.Single(row => row.Code == code).ClosingMinor;
}
