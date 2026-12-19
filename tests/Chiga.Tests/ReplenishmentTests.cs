using Chiga.Core;
using Xunit;

namespace Chiga.Tests;

public class ReplenishmentTests
{
    private static readonly DateTimeOffset FixedNow = new(2026, 12, 10, 9, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Film_Below_Cover_Raises_Alert_And_Po_Receipt_Clears_It()
    {
        using var db = new SqliteTenantDatabase();
        var now = FixedNow;
        TenantMigrations.ApplyPending(db, () => now);
        var stock = new StockStore(db, () => now);
        stock.CreateSupplier(new SupplierCreateRequest
        {
            Code = "SUP-FILM",
            Name = "PolyPack Ghana",
            Type = "Film supplier",
        }, "owner");
        stock.RecordGoodsReceived(GoodsReceived("GR-0001", "2026-12-01", 100), "owner");
        db.Exec(
            "INSERT INTO stock_movements(" +
            "item_kind, material, lot, unit, location, delta_quantity, on_hand_before, " +
            "on_hand_after, reason_code, ref_type, ref_no, business_date, occurred_at, " +
            "unit_cost_minor, currency, created_by, created_at) " +
            "VALUES ('material', 'LDPE film', 'FL-GR-0001', 'kg', 'depot', '-90', '100', '10', " +
            "'material_issue', 'material_issue', 'MI-0001', '2026-12-01', ?, 7200, 'GHS', " +
            "'owner', ?)",
            "2026-12-01T10:00:00Z", "2026-12-01T10:00:00Z");

        var replenishment = new ReplenishmentStore(db, () => now);
        var setting = replenishment.SetSetting(new ReplenishmentSettingRequest
        {
            Material = "film",
            ReorderPointQuantity = 0,
            CoverDays = 7,
            Unit = "kg",
        }, "owner");
        Assert.Equal(7, setting.CoverDays);
        var low = replenishment.GetDashboard("2026-12-09");
        Assert.Equal(1, low.LowCount);
        var film = low.Items.Single();
        Assert.Equal(10m, film.OnHandQuantity);
        Assert.Equal(3m, film.AverageDailyUse);
        Assert.True(film.DaysCover < 7m);
        Assert.Equal("low", film.State);
        Assert.Equal("Low", film.StateLabel);

        var ops = new OpsStore(db, () => now);
        var sweep = ops.Sweep("0 6 * * *", now);
        Assert.Contains(sweep.Rows, row =>
            row.AlertKey == "low_stock:film"
            && row.Kind == "low_stock"
            && row.KindLabel == "Low stock"
            && row.State == "open");
        Assert.Equal(1, sweep.OpenCount);

        var order = replenishment.CreateOrder(new PurchaseOrderCreateRequest
        {
            PoNo = "PO-0001",
            SupplierCode = "SUP-FILM",
            Material = "film",
            Quantity = 100,
            Unit = "kg",
            UnitCostMinor = 7200,
            Currency = "GHS",
            OrderDate = "2026-12-09",
            ExpectedDate = "2026-12-15",
            Note = "Restock film",
        }, "owner");
        Assert.Equal("draft", order.Status);
        var duplicate = Assert.Throws<ConfigurationRefusalException>(() =>
            replenishment.CreateOrder(new PurchaseOrderCreateRequest
            {
                PoNo = "PO-0001",
                SupplierCode = "SUP-FILM",
                Material = "film",
                Quantity = 100,
                Unit = "kg",
                UnitCostMinor = 7200,
                Currency = "GHS",
                OrderDate = "2026-12-09",
            }, "owner"));
        Assert.Equal(409, duplicate.Status);
        Assert.Equal("Replenishment · order exists", duplicate.State);
        var sent = replenishment.SendOrder("PO-0001", "owner");
        Assert.Equal("sent", sent.Status);
        var missingReceipt = Assert.Throws<ConfigurationRefusalException>(() =>
            replenishment.ReceiveOrder("PO-0001", new PurchaseOrderReceiveRequest
            {
                GoodsReceivedDocNo = "GR-NOPE",
            }, "owner"));
        Assert.Equal(422, missingReceipt.Status);
        Assert.Equal("Replenishment · goods received not found", missingReceipt.State);

        stock.RecordGoodsReceived(GoodsReceived("GR-0002", "2026-12-10", 100), "owner");
        var received = replenishment.ReceiveOrder("PO-0001", new PurchaseOrderReceiveRequest
        {
            GoodsReceivedDocNo = "GR-0002",
        }, "owner");
        Assert.Equal("received", received.Status);
        Assert.Equal("GR-0002", received.GoodsReceivedDocNo);
        Assert.Equal("received", replenishment.GetOrder("po-0001")!.Status);

        var covered = replenishment.GetDashboard("2026-12-10");
        Assert.Equal(0, covered.LowCount);
        Assert.Equal("covered", covered.Items.Single().State);
        Assert.Equal(110m, covered.Items.Single().OnHandQuantity);
        var cleared = ops.Sweep("0 6 * * *", now);
        Assert.Equal(0, cleared.OpenCount);
        Assert.Contains(ops.List().Rows, row =>
            row.AlertKey == "low_stock:film" && row.State == "resolved");
    }

    private static GoodsReceivedCreateRequest GoodsReceived(string docNo, string date, decimal quantity)
        => new()
        {
            DocNo = docNo,
            BusinessDate = date,
            SupplierCode = "SUP-FILM",
            DeliveryNote = "DN-" + docNo,
            ReceivedBy = "Ama Mensah",
            Location = "depot",
            Currency = "GHS",
            Lines = new List<GoodsReceivedLineCreateRequest>
            {
                new()
                {
                    MaterialCode = "film",
                    Description = "LDPE film",
                    Lot = "FL-" + docNo,
                    Quantity = quantity,
                    Unit = "kg",
                    UnitCostMinor = 7200,
                    Currency = "GHS",
                },
            },
        };
}
