using Chiga.Core;
using Microsoft.Data.Sqlite;
using Xunit;

namespace Chiga.Tests;

public class StockCountTransferTests
{
    private static readonly DateTimeOffset FixedNow = new(2026, 12, 1, 18, 50, 0, TimeSpan.Zero);

    private static StockCountCreateRequest CountRequest(
        string docNo,
        params StockCountLineCreateRequest[] lines)
        => new()
        {
            DocNo = docNo,
            BusinessDate = "2026-12-01",
            CountedBy = "Yaw Mensah",
            Location = "depot",
            Lines = lines.ToList(),
        };

    private static StockCountLineCreateRequest MaterialLine(
        string item,
        string lot,
        decimal counted,
        long? unitCost = null)
        => new()
        {
            ItemKind = "material",
            Item = item,
            Lot = lot,
            CountedQuantity = counted,
            Unit = "kg",
            UnitCostMinor = unitCost,
            Currency = "GHS",
        };

    private static StockCountLineCreateRequest FinishedLine(
        string batch,
        decimal counted)
        => new()
        {
            ItemKind = "finished",
            Item = "Finished goods",
            Lot = batch,
            CountedQuantity = counted,
            Unit = "bags",
        };

    private static void SeedStock(SqliteTenantDatabase db, StockStore stock)
    {
        var receipt = stock.RecordGoodsReceived(new GoodsReceivedCreateRequest
        {
            DocNo = "GR-0001",
            BusinessDate = "2026-12-01",
            DeliveryNote = "DN-1",
            ReceivedBy = "Yaw Mensah",
            Location = "depot",
            Currency = "GHS",
            Lines = new List<GoodsReceivedLineCreateRequest>
            {
                new()
                {
                    MaterialCode = "FILM-500",
                    Description = "Film",
                    Lot = "FL-2026-119",
                    Quantity = 32m,
                    Unit = "kg",
                    UnitCostMinor = 7200,
                    Currency = "GHS",
                },
            },
        }, "Yaw Mensah");
        Assert.Equal(230_400, receipt.TotalValueMinor);
    }

    private static void SeedFinishedBatch(SqliteTenantDatabase db)
    {
        db.Exec(
            "INSERT INTO production_batches(" +
            "batch_code, run_no, product_sku, product_name, good_bags, " +
            "cost_per_good_bag_minor, currency, expiry_date, shelf_life_days, " +
            "released_at, released_by, film_lot, created_at) " +
            "VALUES ('B-0412-B', 'R-0412', 'SACHET-BAG', 'Sachet water · bag', 489, " +
            "580, 'GHS', '2027-03-01', 90, '2026-12-01T16:00:00Z', 'Auntie Akos', " +
            "'FL-2026-119', '2026-12-01T16:00:00Z')");
        db.Exec(
            "INSERT INTO production_batch_allocations(" +
            "batch_code, kind, bags, trip_no, stop_seq, customer_code, customer_name, " +
            "vehicle_plate, rider_name, documents, value_minor, occurred_on, " +
            "created_by, created_at) VALUES ('B-0412-B', 'delivered', 16, " +
            "'T-1201-B', 1, 'C-014', 'Maame Serwaa Provisions', 'GT-4521-24', " +
            "'Musah', 'INV-0892', 19200, '2026-12-01', 'Yaw Mensah', " +
            "'2026-12-01T10:00:00Z')");
    }

