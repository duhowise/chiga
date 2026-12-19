using System.Globalization;

namespace Chiga.Core;

/// <summary>
/// Posted trip settlement. The document is computed from the load-out
/// snapshot, the supervisor's stop outcomes and the append-only batch
/// allocation ledger; once posted it is locked and emits its own checks.
/// </summary>
public sealed class SettlementStore
{
    private static readonly string[] Outcomes = { "served", "partial", "skipped" };
    private static readonly string[] VarianceReasons =
    {
        "cash_short", "cash_over", "short_delivery", "unsold",
    };
    private static readonly IReadOnlyDictionary<string, string> VarianceLabels =
        new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["cash_short"] = "Cash short",
            ["cash_over"] = "Cash over",
            ["short_delivery"] = "Short delivery",
            ["unsold"] = "Unsold",
        };

    private readonly ITenantSqlDatabase _db;
    private readonly Func<DateTimeOffset> _clock;

    public SettlementStore(ITenantSqlDatabase db, Func<DateTimeOffset>? clock = null)
    {
        _db = db ?? throw new ArgumentNullException(nameof(db));
        _clock = clock ?? (() => DateTimeOffset.UtcNow);
    }

    public TripSettlementResponse Get(string? tripNo)
    {
        EnsureReady();
        var normalized = (tripNo ?? string.Empty).Trim();
        if (normalized.Length == 0)
        {
            throw new ConfigurationRefusalException(404, "Settlement · not found");
        }
        var rows = _db.Exec(
            "SELECT * FROM trip_settlements WHERE trip_no = ? COLLATE NOCASE",
            normalized).Rows;
        if (rows.Count == 0)
        {
            var loadOut = _db.Exec(
                "SELECT trip_no FROM dispatch_load_outs WHERE trip_no = ? COLLATE NOCASE",
                normalized).Rows;
            throw new ConfigurationRefusalException(
                404,
                loadOut.Count == 0 ? "Settlement · not found" : "Settlement · not posted");
        }
        return ReadResponse(rows[0]);
    }

    public TripSettlementResponse Post(
        string? tripNo,
        TripSettlementPostRequest? request,
        string? actor)
    {
        EnsureReady();
        if (request is null)
        {
            throw new ConfigurationRefusalException(400, "Settlement · unreadable");
        }
        var normalized = (tripNo ?? string.Empty).Trim();
        if (normalized.Length == 0)
        {
            throw new ConfigurationRefusalException(404, "Settlement · not found");
        }
        var loadOutRows = _db.Exec(
            "SELECT l.trip_no, l.business_date, l.route_name, l.route_version, l.status, " +
            "l.planned_bags, l.total_value_minor, " +
            "COALESCE(s.rider_code, '') AS rider_code, " +
            "COALESCE(s.rider_name, '') AS rider_name, " +
            "COALESCE(s.vehicle_plate, '') AS vehicle_plate, " +
            "COALESCE(s.vehicle_type, '') AS vehicle_type " +
            "FROM dispatch_load_outs l " +
            "LEFT JOIN dispatch_trip_snapshots s ON s.trip_no = l.trip_no COLLATE NOCASE " +
            "WHERE l.trip_no = ? COLLATE NOCASE",
            normalized).Rows;
        if (loadOutRows.Count == 0)
        {
            throw new ConfigurationRefusalException(404, "Settlement · not found");
        }
        var loadOut = loadOutRows[0];
        var canonicalTrip = loadOut.GetString("trip_no");
        OpeningBalanceStore.EnsurePostingOpen(_db, loadOut.GetString("business_date"));
        if (loadOut.GetString("status") != "loaded")
        {
            throw new ConfigurationRefusalException(422, "Settlement · trip not loaded");
        }
        if (_db.Exec(
                "SELECT trip_no FROM trip_settlements WHERE trip_no = ? COLLATE NOCASE",
                canonicalTrip).Rows.Count > 0)
        {
            throw new ConfigurationRefusalException(409, "Settlement · already posted");
        }

        var hasExplicitAllocations = _db.Exec(
            "SELECT COUNT(*) AS n FROM production_batch_allocations " +
            "WHERE trip_no = ? COLLATE NOCASE AND kind IN ('delivered', 'unsold_return')",
            canonicalTrip).Rows[0].GetInt64("n") > 0;
        var derivedPool = hasExplicitAllocations
            ? new List<DerivedBatchPool>()
            : LoadDerivedPool(canonicalTrip);
        var loadOutStops = _db.Exec(
            "SELECT seq, customer_code, customer_name, planned_bags, unit_price_minor, " +
            "planned_value_minor, credit_bags, credit_minor " +
            "FROM dispatch_load_out_stops WHERE trip_no = ? COLLATE NOCASE ORDER BY seq",
            canonicalTrip).Rows;
        if (loadOutStops.Count == 0)
        {
            throw new ConfigurationRefusalException(422, "Settlement · stop required");
        }

        var requestedStops = MapStops(request.Stops, loadOutStops);
        var settledBy = string.IsNullOrWhiteSpace(actor) ? "Supervisor" : actor.Trim();
        if (settledBy.Length > 160)
        {
            throw new ConfigurationRefusalException(422, "Settlement · actor too long");
        }
        var varianceReason = NullIfBlank(request.VarianceReason)?.ToLowerInvariant();
        var varianceNote = NullIfBlank(request.VarianceNote);
        if (varianceNote is not null && varianceNote.Length > 500)
        {
            throw new ConfigurationRefusalException(422, "Settlement · note too long");
        }

        var stops = new List<PostedStop>();
        foreach (var stopRow in loadOutStops)
        {
            var seq = (int)stopRow.GetInt64("seq");
            var stopRequest = requestedStops[seq];
            var planned = (int)stopRow.GetInt64("planned_bags");
            var unitPrice = stopRow.GetInt64("unit_price_minor");
            var loadOutCreditMinor = stopRow.GetInt64("credit_minor");
            var outcome = (stopRequest.Outcome ?? string.Empty).Trim().ToLowerInvariant();
            if (outcome.Length == 0)
            {
                throw new ConfigurationRefusalException(422, "Settlement · outcome required");
            }
            if (!Outcomes.Contains(outcome, StringComparer.Ordinal))
            {
                throw new ConfigurationRefusalException(422, "Settlement · outcome invalid");
            }
            if (stopRequest.DeliveredBags is null || stopRequest.ReturnedBags is null)
            {
                throw new ConfigurationRefusalException(422, "Settlement · bags required");
            }
            var delivered = stopRequest.DeliveredBags.Value;
            var returned = stopRequest.ReturnedBags.Value;
            if (delivered < 0 || returned < 0)
            {
                throw new ConfigurationRefusalException(422, "Settlement · bags invalid");
            }
            var bagsValid = outcome switch
            {
                "served" => delivered == planned && returned == 0,
                "partial" => delivered > 0 && returned > 0 && delivered + returned == planned,
                "skipped" => delivered == 0 && returned == planned,
                _ => false,
            };
            if (!bagsValid)
            {
                throw new ConfigurationRefusalException(422, "Settlement · outcome invalid");
            }
            if (stopRequest.CashMinor is null
                || stopRequest.MomoMinor is null
                || stopRequest.CreditMinor is null)
            {
                throw new ConfigurationRefusalException(422, "Settlement · amount required");
            }
            var cash = stopRequest.CashMinor.Value;
            var momo = stopRequest.MomoMinor.Value;
            var credit = stopRequest.CreditMinor.Value;
            if (cash < 0 || momo < 0 || credit < 0)
            {
                throw new ConfigurationRefusalException(422, "Settlement · amount invalid");
            }
            if (credit != loadOutCreditMinor)
            {
                throw new ConfigurationRefusalException(422, "Settlement · credit mismatch");
            }
            var returnReason = NullIfBlank(stopRequest.ReturnReason)?.ToLowerInvariant();
            var skipReason = NullIfBlank(stopRequest.SkipReason)?.ToLowerInvariant();
            if ((returnReason?.Length ?? 0) > 64 || (skipReason?.Length ?? 0) > 64)
            {
                throw new ConfigurationRefusalException(422, "Settlement · reason too long");
            }
            var saleValue = delivered * unitPrice;
            var unsold = returned * unitPrice;
            // Signed variance: money collected minus value sold. Negative is a
            // cash short, positive is cash over; it is never netted to zero.
            var shortfall = cash + momo + credit - saleValue;
            List<SettlementBatchResponse> allocations;
            if (hasExplicitAllocations)
            {
                allocations = ReadAllocationBatches(canonicalTrip, seq);
                if (allocations.Sum(item => item.DeliveredBags) != delivered
                    || allocations.Sum(item => item.ReturnedBags) != returned)
                {
                    throw new ConfigurationRefusalException(422, "Settlement · allocations disagree");
                }
            }
            else
            {
                allocations = DeriveAllocations(derivedPool, delivered, returned);
            }
            stops.Add(new PostedStop(
                seq,
                stopRow.GetString("customer_code"),
                stopRow.GetString("customer_name"),
                planned,
                outcome,
                delivered,
                returned,
                returnReason,
                skipReason,
                (int)stopRow.GetInt64("credit_bags"),
                unitPrice,
                saleValue,
                cash,
                momo,
                credit,
                unsold,
                shortfall,
                allocations,
                !hasExplicitAllocations));
        }

        var loadedBags = (int)loadOut.GetInt64("planned_bags");
        var soldBags = stops.Sum(stop => stop.DeliveredBags);
        var returnedBags = stops.Sum(stop => stop.ReturnedBags);
        var creditBags = stops.Sum(stop => stop.CreditBags);
        var valueLoaded = loadOut.GetInt64("total_value_minor");
        var cashTotal = stops.Sum(stop => stop.CashMinor);
        var momoTotal = stops.Sum(stop => stop.MomoMinor);
        var creditTotal = stops.Sum(stop => stop.CreditMinor);
        var unsoldTotal = stops.Sum(stop => stop.UnsoldMinor);
        var accounted = cashTotal + momoTotal + creditTotal + unsoldTotal;
        var variance = stops.Sum(stop => stop.ShortfallMinor);
        if (accounted - variance != valueLoaded)
        {
            throw new ConfigurationRefusalException(422, "Settlement · does not tie");
        }
        if (variance != 0)
        {
            if (varianceReason is null)
            {
                throw new ConfigurationRefusalException(422, "Settlement · variance reason required");
            }
            if (!VarianceReasons.Contains(varianceReason, StringComparer.Ordinal))
            {
                throw new ConfigurationRefusalException(422, "Settlement · variance reason invalid");
            }
            if (varianceNote is null)
            {
                throw new ConfigurationRefusalException(422, "Settlement · variance note required");
            }
        }
        else if (varianceReason is not null || varianceNote is not null)
        {
            throw new ConfigurationRefusalException(422, "Settlement · variance reason invalid");
        }

        var now = _clock().ToString("O");
        var status = variance == 0 ? "settled" : "variance pending";
        var taxCode = ResolveTaxCode(canonicalTrip);
        _db.Exec(
            "INSERT INTO trip_settlements(" +
            "trip_no, business_date, route_name, route_version, rider_code, rider_name, " +
            "vehicle_plate, vehicle_type, status, loaded_bags, sold_bags, returned_bags, " +
            "credit_bags, damaged_bags, value_loaded_minor, cash_minor, momo_minor, " +
            "credit_minor, unsold_minor, discounts_minor, price_overrides_minor, tax_minor, " +
            "tax_code, accounted_minor, variance_minor, variance_reason, variance_note, " +
            "settled_at, settled_by, created_at) " +
            "VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, 0, ?, ?, ?, ?, ?, 0, 0, 0, ?, ?, ?, ?, ?, ?, ?, ?)",
            canonicalTrip,
            loadOut.GetString("business_date"),
            loadOut.GetString("route_name"),
            (int)loadOut.GetInt64("route_version"),
            loadOut.GetString("rider_code"),
            loadOut.GetString("rider_name"),
            loadOut.GetString("vehicle_plate"),
            loadOut.GetString("vehicle_type"),
            status,
            loadedBags,
            soldBags,
            returnedBags,
            creditBags,
            valueLoaded,
            cashTotal,
            momoTotal,
            creditTotal,
            unsoldTotal,
            taxCode,
            accounted,
            variance,
            varianceReason,
            varianceNote,
            now,
            settledBy,
            now);
        foreach (var stop in stops)
        {
            _db.Exec(
                "INSERT INTO trip_settlement_stops(" +
                "trip_no, seq, customer_code, customer_name, planned_bags, outcome, " +
                "delivered_bags, returned_bags, return_reason, skip_reason, credit_bags, " +
                "unit_price_minor, sale_value_minor, cash_minor, momo_minor, credit_minor, " +
                "unsold_minor, shortfall_minor) " +
                "VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?)",
                canonicalTrip,
                stop.Sequence,
                stop.CustomerCode,
                stop.CustomerName,
                stop.PlannedBags,
                stop.Outcome,
                stop.DeliveredBags,
                stop.ReturnedBags,
                stop.ReturnReason,
                stop.SkipReason,
                stop.CreditBags,
                stop.UnitPriceMinor,
                stop.SaleValueMinor,
                stop.CashMinor,
                stop.MomoMinor,
                stop.CreditMinor,
                stop.UnsoldMinor,
                stop.ShortfallMinor);
            var batchSeq = 1;
            foreach (var batch in stop.Batches)
            {
                _db.Exec(
                    "INSERT INTO trip_settlement_batches(" +
                    "trip_no, stop_seq, seq, batch_code, delivered_bags, returned_bags) " +
                    "VALUES (?, ?, ?, ?, ?, ?)",
                    canonicalTrip,
                    stop.Sequence,
                    batchSeq++,
                    batch.BatchCode,
                    batch.DeliveredBags,
                    batch.ReturnedBags);
            }
            if (stop.DerivedAllocations)
            {
                foreach (var batch in stop.Batches)
                {
                    if (batch.DeliveredBags > 0)
                    {
                        InsertDerivedAllocation(
                            canonicalTrip,
                            stop,
                            batch.BatchCode,
                            "delivered",
                            batch.DeliveredBags,
                            (long)batch.DeliveredBags * stop.UnitPriceMinor,
                            loadOut.GetString("business_date"),
                            loadOut.GetString("vehicle_plate"),
                            loadOut.GetString("rider_name"),
                            settledBy,
                            now);
                    }
                    if (batch.ReturnedBags > 0)
                    {
                        InsertDerivedAllocation(
                            canonicalTrip,
                            stop,
                            batch.BatchCode,
                            "unsold_return",
                            batch.ReturnedBags,
                            null,
                            loadOut.GetString("business_date"),
                            loadOut.GetString("vehicle_plate"),
                            loadOut.GetString("rider_name"),
                            settledBy,
                            now);
                    }
                }
            }
        }
        new SaleDocumentStore(_db, _clock).EnsureForTrip(canonicalTrip, settledBy);
        new CashBookStore(_db, _clock).EnsureFromSettlement(canonicalTrip, settledBy);
        return Get(canonicalTrip)!;
    }

    private Dictionary<int, SettlementStopPostRequest> MapStops(
        List<SettlementStopPostRequest>? requestStops,
        IReadOnlyList<TenantSqlRow> loadOutStops)
    {
        if (requestStops is null)
        {
            throw new ConfigurationRefusalException(422, "Settlement · stop required");
        }
        var known = loadOutStops
            .Select(row => (int)row.GetInt64("seq"))
            .ToHashSet();
        var result = new Dictionary<int, SettlementStopPostRequest>();
        foreach (var stop in requestStops)
        {
            if (stop is null || stop.Seq is null || stop.Seq.Value <= 0)
            {
                throw new ConfigurationRefusalException(422, "Settlement · stop required");
            }
            var seq = stop.Seq.Value;
            if (!known.Contains(seq))
            {
                throw new ConfigurationRefusalException(422, "Settlement · stop not found");
            }
            if (!result.TryAdd(seq, stop))
            {
                throw new ConfigurationRefusalException(422, "Settlement · stop duplicate");
            }
        }
        if (result.Count != known.Count)
        {
            throw new ConfigurationRefusalException(422, "Settlement · stop required");
        }
        return result;
    }

    private List<DerivedBatchPool> LoadDerivedPool(string tripNo)
    {
        var pool = new List<DerivedBatchPool>();
        foreach (var row in _db.Exec(
                     "SELECT batch_code, bags FROM dispatch_load_out_batches " +
                     "WHERE trip_no = ? COLLATE NOCASE ORDER BY expiry_date, seq",
                     tripNo).Rows)
        {
            var bags = (int)row.GetInt64("bags");
            if (bags > 0)
            {
                pool.Add(new DerivedBatchPool
                {
                    BatchCode = row.GetString("batch_code"),
                    Remaining = bags,
                });
            }
        }
        return pool;
    }

    private static List<SettlementBatchResponse> DeriveAllocations(
        List<DerivedBatchPool> pool,
        int delivered,
        int returned)
    {
        var result = new List<SettlementBatchResponse>();
        var deliverLeft = delivered;
        var returnLeft = returned;
        foreach (var batch in pool)
        {
            if (deliverLeft <= 0)
            {
                break;
            }
            if (batch.Remaining <= 0)
            {
                continue;
            }
            var take = Math.Min(deliverLeft, batch.Remaining);
            batch.Remaining -= take;
            deliverLeft -= take;
            AddDerivedBatch(result, batch.BatchCode, take, 0);
        }
        foreach (var batch in pool)
        {
            if (returnLeft <= 0)
            {
                break;
            }
            if (batch.Remaining <= 0)
            {
                continue;
            }
            var take = Math.Min(returnLeft, batch.Remaining);
            batch.Remaining -= take;
            returnLeft -= take;
            AddDerivedBatch(result, batch.BatchCode, 0, take);
        }
        if (deliverLeft > 0 || returnLeft > 0)
        {
            throw new ConfigurationRefusalException(422, "Settlement · allocations disagree");
        }
        return result;
    }

    private static void AddDerivedBatch(
        List<SettlementBatchResponse> result,
        string batchCode,
        int delivered,
        int returned)
    {
        var index = result.FindIndex(item =>
            string.Equals(item.BatchCode, batchCode, StringComparison.OrdinalIgnoreCase));
        if (index >= 0)
        {
            var existing = result[index];
            result[index] = existing with
            {
                DeliveredBags = existing.DeliveredBags + delivered,
                ReturnedBags = existing.ReturnedBags + returned,
            };
            return;
        }
        result.Add(new SettlementBatchResponse(batchCode, delivered, returned));
    }

    private void InsertDerivedAllocation(
        string tripNo,
        PostedStop stop,
        string batchCode,
        string kind,
        int bags,
        long? valueMinor,
        string occurredOn,
        string vehiclePlate,
        string riderName,
        string actor,
        string now)
    {
        _db.Exec(
            "INSERT INTO production_batch_allocations(" +
            "batch_code, kind, bags, trip_no, stop_seq, customer_code, customer_name, " +
            "vehicle_plate, rider_name, documents, value_minor, occurred_on, created_by, created_at) " +
            "VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, NULL, ?, ?, ?, ?)",
            batchCode,
            kind,
            bags,
            tripNo,
            stop.Sequence,
            stop.CustomerCode,
            stop.CustomerName,
            vehiclePlate,
            riderName,
            valueMinor,
            occurredOn,
            actor,
            now);
    }

    private List<SettlementBatchResponse> ReadAllocationBatches(string tripNo, int seq)
    {
        var rows = _db.Exec(
            "SELECT batch_code, " +
            "COALESCE(SUM(CASE WHEN kind = 'delivered' THEN bags ELSE 0 END), 0) AS delivered_bags, " +
            "COALESCE(SUM(CASE WHEN kind = 'unsold_return' THEN bags ELSE 0 END), 0) AS returned_bags " +
            "FROM production_batch_allocations " +
            "WHERE trip_no = ? COLLATE NOCASE AND stop_seq = ? " +
            "AND kind IN ('delivered', 'unsold_return') " +
            "GROUP BY batch_code COLLATE NOCASE " +
            "HAVING delivered_bags > 0 OR returned_bags > 0 " +
            "ORDER BY batch_code COLLATE NOCASE",
            tripNo,
            seq).Rows;
        var result = new List<SettlementBatchResponse>();
        foreach (var row in rows)
        {
            result.Add(new SettlementBatchResponse(
                row.GetString("batch_code"),
                (int)row.GetInt64("delivered_bags"),
                (int)row.GetInt64("returned_bags")));
        }
        return result;
    }

    private TripSettlementResponse ReadResponse(TenantSqlRow row)
    {
        var tripNo = row.GetString("trip_no");
        var batchesByStop = new Dictionary<int, List<SettlementBatchResponse>>();
        foreach (var batchRow in _db.Exec(
                     "SELECT stop_seq, batch_code, delivered_bags, returned_bags " +
                     "FROM trip_settlement_batches WHERE trip_no = ? COLLATE NOCASE " +
                     "ORDER BY stop_seq, seq",
                     tripNo).Rows)
        {
            var seq = (int)batchRow.GetInt64("stop_seq");
            if (!batchesByStop.TryGetValue(seq, out var list))
            {
                list = new List<SettlementBatchResponse>();
                batchesByStop[seq] = list;
            }
            list.Add(new SettlementBatchResponse(
                batchRow.GetString("batch_code"),
                (int)batchRow.GetInt64("delivered_bags"),
                (int)batchRow.GetInt64("returned_bags")));
        }

        var stops = new List<SettlementStopResponse>();
        foreach (var stopRow in _db.Exec(
                     "SELECT * FROM trip_settlement_stops WHERE trip_no = ? COLLATE NOCASE ORDER BY seq",
                     tripNo).Rows)
        {
            var seq = (int)stopRow.GetInt64("seq");
            stops.Add(new SettlementStopResponse(
                seq,
                stopRow.GetString("customer_code"),
                stopRow.GetString("customer_name"),
                (int)stopRow.GetInt64("planned_bags"),
                stopRow.GetString("outcome"),
                (int)stopRow.GetInt64("delivered_bags"),
                (int)stopRow.GetInt64("returned_bags"),
                stopRow.GetNullableString("return_reason"),
                stopRow.GetNullableString("skip_reason"),
                (int)stopRow.GetInt64("credit_bags"),
                stopRow.GetInt64("unit_price_minor"),
                stopRow.GetInt64("sale_value_minor"),
                stopRow.GetInt64("cash_minor"),
                stopRow.GetInt64("momo_minor"),
                stopRow.GetInt64("credit_minor"),
                stopRow.GetInt64("unsold_minor"),
                stopRow.GetInt64("shortfall_minor"),
                batchesByStop.TryGetValue(seq, out var batches)
                    ? batches
                    : new List<SettlementBatchResponse>()));
        }

        var loadBatches = new List<SettlementLoadBatchResponse>();
        foreach (var batchRow in _db.Exec(
                     "SELECT batch_code, expiry_date, bags, unit_cost_minor, currency " +
                     "FROM dispatch_load_out_batches WHERE trip_no = ? COLLATE NOCASE ORDER BY seq",
                     tripNo).Rows)
        {
            loadBatches.Add(new SettlementLoadBatchResponse(
                batchRow.GetString("batch_code"),
                batchRow.GetString("expiry_date"),
                (int)batchRow.GetInt64("bags"),
                batchRow.GetInt64("unit_cost_minor"),
                batchRow.GetString("currency")));
        }

        var loaded = (int)row.GetInt64("loaded_bags");
        var sold = (int)row.GetInt64("sold_bags");
        var returned = (int)row.GetInt64("returned_bags");
        var creditBags = (int)row.GetInt64("credit_bags");
        var damaged = (int)row.GetInt64("damaged_bags");
        var partialReturned = stops
            .Where(stop => stop.Outcome == "partial")
            .Sum(stop => stop.ReturnedBags);
        var skippedReturned = stops
            .Where(stop => stop.Outcome == "skipped")
            .Sum(stop => stop.ReturnedBags);
        var valueLoaded = row.GetInt64("value_loaded_minor");
        var cash = row.GetInt64("cash_minor");
        var momo = row.GetInt64("momo_minor");
        var credit = row.GetInt64("credit_minor");
        var unsold = row.GetInt64("unsold_minor");
        var discounts = row.GetInt64("discounts_minor");
        var priceOverrides = row.GetInt64("price_overrides_minor");
        var tax = row.GetInt64("tax_minor");
        var accounted = row.GetInt64("accounted_minor");
        var variance = row.GetInt64("variance_minor");
        var varianceReason = row.GetNullableString("variance_reason");
        var decisionRows = _db.Exec(
            "SELECT decision_no, outcome, reason, decided_by, decided_at " +
            "FROM approval_decisions WHERE kind = 'variance' AND subject = ? COLLATE NOCASE",
            tripNo).Rows;
        var decision = decisionRows.Count > 0 ? decisionRows[0] : null;
        var varianceDecisionNo = decision?.GetString("decision_no");
        var resolution = decision?.GetString("outcome");
        var resolutionReason = decision is null
            ? null
            : NullIfBlank(decision.GetNullableString("reason"));
        var approvedBy = decision?.GetString("decided_by");
        var approvedAt = decision?.GetString("decided_at");
        var varianceState = variance == 0
            ? "none"
            : decision is null ? "pending_approval" : "approved";
        var status = variance == 0
            ? "settled"
            : decision is null ? row.GetString("status") : "variance approved";
        var checks = new List<SettlementCheckResponse>
        {
            new(
                $"Check · {loaded} loaded = {sold} sold + {returned} returned",
                loaded.ToString(CultureInfo.InvariantCulture),
                loaded == sold + returned),
            new(
                $"Check · {Money(cash)} + {Money(momo)} + {Money(credit)} + {Money(unsold)} = " +
                $"{Money(accounted)} accounted",
                Money(accounted),
                cash + momo + credit + unsold + discounts + priceOverrides == accounted),
            new(
                $"Check · {Money(accounted)} accounted − " +
                $"{(variance < 0 ? $"({SignedMoney(variance)})" : SignedMoney(variance))} = " +
                $"{Money(valueLoaded)} loaded",
                Money(valueLoaded),
                accounted - variance == valueLoaded),
        };
        var unit = TripUnit(tripNo);
        return new TripSettlementResponse(
            tripNo,
            row.GetString("business_date"),
            row.GetString("route_name"),
            (int)row.GetInt64("route_version"),
            row.GetString("rider_code"),
            row.GetString("rider_name"),
            row.GetString("vehicle_plate"),
            row.GetString("vehicle_type"),
            status,
            true,
            loaded,
            sold,
            returned,
            creditBags,
            damaged,
            partialReturned,
            skippedReturned,
            stops.Count > 0 ? stops[0].UnitPriceMinor : 0,
            valueLoaded,
            cash,
            momo,
            credit,
            unsold,
            discounts,
            priceOverrides,
            tax,
            row.GetString("tax_code"),
            accounted,
            variance,
            varianceReason,
            varianceReason is not null && VarianceLabels.TryGetValue(varianceReason, out var label)
                ? label
                : null,
            row.GetNullableString("variance_note"),
            varianceState,
            varianceDecisionNo,
            resolution,
            resolutionReason,
            approvedBy,
            approvedAt,
            row.GetString("settled_at"),
            row.GetString("settled_by"),
            loadBatches,
            stops,
            checks)
        {
            UnitLabel = unit?.AtomicUnit ?? "bag",
            UnitsPerSellable = unit?.UnitsPerSellable ?? 1,
            CapacityUnit = unit?.CapacityUnit ?? "bags/hour",
        };
    }

    private ProductUnitResponse? TripUnit(string tripNo)
    {
        var rows = _db.Exec(
            "SELECT b.product_sku FROM dispatch_load_out_batches l " +
            "JOIN production_batches b ON b.batch_code = l.batch_code COLLATE NOCASE " +
            "WHERE l.trip_no = ? COLLATE NOCASE ORDER BY l.seq LIMIT 1",
            tripNo).Rows;
        return rows.Count == 0
            ? null
            : new ProductLineStore(_db, () => DateTimeOffset.UtcNow)
                .UnitForSku(rows[0].GetString("product_sku"));
    }

    private string ResolveTaxCode(string tripNo)
    {
        var rows = _db.Exec(
            "SELECT COALESCE(p.tax_rate_code, '') AS tax_rate_code " +
            "FROM dispatch_load_out_batches l " +
            "JOIN production_batches b ON b.batch_code = l.batch_code COLLATE NOCASE " +
            "JOIN configuration_products p ON p.sku = b.product_sku COLLATE NOCASE " +
            "WHERE l.trip_no = ? COLLATE NOCASE LIMIT 1",
            tripNo).Rows;
        var code = rows.Count == 0 ? string.Empty : rows[0].GetString("tax_rate_code").Trim();
        return code;
    }

    private static string? NullIfBlank(string? value)
        => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static string Money(long minor)
        => (minor / 100m).ToString("N2", CultureInfo.InvariantCulture);

    private static string SignedMoney(long minor)
    {
        var text = (Math.Abs(minor) / 100m).ToString("N2", CultureInfo.InvariantCulture);
        return minor < 0 ? $"−{text}" : text;
    }

    private void EnsureReady() => TenantMigrations.ApplyPending(_db, _clock);

    private string Now() => _clock().ToString("O");

    private sealed record PostedStop(
        int Sequence,
        string CustomerCode,
        string CustomerName,
        int PlannedBags,
        string Outcome,
        int DeliveredBags,
        int ReturnedBags,
        string? ReturnReason,
        string? SkipReason,
        int CreditBags,
        long UnitPriceMinor,
        long SaleValueMinor,
        long CashMinor,
        long MomoMinor,
        long CreditMinor,
        long UnsoldMinor,
        long ShortfallMinor,
        List<SettlementBatchResponse> Batches,
        bool DerivedAllocations);

    private sealed class DerivedBatchPool
    {
        public string BatchCode { get; init; } = string.Empty;
        public int Remaining { get; set; }
    }
}
