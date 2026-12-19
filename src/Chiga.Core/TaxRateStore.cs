using System.Globalization;

namespace Chiga.Core;

/// <summary>
/// One tax rate, configured as an ordered list of parts on the same base.
/// Parts are shop data, never compiled rates: each part carries its own type,
/// direction, inclusive flag, posting key and base. The rate's total percent is
/// a check on the configuration and the tax total is the sum of individually
/// rounded part amounts.
/// </summary>
public sealed class TaxRateStore
{
    public const int CodeMaxLength = 64;
    public const int NameMaxLength = 200;
    public const int PartNameMaxLength = 100;
    public const int PostingKeyMaxLength = 32;

    public static readonly IReadOnlyList<string> Bases = new[] { "line_net", "ex_factory" };
    public static readonly IReadOnlyList<string> AmountTypes = new[] { "percent", "fixed_per_unit" };
    public static readonly IReadOnlyList<string> Directions = new[] { "output", "input" };

    private readonly ITenantSqlDatabase _db;
    private readonly Func<DateTimeOffset> _clock;

    public TaxRateStore(ITenantSqlDatabase db, Func<DateTimeOffset>? clock = null)
    {
        _db = db ?? throw new ArgumentNullException(nameof(db));
        _clock = clock ?? (() => DateTimeOffset.UtcNow);
    }

    public TaxRateListResponse List(string? asOf = null)
    {
        EnsureReady();
        var date = string.IsNullOrWhiteSpace(asOf)
            ? Today()
            : NormalizeDate(asOf, "Tax rate · date invalid");
        var items = new List<TaxRateResponse>();
        foreach (var row in _db.Exec(
                     "SELECT id, code, name, line_code, base, effective_from, effective_to, " +
                     "created_by, created_at FROM configuration_tax_rates " +
                     "ORDER BY line_code, effective_from DESC, id DESC").Rows)
        {
            items.Add(ToResponse(row, date));
        }
        return new TaxRateListResponse(
            items,
            items.Count,
            items.Sum(item => item.Parts.Count),
            items.Count(item => item.State == "in force"));
    }

    public TaxRateResponse? Get(long id, string? asOf = null)
    {
        EnsureReady();
        var date = string.IsNullOrWhiteSpace(asOf)
            ? Today()
            : NormalizeDate(asOf, "Tax rate · date invalid");
        var rows = _db.Exec(
            "SELECT id, code, name, line_code, base, effective_from, effective_to, " +
            "created_by, created_at FROM configuration_tax_rates WHERE id = ?",
            id).Rows;
        return rows.Count == 0 ? null : ToResponse(rows[0], date);
    }

    public TaxRateResponse Create(TaxRateCreateRequest? request, string? actor)
    {
        EnsureReady();
        if (request is null)
        {
            throw new ConfigurationRefusalException(400, "Tax rate · unreadable");
        }

        var code = (request.Code ?? string.Empty).Trim();
        if (code.Length == 0)
        {
            throw new ConfigurationRefusalException(422, "Tax rate · code required");
        }
        if (code.Length > CodeMaxLength)
        {
            throw new ConfigurationRefusalException(422, "Tax rate · code too long");
        }

        var name = (request.Name ?? string.Empty).Trim();
        if (name.Length == 0)
        {
            throw new ConfigurationRefusalException(422, "Tax rate · name required");
        }
        if (name.Length > NameMaxLength)
        {
            throw new ConfigurationRefusalException(422, "Tax rate · name too long");
        }

        var lineCode = ProductLineStore.NormalizeCode(request.LineCode);
        if (lineCode.Length == 0)
        {
            throw new ConfigurationRefusalException(422, "Tax rate · product line required");
        }
        if (!LineExists(lineCode))
        {
            throw new ConfigurationRefusalException(404, "Tax rate · product line not found");
        }

        var rateBase = NormalizeBase(request.Base, "Tax rate · base invalid");
        var from = NormalizeDate(request.EffectiveFrom, "Tax rate · effective from invalid");
        string? to = null;
        if (!string.IsNullOrWhiteSpace(request.EffectiveTo))
        {
            to = NormalizeDate(request.EffectiveTo, "Tax rate · effective to invalid");
            if (string.CompareOrdinal(to, from) < 0)
            {
                throw new ConfigurationRefusalException(422, "Tax rate · window invalid");
            }
        }

        var parts = ValidateParts(request.Parts);
        var overlaps = _db.Exec(
            "SELECT code FROM configuration_tax_rates " +
            "WHERE line_code = ? AND (effective_to IS NULL OR effective_to >= ?) " +
            "AND effective_from <= ? LIMIT 1",
            lineCode,
            from,
            to ?? "9999-12-31").Rows;
        if (overlaps.Count > 0)
        {
            throw new ConfigurationRefusalException(422, "Tax rate · overlaps");
        }

        var createdBy = string.IsNullOrWhiteSpace(actor) ? "Owner" : actor.Trim();
        var now = Now();
        _db.Exec(
            "INSERT INTO configuration_tax_rates(" +
            "code, name, line_code, base, effective_from, effective_to, created_by, created_at) " +
            "VALUES (?, ?, ?, ?, ?, ?, ?, ?)",
            code,
            name,
            lineCode,
            rateBase,
            from,
            to,
            createdBy,
            now);
        var id = _db.Exec("SELECT last_insert_rowid() AS id").Rows[0].GetInt64("id");
        foreach (var part in parts)
        {
            _db.Exec(
                "INSERT INTO configuration_tax_rate_parts(" +
                "rate_id, seq, name, percent, amount_type, direction, inclusive, " +
                "posting_key, base, fixed_amount_minor, fixed_amount_currency) " +
                "VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?)",
                id,
                part.Seq,
                part.Name,
                part.Percent.ToString(CultureInfo.InvariantCulture),
                part.AmountType,
                part.Direction,
                part.Inclusive ? 1 : 0,
                part.PostingKey,
                part.Base,
                part.FixedAmountMinor,
                part.FixedAmountCurrency);
        }
        return Get(id)!;
    }

