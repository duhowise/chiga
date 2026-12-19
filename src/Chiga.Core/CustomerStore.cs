namespace Chiga.Core;

/// <summary>
/// The customer book a route visits. A customer carries its own code, area,
/// kind, price tier and starting credit terms; the trip snapshots these and a
/// dated terms row may replace the limit later.
/// </summary>
public sealed class CustomerStore
{
    public const int CodeMaxLength = 24;
    public const int NameMaxLength = 160;
    public const int AreaMaxLength = 120;
    public const int PhoneMaxLength = 32;

    public static readonly IReadOnlyList<string> Types = new[]
    {
        "Retailer",
        "Distributor",
        "Institution",
    };

    public static readonly IReadOnlyList<string> Tiers = new[]
    {
        "Retail",
        "Distributor",
        "Institution",
    };

    private readonly ITenantSqlDatabase _db;
    private readonly Func<DateTimeOffset> _clock;

    public CustomerStore(ITenantSqlDatabase db, Func<DateTimeOffset>? clock = null)
    {
        _db = db ?? throw new ArgumentNullException(nameof(db));
        _clock = clock ?? (() => DateTimeOffset.UtcNow);
    }

    public CustomerListResponse List()
    {
        EnsureReady();
        var items = new List<CustomerResponse>();
        foreach (var row in _db.Exec(
                     "SELECT code, name, area, phone, type, tier, credit_limit_minor, " +
                     "credit_days, active, created_by, created_at " +
                     "FROM dispatch_customers ORDER BY code").Rows)
        {
            items.Add(ToResponse(row));
        }
        return new CustomerListResponse(
            items,
            items.Count,
            items.Sum(item => item.CreditLimitMinor));
    }

    public CustomerResponse? Get(string? code)
    {
        EnsureReady();
        var normalized = (code ?? string.Empty).Trim();
        if (normalized.Length == 0)
        {
            return null;
        }
        var rows = _db.Exec(
            "SELECT code, name, area, phone, type, tier, credit_limit_minor, " +
            "credit_days, active, created_by, created_at " +
            "FROM dispatch_customers WHERE code = ? COLLATE NOCASE",
            normalized).Rows;
        return rows.Count == 0 ? null : ToResponse(rows[0]);
    }

    public CustomerResponse Create(CustomerCreateRequest? request, string? actor)
    {
        EnsureReady();
        if (request is null)
        {
            throw new ConfigurationRefusalException(400, "Customer · unreadable");
        }

        var code = (request.Code ?? string.Empty).Trim();
        if (code.Length == 0)
        {
            throw new ConfigurationRefusalException(422, "Customer · code required");
        }
        if (code.Length > CodeMaxLength)
        {
            throw new ConfigurationRefusalException(422, "Customer · code too long");
        }
        if (Exists(code))
        {
            throw new ConfigurationRefusalException(409, "Customer · code exists");
        }

        var name = (request.Name ?? string.Empty).Trim();
        if (name.Length == 0)
        {
            throw new ConfigurationRefusalException(422, "Customer · name required");
        }
        if (name.Length > NameMaxLength)
        {
            throw new ConfigurationRefusalException(422, "Customer · name too long");
        }

        var area = (request.Area ?? string.Empty).Trim();
        if (area.Length == 0)
        {
            throw new ConfigurationRefusalException(422, "Customer · area required");
        }
        if (area.Length > AreaMaxLength)
        {
            throw new ConfigurationRefusalException(422, "Customer · area too long");
        }

        var phone = (request.Phone ?? string.Empty).Trim();
        if (phone.Length > PhoneMaxLength)
        {
            throw new ConfigurationRefusalException(422, "Customer · phone too long");
        }

        var type = NormalizeChoice(request.Type, Types);
        if (type is null)
        {
            throw new ConfigurationRefusalException(422, "Customer · type invalid");
        }

        var tier = NormalizeChoice(request.Tier, Tiers);
        if (tier is null)
        {
            throw new ConfigurationRefusalException(422, "Customer · tier invalid");
        }

        if (request.CreditLimitMinor is null)
        {
            throw new ConfigurationRefusalException(422, "Customer · credit limit required");
        }
        if (request.CreditLimitMinor < 0)
        {
            throw new ConfigurationRefusalException(422, "Customer · credit limit invalid");
        }

        if (request.CreditDays is null)
        {
            throw new ConfigurationRefusalException(422, "Customer · credit days required");
        }
        if (request.CreditDays < 0)
        {
            throw new ConfigurationRefusalException(422, "Customer · credit days invalid");
        }

        var createdBy = string.IsNullOrWhiteSpace(actor) ? "Owner" : actor.Trim();
        _db.Exec(
            "INSERT INTO dispatch_customers(" +
            "code, name, area, phone, type, tier, credit_limit_minor, credit_days, " +
            "active, created_by, created_at) VALUES (?, ?, ?, ?, ?, ?, ?, ?, 1, ?, ?)",
            code,
            name,
            area,
            phone.Length == 0 ? null : phone,
            type,
            tier,
            request.CreditLimitMinor.Value,
            request.CreditDays.Value,
            createdBy,
            Now());
        return Get(code)!;
    }

    private CustomerResponse ToResponse(TenantSqlRow row)
    {
        var code = row.GetString("code");
        return new CustomerResponse(
            code,
            row.GetString("name"),
            row.GetString("area"),
            NullIfBlank(row.GetNullableString("phone")),
            row.GetString("type"),
            row.GetString("tier"),
            row.GetInt64("credit_limit_minor"),
            (int)row.GetInt64("credit_days"),
            row.GetBool("active"),
            RouteNameFor(code),
            row.GetString("created_by"),
            row.GetString("created_at"));
    }

    private string? RouteNameFor(string customerCode)
    {
        var rows = _db.Exec(
            "SELECT r.name FROM dispatch_routes r WHERE EXISTS (" +
            "SELECT 1 FROM dispatch_route_stops s WHERE s.route_name = r.name " +
            "AND s.customer_code = ? COLLATE NOCASE) " +
            "ORDER BY r.name LIMIT 1",
            customerCode).Rows;
        return rows.Count == 0 ? null : rows[0].GetString("name");
    }

    private bool Exists(string code)
        => _db.Exec(
            "SELECT COUNT(*) AS n FROM dispatch_customers WHERE code = ? COLLATE NOCASE",
            code).Rows[0].GetInt64("n") > 0;

    private static string? NormalizeChoice(string? value, IReadOnlyList<string> choices)
    {
        var trimmed = (value ?? string.Empty).Trim();
        foreach (var choice in choices)
        {
            if (string.Equals(trimmed, choice, StringComparison.OrdinalIgnoreCase))
            {
                return choice;
            }
        }
        return null;
    }

    private void EnsureReady() => TenantMigrations.ApplyPending(_db, _clock);

    private string Now() => _clock().ToString("O");

    private static string? NullIfBlank(string? value)
        => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
