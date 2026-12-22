using System.Globalization;
using System.Text.Json;

namespace Chiga.Core;

/// <summary>
/// Proofs the day’s two identities, refuses a close while anything is open,
/// freezes the day/month snapshot and keeps the close, reopen, signature and
/// audit history append-only.
/// </summary>
public sealed class CloseStore
{
    public const string MappingVersion = "v2";
    public const int ReasonMaxLength = 500;
    public const int ActorMaxLength = 200;
    private const string Basis = "Documents as posted";

    private readonly ITenantSqlDatabase _db;
    private readonly Func<DateTimeOffset> _clock;

    public CloseStore(ITenantSqlDatabase db, Func<DateTimeOffset>? clock = null)
    {
        _db = db ?? throw new ArgumentNullException(nameof(db));
        _clock = clock ?? (() => DateTimeOffset.UtcNow);
    }

    // ---------------------------------------------------------------- day close

    public DayCloseReportResponse GetDayClose(string? date)
    {
        EnsureReady();
        var businessDate = RequireDate(date, "Day close · date required", "Day close · date invalid");
        var state = FindDayState(businessDate);
        if (state is not null && string.Equals(state.Status, "closed", StringComparison.OrdinalIgnoreCase))
        {
            var stored = DeserializeDaySnapshot(state.SnapshotJson);
            if (stored is not null)
            {
                return stored with { Reopens = ReadDayReopens(businessDate) };
            }
        }
        return BuildDayReport(businessDate, state);
    }

    public DayCloseListResponse ListDayCloses()
    {
        EnsureReady();
        var items = new List<DayCloseReportResponse>();
        foreach (var row in _db.Exec(
                     "SELECT business_date FROM day_closes ORDER BY business_date DESC").Rows)
        {
            items.Add(GetDayClose(row.GetString("business_date")));
        }
        return new DayCloseListResponse(items, items.Count);
    }

    public DayCloseProofResponse GetDayProof(string? date)
    {
        EnsureReady();
        var businessDate = RequireDate(date, "Day close · date required", "Day close · date invalid");
        var state = FindDayState(businessDate);
        if (state is null || !string.Equals(state.Status, "closed", StringComparison.OrdinalIgnoreCase))
        {
            throw new ConfigurationRefusalException(404, "Day close · not closed");
        }
        var attempts = _db.Exec(
            "SELECT a.attempt, a.closed_by, a.closed_at, a.bags_left, a.bags_right, " +
            "a.bags_difference, a.money_left, a.money_right, a.money_difference, " +
            "a.snapshot_json, d.shop_name FROM day_close_attempts a " +
            "LEFT JOIN day_closes d ON d.business_date = a.business_date COLLATE NOCASE " +
            "WHERE a.business_date = ? ORDER BY a.attempt DESC LIMIT 1",
            businessDate).Rows;
        if (attempts.Count == 0)
        {
            throw new ConfigurationRefusalException(404, "Day close · not closed");
        }
        var row = attempts[0];
        var attempt = (int)row.GetInt64("attempt");
        var bagsDiff = row.GetInt64("bags_difference");
        var moneyDiff = row.GetInt64("money_difference");
        var checks = new List<DayCloseProofCheckResponse>
        {
            new("Bags", attempt, $"Bags · attempt {attempt}",
                bagsDiff, $"{bagsDiff} · {BalanceWord(bagsDiff == 0)}", bagsDiff == 0),
            new("Money", attempt, $"Money · attempt {attempt}",
                moneyDiff, $"{SignedMoney(moneyDiff)} · {BalanceWord(moneyDiff == 0)}", moneyDiff == 0),
        };
        var snapshot = DeserializeDaySnapshot(row.GetNullableString("snapshot_json"));
        var documentsRead = snapshot?.DocumentsRead ?? ComputeDocumentsRead(businessDate);
        var closedAt = row.GetString("closed_at");
        var closedBy = row.GetString("closed_by");
        var closedLabel = $"{closedBy} {TimeLabel(closedAt)}".Trim();
        var reopens = ReadDayReopens(businessDate);
        var rows = new List<DayCloseProofRowResponse>
        {
            new("Period", DayPeriodLabel(businessDate)),
            new("Mapping", MappingVersion),
            new("Documents read", documentsRead),
        };
        foreach (var check in checks)
        {
            rows.Add(new DayCloseProofRowResponse(check.Label, check.DifferenceLabel));
        }
        rows.Add(new DayCloseProofRowResponse("Closed by", closedLabel));
        return new DayCloseProofResponse(
            businessDate,
            DayPeriodLabel(businessDate),
            "closed",
            "Closed · period locked",
            MappingVersion,
            documentsRead,
            CountRuns(businessDate),
            CountTrips(businessDate),
            CountSaleDocuments(businessDate, "sale_receipt"),
            CountSaleDocuments(businessDate, "invoice"),
            attempt,
            checks,
            rows,
            reopens,
            closedBy,
            closedAt,
            closedLabel,
            row.GetNullableString("shop_name") ?? ReadShopName(),
            reopens.LastOrDefault()?.Reason);
    }

    public DayCloseReportResponse CloseDay(string? date, string? actor)
    {
        EnsureReady();
        var businessDate = RequireDate(date, "Day close · date required", "Day close · date invalid");
        var state = FindDayState(businessDate);
        if (state is not null && string.Equals(state.Status, "closed", StringComparison.OrdinalIgnoreCase))
        {
            throw new ConfigurationRefusalException(409, "Day close · already closed");
        }
        var actorName = RequireActor(actor, "Day close · actor required");
        var report = BuildDayReport(businessDate, state);
        if (!IsFixtureMode() && !HasLiveActivity(businessDate))
        {
            throw new ConfigurationRefusalException(409, "Day close · no live events");
        }
        if (report.Blockers.Count > 0)
        {
            throw new ConfigurationRefusalException(409, "Day close · blocked");
        }
        if (!report.IsBalanced)
        {
            throw new ConfigurationRefusalException(409, "Day close · not balanced");
        }
        var now = _clock();
        var at = now.ToString("O");
        var attempt = (state?.Attempt ?? 0) + 1;
        var shopName = ReadShopName();
        var closed = report with
        {
            Status = "closed",
            StatusLabel = $"Closed {TimeLabel(at)} · period locked",
            StatusBarLabel = "Closed · locked",
            CanClose = false,
            ClosedBy = actorName,
            ClosedAt = at,
            ClosedAtLabel = TimeLabel(at),
            ShopName = shopName,
            ReopenedBy = null,
            ReopenedAt = null,
            ReopenReason = null,
            Attempt = attempt,
            Reopens = ReadDayReopens(businessDate),
        };
        var snapshotJson = JsonSerializer.Serialize(closed, CloseJsonContext.Default.DayCloseReportResponse);
        _db.Exec(
            "INSERT INTO day_close_attempts(" +
            "business_date, attempt, closed_by, closed_at, bags_left, bags_right, bags_difference, " +
            "money_left, money_right, money_difference, snapshot_json, created_at) " +
            "VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?)",
            businessDate,
            attempt,
            actorName,
            at,
            closed.Bags.LeftMinorOrQty,
            closed.Bags.RightMinorOrQty,
            closed.Bags.DifferenceMinorOrQty,
            closed.Money.LeftMinorOrQty,
            closed.Money.RightMinorOrQty,
            closed.Money.DifferenceMinorOrQty,
            snapshotJson,
            at);
        if (state is null)
        {
            _db.Exec(
                "INSERT INTO day_closes(" +
                "business_date, status, attempt, as_of, closed_by, closed_at, shop_name, " +
                "reopened_by, reopened_at, reopen_reason, snapshot_json, created_at, updated_at) " +
                "VALUES (?, 'closed', ?, ?, ?, ?, ?, NULL, NULL, NULL, ?, ?, ?)",
                businessDate,
                attempt,
                now.ToString("O"),
                actorName,
                at,
                shopName,
                snapshotJson,
                at,
                at);
        }
        else
        {
            _db.Exec(
                "UPDATE day_closes SET status = 'closed', attempt = ?, as_of = ?, closed_by = ?, " +
                "closed_at = ?, shop_name = ?, reopened_by = NULL, reopened_at = NULL, " +
                "reopen_reason = NULL, snapshot_json = ?, updated_at = ? WHERE business_date = ?",
                attempt,
                now.ToString("O"),
                actorName,
                at,
                shopName,
                snapshotJson,
                at,
                businessDate);
        }
        new AuditTrailStore(_db, _clock).Append(
            actorName,
            $"Day close {businessDate}",
            "Closed",
            $"{closed.Bags.DifferenceLabel} bags · {closed.Money.DifferenceLabel} money",
            businessDate,
            "day_close");
        return closed with { Reopens = ReadDayReopens(businessDate) };
    }

    public DayCloseReportResponse ReopenDay(string? date, string? reason, string? actor)
    {
        EnsureReady();
        var businessDate = RequireDate(date, "Day close · date required", "Day close · date invalid");
        var state = FindDayState(businessDate);
        if (state is null || !string.Equals(state.Status, "closed", StringComparison.OrdinalIgnoreCase))
        {
            throw new ConfigurationRefusalException(409, "Day close · not closed");
        }
        OpeningBalanceStore.EnsurePostingOpen(_db, businessDate);
        var actorName = RequireActor(actor, "Day close · actor required");
        var text = RequireReason(reason, "Day close · reason required", "Day close · reason too long");
        var now = _clock().ToString("O");
        _db.Exec(
            "UPDATE day_closes SET status = 'open', reopened_by = ?, reopened_at = ?, " +
            "reopen_reason = ?, updated_at = ? WHERE business_date = ?",
            actorName,
            now,
            text,
            now,
            businessDate);
        _db.Exec(
            "INSERT INTO day_close_reopens(business_date, reason, reopened_by, reopened_at, created_at) " +
            "VALUES (?, ?, ?, ?, ?)",
            businessDate,
            text,
            actorName,
            now,
            now);
        new AuditTrailStore(_db, _clock).Append(
            actorName,
            $"Day close {businessDate}",
            "Reopened",
            text,
            businessDate,
            "day_close_reopen");
        return BuildDayReport(businessDate, FindDayState(businessDate));
    }

