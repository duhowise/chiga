using Chiga.Core;
using Xunit;

namespace Chiga.Tests;

public class TaxReturnTests
{
    private static readonly DateTimeOffset FixedNow = new(2026, 12, 1, 9, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Return_Parts_Are_Separate_Register_Ties_And_Filing_Locks_Period()
    {
        using var db = new SqliteTenantDatabase();
        TenantMigrations.ApplyPending(db, () => FixedNow);
        InsertLineAndProduct(db, "bottled", "BOTTLED-24", "Bottled water · 24 × 500 ml", "TAX-STD");
        var rates = new TaxRateStore(db, () => FixedNow);
        rates.Create(new TaxRateCreateRequest
        {
            Code = "TAX-STD",
            Name = "Standard test rate",
            LineCode = "bottled",
            Base = "line_net",
            EffectiveFrom = "2026-01-01",
            Parts = new List<TaxRatePartRequest>
            {
                Part(1, "VAT", 15m, "2200"),
                Part(2, "NHIL", 2.5m, "2201"),
                Part(3, "GETFund", 2.5m, "2202"),
            },
        }, "Owner");

        InsertSaleDocument(db, "SR-1201-01", "sale_receipt", "2026-12-01", "BOTTLED-24",
            "Bottled water · 24 × 500 ml", "TAX-STD", 10_100, 10_100, 0);
        InsertSupplierBill(db, "FB-TAX-01", "2026-12-10", 100);

        var tax = new TaxReturnStore(db, () => FixedNow);
        var ret = tax.GetReturn("2026-12");
        Assert.Equal("2026-12", ret.Period);
        Assert.Equal("December 2026", ret.PeriodName);
        Assert.Equal("1 Dec – 31 Dec 2026", ret.PeriodLabel);
        Assert.Equal("Documents as posted", ret.Basis);
        Assert.Equal("Open · not filed", ret.StatusLabel);
        Assert.Equal("Open · day 1 of 31", ret.StatusLine);
        Assert.Equal("Taxable supplies · one configured line", ret.Subtitle);
        var line = Assert.Single(ret.Lines);
        Assert.Equal("Bottled · 500 ml", line.Line);
        Assert.Equal("TAX-STD", line.RateCode);
        Assert.Equal("taxable", line.Designation);
        Assert.Equal(10_100, line.ValueMinor);
        Assert.Equal(10_100, line.TaxableBaseMinor);
        Assert.Equal(3, line.Parts.Count);
        Assert.Equal(new[] { 1_515L, 253L, 253L }, line.Parts.Select(part => part.TaxMinor).ToArray());
        Assert.Equal(2_021, line.TotalTaxMinor);
        Assert.NotEqual(2_020, line.TotalTaxMinor);
        Assert.Equal(2_021, ret.OutputTaxMinor);
        Assert.Equal(100, ret.Input.ChargedMinor);
        Assert.Equal(100, ret.Input.ClaimableMinor);
        Assert.Equal(0, ret.Input.NotClaimableMinor);
        Assert.True(ret.Input.Holds);
        Assert.Equal(1_921, ret.Position.NetPayableMinor);
        Assert.Equal("no · period open", ret.Position.FiledLabel);
        Assert.All(ret.Checks, check => Assert.True(check.Holds, check.Label));
        Assert.Contains(ret.Checks, check => check.Label == "Check · register = return");

        var register = tax.GetRegister("2026-12");
        Assert.Single(register.Families);
        Assert.Equal(1, register.DocumentCount);
        Assert.Equal(10_100, register.ValueMinor);
        Assert.Equal(2_021, register.OutputTaxMinor);
        Assert.Equal(2_021, register.ReturnOutputTaxMinor);
        Assert.True(register.TiesToReturn);
        Assert.All(register.Checks, check => Assert.True(check.Holds, check.Label));

        var filing = tax.FileReturn(new TaxFilingRequest
        {
            Period = "2026-12",
            Note = "December return checked",
        }, "Comfort Boateng");
        Assert.Equal("TF-0001", filing.FilingNo);
        Assert.Equal("filed", filing.Status);
        Assert.Equal("Filed · locked", filing.StatusLabel);
        Assert.Equal(2_021, filing.OutputTaxMinor);
        Assert.Equal(1_921, filing.NetPayableMinor);
        Assert.Equal("Comfort Boateng", filing.FiledBy);
        Assert.Equal("December return checked", filing.Note);
        Assert.Single(tax.ListFilings().Items);

        var filed = tax.GetReturn("2026-12");
        Assert.True(filed.Filed);
        Assert.Equal("filed", filed.Status);
        Assert.Equal("Filed · locked", filed.StatusLabel);
        Assert.Equal("yes · locked", filed.Position.FiledLabel);
        Assert.Equal("TF-0001", filed.Filing!.FilingNo);
        Assert.True(tax.GetRegister("2026-12").Filed);

        var duplicate = Assert.Throws<ConfigurationRefusalException>(() =>
            tax.FileReturn(new TaxFilingRequest { Period = "2026-12" }, "Comfort Boateng"));
        Assert.Equal(409, duplicate.Status);
        Assert.Equal("Tax return · already filed", duplicate.State);

        Assert.ThrowsAny<Exception>(() => db.Exec(
            "UPDATE tax_filings SET note = 'rewritten' WHERE filing_no = 'TF-0001'"));
        Assert.ThrowsAny<Exception>(() => db.Exec(
            "DELETE FROM tax_filings WHERE filing_no = 'TF-0001'"));
    }

    [Fact]
    public void Exempt_Rate_Reports_Supplies_With_Zero_Base_And_Files_Nil_Return()
    {
        using var db = new SqliteTenantDatabase();
        TenantMigrations.ApplyPending(db, () => FixedNow);
        InsertLineAndProduct(db, "sachet", "SACHET-500-30", "Sachet water, bag of 30",
            "TAX-EXEMPT");
        var rates = new TaxRateStore(db, () => FixedNow);
        rates.Create(new TaxRateCreateRequest
        {
            Code = "TAX-EXEMPT",
            Name = "Exempt test rate",
            LineCode = "sachet",
            Base = "line_net",
            EffectiveFrom = "2026-01-01",
            Parts = new List<TaxRatePartRequest>
            {
                Part(1, "Excise", 0m, "2200"),
            },
        }, "Owner");
        InsertSaleDocument(db, "SR-1201-02", "sale_receipt", "2026-12-01", "SACHET-500-30",
            "Sachet water, bag of 30", "TAX-EXEMPT", 570_000, 570_000, 0);

        var tax = new TaxReturnStore(db, () => FixedNow);
        var ret = tax.GetReturn("2026-12");
        Assert.Equal("Exempt supplies · one configured line", ret.Subtitle);
        var line = Assert.Single(ret.Lines);
        Assert.Equal("Sachet · 500 ml", line.Line);
        Assert.Equal("exempt", line.Designation);
        Assert.Equal(570_000, line.ValueMinor);
        Assert.Equal(0, line.TaxableBaseMinor);
        Assert.Equal(0, line.TotalTaxMinor);
        Assert.Equal(0, ret.OutputTaxMinor);
        Assert.Equal("0.0 % · exempt", ret.Regime.RateInForceLabel);
        Assert.All(ret.Checks, check => Assert.True(check.Holds, check.Label));

        var register = tax.GetRegister("2026-12");
        var family = Assert.Single(register.Families);
        Assert.Equal("Sale receipts · cash", family.Family);
        Assert.Equal("SR-1201-02", family.Range);
        Assert.Equal(1, family.Count);
        Assert.Equal(570_000, family.ValueMinor);
        Assert.True(register.TiesToReturn);

        var filing = tax.FileReturn(new TaxFilingRequest { Period = "2026-12" }, "Comfort Boateng");
        Assert.Equal("TF-0001", filing.FilingNo);
        Assert.Equal(0, filing.OutputTaxMinor);
        Assert.Equal("TF-0001", tax.GetReturn("2026-12").Filing!.FilingNo);
    }

    private static TaxRatePartRequest Part(int seq, string name, decimal percent, string postingKey)
        => new()
        {
            Seq = seq,
            Name = name,
            Percent = percent,
            AmountType = "percent",
            Direction = "output",
            Inclusive = false,
            PostingKey = postingKey,
            Base = "line_net",
        };

    private static void InsertLineAndProduct(
        SqliteTenantDatabase db,
        string lineCode,
        string sku,
        string name,
        string taxRateCode)
    {
        db.Exec(
            "INSERT INTO configuration_product_lines(" +
            "code, atomic_unit, units_per_sellable, unit_volume_ml, returnable, created_at) " +
            "VALUES (?, 'bag', 30, 500, 0, '2026-01-01T00:00:00Z')",
            lineCode);
        db.Exec(
            "INSERT INTO configuration_products(" +
            "sku, line_code, name, volume_ml, shelf_life_days, tax_rate_code, created_at) " +
            "VALUES (?, ?, ?, 15000, 90, ?, '2026-01-01T00:00:00Z')",
            sku,
            lineCode,
            name,
            taxRateCode);
    }

    private static void InsertSaleDocument(
        SqliteTenantDatabase db,
        string docNo,
        string docType,
        string businessDate,
        string sku,
        string productName,
        string taxCode,
        long totalMinor,
        long cashMinor,
        long creditMinor)
    {
        db.Exec(
            "INSERT INTO sale_documents(" +
            "doc_no, doc_type, status, business_date, customer_code, customer_name, trip_no, " +
            "stop_seq, rider_name, vehicle_plate, currency, product_sku, product_name, " +
            "subtotal_minor, discount_minor, tax_minor, tax_code, total_minor, cash_minor, " +
            "momo_minor, credit_minor, variance_minor, posted_at, posted_by, created_at) " +
            "VALUES (?, ?, 'posted', ?, 'C-001', 'Customer', 'T-1', 1, 'Rider', 'GT-1', 'GHS', " +
            "?, ?, ?, 0, 0, ?, ?, ?, 0, ?, 0, ?, 'Tester', ?)",
            docNo,
            docType,
            businessDate,
            sku,
            productName,
            totalMinor,
            taxCode,
            totalMinor,
            cashMinor,
            creditMinor,
            businessDate + "T18:00:00Z",
            businessDate + "T18:00:00Z");
        db.Exec(
            "INSERT INTO sale_document_lines(" +
            "doc_no, seq, product_sku, product_name, quantity, unit_price_minor, " +
            "discount_minor, tax_minor, line_total_minor) " +
            "VALUES (?, 1, ?, ?, 1, ?, 0, 0, ?)",
            docNo,
            sku,
            productName,
            totalMinor,
            totalMinor);
    }

    private static void InsertSupplierBill(
        SqliteTenantDatabase db,
        string docNo,
        string issuedDate,
        long taxMinor)
    {
        db.Exec(
            "INSERT INTO payables_supplier_bills(" +
            "doc_no, supplier_code, supplier_name, description, issued_date, due_date, basis, " +
            "currency, net_minor, tax_minor, total_minor, status, created_by, created_at) " +
            "VALUES (?, 'SUP-1', 'Supplier', 'Taxed supply', ?, ?, 'actual', 'GHS', ?, ?, ?, " +
            "'open', 'Tester', '2026-12-10T09:00:00Z')",
            docNo,
            issuedDate,
            issuedDate,
            1_000,
            taxMinor,
            1_000 + taxMinor);
    }
}
