using System.Globalization;
using System.Text.Json;

namespace Chiga.Core;

/// <summary>
/// Distributor consignment stock: goods leave the depot but remain factory
/// owned, are tracked by header and batch, and only become a credit sale
/// (invoice and receivable) when a quantity is settled. Unsold containers
/// return to depot custody. Consignment never appears in receivable debt.
/// </summary>
public sealed class ConsignmentStore
{
    public const string HeadersKey = "consignment.headers";
    public const string SequenceKey = "consignment.sequence";

    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    private readonly ITenantSqlDatabase _db;
    private readonly Func<DateTimeOffset> _clock;

    public ConsignmentStore(ITenantSqlDatabase db, Func<DateTimeOffset>? clock = null)
    {
        _db = db ?? throw new ArgumentNullException(nameof(db));
        _clock = clock ?? (() => DateTimeOffset.UtcNow);
    }

    public ConsignmentListResponse List(string? customerCode = null)
    {
        EnsureReady();
        var headers = ReadHeaders();
        if (!string.IsNullOrWhiteSpace(customerCode))
        {
            var code = customerCode.Trim();
            headers = headers.Where(item =>
                string.Equals(item.CustomerCode, code, StringComparison.OrdinalIgnoreCase)).ToList();
        }
        var items = headers.Select(ToResponse).ToList();
        return new ConsignmentListResponse(
            items,
            items.Count,
            items.Sum(item => item.QuantityOutstanding),
            items.Sum(item => item.ValueOutstandingMinor));
    }

    public ConsignmentHeaderResponse? Get(string? consignmentNo)
    {
        EnsureReady();
        var normalized = (consignmentNo ?? string.Empty).Trim();
        var header = ReadHeaders().FirstOrDefault(item =>
            string.Equals(item.ConsignmentNo, normalized, StringComparison.OrdinalIgnoreCase));
        return header is null ? null : ToResponse(header);
    }

    public ConsignmentHeaderResponse Send(
        ConsignmentSendRequest? request, string? actor)
    {
        EnsureReady();
        if (request is null)
        {
            throw new ConfigurationRefusalException(400, "Consignment · unreadable");
        }
        var actorName = RequireText(actor, "Consignment · actor required", 160);
        var businessDate = RequireDate(request.BusinessDate, "Consignment · date invalid");
        OpeningBalanceStore.EnsurePostingOpen(_db, businessDate);
        var customerCode = RequireText(request.CustomerCode, "Consignment · customer required", 64);
        var customerName = RequireText(request.CustomerName, "Consignment · customer name required", 160);
        var sku = RequireText(request.ProductSku, "Consignment · product required", 64);
        var batchCode = RequireText(request.BatchCode, "Consignment · batch required", 64);
        var quantity = request.Quantity ?? 0;
        if (quantity <= 0)
        {
            throw new ConfigurationRefusalException(422, "Consignment · quantity required");
        }
        var price = request.UnitPriceMinor ?? 0;
        if (price <= 0)
        {
            throw new ConfigurationRefusalException(422, "Consignment · price required");
        }
        var dueDays = request.SettlementDueDays ?? 0;
        if (dueDays < 0 || dueDays > 365)
        {
            throw new ConfigurationRefusalException(422, "Consignment · due days invalid");
        }
        var evidence = RequireText(request.Evidence, "Consignment · evidence required", 500);
        var product = new ProductLineStore(_db, _clock).UnitForSku(sku)
            ?? throw new ConfigurationRefusalException(422, "Consignment · product not found");
        var batchRows = _db.Exec(
            "SELECT batch_code, product_sku, product_name, good_bags, " +
            "cost_per_good_bag_minor, currency, expiry_date " +
            "FROM production_batches WHERE batch_code = ? COLLATE NOCASE",
            batchCode).Rows;
        if (batchRows.Count == 0)
        {
            throw new ConfigurationRefusalException(422, "Consignment · batch not found");
        }
        var batch = batchRows[0];
        if (!string.Equals(batch.GetString("product_sku"), product.Sku,
                StringComparison.OrdinalIgnoreCase))
        {
            throw new ConfigurationRefusalException(422, "Consignment · batch product mismatch");
        }
        var position = new StockStore(_db, _clock).GetPosition(businessDate);
        var onHand = position.Rows
            .Where(row => string.Equals(row.Item, "Finished goods", StringComparison.OrdinalIgnoreCase)
                && string.Equals(row.BatchLot, batchCode, StringComparison.OrdinalIgnoreCase))
            .Sum(row => row.Quantity);
        if (onHand < quantity)
        {
            throw new ConfigurationRefusalException(422, "Consignment · insufficient stock");
        }
        var number = NextNumber();
        var consignmentNo = $"CON-{number:D4}";
        var now = Now();
        InsertAllocation(
            batch.GetString("batch_code"),
            "consignment",
            quantity,
            consignmentNo,
            customerCode,
            customerName,
            "Consignment send",
            businessDate,
            actorName,
            now);
        var header = new ConsignmentHeaderRecord
        {
            ConsignmentNo = consignmentNo,
            BusinessDate = businessDate,
            CustomerCode = customerCode,
            CustomerName = customerName,
            ProductSku = product.Sku,
            ProductName = product.ProductName,
            BatchCode = batch.GetString("batch_code"),
            QuantitySent = quantity,
            UnitPriceMinor = price,
            Currency = batch.GetString("currency"),
            DueDate = AddDays(businessDate, dueDays),
            Evidence = evidence,
            CreatedBy = actorName,
            CreatedAt = now,
            Movements = new List<ConsignmentMovementRecord>
            {
                new()
                {
                    Kind = "send",
                    BusinessDate = businessDate,
                    Quantity = quantity,
                    Evidence = evidence,
                    CreatedBy = actorName,
                    CreatedAt = now,
                },
            },
        };
        var headers = ReadHeaders();
        headers.Add(header);
        WriteHeaders(headers);
        return ToResponse(header);
    }

