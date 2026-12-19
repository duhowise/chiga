using System.Globalization;

namespace Chiga.Core;

/// <summary>
/// Effective-dated, tiered price list entries. A price is live while its
/// window contains the business date; an overlapping window for the same
/// product, tier and scope is refused. A new future price may close the prior
/// open-ended window and append its own row, never rewrite a past price.
/// </summary>
public sealed class PriceListStore
{
    public const int ScopeMaxLength = 100;
    public const string UsedBy = "load-out · sale · credit";

    public static readonly IReadOnlyList<string> Tiers = new[]
    {
        "retail",
        "distributor",
        "institution",
    };

    private const string SelectItems = """
        SELECT i.sku, i.customer_tier, i.scope, i.effective_from, i.effective_to,
               i.price_minor, i.currency, i.created_at, a.created_by,
               p.name AS product_name, p.line_code,
               l.atomic_unit, l.units_per_sellable, l.unit_volume_ml
        FROM configuration_price_items i
        LEFT JOIN configuration_price_actors a
            ON a.sku = i.sku AND a.customer_tier = i.customer_tier
            AND a.scope = i.scope AND a.effective_from = i.effective_from
        LEFT JOIN configuration_products p ON p.sku = i.sku
        LEFT JOIN configuration_product_lines l ON l.code = p.line_code
        """;

    private readonly ITenantSqlDatabase _db;
    private readonly Func<DateTimeOffset> _clock;

    public PriceListStore(ITenantSqlDatabase db, Func<DateTimeOffset>? clock = null)
    {
        _db = db ?? throw new ArgumentNullException(nameof(db));
        _clock = clock ?? (() => DateTimeOffset.UtcNow);
    }

    public PriceListResponse List(string? asOf = null)
    {
        EnsureReady();
        var date = string.IsNullOrWhiteSpace(asOf)
            ? Today()
            : NormalizeDate(asOf, "Price list · date invalid");
        var items = QueryItems(date, sku: null, tier: null, scope: null, effectiveOnly: false);
        return new PriceListResponse(
            items,
            items.Count,
            items.Count(item => item.Status == "current"),
            items.Count(item => item.Status == "scheduled"),
            items.Count(item => item.Status == "superseded"));
    }

    public PriceListItemResponse? GetEffective(
        string? sku,
        string? customerTier,
        string? scope,
        string? asOf = null)
    {
        EnsureReady();
        var normalizedSku = (sku ?? string.Empty).Trim();
        var tier = NormalizeTier(customerTier);
        var normalizedScope = (scope ?? string.Empty).Trim();
        if (normalizedSku.Length == 0 || normalizedScope.Length == 0
            || !Tiers.Contains(tier, StringComparer.Ordinal))
        {
            return null;
        }
        var date = string.IsNullOrWhiteSpace(asOf)
            ? Today()
            : NormalizeDate(asOf, "Price list · date invalid");
        var items = QueryItems(
            date,
            normalizedSku,
            tier,
            normalizedScope,
            effectiveOnly: true);
        return items
            .OrderByDescending(item => item.EffectiveFrom, StringComparer.Ordinal)
            .FirstOrDefault();
    }

