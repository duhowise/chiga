using System.Text.Json.Serialization;

namespace Chiga.Core;

public sealed class PayoutPostRequest
{
    public string? BillDocNo { get; set; }
    public long? AmountMinor { get; set; }
    public string? AccountCode { get; set; }
    public string? BusinessDate { get; set; }
    public string? Reference { get; set; }
    public string? Note { get; set; }
    public string? VoucherNo { get; set; }
}

public sealed record PayablesCheckResponse(string Label, string Value, bool Holds);

public sealed record PayableRowResponse(
    string Payable,
    string SupplierCode,
    string SupplierName,
    string Bill,
    string Description,
    string Due,
    string DueLabel,
    string Ageing,
    long BalanceMinor);

public sealed record PayablesRegisterResponse(
    string AsOf,
    string AsOfLabel,
    string StatusLine,
    string Banner,
    int BillsCount,
    long TotalMinor,
    long PastDueMinor,
    long BilledMinor,
    long UnbilledMinor,
    long PayablesMinor,
    long LedgerAccount2100Minor,
    long CheckDifferenceMinor,
    List<PayableRowResponse> Rows,
    string ChoiceSubtitle,
    string TieLabel,
    List<PayablesCheckResponse> Checks);

public sealed record PayoutResponse(
    string VoucherNo,
    string Status,
    string BillDocNo,
    string SupplierCode,
    string SupplierName,
    string BillDescription,
    string BillDue,
    string BillDueLabel,
    long BillOpenBeforeMinor,
    long PaidMinor,
    long DiscountMinor,
    long AllocatedMinor,
    long BillOpenAfterMinor,
    string AccountCode,
    string AccountName,
    string AccountLabel,
    string ChartAccountLabel,
    long CashBeforeMinor,
    long CashAfterMinor,
    long PayablesBeforeMinor,
    long PayablesAfterMinor,
    string Currency,
    string BusinessDate,
    string BusinessDateLabel,
    string PostedAt,
    string PostedBy,
    string? Reference,
    string? Note,
    long CashMovedMinor,
    string SubmitLine,
    List<PayablesCheckResponse> Checks);

public sealed record PayoutListResponse(List<PayoutResponse> Items, int Count);

public sealed class UtilitySchedulePostRequest
{
    public string? SupplierCode { get; set; }
    public string? AccountRef { get; set; }
    public string? CostKind { get; set; }
    public string? NextDue { get; set; }
    public string? Frequency { get; set; }
    public string? State { get; set; }
}

public sealed record UtilityScheduleResponse(
    string ScheduleNo,
    string SupplierCode,
    string SupplierName,
    string AccountRef,
    string CostKind,
    string NextDue,
    string NextDueLabel,
    string Frequency,
    string State,
    string CreatedBy,
    string CreatedAt,
    string SubmitLine,
    List<PayablesCheckResponse> Checks);

public sealed record UtilityScheduleListResponse(List<UtilityScheduleResponse> Items, int Count);

public sealed class UtilityAccrualPostRequest
{
    public string? SupplierCode { get; set; }
    public string? AccountRef { get; set; }
    public string? CostKind { get; set; }
    public string? PeriodStart { get; set; }
    public string? PeriodEnd { get; set; }
}

public sealed record UtilityAccrualResponse(
    string AccrualNo,
    string SupplierCode,
    string SupplierName,
    string? AccountRef,
    string CostKind,
    string PeriodStart,
    string PeriodEnd,
    string PeriodLabel,
    string Basis,
    string SourceBillDoc,
    string SourceQuantity,
    string SourceUnit,
    long SourceAmountMinor,
    long AmountMinor,
    string Currency,
    string RaisedBy,
    string RaisedAt,
    string State,
    string? ReversedByBillDoc,
    string? ReversedAt,
    string? DifferenceDocNo,
    long DifferenceMinor,
    string SubmitLine,
    List<PayablesCheckResponse> Checks);

public sealed record UtilityAccrualListResponse(List<UtilityAccrualResponse> Items, int Count);

public sealed record UtilityLaneResponse(
    string Caption,
    string Value,
    string Basis,
    bool Live);

public sealed record UtilityRowResponse(
    string Month,
    string Utility,
    string Bill,
    string Quantity,
    long? AmountMinor,
    string Due,
    string DueLabel,
    string Status);

public sealed record UtilityMonthResponse(
    string Month,
    string PeriodStart,
    string PeriodEnd,
    string PeriodLabel,
    string MonthLabel,
    string AsOf,
    string StatusLine,
    string Subtitle,
    List<UtilityLaneResponse> Lanes,
    List<UtilityRowResponse> Rows,
    int RowCount,
    int ReceivedCount,
    int AccruedCount,
    int MissingCount,
    int ExpectedCount,
    int WaivedCount,
    long UtilityTotalMinor,
    long ElectricityTotalMinor,
    long WaterTotalMinor,
    long AccruedMinor,
    long DifferenceMinor,
    List<UtilityAccrualResponse> Accruals,
    List<PayablesCheckResponse> Checks);

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(PayoutPostRequest))]
[JsonSerializable(typeof(PayoutResponse))]
[JsonSerializable(typeof(PayoutListResponse))]
[JsonSerializable(typeof(PayableRowResponse))]
[JsonSerializable(typeof(PayablesRegisterResponse))]
[JsonSerializable(typeof(PayablesCheckResponse))]
[JsonSerializable(typeof(UtilitySchedulePostRequest))]
[JsonSerializable(typeof(UtilityScheduleResponse))]
[JsonSerializable(typeof(UtilityScheduleListResponse))]
[JsonSerializable(typeof(UtilityAccrualPostRequest))]
[JsonSerializable(typeof(UtilityAccrualResponse))]
[JsonSerializable(typeof(UtilityAccrualListResponse))]
[JsonSerializable(typeof(UtilityLaneResponse))]
[JsonSerializable(typeof(UtilityRowResponse))]
[JsonSerializable(typeof(UtilityMonthResponse))]
public partial class PayablesJsonContext : JsonSerializerContext
{
}
