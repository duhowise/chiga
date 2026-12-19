using System.Text.Json.Serialization;

namespace Chiga.Core;

// Canonical fixture input: mirrors the parts of
// docs/product/fixtures/ashaiman-tuesday.json the tenant DO stores. Unknown
// fixture fields are ignored by the serializer, so the loader receives the
// canonical document unchanged.

public sealed class AshaimanFixtureDocument
{
    public string? Fixture { get; set; }
    public int Version { get; set; }
    public string? BusinessDate { get; set; }
    public string? Currency { get; set; }
    public FixtureOrganisation? Organisation { get; set; }
    public FixtureExpected? Expected { get; set; }
    public FixtureMaster? Master { get; set; }
    public FixtureOperations? Operations { get; set; }
}

public sealed class FixtureOrganisation
{
    public string? Name { get; set; }
}

public sealed class FixtureExpected
{
    public FixtureIdentityA? IdentityA { get; set; }
    public FixtureIdentityB? IdentityB { get; set; }
    public FixtureClosingStock? ClosingDepotStock { get; set; }
    public FixtureMoneyPositions? MoneyPositions { get; set; }
    public List<FixtureDebtorInput>? Debtors { get; set; }
    public long DebtorsTotalMinor { get; set; }
    public FixtureDispatchInput? Dispatch { get; set; }
    public List<FixtureTripSummaryInput>? TripSummary { get; set; }
    public List<FixtureRunInput>? Runs { get; set; }
    public FixturePnlInput? Pnl { get; set; }
}

public sealed class FixtureIdentityA
{
    public long Produced { get; set; }
    public long Sold { get; set; }
    public long Returned { get; set; }
    public long Rejected { get; set; }
    public long WithRider { get; set; }
    public long UndispatchedStock { get; set; }
    public long Difference { get; set; }
}

public sealed class FixtureIdentityB
{
    public long ValueLoadedMinor { get; set; }
    public long CashMinor { get; set; }
    public long MomoConfirmedMinor { get; set; }
    public long CreditInvoicedMinor { get; set; }
    public long UnsoldValueMinor { get; set; }
    public long AccountedMinor { get; set; }
    public long VarianceMinor { get; set; }
    public long Difference { get; set; }
}

public sealed class FixtureClosingStock
{
    public long Closing { get; set; }
}

public sealed class FixtureMoneyPositions
{
    public long InStockMinor { get; set; }
    public long InCashMinor { get; set; }
    public long InDebtMinor { get; set; }
}

public sealed class FixtureDebtorInput
{
    public string? Customer { get; set; }
    public string? Currency { get; set; }
    public long Current { get; set; }
    public long Days1To30 { get; set; }
    public long Days31To60 { get; set; }
    public long Days61To90 { get; set; }
    public long Over90 { get; set; }
    public long Total { get; set; }
    public string? OldestDueDate { get; set; }
    public long LimitMinor { get; set; }
    public long AvailableMinor { get; set; }
    public string? Invoice { get; set; }
    public string? Type { get; set; }
}

public sealed class FixtureDispatchInput
{
    public long Trips { get; set; }
    public long Vehicles { get; set; }
    public long StopsPlanned { get; set; }
    public long StopsServed { get; set; }
    public long StopsSkipped { get; set; }
    public long BagsLoaded { get; set; }
    public long BagsDelivered { get; set; }
    public long BagsReturned { get; set; }
}

public sealed class FixtureTripSummaryInput
{
    public string? TripNo { get; set; }
    public string? Rider { get; set; }
    public string? Vehicle { get; set; }
    public long Trips { get; set; }
    public long StopsPlanned { get; set; }
    public long StopsServed { get; set; }
    public long StopsSkipped { get; set; }
    public long Loaded { get; set; }
    public long Sold { get; set; }
    public long Returned { get; set; }
    public long ValueLoadedMinor { get; set; }
    public long CashMinor { get; set; }
    public long MomoMinor { get; set; }
    public long CreditMinor { get; set; }
    public long UnsoldValueMinor { get; set; }
    public long VarianceMinor { get; set; }
}

