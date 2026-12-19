using System.Globalization;
using System.Text.Json;

namespace Chiga.Core;

/// <summary>
/// Returnable containers and customer deposits. Only product lines configured
/// as returnable may hold containers; sachet lines never enter this ledger.
/// A deposit collected is cash with a customer-deposit liability, a returned
/// container refunds or forfeits the released deposit to other income when the
/// container is missing, and deposits are never netted against receivables.
/// </summary>
public sealed class ReturnablesStore
{
    public const string LedgerKey = "returnables.ledger";
    public const string SequenceKey = "returnables.sequence";

    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    private readonly ITenantSqlDatabase _db;
    private readonly Func<DateTimeOffset> _clock;

    public ReturnablesStore(ITenantSqlDatabase db, Func<DateTimeOffset>? clock = null)
    {
        _db = db ?? throw new ArgumentNullException(nameof(db));
        _clock = clock ?? (() => DateTimeOffset.UtcNow);
    }

    public ReturnablesSummaryResponse Summary()
    {
        EnsureReady();
        var entries = ReadEntries();
        var movements = entries.Select(ToResponse).ToList();
        var custody = BuildCustody(entries);
        return new ReturnablesSummaryResponse(
            custody,
            movements,
            custody.Sum(item => item.QuantityWithCustomer),
            custody.Sum(item => item.DepositHeldMinor),
            CurrencyFor(null));
    }

    public ReturnablePostingResponse Collect(
        ReturnableDepositRequest? request, string? actor)
    {
        EnsureReady();
        if (request is null)
        {
            throw new ConfigurationRefusalException(400, "Returnables · unreadable");
        }
        var actorName = RequireText(actor, "Returnables · actor required", 160);
        var businessDate = RequireDate(request.BusinessDate, "Returnables · date invalid");
        OpeningBalanceStore.EnsurePostingOpen(_db, businessDate);
        var customerCode = RequireText(
            request.CustomerCode, "Returnables · customer required", 64);
        var customerName = RequireText(
            request.CustomerName, "Returnables · customer name required", 160);
        var product = RequireReturnableProduct(request.ProductSku);
        var containerKind = ResolveContainerKind(request.ContainerKind, product.AtomicUnit);
        var quantity = request.Quantity ?? 0;
        if (quantity <= 0)
        {
            throw new ConfigurationRefusalException(422, "Returnables · quantity required");
        }
        var deposit = request.DepositMinor ?? 0;
        if (deposit <= 0)
        {
            throw new ConfigurationRefusalException(422, "Returnables · deposit required");
        }
        var evidence = RequireText(request.Evidence, "Returnables · evidence required", 500);
        var reference = NormalizeReference(request.Reference);
        var account = ResolveAccount(request.AccountCode);
        var entries = ReadEntries();
        if (reference is not null)
        {
            var existing = entries.FirstOrDefault(entry =>
                entry.Kind == "collect"
                && string.Equals(entry.Reference, reference, StringComparison.OrdinalIgnoreCase));
            if (existing is not null)
            {
                return ToPosting(entries, existing);
            }
        }
        var number = NextNumber();
        var entryNo = $"RET-{number:D4}";
        var movementNo = PostMovement(
            account,
            businessDate,
            "customer_deposit",
            deposit,
            customerCode,
            customerName,
            $"Customer deposit · {product.Sku} · {quantity} {containerKind}",
            entryNo,
            evidence,
            actorName);
        var entry = new ReturnableLedgerEntry
        {
            EntryNo = entryNo,
            Kind = "collect",
            BusinessDate = businessDate,
            CustomerCode = customerCode,
            CustomerName = customerName,
            ProductSku = product.Sku,
            ProductName = product.ProductName,
            ContainerKind = containerKind,
            Quantity = quantity,
            DepositChangeMinor = deposit,
            MovementNo = movementNo,
            Reference = reference,
            Evidence = evidence,
            CreatedBy = actorName,
            CreatedAt = Now(),
        };
        entries.Add(entry);
        WriteEntries(entries);
        return ToPosting(entries, entry);
    }

