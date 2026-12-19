using System.Globalization;

namespace Chiga.Core;

/// <summary>
/// Live daily dispatch and batch delivery list. The day view reads confirmed
/// load-out snapshots and the append-only batch allocation rows; the delivery
/// list is the distribution record for one batch, grouped in service order.
/// </summary>
public sealed class DispatchOpsStore
{
    private readonly ITenantSqlDatabase _db;
    private readonly Func<DateTimeOffset> _clock;

    public DispatchOpsStore(ITenantSqlDatabase db, Func<DateTimeOffset>? clock = null)
    {
        _db = db ?? throw new ArgumentNullException(nameof(db));
        _clock = clock ?? (() => DateTimeOffset.UtcNow);
    }

    public DailyDispatchResponse GetDaily(string? date)
    {
        EnsureReady();
        var businessDate = string.IsNullOrWhiteSpace(date)
            ? Today()
            : NormalizeDate(date, "Dispatch · date invalid");
        var rows = new List<DailyDispatchTripResponse>();
        foreach (var row in _db.Exec(
                     "SELECT l.trip_no, l.route_name, l.route_version, l.status, " +
                     "l.planned_bags, l.credit_minor, l.total_value_minor, " +
                     "COALESCE(s.rider_name, '') AS rider_name, " +
                     "COALESCE(s.vehicle_plate, '') AS vehicle_plate " +
                     "FROM dispatch_load_outs l " +
                     "LEFT JOIN dispatch_trip_snapshots s ON s.trip_no = l.trip_no COLLATE NOCASE " +
                     "WHERE l.business_date = ? AND l.status = 'loaded' " +
                     "ORDER BY l.trip_no COLLATE NOCASE",
                     businessDate).Rows)
        {
            var tripNo = row.GetString("trip_no");
            var tripStopsPlanned = _db.Exec(
                "SELECT COUNT(*) AS n FROM dispatch_load_out_stops WHERE trip_no = ? COLLATE NOCASE",
                tripNo).Rows[0].GetInt64("n");
            var delivered = _db.Exec(
                "SELECT COALESCE(SUM(bags), 0) AS bags FROM production_batch_allocations " +
                "WHERE trip_no = ? COLLATE NOCASE AND kind = 'delivered'",
                tripNo).Rows[0].GetInt64("bags");
            var returned = _db.Exec(
                "SELECT COALESCE(SUM(bags), 0) AS bags FROM production_batch_allocations " +
                "WHERE trip_no = ? COLLATE NOCASE AND kind = 'unsold_return'",
                tripNo).Rows[0].GetInt64("bags");
            var served = _db.Exec(
                "SELECT COUNT(DISTINCT stop_seq) AS n FROM production_batch_allocations " +
                "WHERE trip_no = ? COLLATE NOCASE AND kind = 'delivered' AND bags > 0 " +
                "AND stop_seq IS NOT NULL",
                tripNo).Rows[0].GetInt64("n");
            var skipped = Math.Max(0, tripStopsPlanned - served);
            var settlementRows = _db.Exec(
                "SELECT s.cash_minor, s.momo_minor, s.credit_minor, s.variance_minor, " +
                "COALESCE(d.decision_no, '') AS decision_no " +
                "FROM trip_settlements s LEFT JOIN approval_decisions d " +
                "ON d.kind = 'variance' AND d.subject = s.trip_no COLLATE NOCASE " +
                "WHERE s.trip_no = ? COLLATE NOCASE LIMIT 1",
                tripNo).Rows;
            var status = row.GetString("status");
            var creditMinor = row.GetInt64("credit_minor");
            long cashMinor = 0;
            long momoMinor = 0;
            long varianceMinor = 0;
            if (settlementRows.Count > 0)
            {
                var settlement = settlementRows[0];
                cashMinor = settlement.GetInt64("cash_minor");
                momoMinor = settlement.GetInt64("momo_minor");
                creditMinor = settlement.GetInt64("credit_minor");
                varianceMinor = settlement.GetInt64("variance_minor");
                status = varianceMinor == 0
                    ? "settled"
                    : string.IsNullOrWhiteSpace(settlement.GetString("decision_no"))
                        ? "variance pending"
                        : "variance approved";
            }
            rows.Add(new DailyDispatchTripResponse(
                tripNo,
                row.GetString("rider_name"),
                row.GetString("vehicle_plate"),
                row.GetString("route_name"),
                (int)row.GetInt64("route_version"),
                status,
                tripStopsPlanned,
                served,
                skipped,
                row.GetInt64("planned_bags"),
                delivered,
                returned,
                row.GetInt64("total_value_minor"),
                cashMinor,
                momoMinor,
                creditMinor,
                varianceMinor));
        }

        var stopsPlanned = rows.Sum(row => row.StopsPlanned);
        var stopsServed = rows.Sum(row => row.StopsServed);
        var stopsSkipped = rows.Sum(row => row.StopsSkipped);
        var bagsLoaded = rows.Sum(row => row.Loaded);
        var bagsDelivered = rows.Sum(row => row.Delivered);
        var bagsReturned = rows.Sum(row => row.Returned);
        var checks = new List<DispatchOpsCheckResponse>
        {
            new(
                $"Check · {stopsServed} served + {stopsSkipped} skipped = {stopsPlanned} stops",
                stopsPlanned.ToString(CultureInfo.InvariantCulture),
                stopsServed + stopsSkipped == stopsPlanned),
            new(
                $"Check · {bagsDelivered} delivered + {bagsReturned} returned = {bagsLoaded} loaded",
                bagsLoaded.ToString(CultureInfo.InvariantCulture),
                bagsDelivered + bagsReturned == bagsLoaded),
            new(
                $"Check · {rows.Count} trips · {bagsLoaded} bags loaded",
                bagsLoaded.ToString(CultureInfo.InvariantCulture),
                rows.Count > 0),
        };
        return new DailyDispatchResponse(
            businessDate,
            rows.Count,
            rows.Select(row => row.Vehicle)
                .Where(vehicle => !string.IsNullOrWhiteSpace(vehicle))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .Count(),
            stopsPlanned,
            stopsServed,
            stopsSkipped,
            bagsLoaded,
            bagsDelivered,
            bagsReturned,
            rows.Sum(row => row.ValueLoadedMinor),
            rows.Sum(row => row.CashMinor),
            rows.Sum(row => row.MomoMinor),
            rows.Sum(row => row.CreditMinor),
            rows.Sum(row => row.VarianceMinor),
            rows,
            checks);
    }

