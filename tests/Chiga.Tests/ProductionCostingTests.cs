using System.Text.Json;
using Chiga.Core;
using Xunit;

namespace Chiga.Tests;

public class ProductionCostingTests
{
    private static readonly DateTimeOffset FixedNow = new(2026, 12, 17, 10, 0, 0, TimeSpan.Zero);

    private static void SeedShop(SqliteTenantDatabase db)
    {
        var lines = new ProductLineStore(db, () => FixedNow);
        lines.Create(new ProductLineCreateRequest
        {
            Code = "sachet",
            AtomicUnit = "bag",
            UnitsPerSellable = 30,
            UnitVolumeMl = 500,
            Returnable = false,
        });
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
        var settings = new SettingsStore(db, () => FixedNow);
        settings.Put(
            ProductionStore.FilmGramsPerBagKey,
            new SettingPutRequest { Value = "60.0", EffectiveFrom = "2026-11-01" });
        settings.Put(
            ProductionStore.FilmTolerancePercentKey,
            new SettingPutRequest { Value = "2.0", EffectiveFrom = "2026-11-01" });
    }

    private static void SeedFixtureRateCards(SqliteTenantDatabase db)
    {
        var cards = new RateCardStore(db, () => FixedNow);
        Card(cards, "FILM-KG", "kg", 7200, "2026-11-15");
        Card(cards, "ECG-KWH", "kWh", 140, "2026-10-01", "2026-12-01");
        Card(cards, "DIESEL-L", "litre", 328, "2026-11-01");
        Card(cards, "SALT-KG", "kg", 50, "2026-09-01");
        Card(cards, "BOREHOLE-KWH", "kWh", 12, "2026-10-01");
        Card(cards, "PACKER-DAY", "person_day", 4000, "2026-11-01");
        Card(cards, "TRANSPORT-LUMP", "lump_sum", 6000, "2026-01-01");
        Card(cards, "SPARES-LUMP", "lump_sum", 2000, "2026-01-01");
    }

    private static RateCardResponse Card(
        RateCardStore cards,
        string code,
        string unit,
        long rateMinor,
        string effectiveFrom,
        string? effectiveTo = null)
        => cards.Create(new RateCardCreateRequest
        {
            Code = code,
            Unit = unit,
            RateMinor = rateMinor,
            Currency = "GHS",
            EffectiveFrom = effectiveFrom,
            EffectiveTo = effectiveTo,
        }, "Auntie Akos");

    private static ProductionRunCreateRequest RunRequest(
        string runNo,
        string batch,
        int produced = 505,
        int rejected = 16,
        string businessDate = "2026-12-01",
        List<RunRejectRequest>? rejects = null)
        => new()
        {
            RunNo = runNo,
            BatchCode = batch,
            BusinessDate = businessDate,
            Machine = "M-02",
            Shift = "B",
            Operator = "Yaw Mensah",
            ProductSku = "SACHET-BAG",
            WaterSource = "borehole",
            WaterDrawnLitres = 7335m,
            BagsProduced = produced,
            BagsRejected = rejected,
            Rejects = rejects ?? (rejected > 0
                ? new List<RunRejectRequest> { new() { Code = "underfill", Bags = rejected } }
                : null),
        };

    private static MaterialIssueCreateRequest IssueRequest(
        string docNo,
        decimal filmKg,
        decimal saltKg,
        string? material = null)
    {
        var lines = new List<MaterialIssueLineRequest>
        {
            new()
            {
                Material = material ?? "Film",
                Lot = "FL-2026-119",
                Unit = "kg",
                IssuedQuantity = filmKg,
                ConsumedQuantity = filmKg,
                ReturnedQuantity = 0m,
                UnitCostMinor = 7200,
            },
        };
        if (material is null && saltKg > 0m)
        {
            lines.Add(new MaterialIssueLineRequest
            {
                Material = "Salt",
                Lot = "SALT-2026-11",
                Unit = "kg",
                IssuedQuantity = saltKg,
                ConsumedQuantity = saltKg,
                ReturnedQuantity = 0m,
                UnitCostMinor = 50,
            });
        }
        return new MaterialIssueCreateRequest
        {
            DocNo = docNo,
            FromLocation = "depot",
            ToLocation = "production:M-02",
            BusinessDate = "2026-12-01",
            IssuedBy = "Yaw Mensah",
            Lines = lines,
        };
    }

