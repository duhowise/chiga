using Chiga.Core;
using Xunit;

namespace Chiga.Tests;

public class ManagementReportingTests
{
    private static readonly DateTimeOffset FixedNow = new(2026, 12, 31, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Cost_Trend_Route_Margin_Open_Variance_And_Statements_Documents_Tie()
    {
        using var db = new SqliteTenantDatabase();
        var now = FixedNow;
        var at = now.ToString("O");
        TenantMigrations.ApplyPending(db, () => now);
        new OpeningBalanceStore(db, () => now).PostCash(new OpeningCashRequest
        {
            BusinessDate = "2026-12-01",
            AccountCode = "CASH-01",
            AccountName = "Cash box",
            AccountKind = "Cash",
            AmountMinor = 500_000,
            Currency = "GHS",
            Evidence = "opening count",
        }, "owner");
        SeedRun(db, at, "R-M1", "B-M1", 100, 60_000);
        SeedRun(db, at, "R-M2", "B-M2", 50, 36_000);
        db.Exec(
            "INSERT INTO dispatch_load_outs(" +
            "trip_no, business_date, route_name, route_version, status, planned_bags, " +
            "credit_bags, credit_minor, cash_bags, cash_minor, blocked_bags, blocked_minor, " +
            "total_value_minor, currency, created_by, created_at, confirmed_at, confirmed_by) " +
            "VALUES ('T-M1', '2026-12-01', 'ASH-01', 1, 'loaded', 80, 0, 0, 80, 96000, " +
            "0, 0, 96000, 'GHS', 'Yaw', ?, ?, 'Yaw')", at, at);
        db.Exec(
            "INSERT INTO trip_settlements(" +
            "trip_no, business_date, route_name, route_version, rider_code, rider_name, " +
            "vehicle_plate, vehicle_type, status, loaded_bags, sold_bags, returned_bags, " +
            "credit_bags, damaged_bags, value_loaded_minor, cash_minor, momo_minor, " +
            "credit_minor, unsold_minor, discounts_minor, price_overrides_minor, tax_minor, " +
            "tax_code, accounted_minor, variance_minor, variance_reason, variance_note, " +
            "settled_at, settled_by, created_at) " +
            "VALUES ('T-M1', '2026-12-01', 'ASH-01', 1, 'R-001', 'Musah Ibrahim', " +
            "'GT-4521-24', 'Kia truck', 'variance pending', 80, 70, 10, 0, 0, 96000, " +
            "79000, 0, 0, 12000, 0, 0, 0, '', 91000, -5000, 'cash_short', 'short', ?, ?, ?)",
            at, "Musah Ibrahim", at);
        db.Exec(
            "INSERT INTO dispatch_load_outs(" +
            "trip_no, business_date, route_name, route_version, status, planned_bags, " +
            "credit_bags, credit_minor, cash_bags, cash_minor, blocked_bags, blocked_minor, " +
            "total_value_minor, currency, created_by, created_at, confirmed_at, confirmed_by) " +
            "VALUES ('T-M2', '2026-12-02', 'ASH-02', 1, 'loaded', 40, 0, 0, 40, 48000, " +
            "0, 0, 48000, 'GHS', 'Yaw', ?, ?, 'Yaw')", at, at);
        db.Exec(
            "INSERT INTO trip_settlements(" +
            "trip_no, business_date, route_name, route_version, rider_code, rider_name, " +
            "vehicle_plate, vehicle_type, status, loaded_bags, sold_bags, returned_bags, " +
            "credit_bags, damaged_bags, value_loaded_minor, cash_minor, momo_minor, " +
            "credit_minor, unsold_minor, discounts_minor, price_overrides_minor, tax_minor, " +
            "tax_code, accounted_minor, variance_minor, variance_reason, variance_note, " +
            "settled_at, settled_by, created_at) " +
            "VALUES ('T-M2', '2026-12-02', 'ASH-02', 1, 'R-002', 'Kofi Mensah', " +
            "'GT-8832-22', 'Kia truck', 'variance pending', 40, 40, 0, 0, 0, 48000, " +
            "50000, 0, 0, 0, 0, 0, 0, '', 50000, 2000, 'overage', 'over', ?, ?, ?)",
            at, "Kofi Mensah", at);
        db.Exec(
            "INSERT INTO approval_decisions(" +
            "decision_no, kind, subject, outcome, reason, note, amount_minor, decided_by, decided_at) " +
            "VALUES ('AD-M2', 'variance', 'T-M2', 'approved', 'overage', 'resolved', 2000, " +
            "'Auntie Akos', ?)", at);
        db.Exec(
            "INSERT INTO sale_documents(" +
            "doc_no, doc_type, status, business_date, due_date, customer_code, customer_name, " +
            "trip_no, stop_seq, rider_name, vehicle_plate, currency, product_sku, product_name, " +
            "subtotal_minor, discount_minor, tax_minor, tax_code, total_minor, cash_minor, " +
            "momo_minor, credit_minor, variance_minor, posted_at, posted_by, created_at) " +
            "VALUES ('SD-M1', 'sale_receipt', 'posted', '2026-12-01', NULL, 'C-01', " +
            "'Maame Serwaa Provisions', 'T-M1', 1, 'Musah', 'GT-4521-24', 'GHS', " +
            "'SACHET-BAG', 'Sachet water · bag', 84000, 0, 0, '', 84000, 84000, 0, 0, 0, ?, 'owner', ?)",
            at, at);
        db.Exec(
            "INSERT INTO sale_document_lines(" +
            "doc_no, seq, product_sku, product_name, quantity, unit_price_minor, " +
            "discount_minor, tax_minor, line_total_minor) " +
            "VALUES ('SD-M1', 1, 'SACHET-BAG', 'Sachet water · bag', 70, 1200, 0, 0, 84000)");
        db.Exec(
            "INSERT INTO sale_document_batches(" +
            "doc_no, line_seq, seq, batch_code, quantity, unit_cost_minor) " +
            "VALUES ('SD-M1', 1, 1, 'B-M1', 70, 600)");

        var reporting = new ReportingStore(db, () => now);
        var trend = reporting.GetCostTrend("2026-12-01", "2026-12-31");
        Assert.Equal(2, trend.RunCount);
        Assert.Equal(150, trend.GoodBags);
        Assert.Equal(96_000, trend.TotalCostMinor);
        Assert.Equal(640, trend.BlendedCostPerGoodBagMinor);
        Assert.Equal(600, trend.Rows.Single(row => row.RunNo == "R-M1").CostPerGoodBagMinor);
        Assert.Equal(720, trend.Rows.Single(row => row.RunNo == "R-M2").CostPerGoodBagMinor);

        var margin = reporting.GetRouteMargin("2026-12-01", "2026-12-31");
        var ash01 = margin.Rows.Single(row => row.RouteName == "ASH-01");
        Assert.Equal(1, ash01.Trips);
        Assert.Equal(70, ash01.SoldBags);
        Assert.Equal(10, ash01.ReturnedBags);
        Assert.Equal(84_000, ash01.RevenueMinor);
        Assert.Equal(42_000, ash01.CogsMinor);
        Assert.Equal(42_000, ash01.GrossMarginMinor);
        Assert.Equal(50m, ash01.GrossMarginPercent);
        Assert.Equal(84_000, margin.RevenueMinor);

        var variances = reporting.GetOpenVarianceDashboard("2026-12-31");
        Assert.Equal(2, variances.VarianceCount);
        Assert.Equal(1, variances.OpenCount);
        Assert.Equal(-5_000, variances.OpenMinor);
        Assert.Equal(1, variances.ResolvedCount);
        Assert.Equal(2_000, variances.ResolvedMinor);
        var openRow = variances.Rows.Single(row => row.TripNo == "T-M1");
        Assert.Equal("open", openRow.State);
        Assert.Equal("cash short", openRow.ReasonLabel);

        var pnl = reporting.GetProfitAndLossDocument("2026-12-31", null);
        Assert.Equal("profit_and_loss", pnl.Kind);
        Assert.Contains(pnl.Sections[0].Rows, row => row.Cells[0] == "Sales");
        Assert.Contains(pnl.Sections[0].Rows, row => row.Cells[0] == "Net profit");
        var bs = reporting.GetBalanceSheetDocument("2026-12-31", null);
        Assert.Equal("balance_sheet", bs.Kind);
        Assert.Equal(2, bs.Sections.Count);
        var cf = reporting.GetCashFlowDocument("2026-12-31", null);
        Assert.Equal("cash_flow", cf.Kind);
        Assert.Contains(cf.Sections[0].Rows, row => row.Cells[0] == "Closing cash");
        var html = ReportDocumentRenderer.RenderHtml(pnl);
        Assert.Contains("Profit and loss", html);
        Assert.Contains("Net profit", html);
        var catalogue = reporting.GetCatalogue("2026-12-31");
        Assert.Contains(catalogue.Reports, item => item.Kind == "profit_and_loss");
        Assert.Contains(catalogue.Reports, item => item.Kind == "balance_sheet");
        Assert.Contains(catalogue.Reports, item => item.Kind == "cash_flow");
        Assert.NotNull(reporting.FindDocument("profit_and_loss", null, null, null,
            "2026-12-31", null, "owner"));
        Assert.NotNull(reporting.FindDocument("balance_sheet", null, null, null,
            "2026-12-31", null, "owner"));
        Assert.NotNull(reporting.FindDocument("cash_flow", null, null, null,
            "2026-12-31", null, "owner"));
    }

    private static void SeedRun(
        SqliteTenantDatabase db, string at, string runNo, string batchCode, int good, long cost)
    {
        db.Exec(
            "INSERT INTO production_runs(" +
            "run_no, batch_code, business_date, machine, shift, operator_name, product_sku, " +
            "product_name, shelf_life_days, expiry_date, water_source, water_drawn_litres, " +
            "bags_produced, bags_rejected, status, submitted_at, created_by, created_at) " +
            "VALUES (?, ?, '2026-12-01', 'M-01', 'A', 'Yaw', 'SACHET-BAG', " +
            "'Sachet water · bag', 90, '2027-03-01', 'borehole', '1000', ?, 0, 'released', ?, 'Yaw', ?)",
            runNo, batchCode, good, at, at);
        db.Exec(
            "INSERT INTO production_run_cost_lines(" +
            "run_no, seq, kind, quantity, unit, rate_minor, amount_minor, currency, " +
            "source, created_by, created_at) " +
            "VALUES (?, 1, 'other', '1', 'lump_sum', ?, ?, 'GHS', 'manual', 'Yaw', ?)",
            runNo, cost, cost, at);
    }
}
