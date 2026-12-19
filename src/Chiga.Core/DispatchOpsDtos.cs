using System.Text.Json.Serialization;

namespace Chiga.Core;

public sealed record DispatchOpsCheckResponse(string Label, string Value, bool Holds);

public sealed record DailyDispatchTripResponse(
    string TripNo,
    string Rider,
    string Vehicle,
    string RouteName,
    int RouteVersion,
    string Status,
    long StopsPlanned,
    long StopsServed,
    long StopsSkipped,
    long Loaded,
    long Delivered,
    long Returned,
    long ValueLoadedMinor,
    long CashMinor,
    long MomoMinor,
    long CreditMinor,
    long VarianceMinor);

public sealed record DailyDispatchResponse(
    string BusinessDate,
    long Trips,
    long VehiclesActive,
    long StopsPlanned,
    long StopsServed,
    long StopsSkipped,
    long BagsLoaded,
    long BagsDelivered,
    long BagsReturned,
    long ValueLoadedMinor,
    long CashMinor,
    long MomoMinor,
    long CreditMinor,
    long VarianceMinor,
    List<DailyDispatchTripResponse> Rows,
    List<DispatchOpsCheckResponse> Checks);

public sealed record DeliveryListRowResponse(
    int Sequence,
    string CustomerCode,
    string CustomerName,
    string RouteName,
    string TripNo,
    string VehiclePlate,
    string RiderName,
    string OccurredOn,
    int Bags,
    string? Documents);

public sealed record DeliveryListTotalsResponse(
    int Customers,
    int Trips,
    int Vehicles,
    int Bags,
    int Documents);

public sealed record DeliveryListResponse(
    string BatchCode,
    string RunNo,
    string ProductName,
    string ExpiryDate,
    int DeliveredBags,
    int Customers,
    string? RecallNo,
    string Purpose,
    string GeneratedAt,
    string GeneratedBy,
    List<DeliveryListRowResponse> Rows,
    DeliveryListTotalsResponse Totals,
    List<DispatchOpsCheckResponse> Checks);

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(DispatchOpsCheckResponse))]
[JsonSerializable(typeof(DailyDispatchTripResponse))]
[JsonSerializable(typeof(DailyDispatchResponse))]
[JsonSerializable(typeof(DeliveryListRowResponse))]
[JsonSerializable(typeof(DeliveryListTotalsResponse))]
[JsonSerializable(typeof(DeliveryListResponse))]
public partial class DispatchOpsJsonContext : JsonSerializerContext;
