using System.Text.Json.Serialization;

namespace Chiga.Core;

public sealed record OwnerPositionReport(
    string Key,
    string Label,
    long ValueMinor,
    string ValueLabel,
    string Detail,
    string Basis,
    string? Note);

public sealed record OwnerRunCostReport(
    string RunNo,
    string Batch,
    int GoodBags,
    double CostPerGoodBagMinor,
    string CostLabel);

public sealed record OwnerProductionReport(
    int Produced,
    int Rejected,
    int GoodBags,
    double BlendedCostPerGoodBagMinor,
    string BlendedLabel,
    bool BlendedWithheld,
    List<OwnerRunCostReport> Runs);

public sealed record OwnerMoneyInReport(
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

public sealed record OwnerBlockerReport(
    string Key,
    string Label,
    string Value,
    bool Clear);

public sealed record OwnerMoneyViewReportResponse(
    string BusinessDate,
    string DateLabel,
    string Subtitle,
    string ShopName,
    string Currency,
    string CurrencyMark,
    string StatusChip,
    string BannerTitle,
    string BannerDetail,
    bool IdentitiesBalance,
    bool ReadyToClose,
    string BagsIdentityLabel,
    string MoneyIdentityLabel,
    List<OwnerPositionReport> Positions,
    OwnerProductionReport Production,
    OwnerMoneyInReport MoneyIn,
    List<OwnerBlockerReport> Blockers);

public sealed record ReportDocumentOption(
    string Kind,
    string Report,
    string Content,
    string Period,
    string Context,
    string Output,
    string DefaultPeriod,
    string? DefaultCustomer,
    string DefaultFormat);

public sealed record ReportsCatalogueResponse(
    string BusinessDate,
    string DateLabel,
    string Title,
    string Subtitle,
    string Chip,
    string PanelTitle,
    string FormatsLabel,
    List<string> Formats,
    List<ReportDocumentOption> Reports,
    int Count,
    string FooterLeft,
    string FooterRight,
    List<string> Customers,
    List<string> Periods);

public sealed record LedgerAccountSummaryResponse(
    string Code,
    string Name,
    string Type,
    string TypeLabel,
    long DebitMinor,
    long CreditMinor,
    long ClosingMinor);

public sealed record LedgerAccountListResponse(
    string AsOf,
    string AsOfLabel,
    string Basis,
    string MappingVersion,
    List<LedgerAccountSummaryResponse> Accounts,
    int Count);

public sealed record LedgerRowResponse(
    string Date,
    string DateLabel,
    string Document,
    string Party,
    string Due,
    string DueLabel,
    long DebitMinor,
    long CreditMinor,
    long BalanceMinor,
    string DebitLabel,
    string CreditLabel,
    string BalanceLabel);

public sealed record LedgerControlResponse(
    string Label,
    string Value,
    string Basis,
    bool Holds);

public sealed record LedgerAccountResponse(
    string Code,
    string Name,
    string Type,
    string TypeLabel,
    string Title,
    string Subtitle,
    string OpeningLabel,
    string RangeStart,
    string RangeEnd,
    string RangeLabel,
    long OpeningMinor,
    long DebitsMinor,
    long CreditsMinor,
    long ClosingMinor,
    string DebitsLabel,
    string CreditsLabel,
    string ClosingLabel,
    int PartyCount,
    string PartyLabel,
    List<LedgerRowResponse> Rows,
    int RowCount,
    string FooterLabel,
    string EmptyNote,
    List<LedgerControlResponse> Controls,
    List<LedgerAccountSummaryResponse> Accounts);

public sealed record TrialBalanceRowResponse(
    string Code,
    string Account,
    string Type,
    string TypeLabel,
    long DebitMinor,
    long CreditMinor,
    long ClosingMinor,
    string DebitLabel,
    string CreditLabel,
    string ClosingLabel);

public sealed record TrialBalanceCheckResponse(
    string Label,
    string Value,
    bool Holds,
    string Tone);

public sealed record TrialBalanceMappingRuleResponse(
    string Name,
    string Debit,
    string Credit);

public sealed record TrialBalanceResponse(
    string PeriodStart,
    string PeriodEnd,
    string PeriodLabel,
    string MonthLabel,
    string AsOfDate,
    string AsOfLabel,
    string Title,
    string Subtitle,
    string ChipLabel,
    string Basis,
    string Status,
    string StatusLabel,
    string PeriodStatus,
    string Currency,
    string CurrencyMark,
    string MappingVersion,
    string MappingStatus,
    long TotalDebitsMinor,
    long TotalCreditsMinor,
    long DifferenceMinor,
    string TotalDebitsLabel,
    string TotalCreditsLabel,
    string DifferenceLabel,
    int AccountCount,
    List<TrialBalanceRowResponse> Rows,
    List<TrialBalanceCheckResponse> Checks,
    List<TrialBalanceMappingRuleResponse> Mapping,
    ReportSignaturesResponse Signatures);

public sealed record StatementLineResponse(
    string Label,
    long AmountMinor,
    string AmountLabel,
    string Tone);

public sealed record StatementCheckResponse(
    string Section,
    bool Balanced,
    long DifferenceMinor,
    string DifferenceLabel,
    string StateLabel);

public sealed record BalanceSheetRowResponse(
    string? Code,
    string Label,
    long AmountMinor,
    string AmountLabel,
    string Side,
    string Kind);

public sealed record StatementsResponse(
    string BusinessDate,
    string DateLabel,
    string PeriodLabel,
    string PeriodStatus,
    string AsOfLabel,
    string Currency,
    string CurrencyMark,
    string Title,
    string Subtitle,
    string ProfitAndLossTitle,
    string BalanceSheetTitle,
    string CashFlowTitle,
    List<StatementLineResponse> ProfitAndLossLines,
    long SalesMinor,
    long CogsMinor,
    long GrossMinor,
    long RiderVarianceMinor,
    long NetMinor,
    string CostOfBagsSoldCheck,
    long ProfitAndLossDifferenceMinor,
    bool ProfitAndLossBalanced,
    string ProfitAndLossStateLabel,
    List<BalanceSheetRowResponse> Assets,
    List<BalanceSheetRowResponse> LiabilitiesAndEquity,
    long TotalAssetsMinor,
    long TotalLiabilitiesEquityMinor,
    long BalanceSheetDifferenceMinor,
    bool BalanceSheetBalanced,
    string BalanceSheetStateLabel,
    List<StatementLineResponse> CashFlowLines,
    long CashOpeningMinor,
    long CashReceiptsMinor,
    long CashPayoutsMinor,
    long CashRefundsMinor,
    long CashOtherMinor,
    long CashClosingMinor,
    long CashFlowDifferenceMinor,
    bool CashFlowBalanced,
    string CashFlowStateLabel,
    string CashFlowNote,
    List<StatementCheckResponse> Checks);

public sealed record CostTrendRowResponse(
    string RunNo,
    string BatchCode,
    string BusinessDate,
    string ProductSku,
    long ProducedBags,
    long RejectedBags,
    long GoodBags,
    long TotalCostMinor,
    long CostPerGoodBagMinor);

public sealed record CostTrendResponse(
    string FromDate,
    string ToDate,
    int RunCount,
    long GoodBags,
    long TotalCostMinor,
    long BlendedCostPerGoodBagMinor,
    List<CostTrendRowResponse> Rows);

public sealed record RouteMarginRowResponse(
    string RouteName,
    int Trips,
    int SoldBags,
    int ReturnedBags,
    long RevenueMinor,
    long CogsMinor,
    long GrossMarginMinor,
    decimal GrossMarginPercent);

public sealed record RouteMarginResponse(
    string FromDate,
    string ToDate,
    List<RouteMarginRowResponse> Rows,
    int Trips,
    int SoldBags,
    long RevenueMinor,
    long CogsMinor,
    long GrossMarginMinor);

public sealed record OpenVarianceRowResponse(
    string TripNo,
    string BusinessDate,
    string RouteName,
    string RiderName,
    long VarianceMinor,
    string? Reason,
    string? ReasonLabel,
    string State,
    string? DecisionNo,
    string? DecidedBy,
    string? DecidedAt);

public sealed record OpenVarianceDashboardResponse(
    string AsOfDate,
    List<OpenVarianceRowResponse> Rows,
    int VarianceCount,
    int OpenCount,
    long OpenMinor,
    int ResolvedCount,
    long ResolvedMinor);

public sealed record ReportDocumentRowResponse(
    List<string> Cells,
    string Kind);

public sealed record ReportDocumentSectionResponse(
    string Title,
    string? Note,
    List<string> Columns,
    List<ReportDocumentRowResponse> Rows,
    List<string>? Totals,
    string? FooterNote);

public sealed record ReportDocumentSignOffResponse(
    string Label,
    string Value,
    string Basis);

public sealed record ReportDocumentResponse(
    string Kind,
    string Title,
    string Subject,
    string AsOf,
    string ShopName,
    string ShopSubtitle,
    string Period,
    string Basis,
    string Status,
    string Currency,
    string? BannerLabel,
    string? BannerText,
    List<ReportDocumentSectionResponse> Sections,
    List<ReportDocumentSignOffResponse> SignOff,
    string FooterLeft,
    string FooterRight,
    string FileName);

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(OwnerMoneyViewReportResponse))]
[JsonSerializable(typeof(OwnerPositionReport))]
[JsonSerializable(typeof(OwnerProductionReport))]
[JsonSerializable(typeof(OwnerRunCostReport))]
[JsonSerializable(typeof(OwnerMoneyInReport))]
[JsonSerializable(typeof(OwnerBlockerReport))]
[JsonSerializable(typeof(ReportsCatalogueResponse))]
[JsonSerializable(typeof(ReportDocumentOption))]
[JsonSerializable(typeof(LedgerAccountListResponse))]
[JsonSerializable(typeof(LedgerAccountSummaryResponse))]
[JsonSerializable(typeof(LedgerAccountResponse))]
[JsonSerializable(typeof(LedgerRowResponse))]
[JsonSerializable(typeof(LedgerControlResponse))]
[JsonSerializable(typeof(TrialBalanceResponse))]
[JsonSerializable(typeof(TrialBalanceRowResponse))]
[JsonSerializable(typeof(TrialBalanceCheckResponse))]
[JsonSerializable(typeof(TrialBalanceMappingRuleResponse))]
[JsonSerializable(typeof(StatementsResponse))]
[JsonSerializable(typeof(StatementLineResponse))]
[JsonSerializable(typeof(StatementCheckResponse))]
[JsonSerializable(typeof(BalanceSheetRowResponse))]
[JsonSerializable(typeof(ReportDocumentResponse))]
[JsonSerializable(typeof(ReportDocumentSectionResponse))]
[JsonSerializable(typeof(CostTrendRowResponse))]
[JsonSerializable(typeof(CostTrendResponse))]
[JsonSerializable(typeof(RouteMarginRowResponse))]
[JsonSerializable(typeof(RouteMarginResponse))]
[JsonSerializable(typeof(OpenVarianceRowResponse))]
[JsonSerializable(typeof(OpenVarianceDashboardResponse))]
[JsonSerializable(typeof(ReportDocumentRowResponse))]
[JsonSerializable(typeof(ReportDocumentSignOffResponse))]
public partial class ReportingJsonContext : JsonSerializerContext
{
}
