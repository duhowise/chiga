using System.Globalization;

namespace Chiga.Core;

/// <summary>
/// A route's identity and its versioned configuration. Each version carries a
/// rider, a vehicle, an effective window and an ordered customer list. Editing
/// a route appends a version; past versions are never rewritten, so a trip
/// snapshot keeps the route it was loaded from.
/// </summary>
public sealed class RouteStore
{
    public const int NameMaxLength = 120;

    public static readonly IReadOnlyList<string> Weekdays = new[]
    {
        "monday",
        "tuesday",
        "wednesday",
        "thursday",
        "friday",
        "saturday",
        "sunday",
    };

    private readonly ITenantSqlDatabase _db;
    private readonly Func<DateTimeOffset> _clock;

    public RouteStore(ITenantSqlDatabase db, Func<DateTimeOffset>? clock = null)
    {
        _db = db ?? throw new ArgumentNullException(nameof(db));
        _clock = clock ?? (() => DateTimeOffset.UtcNow);
    }

    public RouteListResponse List()
    {
        EnsureReady();
        var items = new List<RouteResponse>();
        foreach (var row in _db.Exec(
                     "SELECT name, weekday, active FROM dispatch_routes ORDER BY name").Rows)
        {
            items.Add(ReadRoute(row));
        }

        var latest = items
            .Select(route => route.Versions.FirstOrDefault())
            .Where(version => version is not null)
            .Select(version => version!)
            .ToList();
        return new RouteListResponse(
            items,
            items.Count,
            latest.Sum(version => version.Stops.Count),
            latest.Select(version => version.VehiclePlate)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .Count(),
            latest.Sum(version => version.Stops.Sum(stop => stop.DefaultBags)));
    }

    public RouteResponse? Get(string? name)
    {
        EnsureReady();
        var normalized = (name ?? string.Empty).Trim();
        if (normalized.Length == 0)
        {
            return null;
        }
        var rows = _db.Exec(
            "SELECT name, weekday, active FROM dispatch_routes WHERE name = ? COLLATE NOCASE",
            normalized).Rows;
        return rows.Count == 0 ? null : ReadRoute(rows[0]);
    }

    public RouteResponse Create(RouteCreateRequest? request, string? actor)
    {
        EnsureReady();
        if (request is null)
        {
            throw new ConfigurationRefusalException(400, "Route · unreadable");
        }

        var name = (request.Name ?? string.Empty).Trim();
        if (name.Length == 0)
        {
            throw new ConfigurationRefusalException(422, "Route · name required");
        }
        if (name.Length > NameMaxLength)
        {
            throw new ConfigurationRefusalException(422, "Route · name too long");
        }
        if (Exists(name))
        {
            throw new ConfigurationRefusalException(409, "Route · name exists");
        }

        var weekday = NormalizeWeekday(request.Weekday);
        var version = ValidateVersion(
            request.RiderCode,
            request.VehiclePlate,
            request.EffectiveFrom,
            request.EffectiveTo,
            request.Stops);

        var createdBy = string.IsNullOrWhiteSpace(actor) ? "Owner" : actor.Trim();
        var now = Now();
        _db.Exec(
            "INSERT INTO dispatch_routes(name, weekday, active, created_by, created_at) " +
            "VALUES (?, ?, 1, ?, ?)",
            name,
            weekday,
            createdBy,
            now);
        InsertVersion(name, 1, version, createdBy, now);
        return Get(name)!;
    }

