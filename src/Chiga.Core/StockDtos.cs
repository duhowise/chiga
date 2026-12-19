using System.Text.Json.Serialization;

namespace Chiga.Core;

// Suppliers and supplier bills (W2-06) -------------------------------------

public sealed class SupplierCreateRequest
{
    public string? Code { get; set; }
    public string? Name { get; set; }
    public string? Type { get; set; }
}

public sealed record SupplierResponse(
    string Code,
    string Name,
    string Type,
    bool Active);

public sealed record SupplierListResponse(List<SupplierResponse> Items, int Total);

public sealed class SupplierBillLineCreateRequest
{
    public string? Item { get; set; }
    public string? CostKind { get; set; }
    public string? Lot { get; set; }
    public decimal? Quantity { get; set; }
    public string? Unit { get; set; }
    public long? UnitPriceMinor { get; set; }
    public long? TaxMinor { get; set; }
    public string? Currency { get; set; }
}

public sealed class SupplierBillCreateRequest
{
    public string? DocNo { get; set; }
    public string? SupplierCode { get; set; }
    public string? SupplierInvoiceNo { get; set; }
    public string? GoodsReceivedDocNo { get; set; }
    public string? Description { get; set; }
    public string? IssuedDate { get; set; }
    public string? DueDate { get; set; }
    public string? Basis { get; set; }
    public string? ServiceFrom { get; set; }
    public string? ServiceTo { get; set; }
    public string? Currency { get; set; }
    public string? Reference { get; set; }
    public string? Note { get; set; }
    public List<SupplierBillLineCreateRequest>? Lines { get; set; }
}

public sealed record SupplierBillLineResponse(
    int Seq,
    string Item,
    string CostKind,
    string? Lot,
    decimal Quantity,
    string Unit,
    long UnitPriceMinor,
    long NetMinor,
    long TaxMinor,
    long ValueMinor,
    string Currency);

public sealed record SupplierBillResponse(
    string DocNo,
    string SupplierCode,
    string SupplierName,
    string? SupplierInvoiceNo,
    string? GoodsReceivedDocNo,
    string Description,
    string IssuedDate,
    string DueDate,
    string Basis,
    string? ServiceFrom,
    string? ServiceTo,
    string Currency,
    long NetMinor,
    long TaxMinor,
    long TotalMinor,
    string Status,
    string? Reference,
    string? Note,
    List<SupplierBillLineResponse> Lines,
    long PaidMinor,
    long OutstandingMinor);

public sealed record SupplierBillListResponse(List<SupplierBillResponse> Items, int Total);

public sealed record BillLotEvidenceResponse(
    string Lot,
    decimal Received,
    string Unit,
    decimal Issued,
    decimal OnHand,
    long? UnitCostMinor,
    decimal BilledQuantity,
    bool Balances,
    bool CoveredByBill);

public sealed record SupplierBillDocumentResponse(
    SupplierBillResponse Bill,
    List<BillLotEvidenceResponse> Lots,
    List<StockCheckResponse> Checks);

// Goods received (W2-06) --------------------------------------------------

public sealed class GoodsReceivedLineCreateRequest
{
    public string? MaterialCode { get; set; }
    public string? Description { get; set; }
    public string? Lot { get; set; }
    public decimal? Quantity { get; set; }
    public string? Unit { get; set; }
    public long? UnitCostMinor { get; set; }
    public string? Currency { get; set; }
}

public sealed class GoodsReceivedCreateRequest
{
    public string? DocNo { get; set; }
    public string? BusinessDate { get; set; }
    public string? SupplierCode { get; set; }
    public string? DeliveryNote { get; set; }
    public string? BillRef { get; set; }
    public string? ReceivedBy { get; set; }
    public string? Location { get; set; }
    public string? Currency { get; set; }
    public string? Note { get; set; }
    public List<GoodsReceivedLineCreateRequest>? Lines { get; set; }
}

