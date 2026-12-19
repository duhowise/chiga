using System.Text.Json;
using Chiga.Core;
using Xunit;

namespace Chiga.Tests;

public class BatchRecallTests
{
    private static readonly DateTimeOffset FixedNow = new(2026, 12, 1, 12, 26, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset SampleTaken = new(2026, 12, 1, 12, 5, 0, TimeSpan.Zero);

    private static void SeedShop(SqliteTenantDatabase db, Func<DateTimeOffset>? clock = null)
    {
        clock ??= () => FixedNow;
        var lines = new ProductLineStore(db, clock);
        lines.Create(new ProductLineCreateRequest
        {
            Code = "sachet",
            AtomicUnit = "bag",
            UnitsPerSellable = 30,
            UnitVolumeMl = 500,
            Returnable = false,
        });
        var products = new ProductStore(db, clock);
        products.Create(new ProductCreateRequest
        {
            LineCode = "sachet",
            Sku = "SACHET-BAG",
            Name = "Sachet water · bag",
            VolumeMl = 15000,
            ShelfLifeDays = 90,
            TaxRateCode = null,
        });
        var settings = new SettingsStore(db, clock);
        settings.Put(
            ProductionStore.FilmGramsPerBagKey,
            new SettingPutRequest { Value = "60.0", EffectiveFrom = "2026-11-01" });
        settings.Put(
            ProductionStore.FilmTolerancePercentKey,
            new SettingPutRequest { Value = "2.0", EffectiveFrom = "2026-11-01" });
    }

    private static void SeedCustomers(SqliteTenantDatabase db, Func<DateTimeOffset>? clock = null)
    {
        var customers = new CustomerStore(db, clock ?? (() => FixedNow));
        customers.Create(new CustomerCreateRequest
        {
            Code = "C-014",
            Name = "Maame Serwaa Provisions",
            Area = "Ashaiman",
            Phone = "0244 000 010",
            Type = "Retailer",
            Tier = "Retail",
            CreditLimitMinor = 20_000,
            CreditDays = 7,
        }, "Ama Mensah");
        customers.Create(new CustomerCreateRequest
        {
            Code = "C-002",
            Name = "Golden Spoon Chop Bar",
            Area = "Ashaiman",
            Phone = "0244 000 011",
            Type = "Retailer",
            Tier = "Retail",
            CreditLimitMinor = 15_000,
            CreditDays = 7,
        }, "Ama Mensah");
        customers.Create(new CustomerCreateRequest
        {
            Code = "C-003",
            Name = "Kiosk Ama",
            Area = "Ashaiman",
            Phone = "0244 000 012",
            Type = "Retailer",
            Tier = "Retail",
            CreditLimitMinor = 0,
            CreditDays = 0,
        }, "Ama Mensah");
        customers.Create(new CustomerCreateRequest
        {
            Code = "C-004",
            Name = "Alhaji Fuseini",
            Area = "Ashaiman",
            Phone = null,
            Type = "Retailer",
            Tier = "Retail",
            CreditLimitMinor = 0,
            CreditDays = 0,
        }, "Ama Mensah");
    }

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

    private static List<QcSpecTestRequest> SpecTests()
        => new()
        {
            Gate("fill_volume", "Fill volume", "gravimetric · 10 bags at 10/50/90 %", "500 ± 10 ml"),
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

    private static void SeedSpec(SqliteTenantDatabase db)
    {
        new QcSpecStore(db, () => FixedNow).Create(new QcSpecCreateRequest
        {
            ProductSku = "SACHET-BAG",
            Code = "SACHET-01",
            Name = "Sachet 500 ml QC spec",
            Tests = SpecTests(),
        }, "Auntie Akos");
    }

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

    private static void CreateReleasedRun(
        ProductionStore store,
        string runNo,
        string batch,
        long costLineRoot = 52_740,
        string machine = "M-01",
        string shift = "A")
    {
        store.CreateRun(new ProductionRunCreateRequest
        {
            RunNo = runNo,
            BatchCode = batch,
            BusinessDate = "2026-12-01",
            Machine = machine,
            Shift = shift,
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
        }, "Yaw Mensah");
        store.RecordMaterialIssue(runNo, new MaterialIssueCreateRequest
        {
            DocNo = $"MI-{runNo}",
            FromLocation = "depot",
            ToLocation = $"production:{machine}",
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
        }, "Yaw Mensah");
        store.AddCostLine(runNo, new RunCostLineCreateRequest
        {
            Kind = "other",
            Quantity = 1m,
            Unit = "lump_sum",
            RateMinor = costLineRoot,
            Currency = "GHS",
        }, "Yaw Mensah");
        foreach (var stage in new[] { "treated", "filled", "sealed", "packed", "qa_hold" })
        {
            store.AdvanceRun(runNo, stage, "Yaw Mensah");
        }
        store.ReleaseRun(runNo, new QaDecisionRequest
        {
            SampleRef = "LAB-2026-1201-01",
            SampleTakenAt = "2026-12-01T12:05:00Z",
            QcSpecCode = "SACHET-01",
            Checks = ValidChecks(),
        }, "Auntie Akos");
    }

    private static void HoldReleasedRun(ProductionStore store, string runNo)
    {
        store.HoldRun(runNo, new QaDecisionRequest
        {
            SampleRef = "LAB-2026-1201-01",
            SampleTakenAt = "2026-12-01T12:05:00Z",
            QcSpecCode = "SACHET-01",
            ReasonCode = "turbidity",
        }, "Auntie Akos");
    }

    private static BatchAllocationCreateRequest Delivered(
        string customerCode,
        string tripNo,
        int stopSeq,
        int bags,
        string? documents = null,
        long? valueMinor = null,
        string? vehiclePlate = "GT-4521-24",
        string? riderName = "Musah")
        => new()
        {
            Kind = "delivered",
            Bags = bags,
            TripNo = tripNo,
            StopSeq = stopSeq,
            CustomerCode = customerCode,
            VehiclePlate = vehiclePlate,
            RiderName = riderName,
            Documents = documents,
            ValueMinor = valueMinor,
        };

    private static BatchAllocationCreateRequest Unsold(
        string customerCode,
        string tripNo,
        int stopSeq,
        int bags)
        => new()
        {
            Kind = "unsold_return",
            Bags = bags,
            TripNo = tripNo,
            StopSeq = stopSeq,
            CustomerCode = customerCode,
            VehiclePlate = "GT-8832-22",
            RiderName = "Kofi",
            Documents = "skipped · no document",
        };

    private static void SeedThreeStopBatch(
        BatchStore batches,
        string batchCode = "B-0412-A")
    {
        batches.RecordAllocation(
            batchCode,
            Delivered("C-014", "T-1201-A", 1, 190, "SR-1201-A01", 228_000),
            "Yaw Mensah");
        batches.RecordAllocation(
            batchCode,
            Delivered("C-014", "T-1201-A", 2, 134, "SR-1201-A02", 160_800),
            "Yaw Mensah");
        batches.RecordAllocation(
            batchCode,
            Delivered("C-002", "T-1201-A", 3, 110, "SR-1201-A03", 132_000),
            "Yaw Mensah");
        batches.RecordAllocation(
            batchCode,
            Delivered("C-004", "T-1201-B", 1, 25, "SR-1201-B01", 30_000,
                "GT-8832-22", "Kofi"),
            "Yaw Mensah");
        batches.RecordAllocation(
            batchCode,
            Unsold("C-003", "T-1201-B", 2, 30),
            "Yaw Mensah");
    }

    private static void ThrowsRefusal(Action action, int status, string state)
    {
        var refused = Assert.Throws<ConfigurationRefusalException>(action);
        Assert.Equal(status, refused.Status);
        Assert.Equal(state, refused.State);
    }

    [Fact]
    public void Release_Creates_Batch_Snapshot_And_Trace_Partitions_Allocated_Bags()
    {
        using var db = new SqliteTenantDatabase();
        SeedShop(db);
        SeedSpec(db);
        SeedCustomers(db);
        var store = new ProductionStore(db, () => FixedNow);
        var batches = new BatchStore(db, () => FixedNow);
        CreateReleasedRun(store, "R-0411", "B-0412-A");

        var list = batches.ListBatches();
        Assert.Equal(1, list.Total);
        var item = Assert.Single(list.Items);
        Assert.Equal("B-0412-A", item.Code);
        Assert.Equal("R-0411", item.RunNo);
        Assert.Equal("SACHET-BAG", item.ProductSku);
        Assert.Equal("Sachet water · bag", item.ProductName);
        Assert.Equal(489, item.GoodBags);
        Assert.Equal(560, item.CostPerGoodBagMinor);
        Assert.Equal("GHS", item.Currency);
        Assert.Equal("2027-03-01", item.ExpiryDate);
        Assert.Equal(90, item.ShelfLifeDays);
        Assert.Equal(FixedNow.ToString("O"), item.ReleasedAt);
        Assert.Equal("Auntie Akos", item.ReleasedBy);
        Assert.Equal("FL-2026-118", item.FilmLot);
        Assert.False(item.Recalled);
        Assert.Null(item.RecallNo);

        var trace = batches.GetTrace("B-0412-A");
        Assert.Equal("B-0412-A", trace.Code);
        Assert.Equal("R-0411", trace.RunNo);
        Assert.Equal("M-01", trace.Machine);
        Assert.Equal("A", trace.Shift);
        Assert.Equal("Yaw Mensah", trace.Operator);
        Assert.Equal(489, trace.GoodBags);
        Assert.Equal(560, trace.CostPerGoodBagMinor);
        Assert.Equal(273_840, trace.BatchValueMinor);
        Assert.Equal("2027-03-01", trace.ExpiryDate);
        Assert.Equal("FL-2026-118", trace.FilmLot);
        Assert.Equal("released", trace.RunStatus);
        Assert.False(trace.Recalled);
        Assert.Equal(489, trace.Disposition.Depot);
        Assert.Equal(489, trace.Disposition.Undispatched);
        Assert.Equal(0, trace.Disposition.Delivered);
        Assert.Equal(0, trace.Disposition.Quarantine);
        Assert.Empty(trace.Rows);
        Assert.Equal(0, trace.Totals.Stops);
        Assert.Contains(trace.Checks, check =>
            check.Label == "Check · 0 + 0 + 0 + 489 + 0 = 489" && check.Holds);

        batches.RecordAllocation(
            "B-0412-A",
            Delivered("C-014", "T-1201-A", 1, 190, "SR-1201-A01", 228_000),
            "Yaw Mensah");
        batches.RecordAllocation(
            "B-0412-A",
            Delivered("C-014", "T-1201-A", 2, 134, "SR-1201-A02", 160_800),
            "Yaw Mensah");
        batches.RecordAllocation(
            "B-0412-A",
            Delivered("C-002", "T-1201-A", 3, 110, "SR-1201-A03", 132_000),
            "Yaw Mensah");
        batches.RecordAllocation(
            "B-0412-A",
            Delivered("C-003", "T-1201-B", 1, 25, "SR-1201-B01", 30_000,
                "GT-8832-22", "Kofi"),
            "Yaw Mensah");
        batches.RecordAllocation(
            "B-0412-A",
            Unsold("C-003", "T-1201-B", 2, 30),
            "Yaw Mensah");

        trace = batches.GetTrace("B-0412-A");
        Assert.Equal(459, trace.Disposition.Delivered);
        Assert.Equal(30, trace.Disposition.UnsoldReturns);
        Assert.Equal(0, trace.Disposition.OnVehicle);
        Assert.Equal(0, trace.Disposition.Undispatched);
        Assert.Equal(0, trace.Disposition.Wasted);
        Assert.Equal(30, trace.Disposition.Depot);
        Assert.Equal(0, trace.Disposition.Quarantine);
        Assert.Equal(459 + 30, trace.Disposition.Delivered + trace.Disposition.UnsoldReturns
            + trace.Disposition.OnVehicle + trace.Disposition.Undispatched
            + trace.Disposition.Wasted);
        Assert.Equal(5, trace.Rows.Count);
        var first = trace.Rows[0];
        Assert.Equal("C-014", first.CustomerCode);
        Assert.Equal("Maame Serwaa Provisions", first.CustomerName);
        Assert.Equal("T-1201-A", first.TripNo);
        Assert.Equal(1, first.StopSeq);
        Assert.Equal(190, first.DeliveredBags);
        Assert.Equal(0, first.ReturnedBags);
        Assert.Equal("SR-1201-A01", first.Documents);
        Assert.Equal(228_000, first.ValueMinor);
        Assert.Equal("GT-4521-24", first.VehiclePlate);
        Assert.Equal("Musah", first.RiderName);
        var skipped = trace.Rows.Single(row => row.DeliveredBags == 0);
        Assert.Equal("C-003", skipped.CustomerCode);
        Assert.Equal(30, skipped.ReturnedBags);
        Assert.Equal("skipped · no document", skipped.Documents);
        Assert.Equal(0, skipped.ValueMinor);
        Assert.Equal(5, trace.Totals.Stops);
        Assert.Equal(2, trace.Totals.Trips);
        Assert.Equal(2, trace.Totals.Vehicles);
        Assert.Equal(4, trace.Totals.Documents);
        Assert.Equal(4, trace.Totals.ServedStops);
        Assert.Equal(1, trace.Totals.SkippedStops);
        Assert.Equal(459, trace.Totals.DeliveredBags);
        Assert.Equal(30, trace.Totals.ReturnedBags);
        Assert.Equal(550_800, trace.Totals.ValueMinor);
        Assert.Contains(trace.Checks, check =>
            check.Label == "Check · 459 + 30 + 0 + 0 + 0 = 489" && check.Holds);
        Assert.Contains(trace.Checks, check =>
            check.Label == "Check · 4 served + 1 skipped = 5 stops" && check.Holds);
        Assert.Contains(trace.Checks, check =>
            check.Label == "Check · 4 documents = 4 served stops" && check.Holds);

        Assert.Equal(1, batches.ListBatches(runNo: "r-0411").Total);
        Assert.Equal(1, batches.ListBatches(product: "sachet-bag").Total);
        Assert.Equal(1, batches.ListBatches(expiringOnOrBefore: "2027-03-01").Total);
        Assert.Equal(0, batches.ListBatches(expiringOnOrBefore: "2027-02-28").Total);
        ThrowsRefusal(
            () => batches.ListBatches(expiringOnOrBefore: "01-03-2027"),
            422,
            "Batch · date invalid");

        ThrowsRefusal(
            () => batches.RecordAllocation(
                "B-9999",
                Delivered("C-014", "T-1201-A", 9, 1),
                "Yaw Mensah"),
            404,
            "Batch · not found");
        ThrowsRefusal(
            () => batches.RecordAllocation("B-0412-A", null, "Yaw Mensah"),
            400,
            "Batch allocation · unreadable");
        ThrowsRefusal(
            () => batches.RecordAllocation("B-0412-A", new BatchAllocationCreateRequest
            {
                Kind = "teleported",
                Bags = 1,
            }, "Yaw Mensah"),
            422,
            "Batch allocation · kind invalid");
        ThrowsRefusal(
            () => batches.RecordAllocation("B-0412-A", new BatchAllocationCreateRequest
            {
                Kind = "delivered",
                Bags = 0,
            }, "Yaw Mensah"),
            422,
            "Batch allocation · bags invalid");
        ThrowsRefusal(
            () => batches.RecordAllocation("B-0412-A", new BatchAllocationCreateRequest
            {
                Kind = "delivered",
                Bags = 1,
                TripNo = "T-1201-A",
                StopSeq = 1,
                CustomerCode = "C-014",
            }, "Yaw Mensah"),
            409,
            "Batch allocation · stop exists");
        ThrowsRefusal(
            () => batches.RecordAllocation(
                "B-0412-A",
                Delivered("C-999", "T-1201-A", 9, 1),
                "Yaw Mensah"),
            422,
            "Batch allocation · customer not found");
        ThrowsRefusal(
            () => batches.RecordAllocation(
                "B-0412-A",
                Delivered("C-014", "T-1201-A", 9, 1),
                "Yaw Mensah"),
            422,
            "Batch allocation · exceeds good bags");
        ThrowsRefusal(
            () => batches.RecordAllocation(
                "B-0412-A",
                new BatchAllocationCreateRequest
                {
                    Kind = "on_vehicle",
                    Bags = 1,
                    TripNo = "T-1201-A",
                },
                " "),
            422,
            "Batch allocation · actor required");
        Assert.Equal(550_800, batches.GetTrace("B-0412-A").Totals.ValueMinor);

        HoldReleasedRun(store, "R-0411");
        ThrowsRefusal(
            () => batches.RecordAllocation(
                "B-0412-A",
                new BatchAllocationCreateRequest { Kind = "wasted", Bags = 1 },
                "Yaw Mensah"),
            422,
            "Batch allocation · batch not released");
    }

    [Fact]
    public void Recall_Snapshots_Custody_Values_Every_Row_And_Refuses_Bad_Raises()
    {
        using var db = new SqliteTenantDatabase();
        SeedShop(db);
        SeedSpec(db);
        SeedCustomers(db);
        var store = new ProductionStore(db, () => FixedNow);
        var batches = new BatchStore(db, () => FixedNow);
        CreateReleasedRun(store, "R-0411", "B-0412-A");
        SeedThreeStopBatch(batches);

        var recall = batches.RaiseRecall(
            "B-0412-A",
            new RecallCreateRequest { Reason = "Coliform after release" },
            "Auntie Akos");
        Assert.Equal("RC-0001", recall.RecallNo);
        Assert.Equal("B-0412-A", recall.BatchCode);
        Assert.Equal("2027-03-01", recall.BatchExpiryDate);
        Assert.Equal("Coliform after release", recall.Reason);
        Assert.Equal("open", recall.Status);
        Assert.Equal(489, recall.GoodBags);
        Assert.Equal("2026-12-01", recall.RaisedOn);
        Assert.Equal(FixedNow.ToString("O"), recall.RaisedAt);
        Assert.Equal("Auntie Akos", recall.RaisedBy);
        Assert.Null(recall.ClosedAt);
        Assert.Null(recall.ClosedBy);
        Assert.Equal(560, recall.CostPerGoodBagMinor);
        Assert.Equal("GHS", recall.Currency);
        Assert.Equal(273_840, recall.ValueMinor);
        Assert.Equal(459, recall.DeliveredBags);
        Assert.Equal(30, recall.DepotBags);
        Assert.Equal(0, recall.VehicleBags);
        Assert.Equal(0, recall.QuarantinedBags);
        Assert.Equal(0, recall.WastedBags);
        Assert.Equal(4, recall.PendingStops);
        Assert.Equal(0, recall.ToldStops);
        Assert.Equal(0, recall.CustomerReturns);
        Assert.Equal(459, recall.WithCustomers);
        Assert.Equal(4, recall.Custody.Count);
        Assert.Equal("Delivered to customers", recall.Custody[0].Custody);
        Assert.Equal(459, recall.Custody[0].Bags);
        Assert.Equal(257_040, recall.Custody[0].ValueMinor);
        Assert.Equal("notify the stop", recall.Custody[0].Action);
        Assert.Equal("no", recall.Custody[0].StockMovement);
        Assert.Equal("In the depot", recall.Custody[1].Custody);
        Assert.Equal(30, recall.Custody[1].Bags);
        Assert.Equal(16_800, recall.Custody[1].ValueMinor);
        Assert.Equal("quarantine", recall.Custody[1].Action);
        Assert.Equal("yes · zero delta", recall.Custody[1].StockMovement);
        Assert.Equal("On a vehicle", recall.Custody[2].Custody);
        Assert.Equal("Already quarantined", recall.Custody[3].Custody);
        Assert.Equal("—", recall.Custody[3].Action);
        Assert.Equal(2, recall.Checks.Count);
        Assert.Equal("Check · 459 + 30 = 489 good bags", recall.Checks[0].Label);
        Assert.Equal("489", recall.Checks[0].Value);
        Assert.True(recall.Checks[0].Holds);
        Assert.Equal("Check · 489 bags × 5.60 = 2,738.40", recall.Checks[1].Label);
        Assert.Equal("2,738.40", recall.Checks[1].Value);
        Assert.True(recall.Checks[1].Holds);
        Assert.Equal(recall.Custody.Sum(row => row.ValueMinor), recall.ValueMinor);

        var fetched = batches.GetRecall("rc-0001");
        Assert.Equal(recall.RecallNo, fetched.RecallNo);
        Assert.Equal(recall.ValueMinor, fetched.ValueMinor);

        var trace = batches.GetTrace("B-0412-A");
        Assert.True(trace.Recalled);
        Assert.NotNull(trace.Recall);
        Assert.Equal("RC-0001", trace.Recall!.RecallNo);
        Assert.Equal(459, trace.Recall.DeliveredBags);
        Assert.Equal(459, trace.Disposition.Delivered);
        Assert.Equal(30, trace.Disposition.Depot);
        Assert.Contains(trace.Checks, check =>
            check.Label == "Check · 0 + 0 + 459 = 459 delivered" && check.Holds);
        Assert.Equal("RC-0001", batches.ListBatches().Items[0].RecallNo);
        Assert.True(batches.ListBatches().Items[0].Recalled);

        ThrowsRefusal(
            () => batches.GetRecall("RC-9999"),
            404,
            "Recall · not found");
        ThrowsRefusal(
            () => batches.RaiseRecall(
                "B-9999",
                new RecallCreateRequest { Reason = "Coliform after release" },
                "Auntie Akos"),
            404,
            "Batch · not found");
        ThrowsRefusal(
            () => batches.RaiseRecall("B-0412-A", null, "Auntie Akos"),
            400,
            "Recall · unreadable");
        ThrowsRefusal(
            () => batches.RaiseRecall(
                "B-0412-A",
                new RecallCreateRequest { Reason = " " },
                "Auntie Akos"),
            422,
            "Recall · reason required");
        ThrowsRefusal(
            () => batches.RaiseRecall(
                "B-0412-A",
                new RecallCreateRequest { Reason = new string('x', 201) },
                "Auntie Akos"),
            422,
            "Recall · reason too long");
        ThrowsRefusal(
            () => batches.RaiseRecall(
                "B-0412-A",
                new RecallCreateRequest { Reason = "Coliform after release" },
                " "),
            422,
            "Recall · actor required");
        ThrowsRefusal(
            () => batches.RaiseRecall(
                "B-0412-A",
                new RecallCreateRequest { Reason = "Coliform after release" },
                "Auntie Akos"),
            409,
            "Recall · already raised");

        CreateReleasedRun(store, "R-0412", "B-0412-B", 62_520);
        HoldReleasedRun(store, "R-0412");
        ThrowsRefusal(
            () => batches.RaiseRecall(
                "B-0412-B",
                new RecallCreateRequest { Reason = "Customer complaint" },
                "Auntie Akos"),
            422,
            "Recall · batch not released");
        Assert.Equal(1, batches.ListBatches().Items.Count(item => item.Recalled));
    }

    [Fact]
    public void Notices_Record_Outcomes_Cover_Stops_And_Refuse_Invalid_Acts()
    {
        using var db = new SqliteTenantDatabase();
        SeedShop(db);
        SeedSpec(db);
        SeedCustomers(db);
        var store = new ProductionStore(db, () => FixedNow);
        var batches = new BatchStore(db, () => FixedNow);
        CreateReleasedRun(store, "R-0411", "B-0412-A");
        SeedThreeStopBatch(batches);
        // SeedThreeStopBatch already allocates the 30 unsold bags; the notice
        // register is the four delivered stops only.
        var recall = batches.RaiseRecall(
            "B-0412-A",
            new RecallCreateRequest { Reason = "Coliform after release" },
            "Auntie Akos");

        var notices = batches.GetNotices(recall.RecallNo);
        Assert.Equal("RC-0001", notices.RecallNo);
        Assert.Equal("B-0412-A", notices.BatchCode);
        Assert.Equal("2026-12-01", notices.AsOfDate);
        Assert.Equal(4, notices.Stops);
        Assert.Equal(459, notices.Bags);
        Assert.Equal(0, notices.Told);
        Assert.Equal(0, notices.Unreachable);
        Assert.Equal(4, notices.Pending);
        Assert.Equal(0, notices.ReturnedBags);
        Assert.Equal(0, notices.WrittenOffBags);
        Assert.Equal(4, notices.Rows.Count);
        Assert.All(notices.Rows.Where(row => row.CustomerCode == "C-014"), row =>
        {
            Assert.Equal("not yet", row.State);
            Assert.Equal("record the call", row.Action);
            Assert.Equal("0244 000 010", row.Phone);
        });
        Assert.Equal("not yet", notices.Rows.Single(row => row.CustomerCode == "C-002").State);
        Assert.Equal("record the call",
            notices.Rows.Single(row => row.CustomerCode == "C-002").Action);
        var noPhone = notices.Rows.Single(row => row.CustomerCode == "C-004");
        Assert.Null(noPhone.Phone);
        Assert.Equal("no phone", noPhone.State);
        Assert.Equal("record the visit", noPhone.Action);
        Assert.Equal("Check · 0 told + 4 pending = 4 stops", notices.Checks[0].Label);
        Assert.Equal("4", notices.Checks[0].Value);
        Assert.True(notices.Checks[0].Holds);
        Assert.Equal(
            "Check · 0 told bags + 459 pending bags = 459 delivered",
            notices.Checks[1].Label);
        Assert.Equal("459", notices.Checks[1].Value);
        Assert.True(notices.Checks[1].Holds);

        var firstStop = notices.Rows[0];
        var secondStop = notices.Rows[1];
        Assert.Equal("C-014", firstStop.CustomerCode);
        Assert.Equal("C-014", secondStop.CustomerCode);
        var told = batches.RecordNotice(
            recall.RecallNo,
            new RecallNoticeRecordRequest
            {
                StopId = firstStop.StopId,
                Outcome = "told",
                Note = "Spoke to Maame",
            },
            "Auntie Akos");
        Assert.Equal("told", told.State);
        Assert.Equal("—", told.Action);
        Assert.Equal("Auntie Akos", told.NotedBy);
        Assert.Equal("Spoke to Maame", told.Note);
        notices = batches.GetNotices(recall.RecallNo);
        Assert.Equal(2, notices.Told);
        Assert.Equal(2, notices.Pending);
        Assert.Equal(2, notices.Rows.Count(row => row.State == "told"));
        Assert.All(notices.Rows.Where(row => row.CustomerCode == "C-014"),
            row => Assert.Equal("told", row.State));

        var thirdStop = notices.Rows.Single(row => row.CustomerCode == "C-002");
        var unreachable = batches.RecordNotice(
            recall.RecallNo,
            new RecallNoticeRecordRequest
            {
                StopId = thirdStop.StopId,
                Outcome = "unreachable",
            },
            "Auntie Akos");
        Assert.Equal("unreachable", unreachable.State);
        Assert.Equal("record the call", unreachable.Action);
        notices = batches.GetNotices(recall.RecallNo);
        Assert.Equal(2, notices.Told);
        Assert.Equal(1, notices.Unreachable);
        Assert.Equal(1, notices.Pending);
        Assert.Equal("Check · 2 told + 1 unreachable + 1 pending = 4 stops",
            notices.Checks[0].Label);
        Assert.True(notices.Checks[0].Holds);
        Assert.Equal("Check · 434 told bags + 25 pending bags = 459 delivered",
            notices.Checks[1].Label);

        var returned = batches.RecordNotice(
            recall.RecallNo,
            new RecallNoticeRecordRequest
            {
                StopId = thirdStop.StopId,
                Outcome = "returned",
                Bags = 60,
                Note = "60 returned to depot",
            },
            "Auntie Akos");
        Assert.Equal("unreachable", returned.State);
        Assert.Equal(60, returned.ReturnedBags);
        Assert.Equal(0, returned.WrittenOffBags);
        var writtenOff = batches.RecordNotice(
            recall.RecallNo,
            new RecallNoticeRecordRequest
            {
                StopId = thirdStop.StopId,
                Outcome = "written_off",
                Bags = 50,
                Note = "50 not recoverable",
            },
            "Auntie Akos");
        Assert.Equal(50, writtenOff.WrittenOffBags);
        notices = batches.GetNotices(recall.RecallNo);
        Assert.Equal(60, notices.ReturnedBags);
        Assert.Equal(50, notices.WrittenOffBags);
        var afterRecovery = batches.GetRecall(recall.RecallNo);
        Assert.Equal(60, afterRecovery.CustomerReturns);
        Assert.Equal(50, afterRecovery.WrittenOff);
        Assert.Equal(459 - 110, afterRecovery.WithCustomers);
        var trace = batches.GetTrace("B-0412-A");
        Assert.Contains(trace.Checks, check =>
            check.Label == "Check · 60 + 50 + 349 = 459 delivered" && check.Holds);

        ThrowsRefusal(
            () => batches.RecordNotice(
                recall.RecallNo,
                new RecallNoticeRecordRequest
                {
                    StopId = thirdStop.StopId,
                    Outcome = "returned",
                    Bags = 1,
                },
                "Auntie Akos"),
            422,
            "Recall notice · bags exceed");
        ThrowsRefusal(
            () => batches.RecordNotice(
                recall.RecallNo,
                new RecallNoticeRecordRequest
                {
                    StopId = thirdStop.StopId,
                    Outcome = "told",
                    Bags = 1,
                    Note = new string('n', 201),
                },
                "Auntie Akos"),
            422,
            "Recall notice · note too long");
        ThrowsRefusal(
            () => batches.GetNotices("RC-9999"),
            404,
            "Recall · not found");
        ThrowsRefusal(
            () => batches.RecordNotice("RC-9999", null, "Auntie Akos"),
            404,
            "Recall · not found");
        ThrowsRefusal(
            () => batches.RecordNotice(recall.RecallNo, null, "Auntie Akos"),
            400,
            "Recall notice · unreadable");
        ThrowsRefusal(
            () => batches.RecordNotice(
                recall.RecallNo,
                new RecallNoticeRecordRequest
                {
                    StopId = thirdStop.StopId,
                    Outcome = "shouted",
                },
                "Auntie Akos"),
            422,
            "Recall notice · outcome invalid");
        ThrowsRefusal(
            () => batches.RecordNotice(
                recall.RecallNo,
                new RecallNoticeRecordRequest
                {
                    StopId = thirdStop.StopId,
                    Outcome = "told",
                    Bags = 1,
                },
                "Auntie Akos"),
            422,
            "Recall notice · bags not allowed");
        ThrowsRefusal(
            () => batches.RecordNotice(
                recall.RecallNo,
                new RecallNoticeRecordRequest
                {
                    Outcome = "told",
                },
                "Auntie Akos"),
            422,
            "Recall notice · stop required");
        ThrowsRefusal(
            () => batches.RecordNotice(
                recall.RecallNo,
                new RecallNoticeRecordRequest
                {
                    StopId = 999_999,
                    Outcome = "told",
                },
                "Auntie Akos"),
            422,
            "Recall notice · stop unknown");
        ThrowsRefusal(
            () => batches.RecordNotice(
                recall.RecallNo,
                new RecallNoticeRecordRequest
                {
                    StopId = thirdStop.StopId,
                    Outcome = "returned",
                },
                "Auntie Akos"),
            422,
            "Recall notice · bags required");
        ThrowsRefusal(
            () => batches.RecordNotice(
                recall.RecallNo,
                new RecallNoticeRecordRequest
                {
                    StopId = thirdStop.StopId,
                    Outcome = "written_off",
                    Bags = 0,
                },
                "Auntie Akos"),
            422,
            "Recall notice · bags invalid");
        ThrowsRefusal(
            () => batches.RecordNotice(
                recall.RecallNo,
                new RecallNoticeRecordRequest
                {
                    StopId = thirdStop.StopId,
                    Outcome = "bogus",
                },
                " "),
            422,
            "Recall notice · outcome invalid");
        Assert.Equal(60, batches.GetNotices(recall.RecallNo).ReturnedBags);
        Assert.Equal(50, batches.GetNotices(recall.RecallNo).WrittenOffBags);
    }

    [Fact]
    public void Recall_Rows_Value_Each_Batch_At_Its_Own_Cost_And_Carry_Wasted_When_Present()
    {
        using var db = new SqliteTenantDatabase();
        SeedShop(db);
        SeedSpec(db);
        SeedCustomers(db);
        var store = new ProductionStore(db, () => FixedNow);
        var batches = new BatchStore(db, () => FixedNow);

        CreateReleasedRun(store, "R-0411", "B-0412-A");
        SeedThreeStopBatch(batches);
        batches.RaiseRecall(
            "B-0412-A",
            new RecallCreateRequest { Reason = "Coliform after release" },
            "Auntie Akos");

        CreateReleasedRun(store, "R-0412", "B-0412-B", 62_520, "M-02", "B");
        batches.RecordAllocation(
            "B-0412-B",
            Delivered("C-014", "T-1201-B", 1, 16, "SR-1201-B08", 19_200,
                "GT-8832-22", "Kofi"),
            "Yaw Mensah");
        var recallB = batches.RaiseRecall(
            "B-0412-B",
            new RecallCreateRequest { Reason = "Customer complaint" },
            "Auntie Akos");
        Assert.Equal("RC-0002", recallB.RecallNo);
        Assert.Equal("B-0412-B", recallB.BatchCode);
        Assert.Equal(580, recallB.CostPerGoodBagMinor);
        Assert.Equal(283_620, recallB.ValueMinor);
        Assert.Equal(16, recallB.DeliveredBags);
        Assert.Equal(473, recallB.DepotBags);
        Assert.Equal(4, recallB.Custody.Count);
        Assert.Equal(473, recallB.Custody[1].Bags);
        Assert.Equal(274_340, recallB.Custody[1].ValueMinor);
        Assert.Equal("Check · 16 + 473 = 489 good bags", recallB.Checks[0].Label);
        Assert.True(recallB.Checks[0].Holds);
        Assert.Equal("Check · 489 bags × 5.80 = 2,836.20", recallB.Checks[1].Label);
        Assert.True(recallB.Checks[1].Holds);
        var traceB = batches.GetTrace("B-0412-B");
        Assert.Equal(16, traceB.Disposition.Delivered);
        Assert.Equal(0, traceB.Disposition.UnsoldReturns);
        Assert.Equal(0, traceB.Disposition.OnVehicle);
        Assert.Equal(473, traceB.Disposition.Undispatched);
        Assert.Equal(0, traceB.Disposition.Wasted);
        Assert.Equal(473, traceB.Disposition.Depot);
        Assert.Equal(489, traceB.Disposition.Delivered + traceB.Disposition.UnsoldReturns
            + traceB.Disposition.OnVehicle + traceB.Disposition.Undispatched
            + traceB.Disposition.Wasted);

        CreateReleasedRun(store, "R-0413", "B-0413-A", 52_740, "M-01", "A");
        batches.RecordAllocation(
            "B-0413-A",
            Delivered("C-014", "T-1201-D", 1, 10, "SR-1201-D01", 12_000),
            "Yaw Mensah");
        batches.RecordAllocation(
            "B-0413-A",
            Unsold("C-014", "T-1201-D", 2, 4),
            "Yaw Mensah");
        batches.RecordAllocation(
            "B-0413-A",
            new BatchAllocationCreateRequest
            {
                Kind = "on_vehicle",
                Bags = 5,
                TripNo = "T-1201-D",
                VehiclePlate = "GT-4521-24",
                RiderName = "Musah",
            },
            "Yaw Mensah");
        batches.RecordAllocation(
            "B-0413-A",
            new BatchAllocationCreateRequest
            {
                Kind = "wasted",
                Bags = 2,
                TripNo = "T-1201-D",
            },
            "Yaw Mensah");
        var traceC = batches.GetTrace("B-0413-A");
        Assert.Equal(10, traceC.Disposition.Delivered);
        Assert.Equal(4, traceC.Disposition.UnsoldReturns);
        Assert.Equal(5, traceC.Disposition.OnVehicle);
        Assert.Equal(468, traceC.Disposition.Undispatched);
        Assert.Equal(2, traceC.Disposition.Wasted);
        Assert.Equal(472, traceC.Disposition.Depot);
        Assert.Equal(489, traceC.Disposition.Delivered + traceC.Disposition.UnsoldReturns
            + traceC.Disposition.OnVehicle + traceC.Disposition.Undispatched
            + traceC.Disposition.Wasted);
        Assert.Equal(479, traceC.Disposition.Depot + traceC.Disposition.OnVehicle
            + traceC.Disposition.Wasted);

        var recallC = batches.RaiseRecall(
            "B-0413-A",
            new RecallCreateRequest { Reason = "Seal failure" },
            "Auntie Akos");
        Assert.Equal("RC-0003", recallC.RecallNo);
        Assert.Equal(5, recallC.Custody.Count);
        Assert.Equal("Wasted", recallC.Custody[4].Custody);
        Assert.Equal(2, recallC.Custody[4].Bags);
        Assert.Equal(1_120, recallC.Custody[4].ValueMinor);
        Assert.Equal("Check · 10 + 472 + 5 + 2 = 489 good bags",
            recallC.Checks[0].Label);
        Assert.True(recallC.Checks[0].Holds);
        Assert.Equal(273_840, recallC.Custody.Sum(row => row.ValueMinor));
        ThrowsRefusal(
            () => batches.RecordAllocation(
                "B-0412-B",
                new BatchAllocationCreateRequest { Kind = "wasted", Bags = 1 },
                "Yaw Mensah"),
            422,
            "Batch allocation · recalled");
        ThrowsRefusal(
            () => batches.RecordAllocation(
                "B-0413-A",
                new BatchAllocationCreateRequest { Kind = "wasted", Bags = 1 },
                "Yaw Mensah"),
            422,
            "Batch allocation · recalled");
    }

    private static void AttachInclusiveVat(SqliteTenantDatabase db)
    {
        var rates = new TaxRateStore(db, () => FixedNow);
        rates.Create(new TaxRateCreateRequest
        {
            Code = "VAT-INC",
            Name = "VAT inclusive 20%",
            LineCode = "sachet",
            Base = "line_net",
            EffectiveFrom = "2026-11-01",
            EffectiveTo = null,
            Parts = new List<TaxRatePartRequest>
            {
                new()
                {
                    Seq = 1,
                    Name = "VAT",
                    Percent = 20m,
                    AmountType = "percent",
                    Direction = "output",
                    Inclusive = true,
                    PostingKey = "2200",
                    Base = "line_net",
                },
            },
        }, "Auntie Akos");
        var products = new ProductStore(db, () => FixedNow);
        products.Update("SACHET-BAG", new ProductUpdateRequest
        {
            Name = "Sachet water · bag",
            VolumeMl = 15_000,
            ShelfLifeDays = 90,
            TaxRateCode = "VAT-INC",
        });
    }

    private static string FindFixtureJson()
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
                return File.ReadAllText(candidate);
            }
            directory = directory.Parent;
        }
        throw new InvalidOperationException("Ashaiman fixture not found.");
    }

    private static (BatchStore Batches, ProductionStore Production, int StopOne, int StopTwo)
        SeedFrameRecall(SqliteTenantDatabase db)
    {
        SeedShop(db);
        AttachInclusiveVat(db);
        SeedSpec(db);
        SeedCustomers(db);
        var production = new ProductionStore(db, () => FixedNow);
        var batches = new BatchStore(db, () => FixedNow);
        CreateReleasedRun(production, "R-0411", "B-0412-A");
        var stopOne = batches.RecordAllocation(
            "B-0412-A",
            Delivered("C-014", "T-1201-A", 1, 200, "INV-0891", 112_000),
            "Yaw Mensah");
        var stopTwo = batches.RecordAllocation(
            "B-0412-A",
            Delivered("C-002", "T-1201-A", 2, 259, "SR-1201-A02", 145_040),
            "Yaw Mensah");
        batches.RaiseRecall(
            "B-0412-A",
            new RecallCreateRequest { Reason = "Coliform after release" },
            "Auntie Akos");
        return (batches, production, (int)stopOne.Id, (int)stopTwo.Id);
    }

    [Fact]
    public void Close_And_Credit_Hold_Money_Checks_Block_Day_Close_And_Refuse_Repeat()
    {
        using var db = new SqliteTenantDatabase();
        var (batches, _, stopOne, stopTwo) = SeedFrameRecall(db);
        var fixture = new FixtureStore(db, "ashaiman", () => FixedNow);
        fixture.Load(FindFixtureJson());

        Assert.Empty(fixture.GetDayClose("2026-12-01")!.Blockers);
        ThrowsRefusal(
            () => batches.CloseRecall("RC-0001", " "),
            422,
            "Recall close · actor required");
        ThrowsRefusal(
            () => batches.CloseRecall("RC-0001", "Auntie Akos"),
            422,
            "Recall close · notice pending");
        ThrowsRefusal(
            () => batches.CreditRecall("RC-0001", "Ama Mensah"),
            409,
            "Recall credit · recall not closed");

        batches.RecordNotice("RC-0001",
            new RecallNoticeRecordRequest { StopId = stopOne, Outcome = "told" },
            "Auntie Akos");
        batches.RecordNotice("RC-0001",
            new RecallNoticeRecordRequest { StopId = stopTwo, Outcome = "told" },
            "Auntie Akos");
        ThrowsRefusal(
            () => batches.CloseRecall("RC-0001", "Auntie Akos"),
            422,
            "Recall close · bags unaccounted");
        batches.RecordNotice("RC-0001",
            new RecallNoticeRecordRequest
            {
                StopId = stopOne,
                Outcome = "returned",
                Bags = 200,
            }, "Auntie Akos");
        ThrowsRefusal(
            () => batches.CloseRecall("RC-0001", "Auntie Akos"),
            422,
            "Recall close · bags unaccounted");
        batches.RecordNotice("RC-0001",
            new RecallNoticeRecordRequest
            {
                StopId = stopTwo,
                Outcome = "returned",
                Bags = 201,
            }, "Auntie Akos");
        batches.RecordNotice("RC-0001",
            new RecallNoticeRecordRequest
            {
                StopId = stopTwo,
                Outcome = "written_off",
                Bags = 58,
            }, "Auntie Akos");

        var closed = batches.CloseRecall("RC-0001", "Auntie Akos");
        Assert.Equal("closed", closed.Status);
        Assert.Equal(FixedNow.ToString("O"), closed.ClosedAt);
        Assert.Equal("Auntie Akos", closed.ClosedBy);
        Assert.Equal(401, closed.CustomerReturns);
        Assert.Equal(58, closed.WrittenOff);
        Assert.Equal(0, closed.WithCustomers);
        Assert.Equal("notified", closed.Custody[0].Action);
        Assert.Equal("quarantined", closed.Custody[1].Action);
        Assert.Null(closed.Money);

        var blocked = fixture.GetDayClose("2026-12-01")!;
        var blocker = Assert.Single(blocked.Blockers);
        Assert.Equal("recall_credit_missing", blocker.Code);
        Assert.Equal("Recalled bags not credited", blocker.Label);
        Assert.Equal(
            "RC-0001 settled 459 bag(s) with no credit: the revenue is still " +
            "recognised on water the factory withdrew.",
            blocker.Detail);

        ThrowsRefusal(
            () => batches.CloseRecall("RC-0001", "Auntie Akos"),
            409,
            "Recall close · already closed");
        var credited = batches.CreditRecall("RC-0001", "Ama Mensah");
        Assert.Equal("closed", credited.Status);
        Assert.Equal(closed.ClosedAt, credited.ClosedAt);
        Assert.Equal(closed.ClosedBy, credited.ClosedBy);
        Assert.NotNull(credited.Money);
        var money = credited.Money!;
        Assert.Equal(2, money.Documents);
        Assert.Equal(459, money.SettledBags);
        Assert.Equal(257_040, money.GrossMinor);
        Assert.Equal(42_840, money.TaxMinor);
        Assert.Equal(145_040, money.RefundMinor);
        Assert.Equal(257_040, money.LossAtCostMinor);
        Assert.Equal("GHS", money.Currency);
        Assert.Equal(2, money.Rows.Count);

        var note = money.Rows[0];
        Assert.Equal(stopOne, note.StopId);
        Assert.Equal("credit_note", note.Kind);
        Assert.Equal("CN-RC-0001-01", note.DocNo);
        Assert.Equal(200, note.SettledBags);
        Assert.Equal(112_000, note.GrossMinor);
        Assert.Equal(18_667, note.TaxMinor);
        Assert.Equal(0, note.RefundMinor);
        Assert.Equal(112_000, note.LossAtCostMinor);
        Assert.Equal("2026-12-01", note.BusinessDate);
        Assert.Equal("Ama Mensah", note.PostedBy);

        var refund = money.Rows[1];
        Assert.Equal(stopTwo, refund.StopId);
        Assert.Equal("refund", refund.Kind);
        Assert.Equal("RF-RC-0001-02", refund.DocNo);
        Assert.Equal(259, refund.SettledBags);
        Assert.Equal(145_040, refund.GrossMinor);
        Assert.Equal(24_173, refund.TaxMinor);
        Assert.Equal(145_040, refund.RefundMinor);
        Assert.Equal(145_040, refund.LossAtCostMinor);

        var docCheck = money.Checks.Single(check =>
            check.Label == "Check · 1 credit note + 1 refund = 2 documents");
        Assert.Equal("2", docCheck.Value);
        Assert.True(docCheck.Holds);
        var partition = money.Checks.Single(check =>
            check.Label ==
            "Check · 1,120.00 credited + 1,450.40 refunded + 0.00 unrecovered = " +
            "2,570.40 settled value");
        Assert.Equal("2,570.40", partition.Value);
        Assert.True(partition.Holds);
        var loss = money.Checks.Single(check =>
            check.Label == "Check · 459 bags × 5.60 = 2,570.40 loss at cost");
        Assert.Equal("2,570.40", loss.Value);
        Assert.True(loss.Holds);

        Assert.Empty(fixture.GetDayClose("2026-12-01")!.Blockers);
        ThrowsRefusal(
            () => batches.CreditRecall("RC-0001", "Ama Mensah"),
            409,
            "Recall credit · already credited");

        var updateCredit = Assert.ThrowsAny<Exception>(() => db.Exec(
            "UPDATE production_recall_credits SET gross_minor = 1 WHERE id = 1"));
        Assert.Contains("append-only", updateCredit.Message);
        var deleteCredit = Assert.ThrowsAny<Exception>(() => db.Exec(
            "DELETE FROM production_recall_credits WHERE id = 1"));
        Assert.Contains("append-only", deleteCredit.Message);
        var updateNotice = Assert.ThrowsAny<Exception>(() => db.Exec(
            "UPDATE production_recall_notices SET outcome = 'told' WHERE id = 1"));
        Assert.Contains("append-only", updateNotice.Message);
        var deleteNotice = Assert.ThrowsAny<Exception>(() => db.Exec(
            "DELETE FROM production_recall_notices WHERE id = 1"));
        Assert.Contains("append-only", deleteNotice.Message);
    }

    [Fact]
    public void Credit_Without_Tax_Rate_Posts_One_Refund_And_Withholds_No_Zero_Tax()
    {
        using var db = new SqliteTenantDatabase();
        SeedShop(db);
        SeedSpec(db);
        SeedCustomers(db);
        var production = new ProductionStore(db, () => FixedNow);
        var batches = new BatchStore(db, () => FixedNow);
        CreateReleasedRun(production, "R-0411", "B-0412-A");
        var stop = batches.RecordAllocation(
            "B-0412-A",
            Delivered("C-003", "T-1201-A", 1, 100, "SR-1201-A01", 60_000),
            "Yaw Mensah");
        batches.RaiseRecall(
            "B-0412-A",
            new RecallCreateRequest { Reason = "Seal failure" },
            "Auntie Akos");
        batches.RecordNotice("RC-0001",
            new RecallNoticeRecordRequest { StopId = stop.Id, Outcome = "told" },
            "Auntie Akos");
        batches.RecordNotice("RC-0001",
            new RecallNoticeRecordRequest
            {
                StopId = stop.Id,
                Outcome = "returned",
                Bags = 60,
            }, "Auntie Akos");
        batches.RecordNotice("RC-0001",
            new RecallNoticeRecordRequest
            {
                StopId = stop.Id,
                Outcome = "written_off",
                Bags = 40,
            }, "Auntie Akos");
        batches.CloseRecall("RC-0001", "Auntie Akos");
        var credited = batches.CreditRecall("RC-0001", "Ama Mensah");

        var money = credited.Money!;
        var row = Assert.Single(money.Rows);
        Assert.Equal("refund", row.Kind);
        Assert.Equal("RF-RC-0001-01", row.DocNo);
        Assert.Equal(60_000, row.GrossMinor);
        Assert.Equal(0, row.TaxMinor);
        Assert.Equal(60_000, row.RefundMinor);
        Assert.Equal(56_000, row.LossAtCostMinor);
        Assert.Contains(money.Checks, check =>
            check.Label == "Check · 0 credit notes + 1 refund = 1 document"
            && check.Value == "1" && check.Holds);
        Assert.Contains(money.Checks, check =>
            check.Label ==
            "Check · 0.00 credited + 600.00 refunded + 0.00 unrecovered = " +
            "600.00 settled value"
            && check.Holds);
        Assert.Contains(money.Checks, check =>
            check.Label == "Check · 100 bags × 5.60 = 560.00 loss at cost"
            && check.Holds);
    }

    [Fact]
    public void Batch_Recall_Dtos_Serialize_CamelCase_With_Source_Generated_Context()
    {
        var allocation = new BatchAllocationResponse(
            7, "B-0412-A", "delivered", 25, "T-1201-A", 3, "C-014",
            "Maame Serwaa Provisions", "GT-4521-24", "Musah", "SR-1201-A03",
            30_000, "2026-12-01", "Yaw Mensah", "2026-12-01T12:26:00.0000000+00:00");
        var json = JsonSerializer.Serialize(
            allocation,
            ProductionJsonContext.Default.BatchAllocationResponse);
        Assert.Contains("\"batchCode\":\"B-0412-A\"", json);
        Assert.Contains("\"stopSeq\":3", json);
        Assert.Contains("\"valueMinor\":30000", json);
        var copy = JsonSerializer.Deserialize(
            json,
            ProductionJsonContext.Default.BatchAllocationResponse);
        Assert.NotNull(copy);
        Assert.Equal(25, copy!.Bags);
        Assert.Equal("C-014", copy.CustomerCode);

        var reqJson = "{\"kind\":\"on_vehicle\",\"bags\":5,\"tripNo\":\"T-1201-A\"}";
        var req = JsonSerializer.Deserialize(
            reqJson,
            ProductionJsonContext.Default.BatchAllocationCreateRequest);
        Assert.Equal("on_vehicle", req!.Kind);
        Assert.Equal(5, req.Bags);

        var recall = new RecallResponse(
            "RC-0001", "B-0412-A", "2027-03-01", "Coliform after release",
            "open", 489, "2026-12-01", "2026-12-01T12:26:00.0000000+00:00",
            "Auntie Akos", null, null, 560, "GHS", 273_840, 459, 30, 0, 0, 0,
            0, 0, 4, 0, 0, 459,
            new List<RecallCustodyRowResponse>
            {
                new("Delivered to customers", 459, 257_040, "notify the stop", "no"),
                new("In the depot", 30, 16_800, "quarantine", "yes · zero delta"),
                new("On a vehicle", 0, 0, "—", "no"),
                new("Already quarantined", 0, 0, "—", "no"),
            },
            new List<RecallCheckResponse>
            {
                new("Check · 459 + 30 + 0 + 0 = 489 good bags", "489", true),
                new("Check · 489 bags × 5.60 = 2,738.40", "2,738.40", true),
            },
            null);
        var recallJson = JsonSerializer.Serialize(
            recall,
            ProductionJsonContext.Default.RecallResponse);
        Assert.Contains("\"recallNo\":\"RC-0001\"", recallJson);
        Assert.Contains("\"valueMinor\":273840", recallJson);
        Assert.Contains("\"costPerGoodBagMinor\":560", recallJson);
        var recallCopy = JsonSerializer.Deserialize(
            recallJson,
            ProductionJsonContext.Default.RecallResponse);
        Assert.NotNull(recallCopy);
        Assert.Equal(459, recallCopy!.DeliveredBags);
        Assert.Equal(2, recallCopy.Checks.Count);

        var noticeReq = JsonSerializer.Deserialize(
            "{\"stopId\":7,\"outcome\":\"returned\",\"bags\":20,\"note\":\"20 returned\"}",
            ProductionJsonContext.Default.RecallNoticeRecordRequest);
        Assert.Equal(7, noticeReq!.StopId);
        Assert.Equal(20, noticeReq.Bags);

        var notice = new RecallNoticesResponse(
            "RC-0001", "B-0412-A", "2026-12-01", 4, 459, 2, 1, 1, 60, 50,
            new List<RecallNoticeRowResponse>
            {
                new(7, "T-1201-A", 3, "C-002", "Golden Spoon Chop Bar",
                    "0244 000 011", 110, "unreachable", "record the call", 60, 50,
                    "2026-12-01T12:26:00.0000000+00:00", "Auntie Akos", null),
            },
            new List<RecallCheckResponse>
            {
                new("Check · 2 told + 1 unreachable + 1 pending = 4 stops", "4", true),
            });
        var noticesJson = JsonSerializer.Serialize(
            notice,
            ProductionJsonContext.Default.RecallNoticesResponse);
        Assert.Contains("\"asOfDate\":\"2026-12-01\"", noticesJson);
        Assert.Contains("\"writtenOffBags\":50", noticesJson);
        Assert.Contains("\"returnedBags\":60", noticesJson);
        var noticeCopy = JsonSerializer.Deserialize(
            noticesJson,
            ProductionJsonContext.Default.RecallNoticesResponse);
        Assert.NotNull(noticeCopy);
        Assert.Single(noticeCopy!.Rows);
        Assert.Equal("unreachable", noticeCopy.Rows[0].State);
    }
}
