using System.Globalization;

namespace Chiga.Core;

/// <summary>
/// A trip's immutable snapshot of the route version, rider and vehicle it was
/// planned from. The snapshot copies names and vehicle capacity, so later route
/// versions or rider corrections never rewrite a past trip.
/// </summary>
public sealed class TripSnapshotStore
{
    public const int TripNoMaxLength = 64;

    private readonly ITenantSqlDatabase _db;
    private readonly Func<DateTimeOffset> _clock;

    public TripSnapshotStore(ITenantSqlDatabase db, Func<DateTimeOffset>? clock = null)
    {
        _db = db ?? throw new ArgumentNullException(nameof(db));
        _clock = clock ?? (() => DateTimeOffset.UtcNow);
    }

    public TripSnapshotResponse? Get(string? tripNo)
    {
        EnsureReady();
        var normalized = (tripNo ?? string.Empty).Trim();
        if (normalized.Length == 0)
        {
            return null;
        }
        var rows = _db.Exec(
            "SELECT trip_no, business_date, route_name, route_version, rider_code, " +
            "rider_name, vehicle_plate, vehicle_type, vehicle_capacity_bags, created_at " +
            "FROM dispatch_trip_snapshots WHERE trip_no = ? COLLATE NOCASE",
            normalized).Rows;
        if (rows.Count == 0)
        {
            return null;
        }
        var row = rows[0];
        var canonicalTripNo = row.GetString("trip_no");
        var stops = new List<TripSnapshotStopResponse>();
        foreach (var stopRow in _db.Exec(
                     "SELECT seq, customer_code, customer_name, default_bags " +
                     "FROM dispatch_trip_snapshot_stops WHERE trip_no = ? COLLATE NOCASE " +
                     "ORDER BY seq",
                     canonicalTripNo).Rows)
        {
            stops.Add(new TripSnapshotStopResponse(
                (int)stopRow.GetInt64("seq"),
                stopRow.GetString("customer_code"),
                stopRow.GetString("customer_name"),
                (int)stopRow.GetInt64("default_bags")));
        }
        return new TripSnapshotResponse(
            canonicalTripNo,
            row.GetString("business_date"),
            row.GetString("route_name"),
            (int)row.GetInt64("route_version"),
            row.GetString("rider_code"),
            row.GetString("rider_name"),
            row.GetString("vehicle_plate"),
            row.GetString("vehicle_type"),
            (int)row.GetInt64("vehicle_capacity_bags"),
            stops,
            row.GetString("created_at"));
    }

