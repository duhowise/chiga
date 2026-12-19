using Chiga.Core;
using Xunit;

namespace Chiga.Tests;

public class PayablesTests
{
    private static readonly DateTimeOffset FixedNow = new(2026, 12, 18, 9, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Fixture_Payables_Tie_To_2100_And_Payout_Clears_One_Bill()
    {
        using var db = new SqliteTenantDatabase();
        var fixture = new FixtureStore(db, "ashaiman", () => FixedNow);
        fixture.Load(FixtureJson());
        var payables = new PayablesStore(db, () => FixedNow);
        var stock = new StockStore(db, () => FixedNow);

        var register = payables.GetRegister("2026-12-01");
        Assert.Equal("2026-12-01", register.AsOf);
        Assert.Equal(9, register.BillsCount);
        Assert.Equal(690_660, register.TotalMinor);
        Assert.Equal(5_100, register.PastDueMinor);
        Assert.Equal(690_660, register.BilledMinor);
        Assert.Equal(0, register.UnbilledMinor);
        Assert.Equal(690_660, register.PayablesMinor);
        Assert.Equal(690_660, register.LedgerAccount2100Minor);
        Assert.Equal(0, register.CheckDifferenceMinor);
        Assert.Equal("6,906.60 · 9 bills · 51.00 past due", register.StatusLine);
        Assert.Equal("Nine bills", register.Banner);
        Assert.Equal(9, register.Rows.Count);
        var first = register.Rows[0];
        Assert.Equal("Periodic fee · November levy", first.Payable);
        Assert.Equal("FB-8906", first.Bill);
        Assert.Equal("2026-11-28", first.Due);
        Assert.Equal("1–30", first.Ageing);
        Assert.Equal(5_100, first.BalanceMinor);
        Assert.All(register.Checks, check => Assert.True(check.Holds, check.Label));
        Assert.Contains(register.Checks, check =>
            check.Label == "Check · bills = 2100" && check.Value == "0.00" && check.Holds);

        var choice = payables.GetChoice("2026-12-01");
        Assert.Equal("9 bills · 6,906.60 due", choice.ChoiceSubtitle);
        Assert.Equal(register.TotalMinor, choice.TotalMinor);

        var payout = payables.PostPayout(new PayoutPostRequest
        {
            BillDocNo = "FB-8841",
            AmountMinor = 230_400,
            AccountCode = "cash",
            BusinessDate = "2026-12-02",
            Note = "paid at the bank",
        }, "Comfort Boateng");
        Assert.Equal("PV-0007", payout.VoucherNo);
        Assert.Equal("posted", payout.Status);
        Assert.Equal("FB-8841", payout.BillDocNo);
        Assert.Equal("Film · GR-0001, 32.0 kg", payout.BillDescription);
        Assert.Equal("2027-01-10", payout.BillDue);
        Assert.Equal("10 Jan 2027", payout.BillDueLabel);
        Assert.Equal(230_400, payout.BillOpenBeforeMinor);
        Assert.Equal(230_400, payout.PaidMinor);
        Assert.Equal(0, payout.BillOpenAfterMinor);
        Assert.Equal(230_400, payout.AllocatedMinor);
        Assert.Equal("1100", payout.ChartAccountLabel[..4]);
        Assert.Equal(388_000, payout.CashBeforeMinor);
        Assert.Equal(157_600, payout.CashAfterMinor);
        Assert.Equal(690_660, payout.PayablesBeforeMinor);
        Assert.Equal(460_260, payout.PayablesAfterMinor);
        Assert.Equal(230_400, payout.CashMovedMinor);
        Assert.Equal("On submit · 2100 −2,304.00 · 1100 −2,304.00", payout.SubmitLine);
        Assert.All(payout.Checks, check => Assert.True(check.Holds, check.Label));
        Assert.Contains(payout.Checks, check =>
            check.Label == "Check · 6,906.60 payables − 2,304.00 = 4,602.60"
            && check.Holds);
        Assert.Contains(payout.Checks, check =>
            check.Label == "Check · 3,880.00 cash − 2,304.00 = 1,576.00"
            && check.Holds);

        var readback = payables.GetPayout("PV-0007");
        Assert.Equal(payout.PayablesAfterMinor, readback.PayablesAfterMinor);
        Assert.Equal(payout.CashAfterMinor, readback.CashAfterMinor);
        Assert.Single(payables.ListPayouts().Items);

        var after = payables.GetRegister("2026-12-02");
        Assert.Equal(8, after.BillsCount);
        Assert.Equal(460_260, after.TotalMinor);
        Assert.Equal(5_100, after.PastDueMinor);
        Assert.DoesNotContain(after.Rows, row => row.Bill == "FB-8841");
        Assert.Equal(after.TotalMinor, after.LedgerAccount2100Minor);
        Assert.All(after.Checks, check => Assert.True(check.Holds, check.Label));

        var bill = stock.GetBill("FB-8841");
        Assert.Equal("paid", bill.Status);
        Assert.Equal(230_400, bill.PaidMinor);
        Assert.Equal(0, bill.OutstandingMinor);

        var cashBook = new CashBookStore(db, () => FixedNow);
        var movement = cashBook.GetMovement("PV-0007");
        Assert.Equal("supplier_payout", movement.Kind);
        Assert.Equal("out", movement.Direction);
        Assert.Equal(230_400, movement.AmountMinor);
        Assert.Equal("FB-8841", movement.Reference);
        Assert.Equal("payout", movement.Reason);
        Assert.Equal("PV-0007 · PolyPack Ghana", movement.Label);
        Assert.Equal(388_000, movement.BalanceBeforeMinor);
        Assert.Equal(157_600, movement.BalanceAfterMinor);
        var day = cashBook.GetCashBook("2026-12-02");
        Assert.Equal(157_600, day.Accounts.Single(row => row.AccountCode == "cash").ClosingMinor);

        var repeat = Assert.Throws<ConfigurationRefusalException>(() =>
            payables.PostPayout(new PayoutPostRequest
            {
                BillDocNo = "FB-8841",
                AccountCode = "cash",
                BusinessDate = "2026-12-02",
            }, "Comfort Boateng"));
        Assert.Equal(409, repeat.Status);
        Assert.Equal("Payout · already paid", repeat.State);

        var tooMuch = Assert.Throws<ConfigurationRefusalException>(() =>
            payables.PostPayout(new PayoutPostRequest
            {
                BillDocNo = "FB-8901",
                AmountMinor = 48_001,
                AccountCode = "cash",
                BusinessDate = "2026-12-02",
            }, "Comfort Boateng"));
        Assert.Equal(422, tooMuch.Status);
        Assert.Equal("Payout · exceeds bill", tooMuch.State);

        var locked = Assert.Throws<ConfigurationRefusalException>(() =>
            payables.PostPayout(new PayoutPostRequest
            {
                BillDocNo = "FB-8901",
                AmountMinor = 48_000,
                AccountCode = "cash",
                BusinessDate = "2026-12-01",
            }, "Comfort Boateng"));
        Assert.Equal(409, locked.Status);
        Assert.Equal("Cash book · period locked", locked.State);
        Assert.Equal(460_260, payables.GetRegister("2026-12-02").TotalMinor);
    }

    [Fact]
    public void Utility_Accrual_Reverses_With_Bill_And_Schedule_Derives_Missing()
    {
        using var db = new SqliteTenantDatabase();
        var fixture = new FixtureStore(db, "ashaiman", () => FixedNow);
        fixture.Load(FixtureJson());
        var payables = new PayablesStore(db, () => FixedNow);
        var stock = new StockStore(db, () => FixedNow);
        stock.CreateSupplier(new SupplierCreateRequest
        {
            Code = "GWCL",
            Name = "Ghana Water Company",
            Type = "utility",
        }, "Comfort Boateng");

        var schedule = payables.PostSchedule(new UtilitySchedulePostRequest
        {
            SupplierCode = "GWCL",
            AccountRef = "04-1182",
            CostKind = "water",
            NextDue = "2027-01-10",
            Frequency = "monthly",
            State = "active",
        }, "Comfort Boateng");
        Assert.Equal("US-0001", schedule.ScheduleNo);
        Assert.Equal("10 Jan 2027", schedule.NextDueLabel);
        Assert.Equal("On submit · GWCL 04-1182 · water · 10 Jan 2027", schedule.SubmitLine);
        Assert.Single(payables.ListSchedules().Items);

        var missing = payables.GetUtilityMonth("2026-12", "2027-01-01");
        Assert.Equal(1, missing.MissingCount);
        Assert.Equal("December 2026 · close blocked · 1 missing", missing.StatusLine);
        Assert.Contains(missing.Rows, row =>
            row.Bill == "—" && row.Utility == "Water supply" && row.Status == "Missing");
        Assert.Equal(48_000, missing.UtilityTotalMinor);
        Assert.All(missing.Checks, check => Assert.True(check.Holds, check.Label));
        Assert.Contains(missing.Checks, check =>
            check.Label == "Check · 0 received + 0 accrued + 1 missing = 1 expected"
            && check.Holds);

        stock.RecordBill(new SupplierBillCreateRequest
        {
            DocNo = "FB-8821",
            SupplierCode = "GWCL",
            Description = "Water · October",
            IssuedDate = "2026-11-01",
            DueDate = "2026-11-15",
            Basis = "actual",
            ServiceFrom = "2026-10-01",
            ServiceTo = "2026-10-31",
            Currency = "GHS",
            Lines = new List<SupplierBillLineCreateRequest>
            {
                new()
                {
                    Item = "Water · 16 m³",
                    CostKind = "water",
                    Quantity = 16,
                    Unit = "m³",
                    UnitPriceMinor = 400,
                },
            },
        }, "Comfort Boateng");
        var accrual = payables.PostAccrual(new UtilityAccrualPostRequest
        {
            SupplierCode = "GWCL",
            AccountRef = "04-1182",
            CostKind = "water",
            PeriodStart = "2026-11-01",
            PeriodEnd = "2026-11-30",
        }, "Comfort Boateng");
        Assert.Equal("UA-0001", accrual.AccrualNo);
        Assert.Equal("FB-8821", accrual.SourceBillDoc);
        Assert.Equal("16", accrual.SourceQuantity);
        Assert.Equal("m³", accrual.SourceUnit);
        Assert.Equal(6_400, accrual.SourceAmountMinor);
        Assert.Equal(6_400, accrual.AmountMinor);
        Assert.Equal("last_bill", accrual.Basis);
        Assert.Equal("Open", accrual.State);
        Assert.All(accrual.Checks, check => Assert.True(check.Holds, check.Label));
        var duplicateAccrual = Assert.Throws<ConfigurationRefusalException>(() =>
            payables.PostAccrual(new UtilityAccrualPostRequest
            {
                SupplierCode = "GWCL",
                CostKind = "water",
                PeriodStart = "2026-11-01",
                PeriodEnd = "2026-11-30",
            }, "Comfort Boateng"));
        Assert.Equal(409, duplicateAccrual.Status);
        Assert.Equal("Utility accrual · already raised", duplicateAccrual.State);

        stock.RecordBill(new SupplierBillCreateRequest
        {
            DocNo = "FB-8891",
            SupplierCode = "SUP-ECG",
            Description = "Power · November",
            IssuedDate = "2026-11-30",
            DueDate = "2026-12-15",
            Basis = "actual",
            ServiceFrom = "2026-11-01",
            ServiceTo = "2026-11-30",
            Currency = "GHS",
            Lines = new List<SupplierBillLineCreateRequest>
            {
                new()
                {
                    Item = "Electricity · 280 kWh",
                    CostKind = "electricity",
                    Quantity = 280,
                    Unit = "kWh",
                    UnitPriceMinor = 140,
                },
                new()
                {
                    Item = "Pumping · 450 kWh",
                    CostKind = "raw_water",
                    Quantity = 450,
                    Unit = "kWh",
                    UnitPriceMinor = 12,
                },
            },
        }, "Comfort Boateng");

        var accrued = payables.GetUtilityMonth("2026-11", "2026-12-01");
        Assert.Equal("November 2026 · closed · 1 accrued", accrued.StatusLine);
        Assert.Equal(51_000, accrued.UtilityTotalMinor);
        Assert.Equal(44_600, accrued.ElectricityTotalMinor);
        Assert.Equal(0, accrued.WaterTotalMinor);
        Assert.Equal(6_400, accrued.AccruedMinor);
        Assert.Equal(1, accrued.AccruedCount);
        Assert.Contains(accrued.Rows, row =>
            row.Utility == "Water supply" && row.Status == "Accrued"
            && row.AmountMinor == 6_400);
        Assert.All(accrued.Checks, check => Assert.True(check.Holds, check.Label));
        Assert.Contains(accrued.Checks, check =>
            check.Label == "Check · accruals 64.00 + bills 446.00 − reversal 0.00 = 510.00 utility expense"
            && check.Holds);
        Assert.Contains(accrued.Checks, check =>
            check.Label == "Check · 0 received + 1 accrued + 0 missing = 1 expected"
            && check.Holds);

        stock.RecordBill(new SupplierBillCreateRequest
        {
            DocNo = "FB-8921",
            SupplierCode = "GWCL",
            Description = "Water · November",
            IssuedDate = "2027-01-10",
            DueDate = "2027-02-10",
            Basis = "actual",
            ServiceFrom = "2026-11-01",
            ServiceTo = "2026-11-30",
            Currency = "GHS",
            Lines = new List<SupplierBillLineCreateRequest>
            {
                new()
                {
                    Item = "Water · 17 m³",
                    CostKind = "water",
                    Quantity = 17,
                    Unit = "m³",
                    UnitPriceMinor = 400,
                },
            },
        }, "Comfort Boateng");

        var reversed = payables.ListAccruals().Items.Single();
        Assert.Equal("Reversed", reversed.State);
        Assert.Equal("FB-8921", reversed.ReversedByBillDoc);
        Assert.Equal("UD-2611-01", reversed.DifferenceDocNo);
        Assert.Equal(400, reversed.DifferenceMinor);
        Assert.All(reversed.Checks, check => Assert.True(check.Holds, check.Label));

        var arrived = payables.GetUtilityMonth("2026-11", "2027-01-10");
        Assert.Equal("November 2026 · closed · 1 reversed", arrived.StatusLine);
        Assert.Equal(51_400, arrived.UtilityTotalMinor);
        Assert.Equal(6_800, arrived.WaterTotalMinor);
        Assert.Equal(400, arrived.DifferenceMinor);
        Assert.Equal(0, arrived.AccruedMinor);
        Assert.Equal(1, arrived.ReceivedCount);
        Assert.Equal(0, arrived.AccruedCount);
        Assert.Equal(0, arrived.MissingCount);
        Assert.Contains(arrived.Lanes, lane =>
            lane.Caption == "Difference · GH¢" && lane.Value == "+4.00");
        Assert.All(arrived.Checks, check => Assert.True(check.Holds, check.Label));
        Assert.Contains(arrived.Checks, check =>
            check.Label == "Check · accruals 64.00 + bills 514.00 − reversal 64.00 = 514.00 utility expense"
            && check.Holds);
        Assert.Contains(arrived.Checks, check =>
            check.Label == "Check · accrual 64.00 + difference 4.00 = 68.00 bill"
            && check.Holds);
        Assert.Contains(arrived.Checks, check =>
            check.Label == "Check · 1 received + 0 accrued + 0 missing = 1 expected"
            && check.Holds);

        var beforeIssue = payables.GetUtilityMonth("2026-11", "2026-12-01");
        Assert.Equal(44_600, beforeIssue.UtilityTotalMinor);

        Assert.ThrowsAny<Exception>(() => db.Exec(
            "UPDATE utility_accruals SET amount_minor = 0 WHERE accrual_no = 'UA-0001'"));
        Assert.ThrowsAny<Exception>(() => db.Exec(
            "UPDATE utility_accrual_reversals SET difference_minor = 0 WHERE accrual_no = 'UA-0001'"));
        Assert.ThrowsAny<Exception>(() => db.Exec(
            "UPDATE utility_difference_docs SET amount_minor = 0 WHERE doc_no = 'UD-2611-01'"));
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
