using System.Text.Json.Serialization;

namespace Chiga.Core;

public sealed class PricingGuardrailCreateRequest
{
    public string? ProductSku { get; set; }
    public string? CustomerTier { get; set; }
    public string? Scope { get; set; }
    public long? FloorMinor { get; set; }
    public long? CeilingMinor { get; set; }
    public string? EffectiveFrom { get; set; }
    public string? EffectiveTo { get; set; }
    public string? Evidence { get; set; }
}

public sealed class PriceOverrideCreateRequest
{
    public string? BusinessDate { get; set; }
    public string? CustomerCode { get; set; }
    public string? CustomerName { get; set; }
    public string? ProductSku { get; set; }
    public string? CustomerTier { get; set; }
    public string? Scope { get; set; }
    public long? ProposedPriceMinor { get; set; }
    public string? Reason { get; set; }
    public string? Evidence { get; set; }
}

public sealed class PriceOverrideDecisionRequest
{
    public string? Outcome { get; set; }
    public string? Note { get; set; }
}

public sealed record PricingGuardrailResponse(
    string GuardrailNo,
    string ProductSku,
    string CustomerTier,
    string Scope,
    long FloorMinor,
    long CeilingMinor,
    string EffectiveFrom,
    string? EffectiveTo,
    string Evidence,
    string CreatedBy,
    string CreatedAt,
    string Status);

public sealed record PricingGuardrailListResponse(
    List<PricingGuardrailResponse> Items,
    int Total,
    int Current);

public sealed record PriceOverrideResponse(
    string OverrideNo,
    string BusinessDate,
    string CustomerCode,
    string CustomerName,
    string ProductSku,
    string CustomerTier,
    string Scope,
    long ProposedPriceMinor,
    long FloorMinor,
    long CeilingMinor,
    string Reason,
    string Evidence,
    string Status,
    string? DecisionNo,
    string? DecidedBy,
    string? DecidedAt,
    string? DecisionNote,
    string RequestedBy,
    string RequestedAt);

public sealed record PriceOverrideListResponse(
    List<PriceOverrideResponse> Items,
    int Total,
    int Pending);

public sealed class PricingGuardrailRecord
{
    public string GuardrailNo { get; set; } = string.Empty;
    public string ProductSku { get; set; } = string.Empty;
    public string CustomerTier { get; set; } = string.Empty;
    public string Scope { get; set; } = string.Empty;
    public long FloorMinor { get; set; }
    public long CeilingMinor { get; set; }
    public string EffectiveFrom { get; set; } = string.Empty;
    public string? EffectiveTo { get; set; }
    public string Evidence { get; set; } = string.Empty;
    public string CreatedBy { get; set; } = string.Empty;
    public string CreatedAt { get; set; } = string.Empty;
}

public sealed class PriceOverrideRecord
{
    public string OverrideNo { get; set; } = string.Empty;
    public string BusinessDate { get; set; } = string.Empty;
    public string CustomerCode { get; set; } = string.Empty;
    public string CustomerName { get; set; } = string.Empty;
    public string ProductSku { get; set; } = string.Empty;
    public string CustomerTier { get; set; } = string.Empty;
    public string Scope { get; set; } = string.Empty;
    public long ProposedPriceMinor { get; set; }
    public long FloorMinor { get; set; }
    public long CeilingMinor { get; set; }
    public string Reason { get; set; } = string.Empty;
    public string Evidence { get; set; } = string.Empty;
    public string Status { get; set; } = "pending";
    public string? DecisionNo { get; set; }
    public string? DecidedBy { get; set; }
    public string? DecidedAt { get; set; }
    public string? DecisionNote { get; set; }
    public string RequestedBy { get; set; } = string.Empty;
    public string RequestedAt { get; set; } = string.Empty;
}

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(PricingGuardrailCreateRequest))]
[JsonSerializable(typeof(PriceOverrideCreateRequest))]
[JsonSerializable(typeof(PriceOverrideDecisionRequest))]
[JsonSerializable(typeof(PricingGuardrailResponse))]
[JsonSerializable(typeof(PricingGuardrailListResponse))]
[JsonSerializable(typeof(PriceOverrideResponse))]
[JsonSerializable(typeof(PriceOverrideListResponse))]
[JsonSerializable(typeof(PricingGuardrailRecord))]
[JsonSerializable(typeof(List<PricingGuardrailRecord>))]
[JsonSerializable(typeof(PriceOverrideRecord))]
[JsonSerializable(typeof(List<PriceOverrideRecord>))]
public partial class PricingGuardrailJsonContext : JsonSerializerContext
{
}
