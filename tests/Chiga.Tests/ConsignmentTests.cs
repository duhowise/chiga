using Chiga.Core;
using Xunit;

namespace Chiga.Tests;

public class ConsignmentTests
{
    private static readonly DateTimeOffset FixedNow = new(2026, 12, 20, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Consignment_Stays_Owned_Until_Settled_And_Never_Enters_Receivables()
    {
        using var db = new SqliteTenantDatabase();
        var now = FixedNow;
        var at = now.ToString("O");
        TenantMigrations.ApplyPending(db, () => now);
        SeedBatch(db, at);
        new ProductLineStore(db, () => now).Create(new ProductLineCreateRequest
        {
            Code = "sachet",
            AtomicUnit = "bag",
            UnitsPerSellable = 30,
            UnitVolumeMl = 500,
            Returnable = false,
        });
        new ProductStore(db, () => now).Create(new ProductCreateRequest
        {
            LineCode = "sachet",
            Sku = "SACHET-BAG",
            Name = "Sachet water · bag",
            VolumeMl = 15000,
            ShelfLifeDays = 90,
        });

        var store = new ConsignmentStore(db, () => now);
        var send = store.Send(new ConsignmentSendRequest
        {
            BusinessDate = "2026-12-01",
            CustomerCode = "C-CONS",
            CustomerName = "Adenta Distributor",
            ProductSku = "SACHET-BAG",
            BatchCode = "B-CONS-01",
            Quantity = 20,
            UnitPriceMinor = 1_200,
            SettlementDueDays = 9,
            Evidence = "consignment note 01",
        }, "owner");
        Assert.Equal("CON-0001", send.ConsignmentNo);
        Assert.Equal("open", send.Status);
        Assert.Equal(20, send.QuantityOutstanding);

        var stock = new StockStore(db, () => now).GetPosition("2026-12-01");
        var row = stock.Rows.Single(item => item.BatchLot == "B-CONS-01");
        Assert.Equal(100, row.Quantity);
        Assert.Equal(20, stock.Custody.ConsignmentBags);
        Assert.Equal(80, stock.Custody.DepotBags);
        Assert.Equal(0, new ReceivablesStore(db, () => now)
            .GetDebtors("2026-12-01", null, null).TotalOwedMinor);

        var settled = store.Settle("CON-0001", new ConsignmentSettleRequest
        {
            BusinessDate = "2026-12-06",
            Quantity = 6,
            Evidence = "6 bags sold",
        }, "owner");
        Assert.Equal("CON-0001-S1", settled.InvoiceDocNo);
        Assert.Equal(7_200, settled.TotalMinor);
        Assert.Equal(14, settled.Consignment.QuantityOutstanding);
        var debtors = new ReceivablesStore(db, () => now).GetDebtors("2026-12-06", null, null);
        Assert.Equal(7_200, debtors.TotalOwedMinor);
        Assert.Contains(debtors.Rows, item => item.CustomerCode == "C-CONS");

        var returned = store.Return("CON-0001", new ConsignmentReturnRequest
        {
            BusinessDate = "2026-12-08",
            Quantity = 4,
            Evidence = "4 unsold returned",
        }, "owner");
        Assert.Equal(10, returned.QuantityOutstanding);
        Assert.Equal("part-settled", returned.Status);
        Assert.Equal(7_200, new ReceivablesStore(db, () => now)
            .GetDebtors("2026-12-08", null, null).TotalOwedMinor);
        var afterReturn = new StockStore(db, () => now).GetPosition("2026-12-08");
        Assert.Equal(94, afterReturn.Rows.Single(item => item.BatchLot == "B-CONS-01").Quantity);
        Assert.Equal(10, afterReturn.Custody.ConsignmentBags);
        Assert.Equal(84, afterReturn.Custody.DepotBags);

        var aging = store.GetAging("2026-12-20", "C-CONS");
        Assert.Equal(10, aging.TotalQuantity);
        Assert.Equal(12_000, aging.TotalValueMinor);
        var agingRow = aging.Rows.Single();
        Assert.Equal("1-30", agingRow.Bucket);
        Assert.Equal(10, agingRow.DaysOutstanding);

        var tooMany = Assert.Throws<ConfigurationRefusalException>(() =>
            store.Return("CON-0001", new ConsignmentReturnRequest
            {
                BusinessDate = "2026-12-09",
                Quantity = 11,
                Evidence = "more than outstanding",
            }, "owner"));
        Assert.Equal(422, tooMany.Status);
        Assert.Equal("Consignment · quantity exceeds custody", tooMany.State);

        var trial = new ReportingStore(db, () => now).GetTrialBalance("2026-12-20", null);
        Assert.Equal(0, trial.DifferenceMinor);
        Assert.Equal(7_200, Balance(trial, "12" + "00"));
        Assert.Equal(56_400, Balance(trial, "13" + "00"));
        Assert.Equal(-7_200, Balance(trial, "40" + "00"));
        Assert.Equal(3_600, Balance(trial, "50" + "00"));
        var statements = new ReportingStore(db, () => now).GetStatements("2026-12-20", null);
        Assert.Equal(3_600, statements.NetMinor);
        Assert.True(statements.BalanceSheetBalanced);
    }

    private static long Balance(TrialBalanceResponse trial, string code)
        => trial.Rows.Single(row => row.Code == code).ClosingMinor;

    private static void SeedBatch(SqliteTenantDatabase db, string at)
    {
        db.Exec(
            "INSERT INTO production_runs(" +
            "run_no, batch_code, business_date, machine, shift, operator_name, product_sku, " +
            "product_name, shelf_life_days, expiry_date, water_source, water_drawn_litres, " +
            "bags_produced, bags_rejected, status, submitted_at, created_by, created_at) " +
            "VALUES ('R-CONS-01', 'B-CONS-01', '2026-12-01', 'M-01', 'A', 'Yaw Mensah', " +
            "'SACHET-BAG', 'Sachet water · bag', 90, '2027-03-01', 'borehole', '1000', " +
            "100, 0, 'released', ?, 'Yaw Mensah', ?)",
            at, at);
        db.Exec(
            "INSERT INTO production_run_cost_lines(" +
            "run_no, seq, kind, quantity, unit, rate_minor, amount_minor, currency, " +
            "source, created_by, created_at) " +
            "VALUES ('R-CONS-01', 1, 'other', '1', 'lump_sum', 60000, 60000, 'GHS', " +
            "'manual', 'Yaw Mensah', ?)", at);
        db.Exec(
            "INSERT INTO production_batches(" +
            "batch_code, run_no, product_sku, product_name, good_bags, " +
            "cost_per_good_bag_minor, currency, expiry_date, shelf_life_days, " +
            "released_at, released_by, film_lot, created_at) " +
            "VALUES ('B-CONS-01', 'R-CONS-01', 'SACHET-BAG', 'Sachet water · bag', 100, " +
            "600, 'GHS', '2027-03-01', 90, ?, 'Auntie Akos', NULL, ?)",
            at, at);
    }
}