public sealed class FixtureRunInput
{
    public string? RunNo { get; set; }
    public string? Batch { get; set; }
    public string? Machine { get; set; }
    public string? Shift { get; set; }
    public long Produced { get; set; }
    public long Rejected { get; set; }
    public long GoodBags { get; set; }
    public double FilmGramsPerBag { get; set; }
    public long TotalRunCostMinor { get; set; }
    public double CostPerGoodBagMinor { get; set; }
    public string? ExpiryDate { get; set; }
    public double FilmConsumedKg { get; set; }
    public double WipKg { get; set; }
    public long FilmValueMinor { get; set; }
}

public sealed class FixturePnlInput
{
    public long RevenueMinor { get; set; }
    public long CogsMinor { get; set; }
    public long GrossMarginMinor { get; set; }
    public long RiderVarianceLossMinor { get; set; }
    public long NetAfterVarianceMinor { get; set; }
    public double GrossMarginPercent { get; set; }
}

public sealed class FixtureMaster
{
    public List<FixtureUserInput>? Users { get; set; }
    public List<FixtureRouteInput>? Routes { get; set; }
    public List<FixtureCustomerInput>? Customers { get; set; }
    public List<FixtureProductInput>? Products { get; set; }
}

public sealed class FixtureCustomerInput
{
    public string? Id { get; set; }
    public string? Code { get; set; }
    public string? Name { get; set; }
    public long CreditLimitMinor { get; set; }
    public int CreditTermsDays { get; set; }
}

public sealed class FixtureProductInput
{
    public string? Sku { get; set; }
    public string? Name { get; set; }
}

public sealed class FixtureUserInput
{
    public string? Id { get; set; }
    public string? Name { get; set; }
    public string? Role { get; set; }
}

public sealed class FixtureRouteInput
{
    public string? Id { get; set; }
    public string? Name { get; set; }
}

public sealed class FixtureOperations
{
    public List<FixtureTripOpInput>? Trips { get; set; }
    public List<FixtureSettlementInput>? Settlements { get; set; }
    public List<FixtureDocumentInput>? Documents { get; set; }
    public List<FixtureDocumentInput>? SaleReceipts { get; set; }
    public List<FixtureSupplierBillInput>? SupplierBills { get; set; }
    public List<FixturePaymentInput>? Payments { get; set; }
    public List<FixtureWalletInput>? Wallets { get; set; }
    public List<FixtureReconciliationInput>? Reconciliations { get; set; }
}

public sealed class FixtureDocumentInput
{
    public string? DocNo { get; set; }
    public string? DocType { get; set; }
    public string? CustomerId { get; set; }
    public string? TripNo { get; set; }
    public int StopSeq { get; set; }
    public string? BusinessDate { get; set; }
    public string? DueDate { get; set; }
    public string? Currency { get; set; }
    public List<FixtureDocumentLineInput>? Lines { get; set; }
    public long SubtotalMinor { get; set; }
    public long DiscountMinor { get; set; }
    public long TaxMinor { get; set; }
    public long TotalMinor { get; set; }
    public string? Status { get; set; }
}

public sealed class FixtureDocumentLineInput
{
    public int Seq { get; set; }
    public string? ProductSku { get; set; }
    public long Quantity { get; set; }
    public long UnitPriceMinor { get; set; }
    public long LineDiscountMinor { get; set; }
    public long TaxMinor { get; set; }
    public long LineTotalMinor { get; set; }
    public List<FixtureDocumentBatchInput>? BatchAllocations { get; set; }
}

public sealed class FixtureDocumentBatchInput
{
    public string? Batch { get; set; }
    public long Quantity { get; set; }
}

public sealed class FixtureSupplierBillInput
{
    public string? Id { get; set; }
    public string? DocNo { get; set; }
    public string? BusinessDate { get; set; }
    public string? SupplierId { get; set; }
    public string? SupplierName { get; set; }
    public string? GoodsReceivedId { get; set; }
    public string? StockCountId { get; set; }
    public string? PeriodStart { get; set; }
    public string? PeriodEnd { get; set; }
    public List<string>? CostKinds { get; set; }
    public long AmountMinor { get; set; }
    public string? Currency { get; set; }
    public string? DueDate { get; set; }
    public string? Status { get; set; }
    public string? Ref { get; set; }
    public string? Note { get; set; }
}

