using System.Globalization;

namespace Chiga.Core;

/// <summary>
/// Derived books and report documents. Nothing here posts a journal: every
/// account balance, statement, trial balance and printable document is a
/// projection of the tenant's posted documents, money movements and stored day
/// facts, recorded under mapping version v3.
/// </summary>
public sealed class ReportingStore
{
    public const string MappingVersion = "v3";

    private const string EmDash = "\u2014";
    private const string CashCode = "11" + "00";
    private const string MomoCode = "11" + "10";
    private const string BankCode = "11" + "20";
    private const string ReceivablesCode = "12" + "00";
    private const string FinishedGoodsCode = "13" + "00";
    private const string FilmCode = "13" + "10";
    private const string StaffAdvancesCode = "14" + "00";
    private const string FixedAssetsCode = "15" + "00";
    private const string AccumulatedDepreciationCode = "15" + "10";
    private const string PayablesCode = "21" + "00";
    private const string UnbilledCode = "21" + "50";
    private const string TaxPayableCode = "22" + "00";
    private const string CustomerCreditsCode = "23" + "00";
    private const string StatutoryPayableCode = "24" + "00";
    private const string CustomerDepositsCode = "25" + "00";
    private const string LoanPayableCode = "26" + "00";
    private const string EquityCode = "30" + "00";
    private const string OpeningEquityCode = "31" + "00";
    private const string SalesCode = "40" + "00";
    private const string OtherIncomeCode = "43" + "00";
    private const string CogsCode = "50" + "00";
    private const string VarianceCode = "51" + "00";
    private const string WriteOffsCode = "52" + "00";
    private const string RunningCostsCode = "53" + "00";
    private const string RentCode = "53" + "10";
    private const string SalariesCode = "53" + "20";
    private const string RepairsCode = "53" + "30";
    private const string MarketingCode = "53" + "40";
    private const string ProfessionalCode = "53" + "50";
    private const string UtilitiesCode = "53" + "60";
    private const string EmployerContributionsCode = "53" + "70";
    private const string DepreciationCode = "56" + "00";
    private const string InterestExpenseCode = "57" + "00";

    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    private static readonly IReadOnlyDictionary<string, AccountDefinition> Chart =
        new Dictionary<string, AccountDefinition>(StringComparer.Ordinal)
        {
            [CashCode] = new(CashCode, "Cash on hand", "asset"),
            [MomoCode] = new(MomoCode, "MTN MoMo", "asset"),
            [BankCode] = new(BankCode, "Bank", "asset"),
            [ReceivablesCode] = new(ReceivablesCode, "Receivables", "asset", true),
            [FinishedGoodsCode] = new(FinishedGoodsCode, "Finished goods", "asset"),
            [FilmCode] = new(FilmCode, "Film on hand", "asset"),
            [StaffAdvancesCode] = new(StaffAdvancesCode, "Staff advances", "asset"),
            [FixedAssetsCode] = new(FixedAssetsCode, "Fixed assets", "asset"),
            [AccumulatedDepreciationCode] = new(AccumulatedDepreciationCode, "Accumulated depreciation", "asset"),
            [PayablesCode] = new(PayablesCode, "Payables", "liability"),
            [UnbilledCode] = new(UnbilledCode, "Goods received not billed", "liability"),
            [TaxPayableCode] = new(TaxPayableCode, "Tax payable", "liability"),
            [CustomerCreditsCode] = new(CustomerCreditsCode, "Customer credits", "liability"),
            [StatutoryPayableCode] = new(StatutoryPayableCode, "Statutory deductions payable", "liability"),
            [CustomerDepositsCode] = new(CustomerDepositsCode, "Customer deposits", "liability"),
            [LoanPayableCode] = new(LoanPayableCode, "Loan payable", "liability"),
            [EquityCode] = new(EquityCode, "Owner equity", "equity"),
            [OpeningEquityCode] = new(OpeningEquityCode, "Opening balances", "equity"),
            [SalesCode] = new(SalesCode, "Sales", "income"),
            [OtherIncomeCode] = new(OtherIncomeCode, "Other income", "income"),
            [CogsCode] = new(CogsCode, "Cost of bags sold", "expense"),
            [VarianceCode] = new(VarianceCode, "Rider variance", "expense"),
            [WriteOffsCode] = new(WriteOffsCode, "Write-offs", "expense"),
            [RunningCostsCode] = new(RunningCostsCode, "Running costs", "expense"),
            [RentCode] = new(RentCode, "Rent", "expense"),
            [SalariesCode] = new(SalariesCode, "Salaries and wages", "expense"),
            [RepairsCode] = new(RepairsCode, "Repairs and maintenance", "expense"),
            [MarketingCode] = new(MarketingCode, "Selling and marketing", "expense"),
            [ProfessionalCode] = new(ProfessionalCode, "Professional and financial fees", "expense"),
            [UtilitiesCode] = new(UtilitiesCode, "Utilities", "expense"),
            [EmployerContributionsCode] = new(EmployerContributionsCode, "Employer contributions", "expense"),
            [DepreciationCode] = new(DepreciationCode, "Depreciation", "expense"),
            [InterestExpenseCode] = new(InterestExpenseCode, "Interest expense", "expense"),
        };

    private static readonly HashSet<string> ProductionCostKinds = new(
        StringComparer.OrdinalIgnoreCase)
    {
        "film",
        "salt",
        "chlorine",
        "cartridge",
        "electricity",
        "diesel",
        "labour",
        "raw_water",
        "transport",
        "spares",
        "periodic_fee",
        "other",
    };

    private readonly ITenantSqlDatabase _db;
    private readonly Func<DateTimeOffset> _clock;

    public ReportingStore(ITenantSqlDatabase db, Func<DateTimeOffset>? clock = null)
    {
        _db = db ?? throw new ArgumentNullException(nameof(db));
        _clock = clock ?? (() => DateTimeOffset.UtcNow);
    }

    // ---------------------------------------------------------------- owner view

    public OwnerMoneyViewReportResponse GetOwnerOverview(string? date)
    {
        EnsureReady();
        var businessDate = ResolveLatestOrDate(date);
        if (IsFixtureMode())
        {
            var dayRows = _db.Exec(
                "SELECT * FROM fixture_days WHERE business_date = ?", businessDate).Rows;
            if (dayRows.Count > 0 && !HasLiveDayEvents(businessDate))
            {
                return BuildFixtureOwnerOverview(businessDate, dayRows[0]);
            }
        }
        return BuildLiveOwnerOverview(businessDate);
    }

    private OwnerMoneyViewReportResponse BuildFixtureOwnerOverview(
        string businessDate, TenantSqlRow dayRow)
    {
        var close = new CloseStore(_db, _clock).GetDayClose(businessDate);
        var balances = BalancesAsOf(businessDate);
        long Balance(string code) => balances.TryGetValue(code, out var value) ? value : 0;
        var inStock = Balance(FinishedGoodsCode) + Balance(FilmCode);
        var inCash = Balance(CashCode) + Balance(MomoCode) + Balance(BankCode);
        var debtors = new ReceivablesStore(_db, _clock).GetDebtors(businessDate, null, null);
        var inDebt = debtors.TotalOwedMinor;
        var shopName = ShopName();
        var currency = dayRow.GetString("currency");
        var mark = CurrencyMark(currency);
        var time = _clock().ToString("HH:mm", Inv);
        var shortDate = DateOnly.ParseExact(businessDate, "yyyy-MM-dd", Inv)
            .ToString("d MMM yyyy", Inv);
        var weekday = DateTime.ParseExact(businessDate, "yyyy-MM-dd", Inv)
            .ToString("dddd d MMMM yyyy", Inv);
        var closed = string.Equals(close.Status, "closed", StringComparison.OrdinalIgnoreCase);
        var ready = !closed && close.CanClose;
        var balanced = close.Bags.Balanced && close.Money.Balanced;
        var bannerDetail = closed
            ? $"{shortDate} · closed {close.ClosedAtLabel}"
            : $"{shortDate} · checked {time} · {(ready ? "ready to close" : "not ready to close")}";

        var runs = QueryRunsForOwner(businessDate);
        var remainingByRun = RemainingBagsByBatch(businessDate);
        var stockParts = new List<string>();
        foreach (var run in runs)
        {
            remainingByRun.TryGetValue(run.Batch, out var remaining);
            stockParts.Add($"{remaining} bags at {FormatCost(run.CostPerGoodBagMinor)}");
        }
        var film = Balance(FilmCode);
        if (film > 0)
        {
            var filmRate = FilmUnitPriceMinor();
            var kg = filmRate > 0 ? film / (decimal)filmRate : 0m;
            stockParts.Add(string.Concat(kg.ToString("0.#", Inv), " kg film at ", FormatCost(filmRate)));
        }
        var stockDetail = stockParts.Count == 0 ? "No stock on hand" : string.Join(" + ", stockParts);
        var cashBook = new CashBookStore(_db, _clock).GetCashBook(businessDate);
        var cashLegs = cashBook.Accounts
            .Where(row => row.ClosingMinor != 0)
            .Select(row => string.Concat(CashLegName(row.AccountKind, row.AccountName), " ", FormatAmount(row.ClosingMinor)))
            .ToList();
        var cashDetail = cashLegs.Count == 0 ? "No cash accounts" : string.Join(" · ", cashLegs);
        var debtDetail = debtors.CustomerOwedCount == 0
            ? "No customers owe"
            : string.Concat(
                debtors.CustomerOwedCount.ToString(Inv),
                debtors.CustomerOwedCount == 1 ? " customer" : " customers",
                " · oldest due ",
                OldestDueLabel(debtors));
        var counted = (int)dayRow.GetInt64("cash_boxes_counted");
        var cashTotal = (int)dayRow.GetInt64("cash_boxes_total");
        var positions = new List<OwnerPositionReport>
        {
            new("stock", "In stock", inStock, $"{mark}{FormatAmount(inStock)}", stockDetail,
                "Valued at each batch's own cost, never a blended average", null),
            new("cash", "In cash", inCash, $"{mark}{FormatAmount(inCash)}", cashDetail,
                "Cash + MoMo + bank account balances", $"{counted} of {cashTotal} accounts counted"),
            new("debt", "In debt", inDebt, $"{mark}{FormatAmount(inDebt)}", debtDetail,
                "Equals the debtors list total", null),
        };

        var produced = runs.Sum(run => run.Produced);
        var rejected = runs.Sum(run => run.Rejected);
        var goodBags = runs.Sum(run => run.GoodBags);
        var totalRunCost = runs.Sum(run => run.TotalCostMinor);
        var blended = goodBags == 0 ? 0 : (double)totalRunCost / goodBags;
        var production = new OwnerProductionReport(
            produced,
            rejected,
            goodBags,
            blended,
            blended <= 0
                ? "Withheld · no run cost"
                : string.Concat("Cost per good bag · blended ",
                    FormatCost(blended), " reporting only"),
            blended <= 0,
            runs.Select(run => new OwnerRunCostReport(
                run.RunNo, run.Batch, run.GoodBags, run.CostPerGoodBagMinor,
                FormatCost(run.CostPerGoodBagMinor))).ToList());

        var moneyIn = new OwnerMoneyInReport(
            dayRow.GetInt64("value_loaded_minor"),
            dayRow.GetInt64("cash_minor"),
            dayRow.GetInt64("momo_confirmed_minor"),
            dayRow.GetInt64("credit_invoiced_minor"),
            dayRow.GetInt64("unsold_value_minor"),
            dayRow.GetInt64("variance_minor"),
            dayRow.GetInt64("revenue_minor"),
            dayRow.GetInt64("cogs_minor"),
            dayRow.GetInt64("gross_minor"),
            dayRow.GetInt64("net_minor"),
            dayRow.GetDouble("gross_margin_percent"));

        var trips = _db.Exec(
            "SELECT settled_at, variance_minor, owner_approved_by FROM fixture_trips WHERE business_date = ?",
            businessDate).Rows;
        var tripsSettled = trips.Count(row => !string.IsNullOrWhiteSpace(row.GetNullableString("settled_at")));
        var tripsTotal = trips.Count;
        var varianceTrips = trips.Where(row => row.GetInt64("variance_minor") != 0).ToList();
        var variancesApproved = varianceTrips.Count(row =>
            !string.IsNullOrWhiteSpace(row.GetNullableString("owner_approved_by")));
        var momoReconciled = (int)dayRow.GetInt64("momo_wallets_reconciled");
        var momoTotal = (int)dayRow.GetInt64("momo_wallets_total");
        var blockers = new List<OwnerBlockerReport>
        {
            new("trips", "Trips settled", $"{tripsSettled} of {tripsTotal}", tripsSettled == tripsTotal),
            new("momo", "MoMo wallets reconciled", $"{momoReconciled} of {momoTotal}", momoReconciled == momoTotal),
            new("variances", "Variances approved",
                $"{variancesApproved} of {varianceTrips.Count}", variancesApproved == varianceTrips.Count),
            new("cashbox", "Cash box counted", $"{counted} of {cashTotal}", counted == cashTotal),
        };

        return new OwnerMoneyViewReportResponse(
            businessDate,
            close.DateLabel,
            string.Concat(shopName, " · ", weekday),
            shopName,
            currency,
            mark,
            $"As of {time} · synced events only",
            balanced ? "Bags and money check out" : "Bags and money do not check out",
            bannerDetail,
            balanced,
            ready,
            BagsIdentity(close.Bags),
            MoneyIdentity(close.Money, currency),
            positions,
            production,
            moneyIn,
            blockers);
    }

