using System.Text.Json.Serialization;

namespace Chiga.Core;

public sealed class LoadOutStopRequest
{
    public int? Seq { get; set; }
    public string? CustomerCode { get; set; }
    public int? PlannedBags { get; set; }
    public int? CreditBags { get; set; }
    public int? CreditRequestBags { get; set; }
    public bool Offline { get; set; }
}

public sealed class LoadOutCreateRequest
{
    public string? TripNo { get; set; }
    public string? BusinessDate { get; set; }
    public string? RouteName { get; set; }
    public int? RouteVersion { get; set; }
    public string? ProductSku { get; set; }
    public List<LoadOutStopRequest>? Stops { get; set; }
}

public sealed record LoadOutBatchResponse(
    string BatchCode,
    string ExpiryDate,
    int Bags,
    long UnitCostMinor,
    string Currency);

public sealed record LoadOutCreditRequestResponse(
    string RequestNo,
    string TripNo,
    int StopSeq,
    string CustomerCode,
    string CustomerName,
    string BusinessDate,
    long LimitMinor,
    int AlreadyOnCreditBags,
    long AlreadyOnCreditMinor,
    int RequestedBags,
    long RequestedMinor,
    long LimitUsedAfterMinor,
    long OverLimitMinor,
    string Status,
    string Source,
    string CreatedBy,
    string CreatedAt);

public sealed record LoadOutStopResponse(
    int Sequence,
    string CustomerCode,
    string CustomerName,
    int PlannedBags,
    long UnitPriceMinor,
    long PlannedValueMinor,
    int CreditBags,
    long CreditMinor,
    int CashBags,
    long CashMinor,
    long CreditLimitMinor,
    int CreditDays,
    int CreditRequestBags,
    int BlockedBags,
    long BlockedMinor,
    long OverLimitMinor,
    long StillAvailableMinor,
    string GateStatus,
    string? PendingRequestNo,
    bool Offline);

public sealed record LoadOutCheckResponse(string Label, string Value, bool Holds);

public sealed record LoadOutResponse(
    string TripNo,
    string BusinessDate,
    string RouteName,
    int RouteVersion,
    string RiderCode,
    string RiderName,
    string VehiclePlate,
    string VehicleType,
    int VehicleCapacityBags,
    string Status,
    bool Confirmable,
    int PlannedBags,
    int CreditBags,
    long CreditMinor,
    int CashBags,
    long CashMinor,
    int BlockedBags,
    long BlockedMinor,
    long TotalValueMinor,
    string Currency,
    string CreatedBy,
    string CreatedAt,
    string? ConfirmedAt,
    string? ConfirmedBy,
    List<LoadOutStopResponse> Stops,
    List<LoadOutBatchResponse> Batches,
    List<LoadOutCreditRequestResponse> CreditRequests,
    List<LoadOutCheckResponse> Checks)
{
    public string UnitLabel { get; init; } = "bag";
    public int UnitsPerSellable { get; init; } = 1;
    public string CapacityUnit { get; init; } = "bags/hour";
}

public sealed record LoadOutListResponse(
    List<LoadOutResponse> Items,
    int Total,
    int PlannedBags,
    long CreditMinor,
    int PendingApproval);

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(LoadOutStopRequest))]
[JsonSerializable(typeof(LoadOutCreateRequest))]
[JsonSerializable(typeof(LoadOutBatchResponse))]
[JsonSerializable(typeof(LoadOutCreditRequestResponse))]
[JsonSerializable(typeof(LoadOutStopResponse))]
[JsonSerializable(typeof(LoadOutCheckResponse))]
[JsonSerializable(typeof(LoadOutResponse))]
[JsonSerializable(typeof(LoadOutListResponse))]
public partial class LoadOutJsonContext : JsonSerializerContext;