    private static RunCostLineCreateRequest RateLine(
        string kind,
        string rateCardCode,
        decimal quantity,
        string? unit = null)
        => new()
        {
            Kind = kind,
            RateCardCode = rateCardCode,
            Quantity = quantity,
            Unit = unit,
        };

    private static RunCostLineCreateRequest Allocation(
        string kind,
        long rateMinor,
        decimal quantity = 1m,
        string unit = "lump_sum",
        string? currency = "GHS")
        => new()
        {
            Kind = kind,
            Quantity = quantity,
            Unit = unit,
            RateMinor = rateMinor,
            Currency = currency,
        };

    private static void SeedFixtureRunLines(ProductionStore store, string runNo)
    {
        store.AddCostLine(
            runNo,
            RateLine("electricity", "ECG-KWH", 150m, "kWh"),
            "Yaw Mensah");
        store.AddCostLine(
            runNo,
            RateLine("diesel", "DIESEL-L", 10m, "litre"),
            "Yaw Mensah");
        store.AddCostLine(
            runNo,
            RateLine("labour", "PACKER-DAY", runNo == "R-0411" ? 4m : 5m, "person_day"),
            "Yaw Mensah");
        store.AddCostLine(
            runNo,
            RateLine("raw_water", "BOREHOLE-KWH", 250m, "kWh"),
            "Yaw Mensah");
        store.AddCostLine(
            runNo,
            RateLine("transport", "TRANSPORT-LUMP", 1m, "lump_sum"),
            "Yaw Mensah");
        store.AddCostLine(
            runNo,
            RateLine("spares", "SPARES-LUMP", 1m, "lump_sum"),
            "Yaw Mensah");
        store.AddCostLine(
            runNo,
            Allocation("periodic_fee", runNo == "R-0411" ? 1460 : 3640),
            "Yaw Mensah");
    }

    private static void ThrowsRefusal(Action action, int status, string state)
    {
        var refused = Assert.Throws<ConfigurationRefusalException>(action);
        Assert.Equal(status, refused.Status);
        Assert.Equal(state, refused.State);
    }

