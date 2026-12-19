using System.Text.Json;
using Chiga.Core;
using Xunit;

namespace Chiga.Tests;

public class PricingTaxCreditTests
{
    private static readonly DateTimeOffset FixedNow = new(2026, 12, 17, 12, 0, 0, TimeSpan.Zero);

    private static ProductLineCreateRequest SachetLine() => new()
    {
        Code = "sachet",
        AtomicUnit = "bag",
        UnitsPerSellable = 30,
        UnitVolumeMl = 500,
        Returnable = false,
    };

    private static ProductLineCreateRequest BottledLine() => new()
    {
        Code = "bottled",
        AtomicUnit = "carton",
        UnitsPerSellable = 24,
        UnitVolumeMl = 500,
        Returnable = false,
    };

    private static void SeedProducts(SqliteTenantDatabase db)
    {
        var lines = new ProductLineStore(db, () => FixedNow);
        lines.Create(SachetLine());
        lines.Create(BottledLine());
        var products = new ProductStore(db, () => FixedNow);
        products.Create(new ProductCreateRequest
        {
            LineCode = "sachet",
            Sku = "SACHET-BAG",
            Name = "Sachet water · bag",
            VolumeMl = 15000,
            ShelfLifeDays = 90,
            TaxRateCode = null,
        });
    }

    private static PriceListCreateRequest PriceRequest(Action<PriceListCreateRequest>? mutate = null)
    {
        var request = new PriceListCreateRequest
        {
            Sku = "SACHET-BAG",
            CustomerTier = "retail",
            Scope = "Ashaiman association",
            PriceMinor = 1200,
            Currency = "GHS",
            EffectiveFrom = "2026-12-01",
            EffectiveTo = null,
        };
        mutate?.Invoke(request);
        return request;
    }

    private static TaxRatePartRequest Part(
        int seq,
        string name,
        decimal percent,
        string postingKey,
        string baseCode = "line_net",
        string amountType = "percent",
        string direction = "output",
        bool inclusive = false,
        long? fixedAmountMinor = null,
        string? fixedCurrency = null) => new()
        {
            Seq = seq,
            Name = name,
            Percent = percent,
            AmountType = amountType,
            Direction = direction,
            Inclusive = inclusive,
            PostingKey = postingKey,
            Base = baseCode,
            FixedAmountMinor = fixedAmountMinor,
            FixedAmountCurrency = fixedCurrency,
        };

    private static TaxRateCreateRequest RateRequest(Action<TaxRateCreateRequest>? mutate = null)
    {
        var request = new TaxRateCreateRequest
        {
            Code = "VAT-STD",
            Name = "Standard rate",
            LineCode = "sachet",
            Base = "line_net",
            EffectiveFrom = "2026-12-01",
            EffectiveTo = null,
            Parts = new List<TaxRatePartRequest>
            {
                Part(1, "VAT", 15m, "2200"),
                Part(2, "NHIL", 2.5m, "2201"),
                Part(3, "GETFund", 2.5m, "2202"),
            },
        };
        mutate?.Invoke(request);
        return request;
    }

    private static CreditTermsCreateRequest TermsRequest(Action<CreditTermsCreateRequest>? mutate = null)
    {
        var request = new CreditTermsCreateRequest
        {
            Customer = "Maame Serwaa Provisions",
            LimitMinor = 20000,
            Currency = "GHS",
            Days = 7,
            EffectiveFrom = "2026-12-15",
            Note = null,
        };
        mutate?.Invoke(request);
        return request;
    }

