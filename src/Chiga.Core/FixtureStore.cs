using System.Globalization;
using System.Text.Json;

namespace Chiga.Core;

public sealed class FixtureRefusalException : Exception
{
    public int Status { get; }
    public string State { get; }

    public FixtureRefusalException(int status, string state) : base(state)
    {
        Status = status;
        State = state;
    }
}

/// <summary>
/// The tenant's Ashaiman Tuesday fixture store. The loader reads the canonical
/// fixture document whole and refuses a day whose identities do not tie; the
/// read methods serve the four acceptance surfaces (owner money view, day
/// close, daily dispatch and trip settlement) plus production runs for
/// assert-day. Every row stays in the tenant's own SQLite database.
/// </summary>
public sealed class FixtureStore
{
    private const string ExpectedFixture = "ashaiman-tuesday";
    private const int ExpectedVersion = 1;

    private readonly ITenantSqlDatabase _db;
    private readonly Func<DateTimeOffset> _clock;

    public string TenantId { get; }

    public FixtureStore(ITenantSqlDatabase db, string tenantId, Func<DateTimeOffset>? clock = null)
    {
        _db = db ?? throw new ArgumentNullException(nameof(db));
        if (string.IsNullOrWhiteSpace(tenantId))
        {
            throw new ArgumentException("Tenant id is required.", nameof(tenantId));
        }
        TenantId = tenantId;
        _clock = clock ?? (() => DateTimeOffset.UtcNow);
    }

    public FixtureLoadResponse Load(string fixtureJson)
    {
        EnsureReady();
        if (string.IsNullOrWhiteSpace(fixtureJson))
        {
            throw new FixtureRefusalException(400, "Fixture · unreadable");
        }

        AshaimanFixtureDocument? document;
        try
        {
            document = JsonSerializer.Deserialize(
                fixtureJson,
                FixtureJsonContext.Default.AshaimanFixtureDocument);
        }
        catch (JsonException)
        {
            throw new FixtureRefusalException(400, "Fixture · unreadable");
        }
        catch (NotSupportedException)
        {
            throw new FixtureRefusalException(400, "Fixture · unreadable");
        }

        if (document is null)
        {
            throw new FixtureRefusalException(400, "Fixture · unreadable");
        }

        return Load(document);
    }