    [Fact]
    public void Rate_Cards_Are_Effective_Dated_With_Overlap_And_Field_Refusals()
    {
        using var db = new SqliteTenantDatabase();
        SeedShop(db);
        var cards = new RateCardStore(db, () => FixedNow);

        var film = Card(cards, "film-kg", "kg", 7200, "2026-11-15");
        Assert.Equal("FILM-KG", film.Code);
        Assert.Equal("GHS", film.Currency);
        Assert.Equal("Auntie Akos", film.CreatedBy);
        Card(cards, "ECG-KWH", "kWh", 140, "2026-10-01", "2026-11-30");
        Card(cards, "ECG-KWH", "kWh", 150, "2026-12-01");

        var all = cards.List();
        Assert.Equal(3, all.Total);
        var december = cards.List("2026-12-01");
        Assert.Equal(2, december.Total);
        var filmDec = Assert.Single(december.Items, item => item.Code == "FILM-KG");
        Assert.Equal(7200, filmDec.RateMinor);
        var ecgDec = Assert.Single(december.Items, item => item.Code == "ECG-KWH");
        Assert.Equal(150, ecgDec.RateMinor);
        Assert.Equal("2026-12-01", ecgDec.EffectiveFrom);
        Assert.Equal(140, cards.GetEffective("ECG-KWH", "2026-11-30")!.RateMinor);
        Assert.Equal(150, cards.GetEffective("ecg-kwh", "2026-12-01")!.RateMinor);
        Assert.Null(cards.GetEffective("FILM-KG", "2026-11-14"));
        Assert.Null(cards.GetEffective(" ", "2026-12-01"));

        ThrowsRefusal(
            () => cards.Create(new RateCardCreateRequest
            {
                Code = "ECG-KWH",
                Unit = "kWh",
                RateMinor = 160,
                Currency = "GHS",
                EffectiveFrom = "2026-11-15",
            }, "Auntie Akos"),
            422,
            "Rate card · overlaps");
        ThrowsRefusal(
            () => cards.List("01/12/2026"),
            422,
            "Rate card · date invalid");
        ThrowsRefusal(
            () => cards.Create(null, "Auntie Akos"),
            400,
            "Rate card · unreadable");
        ThrowsRefusal(
            () => cards.Create(new RateCardCreateRequest { Unit = "kg", RateMinor = 1, Currency = "GHS", EffectiveFrom = "2026-01-01" }, "Auntie Akos"),
            422,
            "Rate card · code required");
        ThrowsRefusal(
            () => cards.Create(new RateCardCreateRequest { Code = new string('X', 65), Unit = "kg", RateMinor = 1, Currency = "GHS", EffectiveFrom = "2026-01-01" }, "Auntie Akos"),
            422,
            "Rate card · code too long");
        ThrowsRefusal(
            () => cards.Create(new RateCardCreateRequest { Code = "NEW", RateMinor = 1, Currency = "GHS", EffectiveFrom = "2026-01-01" }, "Auntie Akos"),
            422,
            "Rate card · unit required");
        ThrowsRefusal(
            () => cards.Create(new RateCardCreateRequest { Code = "NEW", Unit = new string('U', 33), RateMinor = 1, Currency = "GHS", EffectiveFrom = "2026-01-01" }, "Auntie Akos"),
            422,
            "Rate card · unit too long");
        ThrowsRefusal(
            () => cards.Create(new RateCardCreateRequest { Code = "NEW", Unit = "kg", Currency = "GHS", EffectiveFrom = "2026-01-01" }, "Auntie Akos"),
            422,
            "Rate card · rate required");
        ThrowsRefusal(
            () => cards.Create(new RateCardCreateRequest { Code = "NEW", Unit = "kg", RateMinor = -1, Currency = "GHS", EffectiveFrom = "2026-01-01" }, "Auntie Akos"),
            422,
            "Rate card · rate invalid");
        ThrowsRefusal(
            () => cards.Create(new RateCardCreateRequest { Code = "NEW", Unit = "kg", RateMinor = 1, Currency = "US", EffectiveFrom = "2026-01-01" }, "Auntie Akos"),
            422,
            "Rate card · currency invalid");
        ThrowsRefusal(
            () => cards.Create(new RateCardCreateRequest { Code = "NEW", Unit = "kg", RateMinor = 1, Currency = "GHS", EffectiveFrom = "bad" }, "Auntie Akos"),
            422,
            "Rate card · effective from invalid");
        ThrowsRefusal(
            () => cards.Create(new RateCardCreateRequest { Code = "NEW", Unit = "kg", RateMinor = 1, Currency = "GHS", EffectiveFrom = "2026-01-01", EffectiveTo = "2025-12-31" }, "Auntie Akos"),
            422,
            "Rate card · window invalid");
        ThrowsRefusal(
            () => cards.Create(new RateCardCreateRequest { Code = "NEW", Unit = "kg", RateMinor = 1, Currency = "GHS", EffectiveFrom = "2026-01-01", EffectiveTo = "bad" }, "Auntie Akos"),
            422,
            "Rate card · effective to invalid");

        Assert.Equal(3, cards.List().Total);
    }

