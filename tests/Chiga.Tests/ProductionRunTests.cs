using System.Text.Json;
using Chiga.Core;
using Xunit;

namespace Chiga.Tests;

public class ProductionRunTests
{
    private static readonly DateTimeOffset FixedNow = new(2026, 12, 17, 10, 0, 0, TimeSpan.Zero);

    private static void SeedShop(SqliteTenantDatabase db, bool configureNorm = true)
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
        if (configureNorm)
        {
            PutFilmNorm(db, "60.0", "2.0", "2026-11-01");
        }
    }

    private static void PutFilmNorm(
        SqliteTenantDatabase db,
        string grams,
        string tolerance,
        string effectiveFrom)
    {
        var settings = new SettingsStore(db, () => FixedNow);
        settings.Put(
            ProductionStore.FilmGramsPerBagKey,
            new SettingPutRequest { Value = grams, EffectiveFrom = effectiveFrom });
        settings.Put(
            ProductionStore.FilmTolerancePercentKey,
            new SettingPutRequest { Value = tolerance, EffectiveFrom = effectiveFrom });
    }

    private static ProductionRunCreateRequest RunRequest(
        string runNo = "R-0412",
        string batch = "B-0412-B",
        Action<ProductionRunCreateRequest>? mutate = null)
    {
        var request = new ProductionRunCreateRequest
        {
            RunNo = runNo,
            BatchCode = batch,
            BusinessDate = "2026-12-01",
            Machine = "M-02",
            Shift = "B",
            Operator = "Yaw Mensah",
            ProductSku = "SACHET-BAG",
            WaterSource = "borehole",
            WaterDrawnLitres = 7335m,
            BagsProduced = 505,
            BagsRejected = 16,
            Rejects = new List<RunRejectRequest>
            {
                new() { Code = "underfill", Bags = 16 },
            },
        };
        mutate?.Invoke(request);
        return request;
    }

    private static MaterialIssueCreateRequest IssueRequest(
        string docNo = "MI-1201-2",
        decimal filmKg = 31.0m,
        decimal saltKg = 30.0m,
        Action<MaterialIssueCreateRequest>? mutate = null)
    {
        var lines = new List<MaterialIssueLineRequest>
        {
            new()
            {
                Material = "Film",
                Lot = "FL-2026-119",
                Unit = "kg",
                IssuedQuantity = filmKg,
                ConsumedQuantity = filmKg,
                ReturnedQuantity = 0m,
                UnitCostMinor = 7200,
            },
        };
        if (saltKg > 0m)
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
        var request = new MaterialIssueCreateRequest
        {
            DocNo = docNo,
            FromLocation = "depot",
            ToLocation = "production:M-02",
            BusinessDate = "2026-12-01",
            IssuedBy = "Yaw Mensah",
            Lines = lines,
        };
        mutate?.Invoke(request);
        return request;
    }

    private static void ThrowsRefusal(Action action, int status, string state)
    {
        var refused = Assert.Throws<ConfigurationRefusalException>(action);
        Assert.Equal(status, refused.Status);
        Assert.Equal(state, refused.State);
    }

    [Fact]
    public void Run_Output_Material_Issue_Film_Per_Bag_And_Cost_Per_Good_Bag_Tie()
    {
        using var db = new SqliteTenantDatabase();
        SeedShop(db);
        var store = new ProductionStore(db, () => FixedNow);

        var created = store.CreateRun(RunRequest(), "Yaw Mensah");
        Assert.Equal("R-0412", created.RunNo);
        Assert.Equal("B-0412-B", created.BatchCode);
        Assert.Equal("2026-12-01", created.BusinessDate);
        Assert.Equal("2027-03-01", created.ExpiryDate);
        Assert.Equal("SACHET-BAG", created.ProductSku);
        Assert.Equal(90, created.ShelfLifeDays);
        Assert.Equal(7335m, created.WaterDrawnLitres);
        Assert.Equal(505, created.BagsProduced);
        Assert.Equal(16, created.BagsRejected);
        Assert.Equal(489, created.GoodBags);
        Assert.Equal("planned", created.Status);
        Assert.Null(created.SubmittedAt);
        Assert.Equal(0, created.TotalCostMinor);
        Assert.Null(created.CostPerGoodBagMinor);
        Assert.Equal(0m, created.FilmConsumedKg);
        Assert.Null(created.FilmGramsPerBag);
        Assert.Equal(60m, created.FilmNormGramsPerBag);
        Assert.Equal(2m, created.FilmTolerancePercent);
        Assert.Null(created.FilmDeviationPercent);
        Assert.False(created.FilmFlagged);
        Assert.Empty(created.MaterialIssues);
        Assert.Empty(created.CostLines);
        var reject = Assert.Single(created.Rejects);
        Assert.Equal(1, reject.Sequence);
        Assert.Equal("underfill", reject.Code);
        Assert.Equal("Underfill", reject.Label);
        Assert.Equal(16, reject.Bags);
        var initial = Assert.Single(created.Transitions);
        Assert.Equal(1, initial.Sequence);
        Assert.Null(initial.FromStatus);
        Assert.Equal("planned", initial.ToStatus);
        Assert.Equal("Yaw Mensah", initial.MovedBy);

        var issue = store.RecordMaterialIssue("r-0412", IssueRequest(), "Yaw Mensah");
        Assert.Equal("MI-1201-2", issue.DocNo);
        Assert.Equal("R-0412", issue.RunNo);
        Assert.Equal("depot", issue.FromLocation);
        Assert.Equal("production:M-02", issue.ToLocation);
        Assert.Equal("2026-12-01", issue.BusinessDate);
        Assert.Equal("GHS", issue.Currency);
        Assert.Equal(224_700, issue.TotalValueMinor);
        Assert.Equal(61m, issue.TotalIssuedQuantity);
        Assert.Equal(61m, issue.TotalConsumedQuantity);
        Assert.Equal(0m, issue.TotalReturnedQuantity);
        Assert.Equal(0m, issue.TotalWipQuantity);
        Assert.Equal(2, issue.Lines.Count);
        Assert.Equal(223_200, issue.Lines[0].ValueMinor);
        Assert.Equal(0m, issue.Lines[0].WipQuantity);
        Assert.Equal(1_500, issue.Lines[1].ValueMinor);

        var run = store.GetRun("R-0412")!;
        Assert.Equal(224_700, run.TotalCostMinor);
        Assert.NotNull(run.CostPerGoodBagMinor);
        Assert.Equal(run.TotalCostMinor / run.GoodBags, run.CostPerGoodBagMinor);
        Assert.Equal(489, run.GoodBags);
        Assert.Equal(31m, run.FilmConsumedKg);
        Assert.Equal(61.386m, run.FilmGramsPerBag);
        Assert.Equal(2.3m, run.FilmDeviationPercent);
        Assert.True(run.FilmFlagged);
        Assert.Single(run.MaterialIssues);
        Assert.Single(run.Transitions);

        var list = store.ListRuns("2026-12-01");
        Assert.Equal(1, list.Total);
        Assert.Equal(505, list.Produced);
        Assert.Equal(16, list.Rejected);
        Assert.Equal(489, list.GoodBags);
        Assert.Equal(224_700, list.TotalCostMinor);

        // The same arithmetic on R-0411's film issue gives the 61.616 g/bag
        // measurement and its 2.7% deviation.
        store.CreateRun(
            RunRequest("R-0411", "B-0412-A", request =>
            {
                request.Machine = "M-01";
                request.Shift = "A";
                request.BagsProduced = 495;
                request.BagsRejected = 6;
                request.Rejects = new List<RunRejectRequest>
                {
                    new() { Code = "seal_leak", Bags = 6 },
                };
            }),
            "Yaw Mensah");
        store.RecordMaterialIssue(
            "R-0411",
            IssueRequest("MI-1201-1", 30.5m, 30.0m),
            "Yaw Mensah");
        var first = store.GetRun("R-0411")!;
        Assert.Equal(489, first.GoodBags);
        Assert.Equal(221_100, first.TotalCostMinor);
        Assert.Equal(61.616m, first.FilmGramsPerBag);
        Assert.Equal(2.7m, first.FilmDeviationPercent);
        Assert.True(first.FilmFlagged);
    }

    [Fact]
    public void Run_And_Issue_Refusals_Never_Write_Partial_Rows()
    {
        using var db = new SqliteTenantDatabase();
        SeedShop(db);
        var store = new ProductionStore(db, () => FixedNow);
        store.CreateRun(RunRequest(), "Yaw Mensah");

        ThrowsRefusal(
            () => store.CreateRun(RunRequest(), "Yaw Mensah"),
            409,
            "Run · run number exists");
        ThrowsRefusal(
            () => store.CreateRun(
                RunRequest("R-9001", "B-9001", request => request.BatchCode = "B-0412-B"),
                "Yaw Mensah"),
            409,
            "Run · batch exists");

        ProductionRunCreateRequest Invalid(Action<ProductionRunCreateRequest> mutate)
            => RunRequest("R-9001", "B-9001", mutate);

        ThrowsRefusal(
            () => store.CreateRun(Invalid(r => r.RunNo = " "), "Yaw Mensah"),
            422,
            "Run · run number required");
        ThrowsRefusal(
            () => store.CreateRun(Invalid(r => r.BatchCode = " "), "Yaw Mensah"),
            422,
            "Run · batch required");
        ThrowsRefusal(
            () => store.CreateRun(Invalid(r => r.BusinessDate = "12/01/2026"), "Yaw Mensah"),
            422,
            "Run · date invalid");
        ThrowsRefusal(
            () => store.CreateRun(Invalid(r => r.Machine = " "), "Yaw Mensah"),
            422,
            "Run · machine required");
        ThrowsRefusal(
            () => store.CreateRun(Invalid(r => r.Shift = " "), "Yaw Mensah"),
            422,
            "Run · shift required");
        ThrowsRefusal(
            () => store.CreateRun(Invalid(r => r.Operator = " "), "Yaw Mensah"),
            422,
            "Run · operator required");
        ThrowsRefusal(
            () => store.CreateRun(Invalid(r => r.ProductSku = "NO-SKU"), "Yaw Mensah"),
            404,
            "Run · product not found");
        ThrowsRefusal(
            () => store.CreateRun(Invalid(r => r.WaterSource = " "), "Yaw Mensah"),
            422,
            "Run · water source required");
        ThrowsRefusal(
            () => store.CreateRun(Invalid(r => r.WaterDrawnLitres = 0m), "Yaw Mensah"),
            422,
            "Run · water drawn invalid");
        ThrowsRefusal(
            () => store.CreateRun(Invalid(r => r.BagsProduced = null), "Yaw Mensah"),
            422,
            "Run · produced required");
        ThrowsRefusal(
            () => store.CreateRun(Invalid(r => r.BagsProduced = -1), "Yaw Mensah"),
            422,
            "Run · produced invalid");
        ThrowsRefusal(
            () => store.CreateRun(Invalid(r => r.BagsRejected = -1), "Yaw Mensah"),
            422,
            "Run · rejected invalid");
        ThrowsRefusal(
            () => store.CreateRun(
                Invalid(r =>
                {
                    r.BagsProduced = 10;
                    r.BagsRejected = 11;
                }),
                "Yaw Mensah"),
            422,
            "Run · rejected exceeds produced");

        store.RecordMaterialIssue("R-0412", IssueRequest(), "Yaw Mensah");
        ThrowsRefusal(
            () => store.RecordMaterialIssue("R-0412", IssueRequest(), "Yaw Mensah"),
            409,
            "Material issue · document exists");
        MaterialIssueCreateRequest BadIssue(Action<MaterialIssueCreateRequest> mutate)
            => IssueRequest("MI-9001", 31m, 30m, mutate);

        ThrowsRefusal(
            () => store.RecordMaterialIssue("R-0412", BadIssue(r => r.DocNo = " "), "Yaw Mensah"),
            422,
            "Material issue · document required");
        ThrowsRefusal(
            () => store.RecordMaterialIssue("R-0412", BadIssue(r => r.FromLocation = " "), "Yaw Mensah"),
            422,
            "Material issue · from required");
        ThrowsRefusal(
            () => store.RecordMaterialIssue("R-0412", BadIssue(r => r.ToLocation = " "), "Yaw Mensah"),
            422,
            "Material issue · to required");
        ThrowsRefusal(
            () => store.RecordMaterialIssue(
                "R-0412",
                BadIssue(r =>
                {
                    r.FromLocation = "depot";
                    r.ToLocation = "depot";
                }),
                "Yaw Mensah"),
            422,
            "Material issue · locations invalid");
        ThrowsRefusal(
            () => store.RecordMaterialIssue("R-0412", BadIssue(r => r.BusinessDate = "bad"), "Yaw Mensah"),
            422,
            "Material issue · date invalid");
        ThrowsRefusal(
            () => store.RecordMaterialIssue(
                "R-0412",
                BadIssue(r => r.Lines = new List<MaterialIssueLineRequest>()),
                "Yaw Mensah"),
            422,
            "Material issue · lines required");
        ThrowsRefusal(
            () => store.RecordMaterialIssue(
                "R-0412",
                BadIssue(r => r.Lines![0].Material = " "),
                "Yaw Mensah"),
            422,
            "Material issue · material required");
        ThrowsRefusal(
            () => store.RecordMaterialIssue(
                "R-0412",
                BadIssue(r => r.Lines![0].Lot = " "),
                "Yaw Mensah"),
            422,
            "Material issue · lot required");
        ThrowsRefusal(
            () => store.RecordMaterialIssue(
                "R-0412",
                BadIssue(r => r.Lines![0].Unit = " "),
                "Yaw Mensah"),
            422,
            "Material issue · unit required");
        ThrowsRefusal(
            () => store.RecordMaterialIssue(
                "R-0412",
                BadIssue(r => r.Lines![0].IssuedQuantity = 0m),
                "Yaw Mensah"),
            422,
            "Material issue · issued invalid");
        ThrowsRefusal(
            () => store.RecordMaterialIssue(
                "R-0412",
                BadIssue(r => r.Lines![0].ConsumedQuantity = -1m),
                "Yaw Mensah"),
            422,
            "Material issue · quantity invalid");
        ThrowsRefusal(
            () => store.RecordMaterialIssue(
                "R-0412",
                BadIssue(r =>
                {
                    r.Lines![0].IssuedQuantity = 31m;
                    r.Lines![0].ConsumedQuantity = 30m;
                    r.Lines![0].ReturnedQuantity = 2m;
                }),
                "Yaw Mensah"),
            422,
            "Material issue · issue identity invalid");
        ThrowsRefusal(
            () => store.RecordMaterialIssue(
                "R-0412",
                BadIssue(r => r.Lines![0].UnitCostMinor = null),
                "Yaw Mensah"),
            422,
            "Material issue · unit cost required");
        ThrowsRefusal(
            () => store.RecordMaterialIssue(
                "R-0412",
                BadIssue(r => r.Lines![0].UnitCostMinor = -1),
                "Yaw Mensah"),
            422,
            "Material issue · unit cost invalid");
        ThrowsRefusal(
            () => store.RecordMaterialIssue("R-NOPE", IssueRequest("MI-NOPE"), "Yaw Mensah"),
            404,
            "Run · not found");

        // Every refusal wrote nothing: one run and one issue document remain.
        Assert.Single(store.ListRuns().Items);
        Assert.Single(store.GetRun("R-0412")!.MaterialIssues);
    }

    [Fact]
    public void Six_State_Lifecycle_Is_Append_Only_And_Submit_Locks_The_Run()
    {
        using var db = new SqliteTenantDatabase();
        SeedShop(db);
        var store = new ProductionStore(db, () => FixedNow);
        store.CreateRun(RunRequest(), "Yaw Mensah");

        var treated = store.AdvanceRun("R-0412", "treated", "Yaw Mensah");
        Assert.Equal("treated", treated.Status);
        Assert.Equal(2, treated.Transitions.Count);
        Assert.Equal("planned", treated.Transitions[1].FromStatus);
        Assert.Equal("treated", treated.Transitions[1].ToStatus);

        ThrowsRefusal(
            () => store.AdvanceRun("R-0412", "sealed", "Yaw Mensah"),
            422,
            "Run · stage transition invalid");

        Assert.Equal("filled", store.AdvanceRun("R-0412", "filled", "Yaw Mensah").Status);
        Assert.Equal("sealed", store.AdvanceRun("R-0412", "sealed", "Yaw Mensah").Status);
        Assert.Equal("packed", store.AdvanceRun("R-0412", "packed", "Yaw Mensah").Status);
        var submitted = store.AdvanceRun("R-0412", "qa_hold", "Yaw Mensah");
        Assert.Equal("qa_hold", submitted.Status);
        Assert.NotNull(submitted.SubmittedAt);
        Assert.Equal(6, submitted.Transitions.Count);
        Assert.Equal(
            new[] { "planned", "treated", "filled", "sealed", "packed", "qa_hold" },
            submitted.Transitions.Select(transition => transition.ToStatus));
        Assert.Equal(
            new[] { 1, 2, 3, 4, 5, 6 },
            submitted.Transitions.Select(transition => transition.Sequence));

        ThrowsRefusal(
            () => store.AdvanceRun("R-0412", "treated", "Yaw Mensah"),
            422,
            "Run · stage transition invalid");
        ThrowsRefusal(
            () => store.AdvanceRun("R-0412", "qa_hold", "Yaw Mensah"),
            422,
            "Run · stage transition invalid");
        ThrowsRefusal(
            () => store.RecordMaterialIssue("R-0412", IssueRequest(), "Yaw Mensah"),
            422,
            "Run · submitted");
        ThrowsRefusal(
            () => store.AdvanceRun("R-NOPE", "treated", "Yaw Mensah"),
            404,
            "Run · not found");

        Assert.Equal(1, store.ListRuns("2026-12-01", "qa_hold").Total);
        Assert.Equal(0, store.ListRuns("2026-12-01", "planned").Total);
        ThrowsRefusal(
            () => store.ListRuns("2026-12-01", "finished"),
            422,
            "Run · stage invalid");
        ThrowsRefusal(
            () => store.ListRuns("not-a-date"),
            422,
            "Run · date invalid");

        var rows = db.Exec(
            "SELECT from_status, to_status FROM production_run_transitions " +
            "WHERE run_no = 'R-0412' ORDER BY id").Rows;
        Assert.Equal(6, rows.Count);
        Assert.Equal(
            new[] { "planned", "treated", "filled", "sealed", "packed", "qa_hold" },
            rows.Select(row => row.GetString("to_status")));
    }

    [Fact]
    public void Film_Norm_Reads_Settings_As_Of_The_Run_And_Flags_Both_Sides_Of_Tolerance()
    {
        using var db = new SqliteTenantDatabase();
        SeedShop(db, configureNorm: false);
        var store = new ProductionStore(db, () => FixedNow);

        Assert.Null(store.GetFilmNorm("2026-12-01"));
        PutFilmNorm(db, "60.0", "2.0", "2026-11-01");
        var norm = store.GetFilmNorm("2026-12-01");
        Assert.NotNull(norm);
        Assert.Equal(60m, norm!.GramsPerBag);
        Assert.Equal(2m, norm.TolerancePercent);
        Assert.Null(store.GetFilmNorm("2026-10-31"));

        var helper = new FilmNorm(60m, 2m);
        Assert.False(helper.IsFlagged(58.8m));
        Assert.False(helper.IsFlagged(61.2m));
        Assert.False(helper.IsFlagged(60m));
        Assert.True(helper.IsFlagged(57m));
        Assert.True(helper.IsFlagged(61.3m));
        Assert.Null(helper.DeviationPercent(null));

        store.CreateRun(
            RunRequest("R-100", "B-100", request =>
            {
                request.BagsProduced = 100;
                request.BagsRejected = 0;
                request.Rejects = null;
            }),
            "Yaw Mensah");
        store.RecordMaterialIssue(
            "R-100",
            IssueRequest("MI-100", 6.12m, 0m),
            "Yaw Mensah");
        var edge = store.GetRun("R-100")!;
        Assert.Equal(61.2m, edge.FilmGramsPerBag);
        Assert.Equal(2m, edge.FilmDeviationPercent);
        Assert.False(edge.FilmFlagged);

        store.CreateRun(
            RunRequest("R-101", "B-101", request =>
            {
                request.BagsProduced = 100;
                request.BagsRejected = 0;
                request.Rejects = null;
            }),
            "Yaw Mensah");
        store.RecordMaterialIssue(
            "R-101",
            IssueRequest("MI-101", 6.13m, 0m),
            "Yaw Mensah");
        var above = store.GetRun("R-101")!;
        Assert.Equal(61.3m, above.FilmGramsPerBag);
        Assert.Equal(2.2m, above.FilmDeviationPercent);
        Assert.True(above.FilmFlagged);

        store.CreateRun(
            RunRequest("R-102", "B-102", request =>
            {
                request.BagsProduced = 495;
                request.BagsRejected = 495;
                request.Rejects = new List<RunRejectRequest>
                {
                    new() { Code = "other", Bags = 495 },
                };
            }),
            "Yaw Mensah");
        store.RecordMaterialIssue(
            "R-102",
            IssueRequest("MI-102", 30.5m, 0m),
            "Yaw Mensah");
        var zeroGood = store.GetRun("R-102")!;
        Assert.Equal(0, zeroGood.GoodBags);
        Assert.Equal(219_600, zeroGood.TotalCostMinor);
        Assert.Null(zeroGood.CostPerGoodBagMinor);
        Assert.Equal(61.616m, zeroGood.FilmGramsPerBag);
        Assert.True(zeroGood.FilmFlagged);

        PutFilmNorm(db, "many", "2.0", "2026-12-01");
        ThrowsRefusal(
            () => store.GetFilmNorm("2026-12-01"),
            422,
            "Run · film norm invalid");
    }

    [Fact]
    public void Production_Dtos_Serialize_CamelCase_With_Source_Generated_Context()
    {
        var normJson = JsonSerializer.Serialize(
            new FilmNormResponse(60m, 2m),
            ProductionJsonContext.Default.FilmNormResponse);
        Assert.Contains("\"gramsPerBag\":60", normJson);
        Assert.Contains("\"tolerancePercent\":2", normJson);

        var requestJson =
            "{\"runNo\":\"R-0413\",\"batchCode\":\"B-0413\",\"businessDate\":\"2026-12-01\"," +
            "\"machine\":\"M-01\",\"shift\":\"A\",\"operator\":\"Yaw Mensah\"," +
            "\"productSku\":\"SACHET-BAG\",\"waterSource\":\"borehole\"," +
            "\"waterDrawnLitres\":7335,\"bagsProduced\":505,\"bagsRejected\":16}";
        var request = JsonSerializer.Deserialize(
            requestJson,
            ProductionJsonContext.Default.ProductionRunCreateRequest);
        Assert.NotNull(request);
        Assert.Equal("R-0413", request!.RunNo);
        Assert.Equal(7335m, request.WaterDrawnLitres);
        Assert.Equal(505, request.BagsProduced);
        Assert.Equal(16, request.BagsRejected);

        var issueJson =
            "{\"docNo\":\"MI-1201-3\",\"fromLocation\":\"depot\"," +
            "\"toLocation\":\"production:M-02\",\"businessDate\":\"2026-12-01\"," +
            "\"lines\":[{\"material\":\"Film\",\"lot\":\"FL-2026-119\",\"unit\":\"kg\"," +
            "\"issuedQuantity\":31.0,\"consumedQuantity\":31.0,\"returnedQuantity\":0," +
            "\"unitCostMinor\":7200}]}";
        var issue = JsonSerializer.Deserialize(
            issueJson,
            ProductionJsonContext.Default.MaterialIssueCreateRequest);
        Assert.NotNull(issue);
        Assert.Equal("MI-1201-3", issue!.DocNo);
        Assert.Equal(31m, issue.Lines![0].IssuedQuantity);
        Assert.Equal(7200, issue.Lines[0].UnitCostMinor);

        var transition = new ProductionTransitionResponse(
            1,
            "planned",
            "treated",
            "Yaw Mensah",
            FixedNow.ToString("O"));
        var transitionJson = JsonSerializer.Serialize(
            transition,
            ProductionJsonContext.Default.ProductionTransitionResponse);
        Assert.Contains("\"fromStatus\":\"planned\"", transitionJson);
        Assert.Contains("\"toStatus\":\"treated\"", transitionJson);

        var line = new MaterialIssueLineResponse(
            "Film",
            "FL-2026-119",
            "kg",
            31m,
            31m,
            0m,
            0m,
            7200,
            223_200);
        var lineJson = JsonSerializer.Serialize(
            line,
            ProductionJsonContext.Default.MaterialIssueLineResponse);
        Assert.Contains("\"issuedQuantity\":31", lineJson);
        Assert.Contains("\"valueMinor\":223200", lineJson);
    }
}
