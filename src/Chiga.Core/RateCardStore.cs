using System.Globalization;

namespace Chiga.Core;

/// <summary>
/// Effective-dated cost rate cards: film per kg, ECG per kWh, diesel per litre,
/// packer days and the other rates a typed run cost line is priced from. A card
/// is shop data and never compiled into the service.
/// </summary>
public sealed class RateCardStore
{
    public const int CodeMaxLength = 64;
    public const int UnitMaxLength = 32;

    private readonly ITenantSqlDatabase _db;
    private readonly Func<DateTimeOffset> _clock;

    public RateCardStore(ITenantSqlDatabase db, Func<DateTimeOffset>? clock = null)
    {
        _db = db ?? throw new ArgumentNullException(nameof(db));
        _clock = clock ?? (() => DateTimeOffset.UtcNow);
    }

    public RateCardListResponse List(string? asOf = null)
    {
        EnsureReady();
        var items = new List<RateCardResponse>();
        if (string.IsNullOrWhiteSpace(asOf))
        {
            foreach (var row in _db.Exec(
                         "SELECT code, unit, rate_minor, currency, effective_from, " +
                         "effective_to, created_by, created_at FROM configuration_rate_cards " +
                         "ORDER BY code, effective_from").Rows)
            {
                items.Add(ToResponse(row));
            }
        }
        else
        {
            var date = NormalizeDate(asOf, "Rate card · date invalid");
            foreach (var row in _db.Exec(
                         "SELECT code, unit, rate_minor, currency, effective_from, " +
                         "effective_to, created_by, created_at FROM configuration_rate_cards " +
                         "WHERE effective_from <= ? AND (effective_to IS NULL OR effective_to >= ?) " +
                         "ORDER BY code, effective_from DESC",
                         date,
                         date).Rows)
            {
                var code = row.GetString("code");
                if (items.Any(item => string.Equals(item.Code, code, StringComparison.OrdinalIgnoreCase)))
                {
                    continue;
                }
                items.Add(ToResponse(row));
            }
        }
        return new RateCardListResponse(items, items.Count);
    }

    public RateCardResponse? GetEffective(string? code, string asOf)
    {
        EnsureReady();
        var normalized = (code ?? string.Empty).Trim().ToUpperInvariant();
        if (normalized.Length == 0)
        {
            return null;
        }
        var date = NormalizeDate(asOf, "Rate card · date invalid");
        var rows = _db.Exec(
            "SELECT code, unit, rate_minor, currency, effective_from, effective_to, " +
            "created_by, created_at FROM configuration_rate_cards " +
            "WHERE code = ? COLLATE NOCASE AND effective_from <= ? " +
            "AND (effective_to IS NULL OR effective_to >= ?) " +
            "ORDER BY effective_from DESC LIMIT 1",
            normalized,
            date,
            date).Rows;
        return rows.Count == 0 ? null : ToResponse(rows[0]);
    }

    public RateCardResponse Create(RateCardCreateRequest? request, string? actor)
    {
        EnsureReady();
        if (request is null)
        {
            throw new ConfigurationRefusalException(400, "Rate card · unreadable");
        }

        var code = ValidateText(request.Code, "Rate card · code required", CodeMaxLength,
            "Rate card · code too long").ToUpperInvariant();
        var unit = ValidateText(request.Unit, "Rate card · unit required", UnitMaxLength,
            "Rate card · unit too long");
        if (request.RateMinor is null)
        {
            throw new ConfigurationRefusalException(422, "Rate card · rate required");
        }
        if (request.RateMinor < 0)
        {
            throw new ConfigurationRefusalException(422, "Rate card · rate invalid");
        }
        var currency = (request.Currency ?? string.Empty).Trim().ToUpperInvariant();
        if (currency.Length != 3 || !currency.All(ch => ch is >= 'A' and <= 'Z'))
        {
            throw new ConfigurationRefusalException(422, "Rate card · currency invalid");
        }
        var effectiveFrom = NormalizeDate(request.EffectiveFrom, "Rate card · effective from invalid");
        string? effectiveTo = null;
        if (!string.IsNullOrWhiteSpace(request.EffectiveTo))
        {
            effectiveTo = NormalizeDate(request.EffectiveTo, "Rate card · effective to invalid");
            if (string.CompareOrdinal(effectiveTo, effectiveFrom) < 0)
            {
                throw new ConfigurationRefusalException(422, "Rate card · window invalid");
            }
        }

        var upperBound = effectiveTo ?? "9999-12-31";
        var overlap = _db.Exec(
            "SELECT code FROM configuration_rate_cards WHERE code = ? COLLATE NOCASE " +
            "AND effective_from <= ? AND (effective_to IS NULL OR effective_to >= ?) LIMIT 1",
            code,
            upperBound,
            effectiveFrom).Rows;
        if (overlap.Count > 0)
        {
            throw new ConfigurationRefusalException(422, "Rate card · overlaps");
        }

        var createdBy = string.IsNullOrWhiteSpace(actor) ? "Owner" : actor.Trim();
        var now = Now();
        _db.Exec(
            "INSERT INTO configuration_rate_cards(" +
            "code, effective_from, effective_to, unit, rate_minor, currency, created_by, created_at) " +
            "VALUES (?, ?, ?, ?, ?, ?, ?, ?)",
            code,
            effectiveFrom,
            effectiveTo,
            unit,
            request.RateMinor.Value,
            currency,
            createdBy,
            now);
        return new RateCardResponse(
            code,
            unit,
            request.RateMinor.Value,
            currency,
            effectiveFrom,
            effectiveTo,
            createdBy,
            now);
    }

    private static RateCardResponse ToResponse(TenantSqlRow row)
        => new(
            row.GetString("code"),
            row.GetString("unit"),
            row.GetInt64("rate_minor"),
            row.GetString("currency"),
            row.GetString("effective_from"),
            NullIfBlank(row.GetNullableString("effective_to")),
            row.GetString("created_by"),
            row.GetString("created_at"));

    private static string ValidateText(
        string? value,
        string requiredRefusal,
        int maxLength,
        string tooLongRefusal)
    {
        var trimmed = (value ?? string.Empty).Trim();
        if (trimmed.Length == 0)
        {
            throw new ConfigurationRefusalException(422, requiredRefusal);
        }
        if (trimmed.Length > maxLength)
        {
            throw new ConfigurationRefusalException(422, tooLongRefusal);
        }
        return trimmed;
    }

    private static string NormalizeDate(string? value, string refusal)
    {
        var trimmed = (value ?? string.Empty).Trim();
        if (trimmed.Length == 0
            || !DateOnly.TryParseExact(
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

    private void EnsureReady() => TenantMigrations.ApplyPending(_db, _clock);

    private string Now() => _clock().ToString("O");

    private static string? NullIfBlank(string? value)
        => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
