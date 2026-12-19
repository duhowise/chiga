using Chiga.Core;
using Xunit;

namespace Chiga.Tests;

public class PayrollTests
{
    private static readonly DateTimeOffset FixedNow = new(2026, 12, 31, 16, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Payroll_Run_Posts_Net_Pay_Deductions_Employer_Cost_And_Is_Idempotent()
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
            Evidence = "cash count 30 November",
        }, "owner");

        var payroll = new PayrollStore(db, () => now);
        var daily = payroll.CreateEmployee(new PayrollEmployeeCreateRequest
        {
            Code = "E-DAILY",
            Name = "Ama Packer",
            PayBasis = "daily",
            RateMinor = 4_000,
        }, "owner");
        Assert.Equal("daily", daily.PayBasis);
        var monthly = payroll.CreateEmployee(new PayrollEmployeeCreateRequest
        {
            Code = "E-MONTH",
            Name = "Yaw Supervisor",
            PayBasis = "monthly",
            RateMinor = 80_000,
        }, "owner");
        Assert.Equal("monthly", monthly.PayBasis);
        var duplicateEmployee = Assert.Throws<ConfigurationRefusalException>(() =>
            payroll.CreateEmployee(new PayrollEmployeeCreateRequest
            {
                Code = "e-daily",
                Name = "Duplicate",
                PayBasis = "daily",
                RateMinor = 4_000,
            }, "owner"));
        Assert.Equal(409, duplicateEmployee.Status);
        Assert.Equal("Payroll · employee exists", duplicateEmployee.State);

        var advance = payroll.PostAdvance(new PayrollAdvanceRequest
        {
            EmployeeCode = "E-DAILY",
            BusinessDate = "2026-12-15",
            AmountMinor = 10_000,
            PayAccountCode = "CASH-01",
            Evidence = "signed advance slip",
        }, "owner");
        Assert.Equal("ADV-0001", advance.AdvanceNo);
        Assert.Equal(10_000, advance.OutstandingMinor);
        Assert.Equal(10_000, payroll.ListEmployees().Items
            .Single(item => item.Code == "E-DAILY").AdvanceBalanceMinor);
        Assert.Equal(490_000, new CashBookStore(db, () => now)
            .GetCashBook("2026-12-15").Totals.ClosingMinor);

        var request = new PayrollRunPostRequest
        {
            RunNo = "PAY-2026-12",
            PeriodKey = "2026-12",
            BusinessDate = "2026-12-31",
            PayAccountCode = "CASH-01",
            Note = "December payroll",
            Lines = new List<PayrollRunLineRequest>
            {
                new()
                {
                    EmployeeCode = "E-DAILY",
                    DaysWorked = 5,
                    AdvanceRepaymentMinor = 5_000,
                    Deductions = new List<PayrollDeductionRequest>
                    {
                        new() { Code = "PAYE", Label = "PAYE", AmountMinor = 2_000 },
                        new() { Code = "SSNIT-EE", Label = "SSNIT employee", AmountMinor = 1_000 },
                    },
                    EmployerContributions = new List<PayrollDeductionRequest>
                    {
                        new() { Code = "SSNIT-ER", Label = "SSNIT employer", AmountMinor = 2_500 },
                    },
                },
                new()
                {
                    EmployeeCode = "E-MONTH",
                    Deductions = new List<PayrollDeductionRequest>
                    {
                        new() { Code = "PAYE", Label = "PAYE", AmountMinor = 10_000 },
                    },
                    EmployerContributions = new List<PayrollDeductionRequest>
                    {
                        new() { Code = "SSNIT-ER", Label = "SSNIT employer", AmountMinor = 5_000 },
                    },
                },
            },
        };
        var posted = payroll.PostRun(request, "owner");
        Assert.Equal("posted", posted.Status);
        Assert.Equal(100_000, posted.GrossMinor);
        Assert.Equal(13_000, posted.DeductionMinor);
        Assert.Equal(5_000, posted.AdvanceRepaymentMinor);
        Assert.Equal(82_000, posted.NetMinor);
        Assert.Equal(7_500, posted.EmployerCostMinor);
        Assert.Equal(12_000, posted.TaxWithheldMinor);
        Assert.Equal(2, posted.Lines.Count);
        Assert.Equal(12_000, posted.Lines[0].NetMinor);
        Assert.Equal(70_000, posted.Lines[1].NetMinor);
        Assert.Equal(1, payroll.ListRuns().Count);
        Assert.Equal("PAY-2026-12", payroll.GetRun("pay-2026-12")!.RunNo);
        Assert.Equal(5_000, payroll.ListAdvances().Items.Single().OutstandingMinor);
        Assert.Equal(5_000, payroll.ListEmployees().Items
            .Single(item => item.Code == "E-DAILY").AdvanceBalanceMinor);
        Assert.Equal(408_000, new CashBookStore(db, () => now)
            .GetCashBook("2026-12-31").Totals.ClosingMinor);

        var duplicate = Assert.Throws<ConfigurationRefusalException>(() =>
            payroll.PostRun(request, "owner"));
        Assert.Equal(409, duplicate.Status);
        Assert.Equal("Payroll · already posted", duplicate.State);
        Assert.Equal(1, payroll.ListRuns().Count);
        Assert.Equal(1, db.Exec(
            "SELECT COUNT(*) AS n FROM money_movements WHERE kind = 'payroll_payout'")
            .Rows[0].GetInt64("n"));
        Assert.Equal(408_000, new CashBookStore(db, () => now)
            .GetCashBook("2026-12-31").Totals.ClosingMinor);

        var reporting = new ReportingStore(db, () => now);
        var trial = reporting.GetTrialBalance("2026-12-31", null);
        Assert.Equal(0, trial.DifferenceMinor);
        Assert.Equal(408_000, Balance(trial, "11" + "00"));
        Assert.Equal(5_000, Balance(trial, "14" + "00"));
        Assert.Equal(-12_000, Balance(trial, "22" + "00"));
        Assert.Equal(-8_500, Balance(trial, "24" + "00"));
        Assert.Equal(-500_000, Balance(trial, "31" + "00"));
        Assert.Equal(100_000, Balance(trial, "53" + "20"));
        Assert.Equal(7_500, Balance(trial, "53" + "70"));
        var statements = reporting.GetStatements("2026-12-31", null);
        Assert.Equal(0, statements.SalesMinor);
        Assert.Equal(-107_500, statements.NetMinor);
        Assert.Contains(statements.ProfitAndLossLines,
            line => line.Label == "Salaries and wages" && line.AmountMinor == -100_000);
        Assert.Contains(statements.ProfitAndLossLines,
            line => line.Label == "Employer contributions" && line.AmountMinor == -7_500);
        Assert.True(statements.ProfitAndLossBalanced);
        Assert.True(statements.BalanceSheetBalanced);
        Assert.True(statements.CashFlowBalanced);
        Assert.Equal(408_000, statements.CashClosingMinor);
        var owner = reporting.GetOwnerOverview("2026-12-31");
        Assert.Equal(-107_500, owner.MoneyIn.NetMinor);
        Assert.Equal(408_000, owner.Positions.Single(row => row.Key == "cash").ValueMinor);
    }

    private static long Balance(TrialBalanceResponse trial, string code)
        => trial.Rows.Single(row => row.Code == code).ClosingMinor;
}