    [Fact]
    public void PriceList_EffectiveDated_Tiers_Overlap_And_Supersede()
    {
        using var db = new SqliteTenantDatabase();
        SeedProducts(db);
        var store = new PriceListStore(db, () => FixedNow);
        Assert.Empty(store.List().Items);

        var current = store.Create(PriceRequest(), "Auntie Akos");
        Assert.Equal("Bag · 30 × 500 ml", current.UnitLabel);
        Assert.Equal("retail", current.CustomerTier);
        Assert.Equal("Ashaiman association", current.Scope);
        Assert.Equal(1200, current.PriceMinor);
        Assert.Equal("GHS", current.Currency);
        Assert.Equal("2026-12-01", current.EffectiveFrom);
        Assert.Null(current.EffectiveTo);
        Assert.Equal("Auntie Akos", current.CreatedBy);
        Assert.Equal("load-out · sale · credit", current.UsedBy);
        Assert.Equal("current", current.Status);

        // A future price for the same unit, tier and scope closes the prior
        // open-ended window and appends its own scheduled row.
        var scheduled = store.Create(
            PriceRequest(request =>
            {
                request.PriceMinor = 1250;
                request.EffectiveFrom = "2027-01-01";
            }),
            "Auntie Akos");
        Assert.Equal("scheduled", scheduled.Status);
        Assert.Equal(1250, scheduled.PriceMinor);
        Assert.Equal(
            "2026-12-31",
            store.GetEffective("SACHET-BAG", "retail", "Ashaiman association", "2026-12-17")!
                .EffectiveTo);
        Assert.Equal(
            1250,
            store.GetEffective("SACHET-BAG", "retail", "Ashaiman association", "2027-01-01")!
                .PriceMinor);

        var distributor = store.Create(
            PriceRequest(request =>
            {
                request.CustomerTier = "distributor";
                request.PriceMinor = 1100;
                request.EffectiveFrom = "2027-01-01";
            }),
            "Auntie Akos");
        Assert.Equal("distributor", distributor.CustomerTier);
        Assert.Equal("scheduled", distributor.Status);

        var otherScope = store.Create(
            PriceRequest(request =>
            {
                request.Scope = "Tema";
                request.PriceMinor = 1150;
                request.EffectiveFrom = "2026-12-01";
                request.EffectiveTo = "2026-12-31";
            }),
            "Auntie Akos");
        Assert.Equal("current", otherScope.Status);

        var past = store.Create(
            PriceRequest(request =>
            {
                request.Scope = "Accra";
                request.PriceMinor = 1100;
                request.EffectiveFrom = "2026-11-01";
                request.EffectiveTo = "2026-11-30";
            }),
            "Auntie Akos");
        Assert.Equal("superseded", past.Status);

        var all = store.List("2026-12-17");
        Assert.Equal(5, all.Total);
        Assert.Equal(2, all.Current);
        Assert.Equal(2, all.Scheduled);
        Assert.Equal(1, all.Superseded);

        AssertRefused(
            () => store.Create(
                PriceRequest(request =>
                {
                    request.Scope = "Tema";
                    request.PriceMinor = 1300;
                    request.EffectiveFrom = "2026-12-15";
                    request.EffectiveTo = "2027-01-15";
                }),
                "Auntie Akos"),
            422,
            "Price list · overlaps");

        AssertRefused(() => store.Create(null, "Auntie Akos"), 400, "Price list · unreadable");
        AssertRefused(
            () => store.Create(PriceRequest(r => r.Sku = " "), "Auntie Akos"),
            422,
            "Price list · unit required");
        AssertRefused(
            () => store.Create(PriceRequest(r => r.Sku = "MISSING"), "Auntie Akos"),
            404,
            "Price list · unit not found");
        AssertRefused(
            () => store.Create(PriceRequest(r => r.CustomerTier = "wholesale"), "Auntie Akos"),
            422,
            "Price list · tier invalid");
        AssertRefused(
            () => store.Create(PriceRequest(r => r.Scope = " "), "Auntie Akos"),
            422,
            "Price list · scope required");
        AssertRefused(
            () => store.Create(PriceRequest(r => r.PriceMinor = null), "Auntie Akos"),
            422,
            "Price list · price required");
        AssertRefused(
            () => store.Create(PriceRequest(r => r.PriceMinor = -1), "Auntie Akos"),
            422,
            "Price list · price invalid");
        AssertRefused(
            () => store.Create(PriceRequest(r => r.Currency = "cedis"), "Auntie Akos"),
            422,
            "Price list · currency invalid");
        AssertRefused(
            () => store.Create(PriceRequest(r => r.EffectiveFrom = "1 Dec 2026"), "Auntie Akos"),
            422,
            "Price list · effective from invalid");
        AssertRefused(
            () => store.Create(
                PriceRequest(r =>
                {
                    r.EffectiveFrom = "2026-12-10";
                    r.EffectiveTo = "2026-12-01";
                }),
                "Auntie Akos"),
            422,
            "Price list · window invalid");
        AssertRefused(() => store.List("not-a-date"), 422, "Price list · date invalid");
    }