    private DayCloseReportResponse BuildDayReport(string businessDate, DayStateRow? state)
    {
        if (IsFixtureMode() && !HasLiveDayEvents(businessDate))
        {
            return BuildFixtureDayReport(businessDate, state);
        }
        return BuildLiveDayReport(businessDate, state);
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

    private bool HasLiveActivity(string businessDate)
    {
        var rows = _db.Exec(
            "SELECT (SELECT COUNT(*) FROM production_runs WHERE business_date = ?) + " +
            "(SELECT COUNT(*) FROM dispatch_load_outs WHERE business_date = ?) + " +
            "(SELECT COUNT(*) FROM trip_settlements WHERE business_date = ?) + " +
            "(SELECT COUNT(*) FROM sale_documents WHERE business_date = ?) + " +
            "(SELECT COUNT(*) FROM money_movements WHERE business_date = ?) + " +
            "(SELECT COUNT(*) FROM stock_movements WHERE business_date = ?) AS total",
            businessDate, businessDate, businessDate, businessDate, businessDate,
            businessDate).Rows;
        return rows.Count > 0 && rows[0].GetInt64("total") > 0;
    }

    private bool HasLiveRangeEvents(string start, string end)
    {
        var rows = _db.Exec(
            "SELECT (SELECT COUNT(*) FROM production_runs WHERE business_date BETWEEN ? AND ?) + " +
            "(SELECT COUNT(*) FROM dispatch_load_outs WHERE business_date BETWEEN ? AND ?) + " +
            "(SELECT COUNT(*) FROM trip_settlements WHERE business_date BETWEEN ? AND ?) AS total",
            start, end, start, end, start, end).Rows;
        return rows.Count > 0 && rows[0].GetInt64("total") > 0;
    }

    private DayCloseReportResponse BuildFixtureDayReport(string businessDate, DayStateRow? state)
    {
        var fixture = new FixtureStore(_db, "close", _clock).GetDayClose(businessDate);
        var fixtureRow = FixtureDayRow(businessDate);
        var currency = fixtureRow?.GetString("currency") ?? ReadCurrency();
        var currencyLabel = CurrencyLabel(currency);
        var produced = fixtureRow?.GetInt64("produced_bags") ?? 0;
        var sold = fixtureRow?.GetInt64("sold_bags") ?? 0;
        var returned = fixtureRow?.GetInt64("returned_bags") ?? 0;
        var rejected = fixtureRow?.GetInt64("rejected_bags") ?? 0;
        var withRider = fixtureRow?.GetInt64("with_rider_bags") ?? 0;
        var undispatched = fixtureRow?.GetInt64("undispatched_bags") ?? 0;
        var cash = fixtureRow?.GetInt64("cash_minor") ?? 0;
        var momo = fixtureRow?.GetInt64("momo_confirmed_minor") ?? 0;
        var credit = fixtureRow?.GetInt64("credit_invoiced_minor") ?? 0;
        var unsold = fixtureRow?.GetInt64("unsold_value_minor") ?? 0;
        var accounted = fixtureRow?.GetInt64("accounted_minor") ?? 0;
        var variance = fixtureRow?.GetInt64("variance_minor") ?? 0;
        var valueLoaded = fixtureRow?.GetInt64("value_loaded_minor") ?? 0;
        var bagsRight = fixture is not null
            ? fixture.Bags.RightMinorOrQty
            : sold + returned + rejected + withRider + undispatched;
        var moneyRight = fixture is not null
            ? fixture.Money.RightMinorOrQty
            : accounted - variance;
        var bags = new CloseCheckResponse(
            "Bags · this day",
            produced,
            bagsRight,
            produced - bagsRight,
            produced == bagsRight,
            NumberDiff(produced - bagsRight),
            produced == bagsRight ? "Balanced" : $"Out by {Math.Abs(produced - bagsRight)} bags",
            new List<CloseTermResponse>
            {
                new("Sold to customers", "+", sold),
                new("Back in the depot", "+", returned),
                new("Rejected at the machine", "+", rejected),
                new("On the vehicles", "+", withRider),
                new("Still in the depot", "+", undispatched),
            });
        var money = new CloseCheckResponse(
            $"Money · {currencyLabel}",
            valueLoaded,
            moneyRight,
            valueLoaded - moneyRight,
            valueLoaded == moneyRight,
            SignedMoney(valueLoaded - moneyRight),
            valueLoaded == moneyRight ? "Balanced" : $"Out by {SignedMoney(valueLoaded - moneyRight)}",
            new List<CloseTermResponse>
            {
                new("Cash collected", "+", cash),
                new("MTN MoMo confirmed", "+", momo),
                new("On credit", "+", credit),
                new("Unsold stock returned", "+", unsold),
                new(VarianceReading.Name(variance), VarianceReading.Operator(variance),
                    VarianceReading.Amount(variance)),
            });
        var positions = new ClosePositionsResponse(
            fixtureRow?.GetInt64("in_stock_minor") ?? fixture?.Positions.InStockMinor ?? 0,
            fixtureRow?.GetInt64("in_cash_minor") ?? fixture?.Positions.InCashMinor ?? 0,
            fixtureRow?.GetInt64("in_debt_minor") ?? fixture?.Positions.InDebtMinor ?? 0,
            (fixtureRow?.GetInt64("in_stock_minor") ?? fixture?.Positions.InStockMinor ?? 0)
            + (fixtureRow?.GetInt64("in_cash_minor") ?? fixture?.Positions.InCashMinor ?? 0)
            + (fixtureRow?.GetInt64("in_debt_minor") ?? fixture?.Positions.InDebtMinor ?? 0),
            currency);
        var debtors = fixture?.Debtors ?? new List<DayCloseDebtor>();
        var debtorsRowsTotal = fixtureRow?.GetInt64("debtors_total_minor")
            ?? fixture?.DebtorsRowsTotalMinor ?? 0;
        var debtorsTie = debtorsRowsTotal == positions.InDebtMinor;
        var debtorsTieLabel = $"{Money(debtorsRowsTotal)} = {Money(positions.InDebtMinor)}";

        var openTrips = ReadOpenTrips(businessDate);
        var momoAwaiting = ReadMomoAwaiting(businessDate);
        var variancePending = ReadVariancesAwaiting(businessDate);
        var uninvoiced = ReadUninvoicedCredit(businessDate);
        var accepted = ReadAcceptedDifferences(businessDate);
        var acceptedTotal = accepted.Sum(row => row.DifferenceMinor);
        var cashBoxesTotal = fixtureRow?.GetInt64("cash_boxes_total") ?? 0;
        var cashBoxesCounted = fixtureRow?.GetInt64("cash_boxes_counted") ?? 0;
        var lastCounted = LastCashCountedAt(businessDate);
        var lastCountedLabel = string.IsNullOrWhiteSpace(lastCounted) ? null : TimeLabel(lastCounted);
        var routes = ReadRoutes(businessDate);
        var tripsTotal = routes.Trips;
        var tripsSettled = CountFixtureSettledTrips(businessDate);
        var recalledBack = ReadRecalledBack(businessDate);
        var runs = ReadRuns(businessDate);

        var blockers = new List<CloseBlockerResponse>();
        if (openTrips.Count > 0)
        {
            blockers.Add(new CloseBlockerResponse(
                "trips_not_settled", "Trips not settled", string.Join(" · ", openTrips)));
        }
        if (momoAwaiting.Count > 0)
        {
            blockers.Add(new CloseBlockerResponse(
                "momo_awaiting_confirmation", "MoMo awaiting confirmation",
                string.Join(" · ", momoAwaiting)));
        }
        if (variancePending.Count > 0)
        {
            blockers.Add(new CloseBlockerResponse(
                "variances_awaiting_approval", "Variances awaiting approval",
                string.Join(" · ", variancePending)));
        }
        if (uninvoiced.Count > 0)
        {
            blockers.Add(new CloseBlockerResponse(
                "uninvoiced_credit_sales", "Uninvoiced credit sales",
                string.Join(" · ", uninvoiced)));
        }
        if (cashBoxesTotal > 0 && cashBoxesCounted < cashBoxesTotal)
        {
            blockers.Add(new CloseBlockerResponse(
                "cash_box_uncounted", "Cash box counted",
                $"{cashBoxesCounted} of {cashBoxesTotal}"));
        }
        if (!debtorsTie)
        {
            blockers.Add(new CloseBlockerResponse(
                "debtors_tie_mismatch", "Debtors list vs in debt", debtorsTieLabel));
        }
        if (fixture is not null)
        {
            foreach (var blocker in fixture.Blockers)
            {
                blockers.Add(new CloseBlockerResponse(blocker.Code, blocker.Label, blocker.Detail));
            }
        }

        var rows = new List<CloseCheckRowResponse>
        {
            Row("trips_not_settled", "Trips not settled",
                openTrips.Count == 0 ? "none" : string.Join(" · ", openTrips),
                openTrips.Count == 0),
            Row("momo_awaiting_confirmation", "MoMo awaiting confirmation",
                momoAwaiting.Count == 0 ? "none" : string.Join(" · ", momoAwaiting),
                momoAwaiting.Count == 0),
            Row("variances_awaiting_approval", "Variances awaiting approval",
                variancePending.Count == 0 ? "none" : string.Join(" · ", variancePending),
                variancePending.Count == 0),
            Row("uninvoiced_credit_sales", "Uninvoiced credit sales",
                uninvoiced.Count == 0 ? "none" : string.Join(" · ", uninvoiced),
                uninvoiced.Count == 0),
            Row("debtors_tie", "Debtors list vs in debt", debtorsTieLabel, debtorsTie),
            Row("cash_box_counted", "Cash box counted",
                $"{cashBoxesCounted} of {cashBoxesTotal}" +
                (lastCountedLabel is null ? string.Empty : $" · {lastCountedLabel}"),
                cashBoxesTotal == 0 || cashBoxesCounted >= cashBoxesTotal),
            new("accepted_differences", "Counted differences · accepted",
                accepted.Count == 0
                    ? "none"
                    : $"{SignedMoney(acceptedTotal)} · {accepted[0].AcceptedBy}",
                "foreground", true),
        };
        if (fixture is not null)
        {
            foreach (var blocker in fixture.Blockers)
            {
                rows.Add(new CloseCheckRowResponse(
                    blocker.Code, blocker.Label, blocker.Detail, "warning", false));
            }
        }

        var isBalanced = bags.Balanced && money.Balanced;
        var time = TimeLabel(_clock().ToString("O"));
        string status;
        string statusLabel;
        string statusBar;
        if (!isBalanced)
        {
            status = "unbalanced";
            statusLabel = $"Unbalanced {time} · not yet closed";
            statusBar = "Unbalanced";
        }
        else if (blockers.Count > 0)
        {
            status = "blocked";
            var shortBlock = BlockerShort(blockers[0]);
            statusLabel = $"Blocked {time} · {shortBlock} open";
            statusBar = $"Blocked · {shortBlock} open";
        }
        else
        {
            status = "balanced";
            statusLabel = $"Balanced {time} · not yet closed";
            statusBar = "Balanced";
        }

        var reopens = ReadDayReopens(businessDate);
        var gross = fixtureRow?.GetInt64("gross_minor") ?? 0;
        var net = fixtureRow?.GetInt64("net_minor") ?? 0;
        var answer = new DayCloseReportResponse(
            businessDate,
            DateLabel(businessDate),
            DayPeriodLabel(businessDate),
            Basis,
            currency,
            status,
            statusLabel,
            statusBar,
            "Production · stock · cash · debt",
            bags,
            money,
            positions,
            debtorsRowsTotal,
            debtorsTieLabel,
            debtorsTie,
            debtors,
            blockers,
            rows,
            accepted,
            acceptedTotal,
            routes,
            tripsSettled,
            tripsTotal,
            runs,
            runs.Count == 0
                ? "none"
                : string.Join(" / ", runs.Select(run => Money((long)Math.Round(
                    run.CostPerGoodBagMinor, MidpointRounding.AwayFromZero)))),
            runs.Count == 0
                ? "no batches"
                : $"{string.Join(" / ", runs.Select(run => run.Batch))}, per batch, {currencyLabel}",
            0,
            (int)produced,
            (int)(fixtureRow?.GetInt64("closing_depot_bags") ?? fixture?.ClosingDepotBags ?? 0),
            (int)recalledBack,
            gross,
            net,
            $"{Money(gross)} → {Money(net)}",
            variance == 0
                ? "Variance · none"
                : variance < 0
                    ? $"Variance · {Money(-variance)} short"
                    : $"Variance · {Money(variance)} over",
            (int)cashBoxesTotal,
            (int)cashBoxesCounted,
            lastCounted,
            lastCountedLabel,
            isBalanced,
            isBalanced && blockers.Count == 0
                && (state is null || !string.Equals(state.Status, "closed", StringComparison.OrdinalIgnoreCase)),
            null,
            null,
            null,
            null,
            state?.ReopenedBy,
            state?.ReopenedAt,
            state?.ReopenReason,
            state?.Attempt ?? 0,
            reopens,
            MappingVersion,
            ComputeDocumentsRead(businessDate));
        return answer;
    }

    private DayCloseReportResponse BuildLiveDayReport(string businessDate, DayStateRow? state)
    {
        var currency = ReadLiveCurrency();
        var currencyLabel = CurrencyLabel(currency);
        var runRows = _db.Exec(
            "SELECT r.run_no, r.batch_code, r.bags_produced, r.bags_rejected, " +
            "COALESCE(SUM(c.amount_minor), 0) AS cost_minor " +
            "FROM production_runs r " +
            "LEFT JOIN production_run_cost_lines c ON c.run_no = r.run_no COLLATE NOCASE " +
            "WHERE r.business_date = ? " +
            "GROUP BY r.run_no, r.batch_code, r.bags_produced, r.bags_rejected " +
            "ORDER BY r.run_no COLLATE NOCASE",
            businessDate).Rows;
        var produced = runRows.Sum(row => row.GetInt64("bags_produced"));
        var rejected = runRows.Sum(row => row.GetInt64("bags_rejected"));
        var runs = new List<CloseRunResponse>();
        foreach (var row in runRows)
        {
            var good = row.GetInt64("bags_produced") - row.GetInt64("bags_rejected");
            var cost = row.GetInt64("cost_minor");
            var perGood = good > 0 ? (double)cost / good : 0d;
            runs.Add(new CloseRunResponse(
                row.GetString("run_no"),
                row.GetString("batch_code"),
                good,
                cost,
                perGood,
                Money((long)Math.Round(perGood, MidpointRounding.AwayFromZero))));
        }

        var settlementRow = _db.Exec(
            "SELECT COUNT(*) AS trips, COALESCE(SUM(loaded_bags), 0) AS loaded, " +
            "COALESCE(SUM(sold_bags), 0) AS sold, COALESCE(SUM(returned_bags), 0) AS returned, " +
            "COALESCE(SUM(value_loaded_minor), 0) AS value_loaded, " +
            "COALESCE(SUM(cash_minor), 0) AS cash, COALESCE(SUM(momo_minor), 0) AS momo, " +
            "COALESCE(SUM(credit_minor), 0) AS credit, COALESCE(SUM(unsold_minor), 0) AS unsold, " +
            "COALESCE(SUM(accounted_minor), 0) AS accounted, " +
            "COALESCE(SUM(variance_minor), 0) AS variance " +
            "FROM trip_settlements WHERE business_date = ?",
            businessDate).Rows[0];
        var loadOutRow = _db.Exec(
            "SELECT COUNT(*) AS trips, " +
            "COUNT(DISTINCT CASE WHEN TRIM(COALESCE(s.vehicle_plate, '')) <> '' " +
            "THEN s.vehicle_plate END) AS vehicles, " +
            "COALESCE(SUM(l.planned_bags), 0) AS loaded, " +
            "COALESCE(SUM(l.total_value_minor), 0) AS value_loaded " +
            "FROM dispatch_load_outs l " +
            "LEFT JOIN dispatch_trip_snapshots s ON s.trip_no = l.trip_no COLLATE NOCASE " +
            "WHERE l.business_date = ? AND l.status = 'loaded'",
            businessDate).Rows[0];
        var loadOutTrips = loadOutRow.GetInt64("trips");
        var settlementTrips = settlementRow.GetInt64("trips");
        var settled = settlementRow.GetInt64("sold");
        var returned = settlementRow.GetInt64("returned");
        var cash = settlementRow.GetInt64("cash");
        var momo = settlementRow.GetInt64("momo");
        var credit = settlementRow.GetInt64("credit");
        var unsold = settlementRow.GetInt64("unsold");
        var accounted = settlementRow.GetInt64("accounted");
        var variance = settlementRow.GetInt64("variance");
        var valueLoaded = loadOutTrips > 0
            ? loadOutRow.GetInt64("value_loaded")
            : settlementRow.GetInt64("value_loaded");

        var openTripRows = _db.Exec(
            "SELECT l.trip_no, COALESCE((SELECT SUM(b.bags) FROM dispatch_load_out_batches b " +
            "WHERE b.trip_no = l.trip_no COLLATE NOCASE), l.planned_bags) AS bags " +
            "FROM dispatch_load_outs l " +
            "LEFT JOIN trip_settlements s ON s.trip_no = l.trip_no COLLATE NOCASE " +
            "WHERE l.business_date = ? AND l.status = 'loaded' AND s.trip_no IS NULL " +
            "ORDER BY l.trip_no COLLATE NOCASE",
            businessDate).Rows;
        var openTrips = openTripRows.Select(row => row.GetString("trip_no")).ToList();
        var withRider = openTripRows.Sum(row => row.GetInt64("bags"));
        var undispatchedRaw = produced - rejected - settled - returned - withRider;
        var undispatched = Math.Max(0, undispatchedRaw);
        var bagsRight = settled + returned + rejected + withRider + undispatched;

        var bags = new CloseCheckResponse(
            "Bags · this day",
            produced,
            bagsRight,
            produced - bagsRight,
            produced == bagsRight,
            NumberDiff(produced - bagsRight),
            produced == bagsRight ? "Balanced" : $"Out by {Math.Abs(produced - bagsRight)} bags",
            new List<CloseTermResponse>
            {
                new("Sold to customers", "+", settled),
                new("Back in the depot", "+", returned),
                new("Rejected at the machine", "+", rejected),
                new("On the vehicles", "+", withRider),
                new("Still in the depot", "+", undispatched),
            });

        var moneyRight = accounted - variance;
        var money = new CloseCheckResponse(
            $"Money · {currencyLabel}",
            valueLoaded,
            moneyRight,
            valueLoaded - moneyRight,
            valueLoaded == moneyRight,
            SignedMoney(valueLoaded - moneyRight),
            valueLoaded == moneyRight ? "Balanced" : $"Out by {SignedMoney(valueLoaded - moneyRight)}",
            new List<CloseTermResponse>
            {
                new("Cash collected", "+", cash),
                new("MTN MoMo confirmed", "+", momo),
                new("On credit", "+", credit),
                new("Unsold stock returned", "+", unsold),
                new(VarianceReading.Name(variance), VarianceReading.Operator(variance),
                    VarianceReading.Amount(variance)),
            });

        var stock = new StockStore(_db, _clock).GetPosition(businessDate);
        var cashBook = new CashBookStore(_db, _clock).GetCashBook(businessDate);
        var debtorsView = new ReceivablesStore(_db, _clock).GetDebtors(businessDate, null, null);
        var inStock = stock.Totals.ValueMinor;
        var inCash = cashBook.Totals.ClosingMinor;
        var inDebt = debtorsView.TotalOwedMinor;
        var positions = new ClosePositionsResponse(
            inStock, inCash, inDebt, inStock + inCash + inDebt, currency);
        var debtors = debtorsView.Rows
            .Select(row => new DayCloseDebtor(
                row.CustomerName,
                currency,
                row.CurrentMinor,
                row.Days1To30Minor,
                row.Days31To60Minor,
                row.Days61To90Minor,
                row.Over90Minor,
                row.BalanceMinor,
                row.OldestDueDate ?? string.Empty,
                row.LimitMinor,
                row.AvailableMinor,
                "—",
                "Customer"))
            .ToList();
        var debtorsRowsTotal = debtorsView.TotalOwedMinor;
        var debtorsTie = debtorsView.TotalOwedMinor == inDebt;
        var debtorsTieLabel = $"{Money(debtorsRowsTotal)} = {Money(inDebt)}";

        var momoAwaiting = ReadLiveMomoAwaiting(businessDate);
        var variancePending = ReadLiveVariancesAwaiting(businessDate);
        var uninvoiced = ReadLiveUninvoicedCredit(businessDate);
        var accepted = ReadAcceptedDifferences(businessDate);
        var acceptedTotal = accepted.Sum(row => row.DifferenceMinor);
        var cashRows = cashBook.Accounts
            .Where(row => string.Equals(row.AccountKind, "cash", StringComparison.OrdinalIgnoreCase))
            .ToList();
        var cashBoxesTotal = cashRows.Count;
        var cashBoxesCounted = cashRows.Count(row => row.ConfirmedMinor is not null);
        var lastCounted = LastCashCountedAt(businessDate);
        var lastCountedLabel = string.IsNullOrWhiteSpace(lastCounted) ? null : TimeLabel(lastCounted);

        var stopsPlanned = (int)_db.Exec(
            "SELECT COUNT(*) AS total FROM dispatch_load_out_stops st " +
            "JOIN dispatch_load_outs l ON l.trip_no = st.trip_no COLLATE NOCASE " +
            "WHERE l.business_date = ? AND l.status = 'loaded'",
            businessDate).Rows[0].GetInt64("total");
        var stopsServed = (int)_db.Exec(
            "SELECT COUNT(*) AS total FROM trip_settlement_stops st " +
            "JOIN trip_settlements t ON t.trip_no = st.trip_no COLLATE NOCASE " +
            "WHERE t.business_date = ? AND st.delivered_bags > 0",
            businessDate).Rows[0].GetInt64("total");
        var stopsSkipped = (int)_db.Exec(
            "SELECT COUNT(*) AS total FROM trip_settlement_stops st " +
            "JOIN trip_settlements t ON t.trip_no = st.trip_no COLLATE NOCASE " +
            "WHERE t.business_date = ? AND st.outcome = 'skipped'",
            businessDate).Rows[0].GetInt64("total");
        var loadOutVehicles = (int)loadOutRow.GetInt64("vehicles");
        var routes = new CloseRoutesResponse(
            (int)(loadOutTrips > 0 ? loadOutTrips : settlementTrips),
            loadOutTrips > 0 ? loadOutVehicles : 0,
            stopsPlanned,
            stopsServed,
            stopsSkipped,
            (int)(loadOutTrips > 0
                ? loadOutRow.GetInt64("loaded")
                : settlementRow.GetInt64("loaded")),
            (int)settled,
            (int)returned);
        var tripsTotal = routes.Trips;
        var tripsSettled = (int)settlementTrips;
        var recalledBack = ReadRecalledBack(businessDate);
        var recallBlockers = ReadLiveRecallCreditBlockers(businessDate);
        var closingDepotBags = (int)Math.Max(0, stock.Custody.DepotBags - withRider);

        var blockers = new List<CloseBlockerResponse>();
        if (openTrips.Count > 0)
        {
            blockers.Add(new CloseBlockerResponse(
                "trips_not_settled", "Trips not settled", string.Join(" · ", openTrips)));
        }
        if (momoAwaiting.Count > 0)
        {
            blockers.Add(new CloseBlockerResponse(
                "momo_awaiting_confirmation", "MoMo awaiting confirmation",
                string.Join(" · ", momoAwaiting)));
        }
        if (variancePending.Count > 0)
        {
            blockers.Add(new CloseBlockerResponse(
                "variances_awaiting_approval", "Variances awaiting approval",
                string.Join(" · ", variancePending)));
        }
        if (uninvoiced.Count > 0)
        {
            blockers.Add(new CloseBlockerResponse(
                "uninvoiced_credit_sales", "Uninvoiced credit sales",
                string.Join(" · ", uninvoiced)));
        }
        if (cashBoxesTotal > 0 && cashBoxesCounted < cashBoxesTotal)
        {
            blockers.Add(new CloseBlockerResponse(
                "cash_box_uncounted", "Cash box counted",
                $"{cashBoxesCounted} of {cashBoxesTotal}"));
        }
        if (!debtorsTie)
        {
            blockers.Add(new CloseBlockerResponse(
                "debtors_tie_mismatch", "Debtors list vs in debt", debtorsTieLabel));
        }
        foreach (var blocker in recallBlockers)
        {
            blockers.Add(blocker);
        }

        var rows = new List<CloseCheckRowResponse>
        {
            Row("trips_not_settled", "Trips not settled",
                openTrips.Count == 0 ? "none" : string.Join(" · ", openTrips),
                openTrips.Count == 0),
            Row("momo_awaiting_confirmation", "MoMo awaiting confirmation",
                momoAwaiting.Count == 0 ? "none" : string.Join(" · ", momoAwaiting),
                momoAwaiting.Count == 0),
            Row("variances_awaiting_approval", "Variances awaiting approval",
                variancePending.Count == 0 ? "none" : string.Join(" · ", variancePending),
                variancePending.Count == 0),
            Row("uninvoiced_credit_sales", "Uninvoiced credit sales",
                uninvoiced.Count == 0 ? "none" : string.Join(" · ", uninvoiced),
                uninvoiced.Count == 0),
            Row("debtors_tie", "Debtors list vs in debt", debtorsTieLabel, debtorsTie),
            Row("cash_box_counted", "Cash box counted",
                $"{cashBoxesCounted} of {cashBoxesTotal}" +
                (lastCountedLabel is null ? string.Empty : $" · {lastCountedLabel}"),
                cashBoxesTotal == 0 || cashBoxesCounted >= cashBoxesTotal),
            new("accepted_differences", "Counted differences · accepted",
                accepted.Count == 0
                    ? "none"
                    : $"{SignedMoney(acceptedTotal)} · {accepted[0].AcceptedBy}",
                "foreground", true),
        };
        foreach (var blocker in recallBlockers)
        {
            rows.Add(new CloseCheckRowResponse(
                blocker.Code, blocker.Label, blocker.Detail, "warning", false));
        }

        var isBalanced = bags.Balanced && money.Balanced;
        var time = TimeLabel(_clock().ToString("O"));
        string status;
        string statusLabel;
        string statusBar;
        if (!isBalanced)
        {
            status = "unbalanced";
            statusLabel = $"Unbalanced {time} · not yet closed";
            statusBar = "Unbalanced";
        }
        else if (blockers.Count > 0)
        {
            status = "blocked";
            var shortBlock = BlockerShort(blockers[0]);
            statusLabel = $"Blocked {time} · {shortBlock} open";
            statusBar = $"Blocked · {shortBlock} open";
        }
        else
        {
            status = "balanced";
            statusLabel = $"Balanced {time} · not yet closed";
            statusBar = "Balanced";
        }

        var revenueRow = _db.Exec(
            "SELECT COALESCE(SUM(total_minor - tax_minor), 0) AS total " +
            "FROM sale_documents WHERE business_date = ? AND status = 'posted' " +
            "AND doc_type IN ('sale_receipt', 'invoice')",
            businessDate).Rows[0];
        var creditNoteRow = _db.Exec(
            "SELECT COALESCE(SUM(total_minor - tax_minor), 0) AS total " +
            "FROM credit_notes WHERE business_date = ?",
            businessDate).Rows[0];
        var cogsRow = _db.Exec(
            "SELECT COALESCE(SUM(b.quantity * b.unit_cost_minor), 0) AS total " +
            "FROM sale_document_batches b " +
            "JOIN sale_documents d ON d.doc_no = b.doc_no COLLATE NOCASE " +
            "WHERE d.business_date = ? AND d.status = 'posted' " +
            "AND d.doc_type IN ('sale_receipt', 'invoice')",
            businessDate).Rows[0];
        var revenue = revenueRow.GetInt64("total") - creditNoteRow.GetInt64("total");
        var cogs = cogsRow.GetInt64("total");
        var gross = revenue - cogs;
        var net = gross + variance;
        var reopens = ReadDayReopens(businessDate);
        var answer = new DayCloseReportResponse(
            businessDate,
            DateLabel(businessDate),
            DayPeriodLabel(businessDate),
            Basis,
            currency,
            status,
            statusLabel,
            statusBar,
            "Production · stock · cash · debt",
            bags,
            money,
            positions,
            debtorsRowsTotal,
            debtorsTieLabel,
            debtorsTie,
            debtors,
            blockers,
            rows,
            accepted,
            acceptedTotal,
            routes,
            tripsSettled,
            tripsTotal,
            runs,
            runs.Count == 0
                ? "none"
                : string.Join(" / ", runs.Select(run => Money((long)Math.Round(
                    run.CostPerGoodBagMinor, MidpointRounding.AwayFromZero)))),
            runs.Count == 0
                ? "no batches"
                : $"{string.Join(" / ", runs.Select(run => run.Batch))}, per batch, {currencyLabel}",
            0,
            (int)produced,
            closingDepotBags,
            (int)recalledBack,
            gross,
            net,
            $"{Money(gross)} → {Money(net)}",
            variance == 0
                ? "Variance · none"
                : variance < 0
                    ? $"Variance · {Money(-variance)} short"
                    : $"Variance · {Money(variance)} over",
            cashBoxesTotal,
            cashBoxesCounted,
            lastCounted,
            lastCountedLabel,
            isBalanced,
            isBalanced && blockers.Count == 0
                && (state is null || !string.Equals(state.Status, "closed", StringComparison.OrdinalIgnoreCase)),
            null,
            null,
            null,
            null,
            state?.ReopenedBy,
            state?.ReopenedAt,
            state?.ReopenReason,
            state?.Attempt ?? 0,
            reopens,
            MappingVersion,
            ComputeDocumentsRead(businessDate));
        return answer;
    }

    // ------------------------------------------------------------- period close

    public PeriodCloseResponse GetPeriodClose(string? month)
    {
        EnsureReady();
        var (periodKey, start, end) = ResolveMonth(month, "Period close · month invalid");
        var daysInMonth = DateOnly.ParseExact(end, "yyyy-MM-dd", CultureInfo.InvariantCulture).Day;
        var daysClosed = 0;
        foreach (var row in _db.Exec(
                     "SELECT business_date FROM day_closes WHERE business_date BETWEEN ? AND ? " +
                     "AND status = 'closed'", start, end).Rows)
        {
            daysClosed++;
        }
        var fixtureRows = IsFixtureMode() && !HasLiveRangeEvents(start, end)
            ? ReadFixtureMonth(start, end)
            : new List<TenantSqlRow>();
        var tripsTotal = 0;
        var tripsSettled = 0;
        var inDebt = 0L;
        var currency = "GHS";
        foreach (var row in fixtureRows)
        {
            tripsTotal += (int)row.GetInt64("trip_count");
            tripsSettled += (int)row.GetInt64("trip_settled");
            inDebt += row.GetInt64("in_debt_minor");
            currency = row.GetString("currency");
        }
        if (fixtureRows.Count == 0)
        {
            tripsTotal = (int)_db.Exec(
                "SELECT COUNT(*) AS total FROM dispatch_load_outs " +
                "WHERE business_date BETWEEN ? AND ? AND status = 'loaded'",
                start, end).Rows[0].GetInt64("total");
            tripsSettled = (int)_db.Exec(
                "SELECT COUNT(*) AS total FROM trip_settlements " +
                "WHERE business_date BETWEEN ? AND ?", start, end).Rows[0].GetInt64("total");
            inDebt = new ReceivablesStore(_db, _clock).GetDebtors(end, null, null).TotalOwedMinor;
            currency = ReadLiveCurrency();
        }
        var walletRows = _db.Exec(
            "SELECT COUNT(*) AS total FROM money_accounts WHERE kind <> 'bank'").Rows;
        var walletsTotal = walletRows.Count == 0 ? 0 : (int)walletRows[0].GetInt64("total");
        var walletsReconciled = 0;
        foreach (var row in _db.Exec(
                     "SELECT COUNT(DISTINCT r.account_code) AS counted " +
                     "FROM money_reconciliations r JOIN money_accounts a " +
                     "ON a.code = r.account_code COLLATE NOCASE " +
                     "WHERE a.kind <> 'bank' AND r.period_start <= ? AND r.period_end >= ?",
                     end, start).Rows)
        {
            walletsReconciled = (int)row.GetInt64("counted");
        }
        var gap = _db.Exec(
            "SELECT COALESCE(SUM(ABS(COALESCE(difference_minor, 0))), 0) AS gap " +
            "FROM money_reconciliations WHERE period_start <= ? AND period_end >= ?",
            end, start).Rows[0].GetInt64("gap");
        var returnsTotal = 1;
        var returnsFiled = _db.Exec(
            "SELECT COUNT(*) AS filed FROM tax_filings WHERE period_key = ? COLLATE NOCASE",
            periodKey).Rows[0].GetInt64("filed") > 0 ? 1 : 0;
        var unbilled = ReadUnbilled(end);
        var debtors = new ReceivablesStore(_db, _clock).GetDebtors(end, null, null).TotalOwedMinor;
        var trialBalance = new ReportingStore(_db, _clock).GetTrialBalance(null, periodKey);
        var trialDebit = trialBalance.TotalDebitsMinor;
        var trialCredit = trialBalance.TotalCreditsMinor;
        var trialDiff = trialBalance.DifferenceMinor;

        var blockers = new List<PeriodBlockerResponse>
        {
            PeriodRow("days_closed", "Days closed",
                daysClosed == daysInMonth
                    ? $"{daysClosed} of {daysInMonth} · the month is locked"
                    : $"{daysClosed} of {daysInMonth} · {daysInMonth - daysClosed} remaining",
                daysClosed >= daysInMonth),
            PeriodRow("wallets_reconciled", "Wallets reconciled",
                $"{walletsReconciled} of {walletsTotal} · {Math.Max(0, walletsTotal - walletsReconciled)} open",
                walletsReconciled >= walletsTotal),
            PeriodRow("tax_return_drafted", "Tax return drafted",
                returnsFiled > 0 ? "filed" : "no · period open",
                returnsFiled > 0),
            PeriodRow("trips_settled", "Trips settled",
                tripsSettled == tripsTotal ? "none open" : $"{tripsTotal - tripsSettled} open",
                tripsSettled == tripsTotal),
            PeriodRow("unbilled_purchases", "Unbilled purchases",
                Money(unbilled), unbilled == 0),
            PeriodRow("trial_balance_difference", "Trial balance difference",
                $"{Money(trialDebit)} = {Money(trialCredit)}", trialDiff == 0),
            PeriodRow("debtors_list", "Debtors list vs in debt",
                $"{Money(debtors)} = {Money(inDebt)}", debtors == inDebt),
        };
        var snapshot = ReadPeriodSnapshot(periodKey);
        var reopens = ReadPeriodReopens(periodKey);
        var blocking = blockers.Any(row => !row.Clear);
        var canClose = !blocking && (snapshot is null ||
            !string.Equals(snapshot.Status, "closed", StringComparison.OrdinalIgnoreCase));
        string status;
        string statusLabel;
        string statusChip;
        if (snapshot is not null && string.Equals(snapshot.Status, "closed", StringComparison.OrdinalIgnoreCase))
        {
            status = "closed";
            statusLabel = $"Closed · {snapshot.ClosedAtLabel}";
            statusChip = $"Closed · {snapshot.ClosedAtLabel}";
        }
        else if (snapshot is not null && string.Equals(snapshot.Status, "reopened", StringComparison.OrdinalIgnoreCase))
        {
            status = "reopened";
            statusLabel = "Reopened · correction in progress";
            statusChip = $"Reopened · {reopens.Count} reopen(s)";
        }
        else if (canClose)
        {
            status = "ready";
            statusLabel = "Ready · every object reconciled";
            statusChip = "Ready · every object reconciled";
        }
        else
        {
            status = "open";
            statusLabel = daysInMonth - daysClosed > 0
                ? $"Open · {daysInMonth - daysClosed} days left"
                : "Open · blockers remain";
            statusChip = $"Open · {daysClosed} of {daysInMonth} days";
        }
        var documents = ReadPeriodDocuments(start, end);
        return new PeriodCloseResponse(
            periodKey,
            start,
            end,
            DateOnly.ParseExact(start, "yyyy-MM-dd", CultureInfo.InvariantCulture)
                .ToString("MMMM yyyy", CultureInfo.InvariantCulture),
            PeriodLabel(start, end),
            Basis,
            snapshot?.Currency ?? currency,
            status,
            statusLabel,
            statusChip,
            daysClosed,
            daysInMonth,
            daysInMonth - daysClosed,
            tripsSettled,
            tripsTotal,
            walletsReconciled,
            walletsTotal,
            gap,
            gap == 0 ? "0.00 counted difference" : $"{Money(gap)} counted difference",
            returnsFiled,
            returnsTotal,
            blockers,
            canClose,
            snapshot?.ClosedBy,
            snapshot?.ClosedAt,
            snapshot?.ClosedAtLabel,
            snapshot?.ReopenedBy,
            snapshot?.ReopenedAt,
            snapshot?.ReopenReason,
            snapshot?.Revision ?? (reopens.Count + 1),
            snapshot?.MappingVersion ?? MappingVersion,
            snapshot?.DebitMinor ?? trialDebit,
            snapshot?.CreditMinor ?? trialCredit,
            snapshot?.DifferenceMinor ?? trialDiff,
            snapshot?.ReceivablesMinor ?? inDebt,
            snapshot is not null && snapshot.Documents.Count > 0 ? snapshot.Documents : documents,
            documents.Count,
            reopens);
    }

    public PeriodCloseListResponse ListPeriods()
    {
        EnsureReady();
        var items = new List<PeriodCloseResponse>();
        foreach (var row in _db.Exec(
                     "SELECT period_key FROM period_snapshots ORDER BY period_start DESC").Rows)
        {
            items.Add(GetPeriodClose(row.GetString("period_key")));
        }
        return new PeriodCloseListResponse(items, items.Count);
    }

    public PeriodCloseResponse ClosePeriod(string? month, string? actor)
    {
        EnsureReady();
        var (periodKey, start, end) = ResolveMonth(month, "Period close · month invalid");
        var actorName = RequireActor(actor, "Period close · actor required");
        var report = GetPeriodClose(periodKey);
        if (string.Equals(report.Status, "closed", StringComparison.OrdinalIgnoreCase))
        {
            throw new ConfigurationRefusalException(409, "Period close · already closed");
        }
        if (report.Blockers.Any(row => !row.Clear))
        {
            throw new ConfigurationRefusalException(409, "Period close · blocked");
        }
        if (report.DifferenceMinor != 0)
        {
            throw new ConfigurationRefusalException(409, "Period close · not balanced");
        }
        var now = _clock();
        var at = now.ToString("O");
        var reopens = ReadPeriodReopens(periodKey);
        var revision = reopens.Count + 1;
        var documentsJson = JsonSerializer.Serialize(report.Documents,
            CloseJsonContext.Default.ListPeriodDocumentCountResponse);
        var blockersJson = JsonSerializer.Serialize(report.Blockers,
            CloseJsonContext.Default.ListPeriodBlockerResponse);
        var existing = _db.Exec(
            "SELECT period_key FROM period_snapshots WHERE period_key = ? COLLATE NOCASE",
            periodKey).Rows.Count > 0;
        if (existing)
        {
            _db.Exec(
                "UPDATE period_snapshots SET status = 'closed', revision = ?, mapping_version = ?, " +
                "currency = ?, debit_minor = ?, credit_minor = ?, difference_minor = ?, " +
                "receivables_minor = ?, documents_json = ?, blockers_json = ?, closed_by = ?, " +
                "closed_at = ?, reopened_by = NULL, reopened_at = NULL, reopen_reason = NULL, " +
                "updated_at = ? WHERE period_key = ?",
                revision,
                MappingVersion,
                report.Currency,
                report.DebitMinor,
                report.CreditMinor,
                report.DifferenceMinor,
                report.ReceivablesMinor,
                documentsJson,
                blockersJson,
                actorName,
                at,
                at,
                periodKey);
        }
        else
        {
            _db.Exec(
                "INSERT INTO period_snapshots(" +
                "period_key, period_start, period_end, status, revision, mapping_version, currency, " +
                "debit_minor, credit_minor, difference_minor, receivables_minor, documents_json, " +
                "blockers_json, closed_by, closed_at, reopened_by, reopened_at, reopen_reason, " +
                "created_at, updated_at) VALUES (?, ?, ?, 'closed', ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, " +
                "NULL, NULL, NULL, ?, ?)",
                periodKey,
                start,
                end,
                revision,
                MappingVersion,
                report.Currency,
                report.DebitMinor,
                report.CreditMinor,
                report.DifferenceMinor,
                report.ReceivablesMinor,
                documentsJson,
                blockersJson,
                actorName,
                at,
                at,
                at);
        }
        new AuditTrailStore(_db, _clock).Append(
            actorName,
            $"Period close {report.MonthLabel}",
            "Closed",
            $"Revision {revision} · mapping {MappingVersion}",
            periodKey,
            "period_close");
        return GetPeriodClose(periodKey);
    }

    public PeriodCloseResponse ReopenPeriod(string? month, string? reason, string? actor)
    {
        EnsureReady();
        var (periodKey, _, _) = ResolveMonth(month, "Period close · month invalid");
        var actorName = RequireActor(actor, "Period close · actor required");
        var text = RequireReason(reason, "Period close · reason required", "Period close · reason too long");
        var snapshot = ReadPeriodSnapshot(periodKey);
        if (snapshot is null || !string.Equals(snapshot.Status, "closed", StringComparison.OrdinalIgnoreCase))
        {
            throw new ConfigurationRefusalException(409, "Period close · not closed");
        }
        var now = _clock().ToString("O");
        _db.Exec(
            "UPDATE period_snapshots SET status = 'reopened', reopened_by = ?, reopened_at = ?, " +
            "reopen_reason = ?, updated_at = ? WHERE period_key = ?",
            actorName,
            now,
            text,
            now,
            periodKey);
        _db.Exec(
            "INSERT INTO period_reopens(period_key, reason, reopened_by, reopened_at, created_at) " +
            "VALUES (?, ?, ?, ?, ?)",
            periodKey,
            text,
            actorName,
            now,
            now);
        new AuditTrailStore(_db, _clock).Append(
            actorName,
            $"Period close {PeriodMonthLabel(periodKey)}",
            "Reopened",
            text,
            periodKey,
            "period_reopen");
        return GetPeriodClose(periodKey);
    }

    // ------------------------------------------------------------- signatures

    public ReportSignaturesResponse GetReportSignatures(string? kind, string? date, string? month)
    {
        EnsureReady();
        var (reportKind, start, end, periodLabel) = ResolveSignaturePeriod(kind, date, month);
        var state = FindClosedReport(reportKind, start, end);
        if (state is null)
        {
            return new ReportSignaturesResponse(
                reportKind, start, end, periodLabel, 0, "open", "Open · not closed",
                false, false, null, null, new List<ReportSignatureRowResponse>());
        }
        return ReadSignatures(reportKind, start, end, periodLabel, state.Value.Revision,
            state.Value.StatusLabel);
    }

    public ReportSignaturesResponse PrepareReportSignature(string? kind, string? date, string? month,
        string? actor)
    {
        EnsureReady();
        var actorName = RequireActor(actor, "Report signature · actor required");
        var (reportKind, start, end, periodLabel) = ResolveSignaturePeriod(kind, date, month);
        var state = FindClosedReport(reportKind, start, end)
            ?? throw new ConfigurationRefusalException(409, "Report signature · not closed");
        var current = ReadSignatures(reportKind, start, end, periodLabel, state.Revision, state.StatusLabel);
        if (current.Prepared is not null)
        {
            return current;
        }
        var now = _clock().ToString("O");
        var signatureNo = NextSignatureNo();
        _db.Exec(
            "INSERT INTO report_signatures(" +
            "signature_no, report_kind, period_start, period_end, revision, role, actor, " +
            "signed_at, created_at) VALUES (?, ?, ?, ?, ?, 'prepared', ?, ?, ?)",
            signatureNo,
            reportKind,
            start,
            end,
            state.Revision,
            actorName,
            now,
            now);
        new AuditTrailStore(_db, _clock).Append(
            actorName,
            $"{(reportKind == "day_close_pack" ? "Day-close pack" : "Trial balance")} {periodLabel}",
            "Prepared",
            $"Revision {state.Revision}",
            start,
            "report_signature");
        return ReadSignatures(reportKind, start, end, periodLabel, state.Revision, state.StatusLabel);
    }

    public ReportSignaturesResponse ApproveReportSignature(string? kind, string? date, string? month,
        string? actor)
    {
        EnsureReady();
        var actorName = RequireActor(actor, "Report signature · actor required");
        var (reportKind, start, end, periodLabel) = ResolveSignaturePeriod(kind, date, month);
        var state = FindClosedReport(reportKind, start, end)
            ?? throw new ConfigurationRefusalException(409, "Report signature · not closed");
        var current = ReadSignatures(reportKind, start, end, periodLabel, state.Revision, state.StatusLabel);
        if (current.Approved is not null)
        {
            return current;
        }
        if (current.Prepared is null)
        {
            throw new ConfigurationRefusalException(409, "Report signature · not prepared");
        }
        if (string.Equals(current.Prepared.Actor, actorName, StringComparison.OrdinalIgnoreCase))
        {
            throw new ConfigurationRefusalException(409, "Report signature · same actor");
        }
        var now = _clock().ToString("O");
        var signatureNo = NextSignatureNo();
        _db.Exec(
            "INSERT INTO report_signatures(" +
            "signature_no, report_kind, period_start, period_end, revision, role, actor, " +
            "signed_at, created_at) VALUES (?, ?, ?, ?, ?, 'approved', ?, ?, ?)",
            signatureNo,
            reportKind,
            start,
            end,
            state.Revision,
            actorName,
            now,
            now);
        new AuditTrailStore(_db, _clock).Append(
            actorName,
            $"{(reportKind == "day_close_pack" ? "Day-close pack" : "Trial balance")} {periodLabel}",
            "Approved",
            $"Revision {state.Revision}",
            start,
            "report_signature");
        return ReadSignatures(reportKind, start, end, periodLabel, state.Revision, state.StatusLabel);
    }

    // ---------------------------------------------------------------- audit

    public AuditTrailResponse GetAuditTrail(string? from = null, string? to = null, int? limit = null)
    {
        EnsureReady();
        var start = string.IsNullOrWhiteSpace(from)
            ? _clock().ToString("yyyy-MM-01", CultureInfo.InvariantCulture)
            : RequireDate(from, "Audit trail · period invalid", "Audit trail · period invalid");
        var end = string.IsNullOrWhiteSpace(to)
            ? _clock().ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)
            : RequireDate(to, "Audit trail · period invalid", "Audit trail · period invalid");
        if (string.CompareOrdinal(start, end) > 0)
        {
            throw new ConfigurationRefusalException(422, "Audit trail · period invalid");
        }
        DayCloseProofResponse? proof = null;
        string? proofDate = null;
        foreach (var row in _db.Exec(
                     "SELECT d.business_date FROM day_closes d WHERE d.status = 'closed' " +
                     "AND d.business_date BETWEEN ? AND ? AND (" +
                     "EXISTS (SELECT 1 FROM production_runs r WHERE r.business_date = d.business_date) OR " +
                     "EXISTS (SELECT 1 FROM dispatch_load_outs l WHERE l.business_date = d.business_date) OR " +
                     "EXISTS (SELECT 1 FROM sale_documents s WHERE s.business_date = d.business_date)) " +
                     "ORDER BY d.business_date DESC LIMIT 1",
                     start, end).Rows)
        {
            proofDate = row.GetString("business_date");
            break;
        }
        if (proofDate is null)
        {
            foreach (var row in _db.Exec(
                         "SELECT business_date FROM day_closes WHERE status = 'closed' " +
                         "AND business_date BETWEEN ? AND ? ORDER BY business_date DESC LIMIT 1",
                         start, end).Rows)
            {
                proofDate = row.GetString("business_date");
                break;
            }
        }
        if (proofDate is not null)
        {
            proof = GetDayProof(proofDate);
        }
        return new AuditTrailStore(_db, _clock).List(start, end, limit, proof);
    }