    [Fact]
    public void Stock_Count_Opening_Tie_And_Append_Only_Adjustment()
    {
        using var db = new SqliteTenantDatabase();
        var stock = new StockStore(db, () => FixedNow);

        var opening = stock.RecordStockCount(CountRequest(
            "SC-0001",
            MaterialLine("Film", "FL-2026-118", 48m, 7200)), "Yaw Mensah");
        Assert.Equal("SC-0001", opening.DocNo);
        Assert.Equal("posted", opening.Status);
        Assert.Equal("store + depot", opening.Scope);
        Assert.Equal("Yaw Mensah", opening.CountedBy);
        Assert.Equal(345_600, opening.Totals.CountedValueMinor);
        Assert.Equal(0, opening.Totals.BookValueMinor);
        Assert.Equal(1, opening.Totals.VarianceLines);
        var openingCheck = opening.Checks.Single(check =>
            check.Label == "Check · count value = stock position");
        Assert.Equal("3,456.00", openingCheck.Value);
        Assert.True(openingCheck.Holds);
        Assert.Contains(opening.Checks, check =>
            check.Label == "Check · counted bags = depot finished goods"
            && check.Value == "0"
            && check.Holds);

        var duplicate = Assert.Throws<ConfigurationRefusalException>(() =>
            stock.RecordStockCount(CountRequest(
                "SC-0001",
                MaterialLine("Film", "FL-2026-118", 48m, 7200)), "Yaw Mensah"));
        Assert.Equal(409, duplicate.Status);
        Assert.Equal("Stock count · document exists", duplicate.State);

        SeedStock(db, stock);
        var tie = stock.RecordStockCount(CountRequest(
            "SC-0002",
            MaterialLine("Film", "FL-2026-118", 48m),
            MaterialLine("Film", "FL-2026-119", 32m)), "Yaw Mensah");
        Assert.Equal(2, tie.Lines.Count);
        Assert.Equal(0, tie.Totals.VarianceLines);
        Assert.Equal(576_000, tie.Totals.BookValueMinor);
        Assert.Equal(576_000, tie.Totals.CountedValueMinor);
        Assert.Equal(0, tie.Totals.VarianceValueMinor);
        Assert.Equal(2, tie.Totals.Lots);
        var tieCheck = tie.Checks.Single(check =>
            check.Label == "Check · count value = stock position");
        Assert.Equal("5,760.00", tieCheck.Value);
        Assert.True(tieCheck.Holds);
        Assert.Equal(0, db.Exec(
            "SELECT COUNT(*) AS n FROM stock_movements WHERE ref_no = 'SC-0002'")
            .Rows[0].GetInt64("n"));

        var noReason = Assert.Throws<ConfigurationRefusalException>(() =>
            stock.RecordStockCount(CountRequest(
                "SC-0003",
                MaterialLine("Film", "FL-2026-118", 47.5m),
                MaterialLine("Film", "FL-2026-119", 32m)), "Yaw Mensah"));
        Assert.Equal(422, noReason.Status);
        Assert.Equal("Stock count · reason required", noReason.State);

        var varianceRequest = CountRequest(
            "SC-0003",
            MaterialLine("Film", "FL-2026-118", 47.5m),
            MaterialLine("Film", "FL-2026-119", 32m));
        varianceRequest.Note = "Film leak during transfer";
        var variance = stock.RecordStockCount(varianceRequest, "Yaw Mensah");
        Assert.Equal(1, variance.Totals.VarianceLines);
        Assert.Equal(576_000, variance.Totals.BookValueMinor);
        Assert.Equal(572_400, variance.Totals.CountedValueMinor);
        Assert.Equal(-3_600, variance.Totals.VarianceValueMinor);
        Assert.Equal(-0.5m, variance.Lines[0].Variance);
        var mismatch = variance.Checks.Single(check =>
            check.Label == "Check · counted 5,724.00 ≠ position 5,760.00");
        Assert.Equal("(36.00)", mismatch.Value);
        Assert.False(mismatch.Holds);

        var adjustment = db.Exec(
            "SELECT delta_quantity, on_hand_before, on_hand_after, reason_code " +
            "FROM stock_movements WHERE ref_no = 'SC-0003'").Rows.Single();
        Assert.Equal("-0.5", adjustment.GetString("delta_quantity"));
        Assert.Equal("48", adjustment.GetString("on_hand_before"));
        Assert.Equal("47.5", adjustment.GetString("on_hand_after"));
        Assert.Equal("adjustment_count", adjustment.GetString("reason_code"));

        var stored = stock.GetStockCount("sc-0003");
        Assert.Equal("Film leak during transfer", stored.Note);
        Assert.Equal(1, stored.Totals.VarianceLines);
        Assert.Contains(stored.Checks, check =>
            check.Label == "Check · counted 5,724.00 ≠ position 5,760.00"
            && !check.Holds);
        Assert.Equal(3, stock.ListStockCounts("2026-12-01").Total);

        var day = stock.GetMaterialDay("2026-12-01");
        Assert.Equal(48m, day.OpeningKg);
        Assert.Equal(32m, day.ReceivedKg);
        Assert.Equal(0.5m, day.IssuedKg);
        Assert.Equal(79.5m, day.OnHandKg);
        Assert.Equal(3, day.MovementCount);
        var dayCheck = Assert.Single(day.Checks);
        Assert.Equal("Check · 48.0 + 32.0 − 0.5 = 79.5 kg", dayCheck.Label);
        Assert.True(dayCheck.Holds);

        var position = stock.GetPosition("2026-12-01");
        Assert.Equal(2, position.Rows.Count);
        Assert.Equal(572_400, position.Totals.ValueMinor);
        Assert.Equal("79.5 kg", position.Totals.OnHand);
        var raw = position.Lanes.Single(lane => lane.Key == "raw");
        Assert.Equal(572_400, raw.ValueMinor);
        Assert.True(Assert.Single(position.Checks).Holds);

        Assert.Throws<SqliteException>(() =>
            db.Exec("UPDATE stock_counts SET note = 'changed' WHERE doc_no = 'SC-0001'"));
        Assert.Throws<SqliteException>(() =>
            db.Exec("DELETE FROM stock_count_lines WHERE doc_no = 'SC-0001'"));

        var missingCost = Assert.Throws<ConfigurationRefusalException>(() =>
            stock.RecordStockCount(CountRequest(
                "SC-0004",
                MaterialLine("Film", "FL-NEW", 10m)), "Yaw Mensah"));
        Assert.Equal(422, missingCost.Status);
        Assert.Equal("Stock count · lot cost required", missingCost.State);
        var negative = Assert.Throws<ConfigurationRefusalException>(() =>
            stock.RecordStockCount(CountRequest(
                "SC-0004",
                MaterialLine("Film", "FL-2026-118", -1m)), "Yaw Mensah"));
        Assert.Equal(422, negative.Status);
        Assert.Equal("Stock count · quantity invalid", negative.State);
        var missing = Assert.Throws<ConfigurationRefusalException>(() =>
            stock.GetStockCount("SC-NOPE"));
        Assert.Equal(404, missing.Status);
        Assert.Equal("Stock count · not found", missing.State);
    }

