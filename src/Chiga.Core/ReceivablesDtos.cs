using System.Text.Json.Serialization;

namespace Chiga.Core;

public sealed class WriteOffPostRequest
{
    public string? InvoiceDocNo { get; set; }
    public long? AmountMinor { get; set; }
    public string? BusinessDate { get; set; }
    public string? Reason { get; set; }
    public string? Note { get; set; }
}

public sealed record ReceivablesCheckResponse(string Label, string Value, bool Holds);

public sealed record DebtorRowResponse(
    string CustomerCode,
    string CustomerName,
    string? Phone,
    string Route,
    string RouteName,
    long BalanceMinor,
    long CreditMinor,
    long CurrentMinor,
    long Days1To30Minor,
    long Days31To60Minor,
    long Days61To90Minor,
    long Over90Minor,
    string? OldestDueDate,
    string OldestDueLabel,
    long LimitMinor,
    long AvailableMinor,
    string LastPaymentLabel,
    string? LastPaymentDate,
    bool Overdue,
    bool OverLimit);

public sealed record DebtorsResponse(
    string AsOf,
    string AsOfLabel,
    string Filter,
    string? Search,
    int AllCount,
    int OverdueCount,
    int OverLimitCount,
    long TotalOwedMinor,
    long TotalCreditMinor,
    int CustomerOwedCount,
    string TotalLabel,
    string CreditsLabel,
    string MatchesLabel,
    bool MatchesOwnerView,
    List<DebtorRowResponse> Rows,
    int Count,
    long BalanceMinor,
    long CurrentMinor,
    long Days1To30Minor,
    long Days31To60Minor,
    long Days61To90Minor,
    long Over90Minor,
    string AgingNote,
    string ExcludesNote,
    string AllocationNote,
    List<ReceivablesCheckResponse> Checks);

public sealed record StatementInvoiceResponse(
    string Invoice,
    string Date,
    string Due,
    string DateLabel,
    string DueLabel,
    long InvoicedMinor,
    long PaidMinor,
    long CreditedMinor,
    long WrittenOffMinor,
    long OutstandingMinor);

public sealed record StatementAgingResponse(
    long CurrentMinor,
    long Days1To30Minor,
    long Days31To60Minor,
    long Days61To90Minor,
    long Over90Minor,
    long TotalMinor);

public sealed record StatementWriteOffResponse(
    string DocNo,
    string InvoiceDocNo,
    long AmountMinor,
    string BusinessDate,
    string Reason,
    string Note,
    string WrittenOffBy,
    string WrittenOffAt);

public sealed record CustomerStatementResponse(
    string DocumentType,
    string CustomerCode,
    string CustomerName,
    string? Phone,
    string RouteName,
    string PeriodStart,
    string PeriodEnd,
    string PeriodLabel,
    string AsOf,
    string AsOfLabel,
    string TermsLabel,
    string Currency,
    string CurrencyMark,
    long LimitMinor,
    long AvailableMinor,
    long OpeningMinor,
    long InvoicedMinor,
    long PaidMinor,
    long CreditedMinor,
    long WrittenOffMinor,
    long CreditBalanceMinor,
    long ClosingMinor,
    List<StatementInvoiceResponse> Invoices,
    int InvoiceCount,
    StatementAgingResponse Aging,
    List<StatementWriteOffResponse> WriteOffs,
    string PaymentTitle,
    string PaymentInstruction,
    string PaymentHint,
    string PreparedBy,
    string PreparedLabel,
    string FooterLeft,
    string FooterRight,
    string AgingNote,
    string ReprintNote,
    List<ReceivablesCheckResponse> Checks);

public sealed record WriteOffResponse(
    string DocNo,
    string InvoiceDocNo,
    string CustomerCode,
    string CustomerName,
    long AmountMinor,
    string Currency,
    string BusinessDate,
    string BusinessDateLabel,
    string Reason,
    string Note,
    string WrittenOffBy,
    string WrittenOffAt,
    long InvoicedMinor,
    long CreditedMinor,
    long PaidMinor,
    long WrittenOffBeforeMinor,
    long WrittenOffAfterMinor,
    long OutstandingBeforeMinor,
    long OutstandingAfterMinor,
    long DebtorsBeforeMinor,
    long DebtorsAfterMinor,
    long CashMovedMinor,
    string SubmitLine,
    List<ReceivablesCheckResponse> Checks);

public sealed record WriteOffListResponse(
    List<WriteOffResponse> Items,
    int Count);

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(WriteOffPostRequest))]
[JsonSerializable(typeof(DebtorsResponse))]
[JsonSerializable(typeof(DebtorRowResponse))]
[JsonSerializable(typeof(CustomerStatementResponse))]
[JsonSerializable(typeof(StatementInvoiceResponse))]
[JsonSerializable(typeof(StatementAgingResponse))]
[JsonSerializable(typeof(StatementWriteOffResponse))]
[JsonSerializable(typeof(WriteOffResponse))]
[JsonSerializable(typeof(WriteOffListResponse))]
[JsonSerializable(typeof(ReceivablesCheckResponse))]
public partial class ReceivablesJsonContext : JsonSerializerContext
{
}
