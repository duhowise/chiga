using System.Globalization;

namespace Chiga.Core;

/// <summary>
/// A customer's effective-dated credit terms. A limit change is a new row,
/// never an update; a row dated on or before the current latest row is a
/// correction and must say why. The newest row for the date is the one in
/// force because it was written later.
/// </summary>
public sealed class CreditTermsStore
{
    public const int CustomerMaxLength = 200;
    public const int ApprovedByMaxLength = 256;
    public const int NoteMaxLength = 500;

    private readonly ITenantSqlDatabase _db;
    private readonly Func<DateTimeOffset> _clock;

    public CreditTermsStore(ITenantSqlDatabase db, Func<DateTimeOffset>? clock = null)
    {
        _db = db ?? throw new ArgumentNullException(nameof(db));
        _clock = clock ?? (() => DateTimeOffset.UtcNow);
    }

    public CreditTermsListResponse List(string? customer = null, string? asOf = null)
    {
        EnsureReady();
        var normalizedCustomer = NullIfBlank(customer);
        var asOfDate = string.IsNullOrWhiteSpace(asOf)
            ? null
            : NormalizeDate(asOf, "Credit terms · date invalid");

        var rows = QueryRows(normalizedCustomer);
        if (asOfDate is not null)
        {
            rows = rows
                .Where(row => string.CompareOrdinal(row.EffectiveFrom, asOfDate) <= 0)
                .GroupBy(row => row.Customer, StringComparer.OrdinalIgnoreCase)
                .Select(group => group
                    .OrderByDescending(row => row.EffectiveFrom, StringComparer.Ordinal)
                    .ThenByDescending(row => row.Id)
                    .First())
                .OrderBy(row => row.Customer, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }

        var items = rows.Select(ToResponse).ToList();
        return new CreditTermsListResponse(items, items.Count);
    }

    public CreditTermsResponse? GetInForce(string? customer, string? asOf = null)
    {
        EnsureReady();
        var normalized = NullIfBlank(customer);
        if (normalized is null)
        {
            return null;
        }
        var date = string.IsNullOrWhiteSpace(asOf)
            ? Today()
            : NormalizeDate(asOf, "Credit terms · date invalid");
        return List(normalized, date).Items.FirstOrDefault();
    }

    public CreditTermsResponse Create(CreditTermsCreateRequest? request, string? actor)
    {
        EnsureReady();
        if (request is null)
        {
            throw new ConfigurationRefusalException(400, "Credit terms · unreadable");
        }

        var customer = (request.Customer ?? string.Empty).Trim();
        if (customer.Length == 0)
        {
            throw new ConfigurationRefusalException(422, "Credit terms · customer required");
        }
        if (customer.Length > CustomerMaxLength)
        {
            throw new ConfigurationRefusalException(422, "Credit terms · customer too long");
        }

        if (request.LimitMinor is null)
        {
            throw new ConfigurationRefusalException(422, "Credit terms · limit required");
        }
        if (request.LimitMinor < 0)
        {
            throw new ConfigurationRefusalException(422, "Credit terms · limit invalid");
        }

        var currency = NormalizeCurrency(request.Currency);
        if (request.Days is null || request.Days < 0)
        {
            throw new ConfigurationRefusalException(422, "Credit terms · days invalid");
        }

        var effectiveFrom = NormalizeDate(
            request.EffectiveFrom,
            "Credit terms · effective from invalid");
        var note = NullIfBlank(request.Note);
        if (note is not null && note.Length > NoteMaxLength)
        {
            throw new ConfigurationRefusalException(422, "Credit terms · note too long");
        }

        var approver = (actor ?? string.Empty).Trim();
        if (approver.Length == 0)
        {
            throw new ConfigurationRefusalException(422, "Credit terms · approver required");
        }
        if (approver.Length > ApprovedByMaxLength)
        {
            throw new ConfigurationRefusalException(422, "Credit terms · approver too long");
        }

        var latest = LatestEffectiveFrom(customer);
        if (latest is not null
            && string.CompareOrdinal(effectiveFrom, latest) <= 0
            && note is null)
        {
            throw new ConfigurationRefusalException(422, "Credit terms · reason required");
        }

        var now = Now();
        _db.Exec(
            "INSERT INTO configuration_credit_terms(" +
            "customer, limit_minor, currency, days, approved_by, effective_from, note, " +
            "created_by, created_at) VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?)",
            customer,
            request.LimitMinor.Value,
            currency,
            request.Days.Value,
            approver,
            effectiveFrom,
            note,
            approver,
            now);
        var id = _db.Exec("SELECT last_insert_rowid() AS id").Rows[0].GetInt64("id");
        return GetById(id)!;
    }

    private List<CreditTermsRow> QueryRows(string? customer)
    {
        var sql =
            "SELECT id, customer, limit_minor, currency, days, approved_by, effective_from, " +
            "note, created_by, created_at FROM configuration_credit_terms";
        if (customer is not null)
        {
            sql += " WHERE customer = ? COLLATE NOCASE";
        }
        sql += " ORDER BY customer COLLATE NOCASE, effective_from DESC, id DESC";

        var rows = new List<CreditTermsRow>();
        var results = customer is null
            ? _db.Exec(sql).Rows
            : _db.Exec(sql, customer).Rows;
        foreach (var row in results)
        {
            rows.Add(new CreditTermsRow(
                row.GetInt64("id"),
                row.GetString("customer"),
                row.GetInt64("limit_minor"),
                row.GetString("currency"),
                (int)row.GetInt64("days"),
                row.GetString("approved_by"),
                row.GetString("effective_from"),
                NullIfBlank(row.GetNullableString("note")),
                row.GetString("created_by"),
                row.GetString("created_at")));
        }
        return rows;
    }

    private CreditTermsResponse? GetById(long id)
    {
        var rows = _db.Exec(
            "SELECT id, customer, limit_minor, currency, days, approved_by, effective_from, " +
            "note, created_by, created_at FROM configuration_credit_terms WHERE id = ?",
            id).Rows;
        if (rows.Count == 0)
        {
            return null;
        }
        var row = rows[0];
        return ToResponse(new CreditTermsRow(
            row.GetInt64("id"),
            row.GetString("customer"),
            row.GetInt64("limit_minor"),
            row.GetString("currency"),
            (int)row.GetInt64("days"),
            row.GetString("approved_by"),
            row.GetString("effective_from"),
            NullIfBlank(row.GetNullableString("note")),
            row.GetString("created_by"),
            row.GetString("created_at")));
    }

    private string? LatestEffectiveFrom(string customer)
    {
        var rows = _db.Exec(
            "SELECT MAX(effective_from) AS latest FROM configuration_credit_terms " +
            "WHERE customer = ? COLLATE NOCASE",
            customer).Rows;
        return rows.Count == 0 ? null : NullIfBlank(rows[0].GetNullableString("latest"));
    }

    private static CreditTermsResponse ToResponse(CreditTermsRow row)
        => new(
            row.Id,
            row.Customer,
            row.LimitMinor,
            row.Currency,
            row.Days,
            row.ApprovedBy,
            row.EffectiveFrom,
            row.Note,
            row.CreatedBy,
            row.CreatedAt);

    private void EnsureReady() => TenantMigrations.ApplyPending(_db, _clock);

    private string Today()
        => DateOnly.FromDateTime(_clock().UtcDateTime)
            .ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    private string Now() => _clock().ToString("O");

    private static string NormalizeCurrency(string? value)
    {
        var currency = (value ?? string.Empty).Trim().ToUpperInvariant();
        if (currency.Length != 3 || !currency.All(ch => ch is >= 'A' and <= 'Z'))
        {
            throw new ConfigurationRefusalException(422, "Credit terms · currency invalid");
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

    private sealed record CreditTermsRow(
        long Id,
        string Customer,
        long LimitMinor,
        string Currency,
        int Days,
        string ApprovedBy,
        string EffectiveFrom,
        string? Note,
        string CreatedBy,
        string CreatedAt);
}