    [Fact]
    public void Cost_Lines_From_Issues_And_Typed_Cards_Tie_To_Fixture_Cost_Per_Good_Bag()
    {
        using var db = new SqliteTenantDatabase();
        SeedShop(db);
        SeedFixtureRateCards(db);
        var store = new ProductionStore(db, () => FixedNow);

        store.CreateRun(RunRequest("R-0411", "B-0412-A", 495, 6,
            rejects: new List<RunRejectRequest> { new() { Code = "seal_leak", Bags = 6 } }),
            "Yaw Mensah");
        store.CreateRun(RunRequest("R-0412", "B-0412-B"), "Yaw Mensah");
        store.RecordMaterialIssue("R-0411", IssueRequest("MI-1201-1", 30.5m, 30m), "Yaw Mensah");
        store.RecordMaterialIssue("R-0412", IssueRequest("MI-1201-2", 31m, 30m), "Yaw Mensah");

        var fromIssues = store.CostFromIssues("r-0411", "Yaw Mensah");
        Assert.Equal(2, fromIssues.CostLines.Count);
        Assert.Equal("film", fromIssues.CostLines[0].Kind);
        Assert.Equal("Film", fromIssues.CostLines[0].Label);
        Assert.Equal(219_600, fromIssues.CostLines[0].AmountMinor);
        Assert.Equal("MI-1201-1", fromIssues.CostLines[0].MaterialIssueDoc);
        Assert.Equal(1, fromIssues.CostLines[0].MaterialIssueSequence);
        Assert.Equal("FL-2026-119", fromIssues.CostLines[0].Lot);
        Assert.Equal("issue", fromIssues.CostLines[0].Source);
        Assert.Equal("salt", fromIssues.CostLines[1].Kind);
        Assert.Equal(1_500, fromIssues.CostLines[1].AmountMinor);
        Assert.Equal(221_100, fromIssues.TotalCostMinor);
        Assert.Equal(452, fromIssues.CostPerGoodBagMinor);

        var repeated = store.CostFromIssues("R-0411", "Yaw Mensah");
        Assert.Equal(2, repeated.CostLines.Count);
        Assert.Equal(221_100, repeated.TotalCostMinor);

        store.CostFromIssues("R-0412", "Yaw Mensah");
        SeedFixtureRunLines(store, "R-0411");
        SeedFixtureRunLines(store, "R-0412");

        var first = store.GetRun("R-0411")!;
        Assert.Equal(9, first.CostLines.Count);
        Assert.Equal(273_840, first.TotalCostMinor);
        Assert.Equal(560, first.CostPerGoodBagMinor);
        Assert.Equal(489, first.GoodBags);
        Assert.Equal(30.5m, first.FilmConsumedKg);
        Assert.Equal(61.616m, first.FilmGramsPerBag);
        var electricity = Assert.Single(first.CostLines, line => line.Kind == "electricity");
        Assert.Equal("Electricity", electricity.Label);
        Assert.Equal(150m, electricity.Quantity);
        Assert.Equal("kWh", electricity.Unit);
        Assert.Equal(140, electricity.RateMinor);
        Assert.Equal(21_000, electricity.AmountMinor);
        Assert.Equal("GHS", electricity.Currency);
        Assert.Equal("ECG-KWH", electricity.RateCardCode);
        Assert.Equal("2026-10-01", electricity.RateCardFrom);
        Assert.Equal("rate_card", electricity.Source);
        var fee = Assert.Single(first.CostLines, line => line.Kind == "periodic_fee");
        Assert.Equal("Periodic fees", fee.Label);
        Assert.Equal(1_460, fee.AmountMinor);
        Assert.Null(fee.RateCardCode);
        Assert.Equal("allocation", fee.Source);

        var second = store.GetRun("R-0412")!;
        Assert.Equal(9, second.CostLines.Count);
        Assert.Equal(283_620, second.TotalCostMinor);
        Assert.Equal(580, second.CostPerGoodBagMinor);

        var list = store.ListRuns("2026-12-01");
        Assert.Equal(557_460, list.TotalCostMinor);

        // A rate card change prices by the run's business date, not by today's clock.
        Card(new RateCardStore(db, () => FixedNow), "ECG-KWH", "kWh", 160, "2026-12-02");
        store.CreateRun(
            RunRequest("R-0413", "B-0413", 100, 0, businessDate: "2026-12-02"),
            "Yaw Mensah");
        var nextDay = store.AddCostLine(
            "R-0413",
            RateLine("electricity", "ECG-KWH", 100m, "kWh"),
            "Yaw Mensah");
        Assert.Equal(160, nextDay.RateMinor);
        Assert.Equal(16_000, nextDay.AmountMinor);
        Assert.Equal("2026-12-02", nextDay.RateCardFrom);
    }