    public ConsignmentSettlementResponse Settle(
        string? consignmentNo, ConsignmentSettleRequest? request, string? actor)
    {
        EnsureReady();
        if (request is null)
        {
            throw new ConfigurationRefusalException(400, "Consignment · unreadable");
        }
        var actorName = RequireText(actor, "Consignment · actor required", 160);
        var businessDate = RequireDate(request.BusinessDate, "Consignment · date invalid");
        OpeningBalanceStore.EnsurePostingOpen(_db, businessDate);
        var quantity = request.Quantity ?? 0;
        if (quantity <= 0)
        {
            throw new ConfigurationRefusalException(422, "Consignment · quantity required");
        }
        var evidence = RequireText(request.Evidence, "Consignment · evidence required", 500);
        var headers = ReadHeaders();
        var header = FindHeader(headers, consignmentNo);
        var outstanding = Outstanding(header);
        if (quantity > outstanding)
        {
            throw new ConfigurationRefusalException(422, "Consignment · quantity exceeds custody");
        }
        var price = request.UnitPriceMinor ?? header.UnitPriceMinor;
        if (price <= 0)
        {
            throw new ConfigurationRefusalException(422, "Consignment · price required");
        }
        var batchRows = _db.Exec(
            "SELECT batch_code, cost_per_good_bag_minor, product_name " +
            "FROM production_batches WHERE batch_code = ? COLLATE NOCASE",
            header.BatchCode).Rows;
        var batch = batchRows.Count == 0 ? null : batchRows[0];
        var unitCost = batch?.GetInt64("cost_per_good_bag_minor") ?? 0;
        var sequence = header.QuantitySold > 0
            ? headers.SelectMany(item => item.Movements)
                .Count(movement => movement.Kind == "settle") + 1
            : 1;
        var docNo = $"{header.ConsignmentNo}-S{sequence}";
        var stopSeq = sequence;
        var total = price * quantity;
        var now = Now();
        var dueDate = header.DueDate ?? businessDate;
        _db.Exec(
            "INSERT INTO sale_documents(" +
            "doc_no, doc_type, status, business_date, due_date, customer_code, customer_name, " +
            "trip_no, stop_seq, rider_name, vehicle_plate, currency, product_sku, product_name, " +
            "subtotal_minor, discount_minor, tax_minor, tax_code, total_minor, cash_minor, " +
            "momo_minor, credit_minor, variance_minor, posted_at, posted_by, created_at) " +
            "VALUES (?, 'invoice', 'posted', ?, ?, ?, ?, ?, ?, 'Consignment', '', ?, ?, ?, ?, " +
            "0, 0, '', ?, 0, 0, ?, 0, ?, ?, ?)",
            docNo,
            businessDate,
            dueDate,
            header.CustomerCode,
            header.CustomerName,
            header.ConsignmentNo,
            stopSeq,
            header.Currency,
            header.ProductSku,
            header.ProductName,
            total,
            total,
            total,
            now,
            actorName,
            now);
        _db.Exec(
            "INSERT INTO sale_document_lines(" +
            "doc_no, seq, product_sku, product_name, quantity, unit_price_minor, " +
            "discount_minor, tax_minor, line_total_minor) " +
            "VALUES (?, 1, ?, ?, ?, ?, 0, 0, ?)",
            docNo,
            header.ProductSku,
            header.ProductName,
            quantity,
            price,
            total);
        _db.Exec(
            "INSERT INTO sale_document_batches(" +
            "doc_no, line_seq, seq, batch_code, quantity, unit_cost_minor) " +
            "VALUES (?, 1, 1, ?, ?, ?)",
            docNo,
            header.BatchCode,
            quantity,
            unitCost);
        InsertAllocation(
            header.BatchCode,
            "consignment_settle",
            -quantity,
            header.ConsignmentNo,
            header.CustomerCode,
            header.CustomerName,
            "Consignment settled",
            businessDate,
            actorName,
            now);
        header.QuantitySold += quantity;
        header.Movements.Add(new ConsignmentMovementRecord
        {
            Kind = "settle",
            BusinessDate = businessDate,
            Quantity = quantity,
            DocNo = docNo,
            Evidence = evidence,
            CreatedBy = actorName,
            CreatedAt = now,
        });
        WriteHeaders(headers);
        return new ConsignmentSettlementResponse(
            ToResponse(header), docNo, quantity, total);
    }