    public FixtureLoadResponse Load(AshaimanFixtureDocument document)
    {
        EnsureReady();
        ArgumentNullException.ThrowIfNull(document);

        if (!string.Equals(document.Fixture, ExpectedFixture, StringComparison.Ordinal)
            || document.Version != ExpectedVersion
            || string.IsNullOrWhiteSpace(document.BusinessDate)
            || !DateOnly.TryParseExact(
                document.BusinessDate,
                "yyyy-MM-dd",
                CultureInfo.InvariantCulture,
                DateTimeStyles.None,
                out _)
            || string.IsNullOrWhiteSpace(document.Currency))
        {
            throw new FixtureRefusalException(400, "Fixture · not recognised");
        }

        var expected = document.Expected;
        if (expected?.IdentityA is null
            || expected.IdentityB is null
            || expected.ClosingDepotStock is null
            || expected.MoneyPositions is null
            || expected.Dispatch is null
            || expected.TripSummary is null
            || expected.Runs is null
            || expected.Debtors is null
            || expected.Pnl is null)
        {
            throw new FixtureRefusalException(400, "Fixture · not recognised");
        }

        var businessDate = document.BusinessDate!;
        var currency = document.Currency!;
        var a = expected.IdentityA;
        var b = expected.IdentityB;
        var closing = expected.ClosingDepotStock;
        var positions = expected.MoneyPositions;
        var dispatch = expected.Dispatch;
        var trips = expected.TripSummary;
        var runs = expected.Runs;
        var debtors = expected.Debtors;
        var pnl = expected.Pnl;

        Tie(a.Sold >= 0 && a.Returned >= 0 && a.Rejected >= 0
            && a.WithRider >= 0 && a.UndispatchedStock >= 0);
        var bagPartition = a.Sold + a.Returned + a.Rejected + a.WithRider + a.UndispatchedStock;
        Tie(bagPartition == a.Produced && a.Difference == 0);

        var accounted = b.CashMinor + b.MomoConfirmedMinor + b.CreditInvoicedMinor + b.UnsoldValueMinor;
        Tie(accounted == b.AccountedMinor);
        Tie(b.ValueLoadedMinor == b.AccountedMinor - b.VarianceMinor);
        Tie(b.Difference == 0);

        Tie(closing.Closing == a.UndispatchedStock + a.Returned);
        Tie(positions.InDebtMinor == expected.DebtorsTotalMinor);
        Tie(positions.InStockMinor > 0 && positions.InCashMinor >= 0 && positions.InDebtMinor >= 0);

        Tie(debtors.Count > 0 && trips.Count > 0 && runs.Count > 0);
        long debtorsTotal = 0;
        foreach (var debtor in debtors)
        {
            RequireText(debtor.Customer, debtor.Currency, debtor.Invoice, debtor.Type);
            Tie(debtor.Total == debtor.Current + debtor.Days1To30 + debtor.Days31To60
                + debtor.Days61To90 + debtor.Over90);
            debtorsTotal += debtor.Total;
        }
        Tie(debtorsTotal == expected.DebtorsTotalMinor);

        Tie(pnl.RevenueMinor - pnl.CogsMinor == pnl.GrossMarginMinor);
        Tie(pnl.GrossMarginMinor + pnl.RiderVarianceLossMinor == pnl.NetAfterVarianceMinor);
        Tie(pnl.CogsMinor > 0 && pnl.GrossMarginPercent > 0);
        Tie(b.ValueLoadedMinor - b.UnsoldValueMinor == pnl.RevenueMinor);

        long goodBagsFromRuns = 0;
        long runCostTotal = 0;
        foreach (var run in runs)
        {
            RequireText(run.RunNo, run.Batch, run.Machine, run.Shift, run.ExpiryDate);
            Tie(run.GoodBags == run.Produced - run.Rejected && run.GoodBags > 0);
            Tie(run.TotalRunCostMinor > 0 && run.CostPerGoodBagMinor > 0);
            Tie(Math.Abs(run.TotalRunCostMinor - run.CostPerGoodBagMinor * run.GoodBags) <= 1.0);
            Tie(run.FilmGramsPerBag > 0 && run.FilmConsumedKg > 0 && run.FilmValueMinor >= 0);
            goodBagsFromRuns += run.GoodBags;
            runCostTotal += run.TotalRunCostMinor;
        }
        Tie(goodBagsFromRuns == a.Produced - a.Rejected);
        Tie(runCostTotal > 0);

        Tie(trips.Count == dispatch.Trips && trips.Count > 0);
        var vehiclesActive = trips.Select(trip => trip.Vehicle ?? string.Empty)
            .Distinct(StringComparer.Ordinal)
            .Count();
        Tie(vehiclesActive == dispatch.Vehicles);
        Tie(trips.Sum(trip => trip.StopsPlanned) == dispatch.StopsPlanned);
        Tie(trips.Sum(trip => trip.StopsServed) == dispatch.StopsServed);
        Tie(trips.Sum(trip => trip.StopsSkipped) == dispatch.StopsSkipped);
        Tie(trips.Sum(trip => trip.Loaded) == dispatch.BagsLoaded);
        Tie(trips.Sum(trip => trip.Sold) == dispatch.BagsDelivered);
        Tie(trips.Sum(trip => trip.Returned) == dispatch.BagsReturned);
        Tie(trips.Sum(trip => trip.ValueLoadedMinor) == b.ValueLoadedMinor);
        Tie(trips.Sum(trip => trip.CashMinor) == b.CashMinor);
        Tie(trips.Sum(trip => trip.MomoMinor) == b.MomoConfirmedMinor);
        Tie(trips.Sum(trip => trip.CreditMinor) == b.CreditInvoicedMinor);
        Tie(trips.Sum(trip => trip.UnsoldValueMinor) == b.UnsoldValueMinor);
        Tie(trips.Sum(trip => trip.VarianceMinor) == b.VarianceMinor);

        foreach (var trip in trips)
        {
            RequireText(trip.TripNo, trip.Rider, trip.Vehicle);
            Tie(trip.Trips > 0);
            Tie(trip.StopsServed + trip.StopsSkipped == trip.StopsPlanned);
            Tie(trip.Sold + trip.Returned == trip.Loaded);
            var tripAccounted = trip.CashMinor + trip.MomoMinor + trip.CreditMinor + trip.UnsoldValueMinor;
            Tie(trip.ValueLoadedMinor == tripAccounted - trip.VarianceMinor);
            Tie(trip.VarianceMinor == tripAccounted - trip.ValueLoadedMinor);
        }

        var operations = document.Operations;
        var wallets = operations?.Wallets ?? new List<FixtureWalletInput>();
        var reconciliations = operations?.Reconciliations ?? new List<FixtureReconciliationInput>();
        var reconciledAccounts = new HashSet<string>(
            reconciliations
                .Where(row => string.Equals(row.Status, "reconciled", StringComparison.OrdinalIgnoreCase))
                .Select(row => row.AccountId ?? string.Empty)
                .Where(id => id.Length > 0),
            StringComparer.OrdinalIgnoreCase);
        var walletsTotal = wallets.Count(wallet => !string.IsNullOrWhiteSpace(wallet.Id));
        var walletsReconciled = wallets.Count(
            wallet => !string.IsNullOrWhiteSpace(wallet.Id) && reconciledAccounts.Contains(wallet.Id!));
        var cashRows = reconciliations
            .Where(row => string.Equals(row.AccountId, "cash", StringComparison.OrdinalIgnoreCase))
            .ToList();
        var cashBoxesTotal = cashRows.Count == 0 ? 0 : 1;
        var cashBoxesCounted = cashRows.Count(
            row => string.Equals(row.Status, "reconciled", StringComparison.OrdinalIgnoreCase));

        var routes = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var route in document.Master?.Routes ?? new List<FixtureRouteInput>())
        {
            if (!string.IsNullOrWhiteSpace(route.Id))
            {
                routes[route.Id!] = route.Name ?? string.Empty;
            }
        }