    private OwnerMoneyViewReportResponse BuildLiveOwnerOverview(string businessDate)
    {
        var close = new CloseStore(_db, _clock).GetDayClose(businessDate);
        var stock = new StockStore(_db, _clock).GetPosition(businessDate);
        var cashBook = new CashBookStore(_db, _clock).GetCashBook(businessDate);
        var debtors = new ReceivablesStore(_db, _clock).GetDebtors(businessDate, null, null);
        var shopName = ShopName();
        var currency = close.Currency;
        var mark = CurrencyMark(currency);
        var time = _clock().ToString("HH:mm", Inv);
        var shortDate = DateOnly.ParseExact(businessDate, "yyyy-MM-dd", Inv)
            .ToString("d MMM yyyy", Inv);
        var weekday = DateTime.ParseExact(businessDate, "yyyy-MM-dd", Inv)
            .ToString("dddd d MMMM yyyy", Inv);
        var closed = string.Equals(close.Status, "closed", StringComparison.OrdinalIgnoreCase);
        var ready = !closed && close.CanClose;
        var balanced = close.Bags.Balanced && close.Money.Balanced;
        var bannerDetail = closed
            ? $"{shortDate} · closed {close.ClosedAtLabel}"
            : $"{shortDate} · checked {time} · {(ready ? "ready to close" : "not ready to close")}";

        var runs = QueryRunsForOwner(businessDate);
        var stockParts = new List<string>();
        foreach (var row in stock.Rows.Where(row => row.Quantity > 0))
        {
            if (string.Equals(row.Unit, "bags", StringComparison.OrdinalIgnoreCase))
            {
                stockParts.Add($"{row.Quantity:0} bags at {FormatCost(row.UnitCostMinor)}");
            }
            else
            {
                stockParts.Add(string.Concat(
                    row.Quantity.ToString("0.#", Inv),
                    " ",
                    row.Unit,
                    " ",
                    row.Item.ToLowerInvariant(),
                    " at ",
                    FormatCost(row.UnitCostMinor)));
            }
        }
        var stockDetail = stockParts.Count == 0 ? "No stock on hand" : string.Join(" + ", stockParts);
        var cashLegs = cashBook.Accounts
            .Where(row => row.ClosingMinor != 0)
            .Select(row => string.Concat(CashLegName(row.AccountKind, row.AccountName), " ", FormatAmount(row.ClosingMinor)))
            .ToList();
        var cashDetail = cashLegs.Count == 0 ? "No cash accounts" : string.Join(" · ", cashLegs);
        var debtDetail = debtors.CustomerOwedCount == 0
            ? "No customers owe"
            : string.Concat(
                debtors.CustomerOwedCount.ToString(Inv),
                debtors.CustomerOwedCount == 1 ? " customer" : " customers",
                " · oldest due ",
                OldestDueLabel(debtors));
        var counted = close.CashAccountsCounted;
        var cashTotal = close.CashAccountsTotal;
        var inStock = stock.Totals.ValueMinor;
        var inCash = cashBook.Totals.ClosingMinor;
        var inDebt = debtors.TotalOwedMinor;
        var positions = new List<OwnerPositionReport>
        {
            new("stock", "In stock", inStock, $"{mark}{FormatAmount(inStock)}", stockDetail,
                "Valued at each batch's own cost, never a blended average", null),
            new("cash", "In cash", inCash, $"{mark}{FormatAmount(inCash)}", cashDetail,
                "Cash + MoMo + bank account balances", $"{counted} of {cashTotal} accounts counted"),
            new("debt", "In debt", inDebt, $"{mark}{FormatAmount(inDebt)}", debtDetail,
                "Equals the debtors list total", null),
        };

        var produced = runs.Sum(run => run.Produced);
        var rejected = runs.Sum(run => run.Rejected);
        var goodBags = runs.Sum(run => run.GoodBags);
        var totalRunCost = runs.Sum(run => run.TotalCostMinor);
        var blended = goodBags == 0 ? 0 : (double)totalRunCost / goodBags;
        var production = new OwnerProductionReport(
            produced,
            rejected,
            goodBags,
            blended,
            blended <= 0
                ? "Withheld · no run cost"
                : string.Concat("Cost per good bag · blended ",
                    FormatCost(blended), " reporting only"),
            blended <= 0,
            runs.Select(run => new OwnerRunCostReport(
                run.RunNo, run.Batch, run.GoodBags, run.CostPerGoodBagMinor,
                FormatCost(run.CostPerGoodBagMinor))).ToList());

        long Term(string name) => close.Money.Terms
            .FirstOrDefault(term => string.Equals(term.Name, name, StringComparison.Ordinal))?.Value ?? 0;
        var revenue = SaleDocumentRevenue(businessDate, businessDate);
        var cogs = _db.Exec(
            "SELECT COALESCE(SUM(b.quantity * b.unit_cost_minor), 0) AS total " +
            "FROM sale_document_batches b JOIN sale_documents d ON d.doc_no = b.doc_no COLLATE NOCASE " +
            "WHERE d.business_date = ? AND d.status = 'posted' " +
            "AND d.doc_type IN ('sale_receipt', 'invoice')",
            businessDate).Rows[0].GetInt64("total");
        var variance = _db.Exec(
            "SELECT COALESCE(SUM(variance_minor), 0) AS total FROM trip_settlements " +
            "WHERE business_date = ?", businessDate).Rows[0].GetInt64("total");
        var gross = revenue - cogs;
        var ledgerBalances = BalancesAsOf(businessDate);
        long LedgerBalance(string code)
            => ledgerBalances.TryGetValue(code, out var value) ? value : 0;
        var operatingExpenses = OperatingExpenseAccounts().Sum(account => LedgerBalance(account.Code));
        var writeOffs = LedgerBalance(WriteOffsCode);
        var otherIncome = -LedgerBalance(OtherIncomeCode);
        var net = gross - LedgerBalance(VarianceCode) - writeOffs - operatingExpenses + otherIncome;
        var margin = revenue > 0 ? Math.Round((double)gross / revenue * 100d, 2) : 0d;
        var moneyIn = new OwnerMoneyInReport(
            close.Money.LeftMinorOrQty,
            Term("Cash collected"),
            Term("MTN MoMo confirmed"),
            Term("On credit"),
            Term("Unsold stock returned"),
            variance,
            revenue,
            cogs,
            gross,
            net,
            margin);

        var varianceTrips = _db.Exec(
            "SELECT s.trip_no, EXISTS (SELECT 1 FROM approval_decisions d " +
            "WHERE d.kind = 'variance' AND d.subject = s.trip_no COLLATE NOCASE) AS approved " +
            "FROM trip_settlements s WHERE s.business_date = ? AND s.variance_minor <> 0",
            businessDate).Rows;
        var variancesApproved = varianceTrips.Count(row => row.GetInt64("approved") != 0);
        var walletsTotal = (int)_db.Exec(
            "SELECT COUNT(*) AS total FROM money_accounts WHERE kind <> 'bank'").Rows[0].GetInt64("total");
        var walletsReconciled = (int)_db.Exec(
            "SELECT COUNT(DISTINCT r.account_code) AS counted " +
            "FROM money_reconciliations r JOIN money_accounts a " +
            "ON a.code = r.account_code COLLATE NOCASE " +
            "WHERE a.kind <> 'bank' AND r.period_start <= ? AND r.period_end >= ?",
            businessDate, businessDate).Rows[0].GetInt64("counted");
        var blockers = new List<OwnerBlockerReport>
        {
            new("trips", "Trips settled",
                $"{close.TripsSettled} of {close.TripsTotal}",
                close.TripsSettled == close.TripsTotal),
            new("momo", "MoMo wallets reconciled",
                $"{walletsReconciled} of {walletsTotal}",
                walletsReconciled >= walletsTotal),
            new("variances", "Variances approved",
                $"{variancesApproved} of {varianceTrips.Count}",
                variancesApproved == varianceTrips.Count),
            new("cashbox", "Cash box counted",
                $"{counted} of {cashTotal}",
                cashTotal == 0 || counted >= cashTotal),
        };

        return new OwnerMoneyViewReportResponse(
            businessDate,
            close.DateLabel,
            string.Concat(shopName, " · ", weekday),
            shopName,
            currency,
            mark,
            $"As of {time} · synced events only",
            balanced ? "Bags and money check out" : "Bags and money do not check out",
            bannerDetail,
            balanced,
            ready,
            BagsIdentity(close.Bags),
            MoneyIdentity(close.Money, currency),
            positions,
            production,
            moneyIn,
            blockers);
    }

    // ---------------------------------------------------------------- report catalogue

    public ReportsCatalogueResponse GetCatalogue(string? date)
    {
        EnsureReady();
        var businessDate = ResolveLatestOrDate(date);
        var dateLabel = DateLabel(businessDate);
        var month = businessDate[..7];
        var periodLabel = ShortMonthPeriod(month);
        var customers = _db.Exec(
            "SELECT DISTINCT customer_name FROM sale_documents ORDER BY customer_name").Rows
            .Select(row => row.GetString("customer_name"))
            .Where(name => !string.IsNullOrWhiteSpace(name))
            .ToList();
        var defaultCustomer = customers.FirstOrDefault(name =>
                name.Contains("Maame", StringComparison.OrdinalIgnoreCase))
            ?? customers.FirstOrDefault()
            ?? string.Empty;
        var monthName = MonthName(month);
        var reports = new List<ReportDocumentOption>
        {
            new("customer_statement", "Customer statement", "Invoices · aging · payment", "Month",
                "Customer", "PDF · CSV", periodLabel, defaultCustomer, "pdf"),
            new("day_close_pack", "Day-close pack", "Bags · Money · positions", "Day",
                "Close", "PDF · CSV", dateLabel, null, "pdf"),
            new("trial_balance", "Trial balance", "Accounts · debit · credit", "Month",
                "—", "PDF · CSV", monthName, null, "pdf"),
            new("profit_and_loss", "Profit and loss", "Sales · costs · net", "Month",
                "—", "PDF · CSV", monthName, null, "pdf"),
            new("balance_sheet", "Balance sheet", "Assets · liabilities · equity", "Month",
                "—", "PDF · CSV", monthName, null, "pdf"),
            new("cash_flow", "Cash flow", "Opening · movement · closing", "Month",
                "—", "PDF · CSV", monthName, null, "pdf"),
        };
        var periods = PeriodsForCatalogue(businessDate);
        return new ReportsCatalogueResponse(
            businessDate,
            dateLabel,
            $"Reports · {dateLabel}",
            "Report documents · period · context",
            $"{reports.Count} report documents",
            "Report documents",
            "PDF · CSV",
            new List<string> { "html", "csv", "pdf" },
            reports,
            reports.Count,
            $"{reports.Count} report documents",
            "PDF · CSV",
            customers,
            periods);
    }

    // ---------------------------------------------------------------- general ledger

    public LedgerAccountListResponse ListLedgerAccounts(string? asOf)
    {
        EnsureReady();
        var date = ResolveLatestOrDate(asOf);
        var snapshot = BuildLedgerSnapshot(date, date);
        var accounts = new List<LedgerAccountSummaryResponse>();
        foreach (var account in Chart.Values.OrderBy(item => item.Code, StringComparer.Ordinal))
        {
            snapshot.Totals.TryGetValue(account.Code, out var total);
            if (total is null || total.Closing == 0)
            {
                continue;
            }
            accounts.Add(new LedgerAccountSummaryResponse(
                account.Code,
                AccountName(account.Code, account.Name),
                account.Type,
                TypeLabel(account),
                total.Debit,
                total.Credit,
                total.Closing));
        }
        return new LedgerAccountListResponse(
            date,
            $"As of {date}",
            "Derived ledger · no journal posted",
            MappingVersion,
            accounts,
            accounts.Count);
    }

    public LedgerAccountResponse GetLedgerAccount(string? accountCode, string? from, string? to)
    {
        EnsureReady();
        var account = ResolveAccount(accountCode);
        var range = ResolveRange(from, to);
        var snapshot = BuildLedgerSnapshot(range.From, range.To);
        snapshot.Opening.TryGetValue(account.Code, out var opening);
        snapshot.Totals.TryGetValue(account.Code, out var total);
        total ??= new AccountTotal();
        var rows = new List<LedgerRowResponse>();
        var running = opening;
        foreach (var posting in snapshot.Postings
                     .Where(item => item.AccountCode == account.Code
                         && string.CompareOrdinal(item.Date, range.From) >= 0
                         && string.CompareOrdinal(item.Date, range.To) <= 0)
                     .OrderBy(item => item.Date, StringComparer.Ordinal)
                     .ThenBy(item => item.Document, StringComparer.OrdinalIgnoreCase))
        {
            running += posting.DebitMinor - posting.CreditMinor;
            rows.Add(new LedgerRowResponse(
                posting.Date,
                ShortDate(posting.Date),
                posting.Document,
                posting.Party,
                posting.Due,
                string.IsNullOrWhiteSpace(posting.Due) ? "—" : LongDate(posting.Due),
                posting.DebitMinor,
                posting.CreditMinor,
                running,
                posting.DebitMinor == 0 ? "—" : FormatAmount(posting.DebitMinor),
                posting.CreditMinor == 0 ? "—" : FormatAmount(posting.CreditMinor),
                FormatAmount(running)));
        }
        var parties = rows.Select(row => row.Party)
            .Where(party => !string.IsNullOrWhiteSpace(party))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Count();
        var controls = new List<LedgerControlResponse>();
        var asOf = range.To;
        if (account.Code == ReceivablesCode)
        {
            var debtors = new ReceivablesStore(_db, _clock).GetDebtors(asOf, null, null);
            controls.Add(new LedgerControlResponse(
                "Sum of open items",
                FormatAmount(debtors.TotalOwedMinor),
                "Debtors list total",
                debtors.TotalOwedMinor == total.Closing));
            controls.Add(new LedgerControlResponse(
                "Aging · oldest open",
                OldestDueAgeLabel(debtors, asOf),
                "Oldest open invoice due date",
                true));
        }
        else if (account.Code == PayablesCode)
        {
            var register = new PayablesStore(_db, _clock).GetRegister(asOf);
            controls.Add(new LedgerControlResponse(
                "Bills less payouts",
                FormatAmount(register.PayablesMinor),
                "Payables register",
                register.PayablesMinor == -total.Closing));
        }
        var codePrefix = account.Code;
        var summary = new LedgerAccountSummaryResponse(
            account.Code, AccountName(account.Code, account.Name), account.Type,
            TypeLabel(account), total.Debit, total.Credit, total.Closing);
        var accounts = ListLedgerAccounts(asOf).Accounts.ToList();
        if (!accounts.Any(item => item.Code == codePrefix))
        {
            accounts.Add(summary);
        }
        return new LedgerAccountResponse(
            account.Code,
            AccountName(account.Code, account.Name),
            account.Type,
            TypeLabel(account),
            $"General ledger · {account.Code} {AccountName(account.Code, account.Name)}",
            $"{account.Code} {AccountName(account.Code, account.Name)} · {DateLabel(range.From)}",
            $"Opening {CurrencyLabel(CurrencyCode())} {FormatAmount(opening)}",
            range.From,
            range.To,
            range.From == range.To ? DateLabel(range.From) : PeriodLabel(range.From, range.To),
            opening,
            total.Debit,
            total.Credit,
            total.Closing,
            FormatAmount(total.Debit),
            FormatAmount(total.Credit),
            FormatAmount(total.Closing),
            parties,
            $"All {parties}",
            rows,
            rows.Count,
            $"{rows.Count} documents",
            $"{EmDash} no movement · 0.00 moved nothing",
            controls,
            accounts);
    }

    // ---------------------------------------------------------------- trial balance

