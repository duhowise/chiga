using System.Globalization;
using System.Text.Json;

namespace Chiga.Core;

/// <summary>
/// Dated go-live opening balances: customer debt, supplier balances, cash and
/// finished-goods stock. Each opening document carries evidence, is recorded in
/// the append-only audit trail, and is backed by an underlying ledger record
/// that carries an opening marker rather than a live invoice or production run.
/// Locking go-live closes every date before it to new postings and locking.
/// </summary>
public sealed class OpeningBalanceStore
{
    public const string GoLiveDateKey = "go_live.date";
    public const string LockedAtKey = "go_live.locked_at";
    public const string LockedByKey = "go_live.locked_by";
    public const string DocumentsKey = "opening.documents";
    public const string SequenceKey = "opening.sequence";
    public const int EvidenceMaxLength = 500;
    public const int ActorMaxLength = 160;
    public const int CodeMaxLength = 64;
    public const int NameMaxLength = 160;
    public const int BatchMaxLength = 64;
    public const int CurrencyMaxLength = 3;

    private readonly ITenantSqlDatabase _db;
    private readonly Func<DateTimeOffset> _clock;

    public OpeningBalanceStore(ITenantSqlDatabase db, Func<DateTimeOffset>? clock = null)
    {
        _db = db ?? throw new ArgumentNullException(nameof(db));
        _clock = clock ?? (() => DateTimeOffset.UtcNow);
    }

    public static void EnsurePostingOpen(ITenantSqlDatabase db, string businessDate)
    {
        ArgumentNullException.ThrowIfNull(db);
        var rows = db.Exec(
            "SELECT key, value FROM tenant_meta WHERE key IN ('go_live.date', 'go_live.locked_at')").Rows;
        string? goLive = null;
        foreach (var row in rows)
        {
            if (string.Equals(row.GetString("key"), GoLiveDateKey, StringComparison.Ordinal))
            {
                goLive = row.GetNullableString("value");
            }
        }
        if (string.IsNullOrWhiteSpace(goLive))
        {
            return;
        }
        if (string.CompareOrdinal(businessDate, goLive) < 0)
        {
            throw new ConfigurationRefusalException(409, "Opening · period locked");
        }
    }

    public OpeningSummaryResponse Get()
    {
        EnsureReady();
        var goLive = Meta(GoLiveDateKey);
        var lockedAt = Meta(LockedAtKey);
        var lockedBy = Meta(LockedByKey);
        var documents = ReadDocuments();
        return new OpeningSummaryResponse(
            goLive,
            !string.IsNullOrWhiteSpace(lockedAt),
            lockedAt,
            lockedBy,
            documents.Count,
            documents.Sum(document => document.AmountMinor),
            documents);
    }

    public OpeningDocumentResponse PostCustomerDebt(
        OpeningCustomerDebtRequest? request, string? actor)
    {
        EnsureReady();
        RequireWritable();
        if (request is null)
        {
            throw new ConfigurationRefusalException(400, "Opening · unreadable");
        }
        var businessDate = RequireDate(request.BusinessDate, "Opening · date required");
        var evidence = RequireEvidence(request.Evidence);
        var actorName = RequireActor(actor);
        var code = RequireCode(request.CustomerCode, "Opening · customer required");
        var name = RequireName(request.CustomerName, "Opening · customer name required");
        var amount = RequireAmount(request.AmountMinor, "Opening · amount required");
        var currency = NormalizeCurrency(request.Currency);
        var dueDate = string.IsNullOrWhiteSpace(request.DueDate)
            ? businessDate
            : RequireDate(request.DueDate, "Opening · due date invalid");
        if (string.CompareOrdinal(dueDate, businessDate) < 0)
        {
            throw new ConfigurationRefusalException(422, "Opening · due date before date");
        }
        RequireGoLiveDate(businessDate);
        var number = NextOpeningNumber();
        var now = Now();
        var docNo = $"OB-CUST-{number}";
        _db.Exec(
            "INSERT INTO sale_documents(" +
            "doc_no, doc_type, status, business_date, due_date, customer_code, customer_name, " +
            "trip_no, stop_seq, rider_name, vehicle_plate, currency, product_sku, product_name, " +
            "subtotal_minor, discount_minor, tax_minor, tax_code, total_minor, cash_minor, " +
            "momo_minor, credit_minor, variance_minor, credit_limit_minor, limit_after_minor, " +
            "posted_at, posted_by, created_at) " +
            "VALUES (?, 'opening_invoice', 'posted', ?, ?, ?, ?, ?, 0, '', '', ?, " +
            "'OPENING', 'Opening balance', ?, 0, 0, '', ?, 0, 0, ?, 0, NULL, NULL, ?, ?, ?)",
            docNo,
            businessDate,
            dueDate,
            code,
            name,
            docNo,
            currency,
            amount,
            amount,
            amount,
            now,
            actorName,
            now);
        _db.Exec(
            "INSERT INTO sale_document_lines(" +
            "doc_no, seq, product_sku, product_name, quantity, unit_price_minor, " +
            "discount_minor, tax_minor, line_total_minor) " +
            "VALUES (?, 1, 'OPENING', 'Opening balance', 1, ?, 0, 0, ?)",
            docNo,
            amount,
            amount);
        var document = new OpeningDocumentResponse(
            docNo,
            "customer_debt",
            businessDate,
            name,
            code,
            amount,
            0,
            currency,
            evidence,
            actorName,
            now);
        AppendDocument(document);
        AppendAudit(actorName, businessDate, "Customer debt", evidence, docNo, "opening");
        return document;
    }

