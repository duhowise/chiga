namespace Chiga.Core;

// Batch allocation lineage ------------------------------------------------

public sealed class BatchAllocationCreateRequest
{
    public string? Kind { get; set; }
    public int? Bags { get; set; }
    public string? TripNo { get; set; }
    public int? StopSeq { get; set; }
    public string? CustomerCode { get; set; }
    public string? VehiclePlate { get; set; }
    public string? RiderName { get; set; }
    public string? Documents { get; set; }
    public long? ValueMinor { get; set; }
    public string? OccurredOn { get; set; }
}

public sealed record BatchAllocationResponse(
    long Id,
    string BatchCode,
    string Kind,
    int Bags,
    string? TripNo,
    int? StopSeq,
    string? CustomerCode,
    string? CustomerName,
    string? VehiclePlate,
    string? RiderName,
    string? Documents,
    long? ValueMinor,
    string OccurredOn,
    string CreatedBy,
    string CreatedAt);

public sealed record BatchResponse(
    string Code,
    string RunNo,
    string ProductSku,
    string ProductName,
    int GoodBags,
    long CostPerGoodBagMinor,
    string Currency,
    string ExpiryDate,
    int ShelfLifeDays,
    string ReleasedAt,
    string ReleasedBy,
    string? FilmLot,
    bool Recalled,
    string? RecallNo)
{
    public string UnitLabel { get; init; } = "bag";
    public int UnitsPerSellable { get; init; } = 1;
    public string CapacityUnit { get; init; } = "bags/hour";
}

public sealed record BatchListResponse(List<BatchResponse> Items, int Total);

public sealed record BatchTraceRowResponse(
    long StopId,
    int StopSeq,
    string TripNo,
    string CustomerCode,
    string CustomerName,
    string? VehiclePlate,
    string? RiderName,
    int DeliveredBags,
    int ReturnedBags,
    string? Documents,
    long ValueMinor);

public sealed record BatchTraceTotalsResponse(
    int Stops,
    int Trips,
    int Vehicles,
    int Documents,
    int ServedStops,
    int SkippedStops,
    int DeliveredBags,
    int ReturnedBags,
    long ValueMinor);

public sealed record BatchDispositionResponse(
    int Delivered,
    int UnsoldReturns,
    int OnVehicle,
    int Undispatched,
    int Wasted,
    int Depot,
    int Quarantine);

public sealed record RecallCheckResponse(string Label, string Value, bool Holds);

public sealed record BatchTraceResponse(
    string Code,
    string RunNo,
    string BusinessDate,
    string Machine,
    string Shift,
    string Operator,
    string ProductSku,
    string ProductName,
    int GoodBags,
    long CostPerGoodBagMinor,
    string Currency,
    long BatchValueMinor,
    string ExpiryDate,
    int ShelfLifeDays,
    string ReleasedAt,
    string ReleasedBy,
    string? FilmLot,
    string RunStatus,
    bool Recalled,
    BatchDispositionResponse Disposition,
    List<BatchTraceRowResponse> Rows,
    BatchTraceTotalsResponse Totals,
    RecallResponse? Recall,
    List<RecallCheckResponse> Checks);

// Recalls and notices -----------------------------------------------------

public sealed class RecallCreateRequest
{
    public string? Reason { get; set; }
}

public sealed record RecallCustodyRowResponse(
    string Custody,
    int Bags,
    long ValueMinor,
    string Action,
    string StockMovement);

public sealed record RecallMoneyRowResponse(
    long StopId,
    string TripNo,
    int StopSeq,
    string CustomerCode,
    string CustomerName,
    string Kind,
    string DocNo,
    int SettledBags,
    long GrossMinor,
    long TaxMinor,
    long RefundMinor,
    long? LossAtCostMinor,
    string BusinessDate,
    string PostedAt,
    string PostedBy);

public sealed record RecallMoneyResponse(
    int Documents,
    int SettledBags,
    long GrossMinor,
    long TaxMinor,
    long RefundMinor,
    long? LossAtCostMinor,
    string Currency,
    List<RecallMoneyRowResponse> Rows,
    List<RecallCheckResponse> Checks);

public sealed record RecallResponse(
    string RecallNo,
    string BatchCode,
    string BatchExpiryDate,
    string Reason,
    string Status,
    int GoodBags,
    string RaisedOn,
    string RaisedAt,
    string RaisedBy,
    string? ClosedAt,
    string? ClosedBy,
    long CostPerGoodBagMinor,
    string Currency,
    long ValueMinor,
    int DeliveredBags,
    int DepotBags,
    int VehicleBags,
    int QuarantinedBags,
    int WastedBags,
    int ToldStops,
    int UnreachableStops,
    int PendingStops,
    int CustomerReturns,
    int WrittenOff,
    int WithCustomers,
    List<RecallCustodyRowResponse> Custody,
    List<RecallCheckResponse> Checks,
    RecallMoneyResponse? Money);

public sealed class RecallNoticeRecordRequest
{
    public long? StopId { get; set; }
    public string? Outcome { get; set; }
    public int? Bags { get; set; }
    public string? Note { get; set; }
}

public sealed record RecallNoticeRowResponse(
    long StopId,
    string TripNo,
    int StopSeq,
    string CustomerCode,
    string CustomerName,
    string? Phone,
    int Bags,
    string State,
    string Action,
    int ReturnedBags,
    int WrittenOffBags,
    string? NotedAt,
    string? NotedBy,
    string? Note);

public sealed record RecallNoticesResponse(
    string RecallNo,
    string BatchCode,
    string AsOfDate,
    int Stops,
    int Bags,
    int Told,
    int Unreachable,
    int Pending,
    int ReturnedBags,
    int WrittenOffBags,
    List<RecallNoticeRowResponse> Rows,
    List<RecallCheckResponse> Checks);
