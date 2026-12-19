using System.Text.Json.Serialization;

namespace Chiga.Core;

public sealed class ApprovalCreditDecisionRequest
{
    public string? Outcome { get; set; }
    public string? Reason { get; set; }
}

public sealed class VarianceResolutionRequest
{
    public string? Resolution { get; set; }
    public string? Reason { get; set; }
    public string? Note { get; set; }
}

public sealed record ApprovalItemResponse(
    string Kind,
    string Reference,
    string Title,
    string Detail,
    string AskedBy,
    string State,
    string? DecisionNo,
    string? DecidedBy,
    string? DecidedAt,
    string? Reason,
    long AmountMinor,
    string? CustomerName,
    string? TripNo,
    int? RequestedBags,
    long? RequestedMinor,
    long? LimitMinor,
    int? AlreadyOnCreditBags,
    long? AlreadyOnCreditMinor,
    long? LimitUsedAfterMinor,
    long? OverLimitMinor,
    string? RiderName,
    long? VarianceMinor,
    string? VarianceReason,
    string? Resolution,
    string? ResolutionNote);

public sealed record ApprovalCheckResponse(string Label, string Value, bool Holds);

public sealed record ApprovalsResponse(
    string BusinessDate,
    int Pending,
    int Decided,
    int Held,
    int DecidedToday,
    List<ApprovalItemResponse> Items,
    List<ApprovalCheckResponse> Checks);

public sealed record ApprovalDecisionResponse(
    string DecisionNo,
    string Kind,
    string Subject,
    string Outcome,
    string State,
    string Reason,
    string? Note,
    long AmountMinor,
    string CustomerName,
    string? TripNo,
    int? RequestedBags,
    long? RequestedMinor,
    long? LimitMinor,
    long? HeadroomMinor,
    long? OverLimitMinor,
    string RequestedBy,
    string RequestedAt,
    string DecidedBy,
    string DecidedAt,
    string Effect,
    bool OverrideUsed,
    string? Resolution,
    List<ApprovalCheckResponse> Checks);

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(ApprovalCreditDecisionRequest))]
[JsonSerializable(typeof(VarianceResolutionRequest))]
[JsonSerializable(typeof(ApprovalItemResponse))]
[JsonSerializable(typeof(ApprovalCheckResponse))]
[JsonSerializable(typeof(ApprovalsResponse))]
[JsonSerializable(typeof(ApprovalDecisionResponse))]
public partial class ApprovalJsonContext : JsonSerializerContext;
