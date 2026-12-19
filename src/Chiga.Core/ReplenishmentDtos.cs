using System.Text.Json.Serialization;

namespace Chiga.Core;

public sealed class ReplenishmentSettingRequest
{
    public string? Material { get; set; }
    public decimal? ReorderPointQuantity { get; set; }
    public decimal? CoverDays { get; set; }
    public string? Unit { get; set; }
}

public sealed record ReplenishmentSettingResponse(
    string Material,
    decimal ReorderPointQuantity,
    decimal CoverDays,
    string Unit);

public sealed class PurchaseOrderCreateRequest
{
    public string? PoNo { get; set; }
    public string? SupplierCode { get; set; }
    public string? SupplierName { get; set; }
    public string? Material { get; set; }
    public decimal? Quantity { get; set; }
    public string? Unit { get; set; }
    public long? UnitCostMinor { get; set; }
    public string? Currency { get; set; }
    public string? OrderDate { get; set; }
    public string? ExpectedDate { get; set; }
    public string? Note { get; set; }
}

public sealed class PurchaseOrderReceiveRequest
{
    public string? GoodsReceivedDocNo { get; set; }
}

public sealed record PurchaseOrderResponse(
    string PoNo,
    string SupplierCode,
    string SupplierName,
    string Material,
    decimal Quantity,
    string Unit,
    long UnitCostMinor,
    string Currency,
    string Status,
    string StatusLabel,
    string OrderDate,
    string? ExpectedDate,
    string? GoodsReceivedDocNo,
    string? Note,
    string CreatedBy,
    string CreatedAt,
    string? SentAt,
    string? SentBy,
    string? ReceivedAt,
    string? ReceivedBy);

public sealed record ReplenishmentSettingsResponse(
    List<ReplenishmentSettingResponse> Items);

public sealed record PurchaseOrderListResponse(
    List<PurchaseOrderResponse> Items,
    int Count);

public sealed record ReplenishmentMaterialResponse(
    string Material,
    string Unit,
    decimal OnHandQuantity,
    decimal ReorderPointQuantity,
    decimal CoverDays,
    decimal AverageDailyUse,
    decimal? DaysCover,
    decimal OpenOrderQuantity,
    string State,
    string StateLabel);

public sealed record ReplenishmentDashboardResponse(
    string AsOf,
    int Count,
    int LowCount,
    List<ReplenishmentMaterialResponse> Items);

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(ReplenishmentSettingRequest))]
[JsonSerializable(typeof(ReplenishmentSettingResponse))]
[JsonSerializable(typeof(List<ReplenishmentSettingResponse>))]
[JsonSerializable(typeof(PurchaseOrderCreateRequest))]
[JsonSerializable(typeof(PurchaseOrderReceiveRequest))]
[JsonSerializable(typeof(PurchaseOrderResponse))]
[JsonSerializable(typeof(List<PurchaseOrderResponse>))]
[JsonSerializable(typeof(ReplenishmentSettingsResponse))]
[JsonSerializable(typeof(PurchaseOrderListResponse))]
[JsonSerializable(typeof(ReplenishmentMaterialResponse))]
[JsonSerializable(typeof(ReplenishmentDashboardResponse))]
[JsonSerializable(typeof(List<ReplenishmentMaterialResponse>))]
public partial class ReplenishmentJsonContext : JsonSerializerContext;
