using System.Text.Json.Serialization;

namespace Chiga.Core;

// Film norm ---------------------------------------------------------------

public sealed record FilmNormResponse(decimal GramsPerBag, decimal TolerancePercent);

// Production runs ---------------------------------------------------------

public sealed class ProductionRunCreateRequest
{
    public string? RunNo { get; set; }
    public string? BatchCode { get; set; }
    public string? BusinessDate { get; set; }
    public string? Machine { get; set; }
    public string? Shift { get; set; }
    public string? Operator { get; set; }
    public string? ProductSku { get; set; }
    public string? WaterSource { get; set; }
    public decimal? WaterDrawnLitres { get; set; }
    public int? BagsProduced { get; set; }
    public int? BagsRejected { get; set; }
    public List<RunRejectRequest>? Rejects { get; set; }
}

public sealed class RunRejectRequest
{
    public string? Code { get; set; }
    public int? Bags { get; set; }
    public string? Note { get; set; }
}

public sealed record RunRejectResponse(
    int Sequence,
    string Code,
    string Label,
    int Bags,
    string? Note);

public sealed class RunCostLineCreateRequest
{
    public string? Kind { get; set; }
    public string? RateCardCode { get; set; }
    public decimal? Quantity { get; set; }
    public string? Unit { get; set; }
    public long? RateMinor { get; set; }
    public string? Currency { get; set; }
}

public sealed record RunCostLineResponse(
    int Sequence,
    string Kind,
    string Label,
    decimal Quantity,
    string Unit,
    long RateMinor,
    long AmountMinor,
    string Currency,
    string? RateCardCode,
    string? RateCardFrom,
    string? MaterialIssueDoc,
    int? MaterialIssueSequence,
    string? Lot,
    string Source,
    string CreatedBy,
    string CreatedAt);

public sealed class RejectReasonRelabelRequest
{
    public string? Label { get; set; }
    public bool? CountsAsLoss { get; set; }
}

public sealed record RejectReasonResponse(string Code, string Label, bool CountsAsLoss);

public sealed record RejectReasonListResponse(
    List<RejectReasonResponse> Items,
    int Total,
    int CountAsLoss);

public sealed record ProductionTransitionResponse(
    int Sequence,
    string? FromStatus,
    string ToStatus,
    string MovedBy,
    string MovedAt);

public sealed record MaterialIssueLineResponse(
    string Material,
    string Lot,
    string Unit,
    decimal IssuedQuantity,
    decimal ConsumedQuantity,
    decimal ReturnedQuantity,
    decimal WipQuantity,
    long UnitCostMinor,
    long ValueMinor);

public sealed class MaterialIssueLineRequest
{
    public string? Material { get; set; }
    public string? Lot { get; set; }
    public string? Unit { get; set; }
    public decimal? IssuedQuantity { get; set; }
    public decimal? ConsumedQuantity { get; set; }
    public decimal? ReturnedQuantity { get; set; }
    public long? UnitCostMinor { get; set; }
}

public sealed class MaterialIssueCreateRequest
{
    public string? DocNo { get; set; }
    public string? FromLocation { get; set; }
    public string? ToLocation { get; set; }
    public string? BusinessDate { get; set; }
    public string? IssuedBy { get; set; }
    public List<MaterialIssueLineRequest>? Lines { get; set; }
}

public sealed record MaterialIssueResponse(
    string DocNo,
    string RunNo,
    string FromLocation,
    string ToLocation,
    string BusinessDate,
    string IssuedBy,
    long TotalValueMinor,
    decimal TotalIssuedQuantity,
    decimal TotalConsumedQuantity,
    decimal TotalReturnedQuantity,
    decimal TotalWipQuantity,
    string Currency,
    List<MaterialIssueLineResponse> Lines,
    string CreatedAt)
{
    public List<StockCheckResponse> Checks { get; init; } = new();
}

