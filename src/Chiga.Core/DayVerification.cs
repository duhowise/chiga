using System.Globalization;
using System.Text.Json.Serialization;

namespace Chiga.Core;

// The day-verification drill: the identity checks `scripts/assert-day.py`
// runs against a fixture-loaded day (bags check, money check, positions,
// debtors tie, dispatch reconciliation, cost per good bag), ported to run
// inside the tenant Durable Object so the platform admin can run them on
// demand (CHIGA-D-119). A fixture-loaded tenant keeps the fixture day; a live
// shop is read back from its own posted books (CHIGA-D-129). A check that
// cannot be evaluated says `n/a`, never a silent pass.

public sealed record VerificationRow(
    string Label,
    string Value,
    string? Expected,
    string State);

public sealed record VerificationResponse(
    string Tenant,
    string BusinessDate,
    bool Evaluated,
    int Checked,
    int Failed,
    int Skipped,
    bool Holds,
    string Summary,
    List<VerificationRow> Rows,
    string Source);

public static class DayVerification
{
    public const string Pass = "PASS";
    public const string Fail = "FAIL";
    public const string NotEvaluable = "n/a";
    public const string FixtureSource = "fixture";
    public const string LiveSource = "live";

    public static VerificationResponse Run(
        string tenant,
        string? businessDate,
        FixtureStore fixture)
    {
        var date = fixture.ResolveBusinessDate(businessDate);
        var close = string.IsNullOrWhiteSpace(date) ? null : fixture.GetDayClose(date);
        if (string.IsNullOrWhiteSpace(date) || close is null)
        {
            return new VerificationResponse(
                tenant,
                date ?? string.Empty,
                false,
                0,
                0,
                0,
                false,
                "no fixture day loaded for this tenant",
                new List<VerificationRow>(),
                FixtureSource);
        }

        var rows = new List<VerificationRow>();
        Identities(rows, Facts(close));
        Dispatch(rows, fixture.GetDispatchSummary(date));
        Cost(rows, date, fixture.GetRuns(date).Items
            .Select(run => new RunFacts(
                run.BusinessDate,
                run.RunNo,
                run.GoodBags,
                run.TotalCostMinor,
                run.CostPerGoodBagMinor))
            .ToList());
        return Result(tenant, date, rows, FixtureSource);
    }

    // The Verification screen calls this: a fixture-loaded day keeps the
    // deterministic drill, every other tenant is checked against its own
    // books (`CHIGA-D-129`).
    public static VerificationResponse RunForTenant(
        string tenant,
        string? businessDate,
        FixtureStore fixture,
        ITenantSqlDatabase db,
        Func<DateTimeOffset>? clock = null)
    {
        var fixtureDate = fixture.ResolveBusinessDate(businessDate);
        if (!string.IsNullOrWhiteSpace(fixtureDate)
            && fixture.GetDayClose(fixtureDate) is not null)
        {
            return Run(tenant, businessDate, fixture);
        }
        return RunLive(tenant, businessDate, db, clock);
    }

    public static VerificationResponse RunLive(
        string tenant,
        string? businessDate,
        ITenantSqlDatabase db,
        Func<DateTimeOffset>? clock = null)
    {
        ArgumentNullException.ThrowIfNull(db);
        var clockValue = clock ?? (() => DateTimeOffset.UtcNow);
        TenantMigrations.ApplyPending(db, clockValue);
        var requested = (businessDate ?? string.Empty).Trim();
        var date = requested.Length > 0 ? requested : LatestLiveDate(db);
        if (string.IsNullOrWhiteSpace(date) || !LiveDayExists(db, date))
        {
            return new VerificationResponse(
                tenant,
                date ?? string.Empty,
                false,
                0,
                0,
                0,
                false,
                string.IsNullOrWhiteSpace(date)
                    ? "no day loaded for this tenant"
                    : $"no live day on {date}",
                new List<VerificationRow>(),
                LiveSource);
        }

        var close = new CloseStore(db, clock).GetDayClose(date);
        var rows = new List<VerificationRow>();
        Identities(rows, Facts(close));
        Dispatch(rows, LiveDispatch(db, date));
        // A zero cost per good bag is checked across every run, not only the
        // day's, because the defect is not date-bound.
        var runs = new ProductionStore(db, clock).ListRuns()
            .Items
            .Select(run => new RunFacts(
                run.BusinessDate,
                run.RunNo,
                run.GoodBags,
                run.TotalCostMinor,
                run.CostPerGoodBagMinor is null
                    ? null
                    : (double)run.CostPerGoodBagMinor.Value))
            .ToList();
        Cost(rows, date, runs);
        return Result(tenant, date, rows, LiveSource);
    }

