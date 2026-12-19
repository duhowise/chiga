using System.Globalization;

namespace Chiga.Core;

/// <summary>
/// Posted sale documents, credit notes and customer payments. A delivered stop
/// posts one receipt for its cash/MoMo portion and one credit invoice for its
/// credit portion; the document lines carry the batch allocation snapshot so a
/// sale can never be separated from the bags that left the depot.
/// </summary>
public sealed class SaleDocumentStore
{
    private const int DocNoMaxLength = 40;
    private const int ActorMaxLength = 160;
    private const int ReasonMaxLength = 200;
    private const int NoteMaxLength = 500;
    private const int ReferenceMaxLength = 80;
    private const int FirstInvoiceNumber = 891;

    private readonly ITenantSqlDatabase _db;
    private readonly Func<DateTimeOffset> _clock;

    public SaleDocumentStore(ITenantSqlDatabase db, Func<DateTimeOffset>? clock = null)
    {
        _db = db ?? throw new ArgumentNullException(nameof(db));
        _clock = clock ?? (() => DateTimeOffset.UtcNow);
    }

    public void EnsureForTrip(string? tripNo, string? actor)
    {
        EnsureReady();
        var normalized = NormalizeTrip(tripNo);
        var rows = _db.Exec(
            "SELECT * FROM trip_settlements WHERE trip_no = ? COLLATE NOCASE",
            normalized).Rows;
        if (rows.Count == 0)
        {
            return;
        }
        EnsureTrip(rows[0], actor);
    }

    public (SaleDocumentResponse Document, bool Created) PostSegment(
        SaleDocumentPostRequest? request,
        string? actor)
    {
        EnsureReady();
        if (request is null)
        {
            throw new ConfigurationRefusalException(400, "Sale document · unreadable");
        }
        var tripNo = NormalizeTrip(request.TripNo);
        if (request.StopSeq is null || request.StopSeq.Value <= 0)
        {
            throw new ConfigurationRefusalException(422, "Sale document · stop invalid");
        }
        var docType = NormalizeDocType(request.DocType);
        if (docType is null)
        {
            throw new ConfigurationRefusalException(422, "Sale document · type invalid");
        }
        var existing = FindSegment(tripNo, request.StopSeq.Value, docType);
        if (existing is not null)
        {
            return (GetSaleDocument(existing), false);
        }
        var settlement = ReadSettlementHeader(tripNo)
            ?? throw new ConfigurationRefusalException(422, "Sale document · settlement not posted");
        var stopRow = _db.Exec(
            "SELECT seq, customer_code, customer_name, delivered_bags, credit_bags, " +
            "unit_price_minor, cash_minor, momo_minor FROM trip_settlement_stops " +
            "WHERE trip_no = ? COLLATE NOCASE AND seq = ?",
            settlement.GetString("trip_no"),
            request.StopSeq.Value).Rows.FirstOrDefault()
            ?? throw new ConfigurationRefusalException(422, "Sale document · not a sale");
        if (stopRow.GetInt64("delivered_bags") <= 0)
        {
            throw new ConfigurationRefusalException(422, "Sale document · not a sale");
        }
        var delivered = (int)stopRow.GetInt64("delivered_bags");
        var creditQty = Math.Clamp((int)stopRow.GetInt64("credit_bags"), 0, delivered);
        var nonCreditQty = delivered - creditQty;
        if (docType == "sale_receipt" && nonCreditQty <= 0)
        {
            throw new ConfigurationRefusalException(422, "Sale document · not a sale");
        }
        if (docType == "invoice" && creditQty <= 0)
        {
            throw new ConfigurationRefusalException(422, "Sale document · not a sale");
        }
        EnsureStop(settlement, stopRow, actor);
        var created = FindSegment(settlement.GetString("trip_no"), request.StopSeq.Value, docType)
            ?? throw new ConfigurationRefusalException(422, "Sale document · not a sale");
        return (GetSaleDocument(created), true);
    }

    public SaleDocumentResponse GetSaleDocument(string? docNo)
    {
        EnsureReady();
        var normalized = NormalizeDocNo(docNo, "Sale document · not found");
        var rows = _db.Exec(
            "SELECT * FROM sale_documents WHERE doc_no = ? COLLATE NOCASE",
            normalized).Rows;
        if (rows.Count == 0)
        {
            throw new ConfigurationRefusalException(404, "Sale document · not found");
        }
        return ReadSaleDocument(rows[0]);
    }