public sealed class FixturePaymentInput
{
    public string? Id { get; set; }
    public string? PaymentNo { get; set; }
    public string? Method { get; set; }
    public string? PayerRiderId { get; set; }
    public string? TripNo { get; set; }
    public long AmountMinor { get; set; }
    public string? Currency { get; set; }
    public string? BusinessDate { get; set; }
    public string? Status { get; set; }
    public string? WalletId { get; set; }
    public string? Reference { get; set; }
}

public sealed class FixtureTripOpInput
{
    public string? TripNo { get; set; }
    public string? RouteId { get; set; }
    public int RouteVersion { get; set; }
    public FixtureVehicleSnapshot? VehicleSnapshot { get; set; }
}

public sealed class FixtureVehicleSnapshot
{
    public string? Plate { get; set; }
    public string? Type { get; set; }
}

public sealed class FixtureSettlementInput
{
    public string? TripNo { get; set; }
    public string? SettledAt { get; set; }
    public long ValueLoadedMinor { get; set; }
    public long CashMinor { get; set; }
    public long MomoConfirmedMinor { get; set; }
    public long CreditInvoicedMinor { get; set; }
    public long UnsoldReturnedMinor { get; set; }
    public long VarianceMinor { get; set; }
    public string? VarianceReason { get; set; }
    public string? OwnerApprovedBy { get; set; }
    public string? Note { get; set; }
}

public sealed class FixtureWalletInput
{
    public string? Id { get; set; }
    public string? Name { get; set; }
    public string? Msisdn { get; set; }
    public long FloatTargetMinor { get; set; }
    public List<FixtureWalletConfirmationInput>? Confirmations { get; set; }
}

public sealed class FixtureWalletConfirmationInput
{
    public string? Reference { get; set; }
    public string? TripNo { get; set; }
    public long AmountMinor { get; set; }
    public string? ConfirmedAt { get; set; }
}

public sealed class FixtureReconciliationInput
{
    public string? Id { get; set; }
    public string? AccountId { get; set; }
    public string? AccountName { get; set; }
    public string? PeriodStart { get; set; }
    public string? PeriodEnd { get; set; }
    public long OpeningMinor { get; set; }
    public long ClosingMinor { get; set; }
    public long? CountedMinor { get; set; }
    public long? StatementClosingMinor { get; set; }
    public long? DeviceClosingMinor { get; set; }
    public string? StatementRef { get; set; }
    public string? Status { get; set; }
    public string? ReconciledBy { get; set; }
    public string? CountedAt { get; set; }
    public string? Note { get; set; }
}

// Responses served from the tenant's fixture store. The names match the
// approved `assert-day` contract: bags/money checks carry a left, right and
// difference, dispatch carries per-trip stop rows, and runs carry the cost
// denominator.

public sealed record FixtureLoadResponse(
    string Fixture,
    string BusinessDate,
    string Currency,
    string LoadedAt,
    int Trips,
    int Runs,
    int Debtors,
    bool BagsBalanced,
    bool MoneyBalanced);

public sealed record DayCloseTerm(string Name, string Operator, long Value);

public sealed record DayCloseCheck(
    long LeftMinorOrQty,
    long RightMinorOrQty,
    long DifferenceMinorOrQty,
    bool Balanced,
    List<DayCloseTerm> Terms);

public sealed record DayClosePositions(long InStockMinor, long InCashMinor, long InDebtMinor);

public sealed record DayCloseDebtor(
    string Customer,
    string Currency,
    long Current,
    long Days1To30,
    long Days31To60,
    long Days61To90,
    long Over90,
    long Total,
    string OldestDueDate,
    long LimitMinor,
    long AvailableMinor,
    string Invoice,
    string Type);

public sealed record DayCloseBlocker(string Code, string Label, string Detail);

public sealed record DayCloseResponse(
    string BusinessDate,
    long ProducedBags,
    long ClosingDepotBags,
    long DebtorsRowsTotalMinor,
    DayCloseCheck Bags,
    DayCloseCheck Money,
    DayClosePositions Positions,
    List<DayCloseDebtor> Debtors,
    List<DayCloseBlocker> Blockers);

public sealed record DispatchTripRow(
    string TripNo,
    string Rider,
    string Vehicle,
    string RouteName,
    long StopsPlanned,
    long StopsServed,
    long StopsSkipped,
    long Loaded,
    long Delivered,
    long Returned,
    long ValueLoadedMinor,
    long CashMinor,
    long MomoMinor,
    long CreditMinor,
    long VarianceMinor);

