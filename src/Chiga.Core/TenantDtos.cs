using System.Text.Json.Serialization;

namespace Chiga.Core;

public sealed record TenantHealthSchema(int Applied, int Pending, string Latest, bool Current);

public sealed record TenantHealthStorage(long SqliteBytes, int Tables);

public sealed record TenantHealthBackup(string? LastKey, string? LastBackupAt, string? RestoreVerifiedAt, bool? RestoreOk);

public sealed record TenantHealthResponse(
    string Tenant,
    string Name,
    string Object,
    string State,
    TenantHealthSchema Schema,
    TenantHealthStorage Storage,
    TenantHealthBackup Backup,
    string CheckedAt);

public sealed record TenantMetaRow(string Key, string Value, string UpdatedAt);

public sealed record AuditEventRow(long Id, string Kind, string Payload, string CreatedAt);

public sealed record TenantSnapshot(
    int Format,
    string Tenant,
    int SchemaVersion,
    string TakenAt,
    List<TenantMetaRow> TenantMeta,
    List<AuditEventRow> AuditEvents,
    List<AuditTrailEntryRow>? AuditTrail = null);

public sealed record TenantMetaResponse(string Key, string Value);

public sealed record AuditEventList(string Tenant, List<AuditEventRow> Events);

public sealed record TenantBackupResult(string Tenant, string Key, string BackupAt, int SchemaVersion, bool Ok);

public sealed record TenantRestoreResult(string Tenant, string Key, string RestoredAt, bool Ok);

public sealed record TenantEventEnvelope(string Tenant, string Kind, string Payload, string At);

public sealed class TenantAdminUpdateRequest
{
    public string? Actor { get; set; }
    public string? Name { get; set; }
    public string? Plan { get; set; }
    public bool? Suspended { get; set; }
    public string? Reason { get; set; }
}

public sealed record TenantAdminResponse(
    string Tenant,
    string Name,
    string Plan,
    bool Suspended,
    string? SuspendedReason,
    string? SuspendedAt,
    string? SuspendedBy,
    string UpdatedAt);

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(TenantHealthResponse))]
[JsonSerializable(typeof(TenantHealthSchema))]
[JsonSerializable(typeof(TenantHealthStorage))]
[JsonSerializable(typeof(TenantHealthBackup))]
[JsonSerializable(typeof(TenantMetaRow))]
[JsonSerializable(typeof(AuditEventRow))]
[JsonSerializable(typeof(TenantSnapshot))]
[JsonSerializable(typeof(TenantMetaResponse))]
[JsonSerializable(typeof(AuditEventList))]
[JsonSerializable(typeof(TenantBackupResult))]
[JsonSerializable(typeof(TenantRestoreResult))]
[JsonSerializable(typeof(TenantEventEnvelope))]
[JsonSerializable(typeof(TenantAdminUpdateRequest))]
[JsonSerializable(typeof(TenantAdminResponse))]
[JsonSerializable(typeof(List<TenantMetaRow>))]
[JsonSerializable(typeof(List<AuditEventRow>))]
[JsonSerializable(typeof(AuditTrailEntryRow))]
[JsonSerializable(typeof(List<AuditTrailEntryRow>))]
public partial class TenantJsonContext : JsonSerializerContext;