    public TaxRateResponse Close(long id, TaxRateCloseRequest? request)
    {
        EnsureReady();
        if (request is null)
        {
            throw new ConfigurationRefusalException(400, "Tax rate · unreadable");
        }
        var rows = _db.Exec(
            "SELECT effective_from FROM configuration_tax_rates WHERE id = ?",
            id).Rows;
        if (rows.Count == 0)
        {
            throw new ConfigurationRefusalException(404, "Tax rate · not found");
        }
        var from = rows[0].GetString("effective_from");
        var to = NormalizeDate(request.EffectiveTo, "Tax rate · effective to invalid");
        if (string.CompareOrdinal(to, from) < 0)
        {
            throw new ConfigurationRefusalException(422, "Tax rate · window invalid");
        }
        _db.Exec(
            "UPDATE configuration_tax_rates SET effective_to = ? WHERE id = ?",
            to,
            id);
        return Get(id)!;
    }

    /// <summary>
    /// Computes a line's tax from its configured parts: every part applies to
    /// the same net base, percentage parts round individually to the minor
    /// unit, and the total is their sum.
    /// </summary>
    public static long ComputeTaxMinor(
        IReadOnlyList<TaxRatePartResponse> parts,
        long netMinor,
        long quantity = 1)
    {
        ArgumentNullException.ThrowIfNull(parts);
        if (quantity < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(quantity));
        }

