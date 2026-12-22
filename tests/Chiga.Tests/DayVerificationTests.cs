using System.Text.Json;
using Chiga.Core;
using Xunit;

namespace Chiga.Tests;

public class DayVerificationTests
{
    private static readonly DateTimeOffset FixedNow = new(2026, 12, 17, 9, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Run_On_The_Loaded_Fixture_Day_Holds_Every_Check()
    {
        using var db = new SqliteTenantDatabase();
        var fixture = new FixtureStore(db, "ashaiman", () => FixedNow);
        fixture.Load(ReadFixture());

        var result = DayVerification.Run("ashaiman", null, fixture);

        Assert.True(result.Evaluated);
        Assert.Equal("ashaiman", result.Tenant);
        Assert.Equal("2026-12-01", result.BusinessDate);
        Assert.True(result.Holds);
        Assert.Equal(0, result.Failed);
        Assert.Equal(0, result.Skipped);
        Assert.Equal(20, result.Checked);
        Assert.Equal(20, result.Rows.Count);
        Assert.Equal("20 checked · 0 failed · 0 not evaluable", result.Summary);
        Assert.All(result.Rows, row => Assert.Equal(DayVerification.Pass, row.State));

        Assert.Contains(result.Rows, row => row.Label == "Bags check · bags left"
            && row.Value == row.Expected);
        Assert.Contains(result.Rows, row => row.Label == "Money check · terms add up"
            && row.Value == row.Expected && row.State == DayVerification.Pass);
        Assert.Contains(result.Rows, row => row.Label == "Money check · variance direction"
            && row.Value == "short 8500" && row.State == DayVerification.Pass);
        Assert.Contains(result.Rows, row => row.Label == "Positions · debtors tie to in debt"
            && row.Value == row.Expected);
        Assert.Contains(result.Rows, row => row.Label == "Dispatch · stops reconcile"
            && row.Value == "19 + 2" && row.Expected == "21");
        Assert.Contains(result.Rows, row => row.Label == "Dispatch · T-1201-A stops reconcile");
        Assert.Contains(result.Rows, row => row.Label == "Dispatch · T-1201-B stops reconcile");
        Assert.Contains(result.Rows,
            row => row.Label == "Run R-0411 · cost per good bag has its denominator");
        Assert.Contains(result.Rows,
            row => row.Label == "Run R-0412 · cost per good bag has its denominator");

        // An explicit date resolves the same day; a different date has no books.
        var explicitDate = DayVerification.Run("ashaiman", "2026-12-01", fixture);
        Assert.True(explicitDate.Holds);
        var otherDate = DayVerification.Run("ashaiman", "2026-12-02", fixture);
        Assert.False(otherDate.Evaluated);
        Assert.False(otherDate.Holds);
        Assert.Empty(otherDate.Rows);
        Assert.Equal("no fixture day loaded for this tenant", otherDate.Summary);
    }

    [Fact]
    public void Run_Reports_No_Loaded_Day_For_A_Tenant_Without_A_Fixture()
    {
        using var db = new SqliteTenantDatabase();
        var fixture = new FixtureStore(db, "tema", () => FixedNow);

        var result = DayVerification.Run("tema", null, fixture);

        Assert.False(result.Evaluated);
        Assert.False(result.Holds);
        Assert.Equal(string.Empty, result.BusinessDate);
        Assert.Empty(result.Rows);
        Assert.Equal(0, result.Checked);
        Assert.Equal("no fixture day loaded for this tenant", result.Summary);
    }

    [Fact]
    public void Run_Fails_The_Trip_Reconcile_When_Served_And_Skipped_Leave_Stops()
    {
        using var db = new SqliteTenantDatabase();
        var fixture = new FixtureStore(db, "ashaiman", () => FixedNow);
        fixture.Load(ReadFixture());
        db.Exec("UPDATE fixture_trips SET stops_served = stops_served + 1 WHERE trip_no = 'T-1201-A'");

        var result = DayVerification.Run("ashaiman", null, fixture);

        Assert.True(result.Evaluated);
        Assert.False(result.Holds);
        Assert.True(result.Failed >= 1);
        var trip = Assert.Single(result.Rows,
            row => row.Label == "Dispatch · T-1201-A stops reconcile");
        Assert.Equal(DayVerification.Fail, trip.State);
        Assert.Equal("12 + 1", trip.Value);
        Assert.Equal("12", trip.Expected);
        Assert.Contains(result.Rows,
            row => row.Label == "Dispatch · stops reconcile" && row.State == DayVerification.Fail);
        Assert.DoesNotContain(result.Rows, row => row.State == DayVerification.NotEvaluable);
    }

    [Fact]
    public void Run_Flags_A_Zero_Cost_Per_Good_Bag_Run()
    {
        using var db = new SqliteTenantDatabase();
        var fixture = new FixtureStore(db, "ashaiman", () => FixedNow);
        fixture.Load(ReadFixture());
        db.Exec("UPDATE fixture_runs SET cost_per_good_bag_minor = 0 WHERE run_no = 'R-0411'");

        var result = DayVerification.Run("ashaiman", null, fixture);

        Assert.False(result.Holds);
        Assert.Equal(1, result.Failed);
        var row = Assert.Single(result.Rows,
            item => item.Label == "Run R-0411 · cost withheld not zero");
        Assert.Equal(DayVerification.Fail, row.State);
        Assert.Equal("0", row.Value);
    }

    [Fact]
    public void RunLive_Reads_The_Shops_Own_Books_Without_A_Fixture()
    {
        using var db = new SqliteTenantDatabase();
        var now = new DateTimeOffset(2026, 12, 1, 18, 40, 0, TimeSpan.Zero);
        TenantMigrations.ApplyPending(db, () => now);
        new CashBookStore(db, () => now).OpenAccount(new MoneyAccountOpenRequest
        {
            Code = "CASH-01",
            Name = "Cash box",
            Kind = "Cash",
            Currency = "GHS",
            FloatTargetMinor = 0,
        }, "Auntie Akos");
        SeedLiveDay(db, now);
        new SettlementStore(db, () => now).Post("T-1201-LIVE", new TripSettlementPostRequest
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

        var fixture = new FixtureStore(db, "ashaiman", () => now);
        var live = DayVerification.RunLive("ashaiman", null, db, () => now);

        Assert.True(live.Evaluated);
        Assert.Equal(DayVerification.LiveSource, live.Source);
        Assert.Equal("ashaiman", live.Tenant);
        Assert.Equal("2026-12-01", live.BusinessDate);
        Assert.True(live.Holds);
        Assert.Equal(0, live.Failed);
        Assert.Equal(0, live.Skipped);
        Assert.Equal(18, live.Checked);
        Assert.Equal("18 checked · 0 failed · 0 not evaluable", live.Summary);
        Assert.All(live.Rows, row => Assert.Equal(DayVerification.Pass, row.State));
        Assert.Contains(live.Rows,
            row => row.Label == "Money check · terms add up" && row.Value == "96000");
        Assert.Contains(live.Rows,
            row => row.Label == "Positions · debtors tie to in debt" && row.Value == "0");
        Assert.Contains(live.Rows,
            row => row.Label == "Dispatch · T-1201-LIVE stops reconcile"
                && row.Value == "1 + 0" && row.Expected == "1");
        Assert.Contains(live.Rows,
            row => row.Label == "Run R-LIVE-01 · cost per good bag has its denominator"
                && row.Value == "600");

        // The platform route prefers the fixture day when one is loaded and
        // falls back to the live books otherwise.
        var viaTenant = DayVerification.RunForTenant("ashaiman", null, fixture, db, () => now);
        Assert.Equal(DayVerification.LiveSource, viaTenant.Source);
        Assert.True(viaTenant.Holds);

        var otherDate = DayVerification.RunLive("ashaiman", "2026-12-02", db, () => now);
        Assert.False(otherDate.Evaluated);
        Assert.False(otherDate.Holds);
        Assert.Empty(otherDate.Rows);
        Assert.Equal("no live day on 2026-12-02", otherDate.Summary);
    }

    [Fact]
    public void RunLive_Flags_An_Unsettled_Load_Out_And_An_Empty_Tenant()
    {
        using var db = new SqliteTenantDatabase();
        var now = new DateTimeOffset(2026, 12, 1, 18, 40, 0, TimeSpan.Zero);
        var empty = DayVerification.RunLive("tema", null, db, () => now);
        Assert.False(empty.Evaluated);
        Assert.Equal(DayVerification.LiveSource, empty.Source);
        Assert.Equal("no day loaded for this tenant", empty.Summary);

        TenantMigrations.ApplyPending(db, () => now);
        SeedLiveDay(db, now);

        var live = DayVerification.RunLive("ashaiman", null, db, () => now);

        Assert.True(live.Evaluated);
        Assert.False(live.Holds);
        Assert.True(live.Failed >= 2);
        Assert.Contains(live.Rows,
            row => row.Label == "Money check · value left" && row.State == DayVerification.Fail);
        Assert.Contains(live.Rows,
            row => row.Label == "Dispatch · T-1201-LIVE stops reconcile"
                && row.State == DayVerification.Fail && row.Value == "0 + 0");
        Assert.Contains(live.Rows,
            row => row.Label == "Money check · terms add up" && row.State == DayVerification.Pass);
    }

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

    private static AshaimanFixtureDocument ReadFixture()
    {
        var path = FindFixture();
        var json = File.ReadAllText(path);
        var document = JsonSerializer.Deserialize(
            json,
            FixtureJsonContext.Default.AshaimanFixtureDocument);
        Assert.NotNull(document);
        return document!;
    }

    private static string FindFixture()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null)
        {
            var candidate = Path.Combine(
                directory.FullName,
                "docs",
                "product",
                "fixtures",
                "ashaiman-tuesday.json");
            if (File.Exists(candidate))
            {
                return candidate;
            }
            directory = directory.Parent;
        }
        throw new FileNotFoundException("ashaiman-tuesday.json not found above the test binary");
    }
}