    [Fact]
    public void TaxRate_OrderedParts_Sum_Rounding_Overlap_And_Close()
    {
        using var db = new SqliteTenantDatabase();
        SeedProducts(db);
        var store = new TaxRateStore(db, () => FixedNow);
        Assert.Empty(store.List().Items);

        var exempt = store.Create(
            RateRequest(request =>
            {
                request.Code = "SACHET-EXEMPT";
                request.Name = "Sachet exempt";
                request.Parts = new List<TaxRatePartRequest>
                {
                    Part(1, "Exempt", 0m, "2200"),
                };
            }),
            "Auntie Akos");
        Assert.Equal("in force", exempt.State);
        Assert.Equal(0m, exempt.TotalPercent);
        Assert.Equal("Auntie Akos", exempt.CreatedBy);

        // Parts may arrive in any order; the rate reads and applies them by seq.
        // Each part is rounded individually, so 101 × (15% + 2.5% + 2.5%) is
        // 15 + 3 + 3 = 21 minor, never a blended 20.
        var standard = store.Create(
            RateRequest(request =>
            {
                request.Code = "BOTTLED-DISTILLED";
                request.Name = "Bottled distilled";
                request.LineCode = "bottled";
                request.EffectiveFrom = "2027-02-01";
                request.Parts = new List<TaxRatePartRequest>
                {
                    Part(3, "GETFund", 2.5m, "2202"),
                    Part(1, "VAT", 15m, "2200"),
                    Part(2, "NHIL", 2.5m, "2201"),
                };
            }),
            "Auntie Akos");
        Assert.Equal("Draft", standard.State);
        Assert.Equal(new[] { 1, 2, 3 }, standard.Parts.Select(part => part.Seq));
        Assert.Equal(20m, standard.TotalPercent);
        Assert.Equal(
            standard.Parts.Where(part => part.AmountType == "percent").Sum(part => part.Percent),
            standard.TotalPercent);
        Assert.Equal(20000, TaxRateStore.ComputeTaxMinor(standard.Parts, 100000));
        Assert.Equal(21, TaxRateStore.ComputeTaxMinor(standard.Parts, 101));

        var levy = store.Create(
            RateRequest(request =>
            {
                request.Code = "PLASTIC-LEVY";
                request.Name = "Plastic levy";
                request.LineCode = "bottled";
                request.Base = "ex_factory";
                request.EffectiveFrom = "2027-01-01";
                request.EffectiveTo = "2027-01-31";
                request.Parts = new List<TaxRatePartRequest>
                {
                    Part(
                        1,
                        "Plastic levy",
                        0m,
                        "2210",
                        baseCode: "ex_factory",
                        amountType: "fixed_per_unit",
                        fixedAmountMinor: 5,
                        fixedCurrency: "GHS"),
                };
            }),
            "Auntie Akos");
        Assert.Equal(0m, levy.TotalPercent);
        Assert.Equal(60, TaxRateStore.ComputeTaxMinor(levy.Parts, netMinor: 0, quantity: 12));

        var list = store.List("2026-12-17");
        Assert.Equal(3, list.Total);
        Assert.Equal(5, list.Parts);
        Assert.Equal(1, list.InForce);

        AssertRefused(
            () => store.Create(
                RateRequest(request =>
                {
                    request.Code = "BOTTLED-STD";
                    request.LineCode = "bottled";
                    request.EffectiveFrom = "2027-01-15";
                    request.EffectiveTo = "2027-02-15";
                }),
                "Auntie Akos"),
            422,
            "Tax rate · overlaps");

        // A replacement rate waits for the old window to close; nothing rewrites
        // the rate that was live before.
        AssertRefused(
            () => store.Create(
                RateRequest(request =>
                {
                    request.Code = "SACHET-STD";
                    request.EffectiveFrom = "2027-01-01";
                }),
                "Auntie Akos"),
            422,
            "Tax rate · overlaps");
        var closed = store.Close(
            exempt.Id,
            new TaxRateCloseRequest { EffectiveTo = "2026-12-31" });
        Assert.Equal("2026-12-31", closed.EffectiveTo);
        var replacement = store.Create(
            RateRequest(request =>
            {
                request.Code = "SACHET-STD";
                request.EffectiveFrom = "2027-01-01";
            }),
            "Auntie Akos");
        Assert.Equal("Draft", replacement.State);

        AssertRefused(() => store.Create(null, "Auntie Akos"), 400, "Tax rate · unreadable");
        AssertRefused(
            () => store.Create(RateRequest(r => r.Code = " "), "Auntie Akos"),
            422,
            "Tax rate · code required");
        AssertRefused(
            () => store.Create(RateRequest(r => r.Code = new string('C', 65)), "Auntie Akos"),
            422,
            "Tax rate · code too long");
        AssertRefused(
            () => store.Create(RateRequest(r => r.Name = " "), "Auntie Akos"),
            422,
            "Tax rate · name required");
        AssertRefused(
            () => store.Create(RateRequest(r => r.LineCode = " "), "Auntie Akos"),
            422,
            "Tax rate · product line required");
        AssertRefused(
            () => store.Create(RateRequest(r => r.LineCode = "unknown"), "Auntie Akos"),
            404,
            "Tax rate · product line not found");
        AssertRefused(
            () => store.Create(RateRequest(r => r.Base = "gross"), "Auntie Akos"),
            422,
            "Tax rate · base invalid");
        AssertRefused(
            () => store.Create(RateRequest(r => r.EffectiveFrom = "bad"), "Auntie Akos"),
            422,
            "Tax rate · effective from invalid");
        AssertRefused(
            () => store.Create(
                RateRequest(r =>
                {
                    r.EffectiveFrom = "2026-12-10";
                    r.EffectiveTo = "2026-12-01";
                }),
                "Auntie Akos"),
            422,
            "Tax rate · window invalid");
        AssertRefused(
            () => store.Create(RateRequest(r => r.Parts = null), "Auntie Akos"),
            422,
            "Tax rate · parts required");
        AssertRefused(
            () => store.Create(RateRequest(r => r.Parts = new List<TaxRatePartRequest>()), "Auntie Akos"),
            422,
            "Tax rate · parts required");
        AssertRefused(
            () => store.Create(
                RateRequest(r => r.Parts = new List<TaxRatePartRequest>
                {
                    Part(0, "VAT", 15m, "2200"),
                    Part(2, "NHIL", 2.5m, "2201"),
                    Part(3, "GETFund", 2.5m, "2202"),
                }),
                "Auntie Akos"),
            422,
            "Tax rate · part sequence invalid");
        AssertRefused(
            () => store.Create(
                RateRequest(r => r.Parts = new List<TaxRatePartRequest>
                {
                    Part(1, "VAT", 15m, "2200"),
                    Part(1, "NHIL", 2.5m, "2201"),
                    Part(3, "GETFund", 2.5m, "2202"),
                }),
                "Auntie Akos"),
            422,
            "Tax rate · part sequence duplicate");
        AssertRefused(
            () => store.Create(
                RateRequest(r => r.Parts = new List<TaxRatePartRequest>
                {
                    Part(1, " ", 15m, "2200"),
                    Part(2, "NHIL", 2.5m, "2201"),
                    Part(3, "GETFund", 2.5m, "2202"),
                }),
                "Auntie Akos"),
            422,
            "Tax rate · part name required");
        AssertRefused(
            () => store.Create(
                RateRequest(r => r.Parts = new List<TaxRatePartRequest>
                {
                    Part(1, "VAT", 101m, "2200"),
                    Part(2, "NHIL", 2.5m, "2201"),
                    Part(3, "GETFund", 2.5m, "2202"),
                }),
                "Auntie Akos"),
            422,
            "Tax rate · percent invalid");
        AssertRefused(
            () => store.Create(
                RateRequest(r => r.Parts = new List<TaxRatePartRequest>
                {
                    Part(1, "VAT", 15m, "2200", amountType: "blended"),
                    Part(2, "NHIL", 2.5m, "2201"),
                    Part(3, "GETFund", 2.5m, "2202"),
                }),
                "Auntie Akos"),
            422,
            "Tax rate · amount type invalid");
        AssertRefused(
            () => store.Create(
                RateRequest(r => r.Parts = new List<TaxRatePartRequest>
                {
                    Part(1, "VAT", 15m, "2200", direction: "sideways"),
                    Part(2, "NHIL", 2.5m, "2201"),
                    Part(3, "GETFund", 2.5m, "2202"),
                }),
                "Auntie Akos"),
            422,
            "Tax rate · direction invalid");
        AssertRefused(
            () => store.Create(
                RateRequest(r => r.Parts = new List<TaxRatePartRequest>
                {
                    Part(1, "VAT", 15m, " "),
                    Part(2, "NHIL", 2.5m, "2201"),
                    Part(3, "GETFund", 2.5m, "2202"),
                }),
                "Auntie Akos"),
            422,
            "Tax rate · posting key required");
        AssertRefused(
            () => store.Create(
                RateRequest(r => r.Parts = new List<TaxRatePartRequest>
                {
                    Part(1, "VAT", 15m, "2200", amountType: "fixed_per_unit"),
                    Part(2, "NHIL", 2.5m, "2201"),
                    Part(3, "GETFund", 2.5m, "2202"),
                }),
                "Auntie Akos"),
            422,
            "Tax rate · percent conflict");
        AssertRefused(
            () => store.Create(
                RateRequest(r => r.Parts = new List<TaxRatePartRequest>
                {
                    Part(1, "VAT", 0m, "2200", amountType: "fixed_per_unit"),
                    Part(2, "NHIL", 2.5m, "2201"),
                    Part(3, "GETFund", 2.5m, "2202"),
                }),
                "Auntie Akos"),
            422,
            "Tax rate · fixed amount required");
        AssertRefused(
            () => store.Create(
                RateRequest(r => r.Parts = new List<TaxRatePartRequest>
                {
                    Part(1, "VAT", 15m, "2200", fixedAmountMinor: 5, fixedCurrency: "GHS"),
                    Part(2, "NHIL", 2.5m, "2201"),
                    Part(3, "GETFund", 2.5m, "2202"),
                }),
                "Auntie Akos"),
            422,
            "Tax rate · fixed conflict");

        AssertRefused(() => store.Close(exempt.Id, null), 400, "Tax rate · unreadable");
        AssertRefused(() => store.Close(9999, new TaxRateCloseRequest { EffectiveTo = "2026-12-31" }),
            404, "Tax rate · not found");
        AssertRefused(
            () => store.Close(exempt.Id, new TaxRateCloseRequest { EffectiveTo = "bad" }),
            422,
            "Tax rate · effective to invalid");
        AssertRefused(
            () => store.Close(exempt.Id, new TaxRateCloseRequest { EffectiveTo = "2026-11-30" }),
            422,
            "Tax rate · window invalid");
    }