    private static VerificationResponse Result(
        string tenant,
        string date,
        List<VerificationRow> rows,
        string source)
    {
        var skipped = rows.Count(row => row.State == NotEvaluable);
        var checkedCount = rows.Count - skipped;
        var failed = rows.Count(row => row.State == Fail);
        return new VerificationResponse(
            tenant,
            date,
            true,
            checkedCount,
            failed,
            skipped,
            failed == 0 && checkedCount > 0,
            $"{checkedCount} checked · {failed} failed · {skipped} not evaluable",
            rows,
            source);
    }

    private static string Figure(long value)
        => value.ToString(CultureInfo.InvariantCulture);

    private static string Figure(double value)
        => value.ToString("0.##", CultureInfo.InvariantCulture);

    private static void Add(
        List<VerificationRow> rows,
        string label,
        string value,
        string? expected,
        bool holds)
        => rows.Add(new VerificationRow(label, value, expected, holds ? Pass : Fail));

    private static void Skip(List<VerificationRow> rows, string label, string why)
        => rows.Add(new VerificationRow(label, why, null, NotEvaluable));

    private static void Identities(List<VerificationRow> rows, CloseFacts close)
    {
        Add(rows, "Bags check · bags left", Figure(close.BagsLeft),
            Figure(close.BagsRight), close.BagsBalanced);
        Add(rows, "Bags check · difference", Figure(close.BagsDifference),
            "0", close.BagsDifference == 0);
        Add(rows, "Bags check · terms", Figure(close.BagsTerms), null,
            close.BagsTerms > 0);

        Add(rows, "Money check · value left", Figure(close.MoneyLeft),
            Figure(close.MoneyRight), close.MoneyBalanced);
        Add(rows, "Money check · difference", Figure(close.MoneyDifference),
            "0", close.MoneyDifference == 0);
        // The card is read as a sum: every term adds, or subtracts, to the
        // right-hand side. A short is a positive row that adds.
        var moneyTerms = close.MoneyTerms.Sum(term =>
            term.Operator == "\u2212" ? -term.Value : term.Value);
        Add(rows, "Money check · terms add up", Figure(moneyTerms),
            Figure(close.MoneyRight), moneyTerms == close.MoneyRight);
        var variance = close.MoneyTerms.FirstOrDefault(term =>
            term.Name.StartsWith("Variance", StringComparison.Ordinal));
        if (variance is null)
        {
            Skip(rows, "Money check · variance direction", "not reported on this day");
        }
        else
        {
            var direction = VarianceReading.DirectionOf(variance.Name);
            var holds = direction switch
            {
                "short" => variance.Operator == "+" && variance.Value > 0,
                "over" => variance.Operator == "\u2212" && variance.Value > 0,
                "none" => variance.Operator == "+" && variance.Value == 0,
                _ => false,
            };
            Add(rows, "Money check · variance direction",
                $"{direction} {Figure(variance.Value)}", "short adds · over subtracts", holds);
        }

        Add(rows, "Positions · in stock", Figure(close.InStock), null, true);
        Add(rows, "Positions · in cash is not negative", Figure(close.InCash),
            "0 or more", close.InCash >= 0);
        Add(rows, "Positions · in debt", Figure(close.InDebt), null, true);
        Add(rows, "Positions · debtors tie to in debt",
            Figure(close.DebtorsRowsTotal), Figure(close.InDebt),
            close.DebtorsRowsTotal == close.InDebt);
        Add(rows, "Positions · closing depot bags", Figure(close.ClosingDepotBags),
            null, true);
    }

