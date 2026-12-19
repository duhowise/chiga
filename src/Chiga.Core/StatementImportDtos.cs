using System.Text.Json.Serialization;

namespace Chiga.Core;

public sealed class StatementImportLineRequest
{
    public int? LineNo { get; set; }
    public string? ValueDate { get; set; }
    public string? Narration { get; set; }
    public string? Payee { get; set; }
    public long? AmountMinor { get; set; }
    public string? Direction { get; set; }
    public string? Reference { get; set; }
}

public sealed class StatementImportRequest
{
    public string? AccountCode { get; set; }
    public string? SourceName { get; set; }
    public string? StatementRef { get; set; }
    public List<StatementImportLineRequest>? Lines { get; set; }
}

public sealed class StatementImportLineActionRequest
{
    public string? Reason { get; set; }
}

public sealed record StatementImportLineResponse(
    int LineNo,
    string ValueDate,
    string Narration,
    string? Payee,
    long AmountMinor,
    string Direction,
    string? Reference,
    string Fingerprint,
    string State,
    string StateLabel,
    string? MatchedMovementNo,
    string? PostedMovementNo,
    string? PostedAt,
    string? RejectReason);

public sealed record StatementImportBatchResponse(
    string BatchNo,
    string AccountCode,
    string AccountName,
    string SourceName,
    string? StatementRef,
    string ImportedAt,
    string ImportedBy,
    int AddedCount,
    int DuplicateCount,
    int MatchedCount,
    int UnmatchedCount,
    int AcceptedCount,
    int RejectedCount,
    List<StatementImportLineResponse> Lines);

public sealed record StatementImportBatchListResponse(
    List<StatementImportBatchResponse> Items,
    int Count,
    int LineCount);

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(StatementImportLineRequest))]
[JsonSerializable(typeof(StatementImportRequest))]
[JsonSerializable(typeof(StatementImportLineActionRequest))]
[JsonSerializable(typeof(StatementImportLineResponse))]
[JsonSerializable(typeof(StatementImportBatchResponse))]
[JsonSerializable(typeof(StatementImportBatchListResponse))]
[JsonSerializable(typeof(List<StatementImportLineResponse>))]
[JsonSerializable(typeof(List<StatementImportBatchResponse>))]
public partial class StatementImportJsonContext : JsonSerializerContext;