    public OpeningDocumentResponse PostSupplierBalance(
        OpeningSupplierBalanceRequest? request, string? actor)
    {
        EnsureReady();
        RequireWritable();
        if (request is null)
        {
            throw new ConfigurationRefusalException(400, "Opening · unreadable");
        }
        var businessDate = RequireDate(request.BusinessDate, "Opening · date required");
        var evidence = RequireEvidence(request.Evidence);
        var actorName = RequireActor(actor);
        var code = RequireCode(request.SupplierCode, "Opening · supplier required").ToUpperInvariant();
        var amount = RequireAmount(request.AmountMinor, "Opening · amount required");
        var currency = NormalizeCurrency(request.Currency);
        var dueDate = string.IsNullOrWhiteSpace(request.DueDate)
            ? businessDate
            : RequireDate(request.DueDate, "Opening · due date invalid");
        if (string.CompareOrdinal(dueDate, businessDate) < 0)
        {
            throw new ConfigurationRefusalException(422, "Opening · due date before date");
        }
        RequireGoLiveDate(businessDate);
        var existing = _db.Exec(
            "SELECT name FROM payables_suppliers WHERE code = ? COLLATE NOCASE", code).Rows;
        string supplierName;
        if (existing.Count > 0)
        {
            supplierName = existing[0].GetString("name");
        }
        else
        {
            supplierName = RequireName(request.SupplierName, "Opening · supplier name required");
            var now = Now();
            _db.Exec(
                "INSERT INTO payables_suppliers(code, name, type, active, created_by, created_at) " +
                "VALUES (?, ?, 'supplier', 1, ?, ?)",
                code,
                supplierName,
                actorName,
                now);
        }
        var number = NextOpeningNumber();
        var docNo = $"OB-SUP-{number}";
        var createdAt = Now();
        _db.Exec(
            "INSERT INTO payables_supplier_bills(" +
            "doc_no, supplier_code, supplier_name, supplier_invoice_no, goods_received_doc, " +
            "description, issued_date, due_date, basis, service_from, service_to, currency, " +
            "net_minor, tax_minor, total_minor, status, reference, note, created_by, created_at) " +
            "VALUES (?, ?, ?, NULL, NULL, 'Opening balance', ?, ?, 'actual', NULL, NULL, ?, " +
            "?, 0, ?, 'open', 'OPENING', ?, ?, ?)",
            docNo,
            code,
            supplierName,
            businessDate,
            dueDate,
            currency,
            amount,
            amount,
            evidence,
            actorName,
            createdAt);
        _db.Exec(
            "INSERT INTO payables_supplier_bill_lines(" +
            "doc_no, seq, item, cost_kind, lot, quantity, unit, unit_price_minor, " +
            "net_minor, tax_minor, value_minor, currency) " +
            "VALUES (?, 1, 'Opening balance', 'opening', NULL, '1', 'bill', ?, ?, 0, ?, ?)",
            docNo,
            amount,
            amount,
            amount,
            currency);
        var document = new OpeningDocumentResponse(
            docNo,
            "supplier_balance",
            businessDate,
            supplierName,
            code,
            amount,
            0,
            currency,
            evidence,
            actorName,
            createdAt);
        AppendDocument(document);
        AppendAudit(actorName, businessDate, "Supplier balance", evidence, docNo, "opening");
        return document;
    }