    public TripSnapshotResponse Capture(
        string? tripNo,
        string? businessDate,
        string? routeName,
        int? version = null)
    {
        EnsureReady();
        var normalizedTrip = (tripNo ?? string.Empty).Trim();
        if (normalizedTrip.Length == 0)
        {
            throw new ConfigurationRefusalException(422, "Trip snapshot · trip required");
        }
        if (normalizedTrip.Length > TripNoMaxLength)
        {
            throw new ConfigurationRefusalException(422, "Trip snapshot · trip too long");
        }
        var date = NormalizeDate(businessDate);
        var normalizedRoute = (routeName ?? string.Empty).Trim();
        if (normalizedRoute.Length == 0)
        {
            throw new ConfigurationRefusalException(422, "Trip snapshot · route required");
        }
        if (ExistsTrip(normalizedTrip))
        {
            throw new ConfigurationRefusalException(409, "Trip snapshot · exists");
        }

        var routeRows = _db.Exec(
            "SELECT name FROM dispatch_routes WHERE name = ? COLLATE NOCASE",
            normalizedRoute).Rows;
        if (routeRows.Count == 0)
        {
            throw new ConfigurationRefusalException(404, "Trip snapshot · route not found");
        }
        var canonicalRoute = routeRows[0].GetString("name");
        var versionNumber = version ?? LatestVersion(canonicalRoute);
        if (versionNumber is null)
        {
            throw new ConfigurationRefusalException(404, "Trip snapshot · route version not found");
        }

        var versionRows = _db.Exec(
            "SELECT v.route_name, v.version, v.rider_code, r.name AS rider_name, " +
            "v.vehicle_plate, vh.type AS vehicle_type, vh.capacity_bags AS vehicle_capacity_bags " +
            "FROM dispatch_route_versions v " +
            "LEFT JOIN dispatch_riders r ON r.code = v.rider_code COLLATE NOCASE " +
            "LEFT JOIN dispatch_vehicles vh ON vh.plate = v.vehicle_plate COLLATE NOCASE " +
            "WHERE v.route_name = ? COLLATE NOCASE AND v.version = ?",
            canonicalRoute,
            versionNumber.Value).Rows;
        if (versionRows.Count == 0)
        {
            throw new ConfigurationRefusalException(404, "Trip snapshot · route version not found");
        }
        var versionRow = versionRows[0];
        var riderCode = versionRow.GetString("rider_code");
        var riderName = NullIfBlank(versionRow.GetNullableString("rider_name")) ?? riderCode;
        var vehiclePlate = versionRow.GetString("vehicle_plate");
        var vehicleType = NullIfBlank(versionRow.GetNullableString("vehicle_type")) ?? string.Empty;
        var capacityRaw = versionRow.Get("vehicle_capacity_bags");
        var capacity = capacityRaw is null ? 0 : (int)versionRow.GetInt64("vehicle_capacity_bags");

        var stops = new List<TripSnapshotStopResponse>();
        foreach (var stopRow in _db.Exec(
                     "SELECT s.seq, s.customer_code, c.name AS customer_name, s.default_bags " +
                     "FROM dispatch_route_stops s " +
                     "LEFT JOIN dispatch_customers c ON c.code = s.customer_code COLLATE NOCASE " +
                     "WHERE s.route_name = ? COLLATE NOCASE AND s.version = ? ORDER BY s.seq",
                     canonicalRoute,
                     versionNumber.Value).Rows)
        {
            var customerCode = stopRow.GetString("customer_code");
            stops.Add(new TripSnapshotStopResponse(
                (int)stopRow.GetInt64("seq"),
                customerCode,
                NullIfBlank(stopRow.GetNullableString("customer_name")) ?? customerCode,
                (int)stopRow.GetInt64("default_bags")));
        }

        var now = Now();
        _db.Exec(
            "INSERT INTO dispatch_trip_snapshots(" +
            "trip_no, business_date, route_name, route_version, rider_code, rider_name, " +
            "vehicle_plate, vehicle_type, vehicle_capacity_bags, created_at) " +
            "VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?)",
            normalizedTrip,
            date,
            canonicalRoute,
            versionNumber.Value,
            riderCode,
            riderName,
            vehiclePlate,
            vehicleType,
            capacity,
            now);
        foreach (var stop in stops)
        {
            _db.Exec(
                "INSERT INTO dispatch_trip_snapshot_stops(" +
                "trip_no, seq, customer_code, customer_name, default_bags) " +
                "VALUES (?, ?, ?, ?, ?)",
                normalizedTrip,
                stop.Sequence,
                stop.CustomerCode,
                stop.CustomerName,
                stop.DefaultBags);
        }
        return Get(normalizedTrip)!;
    }

    private int? LatestVersion(string routeName)
    {
        var rows = _db.Exec(
            "SELECT MAX(version) AS latest FROM dispatch_route_versions " +
            "WHERE route_name = ? COLLATE NOCASE",
            routeName).Rows;
        if (rows.Count == 0 || rows[0].Get("latest") is null)
        {
            return null;
        }
        return (int)rows[0].GetInt64("latest");
    }

    private bool ExistsTrip(string tripNo)
        => _db.Exec(
            "SELECT COUNT(*) AS n FROM dispatch_trip_snapshots WHERE trip_no = ? COLLATE NOCASE",
            tripNo).Rows[0].GetInt64("n") > 0;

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
            throw new ConfigurationRefusalException(422, "Trip snapshot · date invalid");
        }
        return parsed.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
    }

    private void EnsureReady() => TenantMigrations.ApplyPending(_db, _clock);

    private string Now() => _clock().ToString("O");

    private static string? NullIfBlank(string? value)
        => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