    public RouteResponse AddVersion(string? name, RouteVersionCreateRequest? request, string? actor)
    {
        EnsureReady();
        if (request is null)
        {
            throw new ConfigurationRefusalException(400, "Route · unreadable");
        }

        var routeName = (name ?? string.Empty).Trim();
        var routeRows = routeName.Length == 0
            ? new List<TenantSqlRow>()
            : _db.Exec(
                "SELECT name FROM dispatch_routes WHERE name = ? COLLATE NOCASE",
                routeName).Rows;
        if (routeRows.Count == 0)
        {
            throw new ConfigurationRefusalException(404, "Route · not found");
        }
        routeName = routeRows[0].GetString("name");

        var version = ValidateVersion(
            request.RiderCode,
            request.VehiclePlate,
            request.EffectiveFrom,
            request.EffectiveTo,
            request.Stops);

        var latestRows = _db.Exec(
            "SELECT version, effective_from, effective_to FROM dispatch_route_versions " +
            "WHERE route_name = ? COLLATE NOCASE ORDER BY version DESC LIMIT 1",
            routeName).Rows;
        var nextVersion = 1;
        if (latestRows.Count > 0)
        {
            var latest = latestRows[0];
            nextVersion = (int)latest.GetInt64("version") + 1;
            var latestFrom = latest.GetString("effective_from");
            var latestTo = NullIfBlank(latest.GetNullableString("effective_to"));
            if (string.CompareOrdinal(version.EffectiveFrom, latestFrom) <= 0)
            {
                throw new ConfigurationRefusalException(422, "Route · version window invalid");
            }
            if (latestTo is not null
                && string.CompareOrdinal(version.EffectiveFrom, latestTo) <= 0)
            {
                throw new ConfigurationRefusalException(422, "Route · version overlaps");
            }
            if (latestTo is null)
            {
                var closed = DateOnly.ParseExact(
                        version.EffectiveFrom,
                        "yyyy-MM-dd",
                        CultureInfo.InvariantCulture)
                    .AddDays(-1)
                    .ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
                _db.Exec(
                    "UPDATE dispatch_route_versions SET effective_to = ? " +
                    "WHERE route_name = ? COLLATE NOCASE AND version = ?",
                    closed,
                    routeName,
                    latest.GetInt64("version"));
            }
        }

        var createdBy = string.IsNullOrWhiteSpace(actor) ? "Owner" : actor.Trim();
        InsertVersion(routeName, nextVersion, version, createdBy, Now());
        return Get(routeName)!;
    }

    private RouteResponse ReadRoute(TenantSqlRow row)
    {
        var name = row.GetString("name");
        var versions = new List<RouteVersionResponse>();
        foreach (var versionRow in _db.Exec(
                     "SELECT v.version, v.rider_code, r.name AS rider_name, v.vehicle_plate, " +
                     "vh.type AS vehicle_type, v.effective_from, v.effective_to, " +
                     "v.created_by, v.created_at " +
                     "FROM dispatch_route_versions v " +
                     "LEFT JOIN dispatch_riders r ON r.code = v.rider_code COLLATE NOCASE " +
                     "LEFT JOIN dispatch_vehicles vh ON vh.plate = v.vehicle_plate COLLATE NOCASE " +
                     "WHERE v.route_name = ? COLLATE NOCASE ORDER BY v.version DESC",
                     name).Rows)
        {
            var versionNumber = (int)versionRow.GetInt64("version");
            var stops = new List<RouteStopResponse>();
            foreach (var stopRow in _db.Exec(
                         "SELECT s.seq, s.customer_code, c.name AS customer_name, s.default_bags " +
                         "FROM dispatch_route_stops s " +
                         "LEFT JOIN dispatch_customers c ON c.code = s.customer_code COLLATE NOCASE " +
                         "WHERE s.route_name = ? COLLATE NOCASE AND s.version = ? " +
                         "ORDER BY s.seq",
                         name,
                         versionNumber).Rows)
            {
                var customerCode = stopRow.GetString("customer_code");
                stops.Add(new RouteStopResponse(
                    (int)stopRow.GetInt64("seq"),
                    customerCode,
                    NullIfBlank(stopRow.GetNullableString("customer_name")) ?? customerCode,
                    (int)stopRow.GetInt64("default_bags")));
            }

            versions.Add(new RouteVersionResponse(
                versionNumber,
                versionRow.GetString("rider_code"),
                NullIfBlank(versionRow.GetNullableString("rider_name"))
                    ?? versionRow.GetString("rider_code"),
                versionRow.GetString("vehicle_plate"),
                NullIfBlank(versionRow.GetNullableString("vehicle_type")) ?? string.Empty,
                versionRow.GetString("effective_from"),
                NullIfBlank(versionRow.GetNullableString("effective_to")),
                stops,
                versionRow.GetString("created_by"),
                versionRow.GetString("created_at")));
        }

        return new RouteResponse(
            name,
            row.GetString("weekday"),
            row.GetBool("active"),
            versions);
    }