    public PriceListItemResponse Create(PriceListCreateRequest? request, string? actor)
    {
        EnsureReady();
        if (request is null)
        {
            throw new ConfigurationRefusalException(400, "Price list · unreadable");
        }

        var sku = (request.Sku ?? string.Empty).Trim();
        if (sku.Length == 0)
        {
            throw new ConfigurationRefusalException(422, "Price list · unit required");
        }
        if (!ProductExists(sku))
        {
            throw new ConfigurationRefusalException(404, "Price list · unit not found");
        }

        var tier = NormalizeTier(request.CustomerTier);
        if (!Tiers.Contains(tier, StringComparer.Ordinal))
        {
            throw new ConfigurationRefusalException(422, "Price list · tier invalid");
        }

        var scope = (request.Scope ?? string.Empty).Trim();
        if (scope.Length == 0)
        {
            throw new ConfigurationRefusalException(422, "Price list · scope required");
        }
        if (scope.Length > ScopeMaxLength)
        {
            throw new ConfigurationRefusalException(422, "Price list · scope too long");
        }

        if (request.PriceMinor is null)
        {
            throw new ConfigurationRefusalException(422, "Price list · price required");
        }
        if (request.PriceMinor < 0)
        {
            throw new ConfigurationRefusalException(422, "Price list · price invalid");
        }

        var currency = NormalizeCurrency(request.Currency);
        var from = NormalizeDate(request.EffectiveFrom, "Price list · effective from invalid");
        string? to = null;
        if (!string.IsNullOrWhiteSpace(request.EffectiveTo))
        {
            to = NormalizeDate(request.EffectiveTo, "Price list · effective to invalid");
            if (string.CompareOrdinal(to, from) < 0)
            {
                throw new ConfigurationRefusalException(422, "Price list · window invalid");
            }
        }

        var today = Today();
        var overlaps = _db.Exec(
            "SELECT effective_from, effective_to FROM configuration_price_items " +
            "WHERE sku = ? AND customer_tier = ? AND scope = ? " +
            "AND (effective_to IS NULL OR effective_to >= ?) AND effective_from <= ? " +
            "ORDER BY effective_from",
            sku,
            tier,
            scope,
            from,
            to ?? "9999-12-31").Rows;
        if (overlaps.Count > 0)
        {
            var open = overlaps.Count == 1
                && overlaps[0].GetNullableString("effective_to") is null;
            var previousFrom = overlaps[0].GetString("effective_from");
            if (open
                && string.CompareOrdinal(from, previousFrom) > 0
                && string.CompareOrdinal(from, today) > 0)
            {
                var closed = DateOnly.ParseExact(
                        from,
                        "yyyy-MM-dd",
                        CultureInfo.InvariantCulture)
                    .AddDays(-1)
                    .ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
                _db.Exec(
                    "UPDATE configuration_price_items SET effective_to = ? " +
                    "WHERE sku = ? AND customer_tier = ? AND scope = ? AND effective_from = ?",
                    closed,
                    sku,
                    tier,
                    scope,
                    previousFrom);
            }
            else
            {
                throw new ConfigurationRefusalException(422, "Price list · overlaps");
            }
        }

        var now = Now();
        _db.Exec(
            "INSERT INTO configuration_price_items(" +
            "sku, customer_tier, scope, effective_from, effective_to, price_minor, currency, created_at) " +
            "VALUES (?, ?, ?, ?, ?, ?, ?, ?)",
            sku,
            tier,
            scope,
            from,
            to,
            request.PriceMinor.Value,
            currency,
            now);
        var createdBy = string.IsNullOrWhiteSpace(actor) ? "Owner" : actor.Trim();
        _db.Exec(
            "INSERT OR REPLACE INTO configuration_price_actors(" +
            "sku, customer_tier, scope, effective_from, created_by) VALUES (?, ?, ?, ?, ?)",
            sku,
            tier,
            scope,
            from,
            createdBy);

        var rows = QueryItems(today, sku, tier, scope, effectiveOnly: false);
        return rows.First(item => string.Equals(item.EffectiveFrom, from, StringComparison.Ordinal));
    }

