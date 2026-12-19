namespace Chiga.Core;

/// <summary>
/// The rider roster. A rider is a person, not a login: most have no account at
/// all, and one who later gets a session is linked to it. One account carries
/// one rider, and retiring a rider clears the account.
/// </summary>
public sealed class RiderStore
{
    public const int CodeMaxLength = 24;
    public const int NameMaxLength = 160;
    public const int PhoneMaxLength = 32;
    public const int AccountMaxLength = 256;
    public const int ReasonMaxLength = 240;

    private readonly ITenantSqlDatabase _db;
    private readonly Func<DateTimeOffset> _clock;

    public RiderStore(ITenantSqlDatabase db, Func<DateTimeOffset>? clock = null)
    {
        _db = db ?? throw new ArgumentNullException(nameof(db));
        _clock = clock ?? (() => DateTimeOffset.UtcNow);
    }

    public RiderListResponse List()
    {
        EnsureReady();
        var items = new List<RiderResponse>();
        foreach (var row in _db.Exec(
                     "SELECT code, name, phone, account_login, active, inactive_reason, " +
                     "created_by, created_at FROM dispatch_riders ORDER BY code").Rows)
        {
            items.Add(ToResponse(row));
        }
        return new RiderListResponse(
            items,
            items.Count,
            items.Sum(item => item.Trips),
            items.Sum(item => item.OpenVarianceMinor),
            items.Count(item => item.Active));
    }

    public RiderResponse? Get(string? code)
    {
        EnsureReady();
        var normalized = NormalizeCode(code);
        if (normalized.Length == 0)
        {
            return null;
        }
        var rows = _db.Exec(
            "SELECT code, name, phone, account_login, active, inactive_reason, " +
            "created_by, created_at FROM dispatch_riders " +
            "WHERE code = ? COLLATE NOCASE",
            normalized).Rows;
        return rows.Count == 0 ? null : ToResponse(rows[0]);
    }

    public RiderResponse Create(RiderCreateRequest? request, string? actor)
    {
        EnsureReady();
        if (request is null)
        {
            throw new ConfigurationRefusalException(400, "Rider · unreadable");
        }

        var code = NormalizeCode(request.Code);
        if (code.Length == 0)
        {
            throw new ConfigurationRefusalException(422, "Rider · code required");
        }
        if (code.Length > CodeMaxLength)
        {
            throw new ConfigurationRefusalException(422, "Rider · code too long");
        }
        if (ExistsCode(code))
        {
            throw new ConfigurationRefusalException(409, "Rider · code exists");
        }

        var name = ValidateName(request.Name);
        var phone = ValidatePhone(request.Phone);
        var account = ValidateAccountText(request.AccountLogin);
        if (account is not null)
        {
            EnsureAccountAvailable(code, account);
        }

        var createdBy = string.IsNullOrWhiteSpace(actor) ? "Owner" : actor.Trim();
        _db.Exec(
            "INSERT INTO dispatch_riders(" +
            "code, name, phone, account_login, active, inactive_reason, created_by, created_at) " +
            "VALUES (?, ?, ?, ?, 1, NULL, ?, ?)",
            code,
            name,
            phone,
            account,
            createdBy,
            Now());
        return Get(code)!;
    }

    public RiderResponse Update(string? code, RiderUpdateRequest? request)
    {
        EnsureReady();
        if (request is null)
        {
            throw new ConfigurationRefusalException(400, "Rider · unreadable");
        }
        var normalized = RequireCode(code);
        var name = ValidateName(request.Name);
        var phone = ValidatePhone(request.Phone);
        _db.Exec(
            "UPDATE dispatch_riders SET name = ?, phone = ? WHERE code = ? COLLATE NOCASE",
            name,
            phone,
            normalized);
        return Get(normalized)!;
    }

    public RiderResponse LinkAccount(string? code, RiderAccountRequest? request)
    {
        EnsureReady();
        if (request is null)
        {
            throw new ConfigurationRefusalException(400, "Rider · unreadable");
        }
        var normalized = RequireCode(code);
        var row = FindRow(normalized)
            ?? throw new ConfigurationRefusalException(404, "Rider · not found");
        var account = ValidateAccountText(request.AccountLogin);
        if (account is not null)
        {
            if (!row.Active)
            {
                throw new ConfigurationRefusalException(422, "Rider · inactive");
            }
            EnsureAccountAvailable(normalized, account);
        }
        _db.Exec(
            "UPDATE dispatch_riders SET account_login = ? WHERE code = ? COLLATE NOCASE",
            account,
            normalized);
        return Get(normalized)!;
    }