    public OpeningDocumentResponse PostCash(OpeningCashRequest? request, string? actor)
    {
        EnsureReady();
        RequireWritable();
        if (request is null)
        {
            throw new ConfigurationRefusalException(400, "Opening · unreadable");
        }
        var businessDate = RequireDate(request.BusinessDate, "Opening · date required");
        var evidence = RequireEvidence(request.Evidence);
        var actorName = RequireActor(actor);
        var code = RequireCode(request.AccountCode, "Opening · account required").ToUpperInvariant();
        var amount = RequireAmount(request.AmountMinor, "Opening · amount required");
        RequireGoLiveDate(businessDate);
        var accounts = _db.Exec(
            "SELECT code, name, kind, currency FROM money_accounts WHERE code = ? COLLATE NOCASE",
            code).Rows;
        string accountName;
        string accountKind;
        string currency;
        if (accounts.Count == 0)
        {
            if (string.IsNullOrWhiteSpace(request.AccountName)
                || string.IsNullOrWhiteSpace(request.AccountKind))
            {
                throw new ConfigurationRefusalException(422, "Opening · account not found");
            }
            var opened = new CashBookStore(_db, _clock).OpenAccount(new MoneyAccountOpenRequest
            {
                Code = code,
                Name = request.AccountName!.Trim(),
                Kind = request.AccountKind!.Trim(),
                Currency = NormalizeCurrency(request.Currency),
                FloatTargetMinor = 0,
            }, actorName);
            accountName = opened.Name;
            accountKind = opened.Kind;
            currency = opened.Currency;
        }
        else
        {
            accountName = accounts[0].GetString("name");
            accountKind = accounts[0].GetString("kind");
            currency = accounts[0].GetString("currency");
        }
        if (_db.Exec(
                "SELECT movement_no FROM money_movements " +
                "WHERE kind = 'opening' AND account_code = ? COLLATE NOCASE LIMIT 1",
                code).Rows.Count > 0)
        {
            throw new ConfigurationRefusalException(409, "Opening · account already set");
        }
        var existingBalance = _db.Exec(
            "SELECT COALESCE(SUM(delta_minor), 0) AS before FROM money_movements " +
            "WHERE account_code = ? COLLATE NOCASE", code).Rows[0].GetInt64("before");
        var number = NextOpeningNumber();
        var movementNo = $"OB-CASH-{number}";
        var now = Now();
        _db.Exec(
            "INSERT INTO money_movements(" +
            "movement_no, leg, account_code, account_name, account_kind, business_date, kind, " +
            "direction, amount_minor, delta_minor, balance_before_minor, balance_after_minor, " +
            "currency, reference, reason, note, counterparty, label, transfer_no, source_type, " +
            "source_ref, posted_at, posted_by, created_at) " +
            "VALUES (?, 0, ?, ?, ?, ?, 'opening', 'in', ?, ?, ?, ?, ?, ?, 'Opening balance', ?, " +
            "'', ?, NULL, 'opening_balance', ?, ?, ?, ?)",
            movementNo,
            code,
            accountName,
            accountKind,
            businessDate,
            amount,
            amount,
            existingBalance,
            existingBalance + amount,
            currency,
            movementNo,
            evidence,
            $"{movementNo} · Opening balance · {accountName}",
            movementNo,
            now,
            actorName,
            now);
        var document = new OpeningDocumentResponse(
            movementNo,
            "cash",
            businessDate,
            accountName,
            code,
            amount,
            0,
            currency,
            evidence,
            actorName,
            now);
        AppendDocument(document);
        AppendAudit(actorName, businessDate, "Cash balance", evidence, movementNo, "opening");
        return document;
    }

