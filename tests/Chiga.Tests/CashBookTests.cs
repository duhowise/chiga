using System.Text.Json;
using Chiga.Core;
using Xunit;

namespace Chiga.Tests;

public class CashBookTests
{
    private static readonly DateTimeOffset FixedNow = new(2026, 12, 17, 9, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Fixture_Seed_Ties_Cash_Book_To_Three_Accounts_And_5375()
    {
        using var db = new SqliteTenantDatabase();
        var fixture = new FixtureStore(db, "ashaiman", () => FixedNow);
        fixture.Load(FixtureJson());
        var cashBook = new CashBookStore(db, () => FixedNow);

        var book = cashBook.GetCashBook("2026-12-01");

        Assert.Equal("2026-12-01", book.Date);
        Assert.Equal("Cash book · 1 December 2026", book.Title);
        Assert.Equal("1 December 2026 · 3 accounts", book.Subtitle);
        Assert.Equal(3, book.AccountCount);
        Assert.Equal(3, book.ReconciledAccounts);
        Assert.Equal(1, book.CountedAccounts);
        Assert.Contains("3 accounts reconciled", book.StatusLine);
        Assert.Equal(new[]
        {
            "Cash box", "MoMo · MTN 0244000001", "Bank · GCB 0041",
        }, book.Accounts.Select(row => row.AccountLabel));

        var cash = book.Accounts[0];
        Assert.Equal(0, cash.OpeningMinor);
        Assert.Equal(388_000, cash.InMinor);
        Assert.Equal(0, cash.OutMinor);
        Assert.Equal(388_000, cash.ClosingMinor);
        Assert.Equal(388_000, cash.ConfirmedMinor);
        Assert.Equal(0, cash.VarianceMinor);
        Assert.Contains("Comfort Boateng 18:45", cash.ReconciledBy);
        Assert.Equal("reconciled", cash.Status);

        var momo = book.Accounts[1];
        Assert.Equal(149_500, momo.InMinor);
        Assert.Equal(149_500, momo.ClosingMinor);
        Assert.Equal(149_500, momo.ConfirmedMinor);
        Assert.Equal(0, momo.VarianceMinor);
        Assert.Equal("Bank · GCB 0041", book.Accounts[2].AccountLabel);
        Assert.Equal(0, book.Accounts[2].ClosingMinor);

        Assert.Equal(537_500, book.Totals.InMinor);
        Assert.Equal(537_500, book.Totals.ClosingMinor);
        Assert.Equal(537_500, book.MoneyInTodayMinor);
        Assert.Equal(new[]
        {
            "RC-0301 · cash · Musah",
            "RC-0303 · cash · Kofi",
            "MM-4471 · MTN · Musah",
            "MM-4488 · MTN · Kofi",
        }, book.Movements.Select(row => row.Label));
        Assert.Equal(new[] { "T-1201-A", "T-1201-B", "T-1201-A", "T-1201-B" },
            book.Movements.Select(row => row.Reference));
        Assert.Equal(new[] { 198_000L, 190_000L, 102_000L, 47_500L },
            book.Movements.Select(row => row.AmountMinor));
        Assert.Equal(4, book.MovementCount);

        Assert.Equal(20_000, book.Float.FloatTargetMinor);
        Assert.Equal(149_500, book.Float.ClosingFloatMinor);
        Assert.Equal(129_500, book.Float.DifferenceMinor);
        Assert.Equal("Float · above target", book.Float.StateLabel);
        Assert.Equal(1, book.Float.CountedAccounts);
        Assert.Equal(3, book.Float.AccountCount);
        Assert.All(book.Checks, check => Assert.True(check.Holds, check.Label));

        var accounts = cashBook.ListAccounts();
        Assert.Equal(3, accounts.Count);
        Assert.Contains(accounts.Accounts, item => item.Label == "MoMo · MTN 0244000001");
        Assert.Contains(accounts.Accounts, item => item.Label == "Bank · GCB 0041");

        var reassigned = new FixtureStore(db, "ashaiman", () => FixedNow);
        reassigned.Load(FixtureJson());
        var afterReload = cashBook.ListMovements(null, "2026-12-01");
        Assert.Equal(4, afterReload.Count);
        Assert.Equal(3, cashBook.ListReconciliations(null, "2026-12-01").Count);
    }

    [Fact]
    public void Paired_Transfer_Keeps_Total_Cash_And_Refuses_Locked_Period_And_Overlap()
    {
        using var db = new SqliteTenantDatabase();
        var fixture = new FixtureStore(db, "ashaiman", () => FixedNow);
        fixture.Load(FixtureJson());
        var cashBook = new CashBookStore(db, () => FixedNow);

        var transfer = cashBook.PostTransfer(new MoneyTransferPostRequest
        {
            FromAccountCode = "momo",
            ToAccountCode = "bank",
            AmountMinor = 129_500,
            Reason = "above float target",
            BusinessDate = "2026-12-02",
        }, "Comfort Boateng");

        Assert.Equal("TR-0001", transfer.TransferNo);
        Assert.Equal(2, transfer.Legs.Count);
        Assert.Equal("MTN MoMo", transfer.FromAccountLabel);
        Assert.Equal("Bank · GCB 0041", transfer.ToAccountLabel);
        Assert.Equal(149_500, transfer.FromBeforeMinor);
        Assert.Equal(20_000, transfer.FromAfterMinor);
        Assert.Equal(0, transfer.ToBeforeMinor);
        Assert.Equal(129_500, transfer.ToAfterMinor);
        Assert.Equal(537_500, transfer.TotalBeforeMinor);
        Assert.Equal(537_500, transfer.TotalAfterMinor);
        Assert.Equal(0, transfer.CashMovedMinor);
        Assert.Equal(1, transfer.Legs.Count(leg => leg.Direction == "out"));
        Assert.Equal(1, transfer.Legs.Count(leg => leg.Direction == "in"));
        Assert.Equal(129_500, transfer.Legs.Where(leg => leg.Direction == "out")
            .Sum(leg => leg.AmountMinor));
        Assert.Equal(129_500, transfer.Legs.Where(leg => leg.Direction == "in")
            .Sum(leg => leg.AmountMinor));
        Assert.Equal(-129_500, transfer.Legs.Where(leg => leg.Direction == "out")
            .Sum(leg => leg.DeltaMinor));
        Assert.Equal(129_500, transfer.Legs.Where(leg => leg.Direction == "in")
            .Sum(leg => leg.DeltaMinor));
        Assert.Contains(transfer.Checks, check =>
            check.Label == "Check · 1,495.00 − 1,295.00 = 200.00" && check.Holds);
        Assert.Contains(transfer.Checks, check =>
            check.Label == "Check · 1,295.00 out = 1,295.00 in" && check.Holds);
        Assert.Contains(transfer.Checks, check =>
            check.Label == "Check · total cash unchanged" && check.Holds);
        Assert.Equal(
            "On submit · MTN MoMo −1,295.00 · Bank · GCB 0041 +1,295.00",
            transfer.SubmitLine);

        var readback = cashBook.GetTransfer("TR-0001");
        Assert.Equal(transfer.TransferNo, readback.TransferNo);
        Assert.Equal(transfer.Checks.Count, readback.Checks.Count);
        Assert.All(readback.Checks, check => Assert.True(check.Holds, check.Label));

        var nextDay = cashBook.GetCashBook("2026-12-02");
        var momo = nextDay.Accounts.Single(row => row.AccountCode == "momo");
        Assert.Equal(149_500, momo.OpeningMinor);
        Assert.Equal(0, momo.InMinor);
        Assert.Equal(129_500, momo.OutMinor);
        Assert.Equal(20_000, momo.ClosingMinor);
        var bank = nextDay.Accounts.Single(row => row.AccountCode == "bank");
        Assert.Equal(0, bank.OpeningMinor);
        Assert.Equal(129_500, bank.InMinor);
        Assert.Equal(129_500, bank.ClosingMinor);
        Assert.Equal(537_500, nextDay.Totals.ClosingMinor);

        var open = cashBook.GetOpenReconciliation("momo", "2026-12-02");
        Assert.Null(open.ReconciliationNo);
        Assert.Equal("open", open.Status);
        Assert.Equal("Open · not counted", open.StatusLabel);
        Assert.Equal("Movements as posted", open.Basis);
        Assert.Equal("2 Dec – 2 Dec 2026", open.PeriodLabel);
        Assert.Equal(2, open.LineCount);
        Assert.Equal(149_500, open.OpeningMinor);
        Assert.Equal(129_500, open.OutMinor);
        Assert.Equal(20_000, open.ClosingMinor);
        Assert.Equal("RC-0001", open.Lines[0].Reference);
        Assert.Equal("TR-0001", open.Lines[1].Reference);
        Assert.Null(open.CountedClosingMinor);
        Assert.Equal("TR-0001", open.SweepDocument);
        Assert.Equal("TR-0001", open.SweepDocumentLabel);

        var bankRec = cashBook.PostReconciliation(new MoneyReconciliationPostRequest
        {
            AccountCode = "bank",
            PeriodStart = "2026-12-02",
            PeriodEnd = "2026-12-02",
            StatementClosingMinor = 129_500,
            StatementRef = "GCB-STM-1202",
        }, "Comfort Boateng");
        Assert.Equal("RC-0004", bankRec.ReconciliationNo);
        Assert.Equal("open", bankRec.Status);
        Assert.Equal("Open · counted", bankRec.StatusLabel);
        Assert.Equal(129_500, bankRec.StatementClosingMinor);
        Assert.Equal(0, bankRec.DifferenceMinor);
        var lockedBank = cashBook.LockReconciliation(bankRec.ReconciliationNo, "Comfort Boateng");
        Assert.Equal("locked", lockedBank.Status);
        Assert.Equal("Locked · difference 0.00", lockedBank.StatusLabel);
        Assert.Equal("Comfort Boateng", lockedBank.LockedBy);

        var overlap = Assert.Throws<ConfigurationRefusalException>(() =>
            cashBook.PostReconciliation(new MoneyReconciliationPostRequest
            {
                AccountCode = "bank",
                PeriodStart = "2026-12-01",
                PeriodEnd = "2026-12-03",
                StatementClosingMinor = 0,
            }, "Comfort Boateng"));
        Assert.Equal(409, overlap.Status);
        Assert.Equal("Reconciliation · period overlaps", overlap.State);

        var lockedMovement = Assert.Throws<ConfigurationRefusalException>(() =>
            cashBook.PostMovement(new MoneyMovementPostRequest
            {
                AccountCode = "bank",
                Reason = "Adjustment",
                Direction = "In",
                BusinessDate = "2026-12-02",
                AmountMinor = 50,
                Note = "Locked period must refuse",
            }, "Comfort Boateng"));
        Assert.Equal(409, lockedMovement.Status);
        Assert.Equal("Cash book · period locked", lockedMovement.State);

        var lockedTransfer = Assert.Throws<ConfigurationRefusalException>(() =>
            cashBook.PostTransfer(new MoneyTransferPostRequest
            {
                FromAccountCode = "momo",
                ToAccountCode = "bank",
                AmountMinor = 50,
                Reason = "locked test",
                BusinessDate = "2026-12-02",
            }, "Comfort Boateng"));
        Assert.Equal(409, lockedTransfer.Status);
        Assert.Equal("Cash book · period locked", lockedTransfer.State);
        Assert.Equal(1, cashBook.ListTransfers().Count);

        var nextPeriod = cashBook.PostReconciliation(new MoneyReconciliationPostRequest
        {
            AccountCode = "bank",
            PeriodStart = "2026-12-03",
            PeriodEnd = "2026-12-03",
            StatementClosingMinor = 129_500,
            StatementRef = "GCB-STM-1203",
        }, "Comfort Boateng");
        Assert.Equal("RC-0005", nextPeriod.ReconciliationNo);
        Assert.Equal(129_500, nextPeriod.OpeningMinor);
        Assert.Equal(129_500, nextPeriod.ClosingMinor);
        Assert.Equal(1, nextPeriod.LineCount);
        Assert.Equal("RC-0004", nextPeriod.Lines[0].Reference);
    }

    [Fact]
    public void Account_Open_Movement_And_Difference_Acceptance_Follow_Frame_Checks()
    {
        using var db = new SqliteTenantDatabase();
        var cashBook = new CashBookStore(db, () => FixedNow);

        var account = cashBook.OpenAccount(new MoneyAccountOpenRequest
        {
            Code = "MTN-02",
            Name = "MTN MoMo 2",
            Kind = "Momo",
            Msisdn = "0244000001",
            FloatTargetMinor = 20_000,
            Currency = "GHS",
        }, "Comfort Boateng");
        Assert.Equal("MTN-02", account.Code);
        Assert.Equal("momo", account.Kind);
        Assert.Equal("Momo", account.KindLabel);
        Assert.Equal("MoMo · MTN MoMo 2 0244000001", account.Label);
        Assert.Equal("On submit · MTN-02 · Momo · 0244000001", account.SubmitLine);
        Assert.Equal(0, account.BalanceMinor);

        var duplicate = Assert.Throws<ConfigurationRefusalException>(() =>
            cashBook.OpenAccount(new MoneyAccountOpenRequest
            {
                Code = "mtn-02",
                Name = "Duplicate",
                Kind = "Momo",
                Msisdn = "0244000001",
                FloatTargetMinor = 0,
                Currency = "GHS",
            }, "Comfort Boateng"));
        Assert.Equal(409, duplicate.Status);
        Assert.Equal("Money account · already open", duplicate.State);

        var movement = cashBook.PostMovement(new MoneyMovementPostRequest
        {
            AccountCode = "MTN-02",
            Reason = "Adjustment",
            Direction = "In",
            BusinessDate = "2026-12-02",
            AmountMinor = 149_500,
            Note = "Float opening",
        }, "Comfort Boateng");
        Assert.Equal("MV-0001", movement.MovementNo);
        Assert.Equal(149_500, movement.BalanceAfterMinor);
        Assert.Equal("On submit · MTN MoMo 2 +1,495.00 · Adjustment", movement.SubmitLine);
        Assert.Contains(movement.Checks, check =>
            check.Label == "Check · 0.00 + 1,495.00 = 1,495.00" && check.Holds);

        var zeroOpen = cashBook.GetOpenReconciliation("MTN-02", "2026-12-02");
        Assert.Equal("Open · not counted", zeroOpen.StatusLabel);
        Assert.Equal(149_500, zeroOpen.ClosingMinor);
        Assert.Equal(2, zeroOpen.LineCount);

        var rec = cashBook.PostReconciliation(new MoneyReconciliationPostRequest
        {
            AccountCode = "MTN-02",
            PeriodStart = "2026-12-02",
            PeriodEnd = "2026-12-02",
            CountedMinor = 148_300,
            Note = "Counted twice; 12.00 missing",
        }, "Comfort Boateng");
        Assert.Equal("RC-0001", rec.ReconciliationNo);
        Assert.Equal("open", rec.Status);
        Assert.Equal("Open · counted", rec.StatusLabel);
        Assert.Equal(148_300, rec.CountedClosingMinor);
        Assert.Equal(-1_200, rec.DifferenceMinor);
        Assert.Contains(rec.Checks, check =>
            check.Label == "Check 1,483.00 − 1,495.00 = −12.00" && check.Holds);

        var locked = cashBook.LockReconciliation(rec.ReconciliationNo, "Comfort Boateng");
        Assert.Equal("locked", locked.Status);
        Assert.Equal("Locked · difference −12.00", locked.StatusLabel);

        var selfAccept = Assert.Throws<ConfigurationRefusalException>(() =>
            cashBook.AcceptReconciliation(
                rec.ReconciliationNo,
                new MoneyReconciliationAcceptRequest { Reason = "self" },
                "Comfort Boateng"));
        Assert.Equal(422, selfAccept.Status);
        Assert.Equal("Reconciliation · counter cannot accept", selfAccept.State);

        var accepted = cashBook.AcceptReconciliation(
            rec.ReconciliationNo,
            new MoneyReconciliationAcceptRequest
            {
                Reason = "Counted the drawer twice; 12.00 missing",
            },
            "Auntie Akos");
        Assert.Equal("Auntie Akos", accepted.AcceptedBy);
        Assert.Equal(
            "Counted the drawer twice; 12.00 missing",
            accepted.AcceptanceReason);
        Assert.Equal(-1_200, accepted.DifferenceMinor);

        var repeatAccept = Assert.Throws<ConfigurationRefusalException>(() =>
            cashBook.AcceptReconciliation(
                rec.ReconciliationNo,
                new MoneyReconciliationAcceptRequest { Reason = "again" },
                "Auntie Akos"));
        Assert.Equal(409, repeatAccept.Status);
        Assert.Equal("Reconciliation · already accepted", repeatAccept.State);

        var lockedMovement = Assert.Throws<ConfigurationRefusalException>(() =>
            cashBook.PostMovement(new MoneyMovementPostRequest
            {
                AccountCode = "MTN-02",
                Reason = "Adjustment",
                Direction = "In",
                BusinessDate = "2026-12-02",
                AmountMinor = 50,
            }, "Comfort Boateng"));
        Assert.Equal(409, lockedMovement.Status);
        Assert.Equal("Cash book · period locked", lockedMovement.State);

        var noDifference = cashBook.PostReconciliation(new MoneyReconciliationPostRequest
        {
            AccountCode = "MTN-02",
            PeriodStart = "2026-12-03",
            PeriodEnd = "2026-12-03",
            CountedMinor = 149_500,
        }, "Comfort Boateng");
        var lockedZero = cashBook.LockReconciliation(noDifference.ReconciliationNo, "Comfort Boateng");
        var acceptZero = Assert.Throws<ConfigurationRefusalException>(() =>
            cashBook.AcceptReconciliation(
                lockedZero.ReconciliationNo,
                new MoneyReconciliationAcceptRequest { Reason = "no difference" },
                "Auntie Akos"));
        Assert.Equal(422, acceptZero.Status);
        Assert.Equal("Reconciliation · no difference", acceptZero.State);
    }

    [Fact]
    public void Settlement_Hook_Posts_Cash_And_Momo_Movements_Once()
    {
        using var db = new SqliteTenantDatabase();
        TenantMigrations.ApplyPending(db, () => FixedNow);
        db.Exec(
            "INSERT INTO money_accounts(code, name, kind, msisdn, float_target_minor, currency, created_at) " +
            "VALUES ('cash', 'Cash box', 'cash', NULL, 0, 'GHS', '2026-12-01T06:00:00Z')");
        db.Exec(
            "INSERT INTO money_accounts(code, name, kind, msisdn, float_target_minor, currency, created_at) " +
            "VALUES ('momo', 'MTN MoMo', 'momo', '0244000001', 20000, 'GHS', '2026-12-01T06:00:00Z')");
        db.Exec(
            "INSERT INTO trip_settlements(" +
            "trip_no, business_date, route_name, route_version, rider_code, rider_name, " +
            "vehicle_plate, vehicle_type, status, loaded_bags, sold_bags, returned_bags, credit_bags, " +
            "damaged_bags, value_loaded_minor, cash_minor, momo_minor, credit_minor, unsold_minor, " +
            "discounts_minor, price_overrides_minor, tax_minor, tax_code, accounted_minor, " +
            "variance_minor, variance_reason, variance_note, settled_at, settled_by, created_at) " +
            "VALUES ('T-ONE', '2026-12-05', 'ASH-01', 1, 'R-001', 'Musah Ibrahim', 'GT-4521-24', " +
            "'tricycle', 'posted', 10, 10, 0, 0, 0, 12000, 6000, 6000, 0, 0, 0, 0, 0, '', 12000, " +
            "0, NULL, NULL, '2026-12-05T17:00:00Z', 'Yaw Mensah', '2026-12-05T17:00:00Z')");
        var cashBook = new CashBookStore(db, () => FixedNow);

        cashBook.EnsureFromSettlement("T-ONE", "Yaw Mensah");
        cashBook.EnsureFromSettlement("T-ONE", "Yaw Mensah");

        var movements = cashBook.ListMovements(null, "2026-12-05");
        Assert.Equal(2, movements.Count);
        Assert.Equal(new[] { "MM-0001 · MTN · Musah", "RC-0001 · cash · Musah" },
            movements.Movements.Select(item => item.Label).OrderBy(text => text));
        Assert.Equal(12_000, movements.InMinor);
        var book = cashBook.GetCashBook("2026-12-05");
        Assert.Equal(12_000, book.MoneyInTodayMinor);
        Assert.Equal(12_000, book.Totals.ClosingMinor);
    }

    private static string FixtureJson() => File.ReadAllText(FindFixture());

    private static string FindFixture()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            var candidate = Path.Combine(
                dir.FullName,
                "docs",
                "product",
                "fixtures",
                "ashaiman-tuesday.json");
            if (File.Exists(candidate))
            {
                return candidate;
            }
            dir = dir.Parent;
        }
        throw new FileNotFoundException("docs/product/fixtures/ashaiman-tuesday.json not found");
    }
}