        var tripOps = new Dictionary<string, FixtureTripOpInput>(StringComparer.Ordinal);
        foreach (var tripOp in operations?.Trips ?? new List<FixtureTripOpInput>())
        {
            if (!string.IsNullOrWhiteSpace(tripOp.TripNo))
            {
                tripOps[tripOp.TripNo!] = tripOp;
            }
        }

        var settlements = new Dictionary<string, FixtureSettlementInput>(StringComparer.Ordinal);
        foreach (var settlement in operations?.Settlements ?? new List<FixtureSettlementInput>())
        {
            if (!string.IsNullOrWhiteSpace(settlement.TripNo))
            {
                settlements[settlement.TripNo!] = settlement;
            }
        }

        var loadedAt = Now();

        _db.Exec("DELETE FROM fixture_debtors WHERE business_date = ?", businessDate);
        _db.Exec("DELETE FROM fixture_trips WHERE business_date = ?", businessDate);
        _db.Exec("DELETE FROM fixture_runs WHERE business_date = ?", businessDate);
        _db.Exec("DELETE FROM fixture_days WHERE business_date = ?", businessDate);

        _db.Exec("""
            INSERT INTO fixture_days(
                business_date, fixture, fixture_version, currency, loaded_at,
                produced_bags, sold_bags, returned_bags, rejected_bags, with_rider_bags,
                undispatched_bags, bags_difference, value_loaded_minor, cash_minor,
                momo_confirmed_minor, credit_invoiced_minor, unsold_value_minor,
                accounted_minor, variance_minor, money_difference, in_stock_minor,
                in_cash_minor, in_debt_minor, debtors_total_minor, closing_depot_bags,
                revenue_minor, cogs_minor, gross_minor, net_minor, gross_margin_percent,
                momo_wallets_total, momo_wallets_reconciled, cash_boxes_counted, cash_boxes_total)
            VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?)
            """,
            businessDate,
            document.Fixture!,
            document.Version,
            currency,
            loadedAt,
            a.Produced,
            a.Sold,
            a.Returned,
            a.Rejected,
            a.WithRider,
            a.UndispatchedStock,
            a.Difference,
            b.ValueLoadedMinor,
            b.CashMinor,
            b.MomoConfirmedMinor,
            b.CreditInvoicedMinor,
            b.UnsoldValueMinor,
            b.AccountedMinor,
            b.VarianceMinor,
            b.Difference,
            positions.InStockMinor,
            positions.InCashMinor,
            positions.InDebtMinor,
            expected.DebtorsTotalMinor,
            closing.Closing,
            pnl.RevenueMinor,
            pnl.CogsMinor,
            pnl.GrossMarginMinor,
            pnl.NetAfterVarianceMinor,
            pnl.GrossMarginPercent,
            walletsTotal,
            walletsReconciled,
            cashBoxesCounted,
            cashBoxesTotal);