    [Fact]
    public void Stock_Transfer_Pairs_Finished_Movements_And_Carries_Custody()
    {
        using var db = new SqliteTenantDatabase();
        var stock = new StockStore(db, () => FixedNow);
        SeedFinishedBatch(db);

        var before = stock.GetPosition("2026-12-01");
        var rowBefore = Assert.Single(before.Rows);
        Assert.Equal("Finished goods", rowBefore.Item);
        Assert.Equal("B-0412-B", rowBefore.BatchLot);
        Assert.Equal("depot", rowBefore.Custody);
        Assert.Equal(473m, rowBefore.Quantity);
        Assert.Equal(274_340, rowBefore.ValueMinor);
        Assert.Equal(473, before.Custody.DepotBags);
        Assert.Equal(0, before.Custody.QuarantineBags);
        Assert.Equal("473 bags", before.Totals.OnHand);

        var transfer = stock.RecordTransfer(new StockTransferCreateRequest
        {
            BusinessDate = "2026-12-01",
            ItemKind = "finished",
            Item = "Finished goods",
            Lot = "B-0412-B",
            FromLocation = "depot",
            ToLocation = "quarantine",
            Quantity = 30m,
            Reason = "Transfer out",
        }, "Yaw Mensah");
        Assert.Equal("ST-0001", transfer.DocNo);
        Assert.Equal("bags", transfer.Unit);
        Assert.Equal(473m, transfer.FromBefore);
        Assert.Equal(443m, transfer.FromAfter);
        Assert.Equal(0m, transfer.ToBefore);
        Assert.Equal(30m, transfer.ToAfter);
        Assert.Equal(473m, transfer.TotalBefore);
        Assert.Equal(473m, transfer.TotalAfter);
        Assert.Equal(580, transfer.UnitCostMinor);
        Assert.Equal("Transfer out", transfer.Reason);

        var movements = db.Exec(
            "SELECT location, delta_quantity, on_hand_before, on_hand_after, " +
            "reason_code, unit_cost_minor, occurred_at FROM stock_movements " +
            "WHERE ref_type = 'stock_transfer' AND ref_no = 'ST-0001' ORDER BY id").Rows;
        Assert.Equal(2, movements.Count);
        Assert.Equal("depot", movements[0].GetString("location"));
        Assert.Equal("-30", movements[0].GetString("delta_quantity"));
        Assert.Equal("473", movements[0].GetString("on_hand_before"));
        Assert.Equal("443", movements[0].GetString("on_hand_after"));
        Assert.Equal("transfer_out", movements[0].GetString("reason_code"));
        Assert.Equal("quarantine", movements[1].GetString("location"));
        Assert.Equal("30", movements[1].GetString("delta_quantity"));
        Assert.Equal("0", movements[1].GetString("on_hand_before"));
        Assert.Equal("30", movements[1].GetString("on_hand_after"));
        Assert.Equal("transfer_in", movements[1].GetString("reason_code"));
        Assert.Equal(movements[0].GetInt64("unit_cost_minor"),
            movements[1].GetInt64("unit_cost_minor"));
        Assert.Equal(movements[0].GetString("occurred_at"),
            movements[1].GetString("occurred_at"));
        Assert.Equal(0m, 473m + -30m + 30m - 473m);

        var after = stock.GetPosition("2026-12-01");
        var rowAfter = Assert.Single(after.Rows);
        Assert.Equal("depot + quarantine", rowAfter.Custody);
        Assert.Equal(473m, rowAfter.Quantity);
        Assert.Equal(274_340, rowAfter.ValueMinor);
        Assert.Equal(443, after.Custody.DepotBags);
        Assert.Equal(30, after.Custody.QuarantineBags);
        Assert.Equal(0, after.Custody.OnVehicleBags);
        Assert.Equal("473 bags", after.Totals.OnHand);
        Assert.Equal(1, after.Totals.Batches);
        Assert.True(Assert.Single(after.Checks).Holds);

        var listed = stock.ListTransfers("2026-12-01");
        Assert.Equal(1, listed.Total);
        Assert.Equal("ST-0001", listed.Items[0].DocNo);

        var count = stock.RecordStockCount(CountRequest(
            "SC-0002",
            FinishedLine("B-0412-B", 443m)), "Yaw Mensah");
        Assert.Equal(443m, count.Lines[0].BookQuantity);
        Assert.Equal(0m, count.Lines[0].Variance);
        Assert.Equal(443m, count.Totals.CountedBags);
        Assert.Equal(1, count.Totals.Batches);

        var shortage = Assert.Throws<ConfigurationRefusalException>(() =>
            stock.RecordTransfer(new StockTransferCreateRequest
            {
                BusinessDate = "2026-12-01",
                ItemKind = "finished",
                Lot = "B-0412-B",
                FromLocation = "depot",
                ToLocation = "quarantine",
                Quantity = 444m,
            }, "Yaw Mensah"));
        Assert.Equal(422, shortage.Status);
        Assert.Equal("Stock transfer · insufficient stock", shortage.State);
        Assert.Equal(1, stock.ListTransfers().Total);

        var same = Assert.Throws<ConfigurationRefusalException>(() =>
            stock.RecordTransfer(new StockTransferCreateRequest
            {
                BusinessDate = "2026-12-01",
                ItemKind = "finished",
                Lot = "B-0412-B",
                FromLocation = "depot",
                ToLocation = "depot",
                Quantity = 1m,
            }, "Yaw Mensah"));
        Assert.Equal(422, same.Status);
        Assert.Equal("Stock transfer · locations invalid", same.State);
        var badLocation = Assert.Throws<ConfigurationRefusalException>(() =>
            stock.RecordTransfer(new StockTransferCreateRequest
            {
                BusinessDate = "2026-12-01",
                ItemKind = "finished",
                Lot = "B-0412-B",
                FromLocation = "depot",
                ToLocation = "van",
                Quantity = 1m,
            }, "Yaw Mensah"));
        Assert.Equal(422, badLocation.Status);
        Assert.Equal("Stock transfer · location invalid", badLocation.State);
        var badBatch = Assert.Throws<ConfigurationRefusalException>(() =>
            stock.RecordTransfer(new StockTransferCreateRequest
            {
                BusinessDate = "2026-12-01",
                ItemKind = "finished",
                Lot = "B-NOPE",
                FromLocation = "depot",
                ToLocation = "quarantine",
                Quantity = 1m,
            }, "Yaw Mensah"));
        Assert.Equal(422, badBatch.Status);
        Assert.Equal("Stock transfer · batch not found", badBatch.State);

        Assert.Throws<SqliteException>(() =>
            db.Exec("UPDATE stock_transfers SET reason = 'changed' WHERE doc_no = 'ST-0001'"));
        Assert.Throws<SqliteException>(() =>
            db.Exec("DELETE FROM stock_transfers WHERE doc_no = 'ST-0001'"));
    }

