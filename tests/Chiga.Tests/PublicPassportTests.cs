using System.Text.Json;
using Chiga.Core;
using Xunit;

namespace Chiga.Tests;

public class PublicPassportTests
{
    private static readonly DateTimeOffset FixedNow = new(2026, 12, 1, 12, 45, 0, TimeSpan.Zero);

    private static readonly string[] AllowedJsonKeys =
    {
        "shopCode", "shopName", "batchCode", "productName", "bestBefore",
        "bestBeforeLabel", "status", "statusLabel", "releasedLabel",
        "recallNo", "recallReason", "recallRaisedOnLabel", "actionLabel",
        "note", "publicPath",
    };

    private static void SeedBatch(SqliteTenantDatabase db)
    {
        TenantMigrations.ApplyPending(db, () => FixedNow);
        db.Exec(
            "INSERT OR REPLACE INTO tenant_meta(key, value, updated_at) " +
            "VALUES ('name', 'Adom Nsuo Pure Water', '2026-12-01T08:00:00Z')");
        db.Exec(
            "INSERT INTO production_batches(" +
            "batch_code, run_no, product_sku, product_name, good_bags, " +
            "cost_per_good_bag_minor, currency, expiry_date, shelf_life_days, " +
            "released_at, released_by, film_lot, created_at) " +
            "VALUES ('B-0412-A', 'R-0411', 'SACHET-BAG', 'Sachet water · bag', 489, 560, " +
            "'GHS', '2027-03-01', 90, '2026-12-01T12:30:00Z', 'Auntie Akos', " +
            "'FL-2026-118', '2026-12-01T12:30:00Z')");
    }

    private static void SeedRecall(SqliteTenantDatabase db)
    {
        db.Exec(
            "INSERT INTO production_recalls(" +
            "recall_no, batch_code, run_no, reason, status, good_bags, " +
            "delivered_bags, depot_bags, vehicle_bags, quarantined_bags, " +
            "wasted_bags, cost_per_good_bag_minor, currency, raised_on, " +
            "raised_at, raised_by, created_at) " +
            "VALUES ('RC-0001', 'B-0412-A', 'R-0411', 'Coliform after release', 'open', " +
            "489, 401, 30, 0, 0, 58, 560, 'GHS', '2026-12-01', " +
            "'2026-12-01T14:05:00Z', 'Auntie Akos', '2026-12-01T14:05:00Z')");
    }

    [Fact]
    public void Released_Batch_Passport_Carries_No_Recall_And_Only_Public_Fields()
    {
        using var db = new SqliteTenantDatabase();
        SeedBatch(db);
        var store = new BatchStore(db, () => FixedNow);

        var passport = store.GetPassport("b-0412-a", "Adom-Nsuo");

        Assert.Equal("adom-nsuo", passport.ShopCode);
        Assert.Equal("Adom Nsuo Pure Water", passport.ShopName);
        Assert.Equal("B-0412-A", passport.BatchCode);
        Assert.Equal("Sachet water · bag", passport.ProductName);
        Assert.Equal("2027-03-01", passport.BestBefore);
        Assert.Equal("1 Mar 2027", passport.BestBeforeLabel);
        Assert.Equal("released", passport.Status);
        Assert.Equal("Released", passport.StatusLabel);
        Assert.Equal("1 December 2026 · 12:30", passport.ReleasedLabel);
        Assert.Null(passport.RecallNo);
        Assert.Null(passport.RecallReason);
        Assert.Null(passport.RecallRaisedOnLabel);
        Assert.Null(passport.ActionLabel);
        Assert.Equal("/passport/adom-nsuo/B-0412-A", passport.PublicPath);
        Assert.Equal(PassportCache.Note, passport.Note);

        var json = JsonSerializer.Serialize(
            passport,
            PassportJsonContext.Default.BatchPassportResponse);
        using var document = JsonDocument.Parse(json);
        var keys = document.RootElement.EnumerateObject().Select(p => p.Name).ToList();
        Assert.Equal(AllowedJsonKeys.OrderBy(k => k), keys.OrderBy(k => k));
        foreach (var forbidden in new[]
                 {
                     "cost", "money", "cash", "credit", "receivable", "bags",
                     "customerCode", "riderCode", "releasedBy", "GH¢",
                 })
        {
            Assert.DoesNotContain(forbidden, json, StringComparison.OrdinalIgnoreCase);
        }
        Assert.DoesNotContain("GH¢", json, StringComparison.Ordinal);
    }

