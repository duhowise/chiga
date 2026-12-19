using System.Text.Json.Serialization;

namespace Chiga.Core;

public sealed record RiderTripMoneyResponse(
    long CashMinor,
    string CashLabel,
    long MomoMinor,
    string MomoLabel,
    long CreditMinor,
    string CreditLabel);

public sealed record RiderTodayStopResponse(
    string StopId,
    int Sequence,
    string CustomerCode,
    string CustomerName,
    int PlannedBags,
    long UnitPriceMinor,
    string UnitPriceLabel,
    long PlannedValueMinor,
    string PlannedValueLabel,
    long CreditLimitMinor,
    string CreditLimitLabel,
    long CreditAvailableMinor,
    string CreditAvailableLabel,
    string Status,
    string StatusLabel,
    int RecordedBags,
    string PaymentMode,
    string PaymentModeLabel,
    long RecordedValueMinor,
    string RecordedValueLabel,
    string RecordedLabel,
    int PendingBags,
    long PendingValueMinor,
    string PendingValueLabel,
    string PendingLabel,
    string? PendingRequestNo,
    bool CountedAsServed,
    string? Reason);

public sealed record RiderTodayResponse(
    string BusinessDate,
    string DateLabel,
    string ShopName,
    string RiderCode,
    string RiderName,
    string VehiclePlate,
    string TripNo,
    string RouteName,
    string RouteCode,
    string HeaderLabel,
    string TripStatus,
    bool TripOpen,
    string AsOf,
    string AsOfLabel,
    int StopCount,
    int RecordedCount,
    int SkippedCount,
    int PendingCount,
    string ProgressLabel,
    List<RiderTodayStopResponse> Stops,
    List<string> SkipReasons,
    RiderTripMoneyResponse Money);

public sealed record RiderStopCaptureRequest(
    string? ClientEventId,
    string? DeviceId,
    int? LocalSeq,
    string? OccurredAt,
    string? Kind,
    string? PaymentMode,
    int? Bags,
    string? Reason,
    string? Note);

public sealed record RiderStopCaptureResponse(
    bool Accepted,
    bool Duplicate,
    bool Pending,
    string ResultCode,
    string ResultLabel,
    string ClientEventId,
    string TripNo,
    string StopId,
    int Sequence,
    string CustomerCode,
    string CustomerName,
    string Status,
    string StatusLabel,
    int Bags,
    string PaymentMode,
    long AmountMinor,
    string AmountLabel,
    string? Reason,
    string? PendingRequestNo,
    string? Message,
    RiderTodayResponse Today);

public sealed record RiderDeviceResponse(
    string DeviceId,
    string RiderCode,
    string RiderName,
    string Label,
    string Platform,
    string AppVersion,
    string Status,
    string StateLabel,
    bool WipeRequested,
    string? LastSeenAt,
    string LastSeenLabel,
    string? RevokedAt,
    string? WipedAt);

public sealed record RiderDeviceListResponse(
    List<RiderDeviceResponse> Items,
    int Total,
    int Active,
    int Revoked,
    int Wiped);

public sealed class RiderDeviceRegisterRequest
{
    public string? DeviceId { get; set; }
    public string? Label { get; set; }
    public string? Platform { get; set; }
    public string? AppVersion { get; set; }
}

public sealed class RiderDeviceRevokeRequest
{
    public bool? Wipe { get; set; }
}

public sealed class RiderSyncEventRequest
{
    public string? StopId { get; set; }
    public string? ClientEventId { get; set; }
    public string? DeviceId { get; set; }
    public int? LocalSeq { get; set; }
    public string? OccurredAt { get; set; }
    public string? Kind { get; set; }
    public string? PaymentMode { get; set; }
    public int? Bags { get; set; }
    public string? Reason { get; set; }
    public string? Note { get; set; }
}

public sealed class RiderSyncRequest
{
    public string? ClientVersion { get; set; }
    public string? DeviceId { get; set; }
    public string? DeviceLabel { get; set; }
    public string? Platform { get; set; }
    public string? AppVersion { get; set; }
    public List<RiderSyncEventRequest>? Events { get; set; }
}

public sealed record RiderSyncEventResultResponse(
    string StopId,
    string ClientEventId,
    int Sequence,
    string CustomerCode,
    string CustomerName,
    bool Accepted,
    bool Duplicate,
    bool Pending,
    bool Conflict,
    bool Refused,
    string ResultCode,
    string ResultLabel,
    int Bags,
    string PaymentMode,
    long AmountMinor,
    string AmountLabel,
    string? Reason,
    string? PendingRequestNo,
    string? Message,
    string? WinnerDeviceId,
    string? WinnerRecordedLabel,
    int? WinnerBags,
    string? WinnerPaymentMode,
    long? WinnerAmountMinor);

public sealed record RiderSyncResponse(
    string ClientVersion,
    bool ClientVersionSupported,
    string SupportedVersions,
    bool Paused,
    string? PauseReason,
    bool Wipe,
    string DeviceId,
    string DeviceState,
    bool QueueKept,
    int Accepted,
    int Duplicate,
    int Pending,
    int Conflicts,
    int Refused,
    string? Message,
    List<RiderSyncEventResultResponse> Results,
    RiderTodayResponse? Today);

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(RiderTripMoneyResponse))]
[JsonSerializable(typeof(RiderTodayStopResponse))]
[JsonSerializable(typeof(RiderTodayResponse))]
[JsonSerializable(typeof(RiderStopCaptureRequest))]
[JsonSerializable(typeof(RiderStopCaptureResponse))]
[JsonSerializable(typeof(RiderDeviceResponse))]
[JsonSerializable(typeof(RiderDeviceListResponse))]
[JsonSerializable(typeof(RiderDeviceRegisterRequest))]
[JsonSerializable(typeof(RiderDeviceRevokeRequest))]
[JsonSerializable(typeof(RiderSyncEventRequest))]
[JsonSerializable(typeof(RiderSyncRequest))]
[JsonSerializable(typeof(RiderSyncEventResultResponse))]
[JsonSerializable(typeof(RiderSyncResponse))]
public partial class RiderHandsetJsonContext : JsonSerializerContext;
