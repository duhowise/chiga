using System.Globalization;

namespace Chiga.Core;

public sealed class ConfigurationRefusalException : Exception
{
    public int Status { get; }
    public string State { get; }

    public ConfigurationRefusalException(int status, string state) : base(state)
    {
        Status = status;
        State = state;
    }
}

/// <summary>
/// Effective-dated tenant settings. A setting row is live by its effective
/// date, never by a status field; a blank value is a valid setting.
/// </summary>
public sealed class SettingsStore
{
    public const int KeyMaxLength = 200;
    public const int ValueMaxLength = 4000;
    public const string OwnerAuthority = "Owner";

    private readonly ITenantSqlDatabase _db;
    private readonly Func<DateTimeOffset> _clock;

    public SettingsStore(ITenantSqlDatabase db, Func<DateTimeOffset>? clock = null)
    {
        _db = db ?? throw new ArgumentNullException(nameof(db));
        _clock = clock ?? (() => DateTimeOffset.UtcNow);
    }

    public SettingResponse Put(string? key, SettingPutRequest? request)
    {
        EnsureReady();
        var normalizedKey = NormalizeKey(key);
        if (request is null)
        {
            throw new ConfigurationRefusalException(400, "Settings · unreadable");
        }
        if (request.Value is null)
        {
            throw new ConfigurationRefusalException(422, "Settings · value required");
        }
        if (request.Value.Length > ValueMaxLength)
        {
            throw new ConfigurationRefusalException(422, "Settings · value too long");
        }

        var effectiveFrom = NormalizeDate(request.EffectiveFrom, "Settings · effective from invalid");
        var now = Now();
        var existing = _db.Exec(
            "SELECT key FROM configuration_settings WHERE key = ? AND effective_from = ?",
            normalizedKey,
            effectiveFrom).Rows;
        if (existing.Count > 0)
        {
            _db.Exec(
                "UPDATE configuration_settings SET value = ?, authority = ?, updated_at = ? " +
                "WHERE key = ? AND effective_from = ?",
                request.Value,
                OwnerAuthority,
                now,
                normalizedKey,
                effectiveFrom);
        }
        else
        {
            _db.Exec(
                "INSERT INTO configuration_settings(" +
                "key, effective_from, value, authority, created_at, updated_at) " +
                "VALUES (?, ?, ?, ?, ?, ?)",
                normalizedKey,
                effectiveFrom,
                request.Value,
                OwnerAuthority,
                now,
                now);
        }

        return new SettingResponse(normalizedKey, request.Value, effectiveFrom, OwnerAuthority);
    }

    public SettingResponse? Get(string? key, string? asOf)
    {
        EnsureReady();
        var normalizedKey = NormalizeKey(key);
        var date = string.IsNullOrWhiteSpace(asOf)
            ? Today()
            : NormalizeDate(asOf, "Settings · date invalid");
        var rows = _db.Exec(
            "SELECT key, value, effective_from, authority FROM configuration_settings " +
            "WHERE key = ? AND effective_from <= ? " +
            "ORDER BY effective_from DESC LIMIT 1",
            normalizedKey,
            date).Rows;
        return rows.Count == 0
            ? null
            : new SettingResponse(
                rows[0].GetString("key"),
                rows[0].GetString("value"),
                rows[0].GetString("effective_from"),
                rows[0].GetString("authority"));
    }

    public SettingsListResponse List()
    {
        EnsureReady();
        var items = new List<SettingResponse>();
        foreach (var row in _db.Exec(
                     "SELECT key, value, effective_from, authority FROM configuration_settings " +
                     "ORDER BY key, effective_from").Rows)
        {
            items.Add(new SettingResponse(
                row.GetString("key"),
                row.GetString("value"),
                row.GetString("effective_from"),
                row.GetString("authority")));
        }
        return new SettingsListResponse(items);
    }

    private void EnsureReady() => TenantMigrations.ApplyPending(_db, _clock);

    private string Today()
        => DateOnly.FromDateTime(_clock().UtcDateTime)
            .ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    private string Now() => _clock().ToString("O");