        foreach (var run in runs)
        {
            _db.Exec("""
                INSERT INTO fixture_runs(
                    business_date, run_no, batch, machine, shift, produced, rejected,
                    good_bags, film_grams_per_bag, total_run_cost_minor,
                    cost_per_good_bag_minor, expiry_date, film_consumed_kg, wip_kg,
                    film_value_minor)
                VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?)
                """,
                businessDate,
                run.RunNo!,
                run.Batch!,
                run.Machine!,
                run.Shift!,
                run.Produced,
                run.Rejected,
                run.GoodBags,
                run.FilmGramsPerBag,
                run.TotalRunCostMinor,
                run.CostPerGoodBagMinor,
                run.ExpiryDate!,
                run.FilmConsumedKg,
                run.WipKg,
                run.FilmValueMinor);
        }

        foreach (var trip in trips)
        {
            var tripNo = trip.TripNo!;
            tripOps.TryGetValue(tripNo, out var tripOp);
            settlements.TryGetValue(tripNo, out var settlement);
            var routeId = tripOp?.RouteId ?? string.Empty;
            var routeName = routes.TryGetValue(routeId, out var name) ? name : string.Empty;
            var vehicleType = tripOp?.VehicleSnapshot?.Type ?? string.Empty;
            _db.Exec("""
                INSERT INTO fixture_trips(
                    business_date, trip_no, rider, vehicle, vehicle_type, route_name,
                    route_version, trips, stops_planned, stops_served, stops_skipped,
                    loaded_bags, sold_bags, returned_bags, value_loaded_minor, cash_minor,
                    momo_minor, credit_minor, unsold_value_minor, variance_minor,
                    variance_reason, settled_at, owner_approved_by, variance_note)
                VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?)
                """,
                businessDate,
                tripNo,
                trip.Rider!,
                trip.Vehicle!,
                vehicleType,
                routeName,
                tripOp?.RouteVersion ?? 0,
                trip.Trips,
                trip.StopsPlanned,
                trip.StopsServed,
                trip.StopsSkipped,
                trip.Loaded,
                trip.Sold,
                trip.Returned,
                trip.ValueLoadedMinor,
                trip.CashMinor,
                trip.MomoMinor,
                trip.CreditMinor,
                trip.UnsoldValueMinor,
                trip.VarianceMinor,
                settlement?.VarianceReason ?? string.Empty,
                settlement?.SettledAt ?? string.Empty,
                settlement?.OwnerApprovedBy ?? string.Empty,
                settlement?.Note ?? string.Empty);
        }

        foreach (var debtor in debtors)
        {
            _db.Exec("""
                INSERT INTO fixture_debtors(
                    business_date, customer, currency, current_minor, days_1_to_30_minor,
                    days_31_to_60_minor, days_61_to_90_minor, over_90_minor, total_minor,
                    oldest_due_date, limit_minor, available_minor, invoice, type)
                VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?)
                """,
                businessDate,
                debtor.Customer!,
                debtor.Currency!,
                debtor.Current,
                debtor.Days1To30,
                debtor.Days31To60,
                debtor.Days61To90,
                debtor.Over90,
                debtor.Total,
                debtor.OldestDueDate ?? string.Empty,
                debtor.LimitMinor,
                debtor.AvailableMinor,
                debtor.Invoice!,
                debtor.Type!);
        }