    [Fact]
    public void Cost_Line_Refusals_And_Submitted_Run_Lock_Write_Nothing()
    {
        using var db = new SqliteTenantDatabase();
        SeedShop(db);
        SeedFixtureRateCards(db);
        var store = new ProductionStore(db, () => FixedNow);
        store.CreateRun(RunRequest("R-0412", "B-0412-B"), "Yaw Mensah");

        ThrowsRefusal(
            () => store.AddCostLine("R-NOPE", Allocation("other", 100), "Yaw Mensah"),
            404,
            "Run · not found");
        ThrowsRefusal(
            () => store.AddCostLine("R-0412", null, "Yaw Mensah"),
            400,
            "Run cost · unreadable");
        ThrowsRefusal(
            () => store.AddCostLine("R-0412", new RunCostLineCreateRequest { Quantity = 1m }, "Yaw Mensah"),
            422,
            "Run cost · kind required");
        ThrowsRefusal(
            () => store.AddCostLine("R-0412", new RunCostLineCreateRequest { Kind = "bogus", Quantity = 1m }, "Yaw Mensah"),
            422,
            "Run cost · kind invalid");
        ThrowsRefusal(
            () => store.AddCostLine("R-0412", new RunCostLineCreateRequest { Kind = "electricity" }, "Yaw Mensah"),
            422,
            "Run cost · quantity required");
        ThrowsRefusal(
            () => store.AddCostLine("R-0412", new RunCostLineCreateRequest { Kind = "electricity", Quantity = 0m }, "Yaw Mensah"),
            422,
            "Run cost · quantity invalid");
        ThrowsRefusal(
            () => store.AddCostLine("R-0412", new RunCostLineCreateRequest { Kind = "film", Quantity = 1m }, "Yaw Mensah"),
            422,
            "Run cost · issue required");
        ThrowsRefusal(
            () => store.AddCostLine("R-0412", new RunCostLineCreateRequest { Kind = "electricity", Quantity = 1m }, "Yaw Mensah"),
            422,
            "Run cost · rate card required");
        ThrowsRefusal(
            () => store.AddCostLine("R-0412", RateLine("electricity", "NOPE", 1m), "Yaw Mensah"),
            422,
            "Run cost · rate card not in force");
        ThrowsRefusal(
            () => store.AddCostLine("R-0412", RateLine("electricity", "ECG-KWH", 1m, "litre"), "Yaw Mensah"),
            422,
            "Run cost · unit mismatch");
        ThrowsRefusal(
            () => store.AddCostLine("R-0412", new RunCostLineCreateRequest { Kind = "electricity", RateCardCode = "ECG-KWH", Quantity = 1m, RateMinor = 999 }, "Yaw Mensah"),
            422,
            "Run cost · rate mismatch");
        ThrowsRefusal(
            () => store.AddCostLine("R-0412", new RunCostLineCreateRequest { Kind = "electricity", RateCardCode = "ECG-KWH", Quantity = 1m, Currency = "USD" }, "Yaw Mensah"),
            422,
            "Run cost · currency mismatch");
        ThrowsRefusal(
            () => store.AddCostLine("R-0412", new RunCostLineCreateRequest { Kind = "periodic_fee", RateCardCode = "ECG-KWH", Quantity = 1m, Unit = "lump_sum", RateMinor = 100 }, "Yaw Mensah"),
            422,
            "Run cost · rate card invalid");
        ThrowsRefusal(
            () => store.AddCostLine("R-0412", new RunCostLineCreateRequest { Kind = "periodic_fee", Quantity = 1m, Unit = " ", RateMinor = 100 }, "Yaw Mensah"),
            422,
            "Run cost · unit required");
        ThrowsRefusal(
            () => store.AddCostLine("R-0412", new RunCostLineCreateRequest { Kind = "periodic_fee", Quantity = 1m, Unit = new string('U', 33), RateMinor = 100 }, "Yaw Mensah"),
            422,
            "Run cost · unit too long");
        ThrowsRefusal(
            () => store.AddCostLine("R-0412", new RunCostLineCreateRequest { Kind = "periodic_fee", Quantity = 1m, Unit = "lump_sum" }, "Yaw Mensah"),
            422,
            "Run cost · rate required");
        ThrowsRefusal(
            () => store.AddCostLine("R-0412", Allocation("periodic_fee", -1), "Yaw Mensah"),
            422,
            "Run cost · rate invalid");
        ThrowsRefusal(
            () => store.AddCostLine("R-0412", Allocation("periodic_fee", 100, currency: "US"), "Yaw Mensah"),
            422,
            "Run cost · currency invalid");

        var clean = store.GetRun("R-0412")!;
        Assert.Empty(clean.CostLines);
        Assert.Equal(0, clean.TotalCostMinor);

        ThrowsRefusal(
            () => store.CostFromIssues("R-NOPE", "Yaw Mensah"),
            404,
            "Run · not found");

        store.CreateRun(
            RunRequest("R-0499", "B-0499", 100, 0, rejects: null),
            "Yaw Mensah");
        var mixedIssue = IssueRequest("MI-0499", 1m, 0m, "packaging");
        mixedIssue.Lines!.Insert(0, new MaterialIssueLineRequest
        {
            Material = "Film",
            Lot = "FL-2026-119",
            Unit = "kg",
            IssuedQuantity = 1m,
            ConsumedQuantity = 1m,
            ReturnedQuantity = 0m,
            UnitCostMinor = 7200,
        });
        store.RecordMaterialIssue("R-0499", mixedIssue, "Yaw Mensah");
        ThrowsRefusal(
            () => store.CostFromIssues("R-0499", "Yaw Mensah"),
            422,
            "Run cost · issue kind invalid");
        Assert.Empty(store.GetRun("R-0499")!.CostLines);

        store.CreateRun(
            RunRequest("R-0400", "B-0400", 100, 0, rejects: null),
            "Yaw Mensah");
        store.AddCostLine("R-0400", Allocation("periodic_fee", 1460), "Yaw Mensah");
        foreach (var target in new[] { "treated", "filled", "sealed", "packed", "qa_hold" })
        {
            store.AdvanceRun("R-0400", target, "Yaw Mensah");
        }
        ThrowsRefusal(
            () => store.AddCostLine("R-0400", Allocation("other", 100), "Yaw Mensah"),
            422,
            "Run · submitted");
        ThrowsRefusal(
            () => store.CostFromIssues("R-0400", "Yaw Mensah"),
            422,
            "Run · submitted");
        var closed = store.GetRun("R-0400")!;
        Assert.Single(closed.CostLines);
        Assert.Equal(1460, closed.TotalCostMinor);
        Assert.Equal("qa_hold", closed.Status);
    }