    [Fact]
    public void CreditTerms_AppendOnly_CorrectionReason_And_InForce()
    {
        using var db = new SqliteTenantDatabase();
        var store = new CreditTermsStore(db, () => FixedNow);
        Assert.Empty(store.List().Items);

        var first = store.Create(TermsRequest(), "Auntie Akos");
        Assert.Equal("Maame Serwaa Provisions", first.Customer);
        Assert.Equal(20000, first.LimitMinor);
        Assert.Equal("GHS", first.Currency);
        Assert.Equal(7, first.Days);
        Assert.Equal("Auntie Akos", first.ApprovedBy);
        Assert.Equal("Auntie Akos", first.CreatedBy);
        Assert.Equal("2026-12-15", first.EffectiveFrom);
        Assert.Null(first.Note);

        var forward = store.Create(
            TermsRequest(r =>
            {
                r.LimitMinor = 30000;
                r.EffectiveFrom = "2026-12-16";
            }),
            "Auntie Akos");
        Assert.Null(forward.Note);
        Assert.Equal(30000, forward.LimitMinor);

        AssertRefused(
            () => store.Create(
                TermsRequest(r =>
                {
                    r.LimitMinor = 25000;
                    r.EffectiveFrom = "2026-12-16";
                }),
                "Auntie Akos"),
            422,
            "Credit terms · reason required");

        var corrected = store.Create(
            TermsRequest(r =>
            {
                r.LimitMinor = 25000;
                r.EffectiveFrom = "2026-12-16";
                r.Note = "limit review";
            }),
            "Auntie Akos");
        Assert.Equal("limit review", corrected.Note);
        Assert.Equal(25000, corrected.LimitMinor);

        var history = store.List("Maame Serwaa Provisions");
        Assert.Equal(3, history.Total);
        Assert.Equal(
            new[] { corrected.Id, forward.Id, first.Id },
            history.Items.Select(item => item.Id));
        Assert.Equal(corrected.Id, store.GetInForce("Maame Serwaa Provisions", "2026-12-16")!.Id);
        Assert.Equal(first.Id, store.GetInForce("Maame Serwaa Provisions", "2026-12-15")!.Id);
        var inForce = store.List(null, "2026-12-16");
        Assert.Single(inForce.Items);
        Assert.Equal(corrected.Id, inForce.Items[0].Id);

        AssertRefused(() => store.Create(null, "Auntie Akos"), 400, "Credit terms · unreadable");
        AssertRefused(
            () => store.Create(TermsRequest(r => r.Customer = " "), "Auntie Akos"),
            422,
            "Credit terms · customer required");
        AssertRefused(
            () => store.Create(TermsRequest(r => r.LimitMinor = null), "Auntie Akos"),
            422,
            "Credit terms · limit required");
        AssertRefused(
            () => store.Create(TermsRequest(r => r.LimitMinor = -1), "Auntie Akos"),
            422,
            "Credit terms · limit invalid");
        AssertRefused(
            () => store.Create(TermsRequest(r => r.Currency = "cedis"), "Auntie Akos"),
            422,
            "Credit terms · currency invalid");
        AssertRefused(
            () => store.Create(TermsRequest(r => r.Days = null), "Auntie Akos"),
            422,
            "Credit terms · days invalid");
        AssertRefused(
            () => store.Create(TermsRequest(r => r.Days = -1), "Auntie Akos"),
            422,
            "Credit terms · days invalid");
        AssertRefused(
            () => store.Create(TermsRequest(r => r.EffectiveFrom = "bad"), "Auntie Akos"),
            422,
            "Credit terms · effective from invalid");
        AssertRefused(
            () => store.Create(TermsRequest(r => r.Note = new string('n', 501)), "Auntie Akos"),
            422,
            "Credit terms · note too long");
        AssertRefused(() => store.Create(TermsRequest(), " "), 422, "Credit terms · approver required");
    }