public sealed record GoodsReceivedLineResponse(
    int Seq,
    string MaterialCode,
    string Description,
    string Lot,
    decimal Quantity,
    string Unit,
    long UnitCostMinor,
    long ValueMinor,
    string Currency);

public sealed record GoodsReceivedResponse(
    string DocNo,
    string BusinessDate,
    string? SupplierCode,
    string? SupplierName,
    string DeliveryNote,
    string? BillRef,
    string ReceivedBy,
    string Location,
    string Status,
    string? Note,
    string Currency,
    int LinesCount,
    decimal TotalQuantity,
    long TotalValueMinor,
    List<GoodsReceivedLineResponse> Lines,
    List<StockCheckResponse> Checks);

public sealed record GoodsReceivedListResponse(
    List<GoodsReceivedResponse> Items,
    int Total,
    decimal TotalQuantity,
    long TotalValueMinor);

// Stock position, material day and stock issues (W2-06) -------------------

public sealed record StockCheckResponse(string Label, string Value, bool Holds);

public sealed record MaterialMovementRowResponse(
    string OccurredAt,
    string Document,
    string RefType,
    string Material,
    string? Lot,
    decimal Received,
    decimal Issued,
    string Bill,
    long ValueMinor,
    decimal OnHandAfter);

public sealed record MaterialDayResponse(
    string BusinessDate,
    string Currency,
    decimal OpeningKg,
    decimal ReceivedKg,
    decimal IssuedKg,
    decimal OnHandKg,
    long OpeningMinor,
    long ReceivedMinor,
    long IssuedMinor,
    long OnHandMinor,
    int MovementCount,
    List<MaterialMovementRowResponse> Rows,
    List<StockCheckResponse> Checks);

public sealed record StockLaneResponse(
    string Key,
    string Label,
    long ValueMinor,
    string Basis,
    bool Live);

public sealed record StockPositionRowResponse(
    string Item,
    string BatchLot,
    string? BestBefore,
    string Custody,
    decimal Quantity,
    string Unit,
    long UnitCostMinor,
    long ValueMinor);

public sealed record StockPositionTotalsResponse(
    int Lines,
    int Batches,
    int Lots,
    int Expiries,
    string Custody,
    string OnHand,
    long ValueMinor);

public sealed record StockCustodyResponse(
    int DepotBags,
    int OnVehicleBags,
    int QuarantineBags)
{
    public int ConsignmentBags { get; init; }
}

public sealed record StockPositionResponse(
    string AsOfDate,
    string Currency,
    List<StockLaneResponse> Lanes,
    List<StockPositionRowResponse> Rows,
    StockPositionTotalsResponse Totals,
    StockCustodyResponse Custody,
    List<StockCheckResponse> Checks);

public sealed record MaterialIssueListResponse(
    List<MaterialIssueResponse> Items,
    int Total,
    decimal TotalIssuedQuantity,
    decimal TotalConsumedQuantity,
    decimal TotalWipQuantity,
    long TotalValueMinor);

// Stock counts and transfers (W2-07) ---------------------------------------

public sealed class StockCountLineCreateRequest
{
    public string? ItemKind { get; set; }
    public string? Item { get; set; }
    public string? Lot { get; set; }
    public decimal? CountedQuantity { get; set; }
    public string? Unit { get; set; }
    public long? UnitCostMinor { get; set; }
    public string? Currency { get; set; }
}

public sealed class StockCountCreateRequest
{
    public string? DocNo { get; set; }
    public string? BusinessDate { get; set; }
    public string? CountedBy { get; set; }
    public string? Location { get; set; }
    public string? Note { get; set; }
    public List<StockCountLineCreateRequest>? Lines { get; set; }
}

public sealed record StockCountLineResponse(
    int Seq,
    string Item,
    string ItemKind,
    string Lot,
    decimal BookQuantity,
    decimal CountedQuantity,
    decimal Variance,
    string Unit,
    long UnitCostMinor,
    long ValueMinor,
    string Currency);

