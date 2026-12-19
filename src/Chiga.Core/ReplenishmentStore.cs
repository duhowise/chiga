using System.Globalization;
using System.Text.Json;

namespace Chiga.Core;

/// <summary>
/// Material reorder points, days-of-cover and purchase orders. Settings and
/// purchase orders live in tenant meta; stock only moves through goods
/// received, and receiving a purchase order requires that goods received
/// document to exist with a matching material line.
/// </summary>
public sealed class ReplenishmentStore
{
    public const string SettingsKey = "replenishment.settings";
    public const string OrdersKey = "replenishment.orders";
    public const string SequenceKey = "replenishment.sequence";

    private readonly ITenantSqlDatabase _db;
    private readonly Func<DateTimeOffset> _clock;

    public ReplenishmentStore(ITenantSqlDatabase db, Func<DateTimeOffset>? clock = null)
    {
        _db = db ?? throw new ArgumentNullException(nameof(db));
        _clock = clock ?? (() => DateTimeOffset.UtcNow);
    }

    public List<ReplenishmentSettingResponse> ListSettings()
    {
        EnsureReady();
        return ReadSettings();
    }

    public ReplenishmentSettingResponse SetSetting(
        ReplenishmentSettingRequest? request, string? actor)
    {
        EnsureReady();
        if (request is null)
        {
            throw new ConfigurationRefusalException(400, "Replenishment · unreadable");
        }
        var material = RequireText(request.Material, "Replenishment · material required", 64)
            .ToLowerInvariant();
        if (request.ReorderPointQuantity is null || request.ReorderPointQuantity.Value < 0)
        {
            throw new ConfigurationRefusalException(422, "Replenishment · reorder point invalid");
        }
        var coverDays = request.CoverDays ?? 0;
        if (coverDays < 0)
        {
            throw new ConfigurationRefusalException(422, "Replenishment · cover days invalid");
        }
        var unit = string.IsNullOrWhiteSpace(request.Unit) ? "kg" : request.Unit.Trim();
        if (unit.Length > 32)
        {
            throw new ConfigurationRefusalException(422, "Replenishment · unit too long");
        }
        var actorName = RequireText(actor, "Replenishment · actor required", 160);
        var settings = ReadSettings();
        var updated = new ReplenishmentSettingResponse(
            material, request.ReorderPointQuantity.Value, coverDays, unit);
        var index = settings.FindIndex(item =>
            string.Equals(item.Material, material, StringComparison.OrdinalIgnoreCase));
        if (index >= 0)
        {
            settings[index] = updated;
        }
        else
        {
            settings.Add(updated);
        }
        WriteSettings(settings);
        new AuditTrailStore(_db, _clock).Append(
            actorName,
            $"Replenishment setting {material}",
            "Updated",
            $"Reorder {request.ReorderPointQuantity.Value} · cover {coverDays} days",
            material,
            "replenishment");
        return updated;
    }

    public PurchaseOrderListResponse ListOrders()
    {
        EnsureReady();
        var items = ReadOrders();
        return new PurchaseOrderListResponse(items, items.Count);
    }

    public PurchaseOrderResponse? GetOrder(string? poNo)
    {
        EnsureReady();
        var normalized = (poNo ?? string.Empty).Trim();
        if (normalized.Length == 0)
        {
            return null;
        }
        return ReadOrders().FirstOrDefault(item =>
            string.Equals(item.PoNo, normalized, StringComparison.OrdinalIgnoreCase));
    }