    private static string NormalizeKey(string? key)
    {
        var trimmed = (key ?? string.Empty).Trim();
        if (trimmed.Length == 0)
        {
            throw new ConfigurationRefusalException(422, "Settings · key required");
        }
        if (trimmed.Length > KeyMaxLength)
        {
            throw new ConfigurationRefusalException(422, "Settings · key too long");
        }
        return trimmed;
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
}

/// <summary>
/// The retention register: one effective-dated row per record class, blank by
/// default. Blank is a state, not a period: a blank class withholds purge and
/// blocks import until counsel answers for it.
/// </summary>
public sealed class RetentionStore
{
    public const int StatutoryFloorMonths = 72;

    public static readonly IReadOnlyList<string> RecordClasses = new[]
    {
        "production",
        "quality",
        "stock",
        "sales",
        "money",
        "identity",
    };

    public static readonly IReadOnlyDictionary<string, string> RecordClassLabels =
        new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["production"] = "Production",
            ["quality"] = "Quality",
            ["stock"] = "Stock",
            ["sales"] = "Sales",
            ["money"] = "Money",
            ["identity"] = "Identity",
        };

    private readonly ITenantSqlDatabase _db;
    private readonly Func<DateTimeOffset> _clock;

    public RetentionStore(ITenantSqlDatabase db, Func<DateTimeOffset>? clock = null)
    {
        _db = db ?? throw new ArgumentNullException(nameof(db));
        _clock = clock ?? (() => DateTimeOffset.UtcNow);
    }

    public RetentionRegisterResponse GetRegister()
    {
        EnsureReady();
        var policies = new List<RetentionRow>();
        foreach (var row in _db.Exec(
                     "SELECT id, record_class, period_months, effective_from, authority, note " +
                     "FROM configuration_retention_policies ORDER BY id").Rows)
        {
            var rawPeriod = row.Get("period_months");
            policies.Add(new RetentionRow(
                row.GetInt64("id"),
                row.GetString("record_class"),
                rawPeriod is null ? null : (int)row.GetInt64("period_months"),
                row.GetString("effective_from"),
                NullIfBlank(row.GetNullableString("authority")),
                NullIfBlank(row.GetNullableString("note"))));
        }

        var classes = new List<RetentionClassResponse>(RecordClasses.Count);
        foreach (var recordClass in RecordClasses)
        {
            var newest = policies
                .Where(row => string.Equals(row.RecordClass, recordClass, StringComparison.Ordinal))
                .OrderByDescending(row => row.EffectiveFrom, StringComparer.Ordinal)
                .ThenByDescending(row => row.Id)
                .FirstOrDefault();
            var period = newest?.PeriodMonths;
            var unconfigured = period is null or <= 0;
            classes.Add(new RetentionClassResponse(
                recordClass,
                RecordClassLabels[recordClass],
                period,
                newest?.EffectiveFrom,
                newest?.Authority,
                newest?.Note,
                unconfigured ? "unconfigured" : "set"));
        }

        var unconfiguredCount = classes.Count(row => row.State == "unconfigured");
        var blocked = unconfiguredCount > 0;
        return new RetentionRegisterResponse(
            blocked,
            blocked ? "retention_unconfigured" : null,
            unconfiguredCount,
            classes);
    }

    public RetentionRegisterResponse Set(RetentionSetRequest? request, string? actor)
    {
        EnsureReady();
        if (request is null)
        {
            throw new ConfigurationRefusalException(400, "Retention · unreadable");
        }

        var recordClass = (request.RecordClass ?? string.Empty).Trim().ToLowerInvariant();
        if (!RecordClasses.Contains(recordClass, StringComparer.Ordinal))
        {
            throw new ConfigurationRefusalException(422, "Retention · record class unknown");
        }

        if (request.PeriodMonths is <= 0)
        {
            throw new ConfigurationRefusalException(422, "Retention · period invalid");
        }
        if (request.PeriodMonths is { } requestedPeriod && requestedPeriod < StatutoryFloorMonths)
        {
            throw new ConfigurationRefusalException(422, "Retention · below statutory floor");
        }

        var effectiveFrom = NormalizeDate(request.EffectiveFrom);
        var authority = NullIfBlank(request.Authority?.Trim());
        var note = NullIfBlank(request.Note?.Trim());

        var newest = NewestRow(recordClass);
        if (newest?.PeriodMonths is > 0
            && request.PeriodMonths is > 0
            && request.PeriodMonths < newest.PeriodMonths
            && string.IsNullOrWhiteSpace(note))
        {
            throw new ConfigurationRefusalException(422, "Retention · reason required");
        }

        var now = Now();
        var setBy = string.IsNullOrWhiteSpace(actor) ? "owner" : actor.Trim();
        if (request.PeriodMonths is null)
        {
            _db.Exec(
                "INSERT INTO configuration_retention_policies(" +
                "record_class, period_months, effective_from, authority, note, set_by, created_at) " +
                "VALUES (?, NULL, ?, ?, ?, ?, ?)",
                recordClass,
                effectiveFrom,
                authority ?? string.Empty,
                note ?? string.Empty,
                setBy,
                now);
        }
        else
        {
            _db.Exec(
                "INSERT INTO configuration_retention_policies(" +
                "record_class, period_months, effective_from, authority, note, set_by, created_at) " +
                "VALUES (?, ?, ?, ?, ?, ?, ?)",
                recordClass,
                request.PeriodMonths.Value,
                effectiveFrom,
                authority ?? string.Empty,
                note ?? string.Empty,
                setBy,
                now);
        }

        return GetRegister();
    }