    public ConsignmentHeaderResponse Return(
        string? consignmentNo, ConsignmentReturnRequest? request, string? actor)
    {
        EnsureReady();
        if (request is null)
        {
            throw new ConfigurationRefusalException(400, "Consignment · unreadable");
        }
        var actorName = RequireText(actor, "Consignment · actor required", 160);
        var businessDate = RequireDate(request.BusinessDate, "Consignment · date invalid");
        OpeningBalanceStore.EnsurePostingOpen(_db, businessDate);
        var quantity = request.Quantity ?? 0;
        if (quantity <= 0)
        {
            throw new ConfigurationRefusalException(422, "Consignment · quantity required");
        }
        var evidence = RequireText(request.Evidence, "Consignment · evidence required", 500);
        var headers = ReadHeaders();
        var header = FindHeader(headers, consignmentNo);
        var outstanding = Outstanding(header);
        if (quantity > outstanding)
        {
            throw new ConfigurationRefusalException(422, "Consignment · quantity exceeds custody");
        }
        var now = Now();
        InsertAllocation(
            header.BatchCode,
            "consignment_return",
            -quantity,
            header.ConsignmentNo,
            header.CustomerCode,
            header.CustomerName,
            "Consignment return",
            businessDate,
            actorName,
            now);
        header.QuantityReturned += quantity;
        header.Movements.Add(new ConsignmentMovementRecord
        {
            Kind = "return",
            BusinessDate = businessDate,
            Quantity = quantity,
            Evidence = evidence,
            CreatedBy = actorName,
            CreatedAt = now,
        });
        WriteHeaders(headers);
        return ToResponse(header);
    }

    public ConsignmentAgingResponse GetAging(string? asOf, string? customerCode = null)
    {
        EnsureReady();
        var date = NormalizeDateOrToday(asOf);
        var headers = ReadHeaders();
        if (!string.IsNullOrWhiteSpace(customerCode))
        {
            var code = customerCode.Trim();
            headers = headers.Where(item =>
                string.Equals(item.CustomerCode, code, StringComparison.OrdinalIgnoreCase)).ToList();
        }
        var rows = new List<ConsignmentAgingRowResponse>();
        foreach (var header in headers)
        {
            var outstanding = Outstanding(header);
            if (outstanding <= 0)
            {
                continue;
            }
            var due = header.DueDate ?? header.BusinessDate;
            var overdue = DaysBetween(due, date);
            var bucket = overdue <= 0 ? "current"
                : overdue <= 30 ? "1-30"
                : overdue <= 60 ? "31-60"
                : overdue <= 90 ? "61-90"
                : "over90";
            rows.Add(new ConsignmentAgingRowResponse(
                header.ConsignmentNo,
                header.CustomerCode,
                header.CustomerName,
                header.BusinessDate,
                due,
                Math.Max(overdue, 0),
                outstanding,
                outstanding * header.UnitPriceMinor,
                bucket));
        }
        return new ConsignmentAgingResponse(
            date,
            rows,
            rows.Sum(row => row.QuantityOutstanding),
            rows.Sum(row => row.ValueOutstandingMinor));
    }