    public PurchaseOrderResponse CreateOrder(
        PurchaseOrderCreateRequest? request, string? actor)
    {
        EnsureReady();
        if (request is null)
        {
            throw new ConfigurationRefusalException(400, "Replenishment · unreadable");
        }
        var actorName = RequireText(actor, "Replenishment · actor required", 160);
        var poNo = string.IsNullOrWhiteSpace(request.PoNo)
            ? $"PO-{NextNumber():D4}"
            : request.PoNo.Trim().ToUpperInvariant();
        if (poNo.Length > 64)
        {
            throw new ConfigurationRefusalException(422, "Replenishment · PO number too long");
        }
        var orders = ReadOrders();
        if (orders.Any(item => string.Equals(item.PoNo, poNo, StringComparison.OrdinalIgnoreCase)))
        {
            throw new ConfigurationRefusalException(409, "Replenishment · order exists");
        }
        var supplierCode = RequireText(
            request.SupplierCode, "Replenishment · supplier required", 32).ToUpperInvariant();
        var supplierName = ResolveSupplier(supplierCode, request.SupplierName, actorName);
        var material = RequireText(request.Material, "Replenishment · material required", 64)
            .ToLowerInvariant();
        if (request.Quantity is null || request.Quantity.Value <= 0)
        {
            throw new ConfigurationRefusalException(422, "Replenishment · quantity required");
        }
        var unit = string.IsNullOrWhiteSpace(request.Unit) ? "kg" : request.Unit.Trim();
        if (request.UnitCostMinor is null || request.UnitCostMinor.Value < 0)
        {
            throw new ConfigurationRefusalException(422, "Replenishment · unit cost invalid");
        }
        var currency = string.IsNullOrWhiteSpace(request.Currency)
            ? "GHS"
            : request.Currency.Trim().ToUpperInvariant();
        var orderDate = RequireDate(request.OrderDate, "Replenishment · order date required");
        var expectedDate = string.IsNullOrWhiteSpace(request.ExpectedDate)
            ? null
            : RequireDate(request.ExpectedDate, "Replenishment · expected date invalid");
        if (expectedDate is not null && string.CompareOrdinal(expectedDate, orderDate) < 0)
        {
            throw new ConfigurationRefusalException(422, "Replenishment · expected before order");
        }
        var created = new PurchaseOrderResponse(
            poNo,
            supplierCode,
            supplierName,
            material,
            request.Quantity.Value,
            unit,
            request.UnitCostMinor.Value,
            currency,
            "draft",
            "Draft",
            orderDate,
            expectedDate,
            null,
            string.IsNullOrWhiteSpace(request.Note) ? null : request.Note.Trim(),
            actorName,
            Now(),
            null,
            null,
            null,
            null);
        orders.Add(created);
        WriteOrders(orders);
        new AuditTrailStore(_db, _clock).Append(
            actorName, $"Purchase order {poNo}", "Created", $"{material} {request.Quantity.Value} {unit}",
            poNo, "purchase_order");
        return created;
    }

    public PurchaseOrderResponse SendOrder(string? poNo, string? actor)
    {
        EnsureReady();
        var actorName = RequireText(actor, "Replenishment · actor required", 160);
        var orders = ReadOrders();
        var index = FindOrder(orders, poNo);
        var order = orders[index];
        if (order.Status != "draft")
        {
            throw new ConfigurationRefusalException(409, "Replenishment · order state invalid");
        }
        var sent = order with { Status = "sent", StatusLabel = "Sent", SentAt = Now(), SentBy = actorName };
        orders[index] = sent;
        WriteOrders(orders);
        new AuditTrailStore(_db, _clock).Append(
            actorName, $"Purchase order {order.PoNo}", "Sent", $"{order.Material} · {order.SupplierCode}",
            order.PoNo, "purchase_order");
        return sent;
    }

