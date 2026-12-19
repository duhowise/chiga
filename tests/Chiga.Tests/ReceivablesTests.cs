using Chiga.Core;
using Xunit;

namespace Chiga.Tests;

public class ReceivablesTests
{
    private static readonly DateTimeOffset FixedNow = new(2026, 12, 17, 9, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Fixture_Debtors_Register_And_Statement_Tie_To_Posted_Invoices()
    {
        using var db = new SqliteTenantDatabase();
        var fixture = new FixtureStore(db, "ashaiman", () => FixedNow);
        fixture.Load(FixtureJson());
        SeedCustomersAndRoute(db);
        var receivables = new ReceivablesStore(db, () => FixedNow);

        var debtors = receivables.GetDebtors("2026-12-01", null, null);
        Assert.Equal("2026-12-01", debtors.AsOf);
        Assert.Equal(2, debtors.AllCount);
        Assert.Equal(0, debtors.OverdueCount);
        Assert.Equal(0, debtors.OverLimitCount);
        Assert.Equal(24_000, debtors.TotalOwedMinor);
        Assert.Equal(0, debtors.TotalCreditMinor);
        Assert.Equal(2, debtors.CustomerOwedCount);
        Assert.Equal("GH¢ 240.00 owed by 2 customers", debtors.TotalLabel);
        Assert.Equal(
            "Customer credits · 0.00 · never netted into the debt",
            debtors.CreditsLabel);
        Assert.Equal("Aging · from due date", debtors.AgingNote);
        Assert.Equal("Excludes · consignment, deposits", debtors.ExcludesNote);
        Assert.Equal("Pays the oldest bill first", debtors.AllocationNote);
        Assert.Equal(2, debtors.Rows.Count);

        var maame = debtors.Rows.Single(row => row.CustomerCode == "C-001");
        Assert.Equal("Maame Serwaa Provisions", maame.CustomerName);
        Assert.Equal("ASH-01", maame.Route);
        Assert.Equal("ASH-01 Ashaiman", maame.RouteName);
        Assert.Equal(14_400, maame.BalanceMinor);
        Assert.Equal(0, maame.CreditMinor);
        Assert.Equal(14_400, maame.CurrentMinor);
        Assert.Equal(0, maame.Days1To30Minor);
        Assert.Equal("2026-12-08", maame.OldestDueDate);
        Assert.Equal("8 Dec 2026", maame.OldestDueLabel);
        Assert.Equal(20_000, maame.LimitMinor);
        Assert.Equal(5_600, maame.AvailableMinor);
        Assert.Equal("—", maame.LastPaymentLabel);

        var golden = debtors.Rows.Single(row => row.CustomerCode == "C-002");
        Assert.Equal("Golden Spoon Chop Bar", golden.CustomerName);
        Assert.Equal(9_600, golden.BalanceMinor);
        Assert.Equal(9_600, golden.CurrentMinor);
        Assert.Equal(15_000, golden.LimitMinor);
        Assert.Equal(5_400, golden.AvailableMinor);
        Assert.All(debtors.Checks, check => Assert.True(check.Holds, check.Label));

        var overdue = receivables.GetDebtors("2026-12-13", "overdue", null);
        Assert.Equal(2, overdue.AllCount);
        Assert.Equal(2, overdue.OverdueCount);
        Assert.Equal(2, overdue.Rows.Count);
        Assert.Equal(24_000, overdue.Days1To30Minor);
        Assert.Equal(0, overdue.CurrentMinor);
        Assert.All(overdue.Rows, row =>
        {
            Assert.Equal(0, row.CurrentMinor);
            Assert.True(row.Days1To30Minor > 0);
            Assert.True(row.Overdue);
        });

        var overLimit = receivables.GetDebtors("2026-12-01", "over_limit", null);
        Assert.Empty(overLimit.Rows);
        var badFilter = Assert.Throws<ConfigurationRefusalException>(() =>
            receivables.GetDebtors("2026-12-01", "bucket", null));
        Assert.Equal(422, badFilter.Status);
        Assert.Equal("Debtors · filter invalid", badFilter.State);

        var statement = receivables.GetStatement(
            "C-001", "2026-12-01", "2026-12-13", "Comfort Boateng");
        Assert.Equal("Statement of account", statement.DocumentType);
        Assert.Equal("C-001", statement.CustomerCode);
        Assert.Equal("Maame Serwaa Provisions", statement.CustomerName);
        Assert.Equal("ASH-01 Ashaiman", statement.RouteName);
        Assert.Equal("2026-12-01", statement.PeriodStart);
        Assert.Equal("2026-12-13", statement.PeriodEnd);
        Assert.Equal("1 Dec – 13 Dec 2026", statement.PeriodLabel);
        Assert.Equal("As of 13 Dec 2026 · page 1 of 1", statement.AsOfLabel);
        Assert.Equal("Net 7", statement.TermsLabel);
        Assert.Equal("GH¢", statement.CurrencyMark);
        Assert.Equal(20_000, statement.LimitMinor);
        Assert.Equal(5_600, statement.AvailableMinor);
        Assert.Equal(0, statement.OpeningMinor);
        Assert.Equal(14_400, statement.InvoicedMinor);
        Assert.Equal(0, statement.PaidMinor);
        Assert.Equal(0, statement.CreditedMinor);
        Assert.Equal(0, statement.WrittenOffMinor);
        Assert.Equal(0, statement.CreditBalanceMinor);
        Assert.Equal(14_400, statement.ClosingMinor);
        Assert.Single(statement.Invoices);
        var invoice = statement.Invoices[0];
        Assert.Equal("INV-0891", invoice.Invoice);
        Assert.Equal("1 Dec 2026", invoice.DateLabel);
        Assert.Equal("8 Dec 2026", invoice.DueLabel);
        Assert.Equal(14_400, invoice.InvoicedMinor);
        Assert.Equal(0, invoice.PaidMinor);
        Assert.Equal(0, invoice.CreditedMinor);
        Assert.Equal(0, invoice.WrittenOffMinor);
        Assert.Equal(14_400, invoice.OutstandingMinor);
        Assert.Equal(0, statement.Aging.CurrentMinor);
        Assert.Equal(14_400, statement.Aging.Days1To30Minor);
        Assert.Equal(0, statement.Aging.Days31To60Minor);
        Assert.Equal(0, statement.Aging.Days61To90Minor);
        Assert.Equal(0, statement.Aging.Over90Minor);
        Assert.Equal(14_400, statement.Aging.TotalMinor);
        Assert.Equal("MTN MoMo · merchant 0244000001", statement.PaymentTitle);
        Assert.Equal("Quote the invoice number", statement.PaymentHint);
        Assert.Equal("Comfort Boateng · 13 Dec 2026", statement.PreparedBy);
        Assert.Equal("NsuoSika · Ashaiman Pure Water", statement.FooterLeft);
        Assert.Equal("Statement · C-001 · page 1 of 1", statement.FooterRight);
        Assert.All(statement.Checks, check => Assert.True(check.Holds, check.Label));
    }

    [Fact]
    public void Payment_Allocates_Oldest_First_Leaves_Unapplied_Credit_Unnetted_And_Posts_Cash()
    {
        using var db = new SqliteTenantDatabase();
        var fixture = new FixtureStore(db, "ashaiman", () => FixedNow);
        fixture.Load(FixtureJson());
        SeedCustomersAndRoute(db);
        InsertExtraInvoice(db, "INV-0900", "C-001", "Maame Serwaa Provisions", 5_000,
            "2026-12-02", "2026-12-15");
        var sales = new SaleDocumentStore(db, () => FixedNow);
        var receivables = new ReceivablesStore(db, () => FixedNow);

        var payment = sales.RecordPayment(new PaymentPostRequest
        {
            CustomerCode = "C-001",
            AmountMinor = 20_000,
            Method = "momo",
            AccountCode = "momo",
            Reference = "MM-4502",
            BusinessDate = "2026-12-03",
            Note = "settled two bills",
        }, "Comfort Boateng");

        Assert.Equal("PAY-0001", payment.PaymentNo);
        Assert.Equal("posted", payment.Status);
        Assert.Equal(19_400, payment.OwesBeforeMinor);
        Assert.Equal(0, payment.OwesAfterMinor);
        Assert.Equal(20_000, payment.AmountMinor);
        Assert.Equal(19_400, payment.AppliedMinor);
        Assert.Equal(600, payment.UnappliedMinor);
        Assert.Equal(19_400, payment.ReceivableEffectMinor);
        Assert.Equal(20_000, payment.CashEffectMinor);
        Assert.Equal(2, payment.OpenInvoiceCount);
        Assert.Equal(new[] { "INV-0891", "INV-0900" }, payment.OpenInvoiceDocNos);
        Assert.Equal(2, payment.Allocations.Count);
        Assert.Equal("INV-0891", payment.Allocations[0].InvoiceDocNo);
        Assert.Equal(14_400, payment.Allocations[0].AppliedMinor);
        Assert.Equal("INV-0900", payment.Allocations[1].InvoiceDocNo);
        Assert.Equal(5_000, payment.Allocations[1].AppliedMinor);
        Assert.Equal(2, payment.DebtorsBeforeCount);
        Assert.Equal(29_000, payment.DebtorsBeforeMinor);
        Assert.Equal(1, payment.DebtorsAfterCount);
        Assert.Equal(9_600, payment.DebtorsAfterMinor);
        Assert.All(payment.Checks, check => Assert.True(check.Holds, check.Label));
        Assert.Contains(payment.Checks, check =>
            check.Label == "Check · 194.00 − 0.00 = 194.00" && check.Holds);
        Assert.Contains(payment.Checks, check =>
            check.Label == "Check · 194.00 allocated + 6.00 unapplied = 200.00 paid" && check.Holds);

        var invoiceAfter = sales.GetSaleDocument("INV-0900");
        Assert.Equal(0, invoiceAfter.OutstandingMinor);
        var maameInvoice = sales.GetSaleDocument("INV-0891");
        Assert.Equal(0, maameInvoice.OutstandingMinor);

        var debtors = receivables.GetDebtors("2026-12-03", null, null);
        Assert.Equal(2, debtors.Rows.Count);
        Assert.Equal(2, debtors.AllCount);
        var maame = debtors.Rows.Single(row => row.CustomerCode == "C-001");
        Assert.Equal(0, maame.BalanceMinor);
        Assert.Equal(600, maame.CreditMinor);
        Assert.Equal("3 Dec 2026", maame.LastPaymentLabel);
        var golden = debtors.Rows.Single(row => row.CustomerCode == "C-002");
        Assert.Equal(9_600, golden.BalanceMinor);
        Assert.Equal(0, golden.CreditMinor);
        Assert.Equal(9_600, debtors.TotalOwedMinor);
        Assert.Equal(600, debtors.TotalCreditMinor);
        Assert.Equal(1, debtors.CustomerOwedCount);
        Assert.Equal("GH¢ 96.00 owed by 1 customer", debtors.TotalLabel);
        Assert.Equal(
            "Customer credits · 6.00 · never netted into the debt",
            debtors.CreditsLabel);
        Assert.All(debtors.Checks, check => Assert.True(check.Holds, check.Label));

        var statement = receivables.GetStatement(
            "C-001", "2026-12-01", "2026-12-13", "Comfort Boateng");
        Assert.Equal(0, statement.OpeningMinor);
        Assert.Equal(19_400, statement.InvoicedMinor);
        Assert.Equal(19_400, statement.PaidMinor);
        Assert.Equal(0, statement.ClosingMinor);
        Assert.Equal(600, statement.CreditBalanceMinor);
        Assert.All(statement.Invoices, item => Assert.Equal(0, item.OutstandingMinor));
        Assert.Equal(0, statement.Aging.TotalMinor);
        Assert.All(statement.Checks, check => Assert.True(check.Holds, check.Label));

        var cashBook = new CashBookStore(db, () => FixedNow);
        var movements = cashBook.ListMovements("momo", "2026-12-03");
        Assert.Single(movements.Movements);
        var movement = movements.Movements[0];
        Assert.Equal("PAY-0001", movement.MovementNo);
        Assert.Equal("receivable_payment", movement.Kind);
        Assert.Equal("in", movement.Direction);
        Assert.Equal(20_000, movement.AmountMinor);
        Assert.Equal("MM-4502", movement.Reference);
        Assert.Equal("payment", movement.Reason);
        Assert.Equal("Comfort Boateng", movement.PostedBy);
        Assert.Equal("PAY-0001 · Maame Serwaa Provisions", movement.Label);
        Assert.Equal("Maame", movement.Counterparty);
        Assert.Equal(149_500, movement.BalanceBeforeMinor);
        Assert.Equal(169_500, movement.BalanceAfterMinor);
        var day = cashBook.GetCashBook("2026-12-03");
        Assert.Equal(169_500, day.Accounts.Single(row => row.AccountCode == "momo").ClosingMinor);

        var locked = Assert.Throws<ConfigurationRefusalException>(() =>
            sales.RecordPayment(new PaymentPostRequest
            {
                CustomerCode = "C-002",
                AmountMinor = 1_000,
                Method = "cash",
                AccountCode = "cash",
                BusinessDate = "2026-12-01",
            }, "Comfort Boateng"));
        Assert.Equal(409, locked.Status);
        Assert.Equal("Cash book · period locked", locked.State);
        Assert.Throws<ConfigurationRefusalException>(() => sales.GetPayment("PAY-0002"));
    }

    [Fact]
    public void Write_Off_Reduces_Receivables_Without_Cash_And_Refuses_Over_Write_Off()
    {
        using var db = new SqliteTenantDatabase();
        var fixture = new FixtureStore(db, "ashaiman", () => FixedNow);
        fixture.Load(FixtureJson());
        SeedCustomersAndRoute(db);
        var receivables = new ReceivablesStore(db, () => FixedNow);
        var sales = new SaleDocumentStore(db, () => FixedNow);

        var writeOff = receivables.PostWriteOff(new WriteOffPostRequest
        {
            InvoiceDocNo = "INV-0892",
            AmountMinor = 1_000,
            BusinessDate = "2026-12-02",
            Reason = "damaged bags agreed",
            Note = "owner approved after count",
        }, "Auntie Akos");

        Assert.Equal("WO-0001", writeOff.DocNo);
        Assert.Equal("INV-0892", writeOff.InvoiceDocNo);
        Assert.Equal("C-002", writeOff.CustomerCode);
        Assert.Equal("Golden Spoon Chop Bar", writeOff.CustomerName);
        Assert.Equal(1_000, writeOff.AmountMinor);
        Assert.Equal("2026-12-02", writeOff.BusinessDate);
        Assert.Equal("Auntie Akos", writeOff.WrittenOffBy);
        Assert.Equal(9_600, writeOff.OutstandingBeforeMinor);
        Assert.Equal(8_600, writeOff.OutstandingAfterMinor);
        Assert.Equal(24_000, writeOff.DebtorsBeforeMinor);
        Assert.Equal(23_000, writeOff.DebtorsAfterMinor);
        Assert.Equal(0, writeOff.CashMovedMinor);
        Assert.Equal(9_600, writeOff.InvoicedMinor);
        Assert.Equal(0, writeOff.WrittenOffBeforeMinor);
        Assert.Equal(1_000, writeOff.WrittenOffAfterMinor);
        Assert.Contains(
            "On submit · WO-0001 · INV-0892 · 10.00 · damaged bags agreed",
            writeOff.SubmitLine);
        Assert.All(writeOff.Checks, check => Assert.True(check.Holds, check.Label));
        Assert.Contains(writeOff.Checks, check =>
            check.Label == "Check · 96.00 − 10.00 = 86.00" && check.Holds);
        Assert.Contains(writeOff.Checks, check =>
            check.Label == "Check · cash moved = 0.00" && check.Holds);

        var invoice = sales.GetSaleDocument("INV-0892");
        Assert.Equal(8_600, invoice.OutstandingMinor);
        Assert.Single(invoice.WriteOffs);
        Assert.Equal("WO-0001", invoice.WriteOffs[0].DocNo);
        Assert.Equal(1_000, invoice.WriteOffs[0].AmountMinor);
        Assert.Contains(invoice.Checks, check =>
            check.Label == "Check · 96.00 − 0.00 − 0.00 − 10.00 = 86.00"
            && check.Holds);
        Assert.All(invoice.Checks, check => Assert.True(check.Holds, check.Label));

        var debtors = receivables.GetDebtors("2026-12-02", null, null);
        Assert.Equal(23_000, debtors.TotalOwedMinor);
        Assert.Equal(8_600, debtors.Rows.Single(row => row.CustomerCode == "C-002").BalanceMinor);

        var statement = receivables.GetStatement(
            "C-002", "2026-12-01", "2026-12-13", "Comfort Boateng");
        Assert.Equal(0, statement.OpeningMinor);
        Assert.Equal(9_600, statement.InvoicedMinor);
        Assert.Equal(1_000, statement.WrittenOffMinor);
        Assert.Equal(8_600, statement.ClosingMinor);
        Assert.Single(statement.WriteOffs);
        Assert.Equal("WO-0001", statement.WriteOffs[0].DocNo);
        Assert.Equal(1_000, statement.WriteOffs[0].AmountMinor);
        var row = Assert.Single(statement.Invoices);
        Assert.Equal(1_000, row.WrittenOffMinor);
        Assert.Equal(8_600, row.OutstandingMinor);
        Assert.Equal(8_600, statement.Aging.Days1To30Minor);
        Assert.Equal(8_600, statement.Aging.TotalMinor);
        Assert.All(statement.Checks, check => Assert.True(check.Holds, check.Label));

        var readback = receivables.GetWriteOff("WO-0001");
        Assert.Equal(writeOff.DocNo, readback.DocNo);
        Assert.Equal(writeOff.OutstandingAfterMinor, readback.OutstandingAfterMinor);
        var list = receivables.ListWriteOffs("C-002", null);
        Assert.Single(list.Items);

        var tooMuch = Assert.Throws<ConfigurationRefusalException>(() =>
            receivables.PostWriteOff(new WriteOffPostRequest
            {
                InvoiceDocNo = "INV-0892",
                AmountMinor = 8_601,
                BusinessDate = "2026-12-02",
                Reason = "too much",
            }, "Auntie Akos"));
        Assert.Equal(422, tooMuch.Status);
        Assert.Equal("Write-off · exceeds invoice", tooMuch.State);
        var noReason = Assert.Throws<ConfigurationRefusalException>(() =>
            receivables.PostWriteOff(new WriteOffPostRequest
            {
                InvoiceDocNo = "INV-0892",
                AmountMinor = 100,
                BusinessDate = "2026-12-02",
            }, "Auntie Akos"));
        Assert.Equal(422, noReason.Status);
        Assert.Equal("Write-off · reason required", noReason.State);
        var missing = Assert.Throws<ConfigurationRefusalException>(() =>
            receivables.PostWriteOff(new WriteOffPostRequest
            {
                InvoiceDocNo = "INV-9999",
                AmountMinor = 100,
                BusinessDate = "2026-12-02",
                Reason = "missing",
            }, "Auntie Akos"));
        Assert.Equal(404, missing.Status);
        Assert.Equal("Invoice · not found", missing.State);
        Assert.ThrowsAny<Exception>(() => db.Exec(
            "UPDATE receivable_write_offs SET amount_minor = 0 WHERE doc_no = 'WO-0001'"));

        var cashBook = new CashBookStore(db, () => FixedNow);
        Assert.Equal(0, cashBook.ListMovements(null, "2026-12-02").Count);
    }

    private static void SeedCustomersAndRoute(SqliteTenantDatabase db)
    {
        db.Exec(
            "INSERT OR IGNORE INTO dispatch_customers(" +
            "code, name, area, phone, type, tier, credit_limit_minor, credit_days, " +
            "active, created_by, created_at) VALUES " +
            "('C-001', 'Maame Serwaa Provisions', 'Ashaiman Official Town', '0244000089', " +
            "'retailer', 'retail', 20000, 7, 1, 'Auntie Akos', '2026-12-01T06:00:00Z'), " +
            "('C-002', 'Golden Spoon Chop Bar', 'Ashaiman Market', '0200000044', " +
            "'institution', 'institution', 15000, 7, 1, 'Auntie Akos', '2026-12-01T06:00:00Z')");
        db.Exec(
            "INSERT OR IGNORE INTO dispatch_routes(name, weekday, active, created_by, created_at) " +
            "VALUES ('ASH-01 Ashaiman', 'tuesday', 1, 'Auntie Akos', '2026-12-01T06:00:00Z')");
        db.Exec(
            "INSERT OR IGNORE INTO dispatch_route_stops(route_name, version, seq, customer_code, default_bags) " +
            "VALUES ('ASH-01 Ashaiman', 1, 1, 'C-001', 25), ('ASH-01 Ashaiman', 1, 2, 'C-002', 30)");
    }

    private static void InsertExtraInvoice(
        SqliteTenantDatabase db,
        string docNo,
        string customerCode,
        string customerName,
        long totalMinor,
        string businessDate,
        string dueDate)
    {
        db.Exec(
            "INSERT INTO sale_documents(" +
            "doc_no, doc_type, status, business_date, due_date, customer_code, customer_name, " +
            "trip_no, stop_seq, rider_name, vehicle_plate, currency, product_sku, product_name, " +
            "subtotal_minor, discount_minor, tax_minor, tax_code, total_minor, cash_minor, " +
            "momo_minor, credit_minor, variance_minor, credit_limit_minor, limit_after_minor, " +
            "posted_at, posted_by, created_at) " +
            "VALUES (?, 'invoice', 'posted', ?, ?, ?, ?, '', 1, '', '', 'GHS', 'SACHET-BAG', " +
            "'Sachet water, bag of 30', ?, 0, 0, '', ?, 0, 0, ?, 0, 20000, 10000, ?, " +
            "'Comfort Boateng', ?)",
            docNo, businessDate, dueDate, customerCode, customerName,
            totalMinor, totalMinor, totalMinor,
            $"{businessDate}T10:00:00Z", $"{businessDate}T10:00:00Z");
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
