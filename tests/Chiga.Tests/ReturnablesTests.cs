using Chiga.Core;
using Xunit;

namespace Chiga.Tests;

public class ReturnablesTests
{
    private static readonly DateTimeOffset FixedNow = new(2026, 12, 20, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Returnable_Deposit_And_Return_Reconcile_Only_For_Returnable_Lines()
    {
        using var db = new SqliteTenantDatabase();
        var now = FixedNow;
        TenantMigrations.ApplyPending(db, () => now);
        new OpeningBalanceStore(db, () => now).PostCash(new OpeningCashRequest
        {
            BusinessDate = "2026-12-01",
            AccountCode = "CASH-01",
            AccountName = "Cash box",
            AccountKind = "Cash",
            AmountMinor = 500_000,
            Currency = "GHS",
            Evidence = "opening count",
        }, "owner");

        var lines = new ProductLineStore(db, () => now);
        lines.Create(new ProductLineCreateRequest
        {
            Code = "sachet",
            AtomicUnit = "bag",
            UnitsPerSellable = 30,
            UnitVolumeMl = 500,
            Returnable = false,
        });
        lines.Create(new ProductLineCreateRequest
        {
            Code = "dispenser19l",
            AtomicUnit = "bottle",
            UnitsPerSellable = 1,
            UnitVolumeMl = 19000,
            Returnable = true,
        });
        var products = new ProductStore(db, () => now);
        products.Create(new ProductCreateRequest
        {
            LineCode = "sachet",
            Sku = "SACHET-500",
            Name = "Sachet 500 ml",
            VolumeMl = 15000,
            ShelfLifeDays = 90,
        });
        products.Create(new ProductCreateRequest
        {
            LineCode = "dispenser19l",
            Sku = "DISP-19L",
            Name = "19 L dispenser bottle",
            VolumeMl = 19000,
            ShelfLifeDays = 90,
        });

        var sachetUnit = lines.UnitForSku("SACHET-500")!;
        Assert.Equal("bag", sachetUnit.AtomicUnit);
        Assert.Equal(30, sachetUnit.UnitsPerSellable);
        Assert.Equal("bags/hour", sachetUnit.CapacityUnit);
        Assert.False(sachetUnit.Returnable);
        var bottleUnit = lines.UnitForSku("DISP-19L")!;
        Assert.Equal("bottle", bottleUnit.AtomicUnit);
        Assert.Equal(19000, bottleUnit.SellableVolumeMl);
        Assert.Equal("fills/hour", bottleUnit.CapacityUnit);
        Assert.True(bottleUnit.Returnable);

        var returnables = new ReturnablesStore(db, () => now);
        var sachetRefusal = Assert.Throws<ConfigurationRefusalException>(() =>
            returnables.Collect(new ReturnableDepositRequest
            {
                BusinessDate = "2026-12-20",
                CustomerCode = "C-01",
                CustomerName = "Golden Spoon Chop Bar",
                ProductSku = "SACHET-500",
                Quantity = 12,
                DepositMinor = 5_000,
                AccountCode = "CASH-01",
                Evidence = "sachet has no deposit",
            }, "owner"));
        Assert.Equal(422, sachetRefusal.Status);
        Assert.Equal("Returnables · line not returnable", sachetRefusal.State);
        using (var sachetDb = new SqliteTenantDatabase())
        {
            TenantMigrations.ApplyPending(sachetDb, () => now);
            new ProductLineStore(sachetDb, () => now).Create(new ProductLineCreateRequest
            {
                Code = "sachet",
                AtomicUnit = "bag",
                UnitsPerSellable = 30,
                UnitVolumeMl = 500,
                Returnable = false,
            });
            var sachetOnly = new StockStore(sachetDb, () => now).GetPosition("2026-12-20");
            var sachetLane = sachetOnly.Lanes.Single(lane => lane.Key == "returnables");
            Assert.False(sachetLane.Live);
            Assert.Equal("the sachet line has none", sachetLane.Basis);
        }

        var collect = returnables.Collect(new ReturnableDepositRequest
        {
            BusinessDate = "2026-12-20",
            CustomerCode = "C-10",
            CustomerName = "Ashaiman Lorry Station Kiosk #4",
            ProductSku = "DISP-19L",
            ContainerKind = "bottle",
            Quantity = 10,
            DepositMinor = 50_000,
            AccountCode = "CASH-01",
            Reference = "DEP-20-01",
            Evidence = "10 bottles signed out",
        }, "owner");
        Assert.Equal("collect", collect.Movement.Kind);
        Assert.Equal(10, collect.Custody!.QuantityWithCustomer);
        Assert.Equal(50_000, collect.Custody.DepositHeldMinor);
        Assert.Equal("DEP-0001", collect.Movement.MovementNo);
        var repeat = returnables.Collect(new ReturnableDepositRequest
        {
            BusinessDate = "2026-12-20",
            CustomerCode = "C-10",
            CustomerName = "Ashaiman Lorry Station Kiosk #4",
            ProductSku = "DISP-19L",
            ContainerKind = "bottle",
            Quantity = 10,
            DepositMinor = 50_000,
            AccountCode = "CASH-01",
            Reference = "DEP-20-01",
            Evidence = "10 bottles signed out",
        }, "owner");
        Assert.Equal(collect.Movement.EntryNo, repeat.Movement.EntryNo);
        Assert.Equal(1, db.Exec(
            "SELECT COUNT(*) AS n FROM money_movements WHERE kind = 'customer_deposit'")
            .Rows[0].GetInt64("n"));

        var returned = returnables.Return(new ReturnableReturnRequest
        {
            BusinessDate = "2026-12-20",
            CustomerCode = "C-10",
            ProductSku = "DISP-19L",
            ContainerKind = "bottle",
            Quantity = 6,
            MissingQuantity = 2,
            RefundMinor = 30_000,
            AccountCode = "CASH-01",
            Reference = "RET-20-01",
            Evidence = "6 returned, 2 missing",
        }, "owner");
        Assert.Equal("return", returned.Movement.Kind);
        Assert.Equal(2, returned.Custody!.QuantityWithCustomer);
        Assert.Equal(10_000, returned.Custody.DepositHeldMinor);
        Assert.Equal(30_000, returned.Movement.RefundMinor);
        Assert.Equal(10_000, returned.Movement.ForfeitMinor);
        var tooMany = Assert.Throws<ConfigurationRefusalException>(() =>
            returnables.Return(new ReturnableReturnRequest
            {
                BusinessDate = "2026-12-20",
                CustomerCode = "C-10",
                ProductSku = "DISP-19L",
                ContainerKind = "bottle",
                Quantity = 3,
                Evidence = "more than held",
            }, "owner"));
        Assert.Equal(422, tooMany.Status);
        Assert.Equal("Returnables · quantity exceeds custody", tooMany.State);

        Assert.Equal(0, new ReceivablesStore(db, () => now)
            .GetDebtors("2026-12-20", null, null).TotalOwedMinor);
        var lane = new StockStore(db, () => now).GetPosition("2026-12-20")
            .Lanes.Single(item => item.Key == "returnables");
        Assert.True(lane.Live);
        Assert.Contains("2 containers with customers", lane.Basis);

        var reporting = new ReportingStore(db, () => now);
        var trial = reporting.GetTrialBalance("2026-12-20", null);
        Assert.Equal(0, trial.DifferenceMinor);
        Assert.Equal(520_000, Balance(trial, "11" + "00"));
        Assert.Equal(-10_000, Balance(trial, "25" + "00"));
        Assert.Equal(-10_000, Balance(trial, "43" + "00"));
        Assert.Equal(-500_000, Balance(trial, "31" + "00"));
        var statements = reporting.GetStatements("2026-12-20", null);
        Assert.Equal(10_000, statements.NetMinor);
        Assert.True(statements.ProfitAndLossBalanced);
        Assert.True(statements.BalanceSheetBalanced);
        Assert.True(statements.CashFlowBalanced);
        Assert.Equal(520_000, statements.CashClosingMinor);
    }

    private static long Balance(TrialBalanceResponse trial, string code)
        => trial.Rows.Single(row => row.Code == code).ClosingMinor;
}