    [Fact]
    public void Stock_Transfer_Material_Pairs_Legs_Without_Material_Day_Double_Count()
    {
        using var db = new SqliteTenantDatabase();
        var stock = new StockStore(db, () => FixedNow);
        stock.RecordGoodsReceived(new GoodsReceivedCreateRequest
        {
            DocNo = "GR-0001",
            BusinessDate = "2026-12-01",
            DeliveryNote = "DN-1",
            ReceivedBy = "Yaw Mensah",
            Location = "depot",
            Currency = "GHS",
            Lines = new List<GoodsReceivedLineCreateRequest>
            {
                new()
                {
                    MaterialCode = "FILM-500",
                    Description = "Film",
                    Lot = "FL-2026-200",
                    Quantity = 10m,
                    Unit = "kg",
                    UnitCostMinor = 7200,
                    Currency = "GHS",
                },
            },
        }, "Yaw Mensah");

        var transfer = stock.RecordTransfer(new StockTransferCreateRequest
        {
            BusinessDate = "2026-12-01",
            ItemKind = "material",
            Item = "Film",
            Lot = "FL-2026-200",
            FromLocation = "depot",
            ToLocation = "quarantine",
            Quantity = 4m,
            Reason = "Move to quarantine",
        }, "Yaw Mensah");
        Assert.Equal(10m, transfer.FromBefore);
        Assert.Equal(6m, transfer.FromAfter);
        Assert.Equal(0m, transfer.ToBefore);
        Assert.Equal(4m, transfer.ToAfter);
        Assert.Equal(10m, transfer.TotalBefore);
        Assert.Equal(10m, transfer.TotalAfter);
        Assert.Equal("kg", transfer.Unit);
        Assert.Equal(7200, transfer.UnitCostMinor);

        var day = stock.GetMaterialDay("2026-12-01");
        Assert.Equal(0m, day.OpeningKg);
        Assert.Equal(10m, day.ReceivedKg);
        Assert.Equal(0m, day.IssuedKg);
        Assert.Equal(10m, day.OnHandKg);
        Assert.Equal(1, day.MovementCount);
        Assert.True(Assert.Single(day.Checks).Holds);

        var position = stock.GetPosition("2026-12-01");
        var row = Assert.Single(position.Rows);
        Assert.Equal(10m, row.Quantity);
        Assert.Equal(72_000, row.ValueMinor);
        Assert.Equal(72_000, position.Totals.ValueMinor);
        Assert.Equal("10.0 kg", position.Totals.OnHand);

        var shortage = Assert.Throws<ConfigurationRefusalException>(() =>
            stock.RecordTransfer(new StockTransferCreateRequest
            {
                BusinessDate = "2026-12-01",
                ItemKind = "material",
                Item = "Film",
                Lot = "FL-2026-200",
                FromLocation = "depot",
                ToLocation = "quarantine",
                Quantity = 7m,
            }, "Yaw Mensah"));
        Assert.Equal(422, shortage.Status);
        Assert.Equal("Stock transfer · insufficient stock", shortage.State);

        var back = stock.RecordTransfer(new StockTransferCreateRequest
        {
            BusinessDate = "2026-12-01",
            ItemKind = "material",
            Item = "Film",
            Lot = "FL-2026-200",
            FromLocation = "quarantine",
            ToLocation = "depot",
            Quantity = 4m,
        }, "Yaw Mensah");
        Assert.Equal("ST-0002", back.DocNo);
        Assert.Equal(4m, back.FromBefore);
        Assert.Equal(0m, back.FromAfter);
        Assert.Equal(6m, back.ToBefore);
        Assert.Equal(10m, back.ToAfter);
        Assert.Equal(10m, back.TotalBefore);
        Assert.Equal(10m, back.TotalAfter);

        var paired = db.Exec(
            "SELECT ref_no, COUNT(*) AS legs, SUM(CAST(delta_quantity AS REAL)) AS net " +
            "FROM stock_movements WHERE ref_type = 'stock_transfer' " +
            "GROUP BY ref_no ORDER BY ref_no").Rows;
        Assert.Equal(2, paired.Count);
        foreach (var rowPair in paired)
        {
            Assert.Equal(2, rowPair.GetInt64("legs"));
            Assert.Equal(0, rowPair.GetDouble("net"));
        }
    }
}
