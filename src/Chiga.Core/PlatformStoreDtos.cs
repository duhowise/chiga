using System.Text.Json.Serialization;

namespace Chiga.Core;

// Two-operator approvals for sensitive platform actions (BO-01, CHIGA-D-156):
// operator A requests, operator B decides, operator A applies with the
// reference. The record lives in the PLATFORM Durable Object, never in OPS KV.
public sealed class PlatformApprovalRequest
{
    public string? Action { get; set; }
    public string? Subject { get; set; }
    public string? Reason { get; set; }
}

public sealed class PlatformApprovalDecisionRequest
{
    public string? Decision { get; set; }
}

public sealed class PlatformApprovalConsumeRequest
{
    public string? Action { get; set; }
    public string? Subject { get; set; }
    public string? Actor { get; set; }
}

public sealed record PlatformApprovalResponse(
    string ApprovalNo,
    string Action,
    string Subject,
    string Reason,
    string State,
    string RequestedBy,
    string RequestedAt,
    string ExpiresAt,
    string DecidedBy,
    string DecidedAt,
    string UsedBy,
    string UsedAt);

public sealed record PlatformApprovalListResponse(
    int Count,
    List<PlatformApprovalResponse> Approvals);

public sealed class PlatformAuditRequest
{
    public string? Actor { get; set; }
    public string? Role { get; set; }
    public string? Action { get; set; }
    public string? Subject { get; set; }
    public string? Detail { get; set; }
}

public sealed record PlatformAuditRow(
    long Id,
    string At,
    string Actor,
    string Role,
    string Action,
    string Subject,
    string Detail);

public sealed record PlatformAuditListResponse(
    int Count,
    List<PlatformAuditRow> Rows);

public sealed class PlatformLifecycleEventRequest
{
    public string? Tenant { get; set; }
    public string? FromState { get; set; }
    public string? ToState { get; set; }
    public string? ReasonCode { get; set; }
    public string? InvoiceNo { get; set; }
    public string? Note { get; set; }
    public string? Actor { get; set; }
    public string? ApprovalNo { get; set; }
}

public sealed record PlatformLifecycleEventRow(
    long Id,
    string At,
    string Tenant,
    string FromState,
    string ToState,
    string ReasonCode,
    string InvoiceNo,
    string Note,
    string Actor,
    string ApprovalNo);

public sealed record PlatformLifecycleEventListResponse(
    int Count,
    List<PlatformLifecycleEventRow> Events);

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(PlatformApprovalRequest))]
[JsonSerializable(typeof(PlatformApprovalDecisionRequest))]
[JsonSerializable(typeof(PlatformApprovalConsumeRequest))]
[JsonSerializable(typeof(PlatformApprovalResponse))]
[JsonSerializable(typeof(PlatformApprovalListResponse))]
[JsonSerializable(typeof(PlatformAuditRequest))]
[JsonSerializable(typeof(PlatformAuditRow))]
[JsonSerializable(typeof(PlatformAuditListResponse))]
[JsonSerializable(typeof(PlatformLifecycleEventRequest))]
[JsonSerializable(typeof(PlatformLifecycleEventRow))]
[JsonSerializable(typeof(PlatformLifecycleEventListResponse))]
public partial class PlatformJsonContext : JsonSerializerContext;
