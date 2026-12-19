using System.Text.Json.Serialization;

namespace Chiga.Core;

public sealed class SaleDocumentPostRequest
{
    public string? TripNo { get; set; }
    public int? StopSeq { get; set; }
    public string? DocType { get; set; }
}

public sealed class CreditNotePostRequest
{
    public string? InvoiceDocNo { get; set; }
    public int? Bags { get; set; }
    public string? BusinessDate { get; set; }
    public string? Reason { get; set; }
    public string? Note { get; set; }
}

public sealed class PaymentPostRequest
{
    public string? CustomerCode { get; set; }
    public long? AmountMinor { get; set; }
    public string? Method { get; set; }
    public string? AccountCode { get; set; }
    public string? Reference { get; set; }
    public string? BusinessDate { get; set; }
    public string? Note { get; set; }
}

public sealed record SaleBatchAllocationResponse(
    string BatchCode,
    int Quantity,
    long UnitCostMinor,
    long CostMinor);

public sealed record SaleDocumentLineResponse(
    int Seq,
    string ProductSku,
    string ProductName,
    int Quantity,
    long UnitPriceMinor,
    long DiscountMinor,
    long TaxMinor,
    long LineTotalMinor,
    List<SaleBatchAllocationResponse> BatchAllocations);

public sealed record SaleDocumentCheckResponse(
    string Label,
    string Value,
    bool Holds);

public sealed record SaleCreditNoteLinkResponse(
    string DocNo,
    int Bags,
    long TotalMinor,
    string BusinessDate,
    string PostedAt,
    string PostedBy);

public sealed record SalePaymentLinkResponse(
    string PaymentNo,
    long AppliedMinor,
    string Method,
    string? Reference,
    string BusinessDate);

public sealed record SaleWriteOffLinkResponse(
    string DocNo,
    long AmountMinor,
    string BusinessDate,
    string Reason,
    string WrittenOffAt,
    string WrittenOffBy);

public sealed record SaleDocumentResponse(
    string DocNo,
    string DocType,
    string DocLabel,
    string Status,
    string BusinessDate,
    string? DueDate,
    string CustomerCode,
    string CustomerName,
    string TripNo,
    int StopSeq,
    string RiderName,
    string VehiclePlate,
    string Currency,
    string ProductSku,
    string ProductName,
    List<SaleDocumentLineResponse> Lines,
    long SubtotalMinor,
    long DiscountMinor,
    long TaxMinor,
    long TotalMinor,
    string TaxCode,
    string TaxLabel,
    long PaidCashMinor,
    long PaidMomoMinor,
    long CreditMinor,
    long VarianceMinor,
    long CostMinor,
    long GrossMarginMinor,
    long? CreditLimitMinor,
    long? LimitAfterMinor,
    long? OutstandingMinor,
    string? ReceiptDocNo,
    string? InvoiceDocNo,
    List<string> BatchCodes,
    List<SaleCreditNoteLinkResponse> CreditNotes,
    List<SalePaymentLinkResponse> Payments,
    List<SaleWriteOffLinkResponse> WriteOffs,
    string PostedAt,
    string PostedBy,
    List<SaleDocumentCheckResponse> Checks);

public sealed record SaleDocumentSummaryResponse(
    string DocNo,
    string DocType,
    string DocLabel,
    string CustomerCode,
    string CustomerName,
    string TripNo,
    int StopSeq,
    int Bags,
    long TotalMinor,
    string? ReceiptDocNo,
    string? InvoiceDocNo);

public sealed record SaleDocumentListResponse(
    List<SaleDocumentSummaryResponse> Items,
    int TotalDocuments,
    int ReceiptDocuments,
    int InvoiceDocuments,
    int Bags,
    long ValueMinor,
    List<SaleDocumentCheckResponse> Checks);

public sealed record CreditNoteResponse(
    string DocNo,
    string Status,
    string BusinessDate,
    string PostedAt,
    string PostedBy,
    string CustomerCode,
    string CustomerName,
    string InvoiceDocNo,
    long InvoiceInvoicedMinor,
    long InvoiceLeftOpenMinor,
    int Bags,
    long UnitPriceMinor,
    long CreditMinor,
    long DiscountMinor,
    long TaxMinor,
    long CreditNoteTotalMinor,
    long CreditBalanceMinor,
    long PaymentDueMinor,
    long ReceivablesAfterMinor,
    int OpenDebtorsCount,
    long OpenDebtorsMinor,
    int OtherDebtorsCount,
    long OtherDebtorsMinor,
    long CashMovedMinor,
    string ReceivableAccount,
    string RevenueAccount,
    string Reason,
    string? Note,
    List<string> PaymentDocNos,
    List<SaleDocumentCheckResponse> Checks);

public sealed record PaymentAllocationResponse(
    string InvoiceDocNo,
    long AppliedMinor);

public sealed record PaymentResponse(
    string PaymentNo,
    string Status,
    string CustomerCode,
    string CustomerName,
    long InvoiceOpenMinor,
    long CreditedMinor,
    long OwesBeforeMinor,
    long OwesAfterMinor,
    string? OldestDueDate,
    int OpenInvoiceCount,
    List<string> OpenInvoiceDocNos,
    long AmountMinor,
    long AppliedMinor,
    long UnappliedMinor,
    string Method,
    string AccountCode,
    string AccountName,
    string? AccountMsisdn,
    string? Reference,
    string BusinessDate,
    string ReceivedAt,
    string ReceivedBy,
    string? Note,
    long ReceivableEffectMinor,
    long CashEffectMinor,
    int DebtorsBeforeCount,
    long DebtorsBeforeMinor,
    int DebtorsAfterCount,
    long DebtorsAfterMinor,
    List<PaymentAllocationResponse> Allocations,
    List<string> InvoiceDocNos,
    List<string> CreditNoteDocNos,
    List<SaleDocumentCheckResponse> Checks);

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(SaleDocumentPostRequest))]
[JsonSerializable(typeof(CreditNotePostRequest))]
[JsonSerializable(typeof(PaymentPostRequest))]
[JsonSerializable(typeof(SaleBatchAllocationResponse))]
[JsonSerializable(typeof(SaleDocumentLineResponse))]
[JsonSerializable(typeof(SaleDocumentCheckResponse))]
[JsonSerializable(typeof(SaleCreditNoteLinkResponse))]
[JsonSerializable(typeof(SalePaymentLinkResponse))]
[JsonSerializable(typeof(SaleWriteOffLinkResponse))]
[JsonSerializable(typeof(SaleDocumentResponse))]
[JsonSerializable(typeof(SaleDocumentSummaryResponse))]
[JsonSerializable(typeof(SaleDocumentListResponse))]
[JsonSerializable(typeof(CreditNoteResponse))]
[JsonSerializable(typeof(PaymentAllocationResponse))]
[JsonSerializable(typeof(PaymentResponse))]
public partial class SalesJsonContext : JsonSerializerContext;
