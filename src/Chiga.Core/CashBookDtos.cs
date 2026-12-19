using System.Text.Json.Serialization;

namespace Chiga.Core;

public sealed class MoneyAccountOpenRequest
{
    public string? Code { get; set; }
    public string? Name { get; set; }
    public string? Kind { get; set; }
    public string? Msisdn { get; set; }
    public long? FloatTargetMinor { get; set; }
    public string? Currency { get; set; }
}

public sealed class MoneyMovementPostRequest
{
    public string? AccountCode { get; set; }
    public string? Reason { get; set; }
    public string? Direction { get; set; }
    public string? BusinessDate { get; set; }
    public long? AmountMinor { get; set; }
    public string? Note { get; set; }
}

public sealed class MoneyTransferPostRequest
{
    public string? FromAccountCode { get; set; }
    public string? ToAccountCode { get; set; }
    public long? AmountMinor { get; set; }
    public string? Reason { get; set; }
    public string? BusinessDate { get; set; }
    public string? Note { get; set; }
}

public sealed class MoneyReconciliationPostRequest
{
    public string? AccountCode { get; set; }
    public string? PeriodStart { get; set; }
    public string? PeriodEnd { get; set; }
    public long? CountedMinor { get; set; }
    public long? StatementClosingMinor { get; set; }
    public long? DeviceClosingMinor { get; set; }
    public string? StatementRef { get; set; }
    public string? Note { get; set; }
}

public sealed class MoneyReconciliationAcceptRequest
{
    public string? Reason { get; set; }
}

public sealed record MoneyCheckResponse(
    string Label,
    string Value,
    bool Holds);

public sealed record MoneyAccountResponse(
    string Code,
    string Name,
    string Kind,
    string KindLabel,
    string Label,
    string? Msisdn,
    long FloatTargetMinor,
    string Currency,
    long BalanceMinor,
    string SubmitLine,
    string CreatedAt,
    List<MoneyCheckResponse> Checks);

public sealed record MoneyAccountListResponse(
    List<MoneyAccountResponse> Accounts,
    int Count,
    List<MoneyCheckResponse> Checks);

public sealed record MoneyMovementResponse(
    string MovementNo,
    int Leg,
    string AccountCode,
    string AccountName,
    string AccountKind,
    string AccountLabel,
    string Kind,
    string Direction,
    long AmountMinor,
    long DeltaMinor,
    string BusinessDate,
    string Currency,
    string? Reference,
    string? Reason,
    string? Note,
    string? Counterparty,
    string Label,
    string? TransferNo,
    string PostedAt,
    string PostedBy,
    long BalanceBeforeMinor,
    long BalanceAfterMinor,
    string SubmitLine,
    List<MoneyCheckResponse> Checks);

public sealed record MoneyMovementListResponse(
    List<MoneyMovementResponse> Movements,
    int Count,
    long InMinor,
    long OutMinor,
    List<MoneyCheckResponse> Checks);

public sealed record MoneyTransferLegResponse(
    int Leg,
    string AccountCode,
    string AccountName,
    string AccountLabel,
    string Direction,
    long AmountMinor,
    long DeltaMinor,
    long BalanceBeforeMinor,
    long BalanceAfterMinor,
    string Reference);

public sealed record MoneyTransferResponse(
    string TransferNo,
    string FromAccountCode,
    string FromAccountName,
    string FromAccountLabel,
    string ToAccountCode,
    string ToAccountName,
    string ToAccountLabel,
    long AmountMinor,
    string BusinessDate,
    string Currency,
    string Reason,
    string? Note,
    string PostedAt,
    string PostedBy,
    long FromBeforeMinor,
    long FromAfterMinor,
    long ToBeforeMinor,
    long ToAfterMinor,
    long TotalBeforeMinor,
    long TotalAfterMinor,
    long CashMovedMinor,
    string SubmitLine,
    string? ReconciledBy,
    List<MoneyTransferLegResponse> Legs,
    List<MoneyCheckResponse> Checks);

public sealed record MoneyTransferListResponse(
    List<MoneyTransferResponse> Transfers,
    int Count,
    List<MoneyCheckResponse> Checks);

public sealed record MoneyReconciliationLineResponse(
    string Line,
    string Reference,
    long? InMinor,
    long? OutMinor,
    long BalanceMinor);