    private List<PriceListItemResponse> QueryItems(
        string asOf,
        string? sku,
        string? tier,
        string? scope,
        bool effectiveOnly)
    {
        var clauses = new List<string>();
        var bindings = new List<object?>();
        if (sku is not null)
        {
            clauses.Add("i.sku = ?");
            bindings.Add(sku);
        }
        if (tier is not null)
        {
            clauses.Add("i.customer_tier = ?");
            bindings.Add(tier);
        }
        if (scope is not null)
        {
            clauses.Add("i.scope = ?");
            bindings.Add(scope);
        }
        if (effectiveOnly)
        {
            clauses.Add("i.effective_from <= ? AND (i.effective_to IS NULL OR i.effective_to >= ?)");
            bindings.Add(asOf);
            bindings.Add(asOf);
        }

        var sql = SelectItems;
        if (clauses.Count > 0)
        {
            sql += " WHERE " + string.Join(" AND ", clauses);
        }
        sql += " ORDER BY i.sku, i.customer_tier, i.scope, i.effective_from";

        var items = new List<PriceListItemResponse>();
        foreach (var row in _db.Exec(sql, bindings.ToArray()).Rows)
        {
            items.Add(ToResponse(row, asOf));
        }
        return items;
    }

    private static PriceListItemResponse ToResponse(TenantSqlRow row, string asOf)
    {
        var sku = row.GetString("sku");
        var unitLabel = UnitLabel(row, sku);
        var from = row.GetString("effective_from");
        var to = NullIfBlank(row.GetNullableString("effective_to"));
        return new PriceListItemResponse(
            sku,
            unitLabel,
            row.GetString("customer_tier"),
            row.GetString("scope"),
            row.GetInt64("price_minor"),
            row.GetString("currency"),
            from,
            to,
            NullIfBlank(row.GetNullableString("created_by")),
            row.GetString("created_at"),
            UsedBy,
            StatusFor(from, to, asOf));
    }

    private static string UnitLabel(TenantSqlRow row, string sku)
    {
        var productName = NullIfBlank(row.GetNullableString("product_name"));
        var lineCode = NullIfBlank(row.GetNullableString("line_code"));
        var atomic = NullIfBlank(row.GetNullableString("atomic_unit"));
        if (atomic is null || lineCode is null)
        {
            return productName ?? sku;
        }
        var units = row.GetInt64("units_per_sellable");
        var volume = row.GetInt64("unit_volume_ml");
        if (units <= 0 || volume <= 0)
        {
            return productName ?? sku;
        }
        var label = char.ToUpperInvariant(atomic[0]).ToString() + atomic[1..];
        return $"{label} · {units} × {volume} ml";
    }

    private static string StatusFor(string from, string? to, string asOf)
    {
        if (string.CompareOrdinal(from, asOf) > 0)
        {
            return "scheduled";
        }
        if (to is not null && string.CompareOrdinal(to, asOf) < 0)
        {
            return "superseded";
        }
        return "current";
    }

    private bool ProductExists(string sku)
        => _db.Exec(
            "SELECT COUNT(*) AS n FROM configuration_products WHERE sku = ?",
            sku).Rows[0].GetInt64("n") > 0;

    private void EnsureReady() => TenantMigrations.ApplyPending(_db, _clock);

    private string Today()
        => DateOnly.FromDateTime(_clock().UtcDateTime)
            .ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    private string Now() => _clock().ToString("O");

    private static string NormalizeTier(string? value)
        => (value ?? string.Empty).Trim().ToLowerInvariant();

    private static string NormalizeCurrency(string? value)
    {
        var currency = (value ?? string.Empty).Trim().ToUpperInvariant();
        if (currency.Length != 3 || !currency.All(ch => ch is >= 'A' and <= 'Z'))
        {
            throw new ConfigurationRefusalException(422, "Price list · currency invalid");
        }
        return currency;
    }

    private static string NormalizeDate(string? value, string refusal)
    {
        var trimmed = (value ?? string.Empty).Trim();
        if (!DateOnly.TryParseExact(
                trimmed,
                "yyyy-MM-dd",
                CultureInfo.InvariantCulture,
                DateTimeStyles.None,
                out var parsed))
        {
            throw new ConfigurationRefusalException(422, refusal);
        }
        return parsed.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
    }

    private static string? NullIfBlank(string? value)
        => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
