using System.Text.Json.Serialization;

namespace Chiga.Core;

public sealed class CloseReasonRequest
{
    public string? Reason { get; set; }
}

public sealed class ReportSignatureRequest
{
    public string? Kind { get; set; }
    public string? Date { get; set; }
    public string? Month { get; set; }
}

public sealed record CloseTermResponse(
    string Name,
    string Operator,
    long Value);

public sealed record CloseCheckResponse(
    string Label,
    long LeftMinorOrQty,
    long RightMinorOrQty,
    long DifferenceMinorOrQty,
    bool Balanced,
    string DifferenceLabel,
    string State,
    List<CloseTermResponse> Terms);

public sealed record ClosePositionsResponse(
    long InStockMinor,
    long InCashMinor,
    long InDebtMinor,
    long TotalMinor,
    string Currency);

public sealed record CloseRoutesResponse(
    int Trips,
    int Vehicles,
    int StopsPlanned,
    int StopsServed,
    int StopsSkipped,
    int BagsLoaded,
    int BagsDelivered,
    int BagsReturned);

public sealed record CloseAcceptedDifferenceResponse(
    string ReconciliationNo,
    string AccountCode,
    string AccountName,
    string AccountKind,
    long CountedMinor,
    long LedgerMinor,
    long DifferenceMinor,
    string Reason,
    string AcceptedBy,
    string AcceptedAt,
    string AcceptedAtLabel);

public sealed record CloseBlockerResponse(
    string Code,
    string Label,
    string Detail);

public sealed record CloseCheckRowResponse(
    string Code,
    string Label,
    string Value,
    string State,
    bool Clear);

public sealed record DayCloseReopenResponse(
    string Reason,
    string ReopenedBy,
    string ReopenedAt,
    string ReopenedAtLabel);

public sealed record CloseRunResponse(
    string RunNo,
    string Batch,
    long GoodBags,
    long TotalRunCostMinor,
    double CostPerGoodBagMinor,
    string CostPerGoodBagLabel);

public sealed record DayCloseReportResponse(
    string BusinessDate,
    string DateLabel,
    string PeriodLabel,
    string Basis,
    string Currency,
    string Status,
    string StatusLabel,
    string StatusBarLabel,
    string Subtitle,
    CloseCheckResponse Bags,
    CloseCheckResponse Money,
    ClosePositionsResponse Positions,
    long DebtorsRowsTotalMinor,
    string DebtorsTieLabel,
    bool DebtorsTieHolds,
    List<DayCloseDebtor> Debtors,
    List<CloseBlockerResponse> Blockers,
    List<CloseCheckRowResponse> Rows,
    List<CloseAcceptedDifferenceResponse> AcceptedDifferences,
    long AcceptedDifferenceMinor,
    CloseRoutesResponse Routes,
    int TripsSettled,
    int TripsTotal,
    List<CloseRunResponse> Runs,
    string CostPerGoodBagLabel,
    string CostBasisLabel,
    int OpeningDepotBags,
    int ProducedBags,
    int ClosingDepotBags,
    int RecalledBackBags,
    long GrossProfitMinor,
    long NetProfitMinor,
    string ProfitLabel,
    string VarianceLabel,
    int CashAccountsTotal,
    int CashAccountsCounted,
    string? LastCountedAt,
    string? LastCountedLabel,
    bool IsBalanced,
    bool CanClose,
    string? ClosedBy,
    string? ClosedAt,
    string? ClosedAtLabel,
    string? ShopName,
    string? ReopenedBy,
    string? ReopenedAt,
    string? ReopenReason,
    int Attempt,
    List<DayCloseReopenResponse> Reopens,
    string MappingVersion,
    string DocumentsRead);

public sealed record DayCloseListResponse(
    List<DayCloseReportResponse> Items,
    int Count);

public sealed record DayCloseProofCheckResponse(
    string Kind,
    int Attempt,
    string Label,
    long Difference,
    string DifferenceLabel,
    bool Balanced);

public sealed record DayCloseProofRowResponse(
    string Label,
    string Value);

public sealed record DayCloseProofResponse(
    string BusinessDate,
    string PeriodLabel,
    string Status,
    string StatusLabel,
    string MappingVersion,
    string DocumentsRead,
    int RunsCount,
    int TripsCount,
    int ReceiptsCount,
    int InvoicesCount,
    int Attempt,
    List<DayCloseProofCheckResponse> Checks,
    List<DayCloseProofRowResponse> Rows,
    List<DayCloseReopenResponse> Reopens,
    string? ClosedBy,
    string? ClosedAt,
    string ClosedByLabel,
    string? ShopName,
    string? ReopenReason);

