using System.Text.Json.Serialization;

namespace Chiga.Core;

public sealed class TelemetryEventRequest
{
    public string? EventId { get; set; }
    public string? Machine { get; set; }
    public string? Channel { get; set; }
    public long? Sequence { get; set; }
    public decimal? Reading { get; set; }
    public string? RunNo { get; set; }
    public string? OccurredAt { get; set; }
}

public sealed record TelemetryIngestResponse(
    bool Accepted,
    bool Duplicate,
    string State,
    string StateLabel,
    string? Error,
    string EventId,
    string Machine,
    string Channel,
    string ChannelLabel,
    long Sequence,
    decimal Reading,
    string ReadingLabel,
    string Unit,
    string RunNo,
    decimal? FilmGramsPerBag,
    string ReceivedAt)
{
    public static TelemetryIngestResponse Refused(string error)
        => new(
            false,
            false,
            "refused",
            "Refused",
            error,
            string.Empty,
            string.Empty,
            string.Empty,
            string.Empty,
            0,
            0m,
            string.Empty,
            string.Empty,
            string.Empty,
            null,
            string.Empty);
}

public sealed record TelemetryQueuedResponse(
    bool Queued,
    string EventId,
    string Machine,
    string Channel,
    long Sequence);

public sealed record TelemetryEventRowResponse(
    string EventId,
    string Machine,
    string Channel,
    string ChannelLabel,
    long Sequence,
    decimal Reading,
    string ReadingLabel,
    string Unit,
    string RunNo,
    string State,
    string StateLabel,
    string RecordedAt,
    string RecordedLabel);

public sealed record TelemetryRunSummaryResponse(
    string RunNo,
    string BatchCode,
    string Machine,
    int Bags,
    decimal FilmKg,
    decimal? FilmGramsPerBag,
    decimal? FilmNormGramsPerBag,
    decimal? TolerancePercent,
    decimal? DeviationPercent,
    string NormState,
    string NormStateLabel,
    int WaterPulses,
    int EcgPulses,
    int AcceptedEvents);

public sealed record TelemetryCheckResponse(string Label, string Value, bool Holds);

public sealed record TelemetryResponse(
    string AsOf,
    string AsOfLabel,
    int AcceptedCount,
    int DuplicateCount,
    List<TelemetryEventRowResponse> Rows,
    List<TelemetryRunSummaryResponse> Runs,
    List<TelemetryCheckResponse> Checks,
    string Note);

public sealed record PlatformTelemetryRowResponse(
    string Tenant,
    string Machine,
    string Channel,
    string ChannelLabel,
    long Sequence,
    decimal Reading,
    string ReadingLabel,
    string Unit,
    string RunNo,
    string State,
    string StateLabel,
    string RecordedLabel);

public sealed record PlatformTelemetryDerivationResponse(
    string Tenant,
    string RunNo,
    string BatchCode,
    string Machine,
    int Bags,
    decimal FilmKg,
    decimal? FilmGramsPerBag,
    decimal? FilmNormGramsPerBag,
    decimal? TolerancePercent,
    decimal? DeviationPercent,
    string NormState,
    string NormStateLabel,
    int WaterPulses,
    int EcgPulses);

public sealed record PlatformTelemetryResponse(
    string AsOf,
    string AsOfLabel,
    int AcceptedCount,
    int DuplicateCount,
    List<PlatformTelemetryRowResponse> Rows,
    List<PlatformTelemetryDerivationResponse> Derivations,
    List<TelemetryCheckResponse> Checks,
    string Note);

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(TelemetryEventRequest))]
[JsonSerializable(typeof(TelemetryIngestResponse))]
[JsonSerializable(typeof(TelemetryQueuedResponse))]
[JsonSerializable(typeof(TelemetryEventRowResponse))]
[JsonSerializable(typeof(TelemetryRunSummaryResponse))]
[JsonSerializable(typeof(TelemetryCheckResponse))]
[JsonSerializable(typeof(TelemetryResponse))]
[JsonSerializable(typeof(PlatformTelemetryRowResponse))]
[JsonSerializable(typeof(PlatformTelemetryDerivationResponse))]
[JsonSerializable(typeof(PlatformTelemetryResponse))]
[JsonSerializable(typeof(List<TelemetryEventRowResponse>))]
[JsonSerializable(typeof(List<TelemetryRunSummaryResponse>))]
[JsonSerializable(typeof(List<TelemetryCheckResponse>))]
[JsonSerializable(typeof(List<PlatformTelemetryRowResponse>))]
[JsonSerializable(typeof(List<PlatformTelemetryDerivationResponse>))]
public partial class TelemetryJsonContext : JsonSerializerContext;