    public ReturnablePostingResponse Return(
        ReturnableReturnRequest? request, string? actor)
    {
        EnsureReady();
        if (request is null)
        {
            throw new ConfigurationRefusalException(400, "Returnables · unreadable");
        }
        var actorName = RequireText(actor, "Returnables · actor required", 160);
        var businessDate = RequireDate(request.BusinessDate, "Returnables · date invalid");
        OpeningBalanceStore.EnsurePostingOpen(_db, businessDate);
        var customerCode = RequireText(
            request.CustomerCode, "Returnables · customer required", 64);
        var product = RequireReturnableProduct(request.ProductSku);
        var containerKind = ResolveContainerKind(request.ContainerKind, product.AtomicUnit);
        var quantity = request.Quantity ?? 0;
        var missing = request.MissingQuantity ?? 0;
        if (quantity < 0 || missing < 0 || quantity + missing <= 0)
        {
            throw new ConfigurationRefusalException(422, "Returnables · quantity required");
        }
        var evidence = RequireText(request.Evidence, "Returnables · evidence required", 500);
        var reference = NormalizeReference(request.Reference);
        var entries = ReadEntries();
        if (reference is not null)
        {
            var existing = entries.FirstOrDefault(entry =>
                entry.Kind == "return"
                && string.Equals(entry.Reference, reference, StringComparison.OrdinalIgnoreCase));
            if (existing is not null)
            {
                return ToPosting(entries, existing);
            }
        }
        var custody = BuildCustody(entries).FirstOrDefault(item =>
            string.Equals(item.CustomerCode, customerCode, StringComparison.OrdinalIgnoreCase)
            && string.Equals(item.ProductSku, product.Sku, StringComparison.OrdinalIgnoreCase)
            && string.Equals(item.ContainerKind, containerKind, StringComparison.OrdinalIgnoreCase));
        var heldQuantity = custody?.QuantityWithCustomer ?? 0;
        var heldDeposit = custody?.DepositHeldMinor ?? 0;
        if (quantity + missing > heldQuantity)
        {
            throw new ConfigurationRefusalException(422, "Returnables · quantity exceeds custody");
        }
        var perContainer = heldQuantity > 0
            ? (decimal)heldDeposit / heldQuantity
            : 0m;
        var returnedDeposit = RoundMoney(perContainer * quantity);
        var releasedDeposit = RoundMoney(perContainer * (quantity + missing));
        var refund = request.RefundMinor ?? returnedDeposit;
        if (refund < 0 || refund > returnedDeposit)
        {
            throw new ConfigurationRefusalException(422, "Returnables · refund invalid");
        }
        var forfeit = releasedDeposit - refund;
        var account = refund > 0 ? ResolveAccount(request.AccountCode) : null;
        var number = NextNumber();
        var entryNo = $"RET-{number:D4}";
        string? refundMovementNo = null;
        if (refund > 0)
        {
            refundMovementNo = PostMovement(
                account!,
                businessDate,
                "customer_deposit_refund",
                -refund,
                customerCode,
                custody!.CustomerName,
                $"Deposit refund · {product.Sku} · {quantity} {containerKind}",
                entryNo,
                evidence,
                actorName);
        }
        var entry = new ReturnableLedgerEntry
        {
            EntryNo = entryNo,
            Kind = "return",
            BusinessDate = businessDate,
            CustomerCode = custody!.CustomerCode,
            CustomerName = custody.CustomerName,
            ProductSku = product.Sku,
            ProductName = product.ProductName,
            ContainerKind = containerKind,
            Quantity = quantity,
            ReturnedQuantity = quantity,
            MissingQuantity = missing,
            DepositChangeMinor = -releasedDeposit,
            RefundMinor = refund,
            ForfeitMinor = forfeit,
            RefundMovementNo = refundMovementNo,
            Reference = reference,
            Evidence = evidence,
            CreatedBy = actorName,
            CreatedAt = Now(),
        };
        entries.Add(entry);
        WriteEntries(entries);
        return ToPosting(entries, entry);
    }

    private ReturnablePostingResponse ToPosting(
        List<ReturnableLedgerEntry> entries, ReturnableLedgerEntry entry)
    {
        var custody = BuildCustody(entries);
        var key = CustodyKey(entry.CustomerCode, entry.ProductSku, entry.ContainerKind);
        var item = custody.FirstOrDefault(row =>
            CustodyKey(row.CustomerCode, row.ProductSku, row.ContainerKind) == key);
        return new ReturnablePostingResponse(
            ToResponse(entry),
            item,
            custody.Sum(row => row.QuantityWithCustomer),
            custody.Sum(row => row.DepositHeldMinor),
            CurrencyFor(entry.MovementNo ?? entry.RefundMovementNo));
    }