    public PurchaseOrderResponse ReceiveOrder(
        string? poNo, PurchaseOrderReceiveRequest? request, string? actor)
    {
        EnsureReady();
        if (request is null)
        {
            throw new ConfigurationRefusalException(400, "Replenishment · unreadable");
        }
        var actorName = RequireText(actor, "Replenishment · actor required", 160);
        var orders = ReadOrders();
        var index = FindOrder(orders, poNo);
        var order = orders[index];
        if (order.Status != "sent")
        {
            throw new ConfigurationRefusalException(409, "Replenishment · order state invalid");
        }
        var goodsReceivedDocNo = RequireText(
            request.GoodsReceivedDocNo,
            "Replenishment · goods received required",
            64);
        var received = _db.Exec(
            "SELECT doc_no FROM stock_goods_received WHERE doc_no = ? COLLATE NOCASE",
            goodsReceivedDocNo).Rows;
        if (received.Count == 0)
        {
            throw new ConfigurationRefusalException(422, "Replenishment · goods received not found");
        }
        var materialMatches = false;
        foreach (var line in _db.Exec(
                     "SELECT material_code FROM stock_goods_received_lines WHERE doc_no = ? COLLATE NOCASE",
                     goodsReceivedDocNo).Rows)
        {
            if (string.Equals(line.GetString("material_code"), order.Material,
                    StringComparison.OrdinalIgnoreCase))
            {
                materialMatches = true;
                break;
            }
        }
        if (!materialMatches)
        {
            throw new ConfigurationRefusalException(422, "Replenishment · material mismatch");
        }
        var closed = order with
        {
            Status = "received",
            StatusLabel = "Received",
            GoodsReceivedDocNo = received[0].GetString("doc_no"),
            ReceivedAt = Now(),
            ReceivedBy = actorName,
        };
        orders[index] = closed;
        WriteOrders(orders);
        new AuditTrailStore(_db, _clock).Append(
            actorName, $"Purchase order {order.PoNo}", "Received", closed.GoodsReceivedDocNo!,
            order.PoNo, "purchase_order");
        return closed;
    }

