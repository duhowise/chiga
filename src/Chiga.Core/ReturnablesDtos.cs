using System.Text.Json.Serialization;

namespace Chiga.Core;

public sealed class ReturnableDepositRequest
{
    public string? BusinessDate { get; set; }
    public string? CustomerCode { get; set; }
    public string? CustomerName { get; set; }
    public string? ProductSku { get; set; }
    public string? ContainerKind { get; set; }
    public int? Quantity { get; set; }
    public long? DepositMinor { get; set; }
    public string? AccountCode { get; set; }
    public string? Reference { get; set; }
    public string? Evidence { get; set; }
}

public sealed class ReturnableReturnRequest
{
    public string? BusinessDate { get; set; }
    public string? CustomerCode { get; set; }
    public string? ProductSku { get; set; }
    public string? ContainerKind { get; set; }
    public int? Quantity { get; set; }
    public int? MissingQuantity { get; set; }
    public long? RefundMinor { get; set; }
    public string? AccountCode { get; set; }
    public string? Reference { get; set; }
    public string? Evidence { get; set; }
}

public sealed record ReturnableMovementResponse(
    string EntryNo,
    string Kind,
    string BusinessDate,
    string CustomerCode,
    string CustomerName,
    string ProductSku,
    string ProductName,
    string ContainerKind,
    int Quantity,
    int MissingQuantity,
    long DepositChangeMinor,
    long RefundMinor,
    long ForfeitMinor,
    string? MovementNo,
    string? RefundMovementNo,
    string Evidence,
    string CreatedBy,
    string CreatedAt);

public sealed record ReturnableCustodyResponse(
    string CustomerCode,
    string CustomerName,
    string ProductSku,
    string ProductName,
    string ContainerKind,
    int QuantityWithCustomer,
    long DepositHeldMinor);

public sealed record ReturnablesSummaryResponse(
    List<ReturnableCustodyResponse> Custody,
    List<ReturnableMovementResponse> Movements,
    int ContainersWithCustomers,
    long DepositHeldMinor,
    string Currency);

public sealed record ReturnablePostingResponse(
    ReturnableMovementResponse Movement,
    ReturnableCustodyResponse? Custody,
    int ContainersWithCustomers,
    long DepositHeldMinor,
    string Currency);

public sealed class ReturnableLedgerEntry
{
    public string EntryNo { get; set; } = string.Empty;
    public string Kind { get; set; } = string.Empty;
    public string BusinessDate { get; set; } = string.Empty;
    public string CustomerCode { get; set; } = string.Empty;
    public string CustomerName { get; set; } = string.Empty;
    public string ProductSku { get; set; } = string.Empty;
    public string ProductName { get; set; } = string.Empty;
    public string ContainerKind { get; set; } = string.Empty;
    public int Quantity { get; set; }
    public int ReturnedQuantity { get; set; }
    public int MissingQuantity { get; set; }
    public long DepositChangeMinor { get; set; }
    public long RefundMinor { get; set; }
    public long ForfeitMinor { get; set; }
    public string? MovementNo { get; set; }
    public string? RefundMovementNo { get; set; }
    public string? Reference { get; set; }
    public string Evidence { get; set; } = string.Empty;
    public string CreatedBy { get; set; } = string.Empty;
    public string CreatedAt { get; set; } = string.Empty;
}

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(ReturnableDepositRequest))]
[JsonSerializable(typeof(ReturnableReturnRequest))]
[JsonSerializable(typeof(ReturnableMovementResponse))]
[JsonSerializable(typeof(ReturnableCustodyResponse))]
[JsonSerializable(typeof(ReturnablesSummaryResponse))]
[JsonSerializable(typeof(ReturnablePostingResponse))]
[JsonSerializable(typeof(ReturnableLedgerEntry))]
[JsonSerializable(typeof(List<ReturnableLedgerEntry>))]
public partial class ReturnablesJsonContext : JsonSerializerContext
{
}