    private static void Dispatch(List<VerificationRow> rows, DispatchSummaryResponse? summary)
    {
        if (summary is null)
        {
            Skip(rows, "Dispatch · dispatch summary", "no dispatch on this day");
            return;
        }

        if (summary.StopsPlanned == 0)
        {
            Skip(rows, "Dispatch · stops reconcile", "no stops planned on this day");
        }
        else
        {
            Add(rows, "Dispatch · stops reconcile",
                $"{Figure(summary.StopsServed)} + {Figure(summary.StopsSkipped)}",
                Figure(summary.StopsPlanned),
                summary.StopsServed + summary.StopsSkipped == summary.StopsPlanned);
        }

        if (summary.StopsPlanned == 0 && summary.Trips == 0)
        {
            Skip(rows, "Dispatch · trips", "no dispatch on this day");
            Skip(rows, "Dispatch · vehicles", "no dispatch on this day");
            Skip(rows, "Dispatch · loaded covers delivered", "no dispatch on this day");
            return;
        }

        Add(rows, "Dispatch · trips", Figure(summary.Trips), null, summary.Trips > 0);
        Add(rows, "Dispatch · vehicles", Figure(summary.VehiclesActive), null,
            summary.VehiclesActive > 0);
        Add(rows, "Dispatch · loaded covers delivered", Figure(summary.BagsLoaded),
            Figure(summary.BagsDelivered), summary.BagsLoaded >= summary.BagsDelivered);

        foreach (var trip in summary.Rows)
        {
            Add(rows, $"Dispatch · {trip.TripNo} stops reconcile",
                $"{Figure(trip.StopsServed)} + {Figure(trip.StopsSkipped)}",
                Figure(trip.StopsPlanned),
                trip.StopsServed + trip.StopsSkipped == trip.StopsPlanned);
        }
    }

    private static void Cost(
        List<VerificationRow> rows,
        string businessDate,
        List<RunFacts> runs)
    {
        // A zero cost per good bag is the trap an uncosted run prints; it is
        // checked on every run, not only this day's, because the defect is not
        // date-bound. A withheld cost (null) is not a zero: an unfinished run
        // has simply not priced its bags yet.
        foreach (var run in runs)
        {
            if (run.CostPerGoodBagMinor == 0d)
            {
                Add(rows, $"Run {run.RunNo} · cost withheld not zero", "0",
                    "withheld or positive", false);
            }
        }

        var todays = runs
            .Where(run => run.BusinessDate == businessDate)
            .ToList();
        if (todays.Count == 0)
        {
            Skip(rows, "Cost per good bag", $"no run dated {businessDate}");
            return;
        }

        var priced = todays.Where(run => run.CostPerGoodBagMinor is not null).ToList();
        if (priced.Count == 0)
        {
            Skip(rows, "Cost per good bag", "cost withheld on every run");
            return;
        }
        foreach (var run in priced)
        {
            Add(rows, $"Run {run.RunNo} · cost per good bag has its denominator",
                Figure(run.CostPerGoodBagMinor!.Value), null,
                run.GoodBags != 0 && run.TotalCostMinor != 0);
        }
    }

    // ------------------------------------------------------------ live reads

