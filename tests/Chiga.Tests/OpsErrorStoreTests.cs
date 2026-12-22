using Chiga.Core;
using Xunit;

namespace Chiga.Tests;

public class OpsErrorStoreTests
{
    private static readonly DateTimeOffset FixedNow =
        new(2026, 12, 15, 9, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Record_Counts_By_Day_Route_And_Status_Without_A_Body()
    {
        using var db = new SqliteTenantDatabase();
        TenantMigrations.ApplyPending(db, () => FixedNow);
        var store = new OpsErrorStore(db, () => FixedNow);

        var first = store.Record("/Settlement/", 409, "ref-1", FixedNow);
        var second = store.Record("settlement", 409, "ref-2", FixedNow.AddMinutes(1));
        store.Record("close", 500, "ref-3", FixedNow);
        store.Record("client:day-close", 0, "exception", FixedNow);

        Assert.Equal("settlement", first.Route);
        Assert.Equal(1, first.Count);
        Assert.Equal("409", first.StatusLabel);
        Assert.Equal(2, second.Count);
        Assert.Equal("ref-2", second.LastRef);
        Assert.Equal("15 Dec 09:01", second.LastAtLabel);

        var list = store.List(7, FixedNow.AddDays(1));

        Assert.Equal(7, list.Days);
        Assert.Equal(4, list.Total);
        Assert.Equal(3, list.Rows.Count);
        Assert.Equal("Check · 3 route rows · 4 occurrences", list.Checks.Single().Label);
        var settlement = list.Rows.Single(row => row.Route == "settlement");
        Assert.Equal(2, settlement.Count);
        Assert.Equal("ref-2", settlement.LastRef);
        var client = list.Rows.Single(row => row.Route == "client:day-close");
        Assert.Equal(0, client.Status);
        Assert.Equal("Client", client.StatusLabel);
        Assert.Equal("exception", client.LastRef);

        // The table stores counts only: no column can hold a body or a name.
        var columns = db.Exec("PRAGMA table_info(ops_request_errors)").Rows
            .Select(row => row.GetString("name"))
            .ToArray();
        Assert.Equal(
            new[] { "day", "route", "status", "count", "last_at", "last_ref" },
            columns);
    }

    [Fact]
    public void Record_Prunes_Days_Past_The_Keep_Window_And_List_Bounds_The_Query()
    {
        using var db = new SqliteTenantDatabase();
        TenantMigrations.ApplyPending(db, () => FixedNow);
        var store = new OpsErrorStore(db, () => FixedNow);

        store.Record("close", 500, "ref-1", FixedNow);

        var later = store.List(7, FixedNow.AddDays(8));
        Assert.Equal(0, later.Total);
        Assert.Empty(later.Rows);

        var future = FixedNow.AddDays(OpsErrorStore.KeepDays + 2);
        store.Record("close", 500, "ref-2", future);

        Assert.Equal(0, db.Exec(
            "SELECT COUNT(*) AS n FROM ops_request_errors WHERE day = '2026-12-15'")
            .Rows[0].GetInt64("n"));
        var kept = store.List(7, future);
        Assert.Equal(1, kept.Total);
        Assert.Equal("ref-2", kept.Rows.Single().LastRef);

        // A long route token is cut to a bounded class, never stored raw.
        var longRoute = store.Record(new string('a', 80), 422, "ref", future);
        Assert.Equal(48, longRoute.Route.Length);
    }
}