    [Fact]
    public void Reject_Reasons_Seed_Relabel_And_Runs_Snapshot_The_Label()
    {
        using var db = new SqliteTenantDatabase();
        SeedShop(db);
        var store = new ProductionStore(db, () => FixedNow);

        var seeded = store.ListRejectReasons();
        Assert.Equal(4, seeded.Total);
        Assert.Equal(4, seeded.CountAsLoss);
        Assert.Equal(
            new[] { "seal_leak", "underfill", "puncture", "other" },
            seeded.Items.Select(item => item.Code).ToArray());
        Assert.Equal(
            new[] { "Seal leak", "Underfill", "Puncture", "Other" },
            seeded.Items.Select(item => item.Label).ToArray());

        var relabeled = store.RelabelRejectReason(
            "underfill",
            new RejectReasonRelabelRequest { Label = "Short fill", CountsAsLoss = false },
            "Yaw Mensah");
        Assert.Equal("underfill", relabeled.Code);
        Assert.Equal("Short fill", relabeled.Label);
        Assert.False(relabeled.CountsAsLoss);
        Assert.Equal(3, store.ListRejectReasons().CountAsLoss);

        store.CreateRun(RunRequest("R-0412", "B-0412-B"), "Yaw Mensah");
        var before = store.GetRun("R-0412")!;
        var firstReject = Assert.Single(before.Rejects);
        Assert.Equal("underfill", firstReject.Code);
        Assert.Equal("Short fill", firstReject.Label);
        Assert.Equal(16, firstReject.Bags);

        store.RelabelRejectReason(
            "underfill",
            new RejectReasonRelabelRequest { Label = "Underfill", CountsAsLoss = true },
            "Yaw Mensah");
        var snapshot = store.GetRun("R-0412")!;
        Assert.Equal("Short fill", Assert.Single(snapshot.Rejects).Label);

        store.CreateRun(
            RunRequest("R-0414", "B-0414", 100, 2,
                rejects: new List<RunRejectRequest> { new() { Code = "underfill", Bags = 2 } }),
            "Yaw Mensah");
        Assert.Equal("Underfill", Assert.Single(store.GetRun("R-0414")!.Rejects).Label);

        store.CreateRun(
            RunRequest("R-0415", "B-0415", 100, 10,
                rejects: new List<RunRejectRequest>
                {
                    new() { Code = "underfill", Bags = 6 },
                    new() { Code = "seal_leak", Bags = 4, Note = "Roll seam" },
                }),
            "Yaw Mensah");
        var two = store.GetRun("R-0415")!.Rejects;
        Assert.Equal(2, two.Count);
        Assert.Equal(1, two[0].Sequence);
        Assert.Equal(2, two[1].Sequence);
        Assert.Equal("Roll seam", two[1].Note);

        ThrowsRefusal(
            () => store.RelabelRejectReason("bogus", new RejectReasonRelabelRequest { Label = "X" }, "Yaw Mensah"),
            404,
            "Reject reason · not found");
        ThrowsRefusal(
            () => store.RelabelRejectReason("underfill", null, "Yaw Mensah"),
            400,
            "Reject reason · unreadable");
        ThrowsRefusal(
            () => store.RelabelRejectReason("underfill", new RejectReasonRelabelRequest { Label = " " }, "Yaw Mensah"),
            422,
            "Reject reason · label required");
        ThrowsRefusal(
            () => store.RelabelRejectReason("underfill", new RejectReasonRelabelRequest { Label = new string('L', 201) }, "Yaw Mensah"),
            422,
            "Reject reason · label too long");

        ThrowsRefusal(
            () => store.CreateRun(
                RunRequest("R-9001", "B-9001", rejects: new List<RunRejectRequest>()),
                "Yaw Mensah"),
            422,
            "Run · reject reason required");
        ThrowsRefusal(
            () => store.CreateRun(
                RunRequest("R-9001", "B-9001", 100, 0,
                    rejects: new List<RunRejectRequest> { new() { Code = "underfill", Bags = 1 } }),
                "Yaw Mensah"),
            422,
            "Run · rejects disagree");
        ThrowsRefusal(
            () => store.CreateRun(
                RunRequest("R-9001", "B-9001",
                    rejects: new List<RunRejectRequest> { new() { Code = "bogus", Bags = 16 } }),
                "Yaw Mensah"),
            422,
            "Run · reject reason unknown");
        ThrowsRefusal(
            () => store.CreateRun(
                RunRequest("R-9001", "B-9001",
                    rejects: new List<RunRejectRequest> { new() { Code = "underfill", Bags = 0 } }),
                "Yaw Mensah"),
            422,
            "Run · reject bags invalid");
        ThrowsRefusal(
            () => store.CreateRun(
                RunRequest("R-9001", "B-9001",
                    rejects: new List<RunRejectRequest> { new() { Code = "underfill", Bags = null } }),
                "Yaw Mensah"),
            422,
            "Run · reject bags invalid");
        ThrowsRefusal(
            () => store.CreateRun(
                RunRequest("R-9001", "B-9001",
                    rejects: new List<RunRejectRequest>
                    {
                        new() { Code = "underfill", Bags = 16, Note = new string('N', 201) },
                    }),
                "Yaw Mensah"),
            422,
            "Run · reject note too long");
        ThrowsRefusal(
            () => store.CreateRun(
                RunRequest("R-9001", "B-9001",
                    rejects: new List<RunRejectRequest>
                    {
                        new() { Code = "underfill", Bags = 10 },
                        new() { Code = "seal_leak", Bags = 5 },
                    }),
                "Yaw Mensah"),
            422,
            "Run · rejects disagree");
        ThrowsRefusal(
            () => store.CreateRun(
                RunRequest("R-9001", "B-9001", rejects: new List<RunRejectRequest> { null! }),
                "Yaw Mensah"),
            422,
            "Run · reject line required");

        Assert.Equal(3, store.ListRuns().Total);
    }

