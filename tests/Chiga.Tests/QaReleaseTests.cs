using System.Globalization;
using System.Text.Json;
using Chiga.Core;
using Xunit;

namespace Chiga.Tests;

public class QaReleaseTests
{
    private static readonly DateTimeOffset ReleaseNow = new(2026, 12, 1, 12, 26, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset SampleTaken = new(2026, 12, 1, 12, 5, 0, TimeSpan.Zero);

    private static void SeedShop(SqliteTenantDatabase db)
    {
        var lines = new ProductLineStore(db, () => ReleaseNow);
        lines.Create(new ProductLineCreateRequest
        {
            Code = "sachet",
            AtomicUnit = "bag",
            UnitsPerSellable = 30,
            UnitVolumeMl = 500,
            Returnable = false,
        });
        var products = new ProductStore(db, () => ReleaseNow);
        products.Create(new ProductCreateRequest
        {
            LineCode = "sachet",
            Sku = "SACHET-BAG",
            Name = "Sachet water · bag",
            VolumeMl = 15000,
            ShelfLifeDays = 90,
            TaxRateCode = null,
        });
        var settings = new SettingsStore(db, () => ReleaseNow);
        settings.Put(
            ProductionStore.FilmGramsPerBagKey,
            new SettingPutRequest { Value = "60.0", EffectiveFrom = "2026-11-01" });
        settings.Put(
            ProductionStore.FilmTolerancePercentKey,
            new SettingPutRequest { Value = "2.0", EffectiveFrom = "2026-11-01" });
    }

    private static List<QcSpecTestRequest> SpecTests(string fillLimit = "500 ± 10 ml")
        => new()
        {
            Gate("fill_volume", "Fill volume", "gravimetric · 10 bags at 10/50/90 %", fillLimit),
            Gate("seal_integrity", "Seal integrity", "visual + squeeze · 30 bags", "0 defective"),
            Gate("appearance", "Appearance", "visual", "clear, colourless"),
            Gate("odour_taste", "Odour and taste", "panel of 2", "no objectionable odour or taste"),
            Gate("turbidity", "Turbidity", "meter · sample 12:05", "≤ 5 NTU"),
            Gate("ph", "pH", "meter · sample 12:05", "6.5 – 8.5"),
            Gate("tds", "Conductivity · TDS", "meter", "≤ 500 mg/L"),
            Gate("residual_chlorine", "Residual chlorine", "kit · at fill", "0.2 – 0.5 mg/L"),
            Gate("batch_coding", "Batch coding", "visual", "batch + expiry legible"),
            Gate("lot_traceability", "Lot traceable to issue", "movement ledger", "one issue, one lot"),
            Micro("total_coliform", "Total coliform", "membrane · 100 ml", "0 per 100 ml", 24),
            Micro("e_coli", "E. coli", "membrane · 100 ml", "0 per 100 ml", 24),
            Micro("heterotrophic_count", "Heterotrophic count", "pour plate · 22 °C / 72 h",
                "≤ 100 cfu/ml", 72),
        };

    private static QcSpecTestRequest Gate(string code, string name, string method, string limit)
        => new()
        {
            Code = code,
            Name = name,
            Method = method,
            Limit = limit,
            Block = "gate",
        };

    private static QcSpecTestRequest Micro(
        string code,
        string name,
        string method,
        string limit,
        int incubationHours)
        => new()
        {
            Code = code,
            Name = name,
            Method = method,
            Limit = limit,
            Block = "micro",
            IncubationHours = incubationHours,
        };

    private static string GateReading(string code)
        => code switch
        {
            "fill_volume" => "498–502 ml",
            "seal_integrity" => "0 of 30",
            "appearance" => "clear",
            "odour_taste" => "none",
            "turbidity" => "0.8 NTU",
            "ph" => "7.2",
            "tds" => "86 mg/L",
            "residual_chlorine" => "0.31 mg/L",
            "batch_coding" => "B-0412-A · 1 Mar 2027",
            "lot_traceability" => "MI-1201-1 · FL-2026-118",
            _ => "measured",
        };

    private static List<QaCheckRequest> ValidChecks()
        => SpecTests()
            .Select(test => new QaCheckRequest
            {
                Code = test.Code,
                Block = test.Block,
                Outcome = test.Block == "gate" ? "pass" : "pending",
                Result = test.Block == "gate" ? GateReading(test.Code!) : null,
            })
            .ToList();

    private static List<QaCheckRequest> HeldChecks()
        => SpecTests()
            .Select(test => new QaCheckRequest
            {
                Code = test.Code,
                Block = test.Block,
                Outcome = test.Block == "gate"
                    ? (test.Code == "turbidity" ? "fail" : "pass")
                    : "pending",
                Result = test.Block == "gate"
                    ? (test.Code == "turbidity" ? "6.2 NTU" : GateReading(test.Code!))
                    : null,
            })
            .ToList();

    private static QcSpecResponse SeedSpec(
        SqliteTenantDatabase db,
        string fillLimit = "500 ± 10 ml")
        => new QcSpecStore(db, () => ReleaseNow).Create(new QcSpecCreateRequest
        {
            ProductSku = "SACHET-BAG",
            Code = "SACHET-01",
            Name = "Sachet 500 ml QC spec",
            Tests = SpecTests(fillLimit),
        }, "Auntie Akos");

    private static ProductionRunCreateRequest RunRequest(string runNo, string batch)
        => new()
        {
            RunNo = runNo,
            BatchCode = batch,
            BusinessDate = "2026-12-01",
            Machine = "M-01",
            Shift = "A",
            Operator = "Yaw Mensah",
            ProductSku = "SACHET-BAG",
            WaterSource = "borehole",
            WaterDrawnLitres = 7335m,
            BagsProduced = 495,
            BagsRejected = 6,
            Rejects = new List<RunRejectRequest>
            {
                new() { Code = "seal_leak", Bags = 6 },
            },
        };

    private static void CreateQaHoldRun(
        ProductionStore store,
        string runNo,
        string batch,
        bool costed = true,
        string operatorName = "Yaw Mensah")
    {
        var request = RunRequest(runNo, batch);
        request.Operator = operatorName;
        store.CreateRun(request, "Yaw Mensah");
        if (costed)
        {
            store.RecordMaterialIssue(
                runNo,
                new MaterialIssueCreateRequest
                {
                    DocNo = $"MI-{runNo}",
                    FromLocation = "depot",
                    ToLocation = "production:M-01",
                    BusinessDate = "2026-12-01",
                    IssuedBy = "Yaw Mensah",
                    Lines = new List<MaterialIssueLineRequest>
                    {
                        new()
                        {
                            Material = "Film",
                            Lot = "FL-2026-118",
                            Unit = "kg",
                            IssuedQuantity = 30.5m,
                            ConsumedQuantity = 30.5m,
                            ReturnedQuantity = 0m,
                            UnitCostMinor = 7200,
                        },
                        new()
                        {
                            Material = "Salt",
                            Lot = "SALT-2026-11",
                            Unit = "kg",
                            IssuedQuantity = 30m,
                            ConsumedQuantity = 30m,
                            ReturnedQuantity = 0m,
                            UnitCostMinor = 50,
                        },
                    },
                },
                "Yaw Mensah");
            store.AddCostLine(
                runNo,
                new RunCostLineCreateRequest
                {
                    Kind = "other",
                    Quantity = 1m,
                    Unit = "lump_sum",
                    RateMinor = 52_740,
                    Currency = "GHS",
                },
                "Yaw Mensah");
        }
        foreach (var stage in new[] { "treated", "filled", "sealed", "packed", "qa_hold" })
        {
            store.AdvanceRun(runNo, stage, "Yaw Mensah");
        }
    }

    private static QaDecisionRequest ReleaseRequest(Action<QaDecisionRequest>? mutate = null)
    {
        var request = new QaDecisionRequest
        {
            SampleRef = "LAB-2026-1201-01",
            SampleTakenAt = "2026-12-01T12:05:00Z",
            QcSpecCode = "SACHET-01",
            Checks = ValidChecks(),
        };
        mutate?.Invoke(request);
        return request;
    }

    private static QaDecisionRequest HoldRequest(string reasonCode = "turbidity")
        => new()
        {
            SampleRef = "LAB-2026-1201-01",
            SampleTakenAt = "2026-12-01T12:05:00Z",
            QcSpecCode = "SACHET-01",
            ReasonCode = reasonCode,
            Checks = HeldChecks(),
        };

    private static void ThrowsRefusal(Action action, int status, string state)
    {
        var refused = Assert.Throws<ConfigurationRefusalException>(action);
        Assert.Equal(status, refused.Status);
        Assert.Equal(state, refused.State);
    }

    [Fact]
    public void Qc_Spec_Defines_Gates_And_Culture_Tests_And_Corrects_As_Whole_Set()
    {
        using var db = new SqliteTenantDatabase();
        SeedShop(db);
        var specs = new QcSpecStore(db, () => ReleaseNow);

        var created = SeedSpec(db);
        Assert.True(created.Id > 0);
        Assert.Equal("SACHET-BAG", created.ProductSku);
        Assert.Equal("Sachet water · bag", created.ProductName);
        Assert.Equal("SACHET-01", created.Code);
        Assert.Equal("Sachet 500 ml QC spec", created.Name);
        Assert.Equal(13, created.Tests.Count);
        Assert.Equal("gate", created.Tests[0].Block);
        Assert.Null(created.Tests[0].IncubationHours);
        Assert.Equal("micro", created.Tests[10].Block);
        Assert.Equal(24, created.Tests[10].IncubationHours);
        Assert.Equal(72, created.Tests[12].IncubationHours);
        Assert.Equal("Auntie Akos", created.CreatedBy);
        Assert.Null(created.CorrectionNote);
        Assert.Null(created.CorrectedAt);

        var list = specs.List();
        Assert.Equal(1, list.Total);
        Assert.Equal("SACHET-01", specs.List("sachet-bag").Items[0].Code);
        Assert.Equal("SACHET-01", specs.Get(created.Id)!.Code);
        Assert.Null(specs.Get(999));

        ThrowsRefusal(
            () => specs.Create(null, "Auntie Akos"),
            400,
            "QC spec · unreadable");
        ThrowsRefusal(
            () => specs.Create(new QcSpecCreateRequest { Code = "X", Name = "X", Tests = SpecTests() }, "Auntie Akos"),
            422,
            "QC spec · product required");
        ThrowsRefusal(
            () => specs.Create(new QcSpecCreateRequest { ProductSku = "NOPE", Code = "X", Name = "X", Tests = SpecTests() }, "Auntie Akos"),
            404,
            "QC spec · product not found");
        ThrowsRefusal(
            () => specs.Create(new QcSpecCreateRequest { ProductSku = "SACHET-BAG", Name = "X", Tests = SpecTests() }, "Auntie Akos"),
            422,
            "QC spec · code required");
        ThrowsRefusal(
            () => specs.Create(new QcSpecCreateRequest { ProductSku = "SACHET-BAG", Code = new string('C', 65), Name = "X", Tests = SpecTests() }, "Auntie Akos"),
            422,
            "QC spec · code too long");
        ThrowsRefusal(
            () => specs.Create(new QcSpecCreateRequest { ProductSku = "SACHET-BAG", Code = "X", Tests = SpecTests() }, "Auntie Akos"),
            422,
            "QC spec · name required");
        ThrowsRefusal(
            () => specs.Create(new QcSpecCreateRequest { ProductSku = "SACHET-BAG", Code = "X", Name = new string('N', 201), Tests = SpecTests() }, "Auntie Akos"),
            422,
            "QC spec · name too long");
        ThrowsRefusal(
            () => specs.Create(new QcSpecCreateRequest { ProductSku = "SACHET-BAG", Code = "X", Name = "X" }, "Auntie Akos"),
            422,
            "QC spec · tests required");
        ThrowsRefusal(
            () => specs.Create(new QcSpecCreateRequest
            {
                ProductSku = "SACHET-BAG",
                Code = "X",
                Name = "X",
                Tests = new List<QcSpecTestRequest> { null! },
            }, "Auntie Akos"),
            422,
            "QC spec · test required");
        ThrowsRefusal(
            () => specs.Create(new QcSpecCreateRequest
            {
                ProductSku = "SACHET-BAG",
                Code = "X",
                Name = "X",
                Tests = new List<QcSpecTestRequest> { Gate(" ", "Fill", "method", "limit") },
            }, "Auntie Akos"),
            422,
            "QC spec · test code required");
        ThrowsRefusal(
            () => specs.Create(new QcSpecCreateRequest
            {
                ProductSku = "SACHET-BAG",
                Code = "X",
                Name = "X",
                Tests = new List<QcSpecTestRequest> { Gate(new string('C', 65), "Fill", "method", "limit") },
            }, "Auntie Akos"),
            422,
            "QC spec · test code too long");
        ThrowsRefusal(
            () => specs.Create(new QcSpecCreateRequest
            {
                ProductSku = "SACHET-BAG",
                Code = "X",
                Name = "X",
                Tests = new List<QcSpecTestRequest> { Gate("fill", " ", "method", "limit") },
            }, "Auntie Akos"),
            422,
            "QC spec · test name required");
        ThrowsRefusal(
            () => specs.Create(new QcSpecCreateRequest
            {
                ProductSku = "SACHET-BAG",
                Code = "X",
                Name = "X",
                Tests = new List<QcSpecTestRequest>
                {
                    Gate("fill", new string('N', 201), "method", "limit"),
                },
            }, "Auntie Akos"),
            422,
            "QC spec · test name too long");
        ThrowsRefusal(
            () => specs.Create(new QcSpecCreateRequest
            {
                ProductSku = "SACHET-BAG",
                Code = "X",
                Name = "X",
                Tests = new List<QcSpecTestRequest> { Gate("fill", "Fill", " ", "limit") },
            }, "Auntie Akos"),
            422,
            "QC spec · test method required");
        ThrowsRefusal(
            () => specs.Create(new QcSpecCreateRequest
            {
                ProductSku = "SACHET-BAG",
                Code = "X",
                Name = "X",
                Tests = new List<QcSpecTestRequest>
                {
                    Gate("fill", "Fill", new string('M', 201), "limit"),
                },
            }, "Auntie Akos"),
            422,
            "QC spec · test method too long");
        ThrowsRefusal(
            () => specs.Create(new QcSpecCreateRequest
            {
                ProductSku = "SACHET-BAG",
                Code = "X",
                Name = "X",
                Tests = new List<QcSpecTestRequest> { Gate("fill", "Fill", "method", " ") },
            }, "Auntie Akos"),
            422,
            "QC spec · test limit required");
        ThrowsRefusal(
            () => specs.Create(new QcSpecCreateRequest
            {
                ProductSku = "SACHET-BAG",
                Code = "X",
                Name = "X",
                Tests = new List<QcSpecTestRequest>
                {
                    Gate("fill", "Fill", "method", new string('L', 201)),
                },
            }, "Auntie Akos"),
            422,
            "QC spec · test limit too long");
        ThrowsRefusal(
            () => specs.Create(new QcSpecCreateRequest
            {
                ProductSku = "SACHET-BAG",
                Code = "X",
                Name = "X",
                Tests = new List<QcSpecTestRequest>
                {
                    new() { Code = "fill", Name = "Fill", Method = "method", Limit = "limit", Block = "lab" },
                },
            }, "Auntie Akos"),
            422,
            "QC spec · test block invalid");
        ThrowsRefusal(
            () => specs.Create(new QcSpecCreateRequest
            {
                ProductSku = "SACHET-BAG",
                Code = "X",
                Name = "X",
                Tests = new List<QcSpecTestRequest>
                {
                    Gate("fill", "Fill", "method", "limit"),
                    Gate("fill", "Fill again", "method", "limit"),
                },
            }, "Auntie Akos"),
            422,
            "QC spec · test duplicate");
        ThrowsRefusal(
            () => specs.Create(new QcSpecCreateRequest
            {
                ProductSku = "SACHET-BAG",
                Code = "X",
                Name = "X",
                Tests = new List<QcSpecTestRequest>
                {
                    Gate("fill", "Fill", "method", "limit"),
                    new() { Code = "total_coliform", Name = "Total coliform", Method = "membrane", Limit = "0", Block = "micro" },
                },
            }, "Auntie Akos"),
            422,
            "QC spec · test incubation required");
        ThrowsRefusal(
            () => specs.Create(new QcSpecCreateRequest
            {
                ProductSku = "SACHET-BAG",
                Code = "X",
                Name = "X",
                Tests = new List<QcSpecTestRequest>
                {
                    new()
                    {
                        Code = "fill", Name = "Fill", Method = "method", Limit = "limit", Block = "gate",
                        IncubationHours = 24,
                    },
                },
            }, "Auntie Akos"),
            422,
            "QC spec · test incubation not allowed");
        ThrowsRefusal(
            () => specs.Create(new QcSpecCreateRequest
            {
                ProductSku = "SACHET-BAG",
                Code = "X",
                Name = "X",
                Tests = new List<QcSpecTestRequest>
                {
                    Micro("total_coliform", "Total coliform", "membrane", "0", 24),
                },
            }, "Auntie Akos"),
            422,
            "QC spec · gate required");
        ThrowsRefusal(
            () => specs.Create(new QcSpecCreateRequest
            {
                ProductSku = "SACHET-BAG",
                Code = "SACHET-02",
                Name = "Second plan",
                Tests = SpecTests(),
            }, "Auntie Akos"),
            409,
            "QC spec · exists");

        var corrected = specs.Correct(
            created.Id,
            new QcSpecCorrectionRequest
            {
                Tests = SpecTests("500 ± 5 ml"),
                Note = "Tightened the fill limit after the review",
            },
            "Auntie Akos");
        Assert.Equal("500 ± 5 ml", corrected.Tests[0].Limit);
        Assert.Equal("Tightened the fill limit after the review", corrected.CorrectionNote);
        Assert.Equal(ReleaseNow.ToString("O"), corrected.CorrectedAt);

        ThrowsRefusal(
            () => specs.Correct(created.Id, null, "Auntie Akos"),
            400,
            "QC spec · unreadable");
        ThrowsRefusal(
            () => specs.Correct(999, new QcSpecCorrectionRequest { Tests = SpecTests(), Note = "x" }, "Auntie Akos"),
            404,
            "QC spec · not found");
        ThrowsRefusal(
            () => specs.Correct(created.Id, new QcSpecCorrectionRequest { Tests = SpecTests(), Note = " " }, "Auntie Akos"),
            422,
            "QC spec · correction note required");
        ThrowsRefusal(
            () => specs.Correct(created.Id, new QcSpecCorrectionRequest { Tests = SpecTests(), Note = new string('N', 501) }, "Auntie Akos"),
            422,
            "QC spec · correction note too long");
        ThrowsRefusal(
            () => specs.Correct(created.Id, new QcSpecCorrectionRequest { Tests = new List<QcSpecTestRequest>(), Note = "x" }, "Auntie Akos"),
            422,
            "QC spec · tests required");

        var afterRefusals = specs.Get(created.Id)!;
        Assert.Equal("500 ± 5 ml", afterRefusals.Tests[0].Limit);
        Assert.Equal(13, afterRefusals.Tests.Count);
        Assert.Equal(1, specs.List().Total);
    }

    [Fact]
    public void Release_Records_Checklist_Culture_Due_At_And_Stamps_Expiry_With_Snapshot()
    {
        using var db = new SqliteTenantDatabase();
        SeedShop(db);
        SeedSpec(db);
        var store = new ProductionStore(db, () => ReleaseNow);
        CreateQaHoldRun(store, "R-0411", "B-0412-A");

        var pending = store.GetRun("R-0411")!;
        Assert.Equal("qa_hold", pending.Status);
        Assert.Null(pending.QaDecision);
        Assert.Equal(273_840, pending.TotalCostMinor);
        Assert.Equal(560, pending.CostPerGoodBagMinor);

        var decision = store.ReleaseRun("R-0411", ReleaseRequest(), "Auntie Akos");
        Assert.True(decision.Id > 0);
        Assert.Equal("R-0411", decision.RunNo);
        Assert.Equal("released", decision.Result);
        Assert.Equal("released", decision.Status);
        Assert.Equal("LAB-2026-1201-01", decision.SampleRef);
        Assert.Equal(SampleTaken, DateTimeOffset.Parse(decision.SampleTakenAt, CultureInfo.InvariantCulture));
        Assert.Equal("SACHET-01", decision.QcSpecCode);
        Assert.Equal("Sachet 500 ml QC spec", decision.QcSpecName);
        Assert.Null(decision.ReasonCode);
        Assert.Null(decision.ReasonLabel);
        Assert.Null(decision.Note);
        Assert.Equal("2027-03-01", decision.ExpiryDate);
        Assert.True(decision.MicroPending);
        Assert.Equal(13, decision.Checks.Count);
        var fill = Assert.Single(decision.Checks, check => check.Code == "fill_volume");
        Assert.Equal(1, fill.Sequence);
        Assert.Equal("Fill volume", fill.Name);
        Assert.Equal("gravimetric · 10 bags at 10/50/90 %", fill.Method);
        Assert.Equal("500 ± 10 ml", fill.Limit);
        Assert.Equal("gate", fill.Block);
        Assert.Equal("pass", fill.Outcome);
        Assert.Equal("498–502 ml", fill.Result);
        Assert.Null(fill.DueAt);
        var coliform = Assert.Single(decision.Checks, check => check.Code == "total_coliform");
        Assert.Equal("pending", coliform.Outcome);
        Assert.Null(coliform.Result);
        Assert.Equal(
            SampleTaken.AddHours(24),
            DateTimeOffset.Parse(coliform.DueAt!, CultureInfo.InvariantCulture));
        Assert.Equal(
            SampleTaken.AddHours(24),
            DateTimeOffset.Parse(decision.MicroDueAt!, CultureInfo.InvariantCulture));
        Assert.Equal("Auntie Akos", decision.DecidedBy);
        Assert.Equal(ReleaseNow, DateTimeOffset.Parse(decision.DecidedAt, CultureInfo.InvariantCulture));

        var released = store.GetRun("R-0411")!;
        Assert.Equal("released", released.Status);
        Assert.Equal("2027-03-01", released.ExpiryDate);
        Assert.NotNull(released.QaDecision);
        Assert.Equal(decision.Id, released.QaDecision!.Id);
        Assert.Equal(7, released.Transitions.Count);
        Assert.Equal("released", released.Transitions[^1].ToStatus);
        Assert.Equal("qa_hold", released.Transitions[^1].FromStatus);
        Assert.Equal("Auntie Akos", released.Transitions[^1].MovedBy);

        var specs = new QcSpecStore(db, () => ReleaseNow);
        var spec = specs.FindByProduct("SACHET-BAG")!;
        var corrected = specs.Correct(
            spec.Id,
            new QcSpecCorrectionRequest
            {
                Tests = SpecTests("500 ± 5 ml"),
                Note = "Tightened the fill limit after the review",
            },
            "Auntie Akos");
        Assert.Equal("500 ± 5 ml", corrected.Tests[0].Limit);
        var snapshot = store.GetLatestQaDecision("R-0411")!;
        Assert.Equal("500 ± 10 ml", Assert.Single(snapshot.Checks, c => c.Code == "fill_volume").Limit);
        Assert.Equal("500 ± 10 ml", Assert.Single(store.GetRun("R-0411")!.QaDecision!.Checks,
            c => c.Code == "fill_volume").Limit);

        ThrowsRefusal(
            () => store.ReleaseRun("R-0411", ReleaseRequest(), "Auntie Akos"),
            422,
            "QA release · status invalid");
    }

    [Fact]
    public void Release_Refusals_For_Gates_Culture_Cost_Sample_Spec_Self_And_Status()
    {
        using var db = new SqliteTenantDatabase();
        SeedShop(db);
        SeedSpec(db);
        var store = new ProductionStore(db, () => ReleaseNow);
        CreateQaHoldRun(store, "R-0411", "B-0412-A");

        ThrowsRefusal(
            () => store.ReleaseRun("R-NOPE", ReleaseRequest(), "Auntie Akos"),
            404,
            "Run · not found");
        ThrowsRefusal(
            () => store.ReleaseRun("R-0411", null, "Auntie Akos"),
            400,
            "QA release · unreadable");
        ThrowsRefusal(
            () => store.ReleaseRun("R-0411", ReleaseRequest(r => r.SampleRef = " "), "Auntie Akos"),
            422,
            "QA decision · sample required");
        ThrowsRefusal(
            () => store.ReleaseRun("R-0411", ReleaseRequest(r => r.SampleRef = new string('S', 65)), "Auntie Akos"),
            422,
            "QA decision · sample too long");
        ThrowsRefusal(
            () => store.ReleaseRun("R-0411", ReleaseRequest(r => r.SampleTakenAt = " "), "Auntie Akos"),
            422,
            "QA decision · sample taken required");
        ThrowsRefusal(
            () => store.ReleaseRun("R-0411", ReleaseRequest(r => r.SampleTakenAt = "not-a-time"), "Auntie Akos"),
            422,
            "QA decision · sample taken invalid");
        ThrowsRefusal(
            () => store.ReleaseRun("R-0411", ReleaseRequest(r => r.SampleTakenAt = "2030-01-01T09:00:00Z"), "Auntie Akos"),
            422,
            "QA decision · sample taken in future");
        ThrowsRefusal(
            () => store.ReleaseRun("R-0411", ReleaseRequest(r => r.QcSpecCode = " "), "Auntie Akos"),
            422,
            "QA decision · spec required");
        ThrowsRefusal(
            () => store.ReleaseRun("R-0411", ReleaseRequest(r => r.QcSpecCode = new string('Q', 33)), "Auntie Akos"),
            422,
            "QA decision · spec too long");
        ThrowsRefusal(
            () => store.ReleaseRun("R-0411", ReleaseRequest(r => r.QcSpecCode = "BOTTLED-01"), "Auntie Akos"),
            422,
            "QA decision · spec mismatch");
        ThrowsRefusal(
            () => store.ReleaseRun("R-0411", ReleaseRequest(r => r.Note = new string('N', 501)), "Auntie Akos"),
            422,
            "QA decision · note too long");
        ThrowsRefusal(
            () => store.ReleaseRun("R-0411", ReleaseRequest(), " "),
            422,
            "QA decision · actor required");
        ThrowsRefusal(
            () => store.ReleaseRun("R-0411", ReleaseRequest(), new string('A', 257)),
            422,
            "QA decision · actor too long");
        ThrowsRefusal(
            () => store.ReleaseRun("R-0411", ReleaseRequest(), "Yaw Mensah"),
            422,
            "QA release · self released");

        ThrowsRefusal(
            () => store.ReleaseRun("R-0411", ReleaseRequest(r => r.Checks!.Add(new QaCheckRequest
            {
                Code = "mouthfeel",
                Block = "gate",
                Outcome = "pass",
                Result = "smooth",
            })), "Auntie Akos"),
            422,
            "QA decision · check unknown");
        ThrowsRefusal(
            () => store.ReleaseRun("R-0411", ReleaseRequest(r =>
            {
                var turbidity = r.Checks!.Single(c => c.Code == "turbidity");
                turbidity.Block = "micro";
            }), "Auntie Akos"),
            422,
            "QA decision · check block mismatch");
        ThrowsRefusal(
            () => store.ReleaseRun("R-0411", ReleaseRequest(r =>
                r.Checks!.Add(new QaCheckRequest { Code = "fill_volume", Block = "gate", Outcome = "pass", Result = "x" })),
            "Auntie Akos"),
            422,
            "QA decision · check duplicate");
        ThrowsRefusal(
            () => store.ReleaseRun("R-0411", ReleaseRequest(r =>
            {
                var fill = r.Checks!.Single(c => c.Code == "fill_volume");
                fill.Outcome = "maybe";
            }), "Auntie Akos"),
            422,
            "QA decision · check invalid");
        ThrowsRefusal(
            () => store.ReleaseRun("R-0411", ReleaseRequest(r =>
            {
                var fill = r.Checks!.Single(c => c.Code == "fill_volume");
                fill.Code = " ";
            }), "Auntie Akos"),
            422,
            "QA decision · check code required");
        ThrowsRefusal(
            () => store.ReleaseRun("R-0411", ReleaseRequest(r =>
                r.Checks!.RemoveAll(c => c.Code == "seal_integrity")), "Auntie Akos"),
            422,
            "QA decision · gate missing");
        ThrowsRefusal(
            () => store.ReleaseRun("R-0411", ReleaseRequest(r =>
            {
                var turbidity = r.Checks!.Single(c => c.Code == "turbidity");
                turbidity.Outcome = "fail";
            }), "Auntie Akos"),
            422,
            "QA decision · gate failed");
        ThrowsRefusal(
            () => store.ReleaseRun("R-0411", ReleaseRequest(r =>
            {
                var fill = r.Checks!.Single(c => c.Code == "fill_volume");
                fill.Result = " ";
            }), "Auntie Akos"),
            422,
            "QA decision · check result required");
        ThrowsRefusal(
            () => store.ReleaseRun("R-0411", ReleaseRequest(r =>
                r.Checks!.RemoveAll(c => c.Code == "e_coli")), "Auntie Akos"),
            422,
            "QA decision · micro missing");
        ThrowsRefusal(
            () => store.ReleaseRun("R-0411", ReleaseRequest(r =>
            {
                var micro = r.Checks!.Single(c => c.Code == "total_coliform");
                micro.Outcome = "fail";
            }), "Auntie Akos"),
            422,
            "QA decision · micro failed");

        var stillHold = store.GetRun("R-0411")!;
        Assert.Equal("qa_hold", stillHold.Status);
        Assert.Null(stillHold.QaDecision);
        Assert.Equal(6, stillHold.Transitions.Count);

        using var noCostDb = new SqliteTenantDatabase();
        SeedShop(noCostDb);
        SeedSpec(noCostDb);
        var noCostStore = new ProductionStore(noCostDb, () => ReleaseNow);
        CreateQaHoldRun(noCostStore, "R-0900", "B-0900", costed: false);
        ThrowsRefusal(
            () => noCostStore.ReleaseRun("R-0900", ReleaseRequest(), "Auntie Akos"),
            422,
            "QA release · cost required");

        CreateQaHoldRun(store, "R-0901", "B-0901");
        db.Exec("UPDATE production_runs SET shelf_life_days = 0 WHERE run_no = 'R-0901'");
        ThrowsRefusal(
            () => store.ReleaseRun("R-0901", ReleaseRequest(), "Auntie Akos"),
            422,
            "QA release · expiry invalid");

        using var noSpecDb = new SqliteTenantDatabase();
        SeedShop(noSpecDb);
        var noSpecStore = new ProductionStore(noSpecDb, () => ReleaseNow);
        CreateQaHoldRun(noSpecStore, "R-0902", "B-0902");
        ThrowsRefusal(
            () => noSpecStore.ReleaseRun("R-0902", ReleaseRequest(), "Auntie Akos"),
            422,
            "QA decision · spec missing");

        var planned = store.CreateRun(RunRequest("R-0903", "B-0903"), "Yaw Mensah");
        Assert.Equal("planned", planned.Status);
        ThrowsRefusal(
            () => store.ReleaseRun("R-0903", ReleaseRequest(), "Auntie Akos"),
            422,
            "QA release · status invalid");

        var final = store.ReleaseRun("R-0411", ReleaseRequest(), "Auntie Akos");
        Assert.Equal("released", final.Result);
    }

    [Fact]
    public void Hold_Reject_Record_Reasons_And_Release_From_Held_Is_Allowed()
    {
        using var db = new SqliteTenantDatabase();
        SeedShop(db);
        SeedSpec(db);
        var store = new ProductionStore(db, () => ReleaseNow);
        CreateQaHoldRun(store, "R-0411", "B-0412-A");

        var reasons = store.ListQaReasons();
        Assert.Equal(5, reasons.Total);
        Assert.Equal(
            new[] { "seal_leak", "underfill", "turbidity", "coliform", "weight" },
            reasons.Items.Select(item => item.Code).ToArray());
        Assert.Equal(
            new[] { "Seal leak", "Underfill", "Turbidity", "Coliform", "Weight below spec" },
            reasons.Items.Select(item => item.Label).ToArray());
        store.RelabelRejectReason(
            "underfill",
            new RejectReasonRelabelRequest { Label = "Short fill", CountsAsLoss = true },
            "Yaw Mensah");
        Assert.Equal("Short fill", store.ListQaReasons().Items.Single(item => item.Code == "underfill").Label);

        var held = store.HoldRun("R-0411", HoldRequest(), "Auntie Akos");
        Assert.Equal("held", held.Result);
        Assert.Equal("held", held.Status);
        Assert.Equal("turbidity", held.ReasonCode);
        Assert.Equal("Turbidity", held.ReasonLabel);
        Assert.Equal("2027-03-01", held.ExpiryDate);
        Assert.Equal(13, held.Checks.Count);
        var turbidity = Assert.Single(held.Checks, check => check.Code == "turbidity");
        Assert.Equal("fail", turbidity.Outcome);
        Assert.Equal("6.2 NTU", turbidity.Result);
        Assert.True(held.MicroPending);
        Assert.NotNull(held.MicroDueAt);

        var heldRun = store.GetRun("R-0411")!;
        Assert.Equal("held", heldRun.Status);
        Assert.Equal(held.Id, heldRun.QaDecision!.Id);
        Assert.Equal(7, heldRun.Transitions.Count);
        Assert.Equal("held", heldRun.Transitions[^1].ToStatus);

        CreateQaHoldRun(store, "R-0412", "B-0412-B");
        ThrowsRefusal(
            () => store.HoldRun("R-0412", null, "Auntie Akos"),
            400,
            "QA hold · unreadable");
        ThrowsRefusal(
            () => store.HoldRun("R-0412", HoldRequest(" "), "Auntie Akos"),
            422,
            "QA hold · reason required");
        ThrowsRefusal(
            () => store.HoldRun("R-0412", HoldRequest("not_a_reason"), "Auntie Akos"),
            422,
            "QA hold · reason invalid");
        ThrowsRefusal(
            () => store.HoldRun("R-0412", HoldRequestWith(r => r.Note = new string('N', 501)), "Auntie Akos"),
            422,
            "QA decision · note too long");
        ThrowsRefusal(
            () => store.HoldRun("R-0412", HoldRequestWith(r => r.SampleTakenAt = "2030-01-01T09:00:00Z"), "Auntie Akos"),
            422,
            "QA decision · sample taken in future");
        ThrowsRefusal(
            () => store.HoldRun("R-0412", HoldRequestWith(r => r.QcSpecCode = "OTHER"), "Auntie Akos"),
            422,
            "QA decision · spec mismatch");
        ThrowsRefusal(
            () => store.HoldRun("R-0411", HoldRequest(), "Auntie Akos"),
            422,
            "QA hold · status invalid");

        var released = store.ReleaseRun("R-0411", ReleaseRequest(), "Auntie Akos");
        Assert.Equal("released", released.Result);
        Assert.Equal("2027-03-01", released.ExpiryDate);
        var latest = store.GetLatestQaDecision("R-0411")!;
        Assert.Equal(released.Id, latest.Id);

        var heldAgain = store.HoldRun("R-0411", HoldRequest("coliform"), "Auntie Akos");
        Assert.Equal("held", heldAgain.Result);
        Assert.Equal("Coliform", heldAgain.ReasonLabel);
        Assert.Equal("2027-03-01", heldAgain.ExpiryDate);

        var rejected = store.RejectRun(
            "R-0411",
            HoldRequestWith(r =>
            {
                r.ReasonCode = "weight";
                r.Note = "Weight below spec after re-test";
            }),
            "Auntie Akos");
        Assert.Equal("rejected", rejected.Result);
        Assert.Equal("rejected", rejected.Status);
        Assert.Equal("weight", rejected.ReasonCode);
        Assert.Equal("Weight below spec", rejected.ReasonLabel);
        Assert.Equal("Weight below spec after re-test", rejected.Note);
        Assert.Equal("2027-03-01", rejected.ExpiryDate);

        var rejectedRun = store.GetRun("R-0411")!;
        Assert.Equal("rejected", rejectedRun.Status);
        Assert.Equal(rejected.Id, rejectedRun.QaDecision!.Id);
        Assert.Equal(10, rejectedRun.Transitions.Count);
        Assert.Equal(
            new[] { "held", "released", "held", "rejected" },
            rejectedRun.Transitions.Skip(6).Select(t => t.ToStatus).ToArray());
        ThrowsRefusal(
            () => store.ReleaseRun("R-0411", ReleaseRequest(), "Auntie Akos"),
            422,
            "QA release · status invalid");
        ThrowsRefusal(
            () => store.HoldRun("R-0411", HoldRequest(), "Auntie Akos"),
            422,
            "QA hold · status invalid");
        ThrowsRefusal(
            () => store.RejectRun("R-0411", HoldRequest("weight"), "Auntie Akos"),
            422,
            "QA reject · status invalid");

        ThrowsRefusal(
            () => store.RejectRun("R-0412", null, "Auntie Akos"),
            400,
            "QA reject · unreadable");
        ThrowsRefusal(
            () => store.RejectRun("R-0412", HoldRequest(" "), "Auntie Akos"),
            422,
            "QA reject · reason required");
        ThrowsRefusal(
            () => store.RejectRun("R-0412", HoldRequest("nope"), "Auntie Akos"),
            422,
            "QA reject · reason invalid");
        var rejectedTwo = store.RejectRun("R-0412", HoldRequestWith(r => r.ReasonCode = "weight"), "Auntie Akos");
        Assert.Equal("rejected", rejectedTwo.Result);
        Assert.Equal("Weight below spec", rejectedTwo.ReasonLabel);

        var releasedList = store.ListRuns(status: "released");
        Assert.Equal(0, releasedList.Total);
        var rejectedList = store.ListRuns(status: "rejected");
        Assert.Equal(2, rejectedList.Total);
        ThrowsRefusal(
            () => store.ListRuns(status: "bogus"),
            422,
            "Run · stage invalid");
        ThrowsRefusal(
            () => store.GetLatestQaDecision("R-NOPE"),
            404,
            "Run · not found");
        store.CreateRun(RunRequest("R-0903", "B-0903"), "Yaw Mensah");
        Assert.Null(store.GetLatestQaDecision("R-0903"));
    }

    private static QaDecisionRequest HoldRequestWith(Action<QaDecisionRequest> mutate)
    {
        var request = HoldRequest();
        mutate(request);
        return request;
    }

    [Fact]
    public void Qa_Dtos_Serialize_CamelCase_With_Source_Generated_Context()
    {
        var spec = new QcSpecResponse(
            1,
            "SACHET-BAG",
            "Sachet water · bag",
            "SACHET-01",
            "Sachet 500 ml QC spec",
            new List<QcSpecTestResponse>
            {
                new(1, "fill_volume", "Fill volume", "gravimetric", "500 ± 10 ml", "gate", null),
                new(2, "total_coliform", "Total coliform", "membrane", "0 per 100 ml", "micro", 24),
            },
            "Tightened the fill limit",
            ReleaseNow.ToString("O"),
            "Auntie Akos",
            ReleaseNow.ToString("O"));
        var specJson = JsonSerializer.Serialize(spec, ProductionJsonContext.Default.QcSpecResponse);
        Assert.Contains("\"productSku\":\"SACHET-BAG\"", specJson);
        Assert.Contains("\"productName\":", specJson);
        Assert.Contains("\"correctionNote\":", specJson);
        Assert.Contains("\"incubationHours\":24", specJson);
        Assert.Contains("\"tests\":[", specJson);

        var created = JsonSerializer.Deserialize(
            "{\"productSku\":\"SACHET-BAG\",\"code\":\"SACHET-01\",\"name\":\"Sachet 500 ml QC spec\"," +
            "\"tests\":[{\"code\":\"fill_volume\",\"name\":\"Fill volume\",\"method\":\"gravimetric\"," +
            "\"limit\":\"500 ± 10 ml\",\"block\":\"gate\"},{\"code\":\"total_coliform\"," +
            "\"name\":\"Total coliform\",\"method\":\"membrane\",\"limit\":\"0 per 100 ml\"," +
            "\"block\":\"micro\",\"incubationHours\":24}]}",
            ProductionJsonContext.Default.QcSpecCreateRequest);
        Assert.NotNull(created);
        Assert.Equal("SACHET-BAG", created!.ProductSku);
        Assert.Equal(2, created.Tests!.Count);
        Assert.Equal(24, created.Tests[1].IncubationHours);

        var correction = JsonSerializer.Deserialize(
            "{\"tests\":[{\"code\":\"fill_volume\",\"name\":\"Fill volume\",\"method\":\"gravimetric\"," +
            "\"limit\":\"500 ± 5 ml\",\"block\":\"gate\"}],\"note\":\"Tightened\"}",
            ProductionJsonContext.Default.QcSpecCorrectionRequest);
        Assert.NotNull(correction);
        Assert.Equal("Tightened", correction!.Note);
        Assert.Single(correction.Tests!);

        var decision = new QaDecisionResponse(
            1,
            "R-0411",
            "released",
            "released",
            "LAB-2026-1201-01",
            SampleTaken.ToString("O"),
            "SACHET-01",
            "Sachet 500 ml QC spec",
            null,
            null,
            null,
            "2027-03-01",
            SampleTaken.AddHours(24).ToString("O"),
            true,
            ReleaseNow.ToString("O"),
            "Auntie Akos",
            new List<QaCheckResponse>
            {
                new(1, "fill_volume", "Fill volume", "gravimetric", "500 ± 10 ml", "gate", "pass", "498–502 ml", null),
                new(11, "total_coliform", "Total coliform", "membrane", "0 per 100 ml", "micro", "pending", null, SampleTaken.AddHours(24).ToString("O")),
            });
        var decisionJson = JsonSerializer.Serialize(decision, ProductionJsonContext.Default.QaDecisionResponse);
        Assert.Contains("\"runNo\":\"R-0411\"", decisionJson);
        Assert.Contains("\"result\":\"released\"", decisionJson);
        Assert.Contains("\"status\":\"released\"", decisionJson);
        Assert.Contains("\"sampleRef\":\"LAB-2026-1201-01\"", decisionJson);
        Assert.Contains("\"sampleTakenAt\":", decisionJson);
        Assert.Contains("\"qcSpecCode\":\"SACHET-01\"", decisionJson);
        Assert.Contains("\"microDueAt\":", decisionJson);
        Assert.Contains("\"microPending\":true", decisionJson);
        Assert.Contains("\"decidedAt\":", decisionJson);
        Assert.Contains("\"decidedBy\":\"Auntie Akos\"", decisionJson);
        Assert.Contains("\"checks\":[", decisionJson);
        Assert.Contains("\"dueAt\":", decisionJson);

        var request = JsonSerializer.Deserialize(
            "{\"sampleRef\":\"LAB-1\",\"sampleTakenAt\":\"2026-12-01T12:05:00Z\"," +
            "\"qcSpecCode\":\"SACHET-01\",\"reasonCode\":\"turbidity\",\"note\":\"Re-test\", " +
            "\"checks\":[{\"code\":\"turbidity\",\"block\":\"gate\",\"outcome\":\"fail\",\"result\":\"6.2 NTU\"}]}",
            ProductionJsonContext.Default.QaDecisionRequest);
        Assert.NotNull(request);
        Assert.Equal("LAB-1", request!.SampleRef);
        Assert.Equal("turbidity", request.ReasonCode);
        var check = Assert.Single(request.Checks!);
        Assert.Equal("fail", check.Outcome);

        var reasonsJson = JsonSerializer.Serialize(
            new QaReasonListResponse(
                new List<QaReasonResponse>
                {
                    new("seal_leak", "Seal leak"),
                    new("weight", "Weight below spec"),
                },
                2),
            ProductionJsonContext.Default.QaReasonListResponse);
        Assert.Contains("\"items\":[", reasonsJson);
        Assert.Contains("\"total\":2", reasonsJson);
    }
}