    private static string? LatestLiveDate(ITenantSqlDatabase db)
    {
        // One row of scalar subqueries, not a compound SELECT: Cloudflare's
        // Durable Object SQLite caps a compound SELECT at five terms, and the
        // six ledgers below would trip it at runtime (CHIGA-D-129).
        var rows = db.Exec(
            "SELECT " +
            "(SELECT MAX(business_date) FROM production_runs) AS production_runs, " +
            "(SELECT MAX(business_date) FROM dispatch_load_outs) AS dispatch_load_outs, " +
            "(SELECT MAX(business_date) FROM trip_settlements) AS trip_settlements, " +
            "(SELECT MAX(business_date) FROM sale_documents) AS sale_documents, " +
            "(SELECT MAX(business_date) FROM money_movements) AS money_movements, " +
            "(SELECT MAX(business_date) FROM stock_movements) AS stock_movements").Rows;
        if (rows.Count == 0)
        {
            return null;
        }
        var row = rows[0];
        string? latest = null;
        foreach (var column in new[]
        {
            "production_runs",
            "dispatch_load_outs",
            "trip_settlements",
            "sale_documents",
            "money_movements",
            "stock_movements",
        })
        {
            var value = row.GetNullableString(column);
            if (string.IsNullOrWhiteSpace(value))
            {
                continue;
            }
            var trimmed = value!.Trim();
            if (latest is null || string.CompareOrdinal(trimmed, latest) > 0)
            {
                latest = trimmed;
            }
        }
        return latest;
    }

    private static bool LiveDayExists(ITenantSqlDatabase db, string businessDate)
    {
        var rows = db.Exec(
            "SELECT (SELECT COUNT(*) FROM production_runs WHERE business_date = ?) + " +
            "(SELECT COUNT(*) FROM dispatch_load_outs WHERE business_date = ?) + " +
            "(SELECT COUNT(*) FROM trip_settlements WHERE business_date = ?) + " +
            "(SELECT COUNT(*) FROM sale_documents WHERE business_date = ?) + " +
            "(SELECT COUNT(*) FROM money_movements WHERE business_date = ?) + " +
            "(SELECT COUNT(*) FROM stock_movements WHERE business_date = ?) AS total",
            businessDate,
            businessDate,
            businessDate,
            businessDate,
            businessDate,
            businessDate).Rows;
        return rows.Count > 0 && rows[0].GetInt64("total") > 0;
    }