    public ReplenishmentDashboardResponse GetDashboard(string? asOf = null)
    {
        EnsureReady();
        var date = string.IsNullOrWhiteSpace(asOf)
            ? _clock().ToUniversalTime().ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)
            : RequireDate(asOf, "Replenishment · date invalid");
        var settings = ReadSettings();
        var orders = ReadOrders();
        var position = new StockStore(_db, _clock).GetPosition(date);
        var rawRows = position.Rows
            .Where(row => !string.Equals(row.Unit, "bags", StringComparison.OrdinalIgnoreCase)
                && !string.Equals(row.Item, "Finished goods", StringComparison.OrdinalIgnoreCase))
            .ToList();
        var start = DateOnly.ParseExact(date, "yyyy-MM-dd", CultureInfo.InvariantCulture)
            .AddDays(-29).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        var items = new List<ReplenishmentMaterialResponse>();
        foreach (var setting in settings.OrderBy(item => item.Material, StringComparer.OrdinalIgnoreCase))
        {
            var matchingRows = rawRows
                .Where(row => row.Item.Contains(setting.Material, StringComparison.OrdinalIgnoreCase))
                .ToList();
            var quantity = matchingRows.Sum(row => row.Quantity);
            var openOrders = orders
                .Where(order => order.Status is "draft" or "sent"
                    && string.Equals(order.Material, setting.Material, StringComparison.OrdinalIgnoreCase))
                .Sum(order => order.Quantity);
            decimal used = 0m;
            foreach (var row in _db.Exec(
                         "SELECT delta_quantity FROM stock_movements " +
                         "WHERE item_kind = 'material' " +
                         "AND lower(material) LIKE '%' || lower(?) || '%' " +
                         "AND location IN ('depot', 'quarantine') AND business_date >= ? " +
                         "AND business_date <= ?",
                         setting.Material, start, date).Rows)
            {
                if (decimal.TryParse(row.GetString("delta_quantity"), NumberStyles.Float,
                        CultureInfo.InvariantCulture, out var delta) && delta < 0)
                {
                    used += -delta;
                }
            }
            var average = used / 30m;
            decimal? daysCover = average > 0 ? quantity / average : null;
            var low = quantity < setting.ReorderPointQuantity
                || (setting.CoverDays > 0 && daysCover is not null && daysCover < setting.CoverDays);
            var unit = matchingRows.Count > 0 ? matchingRows[0].Unit : setting.Unit;
            items.Add(new ReplenishmentMaterialResponse(
                setting.Material,
                unit,
                quantity,
                setting.ReorderPointQuantity,
                setting.CoverDays,
                average,
                daysCover,
                openOrders,
                low ? "low" : "covered",
                low ? "Low" : "Covered"));
        }
        return new ReplenishmentDashboardResponse(
            date,
            items.Count,
            items.Count(item => item.State == "low"),
            items);
    }

    private string ResolveSupplier(string code, string? name, string actor)
    {
        var rows = _db.Exec(
            "SELECT name FROM payables_suppliers WHERE code = ? COLLATE NOCASE", code).Rows;
        if (rows.Count > 0)
        {
            return rows[0].GetString("name");
        }
        if (string.IsNullOrWhiteSpace(name))
        {
            throw new ConfigurationRefusalException(422, "Replenishment · supplier not found");
        }
        var now = Now();
        var supplierName = name.Trim();
        if (supplierName.Length > 160)
        {
            throw new ConfigurationRefusalException(422, "Replenishment · supplier too long");
        }
        _db.Exec(
            "INSERT INTO payables_suppliers(code, name, type, active, created_by, created_at) " +
            "VALUES (?, ?, 'supplier', 1, ?, ?)",
            code, supplierName, actor, now);
        return supplierName;
    }

    private static int FindOrder(List<PurchaseOrderResponse> orders, string? poNo)
    {
        var normalized = (poNo ?? string.Empty).Trim();
        if (normalized.Length == 0)
        {
            throw new ConfigurationRefusalException(404, "Replenishment · order not found");
        }
        var index = orders.FindIndex(item =>
            string.Equals(item.PoNo, normalized, StringComparison.OrdinalIgnoreCase));
        if (index < 0)
        {
            throw new ConfigurationRefusalException(404, "Replenishment · order not found");
        }
        return index;
    }

    private List<ReplenishmentSettingResponse> ReadSettings() => ReadList(
        SettingsKey, ReplenishmentJsonContext.Default.ListReplenishmentSettingResponse)
        ?? new List<ReplenishmentSettingResponse>();

    private List<PurchaseOrderResponse> ReadOrders() => ReadList(
        OrdersKey, ReplenishmentJsonContext.Default.ListPurchaseOrderResponse)
        ?? new List<PurchaseOrderResponse>();

    private List<T>? ReadList<T>(
        string key, System.Text.Json.Serialization.Metadata.JsonTypeInfo<List<T>> typeInfo)
    {
        var rows = _db.Exec("SELECT value FROM tenant_meta WHERE key = ?", key).Rows;
        if (rows.Count == 0)
        {
            return null;
        }
        var raw = rows[0].GetNullableString("value");
        if (string.IsNullOrWhiteSpace(raw))
        {
            return null;
        }
        try
        {
            return JsonSerializer.Deserialize(raw, typeInfo);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private void WriteSettings(List<ReplenishmentSettingResponse> items)
        => PutMeta(SettingsKey, JsonSerializer.Serialize(
            items, ReplenishmentJsonContext.Default.ListReplenishmentSettingResponse));

    private void WriteOrders(List<PurchaseOrderResponse> items)
        => PutMeta(OrdersKey, JsonSerializer.Serialize(
            items, ReplenishmentJsonContext.Default.ListPurchaseOrderResponse));

    private int NextNumber()
    {
        var rows = _db.Exec("SELECT value FROM tenant_meta WHERE key = ?", SequenceKey).Rows;
        var current = rows.Count == 0 || !int.TryParse(rows[0].GetString("value"),
            NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed)
            ? 0
            : parsed;
        var next = current + 1;
        PutMeta(SequenceKey, next.ToString(CultureInfo.InvariantCulture));
        return next;
    }

    private void PutMeta(string key, string value)
        => _db.Exec(
            "INSERT INTO tenant_meta(key, value, updated_at) VALUES (?, ?, ?) " +
            "ON CONFLICT(key) DO UPDATE SET value = excluded.value, updated_at = excluded.updated_at",
            key, value, Now());

    private static string RequireDate(string? value, string refusal)
    {
        if (string.IsNullOrWhiteSpace(value)
            || !DateOnly.TryParseExact(value.Trim(), "yyyy-MM-dd", CultureInfo.InvariantCulture,
                DateTimeStyles.None, out var date))
        {
            throw new ConfigurationRefusalException(422, refusal);
        }
        return date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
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

    private string Now() => _clock().ToUniversalTime().ToString("O", CultureInfo.InvariantCulture);

    private void EnsureReady() => TenantMigrations.ApplyPending(_db, _clock);
}