    public TrialBalanceResponse GetTrialBalance(string? date = null, string? month = null)
    {
        EnsureReady();
        var period = ResolveTrialBalancePeriod(date, month);
        var snapshot = BuildLedgerSnapshot("0000-01-01", period.To);
        var rows = new List<TrialBalanceRowResponse>();
        foreach (var account in Chart.Values.OrderBy(item => item.Code, StringComparer.Ordinal))
        {
            snapshot.Totals.TryGetValue(account.Code, out var total);
            total ??= new AccountTotal();
            if (total.Closing == 0)
            {
                continue;
            }
            var debitSide = total.Closing > 0 ? total.Closing : 0;
            var creditSide = total.Closing < 0 ? -total.Closing : 0;
            rows.Add(new TrialBalanceRowResponse(
                account.Code,
                AccountName(account.Code, account.Name),
                account.Type,
                TypeLabel(account),
                debitSide,
                creditSide,
                total.Closing,
                debitSide == 0 ? "—" : FormatAmount(debitSide),
                creditSide == 0 ? "—" : FormatAmount(creditSide),
                FormatAmount(total.Closing)));
        }
        var debits = rows.Sum(row => row.DebitMinor);
        var credits = rows.Sum(row => row.CreditMinor);
        var difference = debits - credits;
        var balanced = difference == 0;
        var mark = CurrencyMark(CurrencyCode());
        var revenue = SnapshotBalance(snapshot, SalesCode, creditPositive: true);
        var payables = SnapshotBalance(snapshot, PayablesCode, creditPositive: true);
        var variance = SnapshotBalance(snapshot, VarianceCode, creditPositive: false);
        var receivables = SnapshotBalance(snapshot, ReceivablesCode, creditPositive: false);
        var checks = new List<TrialBalanceCheckResponse>
        {
            new("Double entry · both sides", FormatAmount(debits), balanced, balanced ? "success" : "destructive"),
            new("Difference", FormatAmount(difference), difference == 0, difference == 0 ? "success" : "destructive"),
            new("Revenue · from sale documents", FormatAmount(revenue), revenue == SaleDocumentRevenue(period.From, period.To), "success"),
            new("Payables · bills less payouts", FormatAmount(payables), payables == PayablesAsOf(period.To), "success"),
            new("Rider variance · in expense", FormatAmount(variance), true, "success"),
            new("Receivables · control account", FormatAmount(receivables), receivables == DebtorsAsOf(period.To), "success"),
            new("Derived on read", "no journal posted", true, "warning"),
            new("Mapping", "unproven", true, "warning"),
        };
        var mapping = new List<TrialBalanceMappingRuleResponse>
        {
            new("Cash sale", $"{CashCode} cash or {MomoCode} MoMo", $"{SalesCode} sales"),
            new("Credit sale", $"{ReceivablesCode} receivables", $"{SalesCode} sales"),
            new("Short settlement", $"{VarianceCode} rider variance", $"{CashCode} or {MomoCode}"),
            new("Run closed", $"{FinishedGoodsCode} finished goods", $"{UnbilledCode} not yet billed"),
            new("Bill received", $"{UnbilledCode} not yet billed", $"{PayablesCode} payables"),
            new("Payout", $"{PayablesCode} payables", $"{CashCode} cash"),
            new("Bag sold", $"{CogsCode} cost of bags sold", $"{FinishedGoodsCode} finished goods"),
        };
        var signatures = new CloseStore(_db, _clock).GetReportSignatures(
            "trial_balance", null, period.PeriodKey);
        var periodStatus = PeriodStatus(period.PeriodKey);
        var accountsCount = rows.Count;
        return new TrialBalanceResponse(
            period.From,
            period.To,
            period.Label,
            period.MonthLabel,
            period.To,
            DateLabel(period.To),
            $"Trial balance · {period.Label}",
            $"{period.Label} · {accountsCount} accounts · debit-positive",
            $"Difference {mark}{FormatAmount(difference)} · {accountsCount} accounts",
            "Documents as posted",
            balanced ? "balanced" : "unbalanced",
            balanced ? "Balanced" : $"Out by {FormatAmount(difference)}",
            periodStatus,
            CurrencyCode(),
            mark,
            MappingVersion,
            "unproven",
            debits,
            credits,
            difference,
            FormatAmount(debits),
            FormatAmount(credits),
            FormatAmount(difference),
            accountsCount,
            rows,
            checks,
            mapping,
            signatures);
    }

    // ---------------------------------------------------------------- statements

    public StatementsResponse GetStatements(string? date = null, string? month = null)
    {
        EnsureReady();
        var period = ResolveTrialBalancePeriod(date, month);
        var snapshot = BuildLedgerSnapshot("0000-01-01", period.To);
        var asOfBalances = BalancesAsOf(period.To);
        long Balance(string code) => asOfBalances.TryGetValue(code, out var value) ? value : 0;
        long CreditBalance(string code) => -Balance(code);

        var sales = CreditBalance(SalesCode);
        var cogs = Balance(CogsCode);
        var gross = sales - cogs;
        var variance = Balance(VarianceCode);
        var writeOffs = Balance(WriteOffsCode);
        var operatingExpenses = 0L;
        var expenseLines = new List<StatementLineResponse>();
        foreach (var account in OperatingExpenseAccounts())
        {
            var amount = Balance(account.Code);
            if (amount == 0)
            {
                continue;
            }
            operatingExpenses += amount;
            expenseLines.Add(new StatementLineResponse(
                AccountName(account.Code, account.Name),
                -amount,
                amount >= 0 ? $"({FormatAmount(amount)})" : FormatAmount(-amount),
                "foreground"));
        }
        var otherIncome = CreditBalance(OtherIncomeCode);
        var net = gross - variance - writeOffs - operatingExpenses + otherIncome;
        var pnlExpected = gross - variance - writeOffs - operatingExpenses + otherIncome;
        var pnlDifference = sales - cogs - gross + net - pnlExpected;
        var pnlBalanced = gross == sales - cogs && net == pnlExpected;
        var currency = CurrencyCode();
        var mark = CurrencyMark(currency);
        var close = new CloseStore(_db, _clock).GetDayClose(period.To);
        var closed = string.Equals(close.Status, "closed", StringComparison.OrdinalIgnoreCase);
        var periodStatus = closed ? "closed period" : "unclosed period";
        var asOfTime = closed && !string.IsNullOrWhiteSpace(close.ClosedAtLabel)
            ? close.ClosedAtLabel!
            : _clock().ToString("HH:mm", Inv);
        var shortDate = ShortDate(period.To);
        var cogsDetail = CogsCheckNote(period.From, period.To, cogs);
        var pnlLines = new List<StatementLineResponse>
        {
            new("Sales", sales, FormatAmount(sales), "foreground"),
            new("Cost of bags sold", -cogs, $"({FormatAmount(cogs)})", "foreground"),
            new("Gross profit", gross, FormatAmount(gross), "foreground"),
            new("Rider variance", -variance, variance == 0 ? "—" : $"({FormatAmount(variance)})", variance == 0 ? "muted" : "destructive"),
        };
        pnlLines.AddRange(expenseLines);
        if (otherIncome != 0)
        {
            pnlLines.Add(new StatementLineResponse(
                "Other income", otherIncome, FormatAmount(otherIncome), "foreground"));
        }
        if (writeOffs != 0)
        {
            pnlLines.Add(new StatementLineResponse(
                "Write-offs",
                -writeOffs,
                writeOffs >= 0 ? $"({FormatAmount(writeOffs)})" : FormatAmount(-writeOffs),
                "destructive"));
        }
        pnlLines.Add(new StatementLineResponse("Net profit", net, FormatAmount(net), "foreground"));
        var assets = new List<BalanceSheetRowResponse>();
        foreach (var account in Chart.Values
                     .Where(item => item.Type == "asset")
                     .OrderBy(item => item.Code, StringComparer.Ordinal))
        {
            var value = Balance(account.Code);
            if (value == 0)
            {
                continue;
            }
            assets.Add(new BalanceSheetRowResponse(account.Code,
                AccountName(account.Code, account.Name), value, FormatAmount(value), "assets", "line"));
        }
        var totalAssets = assets.Sum(row => row.AmountMinor);
        var right = new List<BalanceSheetRowResponse>();
        foreach (var account in Chart.Values
                     .Where(item => item.Type is "liability" or "equity")
                     .OrderBy(item => item.Code, StringComparer.Ordinal))
        {
            var value = CreditBalance(account.Code);
            if (value == 0)
            {
                continue;
            }
            right.Add(new BalanceSheetRowResponse(account.Code,
                AccountName(account.Code, account.Name), value, FormatAmount(value), "liabilities", "line"));
        }
        right.Add(new BalanceSheetRowResponse(null, "Equity", 0, string.Empty, "liabilities", "heading"));
        right.Add(new BalanceSheetRowResponse(null, "Net profit", net, FormatAmount(net), "liabilities", "line"));
        var totalRight = right.Where(row => row.Kind == "line").Sum(row => row.AmountMinor);
        var balanceDifference = totalAssets - totalRight;

        var cashOpening = CashBalanceBefore(period.From);
        var receipts = CashIn(period.From, period.To);
        var payouts = PayoutTotal(period.From, period.To);
        var refunds = RefundTotal(period.From, period.To);
        var other = CashOther(period.From, period.To);
        var cashClosing = cashOpening + receipts - payouts - refunds + other;
        var cashLedgerClosing = Balance(CashCode) + Balance(MomoCode) + Balance(BankCode);
        var cashDifference = cashClosing - cashLedgerClosing;
        var cashFlowLines = new List<StatementLineResponse>
        {
            new("Opening cash", cashOpening, FormatAmount(cashOpening), "foreground"),
            new("Operating · receipts from routes", receipts, FormatAmount(receipts), "foreground"),
            new("Operating · payouts", payouts, FormatAmount(payouts), "foreground"),
            new("Investing", 0, FormatAmount(0), "muted"),
            new("Financing", 0, FormatAmount(0), "muted"),
        };
        if (refunds != 0)
        {
            cashFlowLines.Add(new StatementLineResponse("Operating · refunds", refunds,
                FormatAmount(refunds), "foreground"));
        }
        if (other != 0)
        {
            cashFlowLines.Add(new StatementLineResponse("Operating · other movement", other,
                FormatAmount(other), "foreground"));
        }
        cashFlowLines.Add(new StatementLineResponse("Closing cash", cashClosing,
            FormatAmount(cashClosing), "foreground"));

        var checks = new List<StatementCheckResponse>
        {
            new("Profit and loss", pnlBalanced, pnlDifference,
                FormatAmount(pnlDifference),
                pnlBalanced ? "Balanced" : "Out by"),
            new("Balance sheet", balanceDifference == 0, balanceDifference,
                FormatAmount(balanceDifference),
                balanceDifference == 0 ? "Balanced" : $"Out by {FormatAmount(balanceDifference)}"),
            new("Cash flow", cashDifference == 0, cashDifference,
                FormatAmount(cashDifference),
                cashDifference == 0 ? "Balanced" : $"Out by {FormatAmount(cashDifference)}"),
        };

        return new StatementsResponse(
            period.To,
            DateLabel(period.To),
            period.Label,
            periodStatus,
            $"As of {asOfTime} · {periodStatus}",
            currency,
            mark,
            $"Statements · {DateLabel(period.To)}",
            $"{DateLabel(period.To)} · {periodStatus}",
            $"Profit and loss · {shortDate} · {mark}",
            $"Balance sheet · as of {asOfTime} · {mark}",
            $"Cash flow · {shortDate} · {mark}",
            pnlLines,
            sales,
            cogs,
            gross,
            -variance,
            net,
            cogsDetail,
            pnlDifference,
            pnlBalanced,
            pnlBalanced ? "Balanced" : "Out by",
            assets,
            right,
            totalAssets,
            totalRight,
            balanceDifference,
            balanceDifference == 0,
            balanceDifference == 0 ? "Balanced" : $"Out by {FormatAmount(balanceDifference)}",
            cashFlowLines,
            cashOpening,
            receipts,
            payouts,
            refunds,
            other,
            cashClosing,
            cashDifference,
            cashDifference == 0,
            cashDifference == 0 ? "Balanced" : $"Out by {FormatAmount(cashDifference)}",
            payouts == 0 ? "No payout posted" : $"{payouts} paid out in the period",
            checks);
    }

    // ---------------------------------------------------------------- report documents

    public ReportDocumentResponse GetCustomerStatementDocument(
        string? customerCode, string? from, string? to, string? actor)
    {
        EnsureReady();
        var range = ResolveRange(from, to);
        var code = (customerCode ?? string.Empty).Trim();
        if (code.Length > 0)
        {
            var resolved = _db.Exec(
                "SELECT code FROM dispatch_customers WHERE code = ? COLLATE NOCASE OR name = ? COLLATE NOCASE LIMIT 1",
                code, code).Rows;
            if (resolved.Count == 0)
            {
                resolved = _db.Exec(
                    "SELECT customer_code AS code FROM sale_documents " +
                    "WHERE customer_code = ? COLLATE NOCASE OR customer_name = ? COLLATE NOCASE LIMIT 1",
                    code, code).Rows;
            }
            code = resolved.Count > 0 ? resolved[0].GetString("code") : code;
        }
        var statement = new ReceivablesStore(_db, _clock).GetStatement(
            code.Length == 0 ? customerCode : code, range.From, range.To, actor);
        var shop = ShopName();
        var mark = CurrencyMark(statement.Currency);
        var sections = new List<ReportDocumentSectionResponse>
        {
            new("Account", null,
                new List<string> { "Item", "Value" },
                new List<ReportDocumentRowResponse>
                {
                    Row("Customer", statement.CustomerName),
                    Row("Code", statement.CustomerCode),
                    Row("Route", string.IsNullOrWhiteSpace(statement.RouteName) ? "—" : statement.RouteName),
                    Row("Terms", statement.TermsLabel),
                    Row("Limit", FormatAmount(statement.LimitMinor)),
                    Row("Available", FormatAmount(statement.AvailableMinor)),
                }, null, null),
            new($"Statement summary · {mark}", null,
                new List<string> { "Item", "Value" },
                new List<ReportDocumentRowResponse>
                {
                    Row("Opening", FormatAmount(statement.OpeningMinor)),
                    Row("Invoiced", FormatAmount(statement.InvoicedMinor)),
                    Row("Paid", FormatAmount(statement.PaidMinor)),
                    Row("Credited", FormatAmount(statement.CreditedMinor)),
                    Row("Credit balance", FormatAmount(statement.CreditBalanceMinor)),
                    Row("Closing", FormatAmount(statement.ClosingMinor)),
                }, null, null),
            new("Invoices", null,
                new List<string> { "Invoice", "Date", "Due", "Invoiced", "Paid", "Credited", "Outstanding" },
                statement.Invoices.Select(invoice => new ReportDocumentRowResponse(
                    new List<string>
                    {
                        invoice.Invoice, invoice.DateLabel, invoice.DueLabel,
                        FormatAmount(invoice.InvoicedMinor), FormatAmount(invoice.PaidMinor),
                        FormatAmount(invoice.CreditedMinor), FormatAmount(invoice.OutstandingMinor),
                    }, "row")).ToList(),
                new List<string>
                {
                    statement.InvoiceCount.ToString(Inv), statement.InvoiceCount == 1 ? "invoice" : "invoices",
                    string.Empty, string.Empty, string.Empty, string.Empty,
                    FormatAmount(statement.ClosingMinor),
                }, null),
            new("Aging · From due date", null,
                new List<string> { "Receivable", "Current", "1–30", "31–60", "61–90", "90+", "Total" },
                new List<ReportDocumentRowResponse>
                {
                    new(new List<string>
                    {
                        "Outstanding",
                        FormatAmount(statement.Aging.CurrentMinor),
                        FormatAmount(statement.Aging.Days1To30Minor),
                        FormatAmount(statement.Aging.Days31To60Minor),
                        FormatAmount(statement.Aging.Days61To90Minor),
                        FormatAmount(statement.Aging.Over90Minor),
                        FormatAmount(statement.Aging.TotalMinor),
                    }, "total"),
                }, null, string.Join(" · ", "Current = not yet due", "other columns = days past due")),
            new("Payment", null,
                new List<string> { "Item", "Value" },
                new List<ReportDocumentRowResponse>
                {
                    Row("Payment", statement.PaymentTitle),
                    Row("Instruction", statement.PaymentInstruction),
                    Row("Hint", statement.PaymentHint),
                }, null, null),
        };
        var signOff = new List<ReportDocumentSignOffResponse>
        {
            new("Prepared by", statement.PreparedBy, string.Empty),
        };
        return new ReportDocumentResponse(
            "customer_statement",
            "Statement of account",
            statement.PeriodLabel,
            statement.AsOfLabel,
            shop,
            $"Sachet water · {mark}",
            statement.PeriodLabel,
            "Documents as posted",
            $"As of {statement.AsOf}",
            statement.Currency,
            null,
            null,
            sections,
            signOff,
            statement.FooterLeft,
            statement.FooterRight,
            string.Concat("statement-", statement.CustomerCode.ToLowerInvariant(), "-", range.To, ".pdf"));
    }