    private static DispatchSummaryResponse? LiveDispatch(
        ITenantSqlDatabase db,
        string businessDate)
    {
        var loadOutRow = db.Exec(
            "SELECT COUNT(*) AS trips, " +
            "COUNT(DISTINCT CASE WHEN TRIM(COALESCE(s.vehicle_plate, '')) <> '' " +
            "THEN s.vehicle_plate END) AS vehicles, " +
            "COALESCE(SUM(l.planned_bags), 0) AS loaded " +
            "FROM dispatch_load_outs l " +
            "LEFT JOIN dispatch_trip_snapshots s ON s.trip_no = l.trip_no COLLATE NOCASE " +
            "WHERE l.business_date = ? AND l.status = 'loaded'",
            businessDate).Rows[0];
        var settlementRow = db.Exec(
            "SELECT COUNT(*) AS trips, COUNT(DISTINCT vehicle_plate) AS vehicles, " +
            "COALESCE(SUM(loaded_bags), 0) AS loaded, " +
            "COALESCE(SUM(sold_bags), 0) AS sold, " +
            "COALESCE(SUM(returned_bags), 0) AS returned " +
            "FROM trip_settlements WHERE business_date = ?",
            businessDate).Rows[0];
        var loadOutTrips = loadOutRow.GetInt64("trips");
        var settlementTrips = settlementRow.GetInt64("trips");
        if (loadOutTrips == 0 && settlementTrips == 0)
        {
            return null;
        }

        var trips = new Dictionary<string, LiveTrip>(StringComparer.OrdinalIgnoreCase);
        LiveTrip For(string tripNo)
        {
            if (!trips.TryGetValue(tripNo, out var trip))
            {
                trip = new LiveTrip(tripNo);
                trips[tripNo] = trip;
            }
            return trip;
        }

        foreach (var row in db.Exec(
                     "SELECT l.trip_no, l.route_name, " +
                     "COALESCE(s.vehicle_plate, '') AS vehicle_plate, " +
                     "COALESCE(s.rider_name, '') AS rider_name, " +
                     "(SELECT COUNT(*) FROM dispatch_load_out_stops st " +
                     " WHERE st.trip_no = l.trip_no COLLATE NOCASE) AS stops_planned " +
                     "FROM dispatch_load_outs l " +
                     "LEFT JOIN dispatch_trip_snapshots s ON s.trip_no = l.trip_no COLLATE NOCASE " +
                     "WHERE l.business_date = ? AND l.status = 'loaded'",
                     businessDate).Rows)
        {
            var trip = For(row.GetString("trip_no"));
            trip.HasLoadOut = true;
            trip.Vehicle = row.GetString("vehicle_plate");
            trip.Rider = row.GetString("rider_name");
            trip.Route = row.GetString("route_name");
            trip.StopsPlanned = row.GetInt64("stops_planned");
        }

        foreach (var row in db.Exec(
                     "SELECT trip_no, rider_name, vehicle_plate, route_name, " +
                     "loaded_bags, sold_bags, returned_bags, value_loaded_minor, " +
                     "cash_minor, momo_minor, credit_minor, variance_minor " +
                     "FROM trip_settlements WHERE business_date = ?",
                     businessDate).Rows)
        {
            var trip = For(row.GetString("trip_no"));
            if (trip.Vehicle.Length == 0)
            {
                trip.Vehicle = row.GetString("vehicle_plate");
            }
            if (trip.Rider.Length == 0)
            {
                trip.Rider = row.GetString("rider_name");
            }
            if (trip.Route.Length == 0)
            {
                trip.Route = row.GetString("route_name");
            }
            trip.Loaded = row.GetInt64("loaded_bags");
            trip.Delivered = row.GetInt64("sold_bags");
            trip.Returned = row.GetInt64("returned_bags");
            trip.ValueLoadedMinor = row.GetInt64("value_loaded_minor");
            trip.CashMinor = row.GetInt64("cash_minor");
            trip.MomoMinor = row.GetInt64("momo_minor");
            trip.CreditMinor = row.GetInt64("credit_minor");
            trip.VarianceMinor = row.GetInt64("variance_minor");
        }

        foreach (var row in db.Exec(
                     "SELECT st.trip_no, " +
                     "SUM(CASE WHEN st.delivered_bags > 0 THEN 1 ELSE 0 END) AS served, " +
                     "SUM(CASE WHEN st.outcome = 'skipped' THEN 1 ELSE 0 END) AS skipped " +
                     "FROM trip_settlement_stops st " +
                     "JOIN trip_settlements t ON t.trip_no = st.trip_no COLLATE NOCASE " +
                     "WHERE t.business_date = ? GROUP BY st.trip_no",
                     businessDate).Rows)
        {
            var trip = For(row.GetString("trip_no"));
            trip.StopsServed = row.GetInt64("served");
            trip.StopsSkipped = row.GetInt64("skipped");
        }

        var rows = trips.Values
            .OrderBy(trip => trip.TripNo, StringComparer.OrdinalIgnoreCase)
            .Select(trip => new DispatchTripRow(
                trip.TripNo,
                trip.Rider,
                trip.Vehicle,
                trip.Route,
                trip.HasLoadOut ? trip.StopsPlanned : trip.StopsServed + trip.StopsSkipped,
                trip.StopsServed,
                trip.StopsSkipped,
                trip.Loaded,
                trip.Delivered,
                trip.Returned,
                trip.ValueLoadedMinor,
                trip.CashMinor,
                trip.MomoMinor,
                trip.CreditMinor,
                trip.VarianceMinor))
            .ToList();

        return new DispatchSummaryResponse(
            businessDate,
            loadOutTrips > 0 ? loadOutTrips : settlementTrips,
            loadOutTrips > 0
                ? loadOutRow.GetInt64("vehicles")
                : settlementRow.GetInt64("vehicles"),
            rows.Sum(row => row.StopsPlanned),
            rows.Sum(row => row.StopsServed),
            rows.Sum(row => row.StopsSkipped),
            loadOutTrips > 0
                ? loadOutRow.GetInt64("loaded")
                : settlementRow.GetInt64("loaded"),
            settlementRow.GetInt64("sold"),
            settlementRow.GetInt64("returned"),
            rows);
    }

