using System.Text.Json;
using Chiga.Core;
using Microsoft.Data.Sqlite;
using Xunit;

namespace Chiga.Tests;

public class StockLedgerTests
{
    private static readonly DateTimeOffset FixedNow = new(2026, 12, 1, 9, 0, 0, TimeSpan.Zero);

    private static void SeedShop(SqliteTenantDatabase db)
    {
        new ProductLineStore(db, () => FixedNow).Create(new ProductLineCreateRequest
        {
            Code = "sachet",
            AtomicUnit = "bag",
            UnitsPerSellable = 30,
            UnitVolumeMl = 500,
            Returnable = false,
        });
        new ProductStore(db, () => FixedNow).Create(new ProductCreateRequest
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

    private static GoodsReceivedCreateRequest ReceiptRequest(
        string docNo = "GR-1201-01",
        string lot = "FL-2026-118",
        decimal quantity = 32m,
        string location = "depot")
        => new()
        {
            DocNo = docNo,
            BusinessDate = "2026-12-01",
            SupplierCode = "SUP-001",
            DeliveryNote = "DN-7781",
            BillRef = "VFL-1201",
            ReceivedBy = "Kofi Owusu",
            Location = location,
            Currency = "GHS",
            Note = "December film delivery",
            Lines = new List<GoodsReceivedLineCreateRequest>
            {
                new()
                {
                    MaterialCode = "FILM-500",
                    Description = "Film",
                    Lot = lot,
                    Quantity = quantity,
                    Unit = "kg",
                    UnitCostMinor = 7200,
                    Currency = "GHS",
                },
            },
        };

    private static SupplierBillCreateRequest BillRequest(
        string docNo = "BILL-1201-01",
        string supplierCode = "SUP-001",
        string? goodsReceivedDoc = "GR-1201-01")
        => new()
        {
            DocNo = docNo,
            SupplierCode = supplierCode,
            SupplierInvoiceNo = "INV-0042",
            GoodsReceivedDocNo = goodsReceivedDoc,
            Description = "LDPE film · December",
            IssuedDate = "2026-12-02",
            DueDate = "2026-12-16",
            Basis = "actual",
            Currency = "GHS",
            Reference = "VFL-1201",
            Note = "Matched to GR-1201-01",
            Lines = new List<SupplierBillLineCreateRequest>
            {
                new()
                {
                    Item = "Film",
                    CostKind = "material",
                    Lot = "FL-2026-118",
                    Quantity = 32m,
                    Unit = "kg",
                    UnitPriceMinor = 7200,
                    TaxMinor = 0,
                    Currency = "GHS",
                },
            },
        };

    private static void CreateRunAndIssue(
        SqliteTenantDatabase db,
        decimal issued = 31m,
        long suppliedCost = 1,
        string docNo = "MI-1201-1")
    {
        var store = new ProductionStore(db, () => FixedNow);
        store.CreateRun(new ProductionRunCreateRequest
        {
            RunNo = "R-1201",
            BatchCode = "B-1201-A",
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
        }, "Yaw Mensah");
        store.RecordMaterialIssue("R-1201", new MaterialIssueCreateRequest
        {
            DocNo = docNo,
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
                    IssuedQuantity = issued,
                    ConsumedQuantity = issued,
                    ReturnedQuantity = 0m,
                    UnitCostMinor = suppliedCost,
                },
            },
        }, "Yaw Mensah");
    }