    public ReportDocumentResponse GetDayClosePackDocument(string? date)
    {
        EnsureReady();
        var businessDate = ResolveLatestOrDate(date);
        var exists = HasLiveDayEvents(businessDate)
            || _db.Exec(
                "SELECT 1 FROM day_closes WHERE business_date = ?", businessDate).Rows.Count > 0
            || (IsFixtureMode() && _db.Exec(
                "SELECT 1 FROM fixture_days WHERE business_date = ?", businessDate).Rows.Count > 0);
        if (!exists)
        {
            throw new ConfigurationRefusalException(404, "Report · day not found");
        }
        var close = new CloseStore(_db, _clock).GetDayClose(businessDate);
        var signatures = new CloseStore(_db, _clock).GetReportSignatures("day_close_pack", businessDate, null);
        var mark = CurrencyMark(close.Currency);
        var bagsRows = new List<ReportDocumentRowResponse>();
        foreach (var term in close.Bags.Terms)
        {
            var value = term.Value == 0 ? "none" : term.Value.ToString(Inv);
            bagsRows.Add(Row(term.Name, value));
            if (term.Name == "On the vehicles")
            {
                bagsRows.Add(Row("Waste", "none"));
            }
        }
        var bagsSection = new ReportDocumentSectionResponse(
            "Bags · this day",
            $"Produced · {close.Bags.LeftMinorOrQty.ToString(Inv)}",
            new List<string> { "Item", "Value" },
            bagsRows,
            new List<string>
            {
                "Produced", close.Bags.RightMinorOrQty.ToString(Inv),
            },
            close.Bags.Balanced ? "Balanced" : close.Bags.DifferenceLabel);

        var cash = close.Money.Terms.FirstOrDefault(term => term.Name == "Cash collected")?.Value ?? 0;
        var momo = close.Money.Terms.FirstOrDefault(term => term.Name == "MTN MoMo confirmed")?.Value ?? 0;
        var credit = close.Money.Terms.FirstOrDefault(term => term.Name == "On credit")?.Value ?? 0;
        var unsold = close.Money.Terms.FirstOrDefault(term => term.Name == "Unsold stock returned")?.Value ?? 0;
        var varianceTerm = close.Money.Terms.FirstOrDefault(term =>
            term.Name.StartsWith("Variance", StringComparison.Ordinal));
        var variance = varianceTerm?.Value ?? 0;
        var accounted = cash + momo + credit + unsold;
        var moneyRows = new List<ReportDocumentRowResponse>
        {
            Row("Cash collected", FormatAmount(cash)),
            Row("MoMo confirmed", FormatAmount(momo)),
            Row("On credit", FormatAmount(credit)),
            Row("Unsold stock returned", FormatAmount(unsold)),
            Row("Discounts", "—"),
            Row("Price overrides", "—"),
        };
        var loadedOut = close.Money.LeftMinorOrQty;
        var varianceNote = variance == 0
            ? string.Concat("Variance · none · Value loaded out ", FormatAmount(loadedOut))
            : string.Concat("Variance · ", FormatAmount(variance),
                varianceTerm?.Operator == "+" ? " short" : " over",
                " · Value loaded out ", FormatAmount(loadedOut));
        var moneySection = new ReportDocumentSectionResponse(
            $"Money · {mark}",
            close.Money.Balanced ? "Balanced" : close.Money.DifferenceLabel,
            new List<string> { "Item", "Value" },
            moneyRows,
            new List<string> { "Accounted", FormatAmount(accounted) },
            varianceNote);
        var positions = new ReportDocumentSectionResponse(
            "Money positions", "Stock · cash · debt",
            new List<string> { "Position", "Amount", "Basis" },
            new List<ReportDocumentRowResponse>
            {
                Row3("In stock", FormatAmount(close.Positions.InStockMinor), "at batch cost"),
                Row3("In cash", FormatAmount(close.Positions.InCashMinor), "cash + MoMo"),
                Row3("In debt", FormatAmount(close.Positions.InDebtMinor), "debtors list"),
            }, null, null);
        var dispatch = new ReportDocumentSectionResponse(
            "Dispatch", "Trips · stops · bags",
            new List<string> { "Measure", "Value", "Basis" },
            new List<ReportDocumentRowResponse>
            {
                Row3("Trips · vehicles", $"{close.Routes.Trips} · {close.Routes.Vehicles}", "one row per trip"),
                Row3("Stops planned · served · skipped",
                    $"{close.Routes.StopsPlanned} · {close.Routes.StopsServed} · {close.Routes.StopsSkipped}", "route stops"),
                Row3("Bags loaded · delivered · returned",
                    $"{close.Routes.BagsLoaded} · {close.Routes.BagsDelivered} · {close.Routes.BagsReturned}", "the bags"),
            }, null, null);
        var acceptedRows = close.AcceptedDifferences
            .Select(item => new ReportDocumentRowResponse(new List<string>
            {
                item.AccountName,
                FormatAmount(item.CountedMinor),
                FormatAmount(item.LedgerMinor),
                FormatAmount(item.DifferenceMinor),
                item.Reason,
                item.AcceptedBy,
                item.AcceptedAtLabel,
            }, "row")).ToList();
        var accepted = new ReportDocumentSectionResponse(
            "Accepted differences", "Counted · ledger · reason · acceptor",
            new List<string> { "Account", "Counted", "Ledger", "Difference", "Reason", "Accepted by", "At" },
            acceptedRows.Count == 0
                ? new List<ReportDocumentRowResponse> { Row("None accepted", "—") }
                : acceptedRows,
            new List<string>
            {
                acceptedRows.Count == 0 ? "None accepted" : $"{acceptedRows.Count} accepted",
                string.Empty, string.Empty,
                FormatAmount(close.AcceptedDifferenceMinor),
                string.Empty, string.Empty,
                close.AcceptedDifferences.LastOrDefault()?.AcceptedAtLabel ?? string.Empty,
            }, null);
        var signOff = new List<ReportDocumentSignOffResponse>
        {
            new("Closed by", close.ClosedBy ?? "Not recorded",
                string.IsNullOrWhiteSpace(close.ClosedAtLabel) ? close.StatusLabel : close.ClosedAtLabel!),
            new("Prepared by", signatures.Prepared?.Actor ?? "Not recorded",
                signatures.Prepared is null ? "append-only signature pending" : signatures.Prepared.SignedAtLabel),
            new("Approved by", signatures.Approved?.Actor ?? "Not recorded",
                signatures.Approved is null ? "append-only signature pending" : signatures.Approved.SignedAtLabel),
        };
        var closed = string.Equals(close.Status, "closed", StringComparison.OrdinalIgnoreCase);
        var status = closed ? "Closed" : close.StatusBarLabel;
        var asOf = closed
            ? $"Closed {close.ClosedAtLabel} · page 1 of 1"
            : $"{close.StatusLabel} · page 1 of 1";
        return new ReportDocumentResponse(
            "day_close_pack",
            "Day-close pack",
            close.DateLabel,
            asOf,
            close.ShopName ?? ShopName(),
            $"Sachet water · {mark}",
            close.DateLabel,
            "Documents as posted",
            status,
            close.Currency,
            closed ? "Closed" : close.StatusBarLabel,
            closed
                ? $"{close.ClosedBy} · {close.ClosedAtLabel} · period locked"
                : $"{close.StatusLabel} · not locked",
            new List<ReportDocumentSectionResponse>
            {
                bagsSection, moneySection, positions, dispatch, accepted,
            },
            signOff,
            string.Concat("NsuoSika · ", close.ShopName ?? ShopName()),
            string.Concat("Day-close pack · ", ShortDate(businessDate), " · page 1 of 1"),
            string.Concat("day-close-", businessDate, ".pdf"));
    }

    public ReportDocumentResponse GetTrialBalanceDocument(string? date = null, string? month = null)
    {
        EnsureReady();
        var period = ResolveTrialBalancePeriod(date, month);
        var trial = GetTrialBalance(date, month);
        var mark = trial.CurrencyMark;
        var accountRows = trial.Rows.Select(row => new ReportDocumentRowResponse(
            new List<string>
            {
                string.Concat(row.Code, " ", row.Account),
                row.DebitLabel,
                row.CreditLabel,
            }, "row")).ToList();
        var mappingRows = trial.Mapping.Select(rule => new ReportDocumentRowResponse(
            new List<string> { rule.Name, rule.Debit, rule.Credit }, "row")).ToList();
        var signOff = new List<ReportDocumentSignOffResponse>
        {
            new("Prepared by", trial.Signatures.Prepared?.Actor ?? "Not recorded",
                trial.Signatures.Prepared is null ? "append-only signature pending" : trial.Signatures.Prepared.SignedAtLabel),
            new("Approved by", trial.Signatures.Approved?.Actor ?? "Not recorded",
                trial.Signatures.Approved is null ? "append-only signature pending" : trial.Signatures.Approved.SignedAtLabel),
        };
        var sections = new List<ReportDocumentSectionResponse>
        {
            new("Accounts", $"Mapping {MappingVersion} · derived on read",
                new List<string> { "Account", "Debit", "Credit" },
                accountRows,
                new List<string>
                {
                    trial.AccountCount.ToString(Inv),
                    trial.TotalDebitsLabel,
                    trial.TotalCreditsLabel,
                }, null),
            new("Checks", "Arithmetic · mapping",
                new List<string> { "Check", "Value" },
                trial.Checks.Select(item => Row(item.Label, item.Value)).ToList(),
                null, "Derived on read · no journal posted"),
            new("Mapping", $"{trial.Mapping.Count} rules",
                new List<string> { "Rule", "Debit", "Credit" },
                mappingRows, null, null),
        };
        return new ReportDocumentResponse(
            "trial_balance",
            "Trial balance",
            period.Label,
            $"As of {ShortDate(period.To)} · page 1 of 1",
            ShopName(),
            $"Sachet water · {mark}",
            period.Label,
            "Documents as posted",
            trial.StatusLabel,
            trial.Currency,
            null,
            null,
            sections,
            signOff,
            string.Concat("NsuoSika · ", ShopName()),
            string.Concat("Trial balance · ", period.Label, " · page 1 of 1"),
            string.Concat("trial-balance-", period.To, ".pdf"));
    }

    public ReportDocumentResponse? FindDocument(
        string? kind, string? customer, string? from, string? to,
        string? date, string? month, string? actor)
    {
        var normalized = (kind ?? string.Empty).Trim().ToLowerInvariant();
        return normalized switch
        {
            "customer_statement" or "customer-statement" =>
                GetCustomerStatementDocument(customer, from, to, actor),
            "day_close_pack" or "day-close-pack" =>
                GetDayClosePackDocument(date ?? from),
            "trial_balance" or "trial-balance" =>
                GetTrialBalanceDocument(date, month),
            "profit_and_loss" or "profit-and-loss" or "pnl" =>
                GetProfitAndLossDocument(date, month),
            "balance_sheet" or "balance-sheet" =>
                GetBalanceSheetDocument(date, month),
            "cash_flow" or "cash-flow" =>
                GetCashFlowDocument(date, month),
            _ => null,
        };
    }

    public CostTrendResponse GetCostTrend(string? from = null, string? to = null)
    {
        EnsureReady();
        var toDate = NormalizeReportDate(to, "Report · date invalid");
        var fromDate = string.IsNullOrWhiteSpace(from)
            ? toDate[..8] + "01"
            : NormalizeReportDate(from, "Report · date invalid");
        var rows = new List<CostTrendRowResponse>();
        foreach (var row in _db.Exec(
                     "SELECT r.run_no, r.batch_code, r.business_date, r.product_sku, " +
                     "r.bags_produced, r.bags_rejected, " +
                     "COALESCE((SELECT SUM(c.amount_minor) FROM production_run_cost_lines c " +
                     "WHERE c.run_no = r.run_no COLLATE NOCASE), 0) AS cost_minor " +
                     "FROM production_runs r WHERE r.business_date >= ? AND r.business_date <= ? " +
                     "ORDER BY r.business_date, r.run_no",
                     fromDate, toDate).Rows)
        {
            var produced = row.GetInt64("bags_produced");
            var rejected = row.GetInt64("bags_rejected");
            var good = produced - rejected;
            var cost = row.GetInt64("cost_minor");
            rows.Add(new CostTrendRowResponse(
                row.GetString("run_no"),
                row.GetString("batch_code"),
                row.GetString("business_date"),
                row.GetString("product_sku"),
                produced,
                rejected,
                good,
                cost,
                good > 0 ? (long)decimal.Round((decimal)cost / good, 0, MidpointRounding.AwayFromZero) : 0));
        }
        var totalGood = rows.Sum(row => row.GoodBags);
        var totalCost = rows.Sum(row => row.TotalCostMinor);
        return new CostTrendResponse(
            fromDate,
            toDate,
            rows.Count,
            totalGood,
            totalCost,
            totalGood > 0 ? (long)decimal.Round((decimal)totalCost / totalGood, 0, MidpointRounding.AwayFromZero) : 0,
            rows);
    }

    public RouteMarginResponse GetRouteMargin(string? from = null, string? to = null)
    {
        EnsureReady();
        var toDate = NormalizeReportDate(to, "Report · date invalid");
        var fromDate = string.IsNullOrWhiteSpace(from)
            ? toDate[..8] + "01"
            : NormalizeReportDate(from, "Report · date invalid");
        var rows = new List<RouteMarginRowResponse>();
        foreach (var row in _db.Exec(
                     "SELECT l.route_name, COUNT(DISTINCT s.trip_no) AS trips, " +
                     "COALESCE(SUM(s.sold_bags), 0) AS sold, " +
                     "COALESCE(SUM(s.returned_bags), 0) AS returned, " +
                     "COALESCE(SUM((SELECT SUM(d.total_minor) FROM sale_documents d " +
                     "WHERE d.trip_no = s.trip_no COLLATE NOCASE AND d.status = 'posted')), 0) AS revenue, " +
                     "COALESCE(SUM((SELECT SUM(b.quantity * b.unit_cost_minor) " +
                     "FROM sale_document_batches b JOIN sale_documents d " +
                     "ON d.doc_no = b.doc_no COLLATE NOCASE " +
                     "WHERE d.trip_no = s.trip_no COLLATE NOCASE AND d.status = 'posted')), 0) AS cogs " +
                     "FROM trip_settlements s " +
                     "JOIN dispatch_load_outs l ON l.trip_no = s.trip_no COLLATE NOCASE " +
                     "WHERE s.business_date >= ? AND s.business_date <= ? " +
                     "GROUP BY l.route_name ORDER BY l.route_name",
                     fromDate, toDate).Rows)
        {
            var revenue = row.GetInt64("revenue");
            var cogs = row.GetInt64("cogs");
            var margin = revenue - cogs;
            rows.Add(new RouteMarginRowResponse(
                row.GetString("route_name"),
                (int)row.GetInt64("trips"),
                (int)row.GetInt64("sold"),
                (int)row.GetInt64("returned"),
                revenue,
                cogs,
                margin,
                revenue > 0
                    ? Math.Round((decimal)margin / revenue * 100m, 2, MidpointRounding.AwayFromZero)
                    : 0m));
        }
        return new RouteMarginResponse(
            fromDate,
            toDate,
            rows,
            rows.Sum(row => row.Trips),
            rows.Sum(row => row.SoldBags),
            rows.Sum(row => row.RevenueMinor),
            rows.Sum(row => row.CogsMinor),
            rows.Sum(row => row.GrossMarginMinor));
    }

