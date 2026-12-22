using System.Text.Json.Serialization;

namespace Chiga.Core;

public sealed record OpsCheckResponse(string Label, string Value, bool Holds);

public sealed record OpsAlertRowResponse(
    string AlertKey,
    string Kind,
    string KindLabel,
    string Subject,
    string Basis,
    string? DueOn,
    string State,
    string StateLabel,
    string RaisedAt,
    string RaisedLabel,
    string? ResolvedAt,
    string? ResolvedBy);

public sealed record OpsAlertsResponse(
    string AsOf,
    string AsOfLabel,
    int OpenCount,
    int ClearCount,
    string LastSweptAt,
    string LastSweptLabel,
    List<OpsAlertRowResponse> Rows,
    List<OpsCheckResponse> Checks);

public sealed class OpsSweepRequest
{
    public string? Schedule { get; set; }
    public string? At { get; set; }
}

public sealed record OpsSweepResponse(
    string Schedule,
    string SweptAt,
    string SweptLabel,
    int Raised,
    int Existing,
    int Resolved,
    int OpenCount,
    List<OpsAlertRowResponse> Rows);

public sealed record OpsHealthCheckResponse(
    string Check,
    string Target,
    string Observed,
    string State,
    string StateLabel,
    bool Ok);

public sealed record OpsHealthCronResponse(
    string Schedule,
    string LastRunAt,
    string LastRunLabel,
    int AgeMinutes,
    string State,
    string StateLabel,
    bool Ok);

public sealed record OpsHealthSslResponse(
    string Host,
    string ExpiresOn,
    string ExpiresOnLabel,
    int? DaysLeft,
    string State,
    string StateLabel,
    bool Ok);

public sealed record OpsHealthResponse(
    string State,
    string StateLabel,
    string CheckedAt,
    string CheckedAtLabel,
    string HealthTarget,
    OpsHealthCronResponse Cron,
    OpsHealthSslResponse Ssl,
    int Tenants,
    int TenantsHealthy,
    int OpenAlerts,
    List<OpsHealthCheckResponse> Checks,
    List<OpsHealthCheckResponse> Fleet,
    string Note);

// Per-tenant facts the watchdog folds into the fleet checks and staleness
// alerts (CHIGA-D-130). They carry states and times only.
public sealed record OpsTenantSignal(
    string Tenant,
    int SchemaPending,
    DateTimeOffset? LastBackupAt,
    DateTimeOffset? LastSweepAt);

public sealed record OpsVerificationSignal(
    string Tenant,
    string BusinessDate,
    string Summary,
    int Failed,
    bool Evaluated,
    bool Holds);

public sealed record OpsFleetFinding(
    string Kind,
    string KindLabel,
    string Tenant,
    string Subject,
    string Basis);

public sealed record OpsFleetEvaluation(
    List<OpsHealthCheckResponse> Checks,
    List<OpsFleetFinding> Findings);

public sealed record PlatformAlertRowResponse(
    string Kind,
    string KindLabel,
    string Tenant,
    string Subject,
    string Basis,
    string State,
    string StateLabel);

public sealed record PlatformAlertsResponse(
    string AsOf,
    string AsOfLabel,
    int OpenCount,
    int ClearCount,
    string Schedule,
    string LastSweepAt,
    string LastSweepLabel,
    string NextSweepLabel,
    List<PlatformAlertRowResponse> Rows,
    List<OpsCheckResponse> Checks,
    string Note);

// The daily verification drill's outcome for one tenant, kept in the OPS KV
// so the platform Alerts and Health reads can show it without re-running the
// drill on every page view (CHIGA-D-129).
public sealed record VerificationSnapshot(
    string Tenant,
    string BusinessDate,
    string Source,
    bool Evaluated,
    bool Holds,
    int Checked,
    int Failed,
    int Skipped,
    string Summary,
    string CheckedAt,
    string CheckedAtLabel);

public sealed class OpsErrorRecordRequest
{
    public string? Route { get; set; }
    public int Status { get; set; }
    public string? Ref { get; set; }
}

public sealed record OpsErrorRowResponse(
    string Day,
    string Route,
    int Status,
    string StatusLabel,
    long Count,
    string LastAt,
    string LastAtLabel,
    string LastRef);

public sealed record OpsErrorsResponse(
    string AsOf,
    string AsOfLabel,
    int Days,
    long Total,
    List<OpsErrorRowResponse> Rows,
    List<OpsCheckResponse> Checks);

public sealed record PlatformErrorRowResponse(
    string Tenant,
    string Day,
    string Route,
    int Status,
    string StatusLabel,
    long Count,
    string LastAt,
    string LastAtLabel,
    string LastRef);

public sealed record PlatformErrorsResponse(
    string AsOf,
    string AsOfLabel,
    int Days,
    long Total,
    int Tenants,
    List<PlatformErrorRowResponse> Rows,
    List<OpsCheckResponse> Checks,
    string Note);

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(OpsCheckResponse))]
[JsonSerializable(typeof(OpsAlertRowResponse))]
[JsonSerializable(typeof(OpsAlertsResponse))]
[JsonSerializable(typeof(OpsSweepRequest))]
[JsonSerializable(typeof(OpsSweepResponse))]
[JsonSerializable(typeof(OpsHealthCheckResponse))]
[JsonSerializable(typeof(OpsHealthCronResponse))]
[JsonSerializable(typeof(OpsHealthSslResponse))]
[JsonSerializable(typeof(OpsHealthResponse))]
[JsonSerializable(typeof(PlatformAlertRowResponse))]
[JsonSerializable(typeof(PlatformAlertsResponse))]
[JsonSerializable(typeof(VerificationSnapshot))]
[JsonSerializable(typeof(OpsErrorRecordRequest))]
[JsonSerializable(typeof(OpsErrorRowResponse))]
[JsonSerializable(typeof(OpsErrorsResponse))]
[JsonSerializable(typeof(PlatformErrorRowResponse))]
[JsonSerializable(typeof(PlatformErrorsResponse))]
[JsonSerializable(typeof(List<OpsAlertRowResponse>))]
[JsonSerializable(typeof(List<OpsHealthCheckResponse>))]
[JsonSerializable(typeof(List<PlatformAlertRowResponse>))]
[JsonSerializable(typeof(List<OpsErrorRowResponse>))]
[JsonSerializable(typeof(List<PlatformErrorRowResponse>))]
public partial class OpsJsonContext : JsonSerializerContext;