    /// <summary>
    /// The retention purge gate: a blank class refuses the purge with
    /// `409 Retention · not configured`. When every class is answered the gate
    /// reports the answered classes and the cutoff date each period implies; it
    /// removes no rows.
    /// </summary>
    public RetentionPurgeResponse CheckPurge()
    {
        var register = GetRegister();
        if (register.ImportBlocked)
        {
            throw new ConfigurationRefusalException(409, "Retention · not configured");
        }
        var today = DateOnly.FromDateTime(_clock().UtcDateTime);
        var classes = register.Classes
            .Select(item => new RetentionPurgeClassResponse(
                item.RecordClass,
                item.RecordClassLabel,
                item.PeriodMonths,
                item.EffectiveFrom,
                item.PeriodMonths is > 0
                    ? today.AddMonths(-item.PeriodMonths.Value)
                        .ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)
                    : null,
                item.State,
                item.State == "set" ? "Set" : "Unconfigured"))
            .ToList();
        return new RetentionPurgeResponse(
            false,
            null,
            "ready",
            "Ready",
            classes,
            TenantTransferStore.PurgeNote);
    }

    /// <summary>
    /// Importing another shop's records requires every class to have an
    /// answered retention period. A blank period refuses the import; running the
    /// shop itself does not.
    /// </summary>
    public void RequireImportAllowed()
    {
        var register = GetRegister();
        if (register.ImportBlocked)
        {
            throw new ConfigurationRefusalException(409, "Retention · not configured");
        }
    }

    private RetentionRow? NewestRow(string recordClass)
    {
        var rows = _db.Exec(
            "SELECT id, record_class, period_months, effective_from, authority, note " +
            "FROM configuration_retention_policies WHERE record_class = ? " +
            "ORDER BY effective_from DESC, id DESC LIMIT 1",
            recordClass).Rows;
        if (rows.Count == 0)
        {
            return null;
        }
        var row = rows[0];
        var rawPeriod = row.Get("period_months");
        return new RetentionRow(
            row.GetInt64("id"),
            row.GetString("record_class"),
            rawPeriod is null ? null : (int)row.GetInt64("period_months"),
            row.GetString("effective_from"),
            NullIfBlank(row.GetNullableString("authority")),
            NullIfBlank(row.GetNullableString("note")));
    }

    private void EnsureReady() => TenantMigrations.ApplyPending(_db, _clock);

    private string Now() => _clock().ToString("O");

    private static string NormalizeDate(string? value)
    {
        var trimmed = (value ?? string.Empty).Trim();
        if (!DateOnly.TryParseExact(
                trimmed,
                "yyyy-MM-dd",
                CultureInfo.InvariantCulture,
                DateTimeStyles.None,
                out var parsed))
        {
            throw new ConfigurationRefusalException(422, "Retention · effective from invalid");
        }
        return parsed.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
    }

    private static string? NullIfBlank(string? value)
        => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private sealed record RetentionRow(
        long Id,
        string RecordClass,
        int? PeriodMonths,
        string EffectiveFrom,
        string? Authority,
        string? Note);
}