    [Fact]
    public void Goods_Received_Issue_And_Bill_Keep_Lot_Cost_And_Store_Parity()
    {
        using var db = new SqliteTenantDatabase();
        SeedShop(db);
        var stock = new StockStore(db, () => FixedNow);

        var supplier = stock.CreateSupplier(new SupplierCreateRequest
        {
            Code = "sup-001",
            Name = "Voltic Films Ltd",
            Type = "Film supplier",
        }, "Ama Mensah");
        Assert.Equal("SUP-001", supplier.Code);
        Assert.Equal("Voltic Films Ltd", supplier.Name);
        Assert.True(supplier.Active);
        Assert.Equal(1, stock.ListSuppliers().Total);

        var receipt = stock.RecordGoodsReceived(ReceiptRequest(), "Kofi Owusu");
        Assert.Equal("GR-1201-01", receipt.DocNo);
        Assert.Equal("2026-12-01", receipt.BusinessDate);
        Assert.Equal("SUP-001", receipt.SupplierCode);
        Assert.Equal("Voltic Films Ltd", receipt.SupplierName);
        Assert.Equal("posted", receipt.Status);
        Assert.Equal(1, receipt.LinesCount);
        Assert.Equal(32m, receipt.TotalQuantity);
        Assert.Equal(230_400, receipt.TotalValueMinor);
        Assert.Equal("GHS", receipt.Currency);
        var line = Assert.Single(receipt.Lines);
        Assert.Equal("FILM-500", line.MaterialCode);
        Assert.Equal("FL-2026-118", line.Lot);
        Assert.Equal(230_400, line.ValueMinor);
        Assert.Contains(receipt.Checks, check => check.Label == "Check · 32.0 kg × 72.00"
            && check.Value == "2,304.00"
            && check.Holds);
        Assert.Contains(receipt.Checks, check =>
            check.Label == "Check · delivery value = VFL-1201" && !check.Holds);
        Assert.Equal(1, stock.ListGoodsReceived("2026-12-01").Total);
        Assert.Single(stock.GetGoodsReceived("gr-1201-01").Lines);

        var dayBeforeIssue = stock.GetMaterialDay("2026-12-01");
        Assert.Equal(0m, dayBeforeIssue.OpeningKg);
        Assert.Equal(32m, dayBeforeIssue.ReceivedKg);
        Assert.Equal(0m, dayBeforeIssue.IssuedKg);
        Assert.Equal(32m, dayBeforeIssue.OnHandKg);
        Assert.Equal(230_400, dayBeforeIssue.ReceivedMinor);
        Assert.Equal(1, dayBeforeIssue.MovementCount);
        Assert.True(Assert.Single(dayBeforeIssue.Checks).Holds);
        var receiptRow = Assert.Single(dayBeforeIssue.Rows);
        Assert.Equal("GR-1201-01", receiptRow.Document);
        Assert.Equal("goods_received", receiptRow.RefType);
        Assert.Equal("Film", receiptRow.Material);
        Assert.Equal("FL-2026-118", receiptRow.Lot);
        Assert.Equal(32m, receiptRow.Received);
        Assert.Equal(0m, receiptRow.Issued);
        Assert.Equal("VFL-1201", receiptRow.Bill);
        Assert.Equal(32m, receiptRow.OnHandAfter);

        CreateRunAndIssue(db);
        var issue = stock.GetMaterialIssue("MI-1201-1");
        Assert.Equal("R-1201", issue.RunNo);
        Assert.Equal("depot", issue.FromLocation);
        Assert.Equal("production:M-01", issue.ToLocation);
        Assert.Equal(223_200, issue.TotalValueMinor);
        Assert.Equal(31m, issue.TotalIssuedQuantity);
        Assert.Equal(31m, issue.TotalConsumedQuantity);
        Assert.Equal(0m, issue.TotalWipQuantity);
        var issueCheck = Assert.Single(issue.Checks);
        Assert.Equal("Check · issued = consumed + returned + wip", issueCheck.Label);
        Assert.Equal("31.0 kg", issueCheck.Value);
        Assert.True(issueCheck.Holds);
        var issueLine = Assert.Single(issue.Lines);
        Assert.Equal(7200, issueLine.UnitCostMinor);
        Assert.Equal(223_200, issueLine.ValueMinor);
        Assert.Equal(1, stock.ListMaterialIssues("R-1201").Total);
        Assert.Single(stock.GetMaterialIssue("MI-1201-1").Lines);

        var day = stock.GetMaterialDay("2026-12-01");
        Assert.Equal(32m, day.ReceivedKg);
        Assert.Equal(31m, day.IssuedKg);
        Assert.Equal(1m, day.OnHandKg);
        Assert.Equal(230_400, day.ReceivedMinor);
        Assert.Equal(223_200, day.IssuedMinor);
        Assert.Equal(7_200, day.OnHandMinor);
        Assert.Equal(2, day.MovementCount);
        Assert.Equal(1, day.Rows.Count(row => row.Document == "MI-1201-1"));
        Assert.DoesNotContain(day.Rows, row =>
            row.RefType == "issue_to_production" || row.RefType == "consumed_in_production");
        var dayCheck = Assert.Single(day.Checks);
        Assert.Equal("Check · 0.0 + 32.0 − 31.0 = 1.0 kg", dayCheck.Label);
        Assert.Equal("1.0 kg", dayCheck.Value);
        Assert.True(dayCheck.Holds);
        var issueRow = day.Rows.Single(row => row.Document == "MI-1201-1");
        Assert.Equal("material_issue", issueRow.RefType);
        Assert.Equal(0m, issueRow.Received);
        Assert.Equal(31m, issueRow.Issued);
        Assert.Equal(223_200, issueRow.ValueMinor);
        Assert.Equal(1m, issueRow.OnHandAfter);

        var movementCounts = db.Exec(
            "SELECT location, COUNT(*) AS n FROM stock_movements " +
            "WHERE ref_no = 'MI-1201-1' GROUP BY location ORDER BY location").Rows;
        Assert.Equal(2, movementCounts.Count);
        Assert.Contains(movementCounts, row =>
            row.GetString("location") == "depot" && row.GetInt64("n") == 1);
        Assert.Contains(movementCounts, row =>
            row.GetString("location") == "production:m-01" && row.GetInt64("n") == 2);

        var bill = stock.RecordBill(BillRequest(), "Ama Mensah");
        Assert.Equal("BILL-1201-01", bill.DocNo);
        Assert.Equal("SUP-001", bill.SupplierCode);
        Assert.Equal("Voltic Films Ltd", bill.SupplierName);
        Assert.Equal("GR-1201-01", bill.GoodsReceivedDocNo);
        Assert.Equal("actual", bill.Basis);
        Assert.Equal(230_400, bill.NetMinor);
        Assert.Equal(0, bill.TaxMinor);
        Assert.Equal(230_400, bill.TotalMinor);
        Assert.Equal("open", bill.Status);
        Assert.Equal(1, stock.ListBills("sup-001").Total);

        var document = stock.GetBillDocument("BILL-1201-01");
        var evidence = Assert.Single(document.Lots);
        Assert.Equal("FL-2026-118", evidence.Lot);
        Assert.Equal(32m, evidence.Received);
        Assert.Equal(31m, evidence.Issued);
        Assert.Equal(1m, evidence.OnHand);
        Assert.Equal(7200, evidence.UnitCostMinor);
        Assert.Equal(32m, evidence.BilledQuantity);
        Assert.True(evidence.Balances);
        Assert.True(evidence.CoveredByBill);
        var billCheck = Assert.Single(document.Checks);
        Assert.Equal("Check · issued + on hand = received", billCheck.Label);
        Assert.Equal("1", billCheck.Value);
        Assert.True(billCheck.Holds);

        var linkedReceipt = stock.GetGoodsReceived("GR-1201-01");
        Assert.Contains(linkedReceipt.Checks, check =>
            check.Label == "Check · delivery value = VFL-1201"
            && check.Value == "2,304.00"
            && check.Holds);
        Assert.Contains(linkedReceipt.Checks, check =>
            check.Label == "Check · 0.0 + 32.0 − 31.0 kg issued"
            && check.Value == "1.0 kg on hand"
            && check.Holds);

        var position = stock.GetPosition("2026-12-01");
        var rawLane = position.Lanes.Single(lane => lane.Key == "raw");
        Assert.True(rawLane.Live);
        Assert.Equal(7_200, rawLane.ValueMinor);
        Assert.Equal("film 1.0 kg in 1 lot at 72.00/kg", rawLane.Basis);
        Assert.Equal(0, position.Lanes.Single(lane => lane.Key == "wip").ValueMinor);
        var rawRow = Assert.Single(position.Rows);
        Assert.Equal("Film", rawRow.Item);
        Assert.Equal("FL-2026-118", rawRow.BatchLot);
        Assert.Equal("store", rawRow.Custody);
        Assert.Equal(1m, rawRow.Quantity);
        Assert.Equal("kg", rawRow.Unit);
        Assert.Equal(7200, rawRow.UnitCostMinor);
        Assert.Equal(7_200, rawRow.ValueMinor);
        Assert.Equal(7_200, position.Totals.ValueMinor);
        Assert.Equal(1, position.Totals.Lots);
        Assert.Equal("1.0 kg", position.Totals.OnHand);
        Assert.True(Assert.Single(position.Checks).Holds);

        var yesterday = stock.GetPosition("2026-11-30");
        Assert.Empty(yesterday.Rows);
        Assert.Equal(0, yesterday.Totals.ValueMinor);
        Assert.True(Assert.Single(yesterday.Checks).Holds);

        var json = JsonSerializer.Serialize(position, StockJsonContext.Default.StockPositionResponse);
        Assert.Contains("\"unitCostMinor\":7200", json);
        Assert.Contains("\"valueMinor\":7200", json);
        var receiptJson = JsonSerializer.Serialize(
            receipt,
            StockJsonContext.Default.GoodsReceivedResponse);
        Assert.Contains("\"totalValueMinor\":230400", receiptJson);
    }