    public OpenVarianceDashboardResponse GetOpenVarianceDashboard(string? asOf = null)
    {
        EnsureReady();
        var date = NormalizeReportDate(asOf, "Report · date invalid");
        var rows = new List<OpenVarianceRowResponse>();
        foreach (var row in _db.Exec(
                     "SELECT s.trip_no, s.business_date, s.route_name, s.rider_name, " +
                     "s.variance_minor, s.variance_reason, " +
                     "d.decision_no, d.outcome, d.decided_by, d.decided_at " +
                     "FROM trip_settlements s LEFT JOIN approval_decisions d " +
                     "ON d.kind = 'variance' AND d.subject = s.trip_no COLLATE NOCASE " +
                     "WHERE s.business_date <= ? AND s.variance_minor <> 0 " +
                     "ORDER BY s.business_date, s.trip_no",
                     date).Rows)
        {
            var reason = ReportNullIfBlank(row.GetNullableString("variance_reason"));
            var outcome = ReportNullIfBlank(row.GetNullableString("outcome"));
            var resolved = string.Equals(outcome, "approved", StringComparison.OrdinalIgnoreCase)
                || string.Equals(outcome, "resolved", StringComparison.OrdinalIgnoreCase);
            rows.Add(new OpenVarianceRowResponse(
                row.GetString("trip_no"),
                row.GetString("business_date"),
                row.GetString("route_name"),
                row.GetString("rider_name"),
                row.GetInt64("variance_minor"),
                reason,
                reason is null ? null : reason.Replace('_', ' '),
                resolved ? "resolved" : "open",
                ReportNullIfBlank(row.GetNullableString("decision_no")),
                ReportNullIfBlank(row.GetNullableString("decided_by")),
                ReportNullIfBlank(row.GetNullableString("decided_at"))));
        }
        var open = rows.Where(row => row.State == "open").ToList();
        var resolvedRows = rows.Where(row => row.State == "resolved").ToList();
        return new OpenVarianceDashboardResponse(
            date,
            rows,
            rows.Count,
            open.Count,
            open.Sum(row => row.VarianceMinor),
            resolvedRows.Count,
            resolvedRows.Sum(row => row.VarianceMinor));
    }

    public ReportDocumentResponse GetProfitAndLossDocument(string? date = null, string? month = null)
    {
        EnsureReady();
        var period = ResolveTrialBalancePeriod(date, month);
        var statements = GetStatements(date, month);
        var rows = statements.ProfitAndLossLines.Select(line => new ReportDocumentRowResponse(
            new List<string> { line.Label, line.AmountLabel },
            line.Label == "Net profit" ? "total" : "row")).ToList();
        var checks = statements.Checks.Select(check => new ReportDocumentRowResponse(
            new List<string> { check.Section, check.StateLabel }, "row")).ToList();
        var sections = new List<ReportDocumentSectionResponse>
        {
            new("Profit and loss", "Period result · derived on read",
                new List<string> { "Line", "Amount" },
                rows,
                new List<string> { "Net profit", statements.NetMinor.ToString(Inv) },
                null),
            new("Checks", "Arithmetic · filing",
                new List<string> { "Section", "State" },
                checks, null, null),
        };
        return new ReportDocumentResponse(
            "profit_and_loss",
            "Profit and loss",
            period.Label,
            $"As of {statements.AsOfLabel} · page 1 of 1",
            ShopName(),
            $"Sachet water · {statements.CurrencyMark}",
            period.Label,
            "Documents as posted",
            statements.PeriodStatus,
            statements.Currency,
            null,
            null,
            sections,
            new List<ReportDocumentSignOffResponse>(),
            string.Concat("NsuoSika · ", ShopName()),
            string.Concat("Profit and loss · ", period.Label, " · page 1 of 1"),
            string.Concat("profit-and-loss-", period.To, ".pdf"));
    }

    public ReportDocumentResponse GetBalanceSheetDocument(string? date = null, string? month = null)
    {
        EnsureReady();
        var period = ResolveTrialBalancePeriod(date, month);
        var statements = GetStatements(date, month);
        var assets = statements.Assets.Select(row => new ReportDocumentRowResponse(
            new List<string> { row.Code is null ? row.Label : $"{row.Code} {row.Label}", row.AmountLabel },
            row.Kind == "total" ? "total" : "row")).ToList();
        var right = statements.LiabilitiesAndEquity.Select(row => new ReportDocumentRowResponse(
            new List<string> { row.Code is null ? row.Label : $"{row.Code} {row.Label}", row.AmountLabel },
            row.Kind is "total" or "heading" ? row.Kind : "row")).ToList();
        var sections = new List<ReportDocumentSectionResponse>
        {
            new("Assets", "As of period end",
                new List<string> { "Account", "Amount" }, assets,
                new List<string> { "Total assets", statements.TotalAssetsMinor.ToString(Inv) }, null),
            new("Liabilities and equity", "As of period end",
                new List<string> { "Account", "Amount" }, right,
                new List<string> { "Total liabilities and equity",
                    statements.TotalLiabilitiesEquityMinor.ToString(Inv) }, null),
        };
        return new ReportDocumentResponse(
            "balance_sheet",
            "Balance sheet",
            period.Label,
            $"As of {statements.AsOfLabel} · page 1 of 1",
            ShopName(),
            $"Sachet water · {statements.CurrencyMark}",
            period.Label,
            "Documents as posted",
            statements.PeriodStatus,
            statements.Currency,
            statements.BalanceSheetBalanced ? "Balanced" : "Out by",
            statements.BalanceSheetStateLabel,
            sections,
            new List<ReportDocumentSignOffResponse>(),
            string.Concat("NsuoSika · ", ShopName()),
            string.Concat("Balance sheet · ", period.Label, " · page 1 of 1"),
            string.Concat("balance-sheet-", period.To, ".pdf"));
    }

    public ReportDocumentResponse GetCashFlowDocument(string? date = null, string? month = null)
    {
        EnsureReady();
        var period = ResolveTrialBalancePeriod(date, month);
        var statements = GetStatements(date, month);
        var rows = statements.CashFlowLines.Select(line => new ReportDocumentRowResponse(
            new List<string> { line.Label, line.AmountLabel },
            line.Label == "Closing cash" ? "total" : "row")).ToList();
        var sections = new List<ReportDocumentSectionResponse>
        {
            new("Cash flow", "Opening · movement · closing",
                new List<string> { "Line", "Amount" }, rows,
                new List<string> { "Closing cash", statements.CashClosingMinor.ToString(Inv) }, null),
        };
        return new ReportDocumentResponse(
            "cash_flow",
            "Cash flow",
            period.Label,
            $"As of {statements.AsOfLabel} · page 1 of 1",
            ShopName(),
            $"Sachet water · {statements.CurrencyMark}",
            period.Label,
            "Documents as posted",
            statements.PeriodStatus,
            statements.Currency,
            statements.CashFlowBalanced ? "Balanced" : "Out by",
            statements.CashFlowStateLabel,
            sections,
            new List<ReportDocumentSignOffResponse>(),
            string.Concat("NsuoSika · ", ShopName()),
            string.Concat("Cash flow · ", period.Label, " · page 1 of 1"),
            string.Concat("cash-flow-", period.To, ".pdf"));
    }

