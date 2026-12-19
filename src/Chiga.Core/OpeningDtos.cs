using System.Text.Json.Serialization;

namespace Chiga.Core;

public sealed class OpeningCustomerDebtRequest
{
    public string? BusinessDate { get; set; }
    public string? CustomerCode { get; set; }
    public string? CustomerName { get; set; }
    public long? AmountMinor { get; set; }
    public string? Currency { get; set; }
    public string? DueDate { get; set; }
    public string? Evidence { get; set; }
}

public sealed class OpeningSupplierBalanceRequest
{
    public string? BusinessDate { get; set; }
    public string? SupplierCode { get; set; }
    public string? SupplierName { get; set; }
    public long? AmountMinor { get; set; }
    public string? Currency { get; set; }
    public string? DueDate { get; set; }
    public string? Evidence { get; set; }
}

public sealed class OpeningCashRequest
{
    public string? BusinessDate { get; set; }
    public string? AccountCode { get; set; }
    public string? AccountName { get; set; }
    public string? AccountKind { get; set; }
    public long? AmountMinor { get; set; }
    public string? Currency { get; set; }
    public string? Evidence { get; set; }
}

public sealed class OpeningFinishedGoodsRequest
{
    public string? BusinessDate { get; set; }
    public string? BatchCode { get; set; }
    public string? ProductSku { get; set; }
    public string? ProductName { get; set; }
    public long? GoodBags { get; set; }
    public long? CostPerGoodBagMinor { get; set; }
    public string? ExpiryDate { get; set; }
    public string? Currency { get; set; }
    public string? Evidence { get; set; }
}

public sealed class OpeningLockRequest
{
    public string? Evidence { get; set; }
}

public sealed record OpeningDocumentResponse(
    string OpeningNo,
    string Kind,
    string BusinessDate,
    string Subject,
    string ReferenceNo,
    long AmountMinor,
    long Quantity,
    string Currency,
    string Evidence,
    string CreatedBy,
    string CreatedAt);

public sealed record OpeningSummaryResponse(
    string? GoLiveDate,
    bool Locked,
    string? LockedAt,
    string? LockedBy,
    int Count,
    long AmountMinor,
    List<OpeningDocumentResponse> Documents);

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(OpeningCustomerDebtRequest))]
[JsonSerializable(typeof(OpeningSupplierBalanceRequest))]
[JsonSerializable(typeof(OpeningCashRequest))]
[JsonSerializable(typeof(OpeningFinishedGoodsRequest))]
[JsonSerializable(typeof(OpeningLockRequest))]
[JsonSerializable(typeof(OpeningDocumentResponse))]
[JsonSerializable(typeof(List<OpeningDocumentResponse>))]
[JsonSerializable(typeof(OpeningSummaryResponse))]
public partial class OpeningJsonContext : JsonSerializerContext;
