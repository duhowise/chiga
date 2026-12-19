using System.Text.Json.Serialization;

namespace Chiga.Core;

public sealed class ConsignmentSendRequest
{
    public string? BusinessDate { get; set; }
    public string? CustomerCode { get; set; }
    public string? CustomerName { get; set; }
    public string? ProductSku { get; set; }
    public string? BatchCode { get; set; }
    public int? Quantity { get; set; }
    public long? UnitPriceMinor { get; set; }
    public int? SettlementDueDays { get; set; }
    public string? Evidence { get; set; }
}

public sealed class ConsignmentSettleRequest
{
    public string? BusinessDate { get; set; }
    public int? Quantity { get; set; }
    public long? UnitPriceMinor { get; set; }
    public string? Evidence { get; set; }
    public string? Reference { get; set; }
}

public sealed class ConsignmentReturnRequest
{
    public string? BusinessDate { get; set; }
    public int? Quantity { get; set; }
    public string? Evidence { get; set; }
    public string? Reference { get; set; }
}

public sealed record ConsignmentMovementResponse(
    string ConsignmentNo,
    string Kind,
    string BusinessDate,
    int Quantity,
    string? DocNo,
    string Evidence,
    string CreatedBy,
    string CreatedAt);

public sealed record ConsignmentHeaderResponse(
    string ConsignmentNo,
    string BusinessDate,
    string CustomerCode,
    string CustomerName,
    string ProductSku,
    string ProductName,
    string BatchCode,
    int QuantitySent,
    int QuantitySold,
    int QuantityReturned,
    int QuantityOutstanding,
    long UnitPriceMinor,
    long ValueOutstandingMinor,
    string Currency,
    string? DueDate,
    string Status,
    string Evidence,
    string CreatedBy,
    string CreatedAt,
    List<ConsignmentMovementResponse> Movements);

public sealed record ConsignmentListResponse(
    List<ConsignmentHeaderResponse> Items,
    int Total,
    int OpenQuantity,
    long ValueOutstandingMinor);

public sealed record ConsignmentAgingRowResponse(
    string ConsignmentNo,
    string CustomerCode,
    string CustomerName,
    string BusinessDate,
    string DueDate,
    int DaysOutstanding,
    int QuantityOutstanding,
    long ValueOutstandingMinor,
    string Bucket);

public sealed record ConsignmentAgingResponse(
    string AsOfDate,
    List<ConsignmentAgingRowResponse> Rows,
    int TotalQuantity,
    long TotalValueMinor)
{
    public int CurrentQuantity => Rows.Where(row => row.Bucket == "current").Sum(row => row.QuantityOutstanding);
    public int Days1To30Quantity => Rows.Where(row => row.Bucket == "1-30").Sum(row => row.QuantityOutstanding);
    public int Days31To60Quantity => Rows.Where(row => row.Bucket == "31-60").Sum(row => row.QuantityOutstanding);
    public int Days61To90Quantity => Rows.Where(row => row.Bucket == "61-90").Sum(row => row.QuantityOutstanding);
    public int Over90Quantity => Rows.Where(row => row.Bucket == "over90").Sum(row => row.QuantityOutstanding);
}

public sealed record ConsignmentSettlementResponse(
    ConsignmentHeaderResponse Consignment,
    string InvoiceDocNo,
    int Quantity,
    long TotalMinor);

public sealed class ConsignmentHeaderRecord
{
    public string ConsignmentNo { get; set; } = string.Empty;
    public string BusinessDate { get; set; } = string.Empty;
    public string CustomerCode { get; set; } = string.Empty;
    public string CustomerName { get; set; } = string.Empty;
    public string ProductSku { get; set; } = string.Empty;
    public string ProductName { get; set; } = string.Empty;
    public string BatchCode { get; set; } = string.Empty;
    public int QuantitySent { get; set; }
    public int QuantitySold { get; set; }
    public int QuantityReturned { get; set; }
    public long UnitPriceMinor { get; set; }
    public string Currency { get; set; } = "GHS";
    public string? DueDate { get; set; }
    public string Evidence { get; set; } = string.Empty;
    public string CreatedBy { get; set; } = string.Empty;
    public string CreatedAt { get; set; } = string.Empty;
    public List<ConsignmentMovementRecord> Movements { get; set; } = new();
}

public sealed class ConsignmentMovementRecord
{
    public string Kind { get; set; } = string.Empty;
    public string BusinessDate { get; set; } = string.Empty;
    public int Quantity { get; set; }
    public string? DocNo { get; set; }
    public string Evidence { get; set; } = string.Empty;
    public string CreatedBy { get; set; } = string.Empty;
    public string CreatedAt { get; set; } = string.Empty;
}

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(ConsignmentSendRequest))]
[JsonSerializable(typeof(ConsignmentSettleRequest))]
[JsonSerializable(typeof(ConsignmentReturnRequest))]
[JsonSerializable(typeof(ConsignmentMovementResponse))]
[JsonSerializable(typeof(ConsignmentHeaderResponse))]
[JsonSerializable(typeof(ConsignmentListResponse))]
[JsonSerializable(typeof(ConsignmentAgingRowResponse))]
[JsonSerializable(typeof(ConsignmentAgingResponse))]
[JsonSerializable(typeof(ConsignmentSettlementResponse))]
[JsonSerializable(typeof(ConsignmentHeaderRecord))]
[JsonSerializable(typeof(ConsignmentMovementRecord))]
[JsonSerializable(typeof(List<ConsignmentHeaderRecord>))]
public partial class ConsignmentJsonContext : JsonSerializerContext
{
}