public sealed record ProductionRunResponse(
    string RunNo,
    string BatchCode,
    string BusinessDate,
    string Machine,
    string Shift,
    string Operator,
    string ProductSku,
    string ProductName,
    int ShelfLifeDays,
    string ExpiryDate,
    string WaterSource,
    decimal? WaterDrawnLitres,
    int BagsProduced,
    int BagsRejected,
    int GoodBags,
    string Status,
    string? SubmittedAt,
    long TotalCostMinor,
    long? CostPerGoodBagMinor,
    string Currency,
    decimal FilmConsumedKg,
    decimal? FilmGramsPerBag,
    decimal? FilmNormGramsPerBag,
    decimal? FilmTolerancePercent,
    decimal? FilmDeviationPercent,
    bool FilmFlagged,
    List<MaterialIssueResponse> MaterialIssues,
    List<RunCostLineResponse> CostLines,
    List<RunRejectResponse> Rejects,
    QaDecisionResponse? QaDecision,
    List<ProductionTransitionResponse> Transitions,
    string CreatedBy,
    string CreatedAt)
{
    public string UnitLabel { get; init; } = "bag";
    public int UnitsPerSellable { get; init; } = 1;
    public string CapacityUnit { get; init; } = "bags/hour";
}

public sealed record ProductionRunListResponse(
    List<ProductionRunResponse> Items,
    int Total,
    long Produced,
    long Rejected,
    long GoodBags,
    long TotalCostMinor);

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(FilmNormResponse))]
[JsonSerializable(typeof(ProductionRunCreateRequest))]
[JsonSerializable(typeof(RunRejectRequest))]
[JsonSerializable(typeof(RunRejectResponse))]
[JsonSerializable(typeof(RunCostLineCreateRequest))]
[JsonSerializable(typeof(RunCostLineResponse))]
[JsonSerializable(typeof(RejectReasonRelabelRequest))]
[JsonSerializable(typeof(RejectReasonResponse))]
[JsonSerializable(typeof(RejectReasonListResponse))]
[JsonSerializable(typeof(ProductionRunResponse))]
[JsonSerializable(typeof(ProductionRunListResponse))]
[JsonSerializable(typeof(ProductionTransitionResponse))]
[JsonSerializable(typeof(MaterialIssueCreateRequest))]
[JsonSerializable(typeof(MaterialIssueLineRequest))]
[JsonSerializable(typeof(MaterialIssueResponse))]
[JsonSerializable(typeof(MaterialIssueLineResponse))]
[JsonSerializable(typeof(QcSpecTestRequest))]
[JsonSerializable(typeof(QcSpecCreateRequest))]
[JsonSerializable(typeof(QcSpecCorrectionRequest))]
[JsonSerializable(typeof(QcSpecTestResponse))]
[JsonSerializable(typeof(QcSpecResponse))]
[JsonSerializable(typeof(QcSpecListResponse))]
[JsonSerializable(typeof(QaCheckRequest))]
[JsonSerializable(typeof(QaDecisionRequest))]
[JsonSerializable(typeof(QaCheckResponse))]
[JsonSerializable(typeof(QaDecisionResponse))]
[JsonSerializable(typeof(QaReasonResponse))]
[JsonSerializable(typeof(QaReasonListResponse))]
[JsonSerializable(typeof(BatchAllocationCreateRequest))]
[JsonSerializable(typeof(BatchAllocationResponse))]
[JsonSerializable(typeof(BatchResponse))]
[JsonSerializable(typeof(BatchListResponse))]
[JsonSerializable(typeof(BatchTraceRowResponse))]
[JsonSerializable(typeof(BatchTraceTotalsResponse))]
[JsonSerializable(typeof(BatchDispositionResponse))]
[JsonSerializable(typeof(BatchTraceResponse))]
[JsonSerializable(typeof(RecallCreateRequest))]
[JsonSerializable(typeof(RecallCustodyRowResponse))]
[JsonSerializable(typeof(RecallCheckResponse))]
[JsonSerializable(typeof(RecallMoneyRowResponse))]
[JsonSerializable(typeof(RecallMoneyResponse))]
[JsonSerializable(typeof(RecallResponse))]
[JsonSerializable(typeof(RecallNoticeRecordRequest))]
[JsonSerializable(typeof(RecallNoticeRowResponse))]
[JsonSerializable(typeof(RecallNoticesResponse))]
public partial class ProductionJsonContext : JsonSerializerContext;