    public DeliveryListResponse GetDeliveryList(string? batchCode, string? actor)
    {
        EnsureReady();
        var normalized = (batchCode ?? string.Empty).Trim();
        if (normalized.Length == 0)
        {
            throw new ConfigurationRefusalException(404, "Batch · not found");
        }
        var batchRows = _db.Exec(
            "SELECT b.batch_code, b.run_no, b.product_name, b.expiry_date " +
            "FROM production_batches b WHERE b.batch_code = ? COLLATE NOCASE",
            normalized).Rows;
        if (batchRows.Count == 0)
        {
            throw new ConfigurationRefusalException(404, "Batch · not found");
        }
        var batch = batchRows[0];
        var canonicalBatch = batch.GetString("batch_code");
        var recallRows = _db.Exec(
            "SELECT recall_no FROM production_recalls WHERE batch_code = ? COLLATE NOCASE " +
            "ORDER BY raised_at DESC LIMIT 1",
            canonicalBatch).Rows;
        var recallNo = recallRows.Count == 0
            ? null
            : NullIfBlank(recallRows[0].GetNullableString("recall_no"));

        var rows = new List<DeliveryListRowResponse>();
        var sequence = 1;
        foreach (var row in _db.Exec(
                     "SELECT a.id, a.trip_no, a.stop_seq, a.customer_code, a.customer_name, " +
                     "a.vehicle_plate, a.rider_name, a.bags, a.occurred_on, " +
                     "COALESCE(" +
                     "(SELECT d.doc_no FROM sale_documents d WHERE d.trip_no = a.trip_no COLLATE NOCASE " +
                     "AND d.stop_seq = a.stop_seq AND d.doc_type = 'sale_receipt' LIMIT 1), " +
                     "(SELECT d.doc_no FROM sale_documents d WHERE d.trip_no = a.trip_no COLLATE NOCASE " +
                     "AND d.stop_seq = a.stop_seq AND d.doc_type = 'invoice' LIMIT 1), " +
                     "a.documents) AS documents, " +
                     "COALESCE(s.route_name, l.route_name, '') AS route_name " +
                     "FROM production_batch_allocations a " +
                     "LEFT JOIN dispatch_trip_snapshots s ON s.trip_no = a.trip_no COLLATE NOCASE " +
                     "LEFT JOIN dispatch_load_outs l ON l.trip_no = a.trip_no COLLATE NOCASE " +
                     "WHERE a.batch_code = ? COLLATE NOCASE AND a.kind = 'delivered' " +
                     "AND a.bags > 0 ORDER BY a.trip_no COLLATE NOCASE, a.stop_seq, a.id",
                     canonicalBatch).Rows)
        {
            rows.Add(new DeliveryListRowResponse(
                sequence++,
                row.GetString("customer_code"),
                row.GetString("customer_name"),
                row.GetString("route_name"),
                row.GetString("trip_no"),
                row.GetString("vehicle_plate"),
                row.GetString("rider_name"),
                row.GetString("occurred_on"),
                (int)row.GetInt64("bags"),
                NullIfBlank(row.GetNullableString("documents"))));
        }

        var deliveredTotal = (int)_db.Exec(
            "SELECT COALESCE(SUM(bags), 0) AS bags FROM production_batch_allocations " +
            "WHERE batch_code = ? COLLATE NOCASE AND kind = 'delivered'",
            canonicalBatch).Rows[0].GetInt64("bags");
        var bags = rows.Sum(row => row.Bags);
        var customers = rows.Select(row => row.CustomerCode)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Count();
        var trips = rows.Select(row => row.TripNo)
            .Where(trip => !string.IsNullOrWhiteSpace(trip))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Count();
        var vehicles = rows.Select(row => row.VehiclePlate)
            .Where(plate => !string.IsNullOrWhiteSpace(plate))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Count();
        var documents = rows.Count(row => !string.IsNullOrWhiteSpace(row.Documents));
        var served = rows.Count;
        var checks = new List<DispatchOpsCheckResponse>
        {
            new(
                $"Check · {bags} bags listed = {deliveredTotal} delivered",
                bags.ToString(CultureInfo.InvariantCulture),
                bags == deliveredTotal),
            new(
                $"Check · {documents} documents = {served} served stops",
                served.ToString(CultureInfo.InvariantCulture),
                documents == served),
        };
        return new DeliveryListResponse(
            canonicalBatch,
            batch.GetString("run_no"),
            batch.GetString("product_name"),
            batch.GetString("expiry_date"),
            bags,
            customers,
            recallNo,
            recallNo is null ? "Distribution record" : $"Recall · {recallNo}",
            Now(),
            string.IsNullOrWhiteSpace(actor) ? "System" : actor.Trim(),
            rows,
            new DeliveryListTotalsResponse(customers, trips, vehicles, bags, documents),
            checks);
    }

    private static string NormalizeDate(string? value, string refusal)
    {
        var trimmed = (value ?? string.Empty).Trim();
        if (!DateOnly.TryParseExact(
                trimmed,
                "yyyy-MM-dd",
                CultureInfo.InvariantCulture,
                DateTimeStyles.None,
                out var parsed))
        {
            throw new ConfigurationRefusalException(422, refusal);
        }
        return parsed.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
    }

    private static string? NullIfBlank(string? value)
        => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private void EnsureReady() => TenantMigrations.ApplyPending(_db, _clock);

    private string Today()
        => DateOnly.FromDateTime(_clock().UtcDateTime)
            .ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    private string Now() => _clock().ToString("O");
}
