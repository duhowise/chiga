using System.Text.Json.Serialization;

namespace Chiga.Core;

public sealed class TripSettlementPostRequest
{
    public List<SettlementStopPostRequest>? Stops { get; set; }
    public string? VarianceReason { get; set; }
    public string? VarianceNote { get; set; }
}

public sealed class SettlementStopPostRequest
{
    public int? Seq { get; set; }
    public string? Outcome { get; set; }
    public int? DeliveredBags { get; set; }
    public int? ReturnedBags { get; set; }
    public long? CashMinor { get; set; }
    public long? MomoMinor { get; set; }
    public long? CreditMinor { get; set; }
    public string? ReturnReason { get; set; }
    public string? SkipReason { get; set; }
}

public sealed record SettlementBatchResponse(
    string BatchCode,
    int DeliveredBags,
    int ReturnedBags);

public sealed record SettlementStopResponse(
    int Sequence,
    string CustomerCode,
    string CustomerName,
    int PlannedBags,
    string Outcome,
    int DeliveredBags,
    int ReturnedBags,
    string? ReturnReason,
    string? SkipReason,
    int CreditBags,
    long UnitPriceMinor,
    long SaleValueMinor,
    long CashMinor,
    long MomoMinor,
    long CreditMinor,
    long UnsoldMinor,
    long ShortfallMinor,
    List<SettlementBatchResponse> Batches);

public sealed record SettlementLoadBatchResponse(
    string BatchCode,
    string ExpiryDate,
    int Bags,
    long UnitCostMinor,
    string Currency);

public sealed record SettlementCheckResponse(
    string Label,
    string Value,
    bool Holds);

public sealed record TripSettlementResponse(
    string TripNo,
    string BusinessDate,
    string RouteName,
    int RouteVersion,
    string RiderCode,
    string RiderName,
    string VehiclePlate,
    string VehicleType,
    string Status,
    bool Posted,
    int LoadedBags,
    int SoldBags,
    int ReturnedBags,
    int CreditBags,
    int DamagedBags,
    int PartialReturnedBags,
    int SkippedReturnedBags,
    long UnitPriceMinor,
    long ValueLoadedMinor,
    long CashMinor,
    long MomoMinor,
    long CreditMinor,
    long UnsoldMinor,
    long DiscountsMinor,
    long PriceOverridesMinor,
    long TaxMinor,
    string TaxCode,
    long AccountedMinor,
    long VarianceMinor,
    string? VarianceReason,
    string? VarianceLabel,
    string? VarianceNote,
    string VarianceState,
    string? VarianceDecisionNo,
    string? Resolution,
    string? ResolutionReason,
    string? ApprovedBy,
    string? ApprovedAt,
    string? SettledAt,
    string? SettledBy,
    List<SettlementLoadBatchResponse> LoadBatches,
    List<SettlementStopResponse> Stops,
    List<SettlementCheckResponse> Checks)
{
    public string UnitLabel { get; init; } = "bag";
    public int UnitsPerSellable { get; init; } = 1;
    public string CapacityUnit { get; init; } = "bags/hour";
}

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(TripSettlementPostRequest))]
[JsonSerializable(typeof(SettlementStopPostRequest))]
[JsonSerializable(typeof(SettlementBatchResponse))]
[JsonSerializable(typeof(SettlementStopResponse))]
[JsonSerializable(typeof(SettlementLoadBatchResponse))]
[JsonSerializable(typeof(SettlementCheckResponse))]
[JsonSerializable(typeof(TripSettlementResponse))]
public partial class SettlementJsonContext : JsonSerializerContext;