public sealed record MoneyFloatResponse(
    string AccountCode,
    string AccountLabel,
    long FloatTargetMinor,
    long ClosingFloatMinor,
    long DifferenceMinor,
    string StateLabel,
    int CountedAccounts,
    int AccountCount);

public sealed record MoneyReconciliationResponse(
    string? ReconciliationNo,
    string AccountCode,
    string AccountName,
    string AccountLabel,
    string Title,
    string PeriodStart,
    string PeriodEnd,
    string PeriodLabel,
    string Basis,
    string Status,
    string StatusLabel,
    long OpeningMinor,
    long InMinor,
    long OutMinor,
    long ClosingMinor,
    int LineCount,
    List<MoneyReconciliationLineResponse> Lines,
    long? CountedClosingMinor,
    long? StatementClosingMinor,
    long? DeviceClosingMinor,
    long? ObservedClosingMinor,
    long? DifferenceMinor,
    string? StatementRef,
    string? Note,
    string? SweepDocument,
    string? SweepDocumentLabel,
    MoneyFloatResponse Float,
    string? LockedBy,
    string? LockedAt,
    string? AcceptedBy,
    string? AcceptedAt,
    string? AcceptanceReason,
    List<MoneyCheckResponse> Checks);

public sealed record MoneyReconciliationListResponse(
    List<MoneyReconciliationResponse> Reconciliations,
    int Count,
    List<MoneyCheckResponse> Checks);

public sealed record CashBookRowResponse(
    string AccountCode,
    string AccountName,
    string AccountKind,
    string AccountLabel,
    long OpeningMinor,
    long InMinor,
    long OutMinor,
    long ClosingMinor,
    long? ConfirmedMinor,
    long? VarianceMinor,
    string? ReconciledBy,
    string? AcceptedBy,
    string? AcceptedAt,
    string? ReconciliationNo,
    string Status,
    string StatusLabel,
    string? Note);

public sealed record CashBookTotalsResponse(
    long OpeningMinor,
    long InMinor,
    long OutMinor,
    long ClosingMinor);

public sealed record CashBookMovementResponse(
    string MovementNo,
    string Label,
    string? Reference,
    string AccountCode,
    string AccountLabel,
    string Kind,
    string Direction,
    long AmountMinor,
    string PostedAt,
    string PostedBy);

public sealed record CashBookResponse(
    string Date,
    string DateLabel,
    string Title,
    string Subtitle,
    string StatusLine,
    int AccountCount,
    int ReconciledAccounts,
    int CountedAccounts,
    List<CashBookRowResponse> Accounts,
    CashBookTotalsResponse Totals,
    List<CashBookMovementResponse> Movements,
    int MovementCount,
    long MoneyInTodayMinor,
    MoneyFloatResponse Float,
    List<MoneyCheckResponse> Checks);

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(MoneyAccountOpenRequest))]
[JsonSerializable(typeof(MoneyAccountResponse))]
[JsonSerializable(typeof(MoneyAccountListResponse))]
[JsonSerializable(typeof(MoneyMovementPostRequest))]
[JsonSerializable(typeof(MoneyMovementResponse))]
[JsonSerializable(typeof(MoneyMovementListResponse))]
[JsonSerializable(typeof(MoneyTransferPostRequest))]
[JsonSerializable(typeof(MoneyTransferLegResponse))]
[JsonSerializable(typeof(MoneyTransferResponse))]
[JsonSerializable(typeof(MoneyTransferListResponse))]
[JsonSerializable(typeof(MoneyReconciliationPostRequest))]
[JsonSerializable(typeof(MoneyReconciliationAcceptRequest))]
[JsonSerializable(typeof(MoneyReconciliationLineResponse))]
[JsonSerializable(typeof(MoneyFloatResponse))]
[JsonSerializable(typeof(MoneyReconciliationResponse))]
[JsonSerializable(typeof(MoneyReconciliationListResponse))]
[JsonSerializable(typeof(CashBookRowResponse))]
[JsonSerializable(typeof(CashBookTotalsResponse))]
[JsonSerializable(typeof(CashBookMovementResponse))]
[JsonSerializable(typeof(CashBookResponse))]
[JsonSerializable(typeof(MoneyCheckResponse))]
public partial class CashBookJsonContext : JsonSerializerContext;