    private List<ReturnableCustodyResponse> BuildCustody(List<ReturnableLedgerEntry> entries)
    {
        var custody = new Dictionary<string, ReturnableCustodyResponse>(StringComparer.OrdinalIgnoreCase);
        foreach (var entry in entries)
        {
            var key = CustodyKey(entry.CustomerCode, entry.ProductSku, entry.ContainerKind);
            custody.TryGetValue(key, out var existing);
            var quantity = (existing?.QuantityWithCustomer ?? 0)
                + (entry.Kind == "collect"
                    ? entry.Quantity
                    : -(entry.ReturnedQuantity + entry.MissingQuantity));
            var deposit = (existing?.DepositHeldMinor ?? 0) + entry.DepositChangeMinor;
            custody[key] = new ReturnableCustodyResponse(
                entry.CustomerCode,
                entry.CustomerName,
                entry.ProductSku,
                entry.ProductName,
                entry.ContainerKind,
                quantity,
                deposit);
        }
        return custody.Values
            .OrderBy(item => item.CustomerCode, StringComparer.OrdinalIgnoreCase)
            .ThenBy(item => item.ProductSku, StringComparer.OrdinalIgnoreCase)
            .ThenBy(item => item.ContainerKind, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    private static string CustodyKey(string customer, string sku, string kind)
        => $"{customer}|{sku}|{kind}".ToLowerInvariant();

    private static ReturnableMovementResponse ToResponse(ReturnableLedgerEntry entry)
        => new(
            entry.EntryNo,
            entry.Kind,
            entry.BusinessDate,
            entry.CustomerCode,
            entry.CustomerName,
            entry.ProductSku,
            entry.ProductName,
            entry.ContainerKind,
            entry.Kind == "collect" ? entry.Quantity : entry.ReturnedQuantity,
            entry.MissingQuantity,
            entry.DepositChangeMinor,
            entry.RefundMinor,
            entry.ForfeitMinor,
            entry.MovementNo,
            entry.RefundMovementNo,
            entry.Evidence,
            entry.CreatedBy,
            entry.CreatedAt);

    private ProductUnitResponse RequireReturnableProduct(string? sku)
    {
        var product = new ProductLineStore(_db, _clock).UnitForSku(sku);
        if (product is null)
        {
            throw new ConfigurationRefusalException(422, "Returnables · product not found");
        }
        if (!product.Returnable)
        {
            throw new ConfigurationRefusalException(422, "Returnables · line not returnable");
        }
        return product;
    }

    private MoneyAccount ResolveAccount(string? code)
    {
        TenantSqlRow? row;
        if (string.IsNullOrWhiteSpace(code))
        {
            var rows = _db.Exec(
                "SELECT code, name, kind, currency FROM money_accounts " +
                "ORDER BY CASE kind WHEN 'Cash' THEN 1 WHEN 'MoMo' THEN 2 WHEN 'Bank' THEN 3 ELSE 9 END, code")
                .Rows;
            row = rows.Count == 0 ? null : rows[0];
        }
        else
        {
            var rows = _db.Exec(
                "SELECT code, name, kind, currency FROM money_accounts WHERE code = ? COLLATE NOCASE",
                code.Trim()).Rows;
            row = rows.Count == 0 ? null : rows[0];
        }
        if (row is null)
        {
            throw new ConfigurationRefusalException(422, "Returnables · account not found");
        }
        return new MoneyAccount(
            row.GetString("code"),
            row.GetString("name"),
            row.GetString("kind"),
            row.GetString("currency"));
    }

    private string PostMovement(
        MoneyAccount account,
        string businessDate,
        string kind,
        long delta,
        string customerCode,
        string customerName,
        string reason,
        string entryNo,
        string evidence,
        string actor)
    {
        var before = _db.Exec(
            "SELECT COALESCE(SUM(delta_minor), 0) AS before FROM money_movements " +
            "WHERE account_code = ? COLLATE NOCASE",
            account.Code).Rows[0].GetInt64("before");
        var amount = Math.Abs(delta);
        var direction = delta >= 0 ? "in" : "out";
        var movementNo = kind == "customer_deposit"
            ? $"DEP-{entryNo[4..]}"
            : $"DRF-{entryNo[4..]}";
        var now = Now();
        _db.Exec(
            "INSERT INTO money_movements(" +
            "movement_no, leg, account_code, account_name, account_kind, business_date, kind, " +
            "direction, amount_minor, delta_minor, balance_before_minor, balance_after_minor, " +
            "currency, reference, reason, note, counterparty, label, transfer_no, source_type, " +
            "source_ref, posted_at, posted_by, created_at) " +
            "VALUES (?, 0, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, NULL, 'returnables', ?, ?, ?, ?)",
            movementNo,
            account.Code,
            account.Name,
            account.Kind,
            businessDate,
            kind,
            direction,
            amount,
            delta,
            before,
            before + delta,
            account.Currency,
            entryNo,
            reason,
            evidence,
            customerCode,
            $"{movementNo} · {customerName} · {reason}",
            entryNo,
            now,
            actor,
            now);
        return movementNo;
    }

    private List<ReturnableLedgerEntry> ReadEntries()
    {
        var rows = _db.Exec("SELECT value FROM tenant_meta WHERE key = ?", LedgerKey).Rows;
        if (rows.Count == 0)
        {
            return new List<ReturnableLedgerEntry>();
        }
        var raw = rows[0].GetNullableString("value");
        if (string.IsNullOrWhiteSpace(raw))
        {
            return new List<ReturnableLedgerEntry>();
        }
        try
        {
            return JsonSerializer.Deserialize(
                raw,
                ReturnablesJsonContext.Default.ListReturnableLedgerEntry)
                ?? new List<ReturnableLedgerEntry>();
        }
        catch (JsonException)
        {
            return new List<ReturnableLedgerEntry>();
        }
    }

    private void WriteEntries(List<ReturnableLedgerEntry> entries)
        => PutMeta(LedgerKey, JsonSerializer.Serialize(
            entries,
            ReturnablesJsonContext.Default.ListReturnableLedgerEntry));

    private string CurrencyFor(string? movementNo)
    {
        if (!string.IsNullOrWhiteSpace(movementNo))
        {
            var rows = _db.Exec(
                "SELECT currency FROM money_movements WHERE movement_no = ? COLLATE NOCASE",
                movementNo).Rows;
            if (rows.Count > 0)
            {
                return rows[0].GetString("currency");
            }
        }
        var accounts = _db.Exec("SELECT currency FROM money_accounts ORDER BY code LIMIT 1").Rows;
        return accounts.Count == 0 ? "GHS" : accounts[0].GetString("currency");
    }

    private int NextNumber()
    {
        var rows = _db.Exec("SELECT value FROM tenant_meta WHERE key = ?", SequenceKey).Rows;
        var current = rows.Count == 0 || !int.TryParse(rows[0].GetString("value"),
            NumberStyles.Integer, Inv, out var parsed)
            ? 0
            : parsed;
        var next = current + 1;
        PutMeta(SequenceKey, next.ToString(Inv));
        return next;
    }

    private void PutMeta(string key, string value)
        => _db.Exec(
            "INSERT INTO tenant_meta(key, value, updated_at) VALUES (?, ?, ?) " +
            "ON CONFLICT(key) DO UPDATE SET value = excluded.value, updated_at = excluded.updated_at",
            key, value, Now());

    private static string ResolveContainerKind(string? kind, string atomicUnit)
    {
        var value = string.IsNullOrWhiteSpace(kind) ? atomicUnit : kind.Trim();
        if (value.Length > 32)
        {
            throw new ConfigurationRefusalException(422, "Returnables · container invalid");
        }
        return value;
    }

    private static string? NormalizeReference(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }
        var trimmed = value.Trim();
        if (trimmed.Length > 120)
        {
            throw new ConfigurationRefusalException(422, "Returnables · reference too long");
        }
        return trimmed;
    }

    private static string RequireDate(string? value, string refusal)
    {
        if (string.IsNullOrWhiteSpace(value)
            || !DateOnly.TryParseExact(value.Trim(), "yyyy-MM-dd", Inv,
                DateTimeStyles.None, out var date))
        {
            throw new ConfigurationRefusalException(422, refusal);
        }
        return date.ToString("yyyy-MM-dd", Inv);
    }

    private static string RequireText(string? value, string refusal, int maxLength)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            throw new ConfigurationRefusalException(422, refusal);
        }
        var trimmed = value.Trim();
        if (trimmed.Length > maxLength)
        {
            throw new ConfigurationRefusalException(422, refusal);
        }
        return trimmed;
    }

    private static long RoundMoney(decimal value)
        => (long)decimal.Round(value, 0, MidpointRounding.AwayFromZero);

    private string Now() => _clock().ToUniversalTime().ToString("O", Inv);

    private void EnsureReady() => TenantMigrations.ApplyPending(_db, _clock);

    private sealed record MoneyAccount(string Code, string Name, string Kind, string Currency);
}
