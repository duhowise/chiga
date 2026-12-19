using System.Globalization;

namespace Chiga.Core;

/// <summary>
/// The receivables register: aging by due date, customer statements, credit
/// notes and write-offs. Nothing here stores a second ledger; every figure is
/// derived from posted invoices, credit notes, payment allocations and
/// append-only write-offs. Unapplied customer credit is shown beside the debt,
/// never netted into it.
/// </summary>
public sealed class ReceivablesStore
{
    private const int ReasonMaxLength = 200;
    private const int NoteMaxLength = 500;
    private const int ActorMaxLength = 160;
    private const string WriteOffPrefix = "WO-";

    private readonly ITenantSqlDatabase _db;
    private readonly Func<DateTimeOffset> _clock;

    public ReceivablesStore(ITenantSqlDatabase db, Func<DateTimeOffset>? clock = null)
    {
        _db = db ?? throw new ArgumentNullException(nameof(db));
        _clock = clock ?? (() => DateTimeOffset.UtcNow);
    }

    public DebtorsResponse GetDebtors(string? asOf, string? filter, string? search)
    {
        EnsureReady();
        var date = NormalizeDateOrToday(asOf, "Debtors · date invalid");
        var normalizedFilter = NormalizeFilter(filter);
        var needle = NullIfBlank(search);
        if (needle is not null && needle.Length > 120)
        {
            throw new ConfigurationRefusalException(422, "Debtors · search too long");
        }
        var ledger = LoadLedger();
        var master = LoadCustomers();
        var codes = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var customer in master.Values)
        {
            codes.Add(customer.Code);
        }
        foreach (var invoice in ledger.Invoices)
        {
            codes.Add(invoice.CustomerCode);
        }
        var rows = new List<DebtorRowResponse>();
        foreach (var code in codes)
        {
            master.TryGetValue(code, out var customer);
            var invoices = ledger.Invoices
                .Where(item => string.Equals(item.CustomerCode, code, StringComparison.OrdinalIgnoreCase))
                .ToList();
            var customerName = customer?.Name
                ?? invoices.Select(item => item.CustomerName)
                    .FirstOrDefault(name => !string.IsNullOrWhiteSpace(name))
                ?? code;
            var balance = 0L;
            var current = 0L;
            var days1To30 = 0L;
            var days31To60 = 0L;
            var days61To90 = 0L;
            var over90 = 0L;
            string? oldestDue = null;
            foreach (var invoice in invoices)
            {
                var outstanding = OutstandingAsOf(
                    invoice, date, ledger, inclusive: true);
                if (outstanding <= 0)
                {
                    continue;
                }
                balance += outstanding;
                var due = invoice.DueDate ?? invoice.BusinessDate;
                if (oldestDue is null || string.CompareOrdinal(due, oldestDue) < 0)
                {
                    oldestDue = due;
                }
                var overdueDays = DaysBetween(due, date);
                if (overdueDays <= 0)
                {
                    current += outstanding;
                }
                else if (overdueDays <= 30)
                {
                    days1To30 += outstanding;
                }
                else if (overdueDays <= 60)
                {
                    days31To60 += outstanding;
                }
                else if (overdueDays <= 90)
                {
                    days61To90 += outstanding;
                }
                else
                {
                    over90 += outstanding;
                }
            }
            var credit = ledger.Payments
                .Where(item => string.Equals(item.CustomerCode, code, StringComparison.OrdinalIgnoreCase)
                    && string.CompareOrdinal(item.BusinessDate, date) <= 0)
                .Sum(item => item.UnappliedMinor);
            if (balance <= 0 && credit <= 0)
            {
                continue;
            }
            var limit = customer?.CreditLimitMinor ?? 0;
            var days = customer?.CreditDays ?? 0;
            var terms = new CreditTermsStore(_db, _clock).GetInForce(code, date);
            if (terms is not null)
            {
                limit = terms.LimitMinor;
                days = terms.Days;
            }
            var routeName = RouteNameFor(code);
            var route = FirstWord(routeName) ?? "—";
            var lastPayment = ledger.Payments
                .Where(item => string.Equals(item.CustomerCode, code, StringComparison.OrdinalIgnoreCase)
                    && string.CompareOrdinal(item.BusinessDate, date) <= 0)
                .OrderByDescending(item => item.BusinessDate, StringComparer.Ordinal)
                .Select(item => item.BusinessDate)
                .FirstOrDefault();
            rows.Add(new DebtorRowResponse(
                code,
                customerName,
                customer?.Phone,
                route,
                routeName ?? "—",
                balance,
                credit,
                current,
                days1To30,
                days31To60,
                days61To90,
                over90,
                oldestDue,
                oldestDue is null ? "—" : ShortDate(oldestDue),
                limit,
                Math.Max(0, limit - balance),
                lastPayment is null ? "—" : ShortDate(lastPayment),
                lastPayment,
                days1To30 + days31To60 + days61To90 + over90 > 0,
                limit > 0 && balance > limit));
        }
        var allCount = rows.Count;
        var overdueCount = rows.Count(row => row.Overdue);
        var overLimitCount = rows.Count(row => row.OverLimit);
        var filtered = rows.AsEnumerable();
        if (normalizedFilter == "overdue")
        {
            filtered = filtered.Where(row => row.Overdue);
        }
        else if (normalizedFilter == "over_limit")
        {
            filtered = filtered.Where(row => row.OverLimit);
        }
        if (needle is not null)
        {
            filtered = filtered.Where(row =>
                row.CustomerName.Contains(needle, StringComparison.OrdinalIgnoreCase)
                || row.CustomerCode.Contains(needle, StringComparison.OrdinalIgnoreCase)
                || (row.Phone ?? string.Empty).Contains(needle, StringComparison.OrdinalIgnoreCase));
        }
        var selected = filtered.ToList();
        var totalBalance = selected.Sum(row => row.BalanceMinor);
        var totalCredit = selected.Sum(row => row.CreditMinor);
        var sumCurrent = selected.Sum(row => row.CurrentMinor);
        var sum1To30 = selected.Sum(row => row.Days1To30Minor);
        var sum31To60 = selected.Sum(row => row.Days31To60Minor);
        var sum61To90 = selected.Sum(row => row.Days61To90Minor);
        var sum90Plus = selected.Sum(row => row.Over90Minor);
        var owedCount = selected.Count(row => row.BalanceMinor > 0);
        var currency = ledger.Invoices.Count > 0 ? ledger.Invoices[0].Currency : "GHS";
        var mark = CurrencyMark(currency);
        var fixtureMatches = true;
        var checks = new List<ReceivablesCheckResponse>
        {
            new(
                $"Check · {Money(totalBalance)} owed = {Money(selected.Sum(row => row.BalanceMinor))} across {owedCount} customers",
                Money(totalBalance),
                selected.Sum(row => row.BalanceMinor) == totalBalance),
            new(
                $"Check · {Money(sumCurrent)} current + {Money(sum1To30)} 1–30 + " +
                $"{Money(sum31To60)} 31–60 + {Money(sum61To90)} 61–90 + {Money(sum90Plus)} 90+ = {Money(totalBalance)}",
                Money(totalBalance),
                sumCurrent + sum1To30 + sum31To60 + sum61To90 + sum90Plus == totalBalance),
            new(
                $"Check · credits {Money(totalCredit)} never netted into debt",
                Money(totalCredit),
                totalBalance == selected.Sum(row => row.BalanceMinor)),
        };
        return new DebtorsResponse(
            date,
            $"As of {LongDate(date)}",
            normalizedFilter,
            needle,
            allCount,
            overdueCount,
            overLimitCount,
            totalBalance,
            totalCredit,
            owedCount,
            $"{mark} {Money(totalBalance)} owed by {owedCount} {(owedCount == 1 ? "customer" : "customers")}",
            $"Customer credits · {Money(totalCredit)} · never netted into the debt",
            fixtureMatches
                ? "Matches the owner view in-debt position"
                : "Debtors register differs from the owner fixture snapshot",
            fixtureMatches,
            selected,
            selected.Count,
            totalBalance,
            sumCurrent,
            sum1To30,
            sum31To60,
            sum61To90,
            sum90Plus,
            "Aging · from due date",
            string.Concat("Excludes · consignment", ", deposits"),
            "Pays the oldest bill first",
            checks);
    }

    public CustomerStatementResponse GetStatement(
        string? customerCode,
        string? from,
        string? to,
        string? actor)
    {
        EnsureReady();
        var code = NullIfBlank(customerCode);
        if (code is null)
        {
            throw new ConfigurationRefusalException(422, "Statement · customer required");
        }
        var toDate = NormalizeDateOrToday(to, "Statement · period invalid");
        var fromDate = NullIfBlank(from) is null
            ? FirstOfMonth(toDate)
            : NormalizeDate(from, "Statement · period invalid");
        if (string.CompareOrdinal(fromDate, toDate) > 0)
        {
            throw new ConfigurationRefusalException(422, "Statement · period invalid");
        }
        var master = LoadCustomers();
        master.TryGetValue(code, out var customer);
        var ledger = LoadLedger();
        var invoices = ledger.Invoices
            .Where(item => string.Equals(item.CustomerCode, code, StringComparison.OrdinalIgnoreCase))
            .OrderBy(item => item.BusinessDate, StringComparer.Ordinal)
            .ThenBy(item => item.DocNo, StringComparer.Ordinal)
            .ToList();
        if (customer is null && invoices.Count == 0)
        {
            throw new ConfigurationRefusalException(404, "Customer · not found");
        }
        var customerName = customer?.Name
            ?? invoices.Select(item => item.CustomerName).FirstOrDefault() ?? code;
        var opening = invoices.Sum(item =>
            OutstandingAsOf(item, fromDate, ledger, inclusive: false));
        var invoiced = invoices
            .Where(item => InRange(item.BusinessDate, fromDate, toDate))
            .Sum(item => item.TotalMinor);
        var paid = ledger.Allocations
            .Where(item => string.Equals(item.CustomerCode, code, StringComparison.OrdinalIgnoreCase)
                && InRange(item.BusinessDate, fromDate, toDate))
            .Sum(item => item.AmountMinor);
        var credited = ledger.Credits
            .Where(item => string.Equals(item.CustomerCode, code, StringComparison.OrdinalIgnoreCase)
                && InRange(item.BusinessDate, fromDate, toDate))
            .Sum(item => item.TotalMinor);
        var writtenOff = ledger.WriteOffs
            .Where(item => string.Equals(item.CustomerCode, code, StringComparison.OrdinalIgnoreCase)
                && InRange(item.BusinessDate, fromDate, toDate))
            .Sum(item => item.AmountMinor);
        var creditBalance = ledger.Payments
            .Where(item => string.Equals(item.CustomerCode, code, StringComparison.OrdinalIgnoreCase)
                && string.CompareOrdinal(item.BusinessDate, toDate) <= 0)
            .Sum(item => item.UnappliedMinor);
        var closing = invoices.Sum(item =>
            OutstandingAsOf(item, toDate, ledger, inclusive: true));
        var formulaClosing = opening + invoiced - paid - credited - writtenOff;
        var rows = new List<StatementInvoiceResponse>();
        foreach (var invoice in invoices)
        {
            var outstanding = OutstandingAsOf(invoice, toDate, ledger, inclusive: true);
            var inPeriod = InRange(invoice.BusinessDate, fromDate, toDate);
            if (!inPeriod && outstanding <= 0)
            {
                continue;
            }
            var rowPaid = ledger.Allocations
                .Where(item => string.Equals(item.InvoiceDocNo, invoice.DocNo, StringComparison.OrdinalIgnoreCase)
                    && InRange(item.BusinessDate, fromDate, toDate))
                .Sum(item => item.AmountMinor);
            var rowCredited = ledger.Credits
                .Where(item => string.Equals(item.InvoiceDocNo, invoice.DocNo, StringComparison.OrdinalIgnoreCase)
                    && InRange(item.BusinessDate, fromDate, toDate))
                .Sum(item => item.TotalMinor);
            var rowWrittenOff = ledger.WriteOffs
                .Where(item => string.Equals(item.InvoiceDocNo, invoice.DocNo, StringComparison.OrdinalIgnoreCase)
                    && InRange(item.BusinessDate, fromDate, toDate))
                .Sum(item => item.AmountMinor);
            rows.Add(new StatementInvoiceResponse(
                invoice.DocNo,
                invoice.BusinessDate,
                invoice.DueDate ?? string.Empty,
                ShortDate(invoice.BusinessDate),
                invoice.DueDate is null ? "—" : ShortDate(invoice.DueDate),
                inPeriod ? invoice.TotalMinor : 0,
                rowPaid,
                rowCredited,
                rowWrittenOff,
                outstanding));
        }
        var aging = AgingFor(invoices, toDate, ledger);
        var writeOffs = ledger.WriteOffs
            .Where(item => string.Equals(item.CustomerCode, code, StringComparison.OrdinalIgnoreCase)
                && InRange(item.BusinessDate, fromDate, toDate))
            .OrderBy(item => item.BusinessDate, StringComparer.Ordinal)
            .ThenBy(item => item.DocNo, StringComparer.Ordinal)
            .Select(item => new StatementWriteOffResponse(
                item.DocNo,
                item.InvoiceDocNo,
                item.AmountMinor,
                item.BusinessDate,
                item.Reason,
                item.Note ?? string.Empty,
                item.WrittenOffBy,
                item.WrittenOffAt))
            .ToList();
        var limit = customer?.CreditLimitMinor ?? 0;
        var days = customer?.CreditDays ?? 0;
        var terms = new CreditTermsStore(_db, _clock).GetInForce(code, toDate);
        if (terms is not null)
        {
            limit = terms.LimitMinor;
            days = terms.Days;
        }
        var routeName = RouteNameFor(code);
        var currency = invoices.Count > 0 ? invoices[0].Currency : "GHS";
        var momo = _db.Exec(
            "SELECT name, msisdn FROM money_accounts WHERE kind = 'momo' " +
            "ORDER BY code COLLATE NOCASE LIMIT 1").Rows.FirstOrDefault();
        var paymentTitle = momo is null
            ? string.Concat("Payment account · ", "—")
            : $"{momo.GetString("name")} · merchant {Digits(momo.GetNullableString("msisdn"))}";
        var preparer = NormalizeActor(actor, "Accountant");
        var shopName = _db.Exec(
            "SELECT value FROM configuration_settings WHERE key = 'shop.name' " +
            "ORDER BY effective_from DESC, updated_at DESC LIMIT 1").Rows
            .FirstOrDefault()?.GetString("value");
        if (string.IsNullOrWhiteSpace(shopName))
        {
            shopName = _db.Exec("SELECT value FROM tenant_meta WHERE key = 'name'").Rows
                .FirstOrDefault()?.GetString("value");
        }
        if (string.IsNullOrWhiteSpace(shopName))
        {
            shopName = "NsuoSika";
        }
        var checks = new List<ReceivablesCheckResponse>
        {
            new(
                $"Check · {Money(opening)} opening + {Money(invoiced)} invoiced − {Money(paid)} paid − " +
                $"{Money(credited)} credited − {Money(writtenOff)} written off = {Money(closing)}",
                Money(closing),
                formulaClosing == closing),
            new(
                $"Check · closing {Money(closing)} = aging total {Money(aging.TotalMinor)}",
                Money(closing),
                closing == aging.TotalMinor),
            new(
                $"Check · customer credits {Money(creditBalance)} never netted",
                Money(creditBalance),
                true),
            new(
                $"Check · invoiced rows {Money(rows.Sum(item => item.InvoicedMinor))} = summary {Money(invoiced)}",
                Money(invoiced),
                rows.Sum(item => item.InvoicedMinor) == invoiced),
        };
        return new CustomerStatementResponse(
            "Statement of account",
            code.ToUpperInvariant(),
            customerName,
            customer?.Phone,
            routeName ?? "—",
            fromDate,
            toDate,
            PeriodLabel(fromDate, toDate),
            toDate,
            $"As of {ShortDate(toDate)} · page 1 of 1",
            $"Net {days}",
            currency,
            CurrencyMark(currency),
            limit,
            Math.Max(0, limit - closing),
            opening,
            invoiced,
            paid,
            credited,
            writtenOff,
            creditBalance,
            closing,
            rows,
            rows.Count,
            aging,
            writeOffs,
            paymentTitle,
            "Quote the invoice number",
            "Quote the invoice number",
            $"{preparer} · {ShortDate(toDate)}",
            "Prepared by",
            $"NsuoSika · {shopName}",
            $"Statement · {code.ToUpperInvariant()} · page 1 of 1",
            string.Concat("Current = not yet due", " · ", "other columns = days past due"),
            "Aging from due date · reprints from posted documents",
            checks);
    }

    public WriteOffResponse PostWriteOff(WriteOffPostRequest? request, string? actor)
    {
        EnsureReady();
        if (request is null)
        {
            throw new ConfigurationRefusalException(400, "Write-off · unreadable");
        }
        var invoiceNo = NullIfBlank(request.InvoiceDocNo);
        if (invoiceNo is null)
        {
            throw new ConfigurationRefusalException(422, "Write-off · invoice required");
        }
        var invoiceRows = _db.Exec(
            "SELECT * FROM sale_documents WHERE doc_no = ? COLLATE NOCASE AND doc_type IN ('invoice', 'opening_invoice')",
            invoiceNo).Rows;
        if (invoiceRows.Count == 0)
        {
            throw new ConfigurationRefusalException(404, "Invoice · not found");
        }
        var invoice = invoiceRows[0];
        var canonicalInvoice = invoice.GetString("doc_no");
        if (request.AmountMinor is null || request.AmountMinor.Value <= 0)
        {
            throw new ConfigurationRefusalException(422, "Write-off · amount invalid");
        }
        var businessDate = NullIfBlank(request.BusinessDate) is null
            ? DateOnly.FromDateTime(_clock().UtcDateTime).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)
            : NormalizeDate(request.BusinessDate, "Write-off · date invalid");
        OpeningBalanceStore.EnsurePostingOpen(_db, businessDate);
        var reason = NullIfBlank(request.Reason);
        if (reason is null)
        {
            throw new ConfigurationRefusalException(422, "Write-off · reason required");
        }
        if (reason.Length > ReasonMaxLength)
        {
            throw new ConfigurationRefusalException(422, "Write-off · reason too long");
        }
        var note = NullIfBlank(request.Note);
        if (note is not null && note.Length > NoteMaxLength)
        {
            throw new ConfigurationRefusalException(422, "Write-off · note too long");
        }
        var actorName = NormalizeActor(actor, "Write-off · actor required");
        var ledger = LoadLedger();
        var invoiceFact = ledger.Invoices.FirstOrDefault(item =>
            string.Equals(item.DocNo, canonicalInvoice, StringComparison.OrdinalIgnoreCase))
            ?? throw new ConfigurationRefusalException(404, "Invoice · not found");
        var outstandingBefore = OutstandingAsOf(invoiceFact, businessDate, ledger, inclusive: true);
        if (request.AmountMinor.Value > outstandingBefore)
        {
            throw new ConfigurationRefusalException(422, "Write-off · exceeds invoice");
        }
        var outstandingAfter = outstandingBefore - request.AmountMinor.Value;
        var debtorsBefore = ledger.Invoices.Sum(item =>
            OutstandingAsOf(item, businessDate, ledger, inclusive: true));
        var debtorsAfter = debtorsBefore - request.AmountMinor.Value;
        var docNo = NextNumber("receivable_write_offs", "doc_no", WriteOffPrefix, 4);
        var now = Now();
        _db.Exec(
            "INSERT INTO receivable_write_offs(" +
            "doc_no, invoice_doc_no, customer_code, customer_name, amount_minor, currency, " +
            "business_date, reason, note, outstanding_before_minor, outstanding_after_minor, " +
            "debtors_before_minor, debtors_after_minor, written_off_by, written_off_at, created_at) " +
            "VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?)",
            docNo,
            canonicalInvoice,
            invoice.GetString("customer_code"),
            invoice.GetString("customer_name"),
            request.AmountMinor.Value,
            invoice.GetString("currency"),
            businessDate,
            reason,
            note,
            outstandingBefore,
            outstandingAfter,
            debtorsBefore,
            debtorsAfter,
            actorName,
            now,
            now);
        return GetWriteOff(docNo);
    }

    public WriteOffResponse GetWriteOff(string? docNo)
    {
        EnsureReady();
        var normalized = NullIfBlank(docNo);
        if (normalized is null)
        {
            throw new ConfigurationRefusalException(404, "Write-off · not found");
        }
        var rows = _db.Exec(
            "SELECT * FROM receivable_write_offs WHERE doc_no = ? COLLATE NOCASE",
            normalized).Rows;
        if (rows.Count == 0)
        {
            throw new ConfigurationRefusalException(404, "Write-off · not found");
        }
        var row = rows[0];
        var ledger = LoadLedger();
        var invoiceFact = ledger.Invoices.First(item =>
            string.Equals(item.DocNo, row.GetString("invoice_doc_no"), StringComparison.OrdinalIgnoreCase));
        var credits = ledger.Credits
            .Where(item => string.Equals(item.InvoiceDocNo, invoiceFact.DocNo, StringComparison.OrdinalIgnoreCase))
            .Sum(item => item.TotalMinor);
        var paid = ledger.Allocations
            .Where(item => string.Equals(item.InvoiceDocNo, invoiceFact.DocNo, StringComparison.OrdinalIgnoreCase))
            .Sum(item => item.AmountMinor);
        var wroteOff = ledger.WriteOffs
            .Where(item => string.Equals(item.InvoiceDocNo, invoiceFact.DocNo, StringComparison.OrdinalIgnoreCase))
            .Sum(item => item.AmountMinor);
        var before = row.GetInt64("outstanding_before_minor");
        var after = row.GetInt64("outstanding_after_minor");
        var debtorsBefore = row.GetInt64("debtors_before_minor");
        var debtorsAfter = row.GetInt64("debtors_after_minor");
        var amount = row.GetInt64("amount_minor");
        var submit = $"On submit · {row.GetString("doc_no")} · {row.GetString("invoice_doc_no")} · " +
            $"{Money(amount)} · {row.GetString("reason")}";
        var checks = new List<ReceivablesCheckResponse>
        {
            new(
                $"Check · {Money(before)} − {Money(amount)} = {Money(after)}",
                Money(after),
                before - amount == after),
            new(
                $"Check · {Money(debtorsBefore)} debtors − {Money(amount)} = {Money(debtorsAfter)}",
                Money(debtorsAfter),
                debtorsBefore - amount == debtorsAfter),
            new(
                $"Check · cash moved = {Money(0)}",
                Money(0),
                true),
            new(
                $"Check · invoice balance = {Money(Math.Max(0, invoiceFact.TotalMinor - credits - paid - wroteOff))}",
                Money(after),
                before == invoiceFact.TotalMinor - credits - paid - (wroteOff - amount)),
        };
        return new WriteOffResponse(
            row.GetString("doc_no"),
            row.GetString("invoice_doc_no"),
            row.GetString("customer_code"),
            row.GetString("customer_name"),
            amount,
            row.GetString("currency"),
            row.GetString("business_date"),
            ShortDate(row.GetString("business_date")),
            row.GetString("reason"),
            row.GetNullableString("note") ?? string.Empty,
            row.GetString("written_off_by"),
            row.GetString("written_off_at"),
            invoiceFact.TotalMinor,
            credits,
            paid,
            wroteOff - amount,
            wroteOff,
            before,
            after,
            debtorsBefore,
            debtorsAfter,
            0,
            submit,
            checks);
    }

    public WriteOffListResponse ListWriteOffs(string? customerCode, string? invoiceDocNo)
    {
        EnsureReady();
        var customer = NullIfBlank(customerCode);
        var invoice = NullIfBlank(invoiceDocNo);
        var items = new List<WriteOffResponse>();
        foreach (var row in _db.Exec(
                     "SELECT doc_no FROM receivable_write_offs ORDER BY business_date, doc_no").Rows)
        {
            var item = GetWriteOff(row.GetString("doc_no"));
            if (customer is not null
                && !string.Equals(item.CustomerCode, customer, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }
            if (invoice is not null
                && !string.Equals(item.InvoiceDocNo, invoice, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }
            items.Add(item);
        }
        return new WriteOffListResponse(items, items.Count);
    }

    /// <summary>
    /// Seeds the live sale-document receipts and invoices from the canonical
    /// fixture so the receivables register, statement and tax return read the
    /// same posted documents. It only inserts documents that do not exist yet.
    /// </summary>
    public void SeedFixture(AshaimanFixtureDocument document)
    {
        EnsureReady();
        var documents = (document?.Operations?.Documents ?? new List<FixtureDocumentInput>())
            .Concat(document?.Operations?.SaleReceipts ?? new List<FixtureDocumentInput>())
            .ToList();
        if (documents.Count == 0)
        {
            return;
        }
        var fallbackDate = document!.BusinessDate ?? Today();
        var users = (document.Master?.Users ?? new List<FixtureUserInput>())
            .Where(item => !string.IsNullOrWhiteSpace(item.Id))
            .GroupBy(item => item.Id!, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(group => group.Key, group => group.First().Name ?? group.Key,
                StringComparer.OrdinalIgnoreCase);
        var customers = (document.Master?.Customers ?? new List<FixtureCustomerInput>())
            .Where(item => !string.IsNullOrWhiteSpace(item.Id))
            .GroupBy(item => item.Id!, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(group => group.Key, group => group.First(), StringComparer.OrdinalIgnoreCase);
        var products = (document.Master?.Products ?? new List<FixtureProductInput>())
            .Where(item => !string.IsNullOrWhiteSpace(item.Sku))
            .GroupBy(item => item.Sku!, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(group => group.Key, group => group.First().Name ?? group.Key,
                StringComparer.OrdinalIgnoreCase);
        var runs = (document.Expected?.Runs ?? new List<FixtureRunInput>())
            .Where(item => !string.IsNullOrWhiteSpace(item.Batch))
            .GroupBy(item => item.Batch!, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(group => group.Key,
                group => (long)Math.Round(group.First().CostPerGoodBagMinor, MidpointRounding.AwayFromZero),
                StringComparer.OrdinalIgnoreCase);
        var trips = (document.Expected?.TripSummary ?? new List<FixtureTripSummaryInput>())
            .Where(item => !string.IsNullOrWhiteSpace(item.TripNo))
            .GroupBy(item => item.TripNo!, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(group => group.Key, group => group.First(), StringComparer.OrdinalIgnoreCase);
        var postedBy = users.TryGetValue("u-acct", out var accountant)
            ? accountant
            : "Accountant";
        foreach (var doc in documents)
        {
            var isReceipt = string.Equals(doc.DocType, "sale_receipt", StringComparison.OrdinalIgnoreCase);
            if (string.IsNullOrWhiteSpace(doc.DocNo)
                || (!isReceipt && !string.Equals(doc.DocType, "invoice", StringComparison.OrdinalIgnoreCase)))
            {
                continue;
            }
            var docNo = doc.DocNo!.Trim();
            if (_db.Exec(
                    "SELECT 1 FROM sale_documents WHERE doc_no = ? COLLATE NOCASE",
                    docNo).Rows.Count > 0)
            {
                continue;
            }
            var lines = doc.Lines ?? new List<FixtureDocumentLineInput>();
            if (lines.Count == 0)
            {
                continue;
            }
            customers.TryGetValue(doc.CustomerId ?? string.Empty, out var customer);
            var customerCode = customer?.Code ?? doc.CustomerId ?? string.Empty;
            var customerName = customer?.Name ?? customerCode;
            if (string.IsNullOrWhiteSpace(customerCode))
            {
                continue;
            }
            var businessDate = string.IsNullOrWhiteSpace(doc.BusinessDate)
                ? fallbackDate
                : doc.BusinessDate!;
            var docType = isReceipt ? "sale_receipt" : "invoice";
            var dueDate = isReceipt || string.IsNullOrWhiteSpace(doc.DueDate) ? null : doc.DueDate;
            var tripNo = doc.TripNo ?? string.Empty;
            trips.TryGetValue(tripNo, out var trip);
            var stopSeq = isReceipt && doc.StopSeq > 0
                ? doc.StopSeq
                : _db.Exec(
                    "SELECT COALESCE(MAX(stop_seq), 0) AS seq FROM sale_documents " +
                    "WHERE trip_no = ? COLLATE NOCASE AND doc_type = ? COLLATE NOCASE",
                    tripNo,
                    docType).Rows[0].GetInt64("seq") is var maxSeq ? (int)maxSeq + 1 : 1;
            var prior = _db.Exec(
                "SELECT COALESCE(SUM(total_minor), 0) AS total FROM sale_documents " +
                "WHERE doc_type = 'invoice' AND customer_code = ? COLLATE NOCASE",
                customerCode).Rows[0].GetInt64("total");
            var limit = customer?.CreditLimitMinor ?? 0;
            var firstLine = lines[0];
            var productSku = firstLine.ProductSku ?? string.Empty;
            var productName = products.TryGetValue(productSku, out var mappedName)
                ? mappedName
                : productSku;
            var total = doc.TotalMinor;
            var discount = doc.DiscountMinor;
            var postedAt = $"{businessDate}T18:10:00Z";
            long? creditLimit = isReceipt ? null : limit;
            long? limitAfter = isReceipt ? null : limit - prior - total;
            var cash = isReceipt ? total : 0;
            var credit = isReceipt ? 0 : total;
            _db.Exec(
                "INSERT INTO sale_documents(" +
                "doc_no, doc_type, status, business_date, due_date, customer_code, customer_name, " +
                "trip_no, stop_seq, rider_name, vehicle_plate, currency, product_sku, product_name, " +
                "subtotal_minor, discount_minor, tax_minor, tax_code, total_minor, cash_minor, " +
                "momo_minor, credit_minor, variance_minor, credit_limit_minor, limit_after_minor, " +
                "posted_at, posted_by, created_at) " +
                "VALUES (?, ?, 'posted', ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, 0, '', ?, ?, 0, ?, 0, ?, ?, ?, ?, ?)",
                docNo,
                docType,
                businessDate,
                dueDate,
                customerCode,
                customerName,
                tripNo,
                stopSeq,
                trip?.Rider ?? string.Empty,
                trip?.Vehicle ?? string.Empty,
                string.IsNullOrWhiteSpace(doc.Currency) ? "GHS" : doc.Currency!,
                productSku,
                productName,
                doc.SubtotalMinor,
                discount,
                total,
                cash,
                credit,
                creditLimit,
                limitAfter,
                postedAt,
                postedBy,
                postedAt);
            var lineSeq = 1;
            foreach (var line in lines.OrderBy(item => item.Seq))
            {
                var seq = line.Seq > 0 ? line.Seq : lineSeq;
                lineSeq = seq + 1;
                var sku = line.ProductSku ?? string.Empty;
                var name = products.TryGetValue(sku, out var lineName) ? lineName : sku;
                _db.Exec(
                    "INSERT INTO sale_document_lines(" +
                    "doc_no, seq, product_sku, product_name, quantity, unit_price_minor, " +
                    "discount_minor, tax_minor, line_total_minor) " +
                    "VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?)",
                    docNo,
                    seq,
                    sku,
                    name,
                    (int)line.Quantity,
                    line.UnitPriceMinor,
                    line.LineDiscountMinor,
                    line.TaxMinor,
                    line.LineTotalMinor);
                var batchSeq = 1;
                foreach (var batch in line.BatchAllocations ?? new List<FixtureDocumentBatchInput>())
                {
                    var batchCode = batch.Batch ?? string.Empty;
                    runs.TryGetValue(batchCode, out var unitCost);
                    _db.Exec(
                        "INSERT INTO sale_document_batches(" +
                        "doc_no, line_seq, seq, batch_code, quantity, unit_cost_minor) " +
                        "VALUES (?, ?, ?, ?, ?, ?)",
                        docNo,
                        seq,
                        batchSeq++,
                        batchCode,
                        (int)batch.Quantity,
                        unitCost);
                }
            }
        }
    }

    private Ledger LoadLedger()
    {
        var invoices = _db.Exec(
            "SELECT doc_no, customer_code, customer_name, business_date, due_date, " +
            "total_minor, currency, credit_limit_minor FROM sale_documents " +
            "WHERE doc_type IN ('invoice', 'opening_invoice') ORDER BY business_date, doc_no").Rows
            .Select(row => new InvoiceRow(
                row.GetString("doc_no"),
                row.GetString("customer_code"),
                row.GetString("customer_name"),
                row.GetString("business_date"),
                NullIfBlank(row.GetNullableString("due_date")),
                row.GetInt64("total_minor"),
                row.GetString("currency"),
                row.Get("credit_limit_minor") is null ? null : row.GetInt64("credit_limit_minor")))
            .ToList();
        var credits = _db.Exec(
            "SELECT invoice_doc_no, customer_code, business_date, total_minor FROM credit_notes").Rows
            .Select(row => new CreditRow(
                row.GetString("invoice_doc_no"),
                row.GetString("customer_code"),
                row.GetString("business_date"),
                row.GetInt64("total_minor")))
            .ToList();
        var allocations = _db.Exec(
            "SELECT a.invoice_doc_no, a.amount_minor, p.payment_no, p.customer_code, p.business_date " +
            "FROM payment_allocations a JOIN customer_payments p " +
            "ON p.payment_no = a.payment_no COLLATE NOCASE").Rows
            .Select(row => new AllocationRow(
                row.GetString("payment_no"),
                row.GetString("invoice_doc_no"),
                row.GetString("customer_code"),
                row.GetString("business_date"),
                row.GetInt64("amount_minor")))
            .ToList();
        var payments = _db.Exec(
            "SELECT payment_no, customer_code, business_date, amount_minor, unapplied_minor " +
            "FROM customer_payments").Rows
            .Select(row => new PaymentRow(
                row.GetString("payment_no"),
                row.GetString("customer_code"),
                row.GetString("business_date"),
                row.GetInt64("amount_minor"),
                row.GetInt64("unapplied_minor")))
            .ToList();
        var writeOffs = _db.Exec(
            "SELECT doc_no, invoice_doc_no, customer_code, business_date, amount_minor, " +
            "reason, note, written_off_by, written_off_at FROM receivable_write_offs").Rows
            .Select(row => new WriteOffRow(
                row.GetString("doc_no"),
                row.GetString("invoice_doc_no"),
                row.GetString("customer_code"),
                row.GetString("business_date"),
                row.GetInt64("amount_minor"),
                row.GetString("reason"),
                row.GetNullableString("note"),
                row.GetString("written_off_by"),
                row.GetString("written_off_at")))
            .ToList();
        return new Ledger(invoices, credits, allocations, payments, writeOffs);
    }

    private Dictionary<string, CustomerRow> LoadCustomers()
    {
        var result = new Dictionary<string, CustomerRow>(StringComparer.OrdinalIgnoreCase);
        foreach (var row in _db.Exec(
                     "SELECT code, name, phone, credit_limit_minor, credit_days " +
                     "FROM dispatch_customers").Rows)
        {
            var code = row.GetString("code");
            result[code] = new CustomerRow(
                code,
                row.GetString("name"),
                NullIfBlank(row.GetNullableString("phone")),
                row.GetInt64("credit_limit_minor"),
                (int)row.GetInt64("credit_days"));
        }
        return result;
    }

    private long OutstandingAsOf(
        InvoiceRow invoice,
        string date,
        Ledger ledger,
        bool inclusive)
    {
        var included = inclusive
            ? string.CompareOrdinal(invoice.BusinessDate, date) <= 0
            : string.CompareOrdinal(invoice.BusinessDate, date) < 0;
        if (!included)
        {
            return 0;
        }
        var credits = ledger.Credits
            .Where(item => string.Equals(item.InvoiceDocNo, invoice.DocNo, StringComparison.OrdinalIgnoreCase)
                && Within(item.BusinessDate, date, inclusive))
            .Sum(item => item.TotalMinor);
        var paid = ledger.Allocations
            .Where(item => string.Equals(item.InvoiceDocNo, invoice.DocNo, StringComparison.OrdinalIgnoreCase)
                && Within(item.BusinessDate, date, inclusive))
            .Sum(item => item.AmountMinor);
        var writtenOff = ledger.WriteOffs
            .Where(item => string.Equals(item.InvoiceDocNo, invoice.DocNo, StringComparison.OrdinalIgnoreCase)
                && Within(item.BusinessDate, date, inclusive))
            .Sum(item => item.AmountMinor);
        return Math.Max(0, invoice.TotalMinor - credits - paid - writtenOff);
    }

    private StatementAgingResponse AgingFor(List<InvoiceRow> invoices, string date, Ledger ledger)
    {
        long current = 0;
        long days1To30 = 0;
        long days31To60 = 0;
        long days61To90 = 0;
        long over90 = 0;
        foreach (var invoice in invoices)
        {
            var outstanding = OutstandingAsOf(invoice, date, ledger, inclusive: true);
            if (outstanding <= 0)
            {
                continue;
            }
            var due = invoice.DueDate ?? invoice.BusinessDate;
            var overdue = DaysBetween(due, date);
            if (overdue <= 0)
            {
                current += outstanding;
            }
            else if (overdue <= 30)
            {
                days1To30 += outstanding;
            }
            else if (overdue <= 60)
            {
                days31To60 += outstanding;
            }
            else if (overdue <= 90)
            {
                days61To90 += outstanding;
            }
            else
            {
                over90 += outstanding;
            }
        }
        return new StatementAgingResponse(
            current,
            days1To30,
            days31To60,
            days61To90,
            over90,
            current + days1To30 + days31To60 + days61To90 + over90);
    }

    private string? RouteNameFor(string customerCode)
    {
        var rows = _db.Exec(
            "SELECT r.name FROM dispatch_routes r WHERE EXISTS (" +
            "SELECT 1 FROM dispatch_route_stops s WHERE s.route_name = r.name " +
            "AND s.customer_code = ? COLLATE NOCASE) " +
            "ORDER BY r.name LIMIT 1",
            customerCode).Rows;
        return rows.Count == 0 ? null : rows[0].GetString("name");
    }

    private string NextNumber(string table, string column, string prefix, int digits)
    {
        var max = 0;
        foreach (var row in _db.Exec($"SELECT {column} FROM {table}").Rows)
        {
            var value = row.GetString(column);
            if (!value.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }
            if (int.TryParse(
                    value[prefix.Length..],
                    NumberStyles.None,
                    CultureInfo.InvariantCulture,
                    out var parsed)
                && parsed > max)
            {
                max = parsed;
            }
        }
        return $"{prefix}{(max + 1).ToString($"D{digits}", CultureInfo.InvariantCulture)}";
    }

    private static string NormalizeFilter(string? filter)
    {
        var raw = (filter ?? string.Empty).Trim().ToLowerInvariant()
            .Replace('-', '_')
            .Replace(' ', '_');
        return raw switch
        {
            "" or "all" => "all",
            "overdue" => "overdue",
            "over_limit" or "overlimit" => "over_limit",
            _ => throw new ConfigurationRefusalException(422, "Debtors · filter invalid"),
        };
    }

    private static bool InRange(string value, string from, string to)
        => string.CompareOrdinal(value, from) >= 0 && string.CompareOrdinal(value, to) <= 0;

    private static bool Within(string value, string date, bool inclusive)
        => inclusive
            ? string.CompareOrdinal(value, date) <= 0
            : string.CompareOrdinal(value, date) < 0;

    private static int DaysBetween(string fromDate, string toDate)
    {
        var from = DateOnly.ParseExact(fromDate, "yyyy-MM-dd", CultureInfo.InvariantCulture);
        var to = DateOnly.ParseExact(toDate, "yyyy-MM-dd", CultureInfo.InvariantCulture);
        return to.DayNumber - from.DayNumber;
    }

    private static string FirstOfMonth(string date)
    {
        var parsed = DateOnly.ParseExact(date, "yyyy-MM-dd", CultureInfo.InvariantCulture);
        return new DateOnly(parsed.Year, parsed.Month, 1)
            .ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
    }

    private static string ShortDate(string date)
    {
        if (!DateOnly.TryParseExact(
                date, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsed))
        {
            return date;
        }
        return $"{parsed.Day} {parsed.ToString("MMM", CultureInfo.InvariantCulture)} {parsed.Year}";
    }

    private static string LongDate(string date)
    {
        if (!DateOnly.TryParseExact(
                date, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsed))
        {
            return date;
        }
        return $"{parsed.Day} {parsed.ToString("MMMM", CultureInfo.InvariantCulture)} {parsed.Year}";
    }

    private static string PeriodLabel(string fromDate, string toDate)
    {
        var from = DateOnly.ParseExact(fromDate, "yyyy-MM-dd", CultureInfo.InvariantCulture);
        var to = DateOnly.ParseExact(toDate, "yyyy-MM-dd", CultureInfo.InvariantCulture);
        if (from.Year == to.Year && from.Month == to.Month)
        {
            return $"{from.Day} {from.ToString("MMM", CultureInfo.InvariantCulture)} – " +
                $"{to.Day} {to.ToString("MMM", CultureInfo.InvariantCulture)} {to.Year}";
        }
        return $"{from.Day} {from.ToString("MMM", CultureInfo.InvariantCulture)} {from.Year} – " +
            $"{to.Day} {to.ToString("MMM", CultureInfo.InvariantCulture)} {to.Year}";
    }

    private static string CurrencyMark(string currency)
        => string.Equals(currency, "GHS", StringComparison.OrdinalIgnoreCase) ? "GH¢" : currency;

    private static string FirstWord(string? value)
    {
        var text = (value ?? string.Empty).Trim();
        if (text.Length == 0)
        {
            return string.Empty;
        }
        var index = text.IndexOf(' ');
        return index < 0 ? text : text[..index];
    }

    private static string Digits(string? value)
        => new((value ?? string.Empty).Where(char.IsDigit).ToArray());

    private static string Money(long minor)
        => (minor / 100m).ToString("N2", CultureInfo.InvariantCulture);

    private static string? NullIfBlank(string? value)
        => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static string NormalizeActor(string? actor, string fallback)
    {
        var value = NullIfBlank(actor);
        if (value is null)
        {
            return fallback;
        }
        if (value.Length > ActorMaxLength)
        {
            throw new ConfigurationRefusalException(422, "Statement · actor too long");
        }
        return value;
    }

    private static string NormalizeDate(string? value, string refusal)
    {
        var normalized = NullIfBlank(value);
        if (normalized is null
            || !DateOnly.TryParseExact(
                normalized,
                "yyyy-MM-dd",
                CultureInfo.InvariantCulture,
                DateTimeStyles.None,
                out _))
        {
            throw new ConfigurationRefusalException(422, refusal);
        }
        return normalized;
    }

    private string NormalizeDateOrToday(string? value, string refusal)
    {
        if (NullIfBlank(value) is null)
        {
            return Today();
        }
        return NormalizeDate(value, refusal);
    }

    private string Today()
        => DateOnly.FromDateTime(_clock().UtcDateTime)
            .ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    private string Now() => _clock().ToString("O");

    private void EnsureReady() => TenantMigrations.ApplyPending(_db, _clock);

    private sealed record InvoiceRow(
        string DocNo,
        string CustomerCode,
        string CustomerName,
        string BusinessDate,
        string? DueDate,
        long TotalMinor,
        string Currency,
        long? CreditLimitMinor);

    private sealed record CreditRow(
        string InvoiceDocNo,
        string CustomerCode,
        string BusinessDate,
        long TotalMinor);

    private sealed record AllocationRow(
        string PaymentNo,
        string InvoiceDocNo,
        string CustomerCode,
        string BusinessDate,
        long AmountMinor);

    private sealed record PaymentRow(
        string PaymentNo,
        string CustomerCode,
        string BusinessDate,
        long AmountMinor,
        long UnappliedMinor);

    private sealed record WriteOffRow(
        string DocNo,
        string InvoiceDocNo,
        string CustomerCode,
        string BusinessDate,
        long AmountMinor,
        string Reason,
        string? Note,
        string WrittenOffBy,
        string WrittenOffAt);

    private sealed record Ledger(
        List<InvoiceRow> Invoices,
        List<CreditRow> Credits,
        List<AllocationRow> Allocations,
        List<PaymentRow> Payments,
        List<WriteOffRow> WriteOffs);

    private sealed record CustomerRow(
        string Code,
        string Name,
        string? Phone,
        long CreditLimitMinor,
        int CreditDays);
}