    public OpeningDocumentResponse PostFinishedGoods(
        OpeningFinishedGoodsRequest? request, string? actor)
    {
        EnsureReady();
        RequireWritable();
        if (request is null)
        {
            throw new ConfigurationRefusalException(400, "Opening · unreadable");
        }
        var businessDate = RequireDate(request.BusinessDate, "Opening · date required");
        var evidence = RequireEvidence(request.Evidence);
        var actorName = RequireActor(actor);
        var batchCode = RequireCode(request.BatchCode, "Opening · batch required");
        var sku = RequireCode(request.ProductSku, "Opening · product required");
        var productName = RequireName(request.ProductName, "Opening · product name required");
        if (request.GoodBags is null || request.GoodBags.Value <= 0)
        {
            throw new ConfigurationRefusalException(422, "Opening · bags required");
        }
        if (request.CostPerGoodBagMinor is null || request.CostPerGoodBagMinor.Value < 0)
        {
            throw new ConfigurationRefusalException(422, "Opening · cost required");
        }
        var expiryDate = RequireDate(request.ExpiryDate, "Opening · expiry required");
        var currency = NormalizeCurrency(request.Currency);
        RequireGoLiveDate(businessDate);
        if (_db.Exec(
                "SELECT batch_code FROM production_batches WHERE batch_code = ? COLLATE NOCASE",
                batchCode).Rows.Count > 0)
        {
            throw new ConfigurationRefusalException(409, "Opening · batch exists");
        }
        var bags = request.GoodBags.Value;
        var cost = request.CostPerGoodBagMinor.Value;
        long value;
        try
        {
            value = checked(bags * cost);
        }
        catch (OverflowException)
        {
            throw new ConfigurationRefusalException(422, "Opening · value invalid");
        }
        var number = NextOpeningNumber();
        var openingNo = $"OB-STK-{number}";
        var runNo = $"OPENING-{openingNo}";
        var now = Now();
        _db.Exec(
            "INSERT INTO production_batches(" +
            "batch_code, run_no, product_sku, product_name, good_bags, " +
            "cost_per_good_bag_minor, currency, expiry_date, shelf_life_days, " +
            "released_at, released_by, film_lot, created_at) " +
            "VALUES (?, ?, ?, ?, ?, ?, ?, ?, 0, ?, ?, NULL, ?)",
            batchCode,
            runNo,
            sku,
            productName,
            bags,
            cost,
            currency,
            expiryDate,
            now,
            actorName,
            now);
        var document = new OpeningDocumentResponse(
            openingNo,
            "finished_goods",
            businessDate,
            batchCode,
            sku,
            value,
            bags,
            currency,
            evidence,
            actorName,
            now);
        AppendDocument(document);
        AppendAudit(actorName, businessDate, "Finished goods", evidence, openingNo, "opening");
        return document;
    }

    public OpeningSummaryResponse Lock(string? actor, OpeningLockRequest? request = null)
    {
        EnsureReady();
        var actorName = RequireActor(actor);
        if (!string.IsNullOrWhiteSpace(Meta(LockedAtKey)))
        {
            throw new ConfigurationRefusalException(409, "Opening · already locked");
        }
        var evidence = RequireEvidence(request?.Evidence);
        var goLive = Meta(GoLiveDateKey);
        var documents = ReadDocuments();
        if (string.IsNullOrWhiteSpace(goLive) || documents.Count == 0)
        {
            throw new ConfigurationRefusalException(422, "Opening · empty");
        }
        var now = Now();
        PutMeta(LockedAtKey, now);
        PutMeta(LockedByKey, actorName);
        new AuditTrailStore(_db, _clock).Append(
            actorName,
            "Opening balances",
            "Locked",
            $"Go-live {goLive} · {documents.Count} opening documents · {evidence}",
            goLive,
            "opening_lock");
        return Get();
    }

    private void RequireWritable()
    {
        if (!string.IsNullOrWhiteSpace(Meta(LockedAtKey)))
        {
            throw new ConfigurationRefusalException(409, "Opening · already locked");
        }
    }

    private void RequireGoLiveDate(string businessDate)
    {
        var existing = Meta(GoLiveDateKey);
        if (string.IsNullOrWhiteSpace(existing))
        {
            PutMeta(GoLiveDateKey, businessDate);
            return;
        }
        if (!string.Equals(existing, businessDate, StringComparison.Ordinal))
        {
            throw new ConfigurationRefusalException(422, "Opening · date mismatch");
        }
    }

