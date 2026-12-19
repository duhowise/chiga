using Chiga.Core;
using Xunit;

namespace Chiga.Tests;

public class TaxBreadthTests
{
    private static readonly DateTimeOffset FixedNow = new(2026, 12, 31, 18, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Paye_From_Payroll_And_Corporate_Tax_From_Profit_Tie_To_Filed_Returns()
    {
        using var db = new SqliteTenantDatabase();
        var now = FixedNow;
        var at = now.ToString("O");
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
        var payroll = new PayrollStore(db, () => now);
        payroll.CreateEmployee(new PayrollEmployeeCreateRequest
        {
            Code = "E-01",
            Name = "Yaw Supervisor",
            PayBasis = "monthly",
            RateMinor = 100_000,
        }, "owner");
        payroll.PostRun(new PayrollRunPostRequest
        {
            RunNo = "PR-0001",
            PeriodKey = "2026-12",
            BusinessDate = "2026-12-31",
            PayAccountCode = "CASH-01",
            Note = "December payroll",
            Lines = new List<PayrollRunLineRequest>
            {
                new()
                {
                    EmployeeCode = "E-01",
                    DaysWorked = 22,
                    GrossMinor = 100_000,
                    Deductions = new List<PayrollDeductionRequest>
                    {
                        new() { Code = "PAYE", Label = "PAYE", AmountMinor = 12_000 },
                    },
                    EmployerContributions = new List<PayrollDeductionRequest>
                    {
                        new() { Code = "SSNIT-ER", Label = "Employer SSNIT", AmountMinor = 7_500 },
                    },
                },
            },
        }, "owner");

        db.Exec(
            "INSERT INTO sale_documents(" +
            "doc_no, doc_type, status, business_date, due_date, customer_code, customer_name, " +
            "trip_no, stop_seq, rider_name, vehicle_plate, currency, product_sku, product_name, " +
            "subtotal_minor, discount_minor, tax_minor, tax_code, total_minor, cash_minor, " +
            "momo_minor, credit_minor, variance_minor, posted_at, posted_by, created_at) " +
            "VALUES ('SD-CIT-01', 'sale_receipt', 'posted', '2026-12-31', NULL, 'C-01', " +
            "'Maame Serwaa Provisions', 'T-CIT', 1, 'Musah', 'GT-4521-24', 'GHS', " +
            "'SACHET-BAG', 'Sachet water · bag', 300000, 0, 0, '', 300000, 300000, 0, 0, " +
            "0, ?, 'owner', ?)",
            at, at);
        db.Exec(
            "INSERT INTO sale_document_lines(" +
            "doc_no, seq, product_sku, product_name, quantity, unit_price_minor, " +
            "discount_minor, tax_minor, line_total_minor) " +
            "VALUES ('SD-CIT-01', 1, 'SACHET-BAG', 'Sachet water · bag', 250, 1200, 0, 0, 300000)");

        var tax = new TaxBreadthStore(db, () => now);
        var paye = tax.GetPaye("2026-12");
        Assert.Equal(100_000, paye.GrossMinor);
        Assert.Equal(12_000, paye.TaxWithheldMinor);
        Assert.Equal(7_500, paye.EmployerCostMinor);
        Assert.Equal(1, paye.RunCount);
        Assert.False(paye.Filed);
        var filedPaye = tax.FilePaye("2026-12", "owner");
        Assert.Equal("PAYE-0001", filedPaye.FilingNo);
        Assert.Equal(12_000, filedPaye.TaxWithheldMinor);
        var duplicatePaye = Assert.Throws<ConfigurationRefusalException>(() =>
            tax.FilePaye("2026-12", "owner"));
        Assert.Equal(409, duplicatePaye.Status);
        Assert.Equal("Payroll tax · already filed", duplicatePaye.State);
        Assert.True(tax.GetPaye("2026-12").Filed);

        var corporate = tax.GetCorporate("2026", 2_500);
        Assert.Equal(300_000, corporate.RevenueMinor);
        Assert.Equal(107_500, corporate.ExpensesMinor);
        Assert.Equal(192_500, corporate.TaxableProfitMinor);
        Assert.Equal(48_125, corporate.TaxMinor);
        Assert.Equal("25%", corporate.RateLabel);
        var filedCorporate = tax.FileCorporate(new CorporateTaxFilingRequest
        {
            Year = "2026",
            TaxRateBps = 2_500,
            Note = "annual return",
        }, "owner");
        Assert.Equal("CIT-0001", filedCorporate.FilingNo);
        Assert.Equal(48_125, filedCorporate.TaxMinor);
        var duplicateCorporate = Assert.Throws<ConfigurationRefusalException>(() =>
            tax.FileCorporate(new CorporateTaxFilingRequest
            {
                Year = "2026",
                TaxRateBps = 2_500,
            }, "owner"));
        Assert.Equal(409, duplicateCorporate.Status);
        Assert.Equal("Corporate tax · already filed", duplicateCorporate.State);
        var locked = tax.GetCorporate("2026", 1_000);
        Assert.Equal(2_500, locked.TaxRateBps);
        Assert.Equal(48_125, locked.TaxMinor);
        Assert.True(locked.Filed);
        Assert.Single(tax.ListFilings().PayeFilings);
        Assert.Single(tax.ListFilings().CorporateFilings);
        var invalidRate = Assert.Throws<ConfigurationRefusalException>(() =>
            tax.GetCorporate("2027", 10_001));
        Assert.Equal(422, invalidRate.Status);
        Assert.Equal("Corporate tax · rate invalid", invalidRate.State);
    }
}