public sealed record StockCountTotalsResponse(
    int Lines,
    int Batches,
    int Lots,
    int VarianceLines,
    decimal CountedBags,
    long BookValueMinor,
    long CountedValueMinor,
    long VarianceValueMinor);

public sealed record StockCountResponse(
    string DocNo,
    string BusinessDate,
    string CountedBy,
    string Location,
    string Scope,
    string Status,
    string? Note,
    string CountedAt,
    List<StockCountLineResponse> Lines,
    StockCountTotalsResponse Totals,
    List<StockCheckResponse> Checks);

public sealed record StockCountListResponse(List<StockCountResponse> Items, int Total);

public sealed class StockTransferCreateRequest
{
    public string? BusinessDate { get; set; }
    public string? ItemKind { get; set; }
    public string? Item { get; set; }
    public string? Lot { get; set; }
    public string? FromLocation { get; set; }
    public string? ToLocation { get; set; }
    public decimal? Quantity { get; set; }
    public string? Reason { get; set; }
}

public sealed record StockTransferResponse(
    string DocNo,
    string BusinessDate,
    string ItemKind,
    string Item,
    string Lot,
    string Unit,
    string FromLocation,
    string ToLocation,
    decimal Quantity,
    string Reason,
    decimal FromBefore,
    decimal FromAfter,
    decimal ToBefore,
    decimal ToAfter,
    decimal TotalBefore,
    decimal TotalAfter,
    long UnitCostMinor,
    string Currency,
    string OccurredAt);

public sealed record StockTransferListResponse(List<StockTransferResponse> Items, int Total);

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(SupplierCreateRequest))]
[JsonSerializable(typeof(SupplierResponse))]
[JsonSerializable(typeof(SupplierListResponse))]
[JsonSerializable(typeof(SupplierBillLineCreateRequest))]
[JsonSerializable(typeof(SupplierBillCreateRequest))]
[JsonSerializable(typeof(SupplierBillLineResponse))]
[JsonSerializable(typeof(SupplierBillResponse))]
[JsonSerializable(typeof(SupplierBillListResponse))]
[JsonSerializable(typeof(BillLotEvidenceResponse))]
[JsonSerializable(typeof(SupplierBillDocumentResponse))]
[JsonSerializable(typeof(GoodsReceivedLineCreateRequest))]
[JsonSerializable(typeof(GoodsReceivedCreateRequest))]
[JsonSerializable(typeof(GoodsReceivedLineResponse))]
[JsonSerializable(typeof(GoodsReceivedResponse))]
[JsonSerializable(typeof(GoodsReceivedListResponse))]
[JsonSerializable(typeof(StockCheckResponse))]
[JsonSerializable(typeof(MaterialMovementRowResponse))]
[JsonSerializable(typeof(MaterialDayResponse))]
[JsonSerializable(typeof(StockLaneResponse))]
[JsonSerializable(typeof(StockPositionRowResponse))]
[JsonSerializable(typeof(StockPositionTotalsResponse))]
[JsonSerializable(typeof(StockCustodyResponse))]
[JsonSerializable(typeof(StockPositionResponse))]
[JsonSerializable(typeof(MaterialIssueLineResponse))]
[JsonSerializable(typeof(MaterialIssueResponse))]
[JsonSerializable(typeof(MaterialIssueListResponse))]
[JsonSerializable(typeof(StockCountLineCreateRequest))]
[JsonSerializable(typeof(StockCountCreateRequest))]
[JsonSerializable(typeof(StockCountLineResponse))]
[JsonSerializable(typeof(StockCountTotalsResponse))]
[JsonSerializable(typeof(StockCountResponse))]
[JsonSerializable(typeof(StockCountListResponse))]
[JsonSerializable(typeof(StockTransferCreateRequest))]
[JsonSerializable(typeof(StockTransferResponse))]
[JsonSerializable(typeof(StockTransferListResponse))]
public partial class StockJsonContext : JsonSerializerContext;