    [Fact]
    public void Costing_And_Reject_Dtos_Serialize_CamelCase()
    {
        var card = new RateCardResponse(
            "ECG-KWH",
            "kWh",
            140,
            "GHS",
            "2026-10-01",
            null,
            "Auntie Akos",
            FixedNow.ToString("O"));
        var cardJson = JsonSerializer.Serialize(card, RateCardJsonContext.Default.RateCardResponse);
        Assert.Contains("\"code\":\"ECG-KWH\"", cardJson);
        Assert.Contains("\"rateMinor\":140", cardJson);
        Assert.Contains("\"currency\":\"GHS\"", cardJson);
        Assert.Contains("\"effectiveFrom\":\"2026-10-01\"", cardJson);

        var cardRequest = JsonSerializer.Deserialize(
            "{\"code\":\"ECG-KWH\",\"unit\":\"kWh\",\"rateMinor\":140," +
            "\"currency\":\"GHS\",\"effectiveFrom\":\"2026-10-01\"}",
            RateCardJsonContext.Default.RateCardCreateRequest);
        Assert.NotNull(cardRequest);
        Assert.Equal("ECG-KWH", cardRequest!.Code);
        Assert.Equal(140, cardRequest.RateMinor);

        var line = new RunCostLineResponse(
            1,
            "electricity",
            "Electricity",
            150m,
            "kWh",
            140,
            21_000,
            "GHS",
            "ECG-KWH",
            "2026-10-01",
            null,
            null,
            null,
            "rate_card",
            "Yaw Mensah",
            FixedNow.ToString("O"));
        var lineJson = JsonSerializer.Serialize(
            line,
            ProductionJsonContext.Default.RunCostLineResponse);
        Assert.Contains("\"kind\":\"electricity\"", lineJson);
        Assert.Contains("\"rateCardCode\":\"ECG-KWH\"", lineJson);
        Assert.Contains("\"rateCardFrom\":\"2026-10-01\"", lineJson);
        Assert.Contains("\"amountMinor\":21000", lineJson);
        Assert.Contains("\"label\":\"Electricity\"", lineJson);

        var lineRequest = JsonSerializer.Deserialize(
            "{\"kind\":\"electricity\",\"rateCardCode\":\"ECG-KWH\",\"quantity\":150," +
            "\"unit\":\"kWh\",\"rateMinor\":140,\"currency\":\"GHS\"}",
            ProductionJsonContext.Default.RunCostLineCreateRequest);
        Assert.NotNull(lineRequest);
        Assert.Equal("ECG-KWH", lineRequest!.RateCardCode);
        Assert.Equal(150m, lineRequest.Quantity);

        var reasons = new RejectReasonListResponse(
            new List<RejectReasonResponse>
            {
                new("seal_leak", "Seal leak", true),
                new("underfill", "Underfill", true),
            },
            2,
            2);
        var reasonsJson = JsonSerializer.Serialize(
            reasons,
            ProductionJsonContext.Default.RejectReasonListResponse);
        Assert.Contains("\"items\":", reasonsJson);
        Assert.Contains("\"countsAsLoss\":true", reasonsJson);
        Assert.Contains("\"total\":2", reasonsJson);

        var relabel = JsonSerializer.Deserialize(
            "{\"label\":\"Short fill\",\"countsAsLoss\":false}",
            ProductionJsonContext.Default.RejectReasonRelabelRequest);
        Assert.NotNull(relabel);
        Assert.Equal("Short fill", relabel!.Label);
        Assert.False(relabel.CountsAsLoss);

        var runRequest = JsonSerializer.Deserialize(
            "{\"runNo\":\"R-0413\",\"rejects\":[{\"code\":\"underfill\",\"bags\":16," +
            "\"note\":\"Low fill\"}]}",
            ProductionJsonContext.Default.ProductionRunCreateRequest);
        Assert.NotNull(runRequest);
        var reject = Assert.Single(runRequest!.Rejects!);
        Assert.Equal("underfill", reject.Code);
        Assert.Equal(16, reject.Bags);
        Assert.Equal("Low fill", reject.Note);
    }
}
