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
