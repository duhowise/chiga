using Chiga.Core;
using Xunit;

namespace Chiga.Tests;

public class PricingGuardrailTests
{
    private static readonly DateTimeOffset FixedNow = new(2026, 12, 10, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Guardrail_Refuses_Out_Of_Bounds_Price_Until_Approved_By_Another_Actor()
    {
        using var db = new SqliteTenantDatabase();
        var now = FixedNow;
        TenantMigrations.ApplyPending(db, () => now);
        var pricing = new PricingGuardrailStore(db, () => now);
        var guardrail = pricing.CreateGuardrail(new PricingGuardrailCreateRequest
        {
            ProductSku = "SACHET-500",
            CustomerTier = "retail",
            Scope = "association",
            FloorMinor = 1_000,
            CeilingMinor = 1_500,
            EffectiveFrom = "2026-12-01",
            EffectiveTo = "2026-12-31",
            Evidence = "association circular 12",
        }, "owner");
        Assert.Equal("GR-0001", guardrail.GuardrailNo);
        Assert.Equal("current", guardrail.Status);
        var overlap = Assert.Throws<ConfigurationRefusalException>(() =>
            pricing.CreateGuardrail(new PricingGuardrailCreateRequest
            {
                ProductSku = "SACHET-500",
                CustomerTier = "retail",
                Scope = "association",
                FloorMinor = 1_100,
                CeilingMinor = 1_400,
                EffectiveFrom = "2026-12-15",
                Evidence = "overlap",
            }, "owner"));
        Assert.Equal(409, overlap.Status);
        Assert.Equal("Pricing · guardrail overlaps", overlap.State);

        var scopes = new[] { "association", "ASH-01" };
        Assert.Equal(1_200, pricing.AllowPrice(
            "SACHET-500", "retail", scopes, "C-01", "2026-12-10", 1_200));
        var refused = Assert.Throws<ConfigurationRefusalException>(() =>
            pricing.AllowPrice("SACHET-500", "retail", scopes, "C-01", "2026-12-10", 900));
        Assert.Equal(422, refused.Status);
        Assert.Equal("Pricing · override approval required", refused.State);

        var request = pricing.RequestOverride(new PriceOverrideCreateRequest
        {
            BusinessDate = "2026-12-10",
            CustomerCode = "C-01",
            CustomerName = "Maame Serwaa Provisions",
            ProductSku = "SACHET-500",
            CustomerTier = "retail",
            Scope = "association",
            ProposedPriceMinor = 900,
            Reason = "market day promotion",
            Evidence = "promo brief",
        }, "Musah Ibrahim");
        Assert.Equal("PO-0001", request.OverrideNo);
        Assert.Equal("pending", request.Status);
        Assert.Throws<ConfigurationRefusalException>(() =>
            pricing.AllowPrice("SACHET-500", "retail", scopes, "C-01", "2026-12-10", 900));
        var self = Assert.Throws<ConfigurationRefusalException>(() =>
            pricing.DecideOverride("PO-0001", new PriceOverrideDecisionRequest
            {
                Outcome = "approved",
                Note = "self approval",
            }, "Musah Ibrahim"));
        Assert.Equal(409, self.Status);
        Assert.Equal("Pricing · self approval", self.State);
        var approved = pricing.DecideOverride("PO-0001", new PriceOverrideDecisionRequest
        {
            Outcome = "approved",
            Note = "approved for market day",
        }, "Auntie Akos");
        Assert.Equal("approved", approved.Status);
        Assert.Equal("PD-0001", approved.DecisionNo);
        Assert.Equal("Auntie Akos", approved.DecidedBy);
        Assert.Equal(900, pricing.AllowPrice(
            "SACHET-500", "retail", scopes, "C-01", "2026-12-10", 900));
        Assert.Throws<ConfigurationRefusalException>(() =>
            pricing.AllowPrice("SACHET-500", "retail", scopes, "C-01", "2026-12-11", 900));
        var already = Assert.Throws<ConfigurationRefusalException>(() =>
            pricing.DecideOverride("PO-0001", new PriceOverrideDecisionRequest
            {
                Outcome = "rejected",
            }, "Auntie Akos"));
        Assert.Equal(409, already.Status);
        Assert.Equal("Pricing · already decided", already.State);
        Assert.Equal(1, db.Exec(
            "SELECT COUNT(*) AS n FROM approval_decisions WHERE kind = 'price_override'")
            .Rows[0].GetInt64("n"));

        Assert.Equal(900, pricing.AllowPrice(
            "SACHET-500", "retail", scopes, "C-01", "2026-11-30", 900));
        Assert.Equal(900, pricing.AllowPrice(
            "SACHET-500", "retail", scopes, "C-01", "2027-01-02", 900));
        var above = pricing.RequestOverride(new PriceOverrideCreateRequest
        {
            BusinessDate = "2026-12-10",
            CustomerCode = "C-02",
            CustomerName = "Golden Spoon Chop Bar",
            ProductSku = "SACHET-500",
            CustomerTier = "retail",
            Scope = "association",
            ProposedPriceMinor = 1_600,
            Reason = "premium stop",
            Evidence = "brief",
        }, "Musah Ibrahim");
        Assert.Equal("PO-0002", above.OverrideNo);
        var rejected = pricing.DecideOverride("PO-0002", new PriceOverrideDecisionRequest
        {
            Outcome = "rejected",
            Note = "above ceiling",
        }, "Auntie Akos");
        Assert.Equal("rejected", rejected.Status);
        Assert.Throws<ConfigurationRefusalException>(() =>
            pricing.AllowPrice("SACHET-500", "retail", scopes, "C-02", "2026-12-10", 1_600));
        var within = Assert.Throws<ConfigurationRefusalException>(() =>
            pricing.RequestOverride(new PriceOverrideCreateRequest
            {
                BusinessDate = "2026-12-10",
                CustomerCode = "C-03",
                CustomerName = "Kiosk",
                ProductSku = "SACHET-500",
                CustomerTier = "retail",
                Scope = "association",
                ProposedPriceMinor = 1_200,
                Reason = "normal price",
                Evidence = "brief",
            }, "Musah Ibrahim"));
        Assert.Equal(422, within.Status);
        Assert.Equal("Pricing · within guardrail", within.State);
    }
}