public sealed record PeriodBlockerResponse(
    string Code,
    string Label,
    string Detail,
    string State,
    bool Clear);

public sealed record PeriodReopenResponse(
    string Reason,
    string ReopenedBy,
    string ReopenedAt,
    string ReopenedAtLabel);

public sealed record PeriodDocumentCountResponse(
    string Kind,
    int Count);

public sealed record PeriodCloseResponse(
    string PeriodKey,
    string PeriodStart,
    string PeriodEnd,
    string MonthLabel,
    string PeriodLabel,
    string Basis,
    string Currency,
    string Status,
    string StatusLabel,
    string StatusChip,
    int DaysClosed,
    int DaysInMonth,
    int DaysRemaining,
    int TripsSettled,
    int TripsTotal,
    int WalletsReconciled,
    int WalletsTotal,
    long ReconciliationGapMinor,
    string ReconciliationGapLabel,
    int ReturnsFiled,
    int ReturnsTotal,
    List<PeriodBlockerResponse> Blockers,
    bool CanClose,
    string? ClosedBy,
    string? ClosedAt,
    string? ClosedAtLabel,
    string? ReopenedBy,
    string? ReopenedAt,
    string? ReopenReason,
    int Revision,
    string MappingVersion,
    long DebitMinor,
    long CreditMinor,
    long DifferenceMinor,
    long ReceivablesMinor,
    List<PeriodDocumentCountResponse> Documents,
    int DocumentCount,
    List<PeriodReopenResponse> Reopens);

public sealed record PeriodCloseListResponse(
    List<PeriodCloseResponse> Items,
    int Count);

public sealed record ReportSignatureRowResponse(
    string SignatureNo,
    string Role,
    string Actor,
    string SignedAt,
    string SignedAtLabel);

public sealed record ReportSignaturesResponse(
    string Kind,
    string PeriodStart,
    string PeriodEnd,
    string PeriodLabel,
    int Revision,
    string Status,
    string StatusLabel,
    bool AwaitingApproval,
    bool SignedOff,
    ReportSignatureRowResponse? Prepared,
    ReportSignatureRowResponse? Approved,
    List<ReportSignatureRowResponse> History);

public sealed record AuditTrailEntryRow(
    long Id,
    string RecordedAt,
    string Actor,
    string Object,
    string Action,
    string Reason,
    string Document,
    string Kind);

public sealed record AuditTrailRowResponse(
    long Id,
    string RecordedAt,
    string RecordedLabel,
    string Actor,
    string Object,
    string Action,
    string Reason,
    string Document,
    string Kind,
    string Source);

public sealed record AuditTrailResponse(
    string From,
    string To,
    string PeriodLabel,
    string Basis,
    string StatusLabel,
    DayCloseProofResponse? Proof,
    List<AuditTrailRowResponse> Rows,
    int Count,
    int DocumentCount,
    string Footer,
    List<CloseCheckRowResponse> Checks);

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(CloseReasonRequest))]
[JsonSerializable(typeof(ReportSignatureRequest))]
[JsonSerializable(typeof(CloseTermResponse))]
[JsonSerializable(typeof(CloseCheckResponse))]
[JsonSerializable(typeof(ClosePositionsResponse))]
[JsonSerializable(typeof(CloseRoutesResponse))]
[JsonSerializable(typeof(CloseAcceptedDifferenceResponse))]
[JsonSerializable(typeof(CloseBlockerResponse))]
[JsonSerializable(typeof(CloseCheckRowResponse))]
[JsonSerializable(typeof(DayCloseReopenResponse))]
[JsonSerializable(typeof(CloseRunResponse))]
[JsonSerializable(typeof(DayCloseDebtor))]
[JsonSerializable(typeof(DayCloseReportResponse))]
[JsonSerializable(typeof(DayCloseListResponse))]
[JsonSerializable(typeof(DayCloseProofCheckResponse))]
[JsonSerializable(typeof(DayCloseProofRowResponse))]
[JsonSerializable(typeof(DayCloseProofResponse))]
[JsonSerializable(typeof(PeriodBlockerResponse))]
[JsonSerializable(typeof(PeriodReopenResponse))]
[JsonSerializable(typeof(PeriodDocumentCountResponse))]
[JsonSerializable(typeof(PeriodCloseResponse))]
[JsonSerializable(typeof(PeriodCloseListResponse))]
[JsonSerializable(typeof(ReportSignatureRowResponse))]
[JsonSerializable(typeof(ReportSignaturesResponse))]
[JsonSerializable(typeof(AuditTrailEntryRow))]
[JsonSerializable(typeof(AuditTrailRowResponse))]
[JsonSerializable(typeof(AuditTrailResponse))]
public partial class CloseJsonContext : JsonSerializerContext
{
}