    // --------------------------------------------------------- shared facts

    private sealed record TermFacts(string Name, string Operator, long Value);

    private sealed record CloseFacts(
        long BagsLeft,
        long BagsRight,
        long BagsDifference,
        bool BagsBalanced,
        int BagsTerms,
        long MoneyLeft,
        long MoneyRight,
        long MoneyDifference,
        bool MoneyBalanced,
        List<TermFacts> MoneyTerms,
        long InStock,
        long InCash,
        long InDebt,
        long DebtorsRowsTotal,
        long ClosingDepotBags);

    private sealed record RunFacts(
        string BusinessDate,
        string RunNo,
        long GoodBags,
        long TotalCostMinor,
        double? CostPerGoodBagMinor);

    private static CloseFacts Facts(DayCloseResponse close) => new(
        close.Bags.LeftMinorOrQty,
        close.Bags.RightMinorOrQty,
        close.Bags.DifferenceMinorOrQty,
        close.Bags.Balanced,
        close.Bags.Terms.Count,
        close.Money.LeftMinorOrQty,
        close.Money.RightMinorOrQty,
        close.Money.DifferenceMinorOrQty,
        close.Money.Balanced,
        close.Money.Terms
            .Select(term => new TermFacts(term.Name, term.Operator, term.Value))
            .ToList(),
        close.Positions.InStockMinor,
        close.Positions.InCashMinor,
        close.Positions.InDebtMinor,
        close.DebtorsRowsTotalMinor,
        close.ClosingDepotBags);

    private static CloseFacts Facts(DayCloseReportResponse close) => new(
        close.Bags.LeftMinorOrQty,
        close.Bags.RightMinorOrQty,
        close.Bags.DifferenceMinorOrQty,
        close.Bags.Balanced,
        close.Bags.Terms.Count,
        close.Money.LeftMinorOrQty,
        close.Money.RightMinorOrQty,
        close.Money.DifferenceMinorOrQty,
        close.Money.Balanced,
        close.Money.Terms
            .Select(term => new TermFacts(term.Name, term.Operator, term.Value))
            .ToList(),
        close.Positions.InStockMinor,
        close.Positions.InCashMinor,
        close.Positions.InDebtMinor,
        close.DebtorsRowsTotalMinor,
        close.ClosingDepotBags);

    private sealed class LiveTrip
    {
        public LiveTrip(string tripNo)
        {
            TripNo = tripNo;
        }

        public string TripNo { get; }
        public bool HasLoadOut { get; set; }
        public string Rider { get; set; } = string.Empty;
        public string Vehicle { get; set; } = string.Empty;
        public string Route { get; set; } = string.Empty;
        public long StopsPlanned { get; set; }
        public long StopsServed { get; set; }
        public long StopsSkipped { get; set; }
        public long Loaded { get; set; }
        public long Delivered { get; set; }
        public long Returned { get; set; }
        public long ValueLoadedMinor { get; set; }
        public long CashMinor { get; set; }
        public long MomoMinor { get; set; }
        public long CreditMinor { get; set; }
        public long VarianceMinor { get; set; }
    }
}

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(VerificationResponse))]
[JsonSerializable(typeof(VerificationRow))]
public partial class VerificationJsonContext : JsonSerializerContext;