    [Fact]
    public void No_Hardcoded_Prices_Or_Tax_Rates()
    {
        using var db = new SqliteTenantDatabase();
        SeedProducts(db);
        var prices = new PriceListStore(db, () => FixedNow);
        var customPrice = prices.Create(
            PriceRequest(request =>
            {
                request.Scope = "Custom";
                request.PriceMinor = 987;
            }),
            "Owner");
        Assert.Equal(987, customPrice.PriceMinor);

        var rates = new TaxRateStore(db, () => FixedNow);
        var customRate = rates.Create(
            RateRequest(request =>
            {
                request.Code = "ASSOC-LEVY";
                request.Parts = new List<TaxRatePartRequest>
                {
                    Part(1, "Association levy", 12.5m, "2200"),
                    Part(2, "NHIL", 6.25m, "2201"),
                    Part(3, "GETFund", 1.25m, "2202"),
                };
            }),
            "Owner");
        Assert.Equal(20m, customRate.TotalPercent);
        Assert.Equal(1250 + 625 + 125, TaxRateStore.ComputeTaxMinor(customRate.Parts, 10000));

        var root = RepoRoot();
        var forbidden = new[]
        {
            "1200",
            "1_200",
            "15.0m",
            "2.5m",
            "17.5m",
            "20.0m",
            "VAT",
            "NHIL",
            "GETFund",
            "SACHET-EXEMPT",
            "BOTTLED-DISTILLED",
        };
        foreach (var file in Directory.GetFiles(Path.Combine(root, "src", "Chiga.Core"), "*.cs"))
        {
            var text = File.ReadAllText(file);
            foreach (var token in forbidden)
            {
                Assert.False(
                    text.Contains(token, StringComparison.Ordinal),
                    $"{Path.GetFileName(file)} contains hardcoded price or tax literal '{token}'");
            }
        }
    }