    public RiderResponse SetActive(string? code, RiderActiveRequest? request)
    {
        EnsureReady();
        if (request is null)
        {
            throw new ConfigurationRefusalException(400, "Rider · unreadable");
        }
        var normalized = RequireCode(code);
        var row = FindRow(normalized)
            ?? throw new ConfigurationRefusalException(404, "Rider · not found");

        if (request.Active)
        {
            if (row.Active)
            {
                throw new ConfigurationRefusalException(422, "Rider · already active");
            }
            _db.Exec(
                "UPDATE dispatch_riders SET active = 1, inactive_reason = NULL " +
                "WHERE code = ? COLLATE NOCASE",
                normalized);
            return Get(normalized)!;
        }

        if (!row.Active)
        {
            throw new ConfigurationRefusalException(422, "Rider · already inactive");
        }
        var reason = (request.Reason ?? string.Empty).Trim();
        if (reason.Length == 0)
        {
            throw new ConfigurationRefusalException(422, "Rider · reason required");
        }
        if (reason.Length > ReasonMaxLength)
        {
            throw new ConfigurationRefusalException(422, "Rider · reason too long");
        }
        _db.Exec(
            "UPDATE dispatch_riders SET active = 0, inactive_reason = ?, account_login = NULL " +
            "WHERE code = ? COLLATE NOCASE",
            reason,
            normalized);
        return Get(normalized)!;
    }

    private RiderResponse ToResponse(TenantSqlRow row)
    {
        var code = row.GetString("code");
        var trips = _db.Exec(
            "SELECT COUNT(*) AS n FROM dispatch_trip_snapshots " +
            "WHERE rider_code = ? COLLATE NOCASE",
            code).Rows[0].GetInt64("n");
        return new RiderResponse(
            code,
            row.GetString("name"),
            row.GetString("phone"),
            NullIfBlank(row.GetNullableString("account_login")),
            row.GetBool("active"),
            NullIfBlank(row.GetNullableString("inactive_reason")),
            (int)trips,
            0,
            row.GetString("created_by"),
            row.GetString("created_at"));
    }

    private RiderRow? FindRow(string code)
    {
        var rows = _db.Exec(
            "SELECT code, name, phone, account_login, active, inactive_reason, " +
            "created_by, created_at FROM dispatch_riders WHERE code = ? COLLATE NOCASE",
            code).Rows;
        if (rows.Count == 0)
        {
            return null;
        }
        var row = rows[0];
        return new RiderRow(
            row.GetString("code"),
            row.GetString("name"),
            row.GetString("phone"),
            NullIfBlank(row.GetNullableString("account_login")),
            row.GetBool("active"),
            NullIfBlank(row.GetNullableString("inactive_reason")),
            row.GetString("created_by"),
            row.GetString("created_at"));
    }

    private string RequireCode(string? code)
    {
        var normalized = NormalizeCode(code);
        if (normalized.Length == 0 || FindRow(normalized) is null)
        {
            throw new ConfigurationRefusalException(404, "Rider · not found");
        }
        return normalized;
    }

    private void EnsureAccountAvailable(string riderCode, string account)
    {
        var accountExists = _db.Exec(
            "SELECT COUNT(*) AS n FROM access_users WHERE login = ? COLLATE NOCASE",
            account).Rows[0].GetInt64("n") > 0;
        if (!accountExists)
        {
            throw new ConfigurationRefusalException(404, "Rider · account not found");
        }
        var holder = _db.Exec(
            "SELECT code FROM dispatch_riders WHERE account_login = ? COLLATE NOCASE",
            account).Rows;
        if (holder.Count > 0
            && !string.Equals(
                holder[0].GetString("code"),
                riderCode,
                StringComparison.OrdinalIgnoreCase))
        {
            throw new ConfigurationRefusalException(409, "Rider · account taken");
        }
    }

    private bool ExistsCode(string code)
        => _db.Exec(
            "SELECT COUNT(*) AS n FROM dispatch_riders WHERE code = ? COLLATE NOCASE",
            code).Rows[0].GetInt64("n") > 0;

    private static string NormalizeCode(string? code)
        => (code ?? string.Empty).Trim().ToUpperInvariant();

    private static string ValidateName(string? value)
    {
        var trimmed = (value ?? string.Empty).Trim();
        if (trimmed.Length == 0)
        {
            throw new ConfigurationRefusalException(422, "Rider · name required");
        }
        if (trimmed.Length > NameMaxLength)
        {
            throw new ConfigurationRefusalException(422, "Rider · name too long");
        }
        return trimmed;
    }

    private static string ValidatePhone(string? value)
    {
        var trimmed = (value ?? string.Empty).Trim();
        if (trimmed.Length > PhoneMaxLength)
        {
            throw new ConfigurationRefusalException(422, "Rider · phone too long");
        }
        return trimmed;
    }

    private static string? ValidateAccountText(string? value)
    {
        var trimmed = (value ?? string.Empty).Trim();
        if (trimmed.Length > AccountMaxLength)
        {
            throw new ConfigurationRefusalException(422, "Rider · account too long");
        }
        return trimmed.Length == 0 ? null : trimmed;
    }

    private void EnsureReady() => TenantMigrations.ApplyPending(_db, _clock);

    private string Now() => _clock().ToString("O");

    private static string? NullIfBlank(string? value)
        => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private sealed record RiderRow(
        string Code,
        string Name,
        string Phone,
        string? AccountLogin,
        bool Active,
        string? InactiveReason,
        string CreatedBy,
        string CreatedAt);
}
