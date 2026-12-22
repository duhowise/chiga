using System.Text.Json;
using Chiga.Core;
using Xunit;

namespace Chiga.Tests;

public class FixtureStoreTests
{
    private static readonly DateTimeOffset FixedNow = new(2026, 12, 17, 9, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Load_Stores_The_Acceptance_Day_And_Health_Reports_Migration_5()
    {
        using var db = new SqliteTenantDatabase();
        var fixture = new FixtureStore(db, "ashaiman", () => FixedNow);
        var document = ReadFixture();

        var result = fixture.Load(FixtureJson());

        Assert.Equal("ashaiman-tuesday", result.Fixture);
        Assert.Equal("2026-12-01", result.BusinessDate);
        Assert.Equal("GHS", result.Currency);
        Assert.Equal(2, result.Trips);
        Assert.Equal(2, result.Runs);
        Assert.Equal(2, result.Debtors);
        Assert.True(result.BagsBalanced);
        Assert.True(result.MoneyBalanced);
        Assert.Equal(FixedNow.ToString("O"), result.LoadedAt);

        Assert.Equal(1, Count(db, "fixture_days"));
        Assert.Equal(2, Count(db, "fixture_runs"));
        Assert.Equal(2, Count(db, "fixture_trips"));
        Assert.Equal(2, Count(db, "fixture_debtors"));

        var health = new TenantStore(db, "ashaiman", () => FixedNow).Health();
        Assert.Equal("Ashaiman Pure Water", health.Name);
        Assert.Equal(28, health.Schema.Applied);
        Assert.Equal(0, health.Schema.Pending);
        Assert.Equal("0028 · production telemetry", health.Schema.Latest);
        Assert.Equal(96, health.Storage.Tables);
        var events = new TenantStore(db, "ashaiman", () => FixedNow).ListAuditEvents();
        Assert.Contains(events, row => row.Kind == "fixture"
            && row.Payload == "ashaiman-tuesday 2026-12-01");

        // A second load replaces the day's rows instead of duplicating them.
        fixture.Load(document);
        Assert.Equal(1, Count(db, "fixture_days"));
        Assert.Equal(2, Count(db, "fixture_runs"));
        Assert.Equal(2, Count(db, "fixture_trips"));
        Assert.Equal(2, Count(db, "fixture_debtors"));
    }

    [Fact]
    public void Acceptance_Surfaces_Pass_All_35_Acceptance_Checks()
    {
        using var db = new SqliteTenantDatabase();
        var fixture = new FixtureStore(db, "ashaiman", () => FixedNow);
        var document = ReadFixture();
        fixture.Load(document);

        var close = fixture.GetDayClose("2026-12-01");
        Assert.NotNull(close);
        var dispatch = fixture.GetDispatchSummary("2026-12-01");
        Assert.NotNull(dispatch);
        var runs = fixture.GetRuns();
        Assert.Equal(2, runs.Items.Count);
        var settlements = fixture.GetSettlementTrips("2026-12-01");
        Assert.NotNull(settlements);
        var owner = fixture.GetOwnerMoneyView("2026-12-01");
        Assert.NotNull(owner);

        var expected = document.Expected!;
        Assert.Equal(new[] { "T-1201-A", "T-1201-B" }, dispatch!.Rows.Select(row => row.TripNo));
        Assert.Equal("Ashaiman/Tema Station", dispatch.Rows[0].RouteName);
        Assert.Equal("Afienya/Oyibi", dispatch.Rows[1].RouteName);
        Assert.Equal("GT-4521-24", dispatch.Rows[0].Vehicle);
        Assert.Equal(12, dispatch.Rows[0].StopsPlanned);
        Assert.Equal(11, dispatch.Rows[0].StopsServed);
        Assert.Equal(1, dispatch.Rows[0].StopsSkipped);
        Assert.Equal(9, dispatch.Rows[1].StopsPlanned);
        Assert.Equal(8, dispatch.Rows[1].StopsServed);
        Assert.Equal(1, dispatch.Rows[1].StopsSkipped);

        var tripB = settlements!.Trips.Single(trip => trip.TripNo == "T-1201-B");
        Assert.Equal("settled", tripB.Status);
        Assert.Equal(-8_500, tripB.VarianceMinor);
        Assert.Equal("cash_short", tripB.VarianceReason);
        Assert.Equal("u-owner", tripB.OwnerApprovedBy);
        Assert.Equal(264_000, tripB.ValueLoadedMinor);
        Assert.Equal(255_500, tripB.AccountedMinor);
        var tripA = settlements.Trips.Single(trip => trip.TripNo == "T-1201-A");
        Assert.Equal(0, tripA.VarianceMinor);
        Assert.Equal(360_000, tripA.ValueLoadedMinor);

        Assert.Equal(424_340, owner!.Positions.InStockMinor);
        Assert.Equal(537_500, owner.Positions.InCashMinor);
        Assert.Equal(24_000, owner.Positions.InDebtMinor);
        Assert.Equal(1_000, owner.Production.Produced);
        Assert.Equal(22, owner.Production.Rejected);
        Assert.Equal(978, owner.Production.GoodBags);
        Assert.Equal(570, owner.Production.BlendedCostPerGoodBagMinor);
        Assert.Equal(new[] { 560d, 580d }, owner.Production.Runs.Select(run => run.CostPerGoodBagMinor));
        Assert.Equal(570_000, owner.MoneyIn.RevenueMinor);
        Assert.Equal(295_180, owner.MoneyIn.NetMinor);
        Assert.Equal(2, owner.Blockers.TripsSettled);
        Assert.Equal(2, owner.Blockers.TripsTotal);
        Assert.Equal(1, owner.Blockers.MomoWalletsReconciled);
        Assert.Equal(1, owner.Blockers.MomoWalletsTotal);
        Assert.Equal(1, owner.Blockers.VariancesApproved);
        Assert.Equal(1, owner.Blockers.VariancesTotal);
        Assert.Equal(1, owner.Blockers.CashBoxesCounted);
        Assert.Equal(1, owner.Blockers.CashBoxesTotal);

        var checks = new List<(string Label, bool Holds, object? Actual, object? Expected)>();
        void Check(string label, bool holds, object? actual = null, object? expected = null)
            => checks.Add((label, holds, actual, expected));

        var bags = close!.Bags;
        var money = close.Money;
        var varianceTerm = money.Terms.Single(term =>
            term.Name.StartsWith("Variance", StringComparison.Ordinal));
        Check("Bags check · bags left", bags.Balanced, bags.LeftMinorOrQty, bags.RightMinorOrQty);
        Check("Bags check · difference", bags.DifferenceMinorOrQty == 0, bags.DifferenceMinorOrQty, 0);
        Check("Bags check · terms", bags.Terms.Count > 0, bags.Terms.Count);
        Check("Money check · value left", money.Balanced, money.LeftMinorOrQty, money.RightMinorOrQty);
        Check("Money check · difference", money.DifferenceMinorOrQty == 0, money.DifferenceMinorOrQty, 0);
        Check("Money check · variance direction",
            varianceTerm.Name == "Variance · short" && varianceTerm.Operator == "+"
                && varianceTerm.Value == 8_500,
            varianceTerm.Value, 8_500);
        Assert.Equal(money.RightMinorOrQty,
            money.Terms.Sum(term => term.Operator == "−" ? -term.Value : term.Value));
        Check("in stock is a figure", close.Positions.InStockMinor > 0, close.Positions.InStockMinor);
        Check("in cash is not negative", close.Positions.InCashMinor >= 0, close.Positions.InCashMinor);
        Check("in debt", close.Positions.InDebtMinor >= 0, close.Positions.InDebtMinor);
        Check("debtors list ties to in debt",
            close.DebtorsRowsTotalMinor == close.Positions.InDebtMinor,
            close.DebtorsRowsTotalMinor, close.Positions.InDebtMinor);
        Check("closing depot bags are a figure", close.ClosingDepotBags >= 0, close.ClosingDepotBags);

        var stopped = dispatch.StopsPlanned;
        var served = dispatch.StopsServed;
        var skipped = dispatch.StopsSkipped;
        Check("dispatch · served + skipped = stops", served + skipped == stopped, served + skipped, stopped);
        Check("dispatch · trips", dispatch.Trips > 0, dispatch.Trips);
        Check("dispatch · vehicles", dispatch.VehiclesActive > 0, dispatch.VehiclesActive);
        Check("dispatch · bags loaded ≥ delivered",
            dispatch.BagsLoaded >= dispatch.BagsDelivered, dispatch.BagsLoaded, dispatch.BagsDelivered);
        Check("dispatch · T-1201-A stops reconcile",
            dispatch.Rows[0].StopsServed + dispatch.Rows[0].StopsSkipped == dispatch.Rows[0].StopsPlanned,
            dispatch.Rows[0].StopsServed + dispatch.Rows[0].StopsSkipped, dispatch.Rows[0].StopsPlanned);
        Check("dispatch · T-1201-B stops reconcile",
            dispatch.Rows[1].StopsServed + dispatch.Rows[1].StopsSkipped == dispatch.Rows[1].StopsPlanned,
            dispatch.Rows[1].StopsServed + dispatch.Rows[1].StopsSkipped, dispatch.Rows[1].StopsPlanned);

        foreach (var run in runs.Items)
        {
            Check($"run {run.RunNo} · cost per good bag has its denominator",
                run.GoodBags > 0 && run.TotalCostMinor > 0, run.CostPerGoodBagMinor);
        }

        Check("A · produced", close.ProducedBags == expected.IdentityA!.Produced,
            close.ProducedBags, expected.IdentityA!.Produced);
        Check("A · bags difference", bags.DifferenceMinorOrQty == expected.IdentityA!.Difference,
            bags.DifferenceMinorOrQty, expected.IdentityA!.Difference);
        Check("Money check · value loaded", money.LeftMinorOrQty == expected.IdentityB!.ValueLoadedMinor,
            money.LeftMinorOrQty, expected.IdentityB!.ValueLoadedMinor);
        Check("Money check · value difference", money.DifferenceMinorOrQty == expected.IdentityB!.Difference,
            money.DifferenceMinorOrQty, expected.IdentityB!.Difference);
        Check("in stock", close.Positions.InStockMinor == expected.MoneyPositions!.InStockMinor,
            close.Positions.InStockMinor, expected.MoneyPositions!.InStockMinor);
        Check("in cash", close.Positions.InCashMinor == expected.MoneyPositions!.InCashMinor,
            close.Positions.InCashMinor, expected.MoneyPositions!.InCashMinor);
        Check("in debt", close.Positions.InDebtMinor == expected.MoneyPositions!.InDebtMinor,
            close.Positions.InDebtMinor, expected.MoneyPositions!.InDebtMinor);
        Check("debtors total", close.DebtorsRowsTotalMinor == expected.DebtorsTotalMinor,
            close.DebtorsRowsTotalMinor, expected.DebtorsTotalMinor);
        Check("closing depot bags", close.ClosingDepotBags == expected.ClosingDepotStock!.Closing,
            close.ClosingDepotBags, expected.ClosingDepotStock!.Closing);
        Check("dispatch · trips", dispatch.Trips == expected.Dispatch!.Trips,
            dispatch.Trips, expected.Dispatch!.Trips);
        Check("dispatch · vehicles", dispatch.VehiclesActive == expected.Dispatch!.Vehicles,
            dispatch.VehiclesActive, expected.Dispatch!.Vehicles);
        Check("dispatch · stops planned", dispatch.StopsPlanned == expected.Dispatch!.StopsPlanned,
            dispatch.StopsPlanned, expected.Dispatch!.StopsPlanned);
        Check("dispatch · stops served", dispatch.StopsServed == expected.Dispatch!.StopsServed,
            dispatch.StopsServed, expected.Dispatch!.StopsServed);
        Check("dispatch · stops skipped", dispatch.StopsSkipped == expected.Dispatch!.StopsSkipped,
            dispatch.StopsSkipped, expected.Dispatch!.StopsSkipped);
        Check("dispatch · bags loaded", dispatch.BagsLoaded == expected.Dispatch!.BagsLoaded,
            dispatch.BagsLoaded, expected.Dispatch!.BagsLoaded);
        Check("dispatch · bags delivered", dispatch.BagsDelivered == expected.Dispatch!.BagsDelivered,
            dispatch.BagsDelivered, expected.Dispatch!.BagsDelivered);

        Assert.Equal(35, checks.Count);
        foreach (var check in checks)
        {
            Assert.True(check.Holds, $"{check.Label}: actual {check.Actual}, expected {check.Expected}");
        }
    }

    [Fact]
    public void Load_Refuses_Unreadable_Unrecognised_And_Untied_Fixtures()
    {
        using var db = new SqliteTenantDatabase();
        var fixture = new FixtureStore(db, "ashaiman", () => FixedNow);

        var unreadable = Assert.Throws<FixtureRefusalException>(() => fixture.Load("{ not json"));
        Assert.Equal(400, unreadable.Status);
        Assert.Equal("Fixture · unreadable", unreadable.State);

        var unrecognised = ReadFixture();
        unrecognised.Fixture = "another-day";
        var notRecognised = Assert.Throws<FixtureRefusalException>(() => fixture.Load(unrecognised));
        Assert.Equal(400, notRecognised.Status);
        Assert.Equal("Fixture · not recognised", notRecognised.State);

        var untied = ReadFixture();
        untied.Expected!.IdentityA!.Produced = 999;
        var badIdentity = Assert.Throws<FixtureRefusalException>(() => fixture.Load(untied));
        Assert.Equal(422, badIdentity.Status);
        Assert.Equal("Fixture · does not tie", badIdentity.State);

        var noDenominator = ReadFixture();
        noDenominator.Expected!.Runs![0].CostPerGoodBagMinor = 0;
        var badCost = Assert.Throws<FixtureRefusalException>(() => fixture.Load(noDenominator));
        Assert.Equal(422, badCost.Status);
        Assert.Equal("Fixture · does not tie", badCost.State);

        Assert.Equal(0, Count(db, "fixture_days"));
        Assert.Equal(0, Count(db, "fixture_runs"));
        Assert.Equal(0, Count(db, "fixture_trips"));
        Assert.Equal(0, Count(db, "fixture_debtors"));
    }

    [Fact]
    public void Fixture_Load_And_Reads_Are_Isolated_Per_Tenant()
    {
        using var dbA = new SqliteTenantDatabase();
        using var dbB = new SqliteTenantDatabase();
        var ashaiman = new FixtureStore(dbA, "ashaiman", () => FixedNow);
        var tema = new FixtureStore(dbB, "tema", () => FixedNow);

        ashaiman.Load(FixtureJson());

        Assert.NotNull(ashaiman.GetDayClose("2026-12-01"));
        Assert.Null(tema.GetDayClose("2026-12-01"));
        Assert.Null(tema.GetDispatchSummary("2026-12-01"));
        Assert.Null(tema.GetSettlementTrips("2026-12-01"));
        Assert.Null(tema.GetOwnerMoneyView("2026-12-01"));
        Assert.Empty(tema.GetRuns().Items);
        Assert.Equal(0, Count(dbB, "fixture_days"));
        Assert.Equal(0, Count(dbB, "fixture_trips"));

        tema.Load(FixtureJson());
        Assert.NotNull(tema.GetDayClose("2026-12-01"));
        Assert.Equal(1, Count(dbA, "fixture_days"));
        Assert.Equal(1, Count(dbB, "fixture_days"));
    }

    [Fact]
    public void Fixture_Response_Dtos_Serialize_As_CamelCase_With_Source_Generated_Context()
    {
        using var db = new SqliteTenantDatabase();
        var fixture = new FixtureStore(db, "ashaiman", () => FixedNow);
        fixture.Load(FixtureJson());
        var close = fixture.GetDayClose("2026-12-01")!;
        var json = JsonSerializer.Serialize(close, FixtureJsonContext.Default.DayCloseResponse);

        Assert.Contains("\"businessDate\":\"2026-12-01\"", json);
        Assert.Contains("\"producedBags\":1000", json);
        Assert.Contains("\"closingDepotBags\":503", json);
        Assert.Contains("\"debtorsRowsTotalMinor\":24000", json);
        Assert.Contains("\"leftMinorOrQty\":624000", json);
        Assert.Contains("\"differenceMinorOrQty\":0", json);
        Assert.Contains("\"inStockMinor\":424340", json);
        Assert.DoesNotContain("\"operator\":\"-\"", json);
        Assert.Contains("\"customer\":\"Maame Serwaa Provisions\"", json);
        var roundtrip = JsonSerializer.Deserialize(json, FixtureJsonContext.Default.DayCloseResponse);
        Assert.NotNull(roundtrip);
        var variance = roundtrip!.Money.Terms.Single(term =>
            term.Name.StartsWith("Variance", StringComparison.Ordinal));
        Assert.Equal("Variance · short", variance.Name);
        Assert.Equal("+", variance.Operator);
        Assert.Equal(8_500, variance.Value);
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

    private static string FixtureJson() => File.ReadAllText(FindFixture());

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
        throw new FileNotFoundException("docs/product/fixtures/ashaiman-tuesday.json not found");
    }

    private static long Count(SqliteTenantDatabase db, string table)
        => db.Exec($"SELECT COUNT(*) AS n FROM {table}").Rows[0].GetInt64("n");
}