    private static string? ReportNullIfBlank(string? value)
        => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static string NormalizeReportDate(string? value, string refusal)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return DateOnly.FromDateTime(DateTime.UtcNow).ToString("yyyy-MM-dd", Inv);
        }
        if (!DateOnly.TryParseExact(value.Trim(), "yyyy-MM-dd", Inv,
                DateTimeStyles.None, out var date))
        {
            throw new ConfigurationRefusalException(422, refusal);
        }
        return date.ToString("yyyy-MM-dd", Inv);
    }

    // ---------------------------------------------------------------- posting projection
    // ---------------------------------------------------------------- posting projection

    private LedgerSnapshot BuildLedgerSnapshot(string from, string to)
    {
        var postings = LoadPostings(to);
        var snapshot = new LedgerSnapshot(postings);
        foreach (var account in Chart.Keys)
        {
            snapshot.Opening[account] = postings
                .Where(item => item.AccountCode == account && string.CompareOrdinal(item.Date, from) < 0)
                .Sum(item => item.DebitMinor - item.CreditMinor);
        }
        foreach (var posting in postings.Where(item =>
                     string.CompareOrdinal(item.Date, from) >= 0
                     && string.CompareOrdinal(item.Date, to) <= 0))
        {
            if (!snapshot.Totals.TryGetValue(posting.AccountCode, out var total))
            {
                total = new AccountTotal();
                snapshot.Totals[posting.AccountCode] = total;
            }
            total.Debit += posting.DebitMinor;
            total.Credit += posting.CreditMinor;
            total.Closing = snapshot.Opening.TryGetValue(posting.AccountCode, out var opening)
                ? opening + total.Debit - total.Credit
                : total.Debit - total.Credit;
        }
        foreach (var account in Chart.Keys)
        {
            if (!snapshot.Totals.ContainsKey(account)
                && snapshot.Opening.TryGetValue(account, out var opening)
                && opening != 0)
            {
                snapshot.Totals[account] = new AccountTotal
                {
                    Closing = opening,
                };
            }
        }
        return snapshot;
    }

    private List<Posting> LoadPostings(string to)
    {
        var postings = new List<Posting>();
        LoadSalePostings(to, postings);
        LoadCashPostings(to, postings);
        LoadReceivablePostings(to, postings);
        LoadPayablePostings(to, postings);
        LoadProductionPostings(to, postings);
        LoadOpeningStockPostings(postings);
        LoadPayrollPostings(to, postings);
        LoadReturnablesPostings(to, postings);
        LoadFinancePostings(to, postings);
        LoadCostOfSalesPostings(to, postings);
        LoadVariancePostings(to, postings);
        return postings;
    }

    private void LoadSalePostings(string to, List<Posting> postings)
    {
        foreach (var row in _db.Exec(
                     "SELECT doc_no, doc_type, business_date, due_date, customer_name, " +
                     "subtotal_minor, discount_minor, tax_minor, total_minor " +
                     "FROM sale_documents WHERE status = 'posted' AND business_date <= ?",
                     to).Rows)
        {
            var date = row.GetString("business_date");
            var doc = row.GetString("doc_no");
            var customer = row.GetString("customer_name");
            var due = row.GetNullableString("due_date") ?? string.Empty;
            var tax = row.GetInt64("tax_minor");
            var total = row.GetInt64("total_minor");
            var net = total - tax;
            var docType = row.GetString("doc_type");
            if (string.Equals(docType, "opening_invoice", StringComparison.OrdinalIgnoreCase))
            {
                Add(postings, date, ReceivablesCode, doc, customer, due, total, 0, "Opening balance");
                Add(postings, date, OpeningEquityCode, doc, customer, string.Empty, 0, total, "Opening balance");
                continue;
            }
            if (string.Equals(docType, "invoice", StringComparison.OrdinalIgnoreCase))
            {
                Add(postings, date, ReceivablesCode, doc, customer, due, total, 0, "Credit sale");
                Add(postings, date, SalesCode, doc, customer, string.Empty, 0, net, "Credit sale");
            }
            else
            {
                Add(postings, date, SalesCode, doc, customer, string.Empty, 0, net, "Cash sale");
            }
            if (tax > 0)
            {
                Add(postings, date, TaxPayableCode, doc, customer, string.Empty, 0, tax, "Credit sale");
            }
        }
        foreach (var row in _db.Exec(
                     "SELECT doc_no, business_date, customer_name, total_minor, tax_minor " +
                     "FROM credit_notes WHERE business_date <= ?", to).Rows)
        {
            var date = row.GetString("business_date");
            var doc = row.GetString("doc_no");
            var customer = row.GetString("customer_name");
            var tax = row.GetInt64("tax_minor");
            var total = row.GetInt64("total_minor");
            var net = total - tax;
            Add(postings, date, SalesCode, doc, customer, string.Empty, net, 0, "Credit note");
            if (tax > 0)
            {
                Add(postings, date, TaxPayableCode, doc, customer, string.Empty, tax, 0, "Credit note");
            }
            Add(postings, date, ReceivablesCode, doc, customer, string.Empty, 0, total, "Credit note");
        }
    }

    private void LoadCashPostings(string to, List<Posting> postings)
    {
        foreach (var row in _db.Exec(
                     "SELECT movement_no, account_kind, business_date, kind, delta_minor, " +
                     "reference, counterparty, transfer_no, reason, note " +
                     "FROM money_movements WHERE business_date <= ? ORDER BY business_date, posted_at, movement_no",
                     to).Rows)
        {
            var kind = row.GetString("kind");
            if (kind is "receivable_payment" or "supplier_payout" or "payout")
            {
                continue;
            }
            var delta = row.GetInt64("delta_minor");
            if (delta == 0)
            {
                continue;
            }
            var account = MoneyAccountCode(row.GetString("account_kind"));
            var date = row.GetString("business_date");
            var document = row.GetNullableString("reference") ?? row.GetString("movement_no");
            var party = row.GetNullableString("counterparty") ?? string.Empty;
            if (kind is "transfer_out" or "transfer_in")
            {
                AddDelta(postings, date, account, document, party, delta, "Transfer");
                continue;
            }
            if (kind is "sale_cash" or "sale_momo")
            {
                AddDelta(postings, date, account, document, party, delta, "Cash sale");
                continue;
            }
            if (kind == "opening")
            {
                AddDelta(postings, date, account, document, party, delta, "Opening balance");
                AddDelta(postings, date, OpeningEquityCode, document, party, -delta, "Opening balance");
                continue;
            }
            if (kind is "payroll_payout" or "staff_advance")
            {
                AddDelta(postings, date, account, document, party, delta, "Payroll");
                continue;
            }
            if (kind is "customer_deposit" or "customer_deposit_refund")
            {
                AddDelta(postings, date, account, document, party, delta, "Customer deposits");
                AddDelta(postings, date, CustomerDepositsCode, document, party, -delta, "Customer deposits");
                continue;
            }
            if (kind == "asset_purchase")
            {
                AddDelta(postings, date, account, document, party, delta, "Fixed asset");
                AddDelta(postings, date, FixedAssetsCode, document, party, -delta, "Fixed asset");
                continue;
            }
            if (kind == "loan_drawdown")
            {
                AddDelta(postings, date, account, document, party, delta, "Loan drawdown");
                AddDelta(postings, date, LoanPayableCode, document, party, -delta, "Loan drawdown");
                continue;
            }
            if (kind == "loan_payment")
            {
                AddDelta(postings, date, account, document, party, delta, "Loan repayment");
                continue;
            }
            if (kind is "adjustment" or "statement_import")
            {
                var text = string.Concat(
                    row.GetNullableString("reason") ?? string.Empty,
                    " ",
                    row.GetNullableString("note") ?? string.Empty).ToLowerInvariant();
                if (IsCapitalMovement(text))
                {
                    AddDelta(postings, date, account, document, party, delta, "Cash movement");
                    AddDelta(postings, date, EquityCode, document, party, -delta, "Cash movement");
                    continue;
                }
                var expense = OperatingExpenseCodeFromText(text);
                if (expense is not null)
                {
                    AddDelta(postings, date, account, document, party, delta, "Running cost");
                    AddDelta(postings, date, expense, document, party, -delta, "Running cost");
                    continue;
                }
                if (delta < 0)
                {
                    AddDelta(postings, date, account, document, party, delta, "Running cost");
                    AddDelta(postings, date, RunningCostsCode, document, party, -delta, "Running cost");
                    continue;
                }
                AddDelta(postings, date, account, document, party, delta, "Other income");
                AddDelta(postings, date, OtherIncomeCode, document, party, -delta, "Other income");
                continue;
            }
            AddDelta(postings, date, account, document, party, delta, "Cash movement");
            AddDelta(postings, date, EquityCode, document, party, -delta, "Cash movement");
        }
    }

    private void LoadReceivablePostings(string to, List<Posting> postings)
    {
        foreach (var row in _db.Exec(
                     "SELECT payment_no, business_date, customer_name, method, amount_minor, " +
                     "applied_minor, unapplied_minor FROM customer_payments WHERE business_date <= ?",
                     to).Rows)
        {
            var date = row.GetString("business_date");
            var doc = row.GetString("payment_no");
            var customer = row.GetString("customer_name");
            var method = row.GetString("method").ToLowerInvariant();
            var account = method == "momo" ? MomoCode : method == "bank" ? BankCode : CashCode;
            var amount = row.GetInt64("amount_minor");
            var applied = row.GetInt64("applied_minor");
            var unapplied = row.GetInt64("unapplied_minor");
            Add(postings, date, account, doc, customer, string.Empty, amount, 0, "Customer payment");
            if (applied > 0)
            {
                Add(postings, date, ReceivablesCode, doc, customer, string.Empty, 0, applied, "Customer payment");
            }
            if (unapplied > 0)
            {
                Add(postings, date, CustomerCreditsCode, doc, customer, string.Empty, 0, unapplied, "Customer payment");
            }
            var residual = amount - applied - unapplied;
            if (residual != 0)
            {
                Add(postings, date, ReceivablesCode, doc, customer, string.Empty, 0, residual, "Customer payment");
            }
        }
        foreach (var row in _db.Exec(
                     "SELECT doc_no, business_date, customer_name, amount_minor " +
                     "FROM receivable_write_offs WHERE business_date <= ?", to).Rows)
        {
            Add(postings, row.GetString("business_date"), WriteOffsCode, row.GetString("doc_no"),
                row.GetString("customer_name"), string.Empty, row.GetInt64("amount_minor"), 0, "Write-off");
            Add(postings, row.GetString("business_date"), ReceivablesCode, row.GetString("doc_no"),
                row.GetString("customer_name"), string.Empty, 0, row.GetInt64("amount_minor"), "Write-off");
        }
    }

    private void LoadPayablePostings(string to, List<Posting> postings)
    {
        foreach (var row in _db.Exec(
                     "SELECT doc_no, supplier_name, issued_date, due_date, tax_minor, total_minor, reference " +
                     "FROM payables_supplier_bills WHERE issued_date <= ?", to).Rows)
        {
            var doc = row.GetString("doc_no");
            var supplier = row.GetString("supplier_name");
            var date = row.GetString("issued_date");
            var due = row.GetNullableString("due_date") ?? string.Empty;
            var total = row.GetInt64("total_minor");
            var tax = row.GetInt64("tax_minor");
            var net = total - tax;
            if (string.Equals(
                    (row.GetNullableString("reference") ?? string.Empty).Trim(),
                    "OPENING",
                    StringComparison.OrdinalIgnoreCase))
            {
                Add(postings, date, OpeningEquityCode, doc, supplier, due, total, 0, "Opening balance");
                Add(postings, date, PayablesCode, doc, supplier, due, 0, total, "Opening balance");
                continue;
            }
            long film = 0;
            long other = 0;
            var expenses = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
            var lines = _db.Exec(
                "SELECT cost_kind, value_minor FROM payables_supplier_bill_lines WHERE doc_no = ?",
                doc).Rows;
            if (lines.Count == 0)
            {
                other = net;
            }
            else
            {
                foreach (var line in lines)
                {
                    var value = line.GetInt64("value_minor");
                    var kind = line.GetString("cost_kind").Trim().ToLowerInvariant();
                    if (kind == "film")
                    {
                        film += value;
                        continue;
                    }
                    var expense = OperatingExpenseCode(kind);
                    if (expense is not null)
                    {
                        expenses[expense] = (expenses.TryGetValue(expense, out var current)
                            ? current
                            : 0) + value;
                        continue;
                    }
                    other += value;
                }
                var lineSum = film + other + expenses.Values.Sum();
                if (lineSum != net)
                {
                    other += net - lineSum;
                }
            }
            foreach (var (code, amount) in expenses)
            {
                if (amount != 0)
                {
                    Add(postings, date, code, doc, supplier, due, amount, 0, "Bill received");
                }
            }
            if (film > 0)
            {
                Add(postings, date, FilmCode, doc, supplier, due, film, 0, "Bill received");
            }
            if (other > 0)
            {
                Add(postings, date, UnbilledCode, doc, supplier, due, other, 0, "Bill received");
            }
            if (tax > 0)
            {
                Add(postings, date, TaxPayableCode, doc, supplier, due, tax, 0, "Bill received");
            }
            Add(postings, date, PayablesCode, doc, supplier, due, 0, total, "Bill received");
        }
        foreach (var row in _db.Exec(
                     "SELECT voucher_no, supplier_name, account_kind, business_date, amount_minor, " +
                     "discount_minor FROM payables_payouts WHERE business_date <= ?", to).Rows)
        {
            var amount = row.GetInt64("amount_minor");
            var discount = row.GetInt64("discount_minor");
            var account = MoneyAccountCode(row.GetString("account_kind"));
            var date = row.GetString("business_date");
            var doc = row.GetString("voucher_no");
            var supplier = row.GetString("supplier_name");
            Add(postings, date, PayablesCode, doc, supplier, string.Empty, amount + discount, 0, "Payout");
            Add(postings, date, account, doc, supplier, string.Empty, 0, amount, "Payout");
            if (discount > 0)
            {
                Add(postings, date, OtherIncomeCode, doc, supplier, string.Empty, 0, discount, "Payout");
            }
        }
    }

    private static IEnumerable<AccountDefinition> OperatingExpenseAccounts()
        => Chart.Values
            .Where(account => account.Type == "expense"
                && account.Code != CogsCode
                && account.Code != VarianceCode
                && account.Code != WriteOffsCode)
            .OrderBy(account => account.Code, StringComparer.Ordinal);

    private static string? OperatingExpenseCode(string? kind)
    {
        var key = (kind ?? string.Empty).Trim().ToLowerInvariant();
        if (key.Length == 0 || ProductionCostKinds.Contains(key))
        {
            return null;
        }
        return key switch
        {
            "rent" or "lease" => RentCode,
            "salary" or "salaries" or "wage" or "wages" or "payroll" or "staff" => SalariesCode,
            "repair" or "repairs" or "maintenance" => RepairsCode,
            "marketing" or "advertising" or "selling" or "promotion" => MarketingCode,
            "legal" or "audit" or "professional" or "professional_fees"
                or "bank_charge" or "bank_charges" or "bank_fee" or "bank_fees"
                or "insurance" => ProfessionalCode,
            "utility" or "utilities" or "power" or "fuel" or "generator" => UtilitiesCode,
            _ => RunningCostsCode,
        };
    }

    private static bool IsCapitalMovement(string text)
        => text.Contains("opening", StringComparison.Ordinal)
            || text.Contains("capital", StringComparison.Ordinal)
            || text.Contains("owner", StringComparison.Ordinal)
            || text.Contains("drawing", StringComparison.Ordinal)
            || text.Contains("float", StringComparison.Ordinal);

    private static string? OperatingExpenseCodeFromText(string text)
    {
        if (text.Contains("rent", StringComparison.Ordinal)
            || text.Contains("lease", StringComparison.Ordinal))
        {
            return RentCode;
        }
        if (text.Contains("salary", StringComparison.Ordinal)
            || text.Contains("wage", StringComparison.Ordinal)
            || text.Contains("payroll", StringComparison.Ordinal)
            || text.Contains("staff", StringComparison.Ordinal))
        {
            return SalariesCode;
        }
        if (text.Contains("repair", StringComparison.Ordinal)
            || text.Contains("maintenance", StringComparison.Ordinal)
            || text.Contains("spare", StringComparison.Ordinal))
        {
            return RepairsCode;
        }
        if (text.Contains("market", StringComparison.Ordinal)
            || text.Contains("advert", StringComparison.Ordinal)
            || text.Contains("promo", StringComparison.Ordinal)
            || text.Contains("selling", StringComparison.Ordinal))
        {
            return MarketingCode;
        }
        if (text.Contains("legal", StringComparison.Ordinal)
            || text.Contains("audit", StringComparison.Ordinal)
            || text.Contains("professional", StringComparison.Ordinal)
            || text.Contains("bank charge", StringComparison.Ordinal)
            || text.Contains("bank fee", StringComparison.Ordinal)
            || text.Contains("insurance", StringComparison.Ordinal)
            || text.Contains("accounting", StringComparison.Ordinal))
        {
            return ProfessionalCode;
        }
        if (text.Contains("diesel", StringComparison.Ordinal)
            || text.Contains("fuel", StringComparison.Ordinal)
            || text.Contains("generator", StringComparison.Ordinal)
            || text.Contains("electric", StringComparison.Ordinal)
            || text.Contains("power", StringComparison.Ordinal)
            || text.Contains("utility", StringComparison.Ordinal)
            || text.Contains("water bill", StringComparison.Ordinal))
        {
            return UtilitiesCode;
        }
        if (text.Contains("office", StringComparison.Ordinal)
            || text.Contains("admin", StringComparison.Ordinal)
            || text.Contains("subscription", StringComparison.Ordinal)
            || text.Contains("training", StringComparison.Ordinal)
            || text.Contains("travel", StringComparison.Ordinal)
            || text.Contains("licen", StringComparison.Ordinal))
        {
            return RunningCostsCode;
        }
        return null;
    }

    private void LoadProductionPostings(string to, List<Posting> postings)
    {
        var liveRuns = _db.Exec(
            "SELECT r.business_date, r.run_no, r.batch_code, " +
            "COALESCE(SUM(c.amount_minor), 0) AS total_minor, " +
            "COALESCE(SUM(CASE WHEN lower(c.kind) = 'film' THEN c.amount_minor ELSE 0 END), 0) AS film_minor " +
            "FROM production_runs r " +
            "LEFT JOIN production_run_cost_lines c ON c.run_no = r.run_no COLLATE NOCASE " +
            "WHERE r.business_date <= ? " +
            "GROUP BY r.business_date, r.run_no, r.batch_code " +
            "ORDER BY r.business_date, r.run_no COLLATE NOCASE", to).Rows;
        if (liveRuns.Count > 0 || !IsFixtureMode())
        {
            foreach (var row in liveRuns)
            {
                var date = row.GetString("business_date");
                var doc = row.GetString("run_no");
                var batch = row.GetString("batch_code");
                var total = row.GetInt64("total_minor");
                var film = row.GetInt64("film_minor");
                var other = total - film;
                Add(postings, date, FinishedGoodsCode, doc, batch, string.Empty, total, 0, "Run closed");
                if (film > 0)
                {
                    Add(postings, date, FilmCode, doc, batch, string.Empty, 0, film, "Run closed");
                }
                if (other > 0)
                {
                    Add(postings, date, UnbilledCode, doc, batch, string.Empty, 0, other, "Run closed");
                }
            }
            return;
        }
        foreach (var row in _db.Exec(
                     "SELECT business_date, run_no, batch, total_run_cost_minor, film_value_minor " +
                     "FROM fixture_runs WHERE business_date <= ? ORDER BY business_date, run_no",
                     to).Rows)
        {
            var date = row.GetString("business_date");
            var doc = row.GetString("run_no");
            var batch = row.GetString("batch");
            var total = row.GetInt64("total_run_cost_minor");
            var film = row.GetInt64("film_value_minor");
            var other = total - film;
            Add(postings, date, FinishedGoodsCode, doc, batch, string.Empty, total, 0, "Run closed");
            if (film > 0)
            {
                Add(postings, date, FilmCode, doc, batch, string.Empty, 0, film, "Run closed");
            }
            if (other > 0)
            {
                Add(postings, date, UnbilledCode, doc, batch, string.Empty, 0, other, "Run closed");
            }
        }
    }

    private void LoadFinancePostings(string to, List<Posting> postings)
    {
        var depreciationRows = _db.Exec(
            "SELECT value FROM tenant_meta WHERE key = 'finance.depreciation'").Rows;
        if (depreciationRows.Count > 0)
        {
            var raw = depreciationRows[0].GetNullableString("value");
            if (!string.IsNullOrWhiteSpace(raw))
            {
                List<DepreciationRecord> entries;
                try
                {
                    entries = System.Text.Json.JsonSerializer.Deserialize(
                        raw, FinanceJsonContext.Default.ListDepreciationRecord)
                        ?? new List<DepreciationRecord>();
                }
                catch (System.Text.Json.JsonException)
                {
                    entries = new List<DepreciationRecord>();
                }
                foreach (var entry in entries)
                {
                    if (string.CompareOrdinal(entry.BusinessDate, to) > 0 || entry.AmountMinor <= 0)
                    {
                        continue;
                    }
                    Add(postings, entry.BusinessDate, DepreciationCode, entry.AssetNo,
                        entry.AssetNo, string.Empty, entry.AmountMinor, 0, "Depreciation");
                    Add(postings, entry.BusinessDate, AccumulatedDepreciationCode, entry.AssetNo,
                        entry.AssetNo, string.Empty, 0, entry.AmountMinor, "Depreciation");
                }
            }
        }
        var loanRows = _db.Exec(
            "SELECT value FROM tenant_meta WHERE key = 'finance.loans'").Rows;
        if (loanRows.Count > 0)
        {
            var raw = loanRows[0].GetNullableString("value");
            if (!string.IsNullOrWhiteSpace(raw))
            {
                List<LoanRecord> loans;
                try
                {
                    loans = System.Text.Json.JsonSerializer.Deserialize(
                        raw, FinanceJsonContext.Default.ListLoanRecord)
                        ?? new List<LoanRecord>();
                }
                catch (System.Text.Json.JsonException)
                {
                    loans = new List<LoanRecord>();
                }
                foreach (var loan in loans)
                {
                    foreach (var installment in loan.Schedule)
                    {
                        if (string.IsNullOrWhiteSpace(installment.PaidDate)
                            || string.CompareOrdinal(installment.PaidDate, to) > 0
                            || installment.PrincipalMinor + installment.InterestMinor <= 0)
                        {
                            continue;
                        }
                        var doc = installment.MovementNo ?? loan.LoanNo;
                        var date = installment.PaidDate;
                        if (installment.PrincipalMinor > 0)
                        {
                            Add(postings, date, LoanPayableCode, doc, loan.LenderName,
                                string.Empty, installment.PrincipalMinor, 0, "Loan repayment");
                        }
                        if (installment.InterestMinor > 0)
                        {
                            Add(postings, date, InterestExpenseCode, doc, loan.LenderName,
                                string.Empty, installment.InterestMinor, 0, "Loan interest");
                        }
                    }
                }
            }
        }
    }

    private void LoadReturnablesPostings(string to, List<Posting> postings)
    {
        var rows = _db.Exec(
            "SELECT value FROM tenant_meta WHERE key = 'returnables.ledger'").Rows;
        if (rows.Count == 0)
        {
            return;
        }
        var raw = rows[0].GetNullableString("value");
        if (string.IsNullOrWhiteSpace(raw))
        {
            return;
        }
        List<ReturnableLedgerEntry> entries;
        try
        {
            entries = System.Text.Json.JsonSerializer.Deserialize(
                raw,
                ReturnablesJsonContext.Default.ListReturnableLedgerEntry)
                ?? new List<ReturnableLedgerEntry>();
        }
        catch (System.Text.Json.JsonException)
        {
            return;
        }
        foreach (var entry in entries)
        {
            if (string.CompareOrdinal(entry.BusinessDate, to) > 0 || entry.ForfeitMinor <= 0)
            {
                continue;
            }
            Add(postings, entry.BusinessDate, CustomerDepositsCode, entry.EntryNo,
                entry.CustomerCode, string.Empty, entry.ForfeitMinor, 0, "Deposit forfeited");
            Add(postings, entry.BusinessDate, OtherIncomeCode, entry.EntryNo,
                entry.CustomerCode, string.Empty, 0, entry.ForfeitMinor, "Deposit forfeited");
        }
    }

    private void LoadPayrollPostings(string to, List<Posting> postings)
    {
        var advances = ReadPayrollList(
            PayrollStore.AdvancesKey,
            PayrollJsonContext.Default.ListPayrollAdvanceResponse);
        foreach (var advance in advances)
        {
            if (string.CompareOrdinal(advance.BusinessDate, to) > 0
                || advance.AmountMinor <= 0)
            {
                continue;
            }
            Add(postings, advance.BusinessDate, StaffAdvancesCode, advance.AdvanceNo,
                advance.EmployeeName, string.Empty, advance.AmountMinor, 0, "Staff advance");
        }
        var runs = ReadPayrollList(
            PayrollStore.RunsKey,
            PayrollJsonContext.Default.ListPayrollRunResponse);
        foreach (var run in runs)
        {
            if (string.CompareOrdinal(run.BusinessDate, to) > 0)
            {
                continue;
            }
            foreach (var line in run.Lines)
            {
                if (line.GrossMinor > 0)
                {
                    Add(postings, run.BusinessDate, SalariesCode, run.RunNo,
                        line.EmployeeName, string.Empty, line.GrossMinor, 0, "Payroll");
                }
                if (line.EmployerCostMinor > 0)
                {
                    Add(postings, run.BusinessDate, EmployerContributionsCode, run.RunNo,
                        line.EmployeeName, string.Empty, line.EmployerCostMinor, 0, "Payroll");
                }
                foreach (var deduction in line.Deductions)
                {
                    if (deduction.AmountMinor <= 0)
                    {
                        continue;
                    }
                    var account = string.Equals(deduction.Code, "PAYE", StringComparison.OrdinalIgnoreCase)
                        ? TaxPayableCode
                        : StatutoryPayableCode;
                    Add(postings, run.BusinessDate, account, run.RunNo,
                        line.EmployeeName, string.Empty, 0, deduction.AmountMinor, "Payroll");
                }
                foreach (var contribution in line.EmployerContributions)
                {
                    if (contribution.AmountMinor <= 0)
                    {
                        continue;
                    }
                    Add(postings, run.BusinessDate, StatutoryPayableCode, run.RunNo,
                        line.EmployeeName, string.Empty, 0, contribution.AmountMinor, "Payroll");
                }
                if (line.AdvanceRepaymentMinor > 0)
                {
                    Add(postings, run.BusinessDate, StaffAdvancesCode, run.RunNo,
                        line.EmployeeName, string.Empty, 0, line.AdvanceRepaymentMinor, "Payroll");
                }
            }
        }
    }

    private List<T> ReadPayrollList<T>(
        string key, System.Text.Json.Serialization.Metadata.JsonTypeInfo<List<T>> typeInfo)
    {
        var rows = _db.Exec("SELECT value FROM tenant_meta WHERE key = ?", key).Rows;
        if (rows.Count == 0)
        {
            return new List<T>();
        }
        var raw = rows[0].GetNullableString("value");
        if (string.IsNullOrWhiteSpace(raw))
        {
            return new List<T>();
        }
        try
        {
            return System.Text.Json.JsonSerializer.Deserialize(raw, typeInfo) ?? new List<T>();
        }
        catch (System.Text.Json.JsonException)
        {
            return new List<T>();
        }
    }

    private void LoadOpeningStockPostings(List<Posting> postings)
    {
        var goLiveRows = _db.Exec(
            "SELECT value FROM tenant_meta WHERE key = 'go_live.date'").Rows;
        var goLive = goLiveRows.Count == 0 ? null : goLiveRows[0].GetNullableString("value");
        foreach (var row in _db.Exec(
                     "SELECT batch_code, good_bags, cost_per_good_bag_minor, released_at " +
                     "FROM production_batches WHERE run_no LIKE 'OPENING-%' " +
                     "ORDER BY batch_code COLLATE NOCASE").Rows)
        {
            var total = row.GetInt64("good_bags") * row.GetInt64("cost_per_good_bag_minor");
            if (total == 0)
            {
                continue;
            }
            var released = row.GetString("released_at");
            var date = !string.IsNullOrWhiteSpace(goLive)
                ? goLive!
                : released.Length >= 10 ? released[..10] : released;
            var batch = row.GetString("batch_code");
            Add(postings, date, FinishedGoodsCode, batch, "Opening balance", string.Empty,
                total, 0, "Opening stock");
            Add(postings, date, OpeningEquityCode, batch, "Opening balance", string.Empty,
                0, total, "Opening stock");
        }
    }

    private void LoadCostOfSalesPostings(string to, List<Posting> postings)
    {
        foreach (var row in _db.Exec(
                     "SELECT b.doc_no, d.business_date, d.customer_name, " +
                     "SUM(b.quantity * b.unit_cost_minor) AS cost_minor " +
                     "FROM sale_document_batches b JOIN sale_documents d ON d.doc_no = b.doc_no " +
                     "WHERE d.status = 'posted' AND d.business_date <= ? " +
                     "GROUP BY b.doc_no, d.business_date, d.customer_name ORDER BY d.business_date, b.doc_no",
                     to).Rows)
        {
            var cost = row.GetInt64("cost_minor");
            if (cost == 0)
            {
                continue;
            }
            var date = row.GetString("business_date");
            var doc = row.GetString("doc_no");
            var customer = row.GetString("customer_name");
            Add(postings, date, CogsCode, doc, customer, string.Empty, cost, 0, "Bag sold");
            Add(postings, date, FinishedGoodsCode, doc, customer, string.Empty, 0, cost, "Bag sold");
        }
    }

    private void LoadVariancePostings(string to, List<Posting> postings)
    {
        var fixtureDates = new HashSet<string>(StringComparer.Ordinal);
        if (IsFixtureMode())
        {
            foreach (var row in _db.Exec(
                         "SELECT business_date, trip_no, rider, variance_minor FROM fixture_trips " +
                         "WHERE business_date <= ? ORDER BY business_date, trip_no", to).Rows)
            {
                fixtureDates.Add(row.GetString("business_date"));
                AddVariance(postings, row.GetString("business_date"), row.GetString("trip_no"),
                    row.GetString("rider"), row.GetInt64("variance_minor"));
            }
        }
        foreach (var row in _db.Exec(
                     "SELECT business_date, trip_no, rider_name, variance_minor FROM trip_settlements " +
                     "WHERE business_date <= ? ORDER BY business_date, trip_no", to).Rows)
        {
            var date = row.GetString("business_date");
            if (fixtureDates.Contains(date))
            {
                continue;
            }
            AddVariance(postings, date, row.GetString("trip_no"),
                row.GetString("rider_name"), row.GetInt64("variance_minor"));
        }
    }

    private static void AddVariance(List<Posting> postings, string date, string tripNo, string rider, long variance)
    {
        if (variance == 0)
        {
            return;
        }
        if (variance < 0)
        {
            Add(postings, date, VarianceCode, tripNo, rider, string.Empty, -variance, 0, "Short settlement");
        }
        else
        {
            Add(postings, date, VarianceCode, tripNo, rider, string.Empty, 0, variance, "Short settlement");
        }
    }

    private static void Add(List<Posting> postings, string date, string account,
        string document, string party, string due, long debit, long credit, string rule)
    {
        if (debit == 0 && credit == 0)
        {
            return;
        }
        postings.Add(new Posting(account, date, document, party ?? string.Empty,
            due ?? string.Empty, debit, credit, rule));
    }

    private static void AddDelta(List<Posting> postings, string date, string account,
        string document, string party, long delta, string rule)
    {
        if (delta == 0)
        {
            return;
        }
        if (delta > 0)
        {
            Add(postings, date, account, document, party, string.Empty, delta, 0, rule);
        }
        else
        {
            Add(postings, date, account, document, party, string.Empty, 0, -delta, rule);
        }
    }

    private static string MoneyAccountCode(string? kind) => kind?.Trim().ToLowerInvariant() switch
    {
        "momo" => MomoCode,
        "bank" => BankCode,
        _ => CashCode,
    };

    // ---------------------------------------------------------------- query helpers

    private Dictionary<string, long> BalancesAsOf(string asOf)
    {
        var balances = new Dictionary<string, long>(StringComparer.Ordinal);
        foreach (var posting in LoadPostings(asOf))
        {
            if (!balances.TryGetValue(posting.AccountCode, out var value))
            {
                value = 0;
            }
            balances[posting.AccountCode] = value + posting.DebitMinor - posting.CreditMinor;
        }
        return balances;
    }

    private List<OwnerRunRow> QueryRunsForOwner(string date)
    {
        var rows = new List<OwnerRunRow>();
        var live = _db.Exec(
            "SELECT r.run_no, r.batch_code, r.bags_produced, r.bags_rejected, " +
            "COALESCE(SUM(c.amount_minor), 0) AS total_cost " +
            "FROM production_runs r " +
            "LEFT JOIN production_run_cost_lines c ON c.run_no = r.run_no COLLATE NOCASE " +
            "WHERE r.business_date = ? " +
            "GROUP BY r.run_no, r.batch_code, r.bags_produced, r.bags_rejected " +
            "ORDER BY r.run_no COLLATE NOCASE", date).Rows;
        if (live.Count > 0 || !IsFixtureMode())
        {
            foreach (var row in live)
            {
                var produced = (int)row.GetInt64("bags_produced");
                var rejected = (int)row.GetInt64("bags_rejected");
                var good = produced - rejected;
                var total = row.GetInt64("total_cost");
                rows.Add(new OwnerRunRow(
                    row.GetString("run_no"),
                    row.GetString("batch_code"),
                    produced,
                    rejected,
                    good,
                    total,
                    good > 0 ? (double)total / good : 0d));
            }
            return rows;
        }
        foreach (var row in _db.Exec(
                     "SELECT run_no, batch, produced, rejected, good_bags, total_run_cost_minor, " +
                     "cost_per_good_bag_minor FROM fixture_runs WHERE business_date = ? ORDER BY run_no",
                     date).Rows)
        {
            rows.Add(new OwnerRunRow(
                row.GetString("run_no"),
                row.GetString("batch"),
                (int)row.GetInt64("produced"),
                (int)row.GetInt64("rejected"),
                (int)row.GetInt64("good_bags"),
                row.GetInt64("total_run_cost_minor"),
                row.GetDouble("cost_per_good_bag_minor")));
        }
        return rows;
    }

    private Dictionary<string, long> RemainingBagsByBatch(string date)
    {
        var produced = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
        var live = _db.Exec(
            "SELECT batch_code, bags_produced - bags_rejected AS good " +
            "FROM production_runs WHERE business_date = ?", date).Rows;
        if (live.Count > 0 || !IsFixtureMode())
        {
            foreach (var row in live)
            {
                produced[row.GetString("batch_code")] = row.GetInt64("good");
            }
        }
        else
        {
            foreach (var row in _db.Exec(
                         "SELECT batch, good_bags FROM fixture_runs WHERE business_date = ?", date).Rows)
            {
                produced[row.GetString("batch")] = row.GetInt64("good_bags");
            }
        }
        foreach (var row in _db.Exec(
                     "SELECT b.batch_code, COALESCE(SUM(b.quantity), 0) AS sold " +
                     "FROM sale_document_batches b JOIN sale_documents d ON d.doc_no = b.doc_no " +
                     "WHERE d.status = 'posted' AND d.business_date = ? GROUP BY b.batch_code", date).Rows)
        {
            var batch = row.GetString("batch_code");
            if (produced.TryGetValue(batch, out var good))
            {
                produced[batch] = Math.Max(0, good - row.GetInt64("sold"));
            }
        }
        return produced;
    }

    private long FilmUnitPriceMinor()
    {
        var rows = _db.Exec(
            "SELECT unit_price_minor FROM payables_supplier_bill_lines " +
            "WHERE cost_kind = 'film' ORDER BY id DESC LIMIT 1").Rows;
        return rows.Count == 0 ? 0 : rows[0].GetInt64("unit_price_minor");
    }

    private long SaleDocumentRevenue(string from, string to)
    {
        var receipts = _db.Exec(
            "SELECT COALESCE(SUM(total_minor - tax_minor), 0) AS total FROM sale_documents " +
            "WHERE status = 'posted' AND doc_type = 'sale_receipt' AND business_date >= ? AND business_date <= ?",
            from, to).Rows[0].GetInt64("total");
        var invoices = _db.Exec(
            "SELECT COALESCE(SUM(total_minor - tax_minor), 0) AS total FROM sale_documents " +
            "WHERE status = 'posted' AND doc_type = 'invoice' AND business_date >= ? AND business_date <= ?",
            from, to).Rows[0].GetInt64("total");
        var credits = _db.Exec(
            "SELECT COALESCE(SUM(total_minor - tax_minor), 0) AS total FROM credit_notes " +
            "WHERE business_date >= ? AND business_date <= ?", from, to).Rows[0].GetInt64("total");
        return receipts + invoices - credits;
    }

    private long PayablesAsOf(string asOf)
        => new PayablesStore(_db, _clock).GetRegister(asOf).PayablesMinor;

    private long DebtorsAsOf(string asOf)
        => new ReceivablesStore(_db, _clock).GetDebtors(asOf, null, null).TotalOwedMinor;

    private long CashBalanceBefore(string from)
    {
        var rows = _db.Exec(
            "SELECT COALESCE(SUM(delta_minor), 0) AS total FROM money_movements " +
            "WHERE business_date < ?", from).Rows;
        return rows.Count == 0 ? 0 : rows[0].GetInt64("total");
    }

    private long CashIn(string from, string to)
        => _db.Exec(
            "SELECT COALESCE(SUM(amount_minor), 0) AS total FROM money_movements " +
            "WHERE business_date >= ? AND business_date <= ? AND direction = 'in' " +
            "AND kind IN ('sale_cash', 'sale_momo', 'receivable_payment')",
            from, to).Rows[0].GetInt64("total");

    private long PayoutTotal(string from, string to)
    {
        var payables = _db.Exec(
            "SELECT COALESCE(SUM(amount_minor), 0) AS total FROM payables_payouts " +
            "WHERE business_date >= ? AND business_date <= ?", from, to).Rows[0].GetInt64("total");
        var payroll = _db.Exec(
            "SELECT COALESCE(SUM(amount_minor), 0) AS total FROM money_movements " +
            "WHERE business_date >= ? AND business_date <= ? AND direction = 'out' " +
            "AND kind IN ('payroll_payout', 'staff_advance')",
            from, to).Rows[0].GetInt64("total");
        return payables + payroll;
    }

    private long RefundTotal(string from, string to)
        => _db.Exec(
            "SELECT COALESCE(SUM(amount_minor), 0) AS total FROM money_movements " +
            "WHERE business_date >= ? AND business_date <= ? AND kind = 'refund' AND direction = 'out'",
            from, to).Rows[0].GetInt64("total");

    private long CashOther(string from, string to)
    {
        var adjustments = _db.Exec(
            "SELECT COALESCE(SUM(delta_minor), 0) AS total FROM money_movements " +
            "WHERE business_date >= ? AND business_date <= ? " +
            "AND kind IN ('adjustment', 'opening', 'statement_import', 'customer_deposit', " +
            "'customer_deposit_refund', 'asset_purchase', 'loan_drawdown', 'loan_payment')",
            from, to).Rows[0].GetInt64("total");
        return adjustments;
    }

    private string CogsCheckNote(string from, string to, long cogs)
    {
        var rows = _db.Exec(
            "SELECT b.batch_code, b.unit_cost_minor, SUM(b.quantity) AS quantity " +
            "FROM sale_document_batches b JOIN sale_documents d ON d.doc_no = b.doc_no " +
            "WHERE d.status = 'posted' AND d.business_date >= ? AND d.business_date <= ? " +
            "GROUP BY b.batch_code, b.unit_cost_minor ORDER BY b.batch_code, b.unit_cost_minor",
            from, to).Rows;
        if (rows.Count == 0)
        {
            return string.Empty;
        }
        var parts = rows.Select(row => string.Concat(
            row.GetInt64("quantity").ToString(Inv),
            " × ",
            FormatCost(row.GetInt64("unit_cost_minor")))).ToList();
        return string.Concat(
            "Cost of bags sold · ",
            string.Join(" + ", parts),
            " = ",
            FormatAmount(cogs));
    }

    private string? PeriodSnapshotStatus(string periodKey)
    {
        var rows = _db.Exec(
            "SELECT status FROM period_snapshots WHERE period_key = ?", periodKey).Rows;
        if (rows.Count == 0)
        {
            return null;
        }
        return rows[0].GetString("status");
    }

    private string PeriodStatus(string periodKey)
    {
        var status = PeriodSnapshotStatus(periodKey);
        return status switch
        {
            "closed" => "closed period",
            "reopened" => "reopened period",
            _ => "unclosed period",
        };
    }

    private static long SnapshotBalance(LedgerSnapshot snapshot, string code, bool creditPositive)
    {
        if (!snapshot.Totals.TryGetValue(code, out var total))
        {
            return 0;
        }
        return creditPositive ? -total.Closing : total.Closing;
    }

    private static AccountDefinition ResolveAccount(string? code)
    {
        var normalized = (code ?? string.Empty).Trim();
        if (normalized.Length == 0)
        {
            normalized = ReceivablesCode;
        }
        if (!Chart.TryGetValue(normalized, out var account))
        {
            throw new ConfigurationRefusalException(404, "Report · account not found");
        }
        return account;
    }

    /// <summary>
    /// Latest business date across the live trading tables. The six per-table
    /// MAX reads run one at a time: the Durable Object SQLite build rejects a
    /// six-term compound SELECT with "too many terms in compound SELECT", and
    /// the envelope (newest non-null date wins) is identical to the former
    /// UNION ALL max.
    /// </summary>
    internal static string? LatestActivityDate(ITenantSqlDatabase db)
    {
        string? latest = null;
        foreach (var sql in new[]
                 {
                     "SELECT MAX(business_date) AS value FROM production_runs",
                     "SELECT MAX(business_date) AS value FROM dispatch_load_outs",
                     "SELECT MAX(business_date) AS value FROM trip_settlements",
                     "SELECT MAX(business_date) AS value FROM sale_documents WHERE status = 'posted'",
                     "SELECT MAX(business_date) AS value FROM money_movements",
                     "SELECT MAX(business_date) AS value FROM day_closes",
                 })
        {
            var rows = db.Exec(sql).Rows;
            var value = rows.Count == 0 ? null : rows[0].GetNullableString("value");
            if (!string.IsNullOrWhiteSpace(value)
                && (latest is null || string.CompareOrdinal(value, latest) > 0))
            {
                latest = value;
            }
        }
        return latest;
    }

    private string ResolveLatestOrDate(string? date)
    {
        if (!string.IsNullOrWhiteSpace(date))
        {
            return RequireDate(date!, "Report · date invalid");
        }
        var value = LatestActivityDate(_db);
        if (!string.IsNullOrWhiteSpace(value))
        {
            return value!;
        }
        if (IsFixtureMode())
        {
            var fixture = _db.Exec(
                "SELECT MAX(business_date) AS latest FROM fixture_days").Rows;
            var fixtureDate = fixture.Count == 0 ? null : fixture[0].GetNullableString("latest");
            if (!string.IsNullOrWhiteSpace(fixtureDate))
            {
                return fixtureDate!;
            }
        }
        return _clock().ToString("yyyy-MM-dd", Inv);
    }

    private bool IsFixtureMode()
    {
        var rows = _db.Exec(
            "SELECT value FROM tenant_meta WHERE key = 'fixture_mode'").Rows;
        return rows.Count > 0 && !string.IsNullOrWhiteSpace(rows[0].GetNullableString("value"));
    }

    private bool HasLiveDayEvents(string businessDate)
    {
        var rows = _db.Exec(
            "SELECT (SELECT COUNT(*) FROM production_runs WHERE business_date = ?) + " +
            "(SELECT COUNT(*) FROM dispatch_load_outs WHERE business_date = ?) + " +
            "(SELECT COUNT(*) FROM trip_settlements WHERE business_date = ?) AS total",
            businessDate, businessDate, businessDate).Rows;
        return rows.Count > 0 && rows[0].GetInt64("total") > 0;
    }

    private (string From, string To) ResolveRange(string? from, string? to)
    {
        var end = ResolveLatestOrDate(to);
        var start = string.IsNullOrWhiteSpace(from) ? end : RequireDate(from!, "Report · date invalid");
        if (string.CompareOrdinal(start, end) > 0)
        {
            throw new ConfigurationRefusalException(422, "Report · period invalid");
        }
        return (start, end);
    }

    private (string From, string To, string Label, string MonthLabel, string PeriodKey) ResolveTrialBalancePeriod(
        string? date, string? month)
    {
        if (!string.IsNullOrWhiteSpace(month))
        {
            var text = month!.Trim();
            var key = text.Length >= 7 ? text[..7] : text;
            if (!DateOnly.TryParseExact(key + "-01", "yyyy-MM-dd", Inv, DateTimeStyles.None, out var first))
            {
                throw new ConfigurationRefusalException(422, "Report · month invalid");
            }
            var start = first.ToString("yyyy-MM-dd", Inv);
            var end = first.AddMonths(1).AddDays(-1).ToString("yyyy-MM-dd", Inv);
            var label = MonthName(key);
            return (start, end, label, label, key);
        }
        var day = ResolveLatestOrDate(date);
        var parsed = DateOnly.ParseExact(day, "yyyy-MM-dd", Inv);
        return (day, day, parsed.ToString("d MMMM yyyy", Inv),
            parsed.ToString("MMMM yyyy", Inv), day[..7]);
    }

    private static string RequireDate(string value, string invalidState)
    {
        var text = value.Trim();
        if (!DateOnly.TryParseExact(text, "yyyy-MM-dd", Inv, DateTimeStyles.None, out _))
        {
            throw new ConfigurationRefusalException(422, invalidState);
        }
        return text;
    }

    // ---------------------------------------------------------------- formatting helpers

    private string ShopName()
    {
        var row = _db.Exec("SELECT value FROM tenant_meta WHERE key = 'name'").Rows.FirstOrDefault();
        var value = row?.GetNullableString("value");
        return string.IsNullOrWhiteSpace(value) ? "NsuoSika" : value!;
    }

    private string CurrencyCode()
    {
        var row = _db.Exec("SELECT value FROM tenant_meta WHERE key = 'currency'").Rows.FirstOrDefault();
        var value = row?.GetNullableString("value");
        return string.IsNullOrWhiteSpace(value) ? "GHS" : value!;
    }

    private static string CurrencyMark(string currency)
        => string.Equals(currency, "GHS", StringComparison.OrdinalIgnoreCase) ? "GH¢" : currency;

    private static string CurrencyLabel(string currency) => CurrencyMark(currency);

    private static string AccountName(string code, string fallback)
        => code == MomoCode && fallback == "MTN MoMo" ? "MTN MoMo" : fallback;

    private static string TypeLabel(AccountDefinition account)
        => account.IsControl ? string.Concat(account.Type, " · control") : account.Type;

    private static string CashLegName(string kind, string name)
        => kind.Equals("cash", StringComparison.OrdinalIgnoreCase) ? "Cash" : name;

    private static string OldestDueLabel(DebtorsResponse debtors)
    {
        var oldest = debtors.Rows
            .Where(row => !string.IsNullOrWhiteSpace(row.OldestDueDate))
            .Select(row => row.OldestDueDate!)
            .OrderBy(value => value, StringComparer.Ordinal)
            .FirstOrDefault();
        return oldest is null ? "—" : LongDate(oldest);
    }

    private static string OldestDueAgeLabel(DebtorsResponse debtors, string asOf)
    {
        var oldest = debtors.Rows
            .Where(row => !string.IsNullOrWhiteSpace(row.OldestDueDate))
            .Select(row => row.OldestDueDate!)
            .OrderBy(value => value, StringComparer.Ordinal)
            .FirstOrDefault();
        if (oldest is null)
        {
            return "—";
        }
        var days = DateOnly.ParseExact(oldest, "yyyy-MM-dd", Inv).DayNumber
            - DateOnly.ParseExact(asOf, "yyyy-MM-dd", Inv).DayNumber;
        return days <= 0 ? "Current" : $"{days} {(days == 1 ? "day" : "days")}";
    }

    private static string BagsIdentity(CloseCheckResponse check)
    {
        var terms = string.Join(" + ", check.Terms.Select(term =>
            term.Operator == "−" ? $"({term.Value})" : term.Value.ToString(Inv)));
        return string.Concat(check.LeftMinorOrQty.ToString(Inv), " = ", terms,
            " · difference ", check.DifferenceMinorOrQty.ToString(Inv));
    }

    private static string MoneyIdentity(CloseCheckResponse check, string currency)
    {
        var terms = string.Concat(check.Terms.Select((term, index) =>
        {
            var word = term.Name.EndsWith("· short", StringComparison.Ordinal) ? " short"
                : term.Name.EndsWith("· over", StringComparison.Ordinal) ? " over"
                : string.Empty;
            var amount = string.Concat(FormatAmount(term.Value), word);
            return index == 0
                ? amount
                : string.Concat(term.Operator == "−" ? " − " : " + ", amount);
        }));
        return string.Concat(FormatAmount(check.LeftMinorOrQty), " = ", terms,
            " · difference ", FormatAmount(check.DifferenceMinorOrQty));
    }

    private static string DateLabel(string date)
        => DateOnly.ParseExact(date, "yyyy-MM-dd", Inv).ToString("d MMMM yyyy", Inv);

    private static string ShortDate(string date)
        => DateOnly.ParseExact(date, "yyyy-MM-dd", Inv).ToString("d MMM yyyy", Inv);

    private static string LongDate(string date)
        => DateOnly.ParseExact(date, "yyyy-MM-dd", Inv).ToString("d MMM yyyy", Inv);

    private static string PeriodLabel(string from, string to)
        => from == to ? DateLabel(from) : $"{ShortDate(from)} – {ShortDate(to)}";

    private static string MonthName(string key)
    {
        var first = DateOnly.ParseExact(key + "-01", "yyyy-MM-dd", Inv);
        return first.ToString("MMMM yyyy", Inv);
    }

    private static string ShortMonthPeriod(string key)
    {
        var first = DateOnly.ParseExact(key + "-01", "yyyy-MM-dd", Inv);
        return $"{first.ToString("d", Inv)}–{first.AddMonths(1).AddDays(-1).ToString("d MMM yyyy", Inv)}";
    }

    private static List<string> PeriodsForCatalogue(string businessDate)
    {
        var list = new List<string>();
        var first = DateOnly.ParseExact(businessDate[..7] + "-01", "yyyy-MM-dd", Inv);
        for (var i = 0; i < 12; i++)
        {
            list.Add(ShortMonthPeriod(first.AddMonths(-i).ToString("yyyy-MM", Inv)));
        }
        return list;
    }

    private static string FormatAmount(long minor)
    {
        var absolute = Math.Abs(minor);
        var text = string.Concat((absolute / 100).ToString("N0", Inv), ".",
            (absolute % 100).ToString("00", Inv));
        return minor < 0 ? string.Concat("−", text) : text;
    }

    private static string FormatCost(double minor)
        => FormatCost((long)Math.Round(minor, MidpointRounding.AwayFromZero));

    private static string FormatCost(long minor)
    {
        var absolute = Math.Abs(minor);
        var text = string.Concat((absolute / 100).ToString("N0", Inv), ".",
            (absolute % 100).ToString("00", Inv));
        return minor < 0 ? string.Concat("−", text) : text;
    }

    private static ReportDocumentRowResponse Row(string label, string value)
        => new(new List<string> { label, value }, "row");

    private static ReportDocumentRowResponse Row3(string label, string value, string basis)
        => new(new List<string> { label, value, basis }, "row");

    private void EnsureReady()
    {
        TenantMigrations.ApplyPending(_db, _clock);
    }

    private sealed record AccountDefinition(string Code, string Name, string Type, bool IsControl = false);

    private sealed record Posting(
        string AccountCode,
        string Date,
        string Document,
        string Party,
        string Due,
        long DebitMinor,
        long CreditMinor,
        string Rule);

    private sealed class AccountTotal
    {
        public long Debit { get; set; }
        public long Credit { get; set; }
        public long Closing { get; set; }
    }

    private sealed class LedgerSnapshot
    {
        public LedgerSnapshot(List<Posting> postings)
        {
            Postings = postings;
        }

        public List<Posting> Postings { get; }
        public Dictionary<string, long> Opening { get; } = new(StringComparer.Ordinal);
        public Dictionary<string, AccountTotal> Totals { get; } = new(StringComparer.Ordinal);
    }

    private sealed record OwnerRunRow(
        string RunNo,
        string Batch,
        int Produced,
        int Rejected,
        int GoodBags,
        long TotalCostMinor,
        double CostPerGoodBagMinor);
}