    [Fact]
    public void Recalled_Batch_Passport_Names_The_Recall_Reason_And_Action()
    {
        using var db = new SqliteTenantDatabase();
        SeedBatch(db);
        SeedRecall(db);
        var store = new BatchStore(db, () => FixedNow);

        var passport = store.GetPassport("B-0412-A", "adom-nsuo");

        Assert.Equal("recalled", passport.Status);
        Assert.Equal("Recalled", passport.StatusLabel);
        Assert.Equal("RC-0001", passport.RecallNo);
        Assert.Equal("Coliform after release", passport.RecallReason);
        Assert.Equal("1 December 2026", passport.RecallRaisedOnLabel);
        Assert.Equal("Do not sell · return to the shop", passport.ActionLabel);
        Assert.Equal("1 Mar 2027", passport.BestBeforeLabel);
    }

    [Fact]
    public void Unknown_Batch_Passport_Is_Not_Found()
    {
        using var db = new SqliteTenantDatabase();
        SeedBatch(db);
        var store = new BatchStore(db, () => FixedNow);

        var unknown = Assert.Throws<ConfigurationRefusalException>(() =>
            store.GetPassport("B-NOPE", "adom-nsuo"));
        Assert.Equal(404, unknown.Status);
        Assert.Equal("Passport · not found", unknown.State);

        var blank = Assert.Throws<ConfigurationRefusalException>(() =>
            store.GetPassport("  ", "adom-nsuo"));
        Assert.Equal(404, blank.Status);
        Assert.Equal("Passport · not found", blank.State);
    }

    [Fact]
    public void Passport_Html_Shows_The_Frames_Words_And_Escapes_Input()
    {
        var passport = new BatchPassportResponse(
            "adom-nsuo",
            "Adom Nsuo Pure Water",
            "B-0412-A",
            "Sachet water · bag",
            "2027-03-01",
            "1 Mar 2027",
            "recalled",
            "Recalled",
            "1 December 2026 · 12:30",
            "RC-0001",
            "Coliform <b>after</b> release",
            "1 December 2026",
            PassportCache.RecalledAction,
            PassportCache.Note,
            "/passport/adom-nsuo/B-0412-A");

        var html = PassportPage.RenderHtml(passport);

        Assert.Contains("Batch passport", html);
        Assert.Contains("Adom Nsuo Pure Water", html);
        Assert.Contains("Public · no sign-in", html);
        Assert.Contains("1 Mar 2027", html);
        Assert.Contains("Recalled", html);
        Assert.Contains("RC-0001", html);
        Assert.Contains("Coliform &lt;b&gt;after&lt;/b&gt; release", html);
        Assert.DoesNotContain("<b>after</b>", html);
        Assert.Contains("Do not sell · return to the shop", html);
        Assert.Contains(PassportCache.Note, html);
        Assert.DoesNotContain("<script", html, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Maame", html);
        Assert.DoesNotContain("GH¢", html, StringComparison.Ordinal);
    }

    [Fact]
    public void Passport_Released_Html_Omits_Recall_Rows()
    {
        var passport = new BatchPassportResponse(
            "adom-nsuo",
            "Adom Nsuo Pure Water",
            "B-0412-B",
            "Sachet water · bag",
            "2027-03-01",
            "1 Mar 2027",
            "released",
            "Released",
            "1 December 2026 · 16:00",
            null,
            null,
            null,
            null,
            PassportCache.Note,
            "/passport/adom-nsuo/B-0412-B");

        var html = PassportPage.RenderHtml(passport);

        Assert.Contains("Released", html);
        Assert.DoesNotContain("Recall", html);
        Assert.DoesNotContain("Do not sell", html);
        Assert.DoesNotContain("Action", html);
    }

    [Fact]
    public void Passport_Cache_Key_Is_Tenant_And_Batch_Scoped()
    {
        Assert.Equal(
            "passport:v1:adom-nsuo:B-0412-A",
            PassportCache.Key(" Adom-Nsuo ", " b-0412-a "));
        Assert.Equal(
            "/passport/adom-nsuo/B-0412-A",
            PassportCache.PathFor("adom-nsuo", "b-0412-a"));
        Assert.Equal(300, PassportCache.TtlSeconds);
    }

    [Fact]
    public void Find_Batch_Code_For_Run_Resolves_The_Released_Batch()
    {
        using var db = new SqliteTenantDatabase();
        SeedBatch(db);
        var store = new BatchStore(db, () => FixedNow);

        Assert.Equal("B-0412-A", store.FindBatchCodeForRun("r-0411"));
        Assert.Null(store.FindBatchCodeForRun("R-NOPE"));
    }
}