    private ValidatedVersion ValidateVersion(
        string? riderCode,
        string? vehiclePlate,
        string? effectiveFrom,
        string? effectiveTo,
        List<RouteStopRequest>? stops)
    {
        var rider = (riderCode ?? string.Empty).Trim();
        if (rider.Length == 0)
        {
            throw new ConfigurationRefusalException(422, "Route · rider required");
        }
        var riderRows = _db.Exec(
            "SELECT code, active FROM dispatch_riders WHERE code = ? COLLATE NOCASE",
            rider).Rows;
        if (riderRows.Count == 0)
        {
            throw new ConfigurationRefusalException(404, "Route · rider not found");
        }
        if (!riderRows[0].GetBool("active"))
        {
            throw new ConfigurationRefusalException(422, "Route · rider inactive");
        }
        rider = riderRows[0].GetString("code");

        var plate = (vehiclePlate ?? string.Empty).Trim();
        if (plate.Length == 0)
        {
            throw new ConfigurationRefusalException(422, "Route · vehicle required");
        }
        var vehicleRows = _db.Exec(
            "SELECT plate, active FROM dispatch_vehicles WHERE plate = ? COLLATE NOCASE",
            plate).Rows;
        if (vehicleRows.Count == 0)
        {
            throw new ConfigurationRefusalException(404, "Route · vehicle not found");
        }
        if (!vehicleRows[0].GetBool("active"))
        {
            throw new ConfigurationRefusalException(422, "Route · vehicle inactive");
        }
        plate = vehicleRows[0].GetString("plate");

        var from = NormalizeDate(effectiveFrom, "Route · effective from invalid");
        string? to = null;
        if (!string.IsNullOrWhiteSpace(effectiveTo))
        {
            to = NormalizeDate(effectiveTo, "Route · effective to invalid");
            if (string.CompareOrdinal(to, from) < 0)
            {
                throw new ConfigurationRefusalException(422, "Route · window invalid");
            }
        }

        if (stops is null || stops.Count == 0)
        {
            throw new ConfigurationRefusalException(422, "Route · stops required");
        }

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var validatedStops = new List<ValidatedStop>(stops.Count);
        foreach (var stop in stops)
        {
            if (stop is null)
            {
                throw new ConfigurationRefusalException(422, "Route · stop required");
            }
            var customerCode = (stop.CustomerCode ?? string.Empty).Trim();
            if (customerCode.Length == 0)
            {
                throw new ConfigurationRefusalException(422, "Route · stop customer required");
            }
            var customerRows = _db.Exec(
                "SELECT code, active FROM dispatch_customers WHERE code = ? COLLATE NOCASE",
                customerCode).Rows;
            if (customerRows.Count == 0)
            {
                throw new ConfigurationRefusalException(404, "Route · customer not found");
            }
            if (!customerRows[0].GetBool("active"))
            {
                throw new ConfigurationRefusalException(422, "Route · customer inactive");
            }
            if (stop.DefaultBags < 0)
            {
                throw new ConfigurationRefusalException(422, "Route · stop bags invalid");
            }
            var canonical = customerRows[0].GetString("code");
            if (!seen.Add(canonical))
            {
                throw new ConfigurationRefusalException(422, "Route · stop duplicate");
            }
            validatedStops.Add(new ValidatedStop(canonical, stop.DefaultBags));
        }

        return new ValidatedVersion(rider, plate, from, to, validatedStops);
    }

    private void InsertVersion(
        string routeName,
        int version,
        ValidatedVersion validated,
        string createdBy,
        string now)
    {
        _db.Exec(
            "INSERT INTO dispatch_route_versions(" +
            "route_name, version, rider_code, vehicle_plate, effective_from, effective_to, " +
            "created_by, created_at) VALUES (?, ?, ?, ?, ?, ?, ?, ?)",
            routeName,
            version,
            validated.RiderCode,
            validated.VehiclePlate,
            validated.EffectiveFrom,
            validated.EffectiveTo,
            createdBy,
            now);
        for (var index = 0; index < validated.Stops.Count; index++)
        {
            var stop = validated.Stops[index];
            _db.Exec(
                "INSERT INTO dispatch_route_stops(" +
                "route_name, version, seq, customer_code, default_bags) " +
                "VALUES (?, ?, ?, ?, ?)",
                routeName,
                version,
                index + 1,
                stop.CustomerCode,
                stop.DefaultBags);
        }
    }

    private bool Exists(string name)
        => _db.Exec(
            "SELECT COUNT(*) AS n FROM dispatch_routes WHERE name = ? COLLATE NOCASE",
            name).Rows[0].GetInt64("n") > 0;

    private static string NormalizeWeekday(string? value)
    {
        var normalized = (value ?? string.Empty).Trim().ToLowerInvariant();
        if (normalized.Length == 0)
        {
            throw new ConfigurationRefusalException(422, "Route · weekday required");
        }
        if (!Weekdays.Contains(normalized, StringComparer.Ordinal))
        {
            throw new ConfigurationRefusalException(422, "Route · weekday invalid");
        }
        return normalized;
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

    private void EnsureReady() => TenantMigrations.ApplyPending(_db, _clock);

    private string Now() => _clock().ToString("O");

    private static string? NullIfBlank(string? value)
        => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private sealed record ValidatedStop(string CustomerCode, int DefaultBags);

    private sealed record ValidatedVersion(
        string RiderCode,
        string VehiclePlate,
        string EffectiveFrom,
        string? EffectiveTo,
        List<ValidatedStop> Stops);
}