    private string NextOpeningNumber()
    {
        var rows = _db.Exec(
            "SELECT value FROM tenant_meta WHERE key = ?", SequenceKey).Rows;
        var current = rows.Count == 0 || !int.TryParse(rows[0].GetString("value"),
            NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed)
            ? 0
            : parsed;
        var next = current + 1;
        PutMeta(SequenceKey, next.ToString(CultureInfo.InvariantCulture));
        return next.ToString("D4", CultureInfo.InvariantCulture);
    }

    private List<OpeningDocumentResponse> ReadDocuments()
    {
        var raw = Meta(DocumentsKey);
        if (string.IsNullOrWhiteSpace(raw))
        {
            return new List<OpeningDocumentResponse>();
        }
        try
        {
            return JsonSerializer.Deserialize(
                raw,
                OpeningJsonContext.Default.ListOpeningDocumentResponse)
                ?? new List<OpeningDocumentResponse>();
        }
        catch (JsonException)
        {
            return new List<OpeningDocumentResponse>();
        }
    }

    private void AppendDocument(OpeningDocumentResponse document)
    {
        var documents = ReadDocuments();
        documents.Add(document);
        PutMeta(DocumentsKey, JsonSerializer.Serialize(
            documents,
            OpeningJsonContext.Default.ListOpeningDocumentResponse));
    }

    private void AppendAudit(
        string actor, string businessDate, string action, string evidence,
        string document, string kind)
        => new AuditTrailStore(_db, _clock).Append(
            actor,
            businessDate,
            action,
            evidence,
            document,
            kind);

    private string? Meta(string key)
    {
        var rows = _db.Exec("SELECT value FROM tenant_meta WHERE key = ?", key).Rows;
        return rows.Count == 0 ? null : rows[0].GetNullableString("value");
    }

    private void PutMeta(string key, string value)
        => _db.Exec(
            "INSERT INTO tenant_meta(key, value, updated_at) VALUES (?, ?, ?) " +
            "ON CONFLICT(key) DO UPDATE SET value = excluded.value, updated_at = excluded.updated_at",
            key,
            value,
            Now());

    private static string RequireDate(string? value, string refusal)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            throw new ConfigurationRefusalException(422, refusal);
        }
        if (!DateOnly.TryParseExact(value.Trim(), "yyyy-MM-dd", CultureInfo.InvariantCulture,
                DateTimeStyles.None, out var date))
        {
            throw new ConfigurationRefusalException(422, refusal);
        }
        return date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
    }

    private static string RequireEvidence(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            throw new ConfigurationRefusalException(422, "Opening · evidence required");
        }
        var trimmed = value.Trim();
        if (trimmed.Length > EvidenceMaxLength)
        {
            throw new ConfigurationRefusalException(422, "Opening · evidence too long");
        }
        return trimmed;
    }

    private static string RequireActor(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            throw new ConfigurationRefusalException(422, "Opening · actor required");
        }
        var trimmed = value.Trim();
        if (trimmed.Length > ActorMaxLength)
        {
            throw new ConfigurationRefusalException(422, "Opening · actor too long");
        }
        return trimmed;
    }

    private static string RequireCode(string? value, string refusal)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            throw new ConfigurationRefusalException(422, refusal);
        }
        var trimmed = value.Trim();
        if (trimmed.Length > CodeMaxLength)
        {
            throw new ConfigurationRefusalException(422, refusal);
        }
        return trimmed;
    }

    private static string RequireName(string? value, string refusal)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            throw new ConfigurationRefusalException(422, refusal);
        }
        var trimmed = value.Trim();
        if (trimmed.Length > NameMaxLength)
        {
            throw new ConfigurationRefusalException(422, refusal);
        }
        return trimmed;
    }

    private static long RequireAmount(long? value, string refusal)
    {
        if (value is null || value.Value <= 0)
        {
            throw new ConfigurationRefusalException(422, refusal);
        }
        return value.Value;
    }

    private static string NormalizeCurrency(string? value)
    {
        var currency = string.IsNullOrWhiteSpace(value) ? "GHS" : value.Trim().ToUpperInvariant();
        if (currency.Length > CurrencyMaxLength)
        {
            throw new ConfigurationRefusalException(422, "Opening · currency invalid");
        }
        return currency;
    }

    private string Now() => _clock().ToUniversalTime().ToString("O", CultureInfo.InvariantCulture);

    private void EnsureReady() => TenantMigrations.ApplyPending(_db, _clock);
}
