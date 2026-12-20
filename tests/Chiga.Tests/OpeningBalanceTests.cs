using Chiga.Core;
using Xunit;

namespace Chiga.Tests;

public class OpeningBalanceTests
{
    private static readonly DateTimeOffset FixedNow = new(2027, 1, 1, 9, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Opening_Balances_Tie_And_Lock_Go_Live_To_Prior_Period_Postings()
    {
        using var db = new SqliteTenantDatabase();
        var now = FixedNow;
        TenantMigrations.ApplyPending(db, () => now);
        var opening = new OpeningBalanceStore(db, () => now);

        var noDate = Assert.Throws<ConfigurationRefusalException>(() =>
            opening.PostCustomerDebt(new OpeningCustomerDebtRequest
            {
                CustomerCode = "C-001",
                CustomerName = "Maame Serwaa Provisions",
                AmountMinor = 150_000,
                Evidence = "notebook page 4",
            }, "owner"));
        Assert.Equal(422, noDate.Status);
        Assert.Equal("Opening · date required", noDate.State);
        var noEvidence = Assert.Throws<ConfigurationRefusalException>(() =>
            opening.PostCustomerDebt(new OpeningCustomerDebtRequest
            {
                BusinessDate = "2027-01-01",
                CustomerCode = "C-001",
                CustomerName = "Maame Serwaa Provisions",
                AmountMinor = 150_000,
            }, "owner"));
        Assert.Equal(422, noEvidence.Status);
        Assert.Equal("Opening · evidence required", noEvidence.State);
        Assert.Null(opening.Get().GoLiveDate);

        var debt = opening.PostCustomerDebt(new OpeningCustomerDebtRequest
        {
            BusinessDate = "2027-01-01",
            CustomerCode = "C-001",
            CustomerName = "Maame Serwaa Provisions",
            AmountMinor = 150_000,
            Currency = "GHS",
            DueDate = "2027-01-08",
            Evidence = "signed debtor notebook page 4",
        }, "owner");
        Assert.Equal("customer_debt", debt.Kind);
        Assert.Equal("OB-CUST-0001", debt.OpeningNo);
        var mismatch = Assert.Throws<ConfigurationRefusalException>(() =>
            opening.PostCash(new OpeningCashRequest
            {
                BusinessDate = "2027-01-02",
                AccountCode = "CASH-01",
                AccountName = "Cash box",
                AccountKind = "Cash",
                AmountMinor = 1_000,
                Evidence = "count sheet",
            }, "owner"));
        Assert.Equal(422, mismatch.Status);
        Assert.Equal("Opening · date mismatch", mismatch.State);

        opening.PostSupplierBalance(new OpeningSupplierBalanceRequest
        {
            BusinessDate = "2027-01-01",
            SupplierCode = "SUP-001",
            SupplierName = "PolyPack Ghana",
            AmountMinor = 40_000,
            Currency = "GHS",
            Evidence = "supplier statement 31 December",
        }, "owner");
        opening.PostCash(new OpeningCashRequest
        {
            BusinessDate = "2027-01-01",
            AccountCode = "CASH-01",
            AccountName = "Cash box",
            AccountKind = "Cash",
            AmountMinor = 500_000,
            Currency = "GHS",
            Evidence = "physical cash count 31 December",
        }, "owner");
        opening.PostFinishedGoods(new OpeningFinishedGoodsRequest
        {
            BusinessDate = "2027-01-01",
            BatchCode = "B-OPEN-01",
            ProductSku = "SACHET-BAG",
            ProductName = "Sachet water · bag",
            GoodBags = 120,
            CostPerGoodBagMinor = 600,
            ExpiryDate = "2027-06-30",
            Currency = "GHS",
            Evidence = "opening stock count sheet SC-0001",
        }, "owner");

        var summary = opening.Get();
        Assert.Equal("2027-01-01", summary.GoLiveDate);
        Assert.False(summary.Locked);
        Assert.Equal(4, summary.Count);
        Assert.Equal(762_000, summary.AmountMinor);
        Assert.All(summary.Documents, document =>
        {
            Assert.Equal("2027-01-01", document.BusinessDate);
            Assert.False(string.IsNullOrWhiteSpace(document.Evidence));
        });

        Assert.Equal(150_000, new ReceivablesStore(db, () => now)
            .GetDebtors("2027-01-01", null, null).TotalOwedMinor);
        Assert.Equal(500_000, new CashBookStore(db, () => now)
            .GetCashBook("2027-01-01").Totals.ClosingMinor);
        var stock = new StockStore(db, () => now).GetPosition("2027-01-01");
        Assert.Equal(72_000, stock.Totals.ValueMinor);
        Assert.Equal(120, stock.Custody.DepotBags);
        Assert.Contains(stock.Rows, row => row.BatchLot == "B-OPEN-01");

        Assert.Equal(0, db.Exec(
            "SELECT COUNT(*) AS n FROM sale_documents WHERE doc_type = 'invoice'").Rows[0].GetInt64("n"));
        Assert.Equal(0, db.Exec(
            "SELECT COUNT(*) AS n FROM production_runs").Rows[0].GetInt64("n"));

        var reporting = new ReportingStore(db, () => now);
        var trial = reporting.GetTrialBalance("2027-01-01", null);
        Assert.Equal(0, trial.DifferenceMinor);
        Assert.Equal(500_000, Balance(trial, "11" + "00"));
        Assert.Equal(150_000, Balance(trial, "12" + "00"));
        Assert.Equal(72_000, Balance(trial, "13" + "00"));
        Assert.Equal(-40_000, Balance(trial, "21" + "00"));
        Assert.Equal(-682_000, Balance(trial, "31" + "00"));
        var statements = reporting.GetStatements("2027-01-01", null);
        Assert.True(statements.BalanceSheetBalanced);
        Assert.Equal(0, statements.SalesMinor);
        Assert.Equal(0, statements.NetMinor);
        var owner = reporting.GetOwnerOverview("2027-01-01");
        Assert.Equal(72_000, owner.Positions.Single(row => row.Key == "stock").ValueMinor);
        Assert.Equal(500_000, owner.Positions.Single(row => row.Key == "cash").ValueMinor);
        Assert.Equal(150_000, owner.Positions.Single(row => row.Key == "debt").ValueMinor);

        var unprovenLock = Assert.Throws<ConfigurationRefusalException>(() =>
            opening.Lock("owner"));
        Assert.Equal(422, unprovenLock.Status);
        Assert.Equal("Opening · evidence required", unprovenLock.State);
        var lockEvidence = "go-live checklist signed 30 December";
        var locked = opening.Lock("owner", new OpeningLockRequest
        {
            Evidence = lockEvidence,
        });
        Assert.True(locked.Locked);
        Assert.Equal("owner", locked.LockedBy);
        var lockRow = new AuditTrailStore(db, () => now)
            .List("2027-01-01", "2027-01-01").Rows
            .Single(row => row.Kind == "opening_lock");
        Assert.Contains(lockEvidence, lockRow.Reason);
        Assert.Equal("2027-01-01", lockRow.Document);
        var lockedAgain = Assert.Throws<ConfigurationRefusalException>(() =>
            opening.Lock("owner", new OpeningLockRequest
            {
                Evidence = lockEvidence,
            }));
        Assert.Equal(409, lockedAgain.Status);
        Assert.Equal("Opening · already locked", lockedAgain.State);
        var postAfterLock = Assert.Throws<ConfigurationRefusalException>(() =>
            opening.PostCustomerDebt(new OpeningCustomerDebtRequest
            {
                BusinessDate = "2027-01-01",
                CustomerCode = "C-002",
                CustomerName = "Golden Spoon Chop Bar",
                AmountMinor = 10_000,
                Evidence = "late notebook",
            }, "owner"));
        Assert.Equal(409, postAfterLock.Status);
        Assert.Equal("Opening · already locked", postAfterLock.State);

        var lateCash = Assert.Throws<ConfigurationRefusalException>(() =>
            new CashBookStore(db, () => now).PostMovement(new MoneyMovementPostRequest
            {
                AccountCode = "CASH-01",
                Reason = "Late rent",
                Direction = "Out",
                BusinessDate = "2026-12-31",
                AmountMinor = 1_000,
            }, "owner"));
        Assert.Equal(409, lateCash.Status);
        Assert.Equal("Opening · period locked", lateCash.State);
        var lateBill = Assert.Throws<ConfigurationRefusalException>(() =>
            new StockStore(db, () => now).RecordBill(new SupplierBillCreateRequest
            {
                DocNo = "SB-LATE-1",
                SupplierCode = "SUP-001",
                Description = "Late December bill",
                IssuedDate = "2026-12-31",
                DueDate = "2027-01-15",
                Basis = "actual",
                Currency = "GHS",
                Lines = new List<SupplierBillLineCreateRequest>
                {
                    new()
                    {
                        Item = "Late rent",
                        CostKind = "rent",
                        Quantity = 1m,
                        Unit = "month",
                        UnitPriceMinor = 1_000,
                        Currency = "GHS",
                    },
                },
            }, "owner"));
        Assert.Equal(409, lateBill.Status);
        Assert.Equal("Opening · period locked", lateBill.State);
    }

    private static long Balance(TrialBalanceResponse trial, string code)
        => trial.Rows.Single(row => row.Code == code).ClosingMinor;
}
