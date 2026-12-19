namespace Chiga.Core;

/// <summary>
/// The fleet the shop can put on a route. The plate is the shop's key; a trip
/// snapshots plate, type and capacity at load-out so editing the master never
/// rewrites a past trip.
/// </summary>
public sealed class VehicleStore
{
    public const int PlateMaxLength = 32;
    public const int TypeMaxLength = 40;

    private readonly ITenantSqlDatabase _db;
    private readonly Func<DateTimeOffset> _clock;

    public VehicleStore(ITenantSqlDatabase db, Func<DateTimeOffset>? clock = null)
    {
        _db = db ?? throw new ArgumentNullException(nameof(db));
        _clock = clock ?? (() => DateTimeOffset.UtcNow);
    }

    public VehicleListResponse List()
    {
        EnsureReady();
        var items = new List<VehicleResponse>();
        foreach (var row in _db.Exec(
                     "SELECT plate, type, capacity_bags, active, created_by, created_at " +
                     "FROM dispatch_vehicles ORDER BY plate").Rows)
        {
            items.Add(ToResponse(row));
        }
        return new VehicleListResponse(
            items,
            items.Count,
            items.Count(item => item.Active));
    }

    public VehicleResponse? Get(string? plate)
    {
        EnsureReady();
        var normalized = (plate ?? string.Empty).Trim();
        if (normalized.Length == 0)
        {
            return null;
        }
        var rows = _db.Exec(
            "SELECT plate, type, capacity_bags, active, created_by, created_at " +
            "FROM dispatch_vehicles WHERE plate = ? COLLATE NOCASE",
            normalized).Rows;
        return rows.Count == 0 ? null : ToResponse(rows[0]);
    }

    public VehicleResponse Create(VehicleCreateRequest? request, string? actor)
    {
        EnsureReady();
        if (request is null)
        {
            throw new ConfigurationRefusalException(400, "Vehicle · unreadable");
        }

        var plate = (request.Plate ?? string.Empty).Trim();
        if (plate.Length == 0)
        {
            throw new ConfigurationRefusalException(422, "Vehicle · plate required");
        }
        if (plate.Length > PlateMaxLength)
        {
            throw new ConfigurationRefusalException(422, "Vehicle · plate too long");
        }
        if (Exists(plate))
        {
            throw new ConfigurationRefusalException(409, "Vehicle · plate exists");
        }

        var type = (request.Type ?? string.Empty).Trim();
        if (type.Length == 0)
        {
            throw new ConfigurationRefusalException(422, "Vehicle · type required");
        }
        if (type.Length > TypeMaxLength)
        {
            throw new ConfigurationRefusalException(422, "Vehicle · type too long");
        }

        if (request.CapacityBags is null or <= 0)
        {
            throw new ConfigurationRefusalException(422, "Vehicle · capacity invalid");
        }

        var createdBy = string.IsNullOrWhiteSpace(actor) ? "Owner" : actor.Trim();
        _db.Exec(
            "INSERT INTO dispatch_vehicles(" +
            "plate, type, capacity_bags, active, created_by, created_at) " +
            "VALUES (?, ?, ?, 1, ?, ?)",
            plate,
            type,
            request.CapacityBags.Value,
            createdBy,
            Now());
        return Get(plate)!;
    }

    private static VehicleResponse ToResponse(TenantSqlRow row)
        => new(
            row.GetString("plate"),
            row.GetString("type"),
            (int)row.GetInt64("capacity_bags"),
            row.GetBool("active"),
            row.GetString("created_by"),
            row.GetString("created_at"));

    private bool Exists(string plate)
        => _db.Exec(
            "SELECT COUNT(*) AS n FROM dispatch_vehicles WHERE plate = ? COLLATE NOCASE",
            plate).Rows[0].GetInt64("n") > 0;

    private void EnsureReady() => TenantMigrations.ApplyPending(_db, _clock);

    private string Now() => _clock().ToString("O");
}