    private static ConsignmentHeaderRecord FindHeader(
        List<ConsignmentHeaderRecord> headers, string? consignmentNo)
    {
        var normalized = (consignmentNo ?? string.Empty).Trim();
        return headers.FirstOrDefault(item =>
            string.Equals(item.ConsignmentNo, normalized, StringComparison.OrdinalIgnoreCase))
            ?? throw new ConfigurationRefusalException(404, "Consignment · not found");
    }

    private static int Outstanding(ConsignmentHeaderRecord header)
        => header.QuantitySent - header.QuantitySold - header.QuantityReturned;

    private ConsignmentHeaderResponse ToResponse(ConsignmentHeaderRecord header)
    {
        var outstanding = Outstanding(header);
        return new ConsignmentHeaderResponse(
            header.ConsignmentNo,
            header.BusinessDate,
            header.CustomerCode,
            header.CustomerName,
            header.ProductSku,
            header.ProductName,
            header.BatchCode,
            header.QuantitySent,
            header.QuantitySold,
            header.QuantityReturned,
            outstanding,
            header.UnitPriceMinor,
            outstanding * header.UnitPriceMinor,
            header.Currency,
            header.DueDate,
            outstanding == 0 ? "settled" : header.QuantitySold > 0 || header.QuantityReturned > 0
                ? "part-settled" : "open",
            header.Evidence,
            header.CreatedBy,
            header.CreatedAt,
            header.Movements.Select(movement => new ConsignmentMovementResponse(
                header.ConsignmentNo,
                movement.Kind,
                movement.BusinessDate,
                movement.Quantity,
                movement.DocNo,
                movement.Evidence,
                movement.CreatedBy,
                movement.CreatedAt)).ToList());
    }

    private void InsertAllocation(
        string batchCode,
        string kind,
        int bags,
        string consignmentNo,
        string customerCode,
        string customerName,
        string documents,
        string businessDate,
        string actor,
        string now)
        => _db.Exec(
            "INSERT INTO production_batch_allocations(" +
            "batch_code, kind, bags, trip_no, stop_seq, customer_code, " +
            "customer_name, vehicle_plate, rider_name, documents, value_minor, " +
            "occurred_on, created_by, created_at) " +
            "VALUES (?, ?, ?, ?, NULL, ?, ?, '', '', ?, NULL, ?, ?, ?)",
            batchCode,
            kind,
            bags,
            consignmentNo,
            customerCode,
            customerName,
            documents,
            businessDate,
            actor,
            now);

    private List<ConsignmentHeaderRecord> ReadHeaders()
    {
        var rows = _db.Exec("SELECT value FROM tenant_meta WHERE key = ?", HeadersKey).Rows;
        if (rows.Count == 0)
        {
            return new List<ConsignmentHeaderRecord>();
        }
        var raw = rows[0].GetNullableString("value");
        if (string.IsNullOrWhiteSpace(raw))
        {
            return new List<ConsignmentHeaderRecord>();
        }
        try
        {
            return JsonSerializer.Deserialize(
                raw, ConsignmentJsonContext.Default.ListConsignmentHeaderRecord)
                ?? new List<ConsignmentHeaderRecord>();
        }
        catch (JsonException)
        {
            return new List<ConsignmentHeaderRecord>();
        }
    }

    private void WriteHeaders(List<ConsignmentHeaderRecord> headers)
        => PutMeta(HeadersKey, JsonSerializer.Serialize(
            headers, ConsignmentJsonContext.Default.ListConsignmentHeaderRecord));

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

    private static string AddDays(string date, int days)
        => DateOnly.ParseExact(date, "yyyy-MM-dd", Inv)
            .AddDays(days)
            .ToString("yyyy-MM-dd", Inv);

    private static int DaysBetween(string from, string to)
    {
        var start = DateOnly.ParseExact(from, "yyyy-MM-dd", Inv);
        var end = DateOnly.ParseExact(to, "yyyy-MM-dd", Inv);
        return end.DayNumber - start.DayNumber;
    }

    private static string NormalizeDateOrToday(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return DateOnly.FromDateTime(DateTime.UtcNow).ToString("yyyy-MM-dd", Inv);
        }
        return RequireDate(value, "Consignment · date invalid");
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

    private string Now() => _clock().ToUniversalTime().ToString("O", Inv);

    private void EnsureReady() => TenantMigrations.ApplyPending(_db, _clock);
}