        if (!string.IsNullOrWhiteSpace(document.Organisation?.Name))
        {
            _db.Exec(
                "INSERT INTO tenant_meta(key, value, updated_at) VALUES (?, ?, ?) " +
                "ON CONFLICT(key) DO UPDATE SET value = excluded.value, updated_at = excluded.updated_at",
                "name",
                document.Organisation!.Name!,
                loadedAt);
        }

        _db.Exec(
            "INSERT INTO tenant_meta(key, value, updated_at) VALUES (?, ?, ?) " +
            "ON CONFLICT(key) DO UPDATE SET value = excluded.value, updated_at = excluded.updated_at",
            "fixture_mode",
            document.Fixture!,
            loadedAt);
        _db.Exec(
            "INSERT INTO audit_events(kind, payload, created_at) VALUES (?, ?, ?)",
            "fixture",
            $"{document.Fixture} {businessDate}",
            loadedAt);

        new CashBookStore(_db, _clock).SeedFixture(document);
        new ReceivablesStore(_db, _clock).SeedFixture(document);
        new PayablesStore(_db, _clock).SeedFixture(document);

        return new FixtureLoadResponse(
            document.Fixture!,
            businessDate,
            currency,
            loadedAt,
            trips.Count,
            runs.Count,
            debtors.Count,
            true,
            true);
    }

    // The business date a verification run defaults to: the requested date as
    // given, or the latest fixture day loaded in this tenant (null when none).
    public string? ResolveBusinessDate(string? businessDate)
    {
        EnsureReady();
        return ResolveDate(businessDate);
    }

    public DayCloseResponse? GetDayClose(string businessDate)
    {
        EnsureReady();
        if (string.IsNullOrWhiteSpace(businessDate))
        {
            return null;
        }

        var row = DayRow(businessDate);
        if (row is null)
        {
            return null;
        }

        var produced = row.GetInt64("produced_bags");
        var sold = row.GetInt64("sold_bags");
        var returned = row.GetInt64("returned_bags");
        var rejected = row.GetInt64("rejected_bags");
        var withRider = row.GetInt64("with_rider_bags");
        var undispatched = row.GetInt64("undispatched_bags");
        var bagRight = sold + returned + rejected + withRider + undispatched;
        var bags = new DayCloseCheck(
            produced,
            bagRight,
            produced - bagRight,
            produced == bagRight,
            new List<DayCloseTerm>
            {
                new("Sold to customers", "+", sold),
                new("Back in the depot", "+", returned),
                new("Rejected at the machine", "+", rejected),
                new("On the vehicles", "+", withRider),
                new("Still in the depot", "+", undispatched),
            });

        var cash = row.GetInt64("cash_minor");
        var momo = row.GetInt64("momo_confirmed_minor");
        var credit = row.GetInt64("credit_invoiced_minor");
        var unsold = row.GetInt64("unsold_value_minor");
        var accounted = row.GetInt64("accounted_minor");
        var variance = row.GetInt64("variance_minor");
        var valueLoaded = row.GetInt64("value_loaded_minor");
        var moneyRight = accounted - variance;
        var money = new DayCloseCheck(
            valueLoaded,
            moneyRight,
            valueLoaded - moneyRight,
            valueLoaded == moneyRight,
            new List<DayCloseTerm>
            {
                new("Cash collected", "+", cash),
                new("MTN MoMo confirmed", "+", momo),
                new("Credit invoiced", "+", credit),
                new("Unsold stock returned", "+", unsold),
                new(VarianceReading.Name(variance), VarianceReading.Operator(variance),
                    VarianceReading.Amount(variance)),
            });

        var positions = new DayClosePositions(
            row.GetInt64("in_stock_minor"),
            row.GetInt64("in_cash_minor"),
            row.GetInt64("in_debt_minor"));

        var debtors = new List<DayCloseDebtor>();
        foreach (var debtor in _db.Exec(
                     "SELECT customer, currency, current_minor, days_1_to_30_minor, " +
                     "days_31_to_60_minor, days_61_to_90_minor, over_90_minor, total_minor, " +
                     "oldest_due_date, limit_minor, available_minor, invoice, type " +
                     "FROM fixture_debtors WHERE business_date = ? ORDER BY invoice",
                     businessDate).Rows)
        {
            debtors.Add(new DayCloseDebtor(
                debtor.GetString("customer"),
                debtor.GetString("currency"),
                debtor.GetInt64("current_minor"),
                debtor.GetInt64("days_1_to_30_minor"),
                debtor.GetInt64("days_31_to_60_minor"),
                debtor.GetInt64("days_61_to_90_minor"),
                debtor.GetInt64("over_90_minor"),
                debtor.GetInt64("total_minor"),
                debtor.GetString("oldest_due_date"),
                debtor.GetInt64("limit_minor"),
                debtor.GetInt64("available_minor"),
                debtor.GetString("invoice"),
                debtor.GetString("type")));
        }

        var blockers = new List<DayCloseBlocker>();
        var uncredited = _db.Exec(
            "SELECT r.recall_no, COALESCE(SUM(CASE WHEN n.outcome IN " +
            "('returned', 'written_off') THEN CAST(n.bags AS INTEGER) ELSE 0 END), 0) " +
            "AS settled FROM production_recalls r " +
            "LEFT JOIN production_recall_notices n " +
            "ON n.recall_no = r.recall_no COLLATE NOCASE " +
            "WHERE r.status = 'closed' AND r.raised_on = ? " +
            "AND NOT EXISTS (SELECT 1 FROM production_recall_credits c " +
            "WHERE c.recall_no = r.recall_no COLLATE NOCASE) " +
            "GROUP BY r.recall_no ORDER BY r.recall_no COLLATE NOCASE",
            businessDate).Rows;
        var uncreditedLines = uncredited
            .Where(item => item.GetInt64("settled") > 0)
            .Select(item =>
                $"{item.GetString("recall_no")} settled " +
                $"{item.GetInt64("settled")} bag(s) with no credit")
            .ToList();
        if (uncreditedLines.Count > 0)
        {
            blockers.Add(new DayCloseBlocker(
                "recall_credit_missing",
                "Recalled bags not credited",
                string.Join(" · ", uncreditedLines)
                + ": the revenue is still recognised on water the factory withdrew."));
        }

        return new DayCloseResponse(
            businessDate,
            produced,
            row.GetInt64("closing_depot_bags"),
            row.GetInt64("debtors_total_minor"),
            bags,
            money,
            positions,
            debtors,
            blockers);
    }

    public DispatchSummaryResponse? GetDispatchSummary(string? businessDate)
    {
        EnsureReady();
        var date = ResolveDate(businessDate);
        if (date is null || DayRow(date) is null)
        {
            return null;
        }

        var rows = new List<DispatchTripRow>();
        foreach (var row in _db.Exec(
                     "SELECT trip_no, rider, vehicle, route_name, stops_planned, stops_served, " +
                     "stops_skipped, loaded_bags, sold_bags, returned_bags, value_loaded_minor, " +
                     "cash_minor, momo_minor, credit_minor, variance_minor " +
                     "FROM fixture_trips WHERE business_date = ? ORDER BY trip_no",
                     date).Rows)
        {
            rows.Add(new DispatchTripRow(
                row.GetString("trip_no"),
                row.GetString("rider"),
                row.GetString("vehicle"),
                row.GetString("route_name"),
                row.GetInt64("stops_planned"),
                row.GetInt64("stops_served"),
                row.GetInt64("stops_skipped"),
                row.GetInt64("loaded_bags"),
                row.GetInt64("sold_bags"),
                row.GetInt64("returned_bags"),
                row.GetInt64("value_loaded_minor"),
                row.GetInt64("cash_minor"),
                row.GetInt64("momo_minor"),
                row.GetInt64("credit_minor"),
                row.GetInt64("variance_minor")));
        }

        return new DispatchSummaryResponse(
            date,
            rows.Count,
            rows.Select(row => row.Vehicle).Distinct(StringComparer.Ordinal).Count(),
            rows.Sum(row => row.StopsPlanned),
            rows.Sum(row => row.StopsServed),
            rows.Sum(row => row.StopsSkipped),
            rows.Sum(row => row.Loaded),
            rows.Sum(row => row.Delivered),
            rows.Sum(row => row.Returned),
            rows);
    }

    public ProductionRunsResponse GetRuns(string? businessDate = null)
    {
        EnsureReady();
        var items = new List<ProductionRunView>();
        var sql = "SELECT business_date, run_no, batch, machine, shift, produced, rejected, " +
                  "good_bags, film_grams_per_bag, total_run_cost_minor, cost_per_good_bag_minor, " +
                  "expiry_date, film_consumed_kg, wip_kg, film_value_minor FROM fixture_runs";
        IReadOnlyList<TenantSqlRow> rows;
        if (string.IsNullOrWhiteSpace(businessDate))
        {
            rows = _db.Exec(sql + " ORDER BY business_date, run_no").Rows;
        }
        else
        {
            rows = _db.Exec(sql + " WHERE business_date = ? ORDER BY run_no", businessDate.Trim()).Rows;
        }

        foreach (var row in rows)
        {
            items.Add(new ProductionRunView(
                row.GetString("business_date"),
                row.GetString("run_no"),
                row.GetString("batch"),
                row.GetString("machine"),
                row.GetString("shift"),
                row.GetInt64("produced"),
                row.GetInt64("rejected"),
                row.GetInt64("good_bags"),
                row.GetDouble("film_grams_per_bag"),
                row.GetInt64("total_run_cost_minor"),
                row.GetDouble("cost_per_good_bag_minor"),
                row.GetString("expiry_date"),
                row.GetDouble("film_consumed_kg"),
                row.GetDouble("wip_kg"),
                row.GetInt64("film_value_minor")));
        }

        return new ProductionRunsResponse(items);
    }

    public SettlementTripsResponse? GetSettlementTrips(string? businessDate)
    {
        EnsureReady();
        var date = ResolveDate(businessDate);
        if (date is null || DayRow(date) is null)
        {
            return null;
        }

        var trips = new List<SettlementTripView>();
        foreach (var row in _db.Exec(
                     "SELECT trip_no, rider, vehicle, vehicle_type, route_name, route_version, " +
                     "settled_at, stops_planned, stops_served, stops_skipped, loaded_bags, " +
                     "sold_bags, returned_bags, value_loaded_minor, cash_minor, momo_minor, " +
                     "credit_minor, unsold_value_minor, variance_minor, variance_reason, " +
                     "owner_approved_by, variance_note " +
                     "FROM fixture_trips WHERE business_date = ? ORDER BY trip_no",
                     date).Rows)
        {
            var settledAt = row.GetString("settled_at");
            var cash = row.GetInt64("cash_minor");
            var momo = row.GetInt64("momo_minor");
            var credit = row.GetInt64("credit_minor");
            var unsold = row.GetInt64("unsold_value_minor");
            trips.Add(new SettlementTripView(
                row.GetString("trip_no"),
                row.GetString("rider"),
                row.GetString("vehicle"),
                row.GetString("vehicle_type"),
                row.GetString("route_name"),
                (int)row.GetInt64("route_version"),
                string.IsNullOrWhiteSpace(settledAt) ? "open" : "settled",
                settledAt,
                row.GetInt64("stops_planned"),
                row.GetInt64("stops_served"),
                row.GetInt64("stops_skipped"),
                row.GetInt64("loaded_bags"),
                row.GetInt64("sold_bags"),
                row.GetInt64("returned_bags"),
                row.GetInt64("value_loaded_minor"),
                cash,
                momo,
                credit,
                unsold,
                cash + momo + credit + unsold,
                row.GetInt64("variance_minor"),
                row.GetString("variance_reason"),
                row.GetString("owner_approved_by"),
                row.GetString("variance_note")));
        }

        return new SettlementTripsResponse(date, trips);
    }

    public OwnerMoneyViewResponse? GetOwnerMoneyView(string? businessDate)
    {
        EnsureReady();
        var date = ResolveDate(businessDate);
        if (date is null)
        {
            return null;
        }

        var row = DayRow(date);
        if (row is null)
        {
            return null;
        }

        var runs = GetRuns(date).Items;
        var trips = GetSettlementTrips(date)?.Trips ?? new List<SettlementTripView>();

        var produced = row.GetInt64("produced_bags");
        var rejected = row.GetInt64("rejected_bags");
        var good = produced - rejected;
        var totalRunCost = runs.Sum(run => run.TotalCostMinor);
        var totalGood = runs.Sum(run => run.GoodBags);
        var blended = totalGood == 0 ? 0 : (double)totalRunCost / totalGood;

        var varianceTrips = trips.Where(trip => trip.VarianceMinor != 0).ToList();
        var shopName = _db.Exec("SELECT value FROM tenant_meta WHERE key = 'name'").Rows
            .FirstOrDefault()?.GetNullableString("value");
        if (string.IsNullOrWhiteSpace(shopName))
        {
            shopName = TenantId;
        }

        var positions = new OwnerMoneyPositions(
            row.GetInt64("in_stock_minor"),
            row.GetInt64("in_cash_minor"),
            row.GetInt64("in_debt_minor"));
        var production = new OwnerProduction(
            produced,
            rejected,
            good,
            blended,
            runs.Select(run => new OwnerProductionRun(
                run.RunNo,
                run.Batch,
                run.GoodBags,
                run.CostPerGoodBagMinor)).ToList());
        var moneyIn = new OwnerMoneyIn(
            row.GetInt64("value_loaded_minor"),
            row.GetInt64("cash_minor"),
            row.GetInt64("momo_confirmed_minor"),
            row.GetInt64("credit_invoiced_minor"),
            row.GetInt64("unsold_value_minor"),
            row.GetInt64("variance_minor"),
            row.GetInt64("revenue_minor"),
            row.GetInt64("cogs_minor"),
            row.GetInt64("gross_minor"),
            row.GetInt64("net_minor"),
            row.GetDouble("gross_margin_percent"));
        var blockers = new OwnerBlockers(
            trips.Count(trip => !string.IsNullOrWhiteSpace(trip.SettledAt)),
            trips.Count,
            (int)row.GetInt64("momo_wallets_reconciled"),
            (int)row.GetInt64("momo_wallets_total"),
            varianceTrips.Count(trip => !string.IsNullOrWhiteSpace(trip.OwnerApprovedBy)),
            varianceTrips.Count,
            (int)row.GetInt64("cash_boxes_counted"),
            (int)row.GetInt64("cash_boxes_total"));

        return new OwnerMoneyViewResponse(
            date,
            row.GetString("currency"),
            shopName!,
            positions,
            production,
            moneyIn,
            blockers);
    }

    private void EnsureReady()
    {
        TenantMigrations.ApplyPending(_db, _clock);
    }

    private TenantSqlRow? DayRow(string businessDate)
    {
        var rows = _db.Exec(
            "SELECT * FROM fixture_days WHERE business_date = ?",
            businessDate).Rows;
        return rows.Count == 0 ? null : rows[0];
    }

    private string? ResolveDate(string? businessDate)
    {
        if (!string.IsNullOrWhiteSpace(businessDate))
        {
            return businessDate.Trim();
        }

        var rows = _db.Exec("SELECT MAX(business_date) AS latest FROM fixture_days").Rows;
        if (rows.Count == 0)
        {
            return null;
        }
        var latest = rows[0].GetNullableString("latest");
        return string.IsNullOrWhiteSpace(latest) ? null : latest;
    }

    private string Now() => _clock().ToString("O");

    private static void Tie(bool holds)
    {
        if (!holds)
        {
            throw new FixtureRefusalException(422, "Fixture · does not tie");
        }
    }

    private static void RequireText(params string?[] values)
    {
        foreach (var value in values)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                throw new FixtureRefusalException(400, "Fixture · not recognised");
            }
        }
    }
}
