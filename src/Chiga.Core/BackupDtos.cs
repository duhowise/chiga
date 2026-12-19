using System.Text.Json.Serialization;

namespace Chiga.Core;

public sealed record TenantExportTable(
    string Name,
    List<string> Columns,
    List<List<string?>> Rows);

public sealed record TenantExportPackage(
    int Format,
    string Tenant,
    int SchemaVersion,
    string TakenAt,
    int TableCount,
    int RowCount,
    string Checksum,
    List<TenantExportTable> Tables);

public sealed record BackupIdentityCheckResponse(
    string Label,
    string Value,
    bool Holds);

public sealed record TenantImportResult(
    string Tenant,
    string SourceTenant,
    int Format,
    int Tables,
    int Rows,
    string ImportedAt,
    bool Verified,
    List<BackupIdentityCheckResponse> Checks);

public sealed record TenantBackupSummaryResponse(
    string Tenant,
    string AsOf,
    string AsOfLabel,
    int Format,
    string SnapshotLabel,
    string BackupLabel,
    string RestoreLabel,
    string AuditExportLabel,
    string RetentionLabel,
    string PurgeLabel,
    string State,
    string StateLabel,
    List<BackupIdentityCheckResponse> Checks);

public sealed record BackupTenantRowResponse(
    string Tenant,
    string SnapshotLabel,
    string BackupLabel,
    string RestoreLabel,
    string AuditExportLabel,
    string RetentionLabel,
    string PurgeLabel,
    string State,
    string StateLabel,
    List<BackupIdentityCheckResponse> Checks);

public sealed record BackupOverviewResponse(
    string AsOf,
    string AsOfLabel,
    int TenantCount,
    int BackupCount,
    int VerifiedCount,
    int AuditExportCount,
    int RetentionSetCount,
    int BlockedCount,
    List<BackupTenantRowResponse> Rows,
    string Note);

public sealed record RetentionPurgeClassResponse(
    string RecordClass,
    string RecordClassLabel,
    int? PeriodMonths,
    string? EffectiveFrom,
    string? CutoffDate,
    string State,
    string StateLabel);

public sealed record RetentionPurgeResponse(
    bool Blocked,
    string? BlockCode,
    string State,
    string StateLabel,
    List<RetentionPurgeClassResponse> Classes,
    string Note);

public sealed record AuditExportResponse(
    string ExportNo,
    string Tenant,
    string GeneratedAt,
    string GeneratedLabel,
    string From,
    string To,
    int RowCount,
    string Checksum,
    List<AuditTrailRowResponse> Rows);

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(TenantExportTable))]
[JsonSerializable(typeof(TenantExportPackage))]
[JsonSerializable(typeof(BackupIdentityCheckResponse))]
[JsonSerializable(typeof(TenantImportResult))]
[JsonSerializable(typeof(TenantBackupSummaryResponse))]
[JsonSerializable(typeof(BackupTenantRowResponse))]
[JsonSerializable(typeof(BackupOverviewResponse))]
[JsonSerializable(typeof(RetentionPurgeClassResponse))]
[JsonSerializable(typeof(RetentionPurgeResponse))]
[JsonSerializable(typeof(AuditExportResponse))]
[JsonSerializable(typeof(AuditTrailRowResponse))]
[JsonSerializable(typeof(List<TenantExportTable>))]
[JsonSerializable(typeof(List<List<string?>>))]
[JsonSerializable(typeof(List<BackupIdentityCheckResponse>))]
[JsonSerializable(typeof(List<BackupTenantRowResponse>))]
[JsonSerializable(typeof(List<RetentionPurgeClassResponse>))]
[JsonSerializable(typeof(List<AuditTrailRowResponse>))]
public partial class BackupJsonContext : JsonSerializerContext;
