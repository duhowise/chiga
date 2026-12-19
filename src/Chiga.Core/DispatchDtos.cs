using System.Text.Json.Serialization;

namespace Chiga.Core;

// Customers ------------------------------------------------------------------

public sealed record CustomerResponse(
    string Code,
    string Name,
    string Area,
    string? Phone,
    string Type,
    string Tier,
    long CreditLimitMinor,
    int CreditDays,
    bool Active,
    string? RouteName,
    string CreatedBy,
    string CreatedAt);

public sealed record CustomerListResponse(
    List<CustomerResponse> Items,
    int Total,
    long LimitsMinor);

public sealed class CustomerCreateRequest
{
    public string? Code { get; set; }
    public string? Name { get; set; }
    public string? Area { get; set; }
    public string? Phone { get; set; }
    public string? Type { get; set; }
    public string? Tier { get; set; }
    public long? CreditLimitMinor { get; set; }
    public int? CreditDays { get; set; }
}

// Vehicles -------------------------------------------------------------------

public sealed record VehicleResponse(
    string Plate,
    string Type,
    int CapacityBags,
    bool Active,
    string CreatedBy,
    string CreatedAt);

public sealed record VehicleListResponse(
    List<VehicleResponse> Items,
    int Total,
    int Active);

public sealed class VehicleCreateRequest
{
    public string? Plate { get; set; }
    public string? Type { get; set; }
    public int? CapacityBags { get; set; }
}

// Riders ---------------------------------------------------------------------

public sealed record RiderResponse(
    string Code,
    string Name,
    string Phone,
    string? AccountLogin,
    bool Active,
    string? InactiveReason,
    int Trips,
    long OpenVarianceMinor,
    string CreatedBy,
    string CreatedAt);

public sealed record RiderListResponse(
    List<RiderResponse> Items,
    int Total,
    int Trips,
    long OpenVarianceMinor,
    int Active);

public sealed class RiderCreateRequest
{
    public string? Code { get; set; }
    public string? Name { get; set; }
    public string? Phone { get; set; }
    public string? AccountLogin { get; set; }
}

public sealed class RiderUpdateRequest
{
    public string? Name { get; set; }
    public string? Phone { get; set; }
}

public sealed class RiderAccountRequest
{
    public string? AccountLogin { get; set; }
}

public sealed class RiderActiveRequest
{
    public bool Active { get; set; }
    public string? Reason { get; set; }
}

// Routes and ordered stops ---------------------------------------------------

public sealed record RouteStopResponse(
    int Sequence,
    string CustomerCode,
    string CustomerName,
    int DefaultBags);

public sealed record RouteVersionResponse(
    int Version,
    string RiderCode,
    string RiderName,
    string VehiclePlate,
    string VehicleType,
    string EffectiveFrom,
    string? EffectiveTo,
    List<RouteStopResponse> Stops,
    string CreatedBy,
    string CreatedAt);

public sealed record RouteResponse(
    string Name,
    string Weekday,
    bool Active,
    List<RouteVersionResponse> Versions);

public sealed record RouteListResponse(
    List<RouteResponse> Items,
    int Total,
    int Stops,
    int Vehicles,
    int PlannedBags);

public sealed class RouteStopRequest
{
    public string? CustomerCode { get; set; }
    public int DefaultBags { get; set; }
}

public sealed class RouteCreateRequest
{
    public string? Name { get; set; }
    public string? Weekday { get; set; }
    public string? RiderCode { get; set; }
    public string? VehiclePlate { get; set; }
    public string? EffectiveFrom { get; set; }
    public string? EffectiveTo { get; set; }
    public List<RouteStopRequest>? Stops { get; set; }
}

public sealed class RouteVersionCreateRequest
{
    public string? RiderCode { get; set; }
    public string? VehiclePlate { get; set; }
    public string? EffectiveFrom { get; set; }
    public string? EffectiveTo { get; set; }
    public List<RouteStopRequest>? Stops { get; set; }
}

// Trip snapshots (consumed by W3 load-out) -----------------------------------

public sealed record TripSnapshotStopResponse(
    int Sequence,
    string CustomerCode,
    string CustomerName,
    int DefaultBags);

public sealed record TripSnapshotResponse(
    string TripNo,
    string BusinessDate,
    string RouteName,
    int RouteVersion,
    string RiderCode,
    string RiderName,
    string VehiclePlate,
    string VehicleType,
    int VehicleCapacityBags,
    List<TripSnapshotStopResponse> Stops,
    string CreatedAt);

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(CustomerResponse))]
[JsonSerializable(typeof(CustomerListResponse))]
[JsonSerializable(typeof(CustomerCreateRequest))]
[JsonSerializable(typeof(VehicleResponse))]
[JsonSerializable(typeof(VehicleListResponse))]
[JsonSerializable(typeof(VehicleCreateRequest))]
[JsonSerializable(typeof(RiderResponse))]
[JsonSerializable(typeof(RiderListResponse))]
[JsonSerializable(typeof(RiderCreateRequest))]
[JsonSerializable(typeof(RiderUpdateRequest))]
[JsonSerializable(typeof(RiderAccountRequest))]
[JsonSerializable(typeof(RiderActiveRequest))]
[JsonSerializable(typeof(RouteStopResponse))]
[JsonSerializable(typeof(RouteVersionResponse))]
[JsonSerializable(typeof(RouteResponse))]
[JsonSerializable(typeof(RouteListResponse))]
[JsonSerializable(typeof(RouteStopRequest))]
[JsonSerializable(typeof(RouteCreateRequest))]
[JsonSerializable(typeof(RouteVersionCreateRequest))]
[JsonSerializable(typeof(TripSnapshotStopResponse))]
[JsonSerializable(typeof(TripSnapshotResponse))]
public partial class DispatchJsonContext : JsonSerializerContext;