        long total = 0;
        foreach (var part in parts.OrderBy(item => item.Seq))
        {
            if (string.Equals(part.AmountType, "fixed_per_unit", StringComparison.Ordinal))
            {
                total = checked(total + (part.FixedAmountMinor ?? 0) * quantity);
            }
            else
            {
                var exact = netMinor * part.Percent / 100m;
                total = checked(total + RoundHalfUp(exact));
            }
        }
        return total;
    }

    private TaxRateResponse ToResponse(TenantSqlRow row, string asOf)
    {
        var id = row.GetInt64("id");
        var parts = new List<TaxRatePartResponse>();
        foreach (var partRow in _db.Exec(
                     "SELECT seq, name, percent, amount_type, direction, inclusive, " +
                     "posting_key, base, fixed_amount_minor, fixed_amount_currency " +
                     "FROM configuration_tax_rate_parts WHERE rate_id = ? ORDER BY seq",
                     id).Rows)
        {
            var rawFixed = partRow.Get("fixed_amount_minor");
            parts.Add(new TaxRatePartResponse(
                (int)partRow.GetInt64("seq"),
                partRow.GetString("name"),
                decimal.Parse(
                    partRow.GetString("percent"),
                    NumberStyles.Number,
                    CultureInfo.InvariantCulture),
                partRow.GetString("amount_type"),
                partRow.GetString("direction"),
                partRow.GetBool("inclusive"),
                partRow.GetString("posting_key"),
                partRow.GetString("base"),
                rawFixed is null ? null : partRow.GetInt64("fixed_amount_minor"),
                NullIfBlank(partRow.GetNullableString("fixed_amount_currency"))));
        }

        var totalPercent = parts
            .Where(part => string.Equals(part.AmountType, "percent", StringComparison.Ordinal))
            .Sum(part => part.Percent);
        var from = row.GetString("effective_from");
        var to = NullIfBlank(row.GetNullableString("effective_to"));
        return new TaxRateResponse(
            id,
            row.GetString("code"),
            row.GetString("name"),
            row.GetString("line_code"),
            row.GetString("base"),
            from,
            to,
            totalPercent,
            parts,
            row.GetString("created_by"),
            row.GetString("created_at"),
            StateFor(from, to, asOf));
    }

    private static List<ValidatedPart> ValidateParts(
        List<TaxRatePartRequest>? requests)
    {
        if (requests is null || requests.Count == 0)
        {
            throw new ConfigurationRefusalException(422, "Tax rate · parts required");
        }

        var sequences = new HashSet<int>();
        var parts = new List<ValidatedPart>(requests.Count);
        foreach (var request in requests)
        {
            if (request is null)
            {
                throw new ConfigurationRefusalException(422, "Tax rate · part required");
            }
            if (request.Seq <= 0)
            {
                throw new ConfigurationRefusalException(422, "Tax rate · part sequence invalid");
            }
            if (!sequences.Add(request.Seq))
            {
                throw new ConfigurationRefusalException(422, "Tax rate · part sequence duplicate");
            }

            var name = (request.Name ?? string.Empty).Trim();
            if (name.Length == 0)
            {
                throw new ConfigurationRefusalException(422, "Tax rate · part name required");
            }
            if (name.Length > PartNameMaxLength)
            {
                throw new ConfigurationRefusalException(422, "Tax rate · part name too long");
            }

            if (request.Percent is < 0m or > 100m)
            {
                throw new ConfigurationRefusalException(422, "Tax rate · percent invalid");
            }

            var amountType = (request.AmountType ?? string.Empty).Trim().ToLowerInvariant();
            if (!AmountTypes.Contains(amountType, StringComparer.Ordinal))
            {
                throw new ConfigurationRefusalException(422, "Tax rate · amount type invalid");
            }

            var direction = (request.Direction ?? string.Empty).Trim().ToLowerInvariant();
            if (!Directions.Contains(direction, StringComparer.Ordinal))
            {
                throw new ConfigurationRefusalException(422, "Tax rate · direction invalid");
            }

            var postingKey = (request.PostingKey ?? string.Empty).Trim();
            if (postingKey.Length == 0)
            {
                throw new ConfigurationRefusalException(422, "Tax rate · posting key required");
            }
            if (postingKey.Length > PostingKeyMaxLength)
            {
                throw new ConfigurationRefusalException(422, "Tax rate · posting key too long");
            }

            var partBase = NormalizeBase(request.Base, "Tax rate · part base invalid");

            long? fixedMinor = null;
            string? fixedCurrency = null;
            if (string.Equals(amountType, "percent", StringComparison.Ordinal))
            {
                if (request.FixedAmountMinor is not null
                    || !string.IsNullOrWhiteSpace(request.FixedAmountCurrency))
                {
                    throw new ConfigurationRefusalException(422, "Tax rate · fixed conflict");
                }
            }
            else
            {
                if (request.Percent != 0m)
                {
                    throw new ConfigurationRefusalException(422, "Tax rate · percent conflict");
                }
                if (request.FixedAmountMinor is null)
                {
                    throw new ConfigurationRefusalException(422, "Tax rate · fixed amount required");
                }
                if (request.FixedAmountMinor < 0)
                {
                    throw new ConfigurationRefusalException(422, "Tax rate · fixed amount invalid");
                }
                fixedMinor = request.FixedAmountMinor;
                fixedCurrency = NormalizeCurrency(
                    request.FixedAmountCurrency,
                    "Tax rate · fixed amount currency invalid");
            }

            parts.Add(new ValidatedPart(
                request.Seq,
                name,
                request.Percent,
                amountType,
                direction,
                request.Inclusive,
                postingKey,
                partBase,
                fixedMinor,
                fixedCurrency));
        }

        return parts.OrderBy(part => part.Seq).ToList();
    }

    private static string StateFor(string from, string? to, string asOf)
    {
        if (string.CompareOrdinal(from, asOf) > 0)
        {
            return "Draft";
        }
        if (to is not null && string.CompareOrdinal(to, asOf) < 0)
        {
            return "Superseded";
        }
        return "in force";
    }

    private static long RoundHalfUp(decimal value)
    {
        var absolute = Math.Abs(value);
        var rounded = (long)Math.Floor(absolute + 0.5m);
        return value < 0 ? -rounded : rounded;
    }

    private bool LineExists(string lineCode)
        => _db.Exec(
            "SELECT COUNT(*) AS n FROM configuration_product_lines WHERE code = ?",
            lineCode).Rows[0].GetInt64("n") > 0;

    private void EnsureReady() => TenantMigrations.ApplyPending(_db, _clock);

    private string Today()
        => DateOnly.FromDateTime(_clock().UtcDateTime)
            .ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    private string Now() => _clock().ToString("O");

    private static string NormalizeBase(string? value, string refusal)
    {
        var normalized = (value ?? string.Empty).Trim().ToLowerInvariant();
        if (!Bases.Contains(normalized, StringComparer.Ordinal))
        {
            throw new ConfigurationRefusalException(422, refusal);
        }
        return normalized;
    }

    private static string NormalizeCurrency(string? value, string refusal)
    {
        var currency = (value ?? string.Empty).Trim().ToUpperInvariant();
        if (currency.Length != 3 || !currency.All(ch => ch is >= 'A' and <= 'Z'))
        {
            throw new ConfigurationRefusalException(422, refusal);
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

    private sealed record ValidatedPart(
        int Seq,
        string Name,
        decimal Percent,
        string AmountType,
        string Direction,
        bool Inclusive,
        string PostingKey,
        string Base,
        long? FixedAmountMinor,
        string? FixedAmountCurrency);
}