    [Fact]
    public void Goods_Received_Issue_And_Bill_Refuse_Bad_Input_And_Negative_Stock()
    {
        using var db = new SqliteTenantDatabase();
        SeedShop(db);
        var stock = new StockStore(db, () => FixedNow);

        var blankSupplier = Assert.Throws<ConfigurationRefusalException>(() =>
            stock.CreateSupplier(new SupplierCreateRequest(), "Ama"));
        Assert.Equal(422, blankSupplier.Status);
        Assert.Equal("Supplier · code required", blankSupplier.State);

        stock.CreateSupplier(new SupplierCreateRequest
        {
            Code = "SUP-001",
            Name = "Voltic Films Ltd",
            Type = "Film supplier",
        }, "Ama");
        var duplicateSupplier = Assert.Throws<ConfigurationRefusalException>(() =>
            stock.CreateSupplier(new SupplierCreateRequest
            {
                Code = "sup-001",
                Name = "Other",
                Type = "Film supplier",
            }, "Ama"));
        Assert.Equal(409, duplicateSupplier.Status);
        Assert.Equal("Supplier · code exists", duplicateSupplier.State);

        var badReceipt = ReceiptRequest();
        badReceipt.SupplierCode = "NOPE";
        var missingSupplier = Assert.Throws<ConfigurationRefusalException>(() =>
            stock.RecordGoodsReceived(badReceipt, "Kofi"));
        Assert.Equal(422, missingSupplier.Status);
        Assert.Equal("Goods received · supplier not found", missingSupplier.State);

        var zeroReceipt = ReceiptRequest();
        zeroReceipt.Lines![0].Quantity = 0m;
        var zeroQty = Assert.Throws<ConfigurationRefusalException>(() =>
            stock.RecordGoodsReceived(zeroReceipt, "Kofi"));
        Assert.Equal(422, zeroQty.Status);
        Assert.Equal("Goods received · quantity invalid", zeroQty.State);

        var badLocation = ReceiptRequest();
        badLocation.Location = "van";
        var badLocationRefused = Assert.Throws<ConfigurationRefusalException>(() =>
            stock.RecordGoodsReceived(badLocation, "Kofi"));
        Assert.Equal(422, badLocationRefused.Status);
        Assert.Equal("Goods received · location invalid", badLocationRefused.State);

        stock.RecordGoodsReceived(ReceiptRequest(), "Kofi Owusu");
        var duplicateReceipt = Assert.Throws<ConfigurationRefusalException>(() =>
            stock.RecordGoodsReceived(ReceiptRequest(), "Kofi Owusu"));
        Assert.Equal(409, duplicateReceipt.Status);
        Assert.Equal("Goods received · document exists", duplicateReceipt.State);

        var missingReceipt = Assert.Throws<ConfigurationRefusalException>(() =>
            stock.GetGoodsReceived("GR-NOPE"));
        Assert.Equal(404, missingReceipt.Status);
        Assert.Equal("Goods received · not found", missingReceipt.State);

        CreateRunAndIssue(db, issued: 31m);
        var shortage = Assert.Throws<ConfigurationRefusalException>(() =>
            new ProductionStore(db, () => FixedNow).RecordMaterialIssue(
                "R-1201",
                new MaterialIssueCreateRequest
                {
                    DocNo = "MI-1201-2",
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
                            IssuedQuantity = 2m,
                            ConsumedQuantity = 2m,
                            ReturnedQuantity = 0m,
                            UnitCostMinor = 7200,
                        },
                    },
                },
                "Yaw Mensah"));
        Assert.Equal(422, shortage.Status);
        Assert.Equal("Material issue · insufficient stock", shortage.State);

        var missingIssue = Assert.Throws<ConfigurationRefusalException>(() =>
            stock.GetMaterialIssue("MI-NOPE"));
        Assert.Equal(404, missingIssue.Status);
        Assert.Equal("Stock issue · not found", missingIssue.State);

        var unknownBillSupplier = BillRequest(supplierCode: "NOPE");
        var billSupplier = Assert.Throws<ConfigurationRefusalException>(() =>
            stock.RecordBill(unknownBillSupplier, "Ama"));
        Assert.Equal(422, billSupplier.Status);
        Assert.Equal("Supplier bill · supplier not found", billSupplier.State);

        var unknownReceiptBill = BillRequest(goodsReceivedDoc: "GR-NOPE");
        var billReceipt = Assert.Throws<ConfigurationRefusalException>(() =>
            stock.RecordBill(unknownReceiptBill, "Ama"));
        Assert.Equal(422, billReceipt.Status);
        Assert.Equal("Supplier bill · goods received not found", billReceipt.State);

        stock.CreateSupplier(new SupplierCreateRequest
        {
            Code = "SUP-002",
            Name = "Other Films",
            Type = "Film supplier",
        }, "Ama");
        var mismatchBill = BillRequest(supplierCode: "SUP-002");
        var billMismatch = Assert.Throws<ConfigurationRefusalException>(() =>
            stock.RecordBill(mismatchBill, "Ama"));
        Assert.Equal(422, billMismatch.Status);
        Assert.Equal("Supplier bill · supplier mismatch", billMismatch.State);

        var dueBeforeIssue = BillRequest();
        dueBeforeIssue.DueDate = "2026-11-30";
        var dueRefused = Assert.Throws<ConfigurationRefusalException>(() =>
            stock.RecordBill(dueBeforeIssue, "Ama"));
        Assert.Equal(422, dueRefused.Status);
        Assert.Equal("Supplier bill · due before issue", dueRefused.State);

        var badBasis = BillRequest();
        badBasis.Basis = "guess";
        var basisRefused = Assert.Throws<ConfigurationRefusalException>(() =>
            stock.RecordBill(badBasis, "Ama"));
        Assert.Equal(422, basisRefused.Status);
        Assert.Equal("Supplier bill · basis invalid", basisRefused.State);

        stock.RecordBill(BillRequest(), "Ama");
        var duplicateBill = Assert.Throws<ConfigurationRefusalException>(() =>
            stock.RecordBill(BillRequest(), "Ama"));
        Assert.Equal(409, duplicateBill.Status);
        Assert.Equal("Supplier bill · document exists", duplicateBill.State);

        var missingBill = Assert.Throws<ConfigurationRefusalException>(() =>
            stock.GetBillDocument("BILL-NOPE"));
        Assert.Equal(404, missingBill.Status);
        Assert.Equal("Supplier bill · not found", missingBill.State);

        Assert.Throws<SqliteException>(() =>
            db.Exec("UPDATE stock_movements SET delta_quantity = '99' WHERE id = 1"));
        Assert.Throws<SqliteException>(() =>
            db.Exec("DELETE FROM stock_movements WHERE id = 1"));
    }
}