    [Fact]
    public void Pricing_Tax_Credit_Dtos_Serialize_CamelCase_With_Source_Generated_Context()
    {
        var price = new PriceListItemResponse(
            "SACHET-BAG",
            "Bag · 30 × 500 ml",
            "retail",
            "Ashaiman association",
            1200,
            "GHS",
            "2026-12-01",
            null,
            "Auntie Akos",
            "2026-11-28T08:00:00.0000000+00:00",
            "load-out · sale · credit",
            "current");
        var priceJson = JsonSerializer.Serialize(
            new PriceListResponse(new List<PriceListItemResponse> { price }, 1, 1, 0, 0),
            ConfigurationJsonContext.Default.PriceListResponse);
        Assert.Contains("\"items\":[", priceJson);
        Assert.Contains("\"unitLabel\":\"Bag", priceJson);
        Assert.Contains("\"customerTier\":\"retail\"", priceJson);
        Assert.Contains("\"priceMinor\":1200", priceJson);
        Assert.Contains("\"effectiveFrom\":\"2026-12-01\"", priceJson);
        Assert.Contains("\"effectiveTo\":null", priceJson);
        Assert.Contains("\"createdBy\":\"Auntie Akos\"", priceJson);
        Assert.Contains("\"status\":\"current\"", priceJson);
        Assert.Contains("\"current\":1", priceJson);
        var priceRoundTrip = JsonSerializer.Deserialize(
            priceJson,
            ConfigurationJsonContext.Default.PriceListResponse);
        Assert.NotNull(priceRoundTrip);
        Assert.Equal("Bag · 30 × 500 ml", priceRoundTrip.Items[0].UnitLabel);
        Assert.Equal("load-out · sale · credit", priceRoundTrip.Items[0].UsedBy);

        var rate = new TaxRateResponse(
            1,
            "BOTTLED-DISTILLED",
            "Bottled distilled",
            "bottled",
            "line_net",
            "2027-02-01",
            null,
            20m,
            new List<TaxRatePartResponse>
            {
                new(1, "VAT", 15m, "percent", "output", false, "2200", "line_net", null, null),
                new(2, "NHIL", 2.5m, "percent", "output", false, "2201", "line_net", null, null),
                new(3, "GETFund", 2.5m, "percent", "output", false, "2202", "line_net", null, null),
            },
            "Auntie Akos",
            "2026-12-01T08:00:00.0000000+00:00",
            "Draft");
        var rateJson = JsonSerializer.Serialize(
            rate,
            ConfigurationJsonContext.Default.TaxRateResponse);
        Assert.Contains("\"code\":\"BOTTLED-DISTILLED\"", rateJson);
        Assert.Contains("\"lineCode\":\"bottled\"", rateJson);
        Assert.Contains("\"totalPercent\":20", rateJson);
        Assert.Contains("\"parts\":[", rateJson);
        Assert.Contains("\"amountType\":\"percent\"", rateJson);
        Assert.Contains("\"postingKey\":\"2200\"", rateJson);
        Assert.Contains("\"state\":\"Draft\"", rateJson);

        var terms = new CreditTermsResponse(
            1,
            "Maame Serwaa Provisions",
            20000,
            "GHS",
            7,
            "Auntie Akos",
            "2026-12-15",
            "limit review",
            "Auntie Akos",
            "2026-12-15T08:00:00.0000000+00:00");
        var termsJson = JsonSerializer.Serialize(
            new CreditTermsListResponse(new List<CreditTermsResponse> { terms }, 1),
            ConfigurationJsonContext.Default.CreditTermsListResponse);
        Assert.Contains("\"customer\":\"Maame Serwaa Provisions\"", termsJson);
        Assert.Contains("\"limitMinor\":20000", termsJson);
        Assert.Contains("\"approvedBy\":\"Auntie Akos\"", termsJson);
        Assert.Contains("\"effectiveFrom\":\"2026-12-15\"", termsJson);
        Assert.Contains("\"note\":\"limit review\"", termsJson);
        Assert.Contains("\"createdBy\":\"Auntie Akos\"", termsJson);
    }

    private static string RepoRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null
               && !File.Exists(Path.Combine(directory.FullName, "Chiga.slnx")))
        {
            directory = directory.Parent;
        }
        return directory?.FullName
            ?? throw new InvalidOperationException("Repository root was not found.");
    }

    private static void AssertRefused(Action action, int status, string state)
    {
        var refused = Assert.Throws<ConfigurationRefusalException>(action);
        Assert.Equal(status, refused.Status);
        Assert.Equal(state, refused.State);
    }
}