    public SaleDocumentListResponse ListSaleDocuments(
        string? tripNo,
        string? customerCode,
        string? docType,
        string? date)
    {
        EnsureReady();
        var normalizedTrip = NullIfBlank(tripNo);
        var normalizedCustomer = NullIfBlank(customerCode)?.ToUpperInvariant();
        var normalizedType = NullIfBlank(docType) is null ? null : NormalizeDocType(docType);
        if (NullIfBlank(docType) is not null && normalizedType is null)
        {
            throw new ConfigurationRefusalException(422, "Sale document · type invalid");
        }
        var normalizedDate = NullIfBlank(date);
        if (normalizedDate is not null && !IsDate(normalizedDate))
        {
            throw new ConfigurationRefusalException(422, "Sale document · date invalid");
        }

        var items = new List<SaleDocumentSummaryResponse>();
        var docRows = _db.Exec(
            "SELECT d.doc_no, d.doc_type, d.customer_code, d.customer_name, d.trip_no, " +
            "d.stop_seq, d.business_date, d.total_minor, " +
            "COALESCE((SELECT SUM(l.quantity) FROM sale_document_lines l " +
            "WHERE l.doc_no = d.doc_no), 0) AS bags, " +
            "(SELECT x.doc_no FROM sale_documents x WHERE x.trip_no = d.trip_no " +
            "AND x.stop_seq = d.stop_seq AND x.doc_type = 'sale_receipt' LIMIT 1) AS receipt_doc_no, " +
            "(SELECT x.doc_no FROM sale_documents x WHERE x.trip_no = d.trip_no " +
            "AND x.stop_seq = d.stop_seq AND x.doc_type = 'invoice' LIMIT 1) AS invoice_doc_no " +
            "FROM sale_documents d " +
            "ORDER BY d.trip_no COLLATE NOCASE, d.stop_seq, " +
            "CASE d.doc_type WHEN 'sale_receipt' THEN 0 ELSE 1 END, d.doc_no").Rows;
        foreach (var row in docRows)
        {
            if (normalizedTrip is not null
                && !string.Equals(row.GetString("trip_no"), normalizedTrip, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }
            if (normalizedCustomer is not null
                && !string.Equals(row.GetString("customer_code"), normalizedCustomer, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }
            if (normalizedType is not null
                && !string.Equals(row.GetString("doc_type"), normalizedType, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }
            if (normalizedDate is not null
                && !string.Equals(row.GetString("business_date"), normalizedDate, StringComparison.Ordinal))
            {
                continue;
            }
            var type = row.GetString("doc_type");
            items.Add(new SaleDocumentSummaryResponse(
                row.GetString("doc_no"),
                type,
                DocLabel(type),
                row.GetString("customer_code"),
                row.GetString("customer_name"),
                row.GetString("trip_no"),
                (int)row.GetInt64("stop_seq"),
                (int)row.GetInt64("bags"),
                row.GetInt64("total_minor"),
                NullIfBlank(row.GetNullableString("receipt_doc_no")),
                NullIfBlank(row.GetNullableString("invoice_doc_no"))));
        }

        var receipts = items.Count(item => item.DocType == "sale_receipt");
        var invoices = items.Count(item => item.DocType == "invoice");
        var bags = items.Sum(item => item.Bags);
        var value = items.Sum(item => item.TotalMinor);
        var expected = ExpectedBags(normalizedTrip, normalizedCustomer, normalizedDate, normalizedType);
        var checks = new List<SaleDocumentCheckResponse>
        {
            new(
                $"Check · {receipts} receipts + {invoices} invoices = {items.Count} documents",
                items.Count.ToString(CultureInfo.InvariantCulture),
                receipts + invoices == items.Count),
            new(
                $"Check · {bags} bags documented = {expected} sold",
                expected.ToString(CultureInfo.InvariantCulture),
                bags == expected),
        };
        return new SaleDocumentListResponse(
            items,
            items.Count,
            receipts,
            invoices,
            bags,
            value,
            checks);
    }

    public CreditNoteResponse PostCreditNote(CreditNotePostRequest? request, string? actor)
    {
        EnsureReady();
        if (request is null)
        {
            throw new ConfigurationRefusalException(400, "Credit note · unreadable");
        }
        var invoiceDocNo = NullIfBlank(request.InvoiceDocNo);
        if (invoiceDocNo is null)
        {
            throw new ConfigurationRefusalException(422, "Credit note · invoice required");
        }
        var invoiceRows = _db.Exec(
            "SELECT * FROM sale_documents WHERE doc_no = ? COLLATE NOCASE AND doc_type IN ('invoice', 'opening_invoice')",
            invoiceDocNo).Rows;
        if (invoiceRows.Count == 0)
        {
            throw new ConfigurationRefusalException(404, "Invoice · not found");
        }
        var invoice = invoiceRows[0];
        var canonicalInvoice = invoice.GetString("doc_no");
        if (request.Bags is null || request.Bags.Value <= 0)
        {
            throw new ConfigurationRefusalException(422, "Credit note · bags invalid");
        }
        var businessDate = NormalizeDate(request.BusinessDate, "Credit note · date invalid");
        OpeningBalanceStore.EnsurePostingOpen(_db, businessDate);
        var reason = NullIfBlank(request.Reason);
        if (reason is not null && reason.Length > ReasonMaxLength)
        {
            throw new ConfigurationRefusalException(422, "Credit note · reason too long");
        }
        var note = NullIfBlank(request.Note);
        if (note is not null && note.Length > NoteMaxLength)
        {
            throw new ConfigurationRefusalException(422, "Credit note · note too long");
        }
        var actorName = NormalizeActor(actor, "Credit note · actor required", "Credit note · actor too long");
        var line = _db.Exec(
            "SELECT COALESCE(SUM(quantity), 0) AS quantity, " +
            "COALESCE(MIN(unit_price_minor), 0) AS unit_price_minor " +
            "FROM sale_document_lines WHERE doc_no = ? COLLATE NOCASE",
            canonicalInvoice).Rows[0];
        var invoiceBags = (int)line.GetInt64("quantity");
        var unitPrice = line.GetInt64("unit_price_minor");
        if (unitPrice <= 0)
        {
            throw new ConfigurationRefusalException(422, "Credit note · invoice has no price");
        }
        var creditedRows = _db.Exec(
            "SELECT COALESCE(SUM(bags), 0) AS bags, COALESCE(SUM(total_minor), 0) AS total_minor " +
            "FROM credit_notes WHERE invoice_doc_no = ? COLLATE NOCASE",
            canonicalInvoice).Rows[0];
        var creditedBags = (int)creditedRows.GetInt64("bags");
        var creditedMinor = creditedRows.GetInt64("total_minor");
        var paidMinor = _db.Exec(
            "SELECT COALESCE(SUM(amount_minor), 0) AS total FROM payment_allocations " +
            "WHERE invoice_doc_no = ? COLLATE NOCASE",
            canonicalInvoice).Rows[0].GetInt64("total");
        var writtenOffMinor = _db.Exec(
            "SELECT COALESCE(SUM(amount_minor), 0) AS total FROM receivable_write_offs " +
            "WHERE invoice_doc_no = ? COLLATE NOCASE",
            canonicalInvoice).Rows[0].GetInt64("total");
        var invoiceTotal = invoice.GetInt64("total_minor");
        var amount = checked((long)request.Bags.Value * unitPrice);
        if (creditedBags + request.Bags.Value > invoiceBags)
        {
            throw new ConfigurationRefusalException(422, "Credit note · bags exceed");
        }
        if (amount > invoiceTotal - creditedMinor - paidMinor - writtenOffMinor)
        {
            throw new ConfigurationRefusalException(422, "Credit note · exceeds invoice");
        }
        var docNo = NextNumber("credit_notes", "doc_no", "CN-", 1, 4);
        var now = Now();
        _db.Exec(
            "INSERT INTO credit_notes(" +
            "doc_no, invoice_doc_no, customer_code, customer_name, business_date, bags, " +
            "unit_price_minor, credit_minor, discount_minor, tax_minor, total_minor, " +
            "reason, note, posted_at, posted_by, created_at) " +
            "VALUES (?, ?, ?, ?, ?, ?, ?, ?, 0, 0, ?, ?, ?, ?, ?, ?)",
            docNo,
            canonicalInvoice,
            invoice.GetString("customer_code"),
            invoice.GetString("customer_name"),
            businessDate,
            request.Bags.Value,
            unitPrice,
            amount,
            amount,
            reason ?? string.Empty,
            note,
            now,
            actorName,
            now);
        return GetCreditNote(docNo);
    }

    public CreditNoteResponse GetCreditNote(string? docNo)
    {
        EnsureReady();
        var normalized = NormalizeDocNo(docNo, "Credit note · not found");
        var rows = _db.Exec(
            "SELECT * FROM credit_notes WHERE doc_no = ? COLLATE NOCASE",
            normalized).Rows;
        if (rows.Count == 0)
        {
            throw new ConfigurationRefusalException(404, "Credit note · not found");
        }
        var row = rows[0];
        var invoiceNo = row.GetString("invoice_doc_no");
        var invoiceRows = _db.Exec(
            "SELECT * FROM sale_documents WHERE doc_no = ? COLLATE NOCASE",
            invoiceNo).Rows;
        if (invoiceRows.Count == 0)
        {
            throw new ConfigurationRefusalException(404, "Invoice · not found");
        }
        var invoice = invoiceRows[0];
        var invoiced = invoice.GetInt64("total_minor");
        var credited = _db.Exec(
            "SELECT COALESCE(SUM(total_minor), 0) AS total FROM credit_notes " +
            "WHERE invoice_doc_no = ? COLLATE NOCASE",
            invoiceNo).Rows[0].GetInt64("total");
        var paid = _db.Exec(
            "SELECT COALESCE(SUM(amount_minor), 0) AS total FROM payment_allocations " +
            "WHERE invoice_doc_no = ? COLLATE NOCASE",
            invoiceNo).Rows[0].GetInt64("total");
        var writtenOff = _db.Exec(
            "SELECT COALESCE(SUM(amount_minor), 0) AS total FROM receivable_write_offs " +
            "WHERE invoice_doc_no = ? COLLATE NOCASE",
            invoiceNo).Rows[0].GetInt64("total");
        var creditBalance = invoiced - credited;
        var outstanding = Math.Max(0, creditBalance - paid - writtenOff);
        var debtors = ReadDebtors();
        var customerBalance = debtors.ByCustomer.TryGetValue(
            row.GetString("customer_code"), out var balance) ? balance : 0;
        var otherCount = debtors.Count - (customerBalance > 0 ? 1 : 0);
        var otherMinor = debtors.Total - customerBalance;
        var paymentDocs = _db.Exec(
            "SELECT DISTINCT a.payment_no FROM payment_allocations a " +
            "WHERE a.invoice_doc_no = ? COLLATE NOCASE ORDER BY a.payment_no",
            invoiceNo).Rows
            .Select(item => item.GetString("payment_no"))
            .ToList();
        var check1 = new SaleDocumentCheckResponse(
            $"Check · {Money(invoiced)} − {Money(credited)} = {Money(creditBalance)}",
            Money(creditBalance),
            invoiced - credited == creditBalance);
        var check2 = new SaleDocumentCheckResponse(
            $"Check · {row.GetInt64("bags")} bags × {Money(row.GetInt64("unit_price_minor"))} = " +
            $"{Money(row.GetInt64("total_minor"))}",
            Money(row.GetInt64("total_minor")),
            row.GetInt64("total_minor") == row.GetInt64("bags") * row.GetInt64("unit_price_minor"));
        var check3 = new SaleDocumentCheckResponse(
            $"Check · payment due = {Money(outstanding)}",
            Money(outstanding),
            outstanding == Math.Max(0, creditBalance - paid - writtenOff));
        return new CreditNoteResponse(
            row.GetString("doc_no"),
            "posted",
            row.GetString("business_date"),
            row.GetString("posted_at"),
            row.GetString("posted_by"),
            row.GetString("customer_code"),
            row.GetString("customer_name"),
            invoiceNo,
            invoiced,
            outstanding,
            (int)row.GetInt64("bags"),
            row.GetInt64("unit_price_minor"),
            row.GetInt64("credit_minor"),
            row.GetInt64("discount_minor"),
            row.GetInt64("tax_minor"),
            row.GetInt64("total_minor"),
            creditBalance,
            outstanding,
            customerBalance,
            debtors.Count,
            debtors.Total,
            Math.Max(0, otherCount),
            Math.Max(0, otherMinor),
            0,
            "Receivables",
            "Sales · returned",
            row.GetString("reason"),
            row.GetNullableString("note"),
            paymentDocs,
            new List<SaleDocumentCheckResponse> { check1, check2, check3 });
    }

    public PaymentResponse RecordPayment(PaymentPostRequest? request, string? actor)
    {
        EnsureReady();
        if (request is null)
        {
            throw new ConfigurationRefusalException(400, "Payment · unreadable");
        }
        var method = NormalizeMethod(request.Method);
        var customerCode = NullIfBlank(request.CustomerCode)?.ToUpperInvariant();
        if (customerCode is null)
        {
            throw new ConfigurationRefusalException(422, "Payment · customer required");
        }
        var customerRows = _db.Exec(
            "SELECT code, name FROM dispatch_customers WHERE code = ? COLLATE NOCASE",
            customerCode).Rows;
        if (customerRows.Count == 0)
        {
            throw new ConfigurationRefusalException(422, "Payment · customer not found");
        }
        var customer = customerRows[0];
        if (request.AmountMinor is null || request.AmountMinor.Value <= 0)
        {
            throw new ConfigurationRefusalException(422, "Payment · amount invalid");
        }
        var reference = NullIfBlank(request.Reference);
        if (method == "momo" && reference is null)
        {
            throw new ConfigurationRefusalException(422, "Payment · reference required");
        }
        if (reference is not null && reference.Length > ReferenceMaxLength)
        {
            throw new ConfigurationRefusalException(422, "Payment · reference too long");
        }
        var accountCode = NullIfBlank(request.AccountCode)
            ?? (method == "cash" ? "cash" : "momo");
        var accountRows = _db.Exec(
            "SELECT code, name, kind, msisdn, currency FROM money_accounts WHERE code = ? COLLATE NOCASE",
            accountCode).Rows;
        if (accountRows.Count == 0)
        {
            accountRows = _db.Exec(
                "SELECT code, name, kind, msisdn, currency FROM money_accounts " +
                "WHERE kind = ? COLLATE NOCASE ORDER BY code LIMIT 1",
                method).Rows;
        }
        if (accountRows.Count == 0)
        {
            throw new ConfigurationRefusalException(422, "Payment · account not found");
        }
        var account = accountRows[0];
        if (!string.Equals(account.GetString("kind"), method, StringComparison.OrdinalIgnoreCase))
        {
            throw new ConfigurationRefusalException(422, "Payment · account kind invalid");
        }
        var businessDate = NullIfBlank(request.BusinessDate) is null
            ? DateOnly.FromDateTime(_clock().UtcDateTime).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)
            : NormalizeDate(request.BusinessDate, "Payment · date invalid");
        OpeningBalanceStore.EnsurePostingOpen(_db, businessDate);
        var note = NullIfBlank(request.Note);
        if (note is not null && note.Length > NoteMaxLength)
        {
            throw new ConfigurationRefusalException(422, "Payment · note too long");
        }
        var actorName = NormalizeActor(actor, "Payment · actor required", "Payment · actor too long");
        new CashBookStore(_db, _clock).EnsurePostable(account.GetString("code"), businessDate);
        var amount = request.AmountMinor.Value;
        var open = ReadOpenInvoices(customer.GetString("code"));
        var invoiceOpen = open.Sum(item => item.TotalMinor);
        var credited = open.Sum(item => item.CreditedMinor);
        var writtenOff = open.Sum(item => item.WrittenOffMinor);
        var owesBefore = open.Sum(item => item.OutstandingMinor);
        var oldestDue = open
            .Select(item => item.DueDate)
            .Where(value => !string.IsNullOrWhiteSpace(value))
            .OrderBy(value => value, StringComparer.Ordinal)
            .FirstOrDefault();
        var openDocNos = open.Select(item => item.DocNo).ToList();
        var debtorsBefore = ReadDebtors();

        var remaining = amount;
        var allocations = new List<(string InvoiceDocNo, long AmountMinor)>();
        foreach (var invoice in open)
        {
            if (remaining <= 0)
            {
                break;
            }
            var applied = Math.Min(remaining, invoice.OutstandingMinor);
            if (applied <= 0)
            {
                continue;
            }
            allocations.Add((invoice.DocNo, applied));
            remaining -= applied;
        }
        var appliedTotal = amount - remaining;
        var unapplied = remaining;
        var customerBefore = debtorsBefore.ByCustomer.TryGetValue(
            customer.GetString("code"), out var beforeBalance) ? beforeBalance : 0;
        var customerAfter = Math.Max(0, customerBefore - appliedTotal);
        var debtorsAfterCount = debtorsBefore.Count
            - (customerBefore > 0 && customerAfter == 0 ? 1 : 0);
        var debtorsAfterTotal = debtorsBefore.Total - appliedTotal;
        var paymentNo = NextNumber("customer_payments", "payment_no", "PAY-", 1, 4);
        var now = Now();
        _db.Exec(
            "INSERT INTO customer_payments(" +
            "payment_no, customer_code, customer_name, method, account_code, account_name, " +
            "account_msisdn, reference, amount_minor, applied_minor, unapplied_minor, currency, " +
            "business_date, received_at, received_by, note, invoice_open_minor, credited_minor, " +
            "writeoff_minor, owes_before_minor, oldest_due_date, open_invoice_count, open_invoice_doc_nos, " +
            "debtors_before_count, debtors_before_minor, debtors_after_count, " +
            "debtors_after_minor, created_at) " +
            "VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?)",
            paymentNo,
            customer.GetString("code"),
            customer.GetString("name"),
            method,
            account.GetString("code"),
            account.GetString("name"),
            NullIfBlank(account.GetNullableString("msisdn")),
            reference,
            amount,
            appliedTotal,
            unapplied,
            account.GetString("currency"),
            businessDate,
            now,
            actorName,
            note,
            invoiceOpen,
            credited,
            writtenOff,
            owesBefore,
            oldestDue,
            open.Count,
            string.Join(",", openDocNos),
            debtorsBefore.Count,
            debtorsBefore.Total,
            debtorsAfterCount,
            debtorsAfterTotal,
            now);
        var seq = 1;
        foreach (var allocation in allocations)
        {
            _db.Exec(
                "INSERT INTO payment_allocations(payment_no, seq, invoice_doc_no, amount_minor) " +
                "VALUES (?, ?, ?, ?)",
                paymentNo,
                seq++,
                allocation.InvoiceDocNo,
                allocation.AmountMinor);
        }
        new CashBookStore(_db, _clock).PostCustomerPayment(
            paymentNo,
            account.GetString("code"),
            customer.GetString("code"),
            customer.GetString("name"),
            reference,
            amount,
            businessDate,
            note,
            actorName);
        return GetPayment(paymentNo);
    }

    public PaymentResponse GetPayment(string? paymentNo)
    {
        EnsureReady();
        var normalized = NormalizeDocNo(paymentNo, "Payment · not found");
        var rows = _db.Exec(
            "SELECT p.*, a.kind AS account_kind FROM customer_payments p " +
            "LEFT JOIN money_accounts a ON a.code = p.account_code COLLATE NOCASE " +
            "WHERE p.payment_no = ? COLLATE NOCASE",
            normalized).Rows;
        if (rows.Count == 0)
        {
            throw new ConfigurationRefusalException(404, "Payment · not found");
        }
        var row = rows[0];
        var allocations = _db.Exec(
            "SELECT invoice_doc_no, amount_minor FROM payment_allocations " +
            "WHERE payment_no = ? COLLATE NOCASE ORDER BY seq",
            normalized).Rows
            .Select(item => new PaymentAllocationResponse(
                item.GetString("invoice_doc_no"),
                item.GetInt64("amount_minor")))
            .ToList();
        var creditDocuments = _db.Exec(
            "SELECT doc_no FROM credit_notes WHERE customer_code = ? COLLATE NOCASE ORDER BY doc_no",
            row.GetString("customer_code")).Rows
            .Select(item => item.GetString("doc_no"))
            .ToList();
        var amount = row.GetInt64("amount_minor");
        var applied = row.GetInt64("applied_minor");
        var unapplied = row.GetInt64("unapplied_minor");
        var invoiceOpen = row.GetInt64("invoice_open_minor");
        var credited = row.GetInt64("credited_minor");
        var writtenOff = row.GetInt64("writeoff_minor");
        var owesBefore = row.GetInt64("owes_before_minor");
        var owesAfter = Math.Max(0, owesBefore - applied);
        var debtorsBefore = row.GetInt64("debtors_before_minor");
        var debtorsAfter = row.GetInt64("debtors_after_minor");
        var openDocs = row.GetString("open_invoice_doc_nos")
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .ToList();
        var checks = new List<SaleDocumentCheckResponse>
        {
            new(
                writtenOff > 0
                    ? $"Check · {Money(invoiceOpen)} − {Money(credited)} − {Money(writtenOff)} = {Money(owesBefore)}"
                    : $"Check · {Money(invoiceOpen)} − {Money(credited)} = {Money(owesBefore)}",
                Money(owesBefore),
                invoiceOpen - credited - writtenOff == owesBefore),
            new(
                $"Check · {Money(applied)} allocated + {Money(unapplied)} unapplied = {Money(amount)} paid",
                Money(amount),
                applied + unapplied == amount),
            new(
                $"Check · {Money(owesBefore)} − {Money(applied)} = {Money(owesAfter)}",
                Money(owesAfter),
                owesBefore - applied == owesAfter),
            new(
                $"Check · {Money(debtorsBefore)} debtors − {Money(applied)} = {Money(debtorsAfter)}",
                Money(debtorsAfter),
                debtorsBefore - applied == debtorsAfter),
        };
        return new PaymentResponse(
            row.GetString("payment_no"),
            "posted",
            row.GetString("customer_code"),
            row.GetString("customer_name"),
            invoiceOpen,
            credited,
            owesBefore,
            owesAfter,
            NullIfBlank(row.GetNullableString("oldest_due_date")),
            (int)row.GetInt64("open_invoice_count"),
            openDocs,
            amount,
            applied,
            unapplied,
            row.GetString("method"),
            row.GetString("account_code"),
            row.GetString("account_name"),
            NullIfBlank(row.GetNullableString("account_msisdn")),
            NullIfBlank(row.GetNullableString("reference")),
            row.GetString("business_date"),
            row.GetString("received_at"),
            row.GetString("received_by"),
            row.GetNullableString("note"),
            applied,
            amount,
            (int)row.GetInt64("debtors_before_count"),
            debtorsBefore,
            (int)row.GetInt64("debtors_after_count"),
            debtorsAfter,
            allocations,
            allocations.Select(item => item.InvoiceDocNo).Distinct(StringComparer.OrdinalIgnoreCase).ToList(),
            creditDocuments,
            checks);
    }

    private void EnsureTrip(TenantSqlRow settlement, string? actor)
    {
        var tripNo = settlement.GetString("trip_no");
        var stops = _db.Exec(
            "SELECT seq, customer_code, customer_name, delivered_bags, credit_bags, " +
            "unit_price_minor, cash_minor, momo_minor FROM trip_settlement_stops " +
            "WHERE trip_no = ? COLLATE NOCASE ORDER BY seq",
            tripNo).Rows;
        foreach (var stop in stops)
        {
            if (stop.GetInt64("delivered_bags") <= 0)
            {
                continue;
            }
            EnsureStop(settlement, stop, actor);
        }
    }

    private void EnsureStop(TenantSqlRow settlement, TenantSqlRow stop, string? actor)
    {
        var tripNo = settlement.GetString("trip_no");
        var seq = (int)stop.GetInt64("seq");
        var delivered = (int)stop.GetInt64("delivered_bags");
        if (delivered <= 0)
        {
            return;
        }
        var creditQty = Math.Clamp((int)stop.GetInt64("credit_bags"), 0, delivered);
        var nonCreditQty = delivered - creditQty;
        var unitPrice = stop.GetInt64("unit_price_minor");
        var batches = ReadStopBatches(tripNo, seq);
        if (batches.Sum(item => item.Quantity) != delivered)
        {
            throw new ConfigurationRefusalException(422, "Sale document · allocations disagree");
        }
        var creditRemaining = creditQty;
        var creditSlices = new List<BatchSlice>();
        foreach (var slice in batches)
        {
            if (creditRemaining <= 0)
            {
                break;
            }
            var take = Math.Min(slice.Quantity, creditRemaining);
            if (take <= 0)
            {
                continue;
            }
            creditSlices.Add(new BatchSlice(slice.BatchCode, take, slice.UnitCostMinor));
            creditRemaining -= take;
            slice.Quantity -= take;
        }
        if (creditRemaining != 0)
        {
            throw new ConfigurationRefusalException(422, "Sale document · allocations disagree");
        }
        var receiptSlices = batches.Where(item => item.Quantity > 0)
            .Select(item => new BatchSlice(item.BatchCode, item.Quantity, item.UnitCostMinor))
            .ToList();
        if (receiptSlices.Sum(item => item.Quantity) != nonCreditQty)
        {
            throw new ConfigurationRefusalException(422, "Sale document · allocations disagree");
        }
        var actorName = NormalizeActor(actor, "Sale document · actor required", "Sale document · actor too long");
        var now = Now();
        var taxCode = settlement.GetString("tax_code");
        var businessDate = settlement.GetString("business_date");
        OpeningBalanceStore.EnsurePostingOpen(_db, businessDate);
        var riderName = settlement.GetString("rider_name");
        var vehiclePlate = settlement.GetString("vehicle_plate");
        var currency = _db.Exec(
            "SELECT COALESCE(MAX(currency), '') AS currency FROM dispatch_load_outs " +
            "WHERE trip_no = ? COLLATE NOCASE",
            tripNo).Rows.FirstOrDefault()?.GetString("currency") ?? "GHS";
        if (string.IsNullOrWhiteSpace(currency))
        {
            currency = "GHS";
        }

        if (nonCreditQty > 0 && FindSegment(tripNo, seq, "sale_receipt") is null)
        {
            var total = checked((long)nonCreditQty * unitPrice);
            var cash = stop.GetInt64("cash_minor");
            var momo = stop.GetInt64("momo_minor");
            var variance = cash + momo - total;
            var docNo = BuildReceiptNo(tripNo, seq);
            if (docNo.Length > DocNoMaxLength)
            {
                throw new ConfigurationRefusalException(422, "Sale document · number too long");
            }
            InsertDocument(
                docNo,
                "sale_receipt",
                businessDate,
                null,
                stop,
                tripNo,
                seq,
                riderName,
                vehiclePlate,
                currency,
                receiptSlices,
                nonCreditQty,
                unitPrice,
                0,
                total,
                cash,
                momo,
                0,
                variance,
                null,
                null,
                taxCode,
                now,
                actorName);
        }
        if (creditQty > 0 && FindSegment(tripNo, seq, "invoice") is null)
        {
            var total = checked((long)creditQty * unitPrice);
            var docNo = NextDraftInvoiceNumber();
            var loadOutStop = _db.Exec(
                "SELECT credit_limit_minor, credit_days FROM dispatch_load_out_stops " +
                "WHERE trip_no = ? COLLATE NOCASE AND seq = ?",
                tripNo,
                seq).Rows.FirstOrDefault();
            var creditLimit = loadOutStop?.GetInt64("credit_limit_minor") ?? 0;
            var creditDays = loadOutStop is null ? 0 : (int)loadOutStop.GetInt64("credit_days");
            var dueDate = DateOnly.ParseExact(businessDate, "yyyy-MM-dd", CultureInfo.InvariantCulture)
                .AddDays(creditDays)
                .ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            var existingInvoices = _db.Exec(
                "SELECT COALESCE(SUM(total_minor), 0) AS total FROM sale_documents " +
                "WHERE customer_code = ? COLLATE NOCASE AND doc_type IN ('invoice', 'opening_invoice')",
                stop.GetString("customer_code")).Rows[0].GetInt64("total");
            var limitAfter = creditLimit - existingInvoices - total;
            InsertDocument(
                docNo,
                "invoice",
                businessDate,
                dueDate,
                stop,
                tripNo,
                seq,
                riderName,
                vehiclePlate,
                currency,
                creditSlices,
                creditQty,
                unitPrice,
                0,
                total,
                0,
                0,
                total,
                0,
                creditLimit,
                limitAfter,
                taxCode,
                now,
                actorName);
        }
    }

    private void InsertDocument(
        string docNo,
        string docType,
        string businessDate,
        string? dueDate,
        TenantSqlRow stop,
        string tripNo,
        int stopSeq,
        string riderName,
        string vehiclePlate,
        string currency,
        List<BatchSlice> slices,
        int quantity,
        long unitPrice,
        long discount,
        long total,
        long cash,
        long momo,
        long credit,
        long variance,
        long? creditLimit,
        long? limitAfter,
        string taxCode,
        string postedAt,
        string postedBy)
    {
        var facts = ReadProductFacts(slices[0].BatchCode, currency);
        _db.Exec(
            "INSERT INTO sale_documents(" +
            "doc_no, doc_type, status, business_date, due_date, customer_code, customer_name, " +
            "trip_no, stop_seq, rider_name, vehicle_plate, currency, product_sku, product_name, " +
            "subtotal_minor, discount_minor, tax_minor, tax_code, total_minor, cash_minor, " +
            "momo_minor, credit_minor, variance_minor, credit_limit_minor, limit_after_minor, " +
            "posted_at, posted_by, created_at) " +
            "VALUES (?, ?, 'posted', ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, 0, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?)",
            docNo,
            docType,
            businessDate,
            dueDate,
            stop.GetString("customer_code"),
            stop.GetString("customer_name"),
            tripNo,
            stopSeq,
            riderName,
            vehiclePlate,
            currency,
            facts.Sku,
            facts.Name,
            total - discount,
            discount,
            taxCode,
            total,
            cash,
            momo,
            credit,
            variance,
            creditLimit,
            limitAfter,
            postedAt,
            postedBy,
            postedAt);
        _db.Exec(
            "INSERT INTO sale_document_lines(" +
            "doc_no, seq, product_sku, product_name, quantity, unit_price_minor, " +
            "discount_minor, tax_minor, line_total_minor) " +
            "VALUES (?, 1, ?, ?, ?, ?, ?, 0, ?)",
            docNo,
            facts.Sku,
            facts.Name,
            quantity,
            unitPrice,
            discount,
            total);
        var seq = 1;
        foreach (var slice in slices)
        {
            _db.Exec(
                "INSERT INTO sale_document_batches(" +
                "doc_no, line_seq, seq, batch_code, quantity, unit_cost_minor) " +
                "VALUES (?, 1, ?, ?, ?, ?)",
                docNo,
                seq++,
                slice.BatchCode,
                slice.Quantity,
                slice.UnitCostMinor);
        }
    }

    private SaleDocumentResponse ReadSaleDocument(TenantSqlRow row)
    {
        var docNo = row.GetString("doc_no");
        var docType = row.GetString("doc_type");
        var lines = new List<SaleDocumentLineResponse>();
        var batchCodes = new List<string>();
        long costMinor = 0;
        foreach (var line in _db.Exec(
                     "SELECT seq, product_sku, product_name, quantity, unit_price_minor, " +
                     "discount_minor, tax_minor, line_total_minor FROM sale_document_lines " +
                     "WHERE doc_no = ? COLLATE NOCASE ORDER BY seq",
                     docNo).Rows)
        {
            var lineSeq = (int)line.GetInt64("seq");
            var batches = new List<SaleBatchAllocationResponse>();
            foreach (var batch in _db.Exec(
                         "SELECT batch_code, quantity, unit_cost_minor FROM sale_document_batches " +
                         "WHERE doc_no = ? COLLATE NOCASE AND line_seq = ? ORDER BY seq",
                         docNo,
                         lineSeq).Rows)
            {
                var code = batch.GetString("batch_code");
                var qty = (int)batch.GetInt64("quantity");
                var unitCost = batch.GetInt64("unit_cost_minor");
                var sliceCost = qty * unitCost;
                costMinor += sliceCost;
                if (!batchCodes.Contains(code, StringComparer.OrdinalIgnoreCase))
                {
                    batchCodes.Add(code);
                }
                batches.Add(new SaleBatchAllocationResponse(code, qty, unitCost, sliceCost));
            }
            lines.Add(new SaleDocumentLineResponse(
                lineSeq,
                line.GetString("product_sku"),
                line.GetString("product_name"),
                (int)line.GetInt64("quantity"),
                line.GetInt64("unit_price_minor"),
                line.GetInt64("discount_minor"),
                line.GetInt64("tax_minor"),
                line.GetInt64("line_total_minor"),
                batches));
        }

        var sibling = _db.Exec(
            "SELECT doc_type, doc_no FROM sale_documents " +
            "WHERE trip_no = ? COLLATE NOCASE AND stop_seq = ? AND doc_no <> ? COLLATE NOCASE",
            row.GetString("trip_no"),
            row.GetInt64("stop_seq"),
            docNo).Rows;
        var receiptDocNo = docType == "sale_receipt"
            ? docNo
            : sibling.FirstOrDefault(item => item.GetString("doc_type") == "sale_receipt")?.GetString("doc_no");
        var invoiceDocNo = docType == "invoice"
            ? docNo
            : sibling.FirstOrDefault(item => item.GetString("doc_type") == "invoice")?.GetString("doc_no");
        var creditNotes = new List<SaleCreditNoteLinkResponse>();
        var payments = new List<SalePaymentLinkResponse>();
        var writeOffs = new List<SaleWriteOffLinkResponse>();
        long? outstanding = null;
        if (docType == "invoice")
        {
            var credited = 0L;
            foreach (var note in _db.Exec(
                         "SELECT doc_no, bags, total_minor, business_date, posted_at, posted_by " +
                         "FROM credit_notes WHERE invoice_doc_no = ? COLLATE NOCASE " +
                         "ORDER BY posted_at, doc_no",
                         docNo).Rows)
            {
                credited += note.GetInt64("total_minor");
                creditNotes.Add(new SaleCreditNoteLinkResponse(
                    note.GetString("doc_no"),
                    (int)note.GetInt64("bags"),
                    note.GetInt64("total_minor"),
                    note.GetString("business_date"),
                    note.GetString("posted_at"),
                    note.GetString("posted_by")));
            }
            var paid = 0L;
            foreach (var payment in _db.Exec(
                         "SELECT p.payment_no, a.amount_minor, p.method, p.reference, p.business_date " +
                         "FROM payment_allocations a JOIN customer_payments p " +
                         "ON p.payment_no = a.payment_no COLLATE NOCASE " +
                         "WHERE a.invoice_doc_no = ? COLLATE NOCASE ORDER BY p.received_at, a.seq",
                         docNo).Rows)
            {
                paid += payment.GetInt64("amount_minor");
                payments.Add(new SalePaymentLinkResponse(
                    payment.GetString("payment_no"),
                    payment.GetInt64("amount_minor"),
                    payment.GetString("method"),
                    NullIfBlank(payment.GetNullableString("reference")),
                    payment.GetString("business_date")));
            }
            var writtenOff = 0L;
            foreach (var writeOff in _db.Exec(
                         "SELECT doc_no, amount_minor, business_date, reason, written_off_at, " +
                         "written_off_by FROM receivable_write_offs " +
                         "WHERE invoice_doc_no = ? COLLATE NOCASE ORDER BY written_off_at, doc_no",
                         docNo).Rows)
            {
                writtenOff += writeOff.GetInt64("amount_minor");
                writeOffs.Add(new SaleWriteOffLinkResponse(
                    writeOff.GetString("doc_no"),
                    writeOff.GetInt64("amount_minor"),
                    writeOff.GetString("business_date"),
                    writeOff.GetString("reason"),
                    writeOff.GetString("written_off_at"),
                    writeOff.GetString("written_off_by")));
            }
            outstanding = Math.Max(0, row.GetInt64("total_minor") - credited - paid - writtenOff);
        }

        var quantity = lines.Sum(item => item.Quantity);
        var allocationBags = lines.Sum(item => item.BatchAllocations.Sum(batch => batch.Quantity));
        var unitPrice = lines.Count == 0 ? 0 : lines[0].UnitPriceMinor;
        var total = row.GetInt64("total_minor");
        var grossMargin = total - costMinor;
        var checks = new List<SaleDocumentCheckResponse>
        {
            new(
                $"Check · {quantity} bags × {Money(unitPrice)} = {Money(total)}",
                Money(total),
                quantity * unitPrice == total),
            new(
                docType == "invoice"
                    ? $"Check · {allocationBags} bags allocated = {quantity} credited"
                    : $"Check · {allocationBags} bags allocated = {quantity} sold",
                quantity.ToString(CultureInfo.InvariantCulture),
                allocationBags == quantity),
        };
        if (docType == "sale_receipt")
        {
            var cash = row.GetInt64("cash_minor");
            var momo = row.GetInt64("momo_minor");
            var variance = row.GetInt64("variance_minor");
            var label = variance == 0
                ? $"Check · {Money(cash)} + {Money(momo)} = {Money(total)}"
                : $"Check · {Money(cash)} + {Money(momo)} − ({SignedMoney(variance)}) = {Money(total)}";
            checks.Add(new SaleDocumentCheckResponse(
                label,
                Money(total),
                cash + momo - variance == total));
        }
        else
        {
            var credit = row.GetInt64("credit_minor");
            if (row.Get("credit_limit_minor") is not null && row.Get("limit_after_minor") is not null)
            {
                var limit = row.GetInt64("credit_limit_minor");
                var after = row.GetInt64("limit_after_minor");
                var used = limit - after;
                checks.Add(new SaleDocumentCheckResponse(
                    $"Check · {Money(limit)} − {Money(used)} = {Money(after)}",
                    Money(after),
                    limit - used == after && credit > 0));
            }
            var writtenOffTotal = writeOffs.Sum(item => item.AmountMinor);
            var checkLabel = writtenOffTotal > 0
                ? $"Check · {Money(total)} − {Money(creditNotes.Sum(item => item.TotalMinor))} − " +
                  $"{Money(payments.Sum(item => item.AppliedMinor))} − {Money(writtenOffTotal)} = {Money(outstanding ?? 0)}"
                : $"Check · {Money(total)} − {Money(creditNotes.Sum(item => item.TotalMinor))} − " +
                  $"{Money(payments.Sum(item => item.AppliedMinor))} = {Money(outstanding ?? 0)}";
            checks.Add(new SaleDocumentCheckResponse(
                checkLabel,
                Money(outstanding ?? 0),
                (outstanding ?? 0) ==
                    total - creditNotes.Sum(item => item.TotalMinor)
                    - payments.Sum(item => item.AppliedMinor) - writtenOffTotal));
        }
        return new SaleDocumentResponse(
            docNo,
            docType,
            DocLabel(docType),
            row.GetString("status"),
            row.GetString("business_date"),
            NullIfBlank(row.GetNullableString("due_date")),
            row.GetString("customer_code"),
            row.GetString("customer_name"),
            row.GetString("trip_no"),
            (int)row.GetInt64("stop_seq"),
            row.GetString("rider_name"),
            row.GetString("vehicle_plate"),
            row.GetString("currency"),
            row.GetString("product_sku"),
            row.GetString("product_name"),
            lines,
            row.GetInt64("subtotal_minor"),
            row.GetInt64("discount_minor"),
            row.GetInt64("tax_minor"),
            total,
            row.GetString("tax_code"),
            row.GetInt64("tax_minor") == 0
                ? "exempt"
                : (string.IsNullOrWhiteSpace(row.GetString("tax_code")) ? "taxable" : row.GetString("tax_code")),
            row.GetInt64("cash_minor"),
            row.GetInt64("momo_minor"),
            row.GetInt64("credit_minor"),
            row.GetInt64("variance_minor"),
            costMinor,
            grossMargin,
            row.Get("credit_limit_minor") is null ? null : row.GetInt64("credit_limit_minor"),
            row.Get("limit_after_minor") is null ? null : row.GetInt64("limit_after_minor"),
            outstanding,
            receiptDocNo,
            invoiceDocNo,
            batchCodes,
            creditNotes,
            payments,
            writeOffs,
            row.GetString("posted_at"),
            row.GetString("posted_by"),
            checks);
    }

    private TenantSqlRow? ReadSettlementHeader(string tripNo)
    {
        var rows = _db.Exec(
            "SELECT * FROM trip_settlements WHERE trip_no = ? COLLATE NOCASE",
            tripNo).Rows;
        return rows.Count == 0 ? null : rows[0];
    }

    private List<BatchSlice> ReadStopBatches(string tripNo, int seq)
    {
        var result = new List<BatchSlice>();
        foreach (var row in _db.Exec(
                     "SELECT batch_code, SUM(delivered_bags) AS quantity FROM trip_settlement_batches " +
                     "WHERE trip_no = ? COLLATE NOCASE AND stop_seq = ? AND delivered_bags > 0 " +
                     "GROUP BY batch_code COLLATE NOCASE ORDER BY MIN(seq)",
                     tripNo,
                     seq).Rows)
        {
            var code = row.GetString("batch_code");
            var quantity = (int)row.GetInt64("quantity");
            var facts = ReadProductFacts(code, string.Empty);
            result.Add(new BatchSlice(code, quantity, facts.CostMinor));
        }
        return result;
    }

    private ProductFacts ReadProductFacts(string batchCode, string fallbackCurrency)
    {
        var rows = _db.Exec(
            "SELECT product_sku, product_name, cost_per_good_bag_minor, currency " +
            "FROM production_batches WHERE batch_code = ? COLLATE NOCASE",
            batchCode).Rows;
        if (rows.Count == 0)
        {
            return new ProductFacts(string.Empty, string.Empty, 0, fallbackCurrency);
        }
        return new ProductFacts(
            rows[0].GetString("product_sku"),
            rows[0].GetString("product_name"),
            rows[0].GetInt64("cost_per_good_bag_minor"),
            rows[0].GetString("currency"));
    }

    private string? FindSegment(string tripNo, int stopSeq, string docType)
    {
        var rows = _db.Exec(
            "SELECT doc_no FROM sale_documents WHERE trip_no = ? COLLATE NOCASE " +
            "AND stop_seq = ? AND doc_type = ?",
            tripNo,
            stopSeq,
            docType).Rows;
        return rows.Count == 0 ? null : rows[0].GetString("doc_no");
    }

    private List<OpenInvoice> ReadOpenInvoices(string customerCode)
    {
        var result = new List<OpenInvoice>();
        foreach (var row in _db.Exec(
                     "SELECT d.doc_no, d.total_minor, d.due_date, d.business_date, " +
                     "COALESCE((SELECT SUM(c.total_minor) FROM credit_notes c " +
                     "WHERE c.invoice_doc_no = d.doc_no COLLATE NOCASE), 0) AS credited_minor, " +
                     "COALESCE((SELECT SUM(a.amount_minor) FROM payment_allocations a " +
                     "WHERE a.invoice_doc_no = d.doc_no COLLATE NOCASE), 0) AS paid_minor, " +
                     "COALESCE((SELECT SUM(w.amount_minor) FROM receivable_write_offs w " +
                     "WHERE w.invoice_doc_no = d.doc_no COLLATE NOCASE), 0) AS writeoff_minor " +
                     "FROM sale_documents d WHERE d.doc_type IN ('invoice', 'opening_invoice') " +
                     "AND d.customer_code = ? COLLATE NOCASE " +
                     "ORDER BY d.due_date IS NULL, d.due_date, d.business_date, d.doc_no",
                     customerCode).Rows)
        {
            var total = row.GetInt64("total_minor");
            var credited = row.GetInt64("credited_minor");
            var paid = row.GetInt64("paid_minor");
            var writtenOff = row.GetInt64("writeoff_minor");
            var outstanding = Math.Max(0, total - credited - paid - writtenOff);
            if (outstanding <= 0)
            {
                continue;
            }
            result.Add(new OpenInvoice(
                row.GetString("doc_no"),
                total,
                credited,
                paid,
                writtenOff,
                outstanding,
                NullIfBlank(row.GetNullableString("due_date")),
                row.GetString("business_date")));
        }
        return result;
    }

    private DebtorSnapshot ReadDebtors()
    {
        var byCustomer = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
        foreach (var row in _db.Exec(
                     "SELECT d.customer_code, d.total_minor, " +
                     "COALESCE((SELECT SUM(c.total_minor) FROM credit_notes c " +
                     "WHERE c.invoice_doc_no = d.doc_no COLLATE NOCASE), 0) AS credited_minor, " +
                     "COALESCE((SELECT SUM(a.amount_minor) FROM payment_allocations a " +
                     "WHERE a.invoice_doc_no = d.doc_no COLLATE NOCASE), 0) AS paid_minor, " +
                     "COALESCE((SELECT SUM(w.amount_minor) FROM receivable_write_offs w " +
                     "WHERE w.invoice_doc_no = d.doc_no COLLATE NOCASE), 0) AS writeoff_minor " +
                     "FROM sale_documents d WHERE d.doc_type IN ('invoice', 'opening_invoice')").Rows)
        {
            var outstanding = Math.Max(
                0,
                row.GetInt64("total_minor")
                - row.GetInt64("credited_minor")
                - row.GetInt64("paid_minor")
                - row.GetInt64("writeoff_minor"));
            if (outstanding <= 0)
            {
                continue;
            }
            var code = row.GetString("customer_code");
            byCustomer.TryGetValue(code, out var current);
            byCustomer[code] = current + outstanding;
        }
        return new DebtorSnapshot(byCustomer.Count, byCustomer.Values.Sum(), byCustomer);
    }

    private long ExpectedBags(
        string? tripNo,
        string? customerCode,
        string? date,
        string? docType)
    {
        var sql =
            "SELECT st.delivered_bags, st.credit_bags FROM trip_settlements s " +
            "JOIN trip_settlement_stops st ON st.trip_no = s.trip_no COLLATE NOCASE " +
            "WHERE st.delivered_bags > 0";
        var bindings = new List<object?>();
        if (tripNo is not null)
        {
            sql += " AND s.trip_no = ? COLLATE NOCASE";
            bindings.Add(tripNo);
        }
        if (customerCode is not null)
        {
            sql += " AND st.customer_code = ? COLLATE NOCASE";
            bindings.Add(customerCode);
        }
        if (date is not null)
        {
            sql += " AND s.business_date = ?";
            bindings.Add(date);
        }
        var total = 0L;
        foreach (var row in _db.Exec(sql, bindings.ToArray()).Rows)
        {
            var delivered = row.GetInt64("delivered_bags");
            var credit = Math.Min(row.GetInt64("credit_bags"), delivered);
            total += docType switch
            {
                "sale_receipt" => delivered - credit,
                "invoice" => credit,
                _ => delivered,
            };
        }
        return total;
    }

    private string NextDraftInvoiceNumber()
    {
        var max = FirstInvoiceNumber - 1;
        foreach (var row in _db.Exec(
                     "SELECT doc_no FROM sale_documents WHERE doc_type = 'invoice'").Rows)
        {
            var number = ParseNumber(row.GetString("doc_no"), "INV-");
            if (number > max)
            {
                max = number;
            }
        }
        return $"INV-{max + 1:D4}";
    }

    private string NextNumber(string table, string column, string prefix, int first, int digits)
    {
        var max = first - 1;
        foreach (var row in _db.Exec($"SELECT {column} FROM {table}").Rows)
        {
            var number = ParseNumber(row.GetString(column), prefix);
            if (number > max)
            {
                max = number;
            }
        }
        return $"{prefix}{(max + 1).ToString($"D{digits}", CultureInfo.InvariantCulture)}";
    }

    private static int ParseNumber(string value, string prefix)
    {
        if (!value.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
        {
            return 0;
        }
        return int.TryParse(
            value[prefix.Length..],
            NumberStyles.None,
            CultureInfo.InvariantCulture,
            out var parsed)
            ? parsed
            : 0;
    }

    private static string BuildReceiptNo(string tripNo, int stopSeq)
    {
        var suffix = tripNo.StartsWith("T-", StringComparison.OrdinalIgnoreCase)
            ? tripNo[2..]
            : tripNo;
        return $"SR-{suffix}{stopSeq:D2}";
    }

    private static string NormalizeTrip(string? tripNo)
    {
        var normalized = NullIfBlank(tripNo);
        if (normalized is null)
        {
            throw new ConfigurationRefusalException(422, "Sale document · trip required");
        }
        if (normalized.Length > 40)
        {
            throw new ConfigurationRefusalException(422, "Sale document · trip too long");
        }
        return normalized;
    }

    private static string NormalizeDocNo(string? value, string refusal)
    {
        var normalized = NullIfBlank(value);
        if (normalized is null)
        {
            throw new ConfigurationRefusalException(404, refusal);
        }
        return normalized;
    }

    private static string? NormalizeDocType(string? value)
    {
        var normalized = (value ?? string.Empty).Trim().ToLowerInvariant()
            .Replace(' ', '_')
            .Replace('-', '_');
        return normalized switch
        {
            "" => null,
            "receipt" or "sale_receipt" => "sale_receipt",
            "invoice" or "credit_invoice" => "invoice",
            _ => null,
        };
    }

    private static string DocLabel(string docType)
        => docType == "invoice" ? "Credit invoice" : "Sale receipt";

    private static string NormalizeMethod(string? value)
    {
        var normalized = (value ?? string.Empty).Trim().ToLowerInvariant()
            .Replace(' ', '_')
            .Replace('-', '_');
        return normalized switch
        {
            "" => throw new ConfigurationRefusalException(422, "Payment · method required"),
            "cash" => "cash",
            "momo" or "momo_wallet" => "momo",
            _ => throw new ConfigurationRefusalException(422, "Payment · method invalid"),
        };
    }

    private static string NormalizeActor(string? actor, string refusal, string tooLong)
    {
        var normalized = NullIfBlank(actor);
        if (normalized is null)
        {
            throw new ConfigurationRefusalException(422, refusal);
        }
        if (normalized.Length > ActorMaxLength)
        {
            throw new ConfigurationRefusalException(422, tooLong);
        }
        return normalized;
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

    private static bool IsDate(string value)
        => DateOnly.TryParseExact(
            value,
            "yyyy-MM-dd",
            CultureInfo.InvariantCulture,
            DateTimeStyles.None,
            out _);

    private static string? NullIfBlank(string? value)
        => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private string Now() => _clock().ToString("O");

    private static string Money(long minor)
        => (minor / 100m).ToString("N2", CultureInfo.InvariantCulture);

    private static string SignedMoney(long minor)
    {
        var text = (Math.Abs(minor) / 100m).ToString("N2", CultureInfo.InvariantCulture);
        return minor < 0 ? $"−{text}" : text;
    }

    private void EnsureReady() => TenantMigrations.ApplyPending(_db, _clock);

    private sealed record ProductFacts(string Sku, string Name, long CostMinor, string Currency);

    private sealed class BatchSlice
    {
        public BatchSlice(string batchCode, int quantity, long unitCostMinor)
        {
            BatchCode = batchCode;
            Quantity = quantity;
            UnitCostMinor = unitCostMinor;
        }

        public string BatchCode { get; }
        public int Quantity { get; set; }
        public long UnitCostMinor { get; }
    }

    private sealed record OpenInvoice(
        string DocNo,
        long TotalMinor,
        long CreditedMinor,
        long PaidMinor,
        long WrittenOffMinor,
        long OutstandingMinor,
        string? DueDate,
        string BusinessDate);

    private sealed record DebtorSnapshot(
        int Count,
        long Total,
        Dictionary<string, long> ByCustomer);
}
