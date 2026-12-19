using Chiga.Core;
using Xunit;

namespace Chiga.Tests;

public class LiveReportingTests
{
    private static readonly DateTimeOffset FixedNow = new(2026, 12, 1, 18, 40, 0, TimeSpan.Zero);

    [Fact]
    public void Live_Day_Close_Owner_View_And_Books_Tie_Without_Fixture()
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
        }, "Auntie Akos");

        SeedLiveDay(db, now);

        var settlement = new SettlementStore(db, () => now).Post("T-1201-LIVE", new TripSettlementPostRequest
        {
            Stops = new List<SettlementStopPostRequest>
            {
                new()
                {
                    Seq = 1,
                    Outcome = "partial",
                    DeliveredBags = 70,
                    ReturnedBags = 10,
                    CashMinor = 84_000,
                    MomoMinor = 0,
                    CreditMinor = 0,
                    ReturnReason = "unsold",
                },
            },
        }, "Musah Ibrahim");
        Assert.Equal(96_000, settlement.AccountedMinor);
        Assert.Equal(0, settlement.VarianceMinor);

        var closeStore = new CloseStore(db, () => now);
        var blocked = closeStore.GetDayClose("2026-12-01");
        Assert.True(blocked.Bags.Balanced);
        Assert.True(blocked.Money.Balanced);
        Assert.Equal(100, blocked.Bags.LeftMinorOrQty);
        Assert.Equal(70, blocked.Bags.Terms.Single(term => term.Name == "Sold to customers").Value);
        Assert.Equal(10, blocked.Bags.Terms.Single(term => term.Name == "Back in the depot").Value);
        Assert.Equal(30, blocked.ClosingDepotBags);
        Assert.Equal(18_000, blocked.Positions.InStockMinor);
        Assert.Equal(84_000, blocked.Positions.InCashMinor);
        Assert.Equal(0, blocked.Positions.InDebtMinor);
        Assert.Equal(new[] { "cash_box_uncounted" }, blocked.Blockers.Select(row => row.Code));
        Assert.False(blocked.CanClose);

        var counted = cashBook.PostReconciliation(new MoneyReconciliationPostRequest
        {
            AccountCode = "CASH-01",
            PeriodStart = "2026-12-01",
            PeriodEnd = "2026-12-01",
            CountedMinor = 84_000,
            Note = "Counted at close",
        }, "Comfort Boateng");
        cashBook.LockReconciliation(counted.ReconciliationNo, "Comfort Boateng");

        var ready = closeStore.GetDayClose("2026-12-01");
        Assert.Empty(ready.Blockers);
        Assert.True(ready.IsBalanced);
        Assert.True(ready.CanClose);
        Assert.Equal("balanced", ready.Status);
        Assert.Equal(96_000, ready.Money.LeftMinorOrQty);
        Assert.Equal(96_000, ready.Money.RightMinorOrQty);
        Assert.Equal(42_000, ready.GrossProfitMinor);
        Assert.Equal(42_000, ready.NetProfitMinor);

        var reporting = new ReportingStore(db, () => now);
        var owner = reporting.GetOwnerOverview("2026-12-01");
        Assert.True(owner.IdentitiesBalance);
        Assert.True(owner.ReadyToClose);
        Assert.Equal(100, owner.Production.Produced);
        Assert.Equal(0, owner.Production.Rejected);
        Assert.Equal(100, owner.Production.GoodBags);
        Assert.Equal(600d, owner.Production.BlendedCostPerGoodBagMinor);
        Assert.Equal(18_000, owner.Positions.Single(row => row.Key == "stock").ValueMinor);
        Assert.Equal(84_000, owner.Positions.Single(row => row.Key == "cash").ValueMinor);
        Assert.Equal(0, owner.Positions.Single(row => row.Key == "debt").ValueMinor);
        Assert.Equal(84_000, owner.MoneyIn.RevenueMinor);
        Assert.Equal(42_000, owner.MoneyIn.CogsMinor);
        Assert.Equal(42_000, owner.MoneyIn.GrossMinor);
        Assert.Equal(42_000, owner.MoneyIn.NetMinor);
        Assert.All(owner.Blockers, blocker => Assert.True(blocker.Clear));

        var closed = closeStore.CloseDay("2026-12-01", "Auntie Akos");
        Assert.Equal("closed", closed.Status);
        Assert.Equal(0, db.Exec("SELECT COUNT(*) AS n FROM fixture_days").Rows[0].GetInt64("n"));

        var trial = reporting.GetTrialBalance("2026-12-01", null);
        Assert.Equal(0, trial.DifferenceMinor);
        Assert.Equal(trial.TotalDebitsMinor, trial.TotalCreditsMinor);
        Assert.Equal(84_000, Balance(trial, "11" + "00"));
        Assert.Equal(18_000, Balance(trial, "13" + "00"));
        Assert.Equal(42_000, Balance(trial, "50" + "00"));
        Assert.Equal(-84_000, Balance(trial, "40" + "00"));
        Assert.Equal(-60_000, Balance(trial, "21" + "50"));

        var statements = reporting.GetStatements("2026-12-01", null);
        Assert.Equal(84_000, statements.SalesMinor);
        Assert.Equal(42_000, statements.CogsMinor);
        Assert.Equal(42_000, statements.GrossMinor);
        Assert.Equal(0, statements.RiderVarianceMinor);
        Assert.Equal(42_000, statements.NetMinor);
        Assert.True(statements.BalanceSheetBalanced);
        Assert.True(statements.CashFlowBalanced);
        Assert.Equal(84_000, statements.CashClosingMinor);
    }


    [Fact]
    public void Fresh_Tenant_Empty_Day_Reads_Zero_And_Refuses_Close()
    {
        using var db = new SqliteTenantDatabase();
        var now = FixedNow;
        TenantMigrations.ApplyPending(db, () => now);

        var close = new CloseStore(db, () => now).GetDayClose("2026-12-01");
        Assert.True(close.IsBalanced);
        Assert.Equal(0, close.ProducedBags);
        Assert.Equal(0, close.ClosingDepotBags);
        Assert.Equal("2026-12-01", close.BusinessDate);

        var owner = new ReportingStore(db, () => now).GetOwnerOverview("2026-12-01");
        Assert.True(owner.IdentitiesBalance);
        Assert.Equal(0, owner.Production.Produced);
        Assert.All(owner.Positions, position => Assert.Equal(0, position.ValueMinor));

        var refusal = Assert.Throws<ConfigurationRefusalException>(() =>
            new CloseStore(db, () => now).CloseDay("2026-12-01", "Auntie Akos"));
        Assert.Equal(409, refusal.Status);
        Assert.Equal("Day close · no live events", refusal.State);
    }

    private static long Balance(TrialBalanceResponse trial, string code)
        => trial.Rows.Single(row => row.Code == code).ClosingMinor;

    private static void SeedLiveDay(SqliteTenantDatabase db, DateTimeOffset now)
    {
        var at = now.ToString("O");
        db.Exec(
            "INSERT INTO production_runs(" +
            "run_no, batch_code, business_date, machine, shift, operator_name, product_sku, " +
            "product_name, shelf_life_days, expiry_date, water_source, water_drawn_litres, " +
            "bags_produced, bags_rejected, status, submitted_at, created_by, created_at) " +
            "VALUES ('R-LIVE-01', 'B-LIVE-01', '2026-12-01', 'M-01', 'A', 'Yaw Mensah', " +
            "'SACHET-BAG', 'Sachet water · bag', 90, '2027-03-01', 'borehole', '1000', " +
            "100, 0, 'released', ?, 'Yaw Mensah', ?)",
            at, at);
        db.Exec(
            "INSERT INTO production_run_cost_lines(" +
            "run_no, seq, kind, quantity, unit, rate_minor, amount_minor, currency, " +
            "source, created_by, created_at) " +
            "VALUES ('R-LIVE-01', 1, 'other', '1', 'lump_sum', 60000, 60000, 'GHS', " +
            "'manual', 'Yaw Mensah', ?)", at);
        db.Exec(
            "INSERT INTO production_batches(" +
            "batch_code, run_no, product_sku, product_name, good_bags, " +
            "cost_per_good_bag_minor, currency, expiry_date, shelf_life_days, " +
            "released_at, released_by, film_lot, created_at) " +
            "VALUES ('B-LIVE-01', 'R-LIVE-01', 'SACHET-BAG', 'Sachet water · bag', 100, " +
            "600, 'GHS', '2027-03-01', 90, ?, 'Auntie Akos', NULL, ?)",
            at, at);
        db.Exec(
            "INSERT INTO dispatch_trip_snapshots(" +
            "trip_no, business_date, route_name, route_version, rider_code, rider_name, " +
            "vehicle_plate, vehicle_type, vehicle_capacity_bags, created_at) " +
            "VALUES ('T-1201-LIVE', '2026-12-01', 'ASH-01', 1, 'R-001', 'Musah Ibrahim', " +
            "'GT-4521-24', 'Kia truck', 1000, ?)", at);
        db.Exec(
            "INSERT INTO dispatch_load_outs(" +
            "trip_no, business_date, route_name, route_version, status, planned_bags, " +
            "credit_bags, credit_minor, cash_bags, cash_minor, blocked_bags, blocked_minor, " +
            "total_value_minor, currency, created_by, created_at, confirmed_at, confirmed_by) " +
            "VALUES ('T-1201-LIVE', '2026-12-01', 'ASH-01', 1, 'loaded', 80, 0, 0, 80, 96000, " +
            "0, 0, 96000, 'GHS', 'Yaw Mensah', ?, ?, 'Yaw Mensah')", at, at);
        db.Exec(
            "INSERT INTO dispatch_load_out_stops(" +
            "trip_no, seq, customer_code, customer_name, planned_bags, unit_price_minor, " +
            "planned_value_minor, credit_bags, credit_minor, cash_bags, cash_minor, " +
            "credit_limit_minor, credit_days, credit_request_bags, blocked_bags, " +
            "blocked_minor, over_limit_minor, still_available_minor, gate_status, " +
            "pending_request_no, offline) " +
            "VALUES ('T-1201-LIVE', 1, 'C-001', 'Maame Serwaa Provisions', 80, 1200, 96000, " +
            "0, 0, 80, 96000, 0, 7, 0, 0, 0, 0, 0, 'cash_at_stop', NULL, 0)");
        db.Exec(
            "INSERT INTO dispatch_load_out_batches(" +
            "trip_no, seq, batch_code, expiry_date, bags, unit_cost_minor, currency, created_at) " +
            "VALUES ('T-1201-LIVE', 1, 'B-LIVE-01', '2027-03-01', 80, 600, 'GHS', ?)", at);
    }
}