public sealed record DispatchSummaryResponse(
    string BusinessDate,
    long Trips,
    long VehiclesActive,
    long StopsPlanned,
    long StopsServed,
    long StopsSkipped,
    long BagsLoaded,
    long BagsDelivered,
    long BagsReturned,
    List<DispatchTripRow> Rows);

public sealed record ProductionRunView(
    string BusinessDate,
    string RunNo,
    string Batch,
    string Machine,
    string Shift,
    long Produced,
    long Rejected,
    long GoodBags,
    double FilmGramsPerBag,
    long TotalCostMinor,
    double CostPerGoodBagMinor,
    string ExpiryDate,
    double FilmConsumedKg,
    double WipKg,
    long FilmValueMinor);

public sealed record ProductionRunsResponse(List<ProductionRunView> Items);

public sealed record SettlementTripView(
    string TripNo,
    string Rider,
    string Vehicle,
    string VehicleType,
    string RouteName,
    int RouteVersion,
    string Status,
    string SettledAt,
    long StopsPlanned,
    long StopsServed,
    long StopsSkipped,
    long Loaded,
    long Sold,
    long Returned,
    long ValueLoadedMinor,
    long CashMinor,
    long MomoMinor,
    long CreditMinor,
    long UnsoldValueMinor,
    long AccountedMinor,
    long VarianceMinor,
    string VarianceReason,
    string OwnerApprovedBy,
    string VarianceNote);

public sealed record SettlementTripsResponse(string BusinessDate, List<SettlementTripView> Trips);

public sealed record OwnerMoneyPositions(long InStockMinor, long InCashMinor, long InDebtMinor);

public sealed record OwnerProductionRun(string RunNo, string Batch, long GoodBags, double CostPerGoodBagMinor);

public sealed record OwnerProduction(
    long Produced,
    long Rejected,
    long GoodBags,
    double BlendedCostPerGoodBagMinor,
    List<OwnerProductionRun> Runs);

public sealed record OwnerMoneyIn(
    long ValueLoadedMinor,
    long CashMinor,
    long MomoConfirmedMinor,
    long CreditInvoicedMinor,
    long UnsoldValueMinor,
    long VarianceMinor,
    long RevenueMinor,
    long CogsMinor,
    long GrossMinor,
    long NetMinor,
    double GrossMarginPercent);

public sealed record OwnerBlockers(
    int TripsSettled,
    int TripsTotal,
    int MomoWalletsReconciled,
    int MomoWalletsTotal,
    int VariancesApproved,
    int VariancesTotal,
    int CashBoxesCounted,
    int CashBoxesTotal);

public sealed record OwnerMoneyViewResponse(
    string BusinessDate,
    string Currency,
    string ShopName,
    OwnerMoneyPositions Positions,
    OwnerProduction Production,
    OwnerMoneyIn MoneyIn,
    OwnerBlockers Blockers);

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(AshaimanFixtureDocument))]
[JsonSerializable(typeof(FixtureLoadResponse))]
[JsonSerializable(typeof(DayCloseResponse))]
[JsonSerializable(typeof(DayCloseBlocker))]
[JsonSerializable(typeof(DayCloseCheck))]
[JsonSerializable(typeof(DayCloseTerm))]
[JsonSerializable(typeof(DayClosePositions))]
[JsonSerializable(typeof(DayCloseDebtor))]
[JsonSerializable(typeof(DispatchSummaryResponse))]
[JsonSerializable(typeof(DispatchTripRow))]
[JsonSerializable(typeof(ProductionRunsResponse))]
[JsonSerializable(typeof(ProductionRunView))]
[JsonSerializable(typeof(SettlementTripsResponse))]
[JsonSerializable(typeof(SettlementTripView))]
[JsonSerializable(typeof(OwnerMoneyViewResponse))]
[JsonSerializable(typeof(OwnerMoneyPositions))]
[JsonSerializable(typeof(OwnerProduction))]
[JsonSerializable(typeof(OwnerProductionRun))]
[JsonSerializable(typeof(OwnerMoneyIn))]
[JsonSerializable(typeof(OwnerBlockers))]
public partial class FixtureJsonContext : JsonSerializerContext;
