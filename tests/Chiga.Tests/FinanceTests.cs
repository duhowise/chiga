using Chiga.Core;
using Xunit;

namespace Chiga.Tests;

public class FinanceTests
{
    private static readonly DateTimeOffset FixedNow = new(2026, 12, 31, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Recurring_Asset_Depreciation_And_Loan_Post_To_Ledger_And_Periods()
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
        var stock = new StockStore(db, () => now);
        stock.CreateSupplier(new SupplierCreateRequest
        {
            Code = "SUP-RENT",
            Name = "Ashaiman Landlord",
            Type = "landlord",
        }, "owner");

        var finance = new FinanceStore(db, () => now);
        var template = finance.CreateRecurring(new RecurringTemplateCreateRequest
        {
            Name = "Shop rent",
            Category = "rent",
            SupplierCode = "SUP-RENT",
            ExpectedMinor = 20_000,
            Frequency = "monthly",
            NextDue = "2026-12-05",
            Evidence = "tenancy agreement",
        }, "owner");
        Assert.Equal("REC-0001", template.TemplateNo);
        Assert.Equal(0, db.Exec(
            "SELECT COUNT(*) AS n FROM payables_supplier_bills").Rows[0].GetInt64("n"));
        var occurrence = finance.PostRecurringOccurrence("REC-0001", new RecurringOccurrenceRequest
        {
            BusinessDate = "2026-12-05",
            ActualMinor = 20_000,
            Evidence = "December rent invoice",
        }, "owner");
        Assert.Equal("RECB-0001", occurrence.BillDocNo);
        Assert.Equal("2027-01-05", occurrence.Template.NextDue);
        Assert.Equal(20_000, new PayablesStore(db, () => now)
            .GetRegister("2026-12-31").PayablesMinor);
        var duplicate = Assert.Throws<ConfigurationRefusalException>(() =>
            finance.PostRecurringOccurrence("REC-0001", new RecurringOccurrenceRequest
            {
                BusinessDate = "2026-12-05",
                ActualMinor = 20_000,
                Evidence = "duplicate",
            }, "owner"));
        Assert.Equal(409, duplicate.Status);
        Assert.Equal("Recurring · already posted", duplicate.State);

        var asset = finance.RegisterAsset(new FixedAssetCreateRequest
        {
            AcquisitionDate = "2026-12-02",
            Name = "Sealing machine #3",
            Category = "machinery",
            CostMinor = 120_000,
            ResidualMinor = 0,
            UsefulLifeMonths = 12,
            AccountCode = "CASH-01",
            Evidence = "supplier invoice 991",
        }, "owner");
        Assert.Equal("FA-0001", asset.AssetNo);
        Assert.Equal(10_000, asset.MonthlyDepreciationMinor);
        Assert.Equal(380_000, new CashBookStore(db, () => now)
            .GetCashBook("2026-12-31").Totals.ClosingMinor);
        var depreciation = finance.PostDepreciation(new DepreciationPostRequest
        {
            PeriodKey = "2026-12",
            BusinessDate = "2026-12-31",
            Evidence = "December depreciation",
        }, "owner");
        Assert.Equal(10_000, depreciation.TotalMinor);
        var duplicateDepreciation = Assert.Throws<ConfigurationRefusalException>(() =>
            finance.PostDepreciation(new DepreciationPostRequest
            {
                PeriodKey = "2026-12",
                BusinessDate = "2026-12-31",
                Evidence = "duplicate",
            }, "owner"));
        Assert.Equal(409, duplicateDepreciation.Status);
        Assert.Equal("Depreciation · already posted", duplicateDepreciation.State);
        Assert.Equal(110_000, finance.ListAssets().Items.Single().NetBookValueMinor);

        var loan = finance.CreateLoan(new LoanCreateRequest
        {
            LenderName = "Ghana SME Bank",
            PrincipalMinor = 100_000,
            AnnualRateBps = 1_200,
            TermMonths = 2,
            StartDate = "2026-12-01",
            AccountCode = "CASH-01",
            Evidence = "facility letter",
        }, "owner");
        Assert.Equal("LN-0001", loan.LoanNo);
        Assert.Equal(2, loan.Schedule.Count);
        Assert.Equal(50_000, loan.Schedule[0].PrincipalMinor);
        Assert.Equal(1_000, loan.Schedule[0].InterestMinor);
        Assert.Equal(500, loan.Schedule[1].InterestMinor);
        Assert.Equal(480_000, new CashBookStore(db, () => now)
            .GetCashBook("2026-12-31").Totals.ClosingMinor);
        var paid = finance.PostLoanPayment("LN-0001", new LoanPaymentRequest
        {
            InstallmentNo = 1,
            BusinessDate = "2026-12-31",
            AccountCode = "CASH-01",
            Evidence = "direct debit 1",
        }, "owner");
        Assert.Equal(50_000, paid.Loan.OutstandingPrincipalMinor);
        Assert.Equal(429_000, new CashBookStore(db, () => now)
            .GetCashBook("2026-12-31").Totals.ClosingMinor);
        var duplicatePayment = Assert.Throws<ConfigurationRefusalException>(() =>
            finance.PostLoanPayment("LN-0001", new LoanPaymentRequest
            {
                InstallmentNo = 1,
                BusinessDate = "2026-12-31",
                AccountCode = "CASH-01",
                Evidence = "duplicate",
            }, "owner"));
        Assert.Equal(409, duplicatePayment.Status);
        Assert.Equal("Loan · installment already paid", duplicatePayment.State);

        var reporting = new ReportingStore(db, () => now);
        var trial = reporting.GetTrialBalance("2026-12-31", null);
        Assert.Equal(0, trial.DifferenceMinor);
        Assert.Equal(429_000, Balance(trial, "11" + "00"));
        Assert.Equal(120_000, Balance(trial, "15" + "00"));
        Assert.Equal(-10_000, Balance(trial, "15" + "10"));
        Assert.Equal(-20_000, Balance(trial, "21" + "00"));
        Assert.Equal(-50_000, Balance(trial, "26" + "00"));
        Assert.Equal(-500_000, Balance(trial, "31" + "00"));
        Assert.Equal(10_000, Balance(trial, "56" + "00"));
        Assert.Equal(1_000, Balance(trial, "57" + "00"));
        var statements = reporting.GetStatements("2026-12-31", null);
        Assert.Equal(-31_000, statements.NetMinor);
        Assert.True(statements.BalanceSheetBalanced);
        Assert.True(statements.CashFlowBalanced);
        Assert.Equal(429_000, statements.CashClosingMinor);
        Assert.Contains(statements.ProfitAndLossLines,
            line => line.Label == "Rent" && line.AmountMinor == -20_000);
        Assert.Contains(statements.ProfitAndLossLines,
            line => line.Label == "Depreciation" && line.AmountMinor == -10_000);
        Assert.Contains(statements.ProfitAndLossLines,
            line => line.Label == "Interest expense" && line.AmountMinor == -1_000);
    }

    private static long Balance(TrialBalanceResponse trial, string code)
        => trial.Rows.Single(row => row.Code == code).ClosingMinor;
}
