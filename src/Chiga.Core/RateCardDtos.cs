using System.Text.Json.Serialization;

namespace Chiga.Core;

public sealed class RateCardCreateRequest
{
    public string? Code { get; set; }
    public string? Unit { get; set; }
    public long? RateMinor { get; set; }
    public string? Currency { get; set; }
    public string? EffectiveFrom { get; set; }
    public string? EffectiveTo { get; set; }
}

public sealed record RateCardResponse(
    string Code,
    string Unit,
    long RateMinor,
    string Currency,
    string EffectiveFrom,
    string? EffectiveTo,
    string CreatedBy,
    string CreatedAt);

public sealed record RateCardListResponse(List<RateCardResponse> Items, int Total);

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(RateCardCreateRequest))]
[JsonSerializable(typeof(RateCardResponse))]
[JsonSerializable(typeof(RateCardListResponse))]
public partial class RateCardJsonContext : JsonSerializerContext;