    public AuditExportResponse ExportAudit(string tenant, string? from = null, string? to = null)
    {
        EnsureReady();
        var start = string.IsNullOrWhiteSpace(from)
            ? "2000-01-01"
            : RequireDate(from, "Audit export · period invalid", "Audit export · period invalid");
        var end = string.IsNullOrWhiteSpace(to)
            ? _clock().ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)
            : RequireDate(to, "Audit export · period invalid", "Audit export · period invalid");
        if (string.CompareOrdinal(start, end) > 0)
        {
            throw new ConfigurationRefusalException(422, "Audit export · period invalid");
        }
        var rows = new AuditTrailStore(_db, _clock).ExportRows(start, end);
        var csv = AuditExportCsv.Render(rows);
        var now = _clock().ToUniversalTime();
        return new AuditExportResponse(
            "AUD-0001",
            tenant,
            now.ToString("O", CultureInfo.InvariantCulture),
            now.ToString("d MMM yyyy HH:mm", CultureInfo.InvariantCulture),
            start,
            end,
            rows.Count,
            AuditExportCsv.Checksum(csv),
            rows);
    }

    // ---------------------------------------------------------------- helpers

    private DayStateRow? FindDayState(string businessDate)
    {
        var rows = _db.Exec(
            "SELECT business_date, status, attempt, as_of, closed_by, closed_at, shop_name, " +
            "reopened_by, reopened_at, reopen_reason, snapshot_json " +
            "FROM day_closes WHERE business_date = ?",
            businessDate).Rows;
        if (rows.Count == 0)
        {
            return null;
        }
        var row = rows[0];
        return new DayStateRow(
            row.GetString("business_date"),
            row.GetString("status"),
            (int)row.GetInt64("attempt"),
            row.GetString("as_of"),
            row.GetNullableString("closed_by"),
            row.GetNullableString("closed_at"),
            row.GetNullableString("shop_name"),
            row.GetNullableString("reopened_by"),
            row.GetNullableString("reopened_at"),
            row.GetNullableString("reopen_reason"),
            row.GetString("snapshot_json"));
    }

    private List<DayCloseReopenResponse> ReadDayReopens(string businessDate)
    {
        var list = new List<DayCloseReopenResponse>();
        foreach (var row in _db.Exec(
                     "SELECT reason, reopened_by, reopened_at FROM day_close_reopens " +
                     "WHERE business_date = ? ORDER BY id", businessDate).Rows)
        {
            var at = row.GetString("reopened_at");
            list.Add(new DayCloseReopenResponse(
                row.GetString("reason"), row.GetString("reopened_by"), at,
                $"{DateOnly.ParseExact(businessDate, "yyyy-MM-dd", CultureInfo.InvariantCulture).ToString("d MMM", CultureInfo.InvariantCulture)} {TimeLabel(at)}"));
        }
        return list;
    }

    private PeriodSnapshotRow? ReadPeriodSnapshot(string periodKey)
    {
        var rows = _db.Exec(
            "SELECT period_key, period_start, period_end, status, revision, mapping_version, currency, " +
            "debit_minor, credit_minor, difference_minor, receivables_minor, documents_json, " +
            "blockers_json, closed_by, closed_at, reopened_by, reopened_at, reopen_reason " +
            "FROM period_snapshots WHERE period_key = ? COLLATE NOCASE",
            periodKey).Rows;
        if (rows.Count == 0)
        {
            return null;
        }
        var row = rows[0];
        return new PeriodSnapshotRow(
            row.GetString("period_key"),
            row.GetString("status"),
            (int)row.GetInt64("revision"),
            row.GetString("mapping_version"),
            row.GetString("currency"),
            row.GetInt64("debit_minor"),
            row.GetInt64("credit_minor"),
            row.GetInt64("difference_minor"),
            row.GetInt64("receivables_minor"),
            row.GetString("documents_json"),
            row.GetString("blockers_json"),
            row.GetString("closed_by"),
            row.GetString("closed_at"),
            TimeLabel(row.GetString("closed_at")),
            row.GetNullableString("reopened_by"),
            row.GetNullableString("reopened_at"),
            row.GetNullableString("reopen_reason"),
            DeserializeDocuments(row.GetString("documents_json")));
    }

    private List<PeriodDocumentCountResponse> DeserializeDocuments(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return new List<PeriodDocumentCountResponse>();
        }
        try
        {
            return JsonSerializer.Deserialize(json, CloseJsonContext.Default.ListPeriodDocumentCountResponse)
                ?? new List<PeriodDocumentCountResponse>();
        }
        catch (JsonException)
        {
            return new List<PeriodDocumentCountResponse>();
        }
    }

    private List<PeriodReopenResponse> ReadPeriodReopens(string periodKey)
    {
        var list = new List<PeriodReopenResponse>();
        foreach (var row in _db.Exec(
                     "SELECT reason, reopened_by, reopened_at FROM period_reopens " +
                     "WHERE period_key = ? COLLATE NOCASE ORDER BY id", periodKey).Rows)
        {
            var at = row.GetString("reopened_at");
            list.Add(new PeriodReopenResponse(
                row.GetString("reason"),
                row.GetString("reopened_by"),
                at,
                DateLabelFromTimestamp(at)));
        }
        return list;
    }

    private ReportSignaturesResponse ReadSignatures(
        string kind, string start, string end, string periodLabel, int revision, string statusLabel)
    {
        var rows = _db.Exec(
            "SELECT signature_no, role, actor, signed_at FROM report_signatures " +
            "WHERE report_kind = ? COLLATE NOCASE AND period_start = ? AND revision = ? " +
            "ORDER BY signed_at, signature_no",
            kind, start, revision).Rows;
        ReportSignatureRowResponse? prepared = null;
        ReportSignatureRowResponse? approved = null;
        var history = new List<ReportSignatureRowResponse>();
        foreach (var row in rows)
        {
            var item = new ReportSignatureRowResponse(
                row.GetString("signature_no"),
                row.GetString("role"),
                row.GetString("actor"),
                row.GetString("signed_at"),
                DateLabelFromTimestamp(row.GetString("signed_at")));
            history.Add(item);
            if (item.Role == "prepared")
            {
                prepared ??= item;
            }
            else if (item.Role == "approved")
            {
                approved ??= item;
            }
        }
        var signedOff = prepared is not null && approved is not null;
        var status = signedOff ? "signed" : prepared is not null ? "prepared" : "unsigned";
        var label = signedOff
            ? "Signed off"
            : prepared is not null
                ? "Awaiting owner approval"
                : "Not raised";
        return new ReportSignaturesResponse(
            kind, start, end, periodLabel, revision, status, label,
            prepared is not null && approved is null, signedOff, prepared, approved, history);
    }

    private (string Kind, int Revision, string StatusLabel)? FindClosedReport(string kind, string start, string end)
    {
        if (kind == "day_close_pack")
        {
            var state = FindDayState(start);
            if (state is null || !string.Equals(state.Status, "closed", StringComparison.OrdinalIgnoreCase))
            {
                return null;
            }
            return (kind, state.Attempt, "Closed · period locked");
        }
        var snapshot = ReadPeriodSnapshot(start[..7]);
        if (snapshot is null || !string.Equals(snapshot.Status, "closed", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }
        return (kind, snapshot.Revision, $"Closed · {snapshot.ClosedAtLabel}");
    }

    private (string Kind, string Start, string End, string PeriodLabel) ResolveSignaturePeriod(
        string? kind, string? date, string? month)
    {
        var rawKind = (kind ?? string.Empty).Trim().ToLowerInvariant()
            .Replace('-', '_').Replace(' ', '_');
        if (rawKind is "day_close_pack" or "day_close" or "pack" or "dayclosepack")
        {
            var start = RequireDate(date ?? month, "Report signature · date required",
                "Report signature · date invalid");
            return ("day_close_pack", start, start,
                DateOnly.ParseExact(start, "yyyy-MM-dd", CultureInfo.InvariantCulture)
                    .ToString("d MMMM yyyy", CultureInfo.InvariantCulture));
        }
        if (rawKind is "trial_balance" or "trialbalance")
        {
            var (periodKey, start, end) = ResolveMonth(month ?? date, "Report signature · month invalid");
            return ("trial_balance", start, end,
                DateOnly.ParseExact(start, "yyyy-MM-dd", CultureInfo.InvariantCulture)
                    .ToString("MMMM yyyy", CultureInfo.InvariantCulture));
        }
        throw new ConfigurationRefusalException(422, "Report signature · kind invalid");
    }

    private string NextSignatureNo()
    {
        var max = 0;
        foreach (var row in _db.Exec("SELECT signature_no FROM report_signatures").Rows)
        {
            var value = row.GetString("signature_no");
            if (value.StartsWith("SIG-", StringComparison.OrdinalIgnoreCase)
                && int.TryParse(value[4..], NumberStyles.Integer, CultureInfo.InvariantCulture, out var n)
                && n > max)
            {
                max = n;
            }
        }
        return $"SIG-{max + 1:D4}";
    }

    private List<CloseAcceptedDifferenceResponse> ReadAcceptedDifferences(string businessDate)
    {
        var list = new List<CloseAcceptedDifferenceResponse>();
        foreach (var row in _db.Exec(
                     "SELECT r.reconciliation_no, r.account_code, r.account_name, r.account_kind, " +
                     "r.closing_minor, r.counted_minor, r.observed_minor, r.difference_minor, " +
                     "a.reason, a.accepted_by, a.accepted_at " +
                     "FROM money_reconciliations r " +
                     "JOIN money_reconciliation_acceptances a " +
                     "ON a.reconciliation_no = r.reconciliation_no COLLATE NOCASE " +
                     "WHERE r.period_start <= ? AND r.period_end >= ? " +
                     "ORDER BY r.account_kind, r.account_code", businessDate, businessDate).Rows)
        {
            var counted = NullableLong(row, "observed_minor") ?? NullableLong(row, "counted_minor")
                ?? row.GetInt64("closing_minor");
            var acceptedAt = row.GetString("accepted_at");
            list.Add(new CloseAcceptedDifferenceResponse(
                row.GetString("reconciliation_no"),
                row.GetString("account_code"),
                row.GetString("account_name"),
                row.GetString("account_kind"),
                counted,
                row.GetInt64("closing_minor"),
                NullableLong(row, "difference_minor") ?? counted - row.GetInt64("closing_minor"),
                row.GetString("reason"),
                row.GetString("accepted_by"),
                acceptedAt,
                TimeLabel(acceptedAt)));
        }
        return list;
    }

    private List<string> ReadOpenTrips(string businessDate)
    {
        var trips = new List<string>();
        foreach (var row in _db.Exec(
                     "SELECT trip_no FROM fixture_trips WHERE business_date = ? " +
                     "AND (settled_at IS NULL OR TRIM(settled_at) = '') ORDER BY trip_no",
                     businessDate).Rows)
        {
            trips.Add(row.GetString("trip_no"));
        }
        foreach (var row in _db.Exec(
                     "SELECT l.trip_no FROM dispatch_load_outs l " +
                     "LEFT JOIN trip_settlements s ON s.trip_no = l.trip_no COLLATE NOCASE " +
                     "WHERE l.business_date = ? AND l.status = 'loaded' AND s.trip_no IS NULL " +
                     "ORDER BY l.trip_no", businessDate).Rows)
        {
            var trip = row.GetString("trip_no");
            if (!trips.Contains(trip, StringComparer.OrdinalIgnoreCase))
            {
                trips.Add(trip);
            }
        }
        return trips;
    }

    private List<string> ReadMomoAwaiting(string businessDate)
    {
        var rows = new List<string>();
        foreach (var row in _db.Exec(
                     "SELECT t.trip_no FROM fixture_trips t WHERE t.business_date = ? " +
                     "AND t.momo_minor > 0 AND NOT EXISTS (" +
                     "SELECT 1 FROM money_movements m WHERE m.source_type = 'fixture_sale' " +
                     "AND m.source_ref = t.trip_no COLLATE NOCASE AND m.kind = 'sale_momo') " +
                     "ORDER BY t.trip_no", businessDate).Rows)
        {
            rows.Add($"{row.GetString("trip_no")} · 1 event");
        }
        return rows;
    }

    private List<string> ReadVariancesAwaiting(string businessDate)
    {
        var rows = new List<string>();
        foreach (var row in _db.Exec(
                     "SELECT t.trip_no FROM fixture_trips t WHERE t.business_date = ? " +
                     "AND t.variance_minor <> 0 AND (t.owner_approved_by IS NULL OR TRIM(t.owner_approved_by) = '') " +
                     "AND NOT EXISTS (SELECT 1 FROM approval_decisions d WHERE d.kind = 'variance' " +
                     "AND d.subject = t.trip_no COLLATE NOCASE) ORDER BY t.trip_no", businessDate).Rows)
        {
            rows.Add(row.GetString("trip_no"));
        }
        foreach (var row in _db.Exec(
                     "SELECT s.trip_no FROM trip_settlements s WHERE s.business_date = ? " +
                     "AND s.variance_minor <> 0 AND NOT EXISTS (SELECT 1 FROM approval_decisions d " +
                     "WHERE d.kind = 'variance' AND d.subject = s.trip_no COLLATE NOCASE) " +
                     "ORDER BY s.trip_no", businessDate).Rows)
        {
            var trip = row.GetString("trip_no");
            if (!rows.Contains(trip, StringComparer.OrdinalIgnoreCase))
            {
                rows.Add(trip);
            }
        }
        return rows;
    }

    private List<string> ReadUninvoicedCredit(string businessDate)
    {
        var rows = new List<string>();
        foreach (var row in _db.Exec(
                     "SELECT trip_no, credit_minor FROM fixture_trips WHERE business_date = ? " +
                     "AND credit_minor > 0 ORDER BY trip_no", businessDate).Rows)
        {
            var trip = row.GetString("trip_no");
            var invoiced = _db.Exec(
                "SELECT COALESCE(SUM(credit_minor), 0) AS total FROM sale_documents " +
                "WHERE doc_type = 'invoice' AND trip_no = ? COLLATE NOCASE AND business_date = ?",
                trip, businessDate).Rows[0].GetInt64("total");
            if (invoiced < row.GetInt64("credit_minor"))
            {
                rows.Add(trip);
            }
        }
        foreach (var row in _db.Exec(
                     "SELECT trip_no, credit_minor FROM trip_settlements WHERE business_date = ? " +
                     "AND credit_minor > 0 ORDER BY trip_no", businessDate).Rows)
        {
            var trip = row.GetString("trip_no");
            var invoiced = _db.Exec(
                "SELECT COALESCE(SUM(credit_minor), 0) AS total FROM sale_documents " +
                "WHERE doc_type = 'invoice' AND trip_no = ? COLLATE NOCASE AND business_date = ?",
                trip, businessDate).Rows[0].GetInt64("total");
            if (invoiced < row.GetInt64("credit_minor")
                && !rows.Contains(trip, StringComparer.OrdinalIgnoreCase))
            {
                rows.Add(trip);
            }
        }
        return rows;
    }

    private string ReadLiveCurrency()
    {
        var accounts = _db.Exec(
            "SELECT currency FROM money_accounts " +
            "WHERE currency IS NOT NULL AND TRIM(currency) <> '' ORDER BY code LIMIT 1").Rows;
        if (accounts.Count > 0)
        {
            return accounts[0].GetString("currency");
        }
        var meta = _db.Exec(
            "SELECT value FROM tenant_meta WHERE key IN ('currency', 'shop.currency') " +
            "ORDER BY key LIMIT 1").Rows;
        return meta.Count > 0 && !string.IsNullOrWhiteSpace(meta[0].GetString("value"))
            ? meta[0].GetString("value")
            : "GHS";
    }

    private List<string> ReadLiveMomoAwaiting(string businessDate)
    {
        var rows = new List<string>();
        foreach (var row in _db.Exec(
                     "SELECT s.trip_no FROM trip_settlements s WHERE s.business_date = ? " +
                     "AND s.momo_minor > 0 AND NOT EXISTS (" +
                     "SELECT 1 FROM money_movements m WHERE m.kind = 'sale_momo' " +
                     "AND m.source_ref = s.trip_no COLLATE NOCASE) " +
                     "ORDER BY s.trip_no COLLATE NOCASE", businessDate).Rows)
        {
            rows.Add($"{row.GetString("trip_no")} · 1 event");
        }
        return rows;
    }

    private List<string> ReadLiveVariancesAwaiting(string businessDate)
    {
        var rows = new List<string>();
        foreach (var row in _db.Exec(
                     "SELECT s.trip_no FROM trip_settlements s WHERE s.business_date = ? " +
                     "AND s.variance_minor <> 0 AND NOT EXISTS (" +
                     "SELECT 1 FROM approval_decisions d WHERE d.kind = 'variance' " +
                     "AND d.subject = s.trip_no COLLATE NOCASE) " +
                     "ORDER BY s.trip_no COLLATE NOCASE", businessDate).Rows)
        {
            rows.Add(row.GetString("trip_no"));
        }
        return rows;
    }

    private List<string> ReadLiveUninvoicedCredit(string businessDate)
    {
        var rows = new List<string>();
        foreach (var row in _db.Exec(
                     "SELECT trip_no, credit_minor FROM trip_settlements WHERE business_date = ? " +
                     "AND credit_minor > 0 ORDER BY trip_no COLLATE NOCASE", businessDate).Rows)
        {
            var trip = row.GetString("trip_no");
            var invoiced = _db.Exec(
                "SELECT COALESCE(SUM(credit_minor), 0) AS total FROM sale_documents " +
                "WHERE doc_type = 'invoice' AND trip_no = ? COLLATE NOCASE AND business_date = ?",
                trip, businessDate).Rows[0].GetInt64("total");
            if (invoiced < row.GetInt64("credit_minor"))
            {
                rows.Add(trip);
            }
        }
        return rows;
    }

    private List<CloseBlockerResponse> ReadLiveRecallCreditBlockers(string businessDate)
    {
        var list = new List<CloseBlockerResponse>();
        foreach (var row in _db.Exec(
                     "SELECT r.recall_no, COALESCE(SUM(CASE WHEN n.outcome IN " +
                     "('returned', 'written_off') THEN CAST(n.bags AS INTEGER) ELSE 0 END), 0) " +
                     "AS settled FROM production_recalls r " +
                     "LEFT JOIN production_recall_notices n " +
                     "ON n.recall_no = r.recall_no COLLATE NOCASE " +
                     "WHERE r.status = 'closed' AND r.raised_on = ? " +
                     "AND NOT EXISTS (SELECT 1 FROM production_recall_credits c " +
                     "WHERE c.recall_no = r.recall_no COLLATE NOCASE) " +
                     "GROUP BY r.recall_no ORDER BY r.recall_no COLLATE NOCASE",
                     businessDate).Rows)
        {
            var settled = row.GetInt64("settled");
            if (settled > 0)
            {
                list.Add(new CloseBlockerResponse(
                    "recall_credit_missing",
                    "Recalled bags not credited",
                    $"{row.GetString("recall_no")} settled {settled} bag(s) with no credit"));
            }
        }
        return list;
    }

    private CloseRoutesResponse ReadRoutes(string businessDate)
    {
        var rows = _db.Exec(
            "SELECT COUNT(*) AS trips, COUNT(DISTINCT vehicle) AS vehicles, " +
            "COALESCE(SUM(stops_planned), 0) AS stops_planned, " +
            "COALESCE(SUM(stops_served), 0) AS stops_served, " +
            "COALESCE(SUM(stops_skipped), 0) AS stops_skipped, " +
            "COALESCE(SUM(loaded_bags), 0) AS loaded, COALESCE(SUM(sold_bags), 0) AS sold, " +
            "COALESCE(SUM(returned_bags), 0) AS returned " +
            "FROM fixture_trips WHERE business_date = ?", businessDate).Rows;
        var row = rows[0];
        return new CloseRoutesResponse(
            (int)row.GetInt64("trips"),
            (int)row.GetInt64("vehicles"),
            (int)row.GetInt64("stops_planned"),
            (int)row.GetInt64("stops_served"),
            (int)row.GetInt64("stops_skipped"),
            (int)row.GetInt64("loaded"),
            (int)row.GetInt64("sold"),
            (int)row.GetInt64("returned"));
    }

    private int CountFixtureSettledTrips(string businessDate)
        => (int)_db.Exec(
            "SELECT COUNT(*) AS count FROM fixture_trips WHERE business_date = ? " +
            "AND settled_at IS NOT NULL AND TRIM(settled_at) <> ''",
            businessDate).Rows[0].GetInt64("count");

    private List<CloseRunResponse> ReadRuns(string businessDate)
    {
        var list = new List<CloseRunResponse>();
        foreach (var row in _db.Exec(
                     "SELECT run_no, batch, good_bags, total_run_cost_minor, cost_per_good_bag_minor " +
                     "FROM fixture_runs WHERE business_date = ? ORDER BY run_no", businessDate).Rows)
        {
            var cost = row.GetInt64("cost_per_good_bag_minor");
            list.Add(new CloseRunResponse(
                row.GetString("run_no"),
                row.GetString("batch"),
                row.GetInt64("good_bags"),
                row.GetInt64("total_run_cost_minor"),
                cost,
                Money(cost)));
        }
        return list;
    }

    private long ReadRecalledBack(string businessDate)
        => _db.Exec(
            "SELECT COALESCE(SUM(n.bags), 0) AS bags FROM production_recall_notices n " +
            "JOIN production_recalls r ON r.recall_no = n.recall_no COLLATE NOCASE " +
            "WHERE r.raised_on = ? AND n.outcome = 'returned'", businessDate).Rows[0].GetInt64("bags");

    private string? LastCashCountedAt(string businessDate)
    {
        var rows = _db.Exec(
            "SELECT counted_at FROM money_reconciliations " +
            "WHERE account_kind = 'cash' AND period_start <= ? AND period_end >= ? " +
            "AND counted_at IS NOT NULL ORDER BY counted_at DESC LIMIT 1",
            businessDate, businessDate).Rows;
        return rows.Count == 0 ? null : rows[0].GetNullableString("counted_at");
    }

    private TenantSqlRow? FixtureDayRow(string businessDate)
    {
        var rows = _db.Exec("SELECT * FROM fixture_days WHERE business_date = ?", businessDate).Rows;
        return rows.Count == 0 ? null : rows[0];
    }

    private List<TenantSqlRow> ReadFixtureMonth(string start, string end)
        => _db.Exec(
            "SELECT d.*, " +
            "(SELECT COUNT(*) FROM fixture_trips t WHERE t.business_date = d.business_date) AS trip_count, " +
            "(SELECT COUNT(*) FROM fixture_trips t WHERE t.business_date = d.business_date " +
            "AND t.settled_at IS NOT NULL AND TRIM(t.settled_at) <> '') AS trip_settled " +
            "FROM fixture_days d WHERE d.business_date BETWEEN ? AND ?", start, end).Rows.ToList();

    private long ReadUnbilled(string asOf)
    {
        try
        {
            return new PayablesStore(_db, _clock).GetRegister(asOf).UnbilledMinor;
        }
        catch (ConfigurationRefusalException)
        {
            return 0;
        }
    }

    private List<PeriodDocumentCountResponse> ReadPeriodDocuments(string start, string end)
    {
        var rows = new List<PeriodDocumentCountResponse>();
        AddCount(rows, "Sale documents", _db.Exec(
            "SELECT COUNT(*) AS count FROM sale_documents WHERE business_date BETWEEN ? AND ?",
            start, end).Rows[0].GetInt64("count"));
        AddCount(rows, "Payments", _db.Exec(
            "SELECT COUNT(*) AS count FROM customer_payments WHERE business_date BETWEEN ? AND ?",
            start, end).Rows[0].GetInt64("count"));
        AddCount(rows, "Credit notes", _db.Exec(
            "SELECT COUNT(*) AS count FROM credit_notes WHERE business_date BETWEEN ? AND ?",
            start, end).Rows[0].GetInt64("count"));
        var runs = _db.Exec(
            "SELECT COUNT(*) AS count FROM production_runs WHERE business_date BETWEEN ? AND ?",
            start, end).Rows[0].GetInt64("count");
        if (runs == 0 && IsFixtureMode())
        {
            runs = _db.Exec(
                "SELECT COUNT(*) AS count FROM fixture_runs WHERE business_date BETWEEN ? AND ?",
                start, end).Rows[0].GetInt64("count");
        }
        AddCount(rows, "Production runs", runs);
        var trips = _db.Exec(
            "SELECT COUNT(*) AS count FROM dispatch_load_outs WHERE business_date BETWEEN ? AND ?",
            start, end).Rows[0].GetInt64("count");
        if (trips == 0 && IsFixtureMode())
        {
            trips = _db.Exec(
                "SELECT COUNT(*) AS count FROM fixture_trips WHERE business_date BETWEEN ? AND ?",
                start, end).Rows[0].GetInt64("count");
        }
        AddCount(rows, "Trips", trips);
        return rows;
    }

    private static void AddCount(List<PeriodDocumentCountResponse> rows, string kind, long count)
    {
        if (count > 0)
        {
            rows.Add(new PeriodDocumentCountResponse(kind, (int)count));
        }
    }

    private string ComputeDocumentsRead(string businessDate)
        => $"Runs {CountRuns(businessDate)} · trips {CountTrips(businessDate)} · " +
           $"receipts {CountSaleDocuments(businessDate, "sale_receipt")} · " +
           $"invoices {CountSaleDocuments(businessDate, "invoice")}";

    private int CountRuns(string businessDate)
    {
        var live = (int)_db.Exec(
            "SELECT COUNT(*) AS count FROM production_runs WHERE business_date = ?",
            businessDate).Rows[0].GetInt64("count");
        if (live > 0 || !IsFixtureMode())
        {
            return live;
        }
        return (int)_db.Exec("SELECT COUNT(*) AS count FROM fixture_runs WHERE business_date = ?",
            businessDate).Rows[0].GetInt64("count");
    }

    private int CountTrips(string businessDate)
    {
        var live = (int)_db.Exec(
            "SELECT COUNT(*) AS count FROM dispatch_load_outs WHERE business_date = ?",
            businessDate).Rows[0].GetInt64("count");
        if (live > 0 || !IsFixtureMode())
        {
            return live;
        }
        return (int)_db.Exec(
            "SELECT COUNT(*) AS count FROM fixture_trips WHERE business_date = ?",
            businessDate).Rows[0].GetInt64("count");
    }

    private int CountSaleDocuments(string businessDate, string docType)
        => (int)_db.Exec(
            "SELECT COUNT(*) AS count FROM sale_documents " +
            "WHERE business_date = ? AND doc_type = ? COLLATE NOCASE",
            businessDate, docType).Rows[0].GetInt64("count");

    private DayCloseReportResponse? DeserializeDaySnapshot(string? json)
    {
        if (string.IsNullOrWhiteSpace(json) || json == "{}")
        {
            return null;
        }
        try
        {
            return JsonSerializer.Deserialize(json, CloseJsonContext.Default.DayCloseReportResponse);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private string ReadCurrency()
    {
        var rows = _db.Exec(
            "SELECT currency FROM fixture_days ORDER BY business_date DESC LIMIT 1").Rows;
        if (rows.Count > 0 && !string.IsNullOrWhiteSpace(rows[0].GetString("currency")))
        {
            return rows[0].GetString("currency");
        }
        return "GHS";
    }

    private string ReadShopName()
    {
        var rows = _db.Exec("SELECT value FROM tenant_meta WHERE key = 'name'").Rows;
        return rows.Count > 0 && !string.IsNullOrWhiteSpace(rows[0].GetString("value"))
            ? rows[0].GetString("value")
            : "NsuoSika";
    }

    private static CloseCheckRowResponse Row(string code, string label, string value, bool clear)
        => new(code, label, value, clear ? "success" : "warning", clear);

    private static PeriodBlockerResponse PeriodRow(string code, string label, string detail, bool clear)
        => new(code, label, detail, clear ? "clear" : "blocked", clear);

    private static string BlockerShort(CloseBlockerResponse blocker)
    {
        if (blocker.Code == "trips_not_settled")
        {
            var first = blocker.Detail.Split('·', StringSplitOptions.TrimEntries)[0].Trim();
            if (first.Length > 0)
            {
                return first;
            }
        }
        return blocker.Label;
    }

    private static string BalanceWord(bool balanced) => balanced ? "Balanced" : "Out";
    private static string NumberDiff(long diff) => diff == 0 ? "0" : diff.ToString(CultureInfo.InvariantCulture);

    private static string DayPeriodLabel(string date)
    {
        var day = DateOnly.ParseExact(date, "yyyy-MM-dd", CultureInfo.InvariantCulture);
        var label = day.ToString("d MMM", CultureInfo.InvariantCulture);
        return $"{label} – {label} {day.ToString("yyyy", CultureInfo.InvariantCulture)}";
    }

    private static string DateLabel(string date)
        => DateOnly.ParseExact(date, "yyyy-MM-dd", CultureInfo.InvariantCulture)
            .ToString("d MMMM yyyy", CultureInfo.InvariantCulture);

    private static string PeriodLabel(string start, string end)
    {
        var from = DateOnly.ParseExact(start, "yyyy-MM-dd", CultureInfo.InvariantCulture);
        var to = DateOnly.ParseExact(end, "yyyy-MM-dd", CultureInfo.InvariantCulture);
        return $"{from.ToString("d MMM", CultureInfo.InvariantCulture)} – " +
               $"{to.ToString("d MMM yyyy", CultureInfo.InvariantCulture)}";
    }

    private static string PeriodMonthLabel(string periodKey)
    {
        var start = DateOnly.ParseExact(periodKey + "-01", "yyyy-MM-dd", CultureInfo.InvariantCulture);
        return start.ToString("MMMM yyyy", CultureInfo.InvariantCulture);
    }

    private static string DateLabelFromTimestamp(string timestamp)
    {
        if (DateTimeOffset.TryParse(timestamp, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal,
                out var parsed))
        {
            return parsed.ToUniversalTime().ToString("d MMM yyyy HH:mm", CultureInfo.InvariantCulture);
        }
        return timestamp;
    }

    private static string TimeLabel(string timestamp)
    {
        if (DateTimeOffset.TryParse(timestamp, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal,
                out var parsed))
        {
            return parsed.ToUniversalTime().ToString("HH:mm", CultureInfo.InvariantCulture);
        }
        return timestamp.Length >= 16 && timestamp.Contains('T') ? timestamp.Substring(11, 5) : timestamp;
    }

    private static string CurrencyLabel(string currency)
        => string.Equals(currency, "GHS", StringComparison.OrdinalIgnoreCase) ? "GH¢" : currency;

    private static string Money(long minor)
        => (minor / 100m).ToString("N2", CultureInfo.InvariantCulture);

    private static string SignedMoney(long minor)
    {
        var text = (Math.Abs(minor) / 100m).ToString("N2", CultureInfo.InvariantCulture);
        return minor < 0 ? $"−{text}" : text;
    }

    private static long? NullableLong(TenantSqlRow row, string name)
        => row.Get(name) is null ? null : row.GetInt64(name);

    private string RequireActor(string? actor, string refusal)
    {
        if (string.IsNullOrWhiteSpace(actor))
        {
            throw new ConfigurationRefusalException(422, refusal);
        }
        var trimmed = actor.Trim();
        if (trimmed.Length > ActorMaxLength)
        {
            throw new ConfigurationRefusalException(422, "Actor · too long");
        }
        return trimmed;
    }

    private static string RequireReason(string? reason, string requiredRefusal, string tooLongRefusal)
    {
        if (string.IsNullOrWhiteSpace(reason))
        {
            throw new ConfigurationRefusalException(422, requiredRefusal);
        }
        var trimmed = reason.Trim();
        if (trimmed.Length > ReasonMaxLength)
        {
            throw new ConfigurationRefusalException(422, tooLongRefusal);
        }
        return trimmed;
    }

    private static string RequireDate(string? value, string requiredRefusal, string invalidRefusal)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            throw new ConfigurationRefusalException(422, requiredRefusal);
        }
        if (!DateOnly.TryParseExact(value.Trim(), "yyyy-MM-dd", CultureInfo.InvariantCulture,
                DateTimeStyles.None, out var date))
        {
            throw new ConfigurationRefusalException(422, invalidRefusal);
        }
        return date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
    }

    private (string Key, string Start, string End) ResolveMonth(string? value, string refusal)
    {
        var text = string.IsNullOrWhiteSpace(value)
            ? _clock().ToString("yyyy-MM", CultureInfo.InvariantCulture)
            : value.Trim();
        DateOnly first;
        if (text.Length == 10 && DateOnly.TryParseExact(text, "yyyy-MM-dd", CultureInfo.InvariantCulture,
                DateTimeStyles.None, out var exact))
        {
            first = new DateOnly(exact.Year, exact.Month, 1);
        }
        else if (!DateOnly.TryParseExact(text + "-01", "yyyy-MM-dd", CultureInfo.InvariantCulture,
                     DateTimeStyles.None, out first))
        {
            throw new ConfigurationRefusalException(422, refusal);
        }
        var start = first.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        var end = first.AddMonths(1).AddDays(-1).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        return (first.ToString("yyyy-MM", CultureInfo.InvariantCulture), start, end);
    }

    private string Now() => _clock().ToString("O");

    private void EnsureReady() => TenantMigrations.ApplyPending(_db, _clock);

    private sealed record DayStateRow(
        string BusinessDate,
        string Status,
        int Attempt,
        string AsOf,
        string? ClosedBy,
        string? ClosedAt,
        string? ShopName,
        string? ReopenedBy,
        string? ReopenedAt,
        string? ReopenReason,
        string SnapshotJson);

    private sealed record PeriodSnapshotRow(
        string PeriodKey,
        string Status,
        int Revision,
        string MappingVersion,
        string Currency,
        long DebitMinor,
        long CreditMinor,
        long DifferenceMinor,
        long ReceivablesMinor,
        string DocumentsJson,
        string BlockersJson,
        string ClosedBy,
        string ClosedAt,
        string ClosedAtLabel,
        string? ReopenedBy,
        string? ReopenedAt,
        string? ReopenReason,
        List<PeriodDocumentCountResponse> Documents);
}
