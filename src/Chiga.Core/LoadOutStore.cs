using System.Globalization;

namespace Chiga.Core;

/// <summary>
/// Load-out is the gate between a route's planned bags and the road. It captures
/// the route version, rider and vehicle once, allocates finished-goods batches
/// FEFO, reserves approved credit per stop against the customer's dated limit
/// and holds an over-limit stop as a pending credit request. Confirmation is
/// refused while any stop still waits for the owner's decision.
/// </summary>
public sealed class LoadOutStore
{
    public const int TripNoMaxLength = 64;
    public const int RouteNameMaxLength = 120;
    public const int ProductSkuMaxLength = 80;
    public const int ActorMaxLength = 256;

    private const string HeaderSelect = """
        SELECT trip_no, business_date, route_name, route_version, status,
               planned_bags, credit_bags, credit_minor, cash_bags, cash_minor,
               blocked_bags, blocked_minor, total_value_minor, currency,
               created_by, created_at, confirmed_at, confirmed_by
        FROM dispatch_load_outs
        """;

    private readonly ITenantSqlDatabase _db;
    private readonly Func<DateTimeOffset> _clock;

    public LoadOutStore(ITenantSqlDatabase db, Func<DateTimeOffset>? clock = null)
    {
        _db = db ?? throw new ArgumentNullException(nameof(db));
        _clock = clock ?? (() => DateTimeOffset.UtcNow);
    }

    public LoadOutListResponse List(string? date = null)
    {
        EnsureReady();
        var items = new List<LoadOutResponse>();
        string? filterDate = null;
        if (!string.IsNullOrWhiteSpace(date))
        {
            filterDate = NormalizeDate(date, "Load-out · date invalid");
        }
        var sql = HeaderSelect
            + (filterDate is null ? string.Empty : " WHERE business_date = ?")
            + " ORDER BY business_date, trip_no COLLATE NOCASE";
        var rows = filterDate is null
            ? _db.Exec(sql).Rows
            : _db.Exec(sql, filterDate).Rows;
        foreach (var row in rows)
        {
            items.Add(ReadLoadOut(row));
        }
        return new LoadOutListResponse(
            items,
            items.Count,
            items.Sum(item => item.PlannedBags),
            items.Sum(item => item.CreditMinor),
            items.Count(item => item.Status == "pending_approval"));
    }

    public LoadOutResponse? Get(string? tripNo)
    {
        EnsureReady();
        var normalized = (tripNo ?? string.Empty).Trim();
        if (normalized.Length == 0)
        {
            return null;
        }
        var rows = _db.Exec(
            HeaderSelect + " WHERE trip_no = ? COLLATE NOCASE",
            normalized).Rows;
        return rows.Count == 0 ? null : ReadLoadOut(rows[0]);
    }

    public LoadOutResponse Create(LoadOutCreateRequest? request, string? actor)
    {
        EnsureReady();
        if (request is null)
        {
            throw new ConfigurationRefusalException(400, "Load-out · unreadable");
        }

        var tripNo = (request.TripNo ?? string.Empty).Trim();
        if (tripNo.Length == 0)
        {
            throw new ConfigurationRefusalException(422, "Load-out · trip required");
        }
        if (tripNo.Length > TripNoMaxLength)
        {
            throw new ConfigurationRefusalException(422, "Load-out · trip too long");
        }
        if (LoadOutExists(tripNo))
        {
            throw new ConfigurationRefusalException(409, "Load-out · exists");
        }

        var businessDate = NormalizeDate(request.BusinessDate, "Load-out · date required", "Load-out · date invalid");
        var routeName = (request.RouteName ?? string.Empty).Trim();
        if (routeName.Length == 0)
        {
            throw new ConfigurationRefusalException(422, "Load-out · route required");
        }
        if (routeName.Length > RouteNameMaxLength)
        {
            throw new ConfigurationRefusalException(422, "Load-out · route too long");
        }
        var routeRows = _db.Exec(
            "SELECT name FROM dispatch_routes WHERE name = ? COLLATE NOCASE",
            routeName).Rows;
        if (routeRows.Count == 0)
        {
            throw new ConfigurationRefusalException(404, "Load-out · route not found");
        }
        var canonicalRoute = routeRows[0].GetString("name");
        var routeVersion = ResolveRouteVersion(canonicalRoute, businessDate, request.RouteVersion);

        var snapshots = new TripSnapshotStore(_db, _clock);
        var existingSnapshot = snapshots.Get(tripNo);
        var routeStops = existingSnapshot is null
            ? ReadRouteStops(canonicalRoute, routeVersion)
            : existingSnapshot.Stops;

        var overrides = MapStopOverrides(request.Stops, routeStops);
        var plannedStops = new List<PlannedStop>();
        foreach (var snapshotStop in routeStops)
        {
            var customerRows = _db.Exec(
                "SELECT code, name, area, tier, credit_limit_minor, credit_days " +
                "FROM dispatch_customers WHERE code = ? COLLATE NOCASE",
                snapshotStop.CustomerCode).Rows;
            if (customerRows.Count == 0)
            {
                throw new ConfigurationRefusalException(422, "Load-out · customer not found");
            }
            var customer = customerRows[0];
            var customerCode = customer.GetString("code");
            overrides.TryGetValue(snapshotStop.Sequence, out var stopRequest);
            var plannedBags = stopRequest?.PlannedBags ?? snapshotStop.DefaultBags;
            if (plannedBags < 0)
            {
                throw new ConfigurationRefusalException(422, "Load-out · planned bags invalid");
            }
            var creditBags = stopRequest?.CreditBags ?? 0;
            if (creditBags < 0 || creditBags > plannedBags)
            {
                throw new ConfigurationRefusalException(422, "Load-out · credit bags invalid");
            }
            var requestBags = stopRequest?.CreditRequestBags ?? 0;
            if (requestBags < 0 || requestBags > plannedBags - creditBags)
            {
                throw new ConfigurationRefusalException(422, "Load-out · credit request invalid");
            }
            plannedStops.Add(new PlannedStop(
                snapshotStop.Sequence,
                customerCode,
                customer.GetString("name"),
                customer.GetString("area"),
                customer.GetString("tier"),
                customer.GetInt64("credit_limit_minor"),
                (int)customer.GetInt64("credit_days"),
                plannedBags,
                creditBags,
                requestBags,
                stopRequest?.Offline ?? false));
        }
        var plannedTotal = plannedStops.Sum(stop => stop.PlannedBags);
        if (plannedTotal == 0)
        {
            throw new ConfigurationRefusalException(422, "Load-out · bags required");
        }

        var productSku = (request.ProductSku ?? string.Empty).Trim();
        if (productSku.Length > ProductSkuMaxLength)
        {
            throw new ConfigurationRefusalException(422, "Load-out · product too long");
        }
        var availableBatches = ReadAvailableBatches(productSku);
        if (availableBatches.Count == 0)
        {
            throw new ConfigurationRefusalException(422, "Load-out · batch stock insufficient");
        }
        var sku = productSku.Length > 0 ? productSku : availableBatches[0].ProductSku;
        var skuBatches = availableBatches
            .Where(batch => string.Equals(batch.ProductSku, sku, StringComparison.OrdinalIgnoreCase))
            .ToList();
        if (skuBatches.Sum(batch => batch.AvailableBags) < plannedTotal)
        {
            throw new ConfigurationRefusalException(422, "Load-out · batch stock insufficient");
        }

        var prices = ResolvePrices(sku, canonicalRoute, businessDate, plannedStops);
        string? currency = null;
        var credits = new List<StopCredit>();
        var pending = new List<PendingCredit>();
        var reservedByCustomer = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
        foreach (var stop in plannedStops)
        {
            var resolved = prices[stop.Sequence];
            if (currency is null)
            {
                currency = resolved.Currency;
            }
            else if (!string.Equals(currency, resolved.Currency, StringComparison.OrdinalIgnoreCase))
            {
                throw new ConfigurationRefusalException(422, "Load-out · currency mismatch");
            }

            var (limitMinor, days) = ResolveCreditTerms(stop, businessDate, resolved.Currency);
            reservedByCustomer.TryGetValue(stop.CustomerCode, out var usedInThisLoadOut);
            var priorReserved = PriorCreditReserved(stop.CustomerCode) + usedInThisLoadOut;
            var headroom = Math.Max(0, limitMinor - priorReserved);
            var approvedMinor = stop.CreditBags * resolved.PriceMinor;
            if (approvedMinor > headroom)
            {
                throw new ConfigurationRefusalException(422, "Load-out · credit limit exceeded");
            }
            var stillAvailable = headroom - approvedMinor;
            var stopCreditBags = stop.CreditBags;
            var stopCreditMinor = approvedMinor;
            var requestedMinor = stop.RequestBags * resolved.PriceMinor;
            var blockedBags = 0;
            var blockedMinor = 0L;
            var overLimitMinor = 0L;
            string gateStatus;
            if (stop.RequestBags > 0 && requestedMinor <= stillAvailable)
            {
                stopCreditBags += stop.RequestBags;
                stopCreditMinor += requestedMinor;
                stillAvailable -= requestedMinor;
                gateStatus = "approved";
            }
            else if (stop.RequestBags > 0)
            {
                blockedBags = stop.RequestBags;
                blockedMinor = requestedMinor;
                overLimitMinor = requestedMinor - stillAvailable;
                gateStatus = "pending_approval";
                pending.Add(new PendingCredit(
                    stop.Sequence,
                    stop.CustomerCode,
                    stop.CustomerName,
                    limitMinor,
                    stop.CreditBags,
                    approvedMinor,
                    stop.RequestBags,
                    requestedMinor,
                    approvedMinor + requestedMinor,
                    overLimitMinor,
                    stop.Offline ? "offline" : "load_out"));
            }
            else
            {
                gateStatus = stopCreditBags > 0 ? "approved" : "cash_at_stop";
            }
            reservedByCustomer[stop.CustomerCode] = usedInThisLoadOut + stopCreditMinor;
            credits.Add(new StopCredit(
                stop,
                resolved.PriceMinor,
                resolved.PriceMinor * stop.PlannedBags,
                stopCreditBags,
                stopCreditMinor,
                stop.PlannedBags - stopCreditBags - blockedBags,
                (stop.PlannedBags - stopCreditBags - blockedBags) * resolved.PriceMinor,
                limitMinor,
                days,
                stop.RequestBags,
                blockedBags,
                blockedMinor,
                overLimitMinor,
                stillAvailable,
                gateStatus));
        }

        var allocations = AllocateFefo(skuBatches, plannedTotal, currency!);
        if (allocations.Count == 0)
        {
            throw new ConfigurationRefusalException(422, "Load-out · batch stock insufficient");
        }
        var totalPlanned = credits.Sum(stop => stop.Stop.PlannedBags);
        var totalCreditBags = credits.Sum(stop => stop.CreditBags);
        var totalCreditMinor = credits.Sum(stop => stop.CreditMinor);
        var totalCashBags = credits.Sum(stop => stop.CashBags);
        var totalCashMinor = credits.Sum(stop => stop.CashMinor);
        var totalBlockedBags = credits.Sum(stop => stop.BlockedBags);
        var totalBlockedMinor = credits.Sum(stop => stop.BlockedMinor);
        var totalValueMinor = credits.Sum(stop => stop.PlannedValueMinor);
        var status = totalBlockedBags > 0 ? "pending_approval" : "ready";
        var createdBy = NormalizeActor(actor);
        var now = Now();
        var requestNumbers = new List<string>();
        var nextRequest = NextCreditRequestNumber();
        for (var index = 0; index < pending.Count; index++)
        {
            requestNumbers.Add($"CR-{nextRequest + index:D4}");
        }
        if (existingSnapshot is not null)
        {
            ValidateExistingSnapshot(existingSnapshot, businessDate, canonicalRoute, routeVersion);
        }
        else
        {
            snapshots.Capture(tripNo, businessDate, canonicalRoute, routeVersion);
        }

        _db.Exec(
            "INSERT INTO dispatch_load_outs(" +
            "trip_no, business_date, route_name, route_version, status, " +
            "planned_bags, credit_bags, credit_minor, cash_bags, cash_minor, " +
            "blocked_bags, blocked_minor, total_value_minor, currency, " +
            "created_by, created_at) VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?)",
            tripNo,
            businessDate,
            canonicalRoute,
            routeVersion,
            status,
            totalPlanned,
            totalCreditBags,
            totalCreditMinor,
            totalCashBags,
            totalCashMinor,
            totalBlockedBags,
            totalBlockedMinor,
            totalValueMinor,
            currency!,
            createdBy,
            now);
        foreach (var stop in credits)
        {
            var requestNo = pending
                .Select((entry, index) => (entry, index))
                .Where(pair => pair.entry.Sequence == stop.Stop.Sequence)
                .Select(pair => requestNumbers[pair.index])
                .FirstOrDefault();
            _db.Exec(
                "INSERT INTO dispatch_load_out_stops(" +
                "trip_no, seq, customer_code, customer_name, planned_bags, " +
                "unit_price_minor, planned_value_minor, credit_bags, credit_minor, " +
                "cash_bags, cash_minor, credit_limit_minor, credit_days, " +
                "credit_request_bags, blocked_bags, blocked_minor, over_limit_minor, " +
                "still_available_minor, gate_status, pending_request_no, offline) " +
                "VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?)",
                tripNo,
                stop.Stop.Sequence,
                stop.Stop.CustomerCode,
                stop.Stop.CustomerName,
                stop.Stop.PlannedBags,
                stop.UnitPriceMinor,
                stop.PlannedValueMinor,
                stop.CreditBags,
                stop.CreditMinor,
                stop.CashBags,
                stop.CashMinor,
                stop.LimitMinor,
                stop.CreditDays,
                stop.CreditRequestBags,
                stop.BlockedBags,
                stop.BlockedMinor,
                stop.OverLimitMinor,
                stop.StillAvailableMinor,
                stop.GateStatus,
                requestNo,
                stop.Stop.Offline ? 1 : 0);
        }
        var batchSeq = 1;
        foreach (var batch in allocations)
        {
            _db.Exec(
                "INSERT INTO dispatch_load_out_batches(" +
                "trip_no, seq, batch_code, expiry_date, bags, unit_cost_minor, currency, created_at) " +
                "VALUES (?, ?, ?, ?, ?, ?, ?, ?)",
                tripNo,
                batchSeq++,
                batch.BatchCode,
                batch.ExpiryDate,
                batch.Bags,
                batch.UnitCostMinor,
                batch.Currency,
                now);
        }
        for (var index = 0; index < pending.Count; index++)
        {
            var creditRequest = pending[index];
            _db.Exec(
                "INSERT INTO dispatch_credit_requests(" +
                "request_no, trip_no, stop_seq, customer_code, customer_name, business_date, " +
                "limit_minor, already_on_credit_bags, already_on_credit_minor, requested_bags, " +
                "requested_minor, limit_used_after_minor, over_limit_minor, status, source, " +
                "created_by, created_at) VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?)",
                requestNumbers[index],
                tripNo,
                creditRequest.Sequence,
                creditRequest.CustomerCode,
                creditRequest.CustomerName,
                businessDate,
                creditRequest.LimitMinor,
                creditRequest.AlreadyOnCreditBags,
                creditRequest.AlreadyOnCreditMinor,
                creditRequest.RequestedBags,
                creditRequest.RequestedMinor,
                creditRequest.LimitUsedAfterMinor,
                creditRequest.OverLimitMinor,
                "pending",
                creditRequest.Source,
                createdBy,
                now);
        }
        return Get(tripNo)!;
    }

    public LoadOutResponse Confirm(string? tripNo, string? actor)
    {
        EnsureReady();
        var normalized = (tripNo ?? string.Empty).Trim();
        if (normalized.Length == 0)
        {
            throw new ConfigurationRefusalException(404, "Load-out · not found");
        }
        var rows = _db.Exec(
            "SELECT * FROM dispatch_load_outs WHERE trip_no = ? COLLATE NOCASE",
            normalized).Rows;
        if (rows.Count == 0)
        {
            throw new ConfigurationRefusalException(404, "Load-out · not found");
        }
        var current = ReadLoadOut(rows[0]);
        if (current.Status == "loaded")
        {
            throw new ConfigurationRefusalException(409, "Load-out · already loaded");
        }
        if (current.Status == "pending_approval")
        {
            throw new ConfigurationRefusalException(422, "Load-out · approval pending");
        }
        var confirmedBy = NormalizeActor(actor);
        _db.Exec(
            "UPDATE dispatch_load_outs SET status = 'loaded', confirmed_at = ?, confirmed_by = ? " +
            "WHERE trip_no = ? COLLATE NOCASE",
            Now(),
            confirmedBy,
            normalized);
        return Get(normalized)!;
    }

    private LoadOutResponse ReadLoadOut(TenantSqlRow row)
    {
        var tripNo = row.GetString("trip_no");
        var snapshots = new TripSnapshotStore(_db, _clock);
        var snapshot = snapshots.Get(tripNo)
            ?? throw new InvalidOperationException($"Load-out {tripNo} has no trip snapshot.");
        var decisions = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var decisionRow in _db.Exec(
                     "SELECT d.subject, d.outcome FROM approval_decisions d " +
                     "JOIN dispatch_credit_requests r ON r.request_no = d.subject COLLATE NOCASE " +
                     "WHERE d.kind = 'credit_override' AND r.trip_no = ? COLLATE NOCASE",
                     tripNo).Rows)
        {
            decisions[decisionRow.GetString("subject")] = decisionRow.GetString("outcome");
        }
        var stops = new List<LoadOutStopResponse>();
        foreach (var stopRow in _db.Exec(
                     "SELECT trip_no, seq, customer_code, customer_name, planned_bags, " +
                     "unit_price_minor, planned_value_minor, credit_bags, credit_minor, " +
                     "cash_bags, cash_minor, credit_limit_minor, credit_days, " +
                     "credit_request_bags, blocked_bags, blocked_minor, over_limit_minor, " +
                     "still_available_minor, gate_status, pending_request_no, offline " +
                     "FROM dispatch_load_out_stops WHERE trip_no = ? COLLATE NOCASE ORDER BY seq",
                     tripNo).Rows)
        {
            var plannedBagsStop = (int)stopRow.GetInt64("planned_bags");
            var creditBagsStop = (int)stopRow.GetInt64("credit_bags");
            var creditMinorStop = stopRow.GetInt64("credit_minor");
            var plannedValueStop = stopRow.GetInt64("planned_value_minor");
            var cashBagsStop = (int)stopRow.GetInt64("cash_bags");
            var cashMinorStop = stopRow.GetInt64("cash_minor");
            var blockedBagsStop = (int)stopRow.GetInt64("blocked_bags");
            var blockedMinorStop = stopRow.GetInt64("blocked_minor");
            var overLimitStop = stopRow.GetInt64("over_limit_minor");
            var gateStatus = stopRow.GetString("gate_status");
            var pendingRequestNo = NullIfBlank(stopRow.GetNullableString("pending_request_no"));
            if (pendingRequestNo is not null
                && decisions.TryGetValue(pendingRequestNo, out var decisionOutcome))
            {
                blockedBagsStop = 0;
                blockedMinorStop = 0;
                overLimitStop = 0;
                cashBagsStop = plannedBagsStop - creditBagsStop;
                cashMinorStop = plannedValueStop - creditMinorStop;
                gateStatus = decisionOutcome == "approved" ? "approved" : "cash_at_stop";
                pendingRequestNo = null;
            }
            stops.Add(new LoadOutStopResponse(
                (int)stopRow.GetInt64("seq"),
                stopRow.GetString("customer_code"),
                stopRow.GetString("customer_name"),
                plannedBagsStop,
                stopRow.GetInt64("unit_price_minor"),
                plannedValueStop,
                creditBagsStop,
                creditMinorStop,
                cashBagsStop,
                cashMinorStop,
                stopRow.GetInt64("credit_limit_minor"),
                (int)stopRow.GetInt64("credit_days"),
                (int)stopRow.GetInt64("credit_request_bags"),
                blockedBagsStop,
                blockedMinorStop,
                overLimitStop,
                stopRow.GetInt64("still_available_minor"),
                gateStatus,
                pendingRequestNo,
                stopRow.GetBool("offline")));
        }
        var batches = new List<LoadOutBatchResponse>();
        foreach (var batchRow in _db.Exec(
                     "SELECT batch_code, expiry_date, bags, unit_cost_minor, currency " +
                     "FROM dispatch_load_out_batches WHERE trip_no = ? COLLATE NOCASE ORDER BY seq",
                     tripNo).Rows)
        {
            batches.Add(new LoadOutBatchResponse(
                batchRow.GetString("batch_code"),
                batchRow.GetString("expiry_date"),
                (int)batchRow.GetInt64("bags"),
                batchRow.GetInt64("unit_cost_minor"),
                batchRow.GetString("currency")));
        }
        var requests = new List<LoadOutCreditRequestResponse>();
        foreach (var requestRow in _db.Exec(
                     "SELECT request_no, trip_no, stop_seq, customer_code, customer_name, " +
                     "business_date, limit_minor, already_on_credit_bags, already_on_credit_minor, " +
                     "requested_bags, requested_minor, limit_used_after_minor, over_limit_minor, " +
                     "status, source, created_by, created_at " +
                     "FROM dispatch_credit_requests WHERE trip_no = ? COLLATE NOCASE " +
                     "ORDER BY request_no",
                     tripNo).Rows)
        {
            var requestNo = requestRow.GetString("request_no");
            requests.Add(new LoadOutCreditRequestResponse(
                requestNo,
                requestRow.GetString("trip_no"),
                (int)requestRow.GetInt64("stop_seq"),
                requestRow.GetString("customer_code"),
                requestRow.GetString("customer_name"),
                requestRow.GetString("business_date"),
                requestRow.GetInt64("limit_minor"),
                (int)requestRow.GetInt64("already_on_credit_bags"),
                requestRow.GetInt64("already_on_credit_minor"),
                (int)requestRow.GetInt64("requested_bags"),
                requestRow.GetInt64("requested_minor"),
                requestRow.GetInt64("limit_used_after_minor"),
                requestRow.GetInt64("over_limit_minor"),
                decisions.TryGetValue(requestNo, out var decisionOutcome)
                    ? decisionOutcome
                    : requestRow.GetString("status"),
                requestRow.GetString("source"),
                requestRow.GetString("created_by"),
                requestRow.GetString("created_at")));
        }

        var plannedBags = (int)row.GetInt64("planned_bags");
        var creditBags = stops.Sum(stop => stop.CreditBags);
        var creditMinor = stops.Sum(stop => stop.CreditMinor);
        var cashBags = stops.Sum(stop => stop.CashBags);
        var cashMinor = stops.Sum(stop => stop.CashMinor);
        var blockedBags = stops.Sum(stop => stop.BlockedBags);
        var blockedMinor = stops.Sum(stop => stop.BlockedMinor);
        var totalValueMinor = row.GetInt64("total_value_minor");
        var status = row.GetString("status");
        if (status == "pending_approval"
            && blockedBags == 0
            && requests.All(request => request.Status != "pending"))
        {
            status = "ready";
        }
        var allocated = batches.Sum(batch => batch.Bags);
        var checks = new List<LoadOutCheckResponse>
        {
            new(
                $"Check · {plannedBags} planned = {allocated} bags allocated",
                plannedBags.ToString(CultureInfo.InvariantCulture),
                plannedBags == allocated),
            new(
                $"Check · {creditBags} credit + {blockedBags} blocked + {cashBags} cash = {plannedBags} bags",
                plannedBags.ToString(CultureInfo.InvariantCulture),
                creditBags + blockedBags + cashBags == plannedBags),
        };
        foreach (var stop in stops.Where(stop => stop.CreditMinor > 0 || stop.BlockedMinor > 0))
        {
            var otherMinor = stop.BlockedMinor + stop.CashMinor;
            checks.Add(new LoadOutCheckResponse(
                $"Check {Money(stop.CreditMinor)} + {Money(otherMinor)} = " +
                $"{Money(stop.PlannedValueMinor)} · {stop.PlannedBags} bags",
                Money(stop.PlannedValueMinor),
                stop.CreditMinor + otherMinor == stop.PlannedValueMinor));
        }

        var unit = TripUnit(tripNo);
        return new LoadOutResponse(
            tripNo,
            row.GetString("business_date"),
            row.GetString("route_name"),
            (int)row.GetInt64("route_version"),
            snapshot.RiderCode,
            snapshot.RiderName,
            snapshot.VehiclePlate,
            snapshot.VehicleType,
            snapshot.VehicleCapacityBags,
            status,
            status == "ready",
            plannedBags,
            creditBags,
            creditMinor,
            cashBags,
            cashMinor,
            blockedBags,
            blockedMinor,
            totalValueMinor,
            row.GetString("currency"),
            row.GetString("created_by"),
            row.GetString("created_at"),
            NullIfBlank(row.GetNullableString("confirmed_at")),
            NullIfBlank(row.GetNullableString("confirmed_by")),
            stops,
            batches,
            requests,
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

    private int ResolveRouteVersion(string routeName, string businessDate, int? requestedVersion)
    {
        if (requestedVersion is not null)
        {
            if (requestedVersion <= 0)
            {
                throw new ConfigurationRefusalException(422, "Load-out · route version invalid");
            }
            var rows = _db.Exec(
                "SELECT version FROM dispatch_route_versions " +
                "WHERE route_name = ? COLLATE NOCASE AND version = ?",
                routeName,
                requestedVersion.Value).Rows;
            if (rows.Count == 0)
            {
                throw new ConfigurationRefusalException(404, "Load-out · route version not found");
            }
            return requestedVersion.Value;
        }
        var effectiveRows = _db.Exec(
            "SELECT version FROM dispatch_route_versions " +
            "WHERE route_name = ? COLLATE NOCASE AND effective_from <= ? " +
            "AND (effective_to IS NULL OR effective_to >= ?) " +
            "ORDER BY version DESC LIMIT 1",
            routeName,
            businessDate,
            businessDate).Rows;
        if (effectiveRows.Count == 0)
        {
            throw new ConfigurationRefusalException(404, "Load-out · route version not found");
        }
        return (int)effectiveRows[0].GetInt64("version");
    }

    private static TripSnapshotResponse ValidateExistingSnapshot(
        TripSnapshotResponse snapshot,
        string businessDate,
        string routeName,
        int routeVersion)
    {
        if (!string.Equals(snapshot.BusinessDate, businessDate, StringComparison.Ordinal)
            || !string.Equals(snapshot.RouteName, routeName, StringComparison.OrdinalIgnoreCase)
            || snapshot.RouteVersion != routeVersion)
        {
            throw new ConfigurationRefusalException(409, "Load-out · trip exists");
        }
        return snapshot;
    }

    private List<TripSnapshotStopResponse> ReadRouteStops(string routeName, int routeVersion)
    {
        var stops = new List<TripSnapshotStopResponse>();
        foreach (var row in _db.Exec(
                     "SELECT s.seq, s.customer_code, c.name AS customer_name, s.default_bags " +
                     "FROM dispatch_route_stops s " +
                     "LEFT JOIN dispatch_customers c ON c.code = s.customer_code COLLATE NOCASE " +
                     "WHERE s.route_name = ? COLLATE NOCASE AND s.version = ? ORDER BY s.seq",
                     routeName,
                     routeVersion).Rows)
        {
            var customerCode = row.GetString("customer_code");
            stops.Add(new TripSnapshotStopResponse(
                (int)row.GetInt64("seq"),
                customerCode,
                NullIfBlank(row.GetNullableString("customer_name")) ?? customerCode,
                (int)row.GetInt64("default_bags")));
        }
        return stops;
    }

    private static Dictionary<int, LoadOutStopRequest> MapStopOverrides(
        List<LoadOutStopRequest>? requests,
        List<TripSnapshotStopResponse> snapshotStops)
    {
        var result = new Dictionary<int, LoadOutStopRequest>();
        if (requests is null)
        {
            return result;
        }
        foreach (var request in requests)
        {
            if (request is null)
            {
                throw new ConfigurationRefusalException(422, "Load-out · stop required");
            }
            var matched = snapshotStops.Where(stop =>
                (request.Seq is null || stop.Sequence == request.Seq.Value)
                && (string.IsNullOrWhiteSpace(request.CustomerCode)
                    || string.Equals(stop.CustomerCode, request.CustomerCode.Trim(), StringComparison.OrdinalIgnoreCase))
                && (request.Seq is not null || !string.IsNullOrWhiteSpace(request.CustomerCode))).ToList();
            if (matched.Count != 1)
            {
                throw new ConfigurationRefusalException(422, "Load-out · stop not found");
            }
            var sequence = matched[0].Sequence;
            if (result.ContainsKey(sequence))
            {
                throw new ConfigurationRefusalException(422, "Load-out · stop duplicate");
            }
            result[sequence] = request;
        }
        return result;
    }

    private List<AvailableBatch> ReadAvailableBatches(string productSku)
    {
        var sql =
            "SELECT b.batch_code, b.product_sku, b.expiry_date, b.good_bags, " +
            "b.cost_per_good_bag_minor, b.currency, " +
            "COALESCE((SELECT SUM(a.bags) FROM production_batch_allocations a " +
            "WHERE a.batch_code = b.batch_code COLLATE NOCASE), 0) + " +
            "COALESCE((SELECT SUM(l.bags) FROM dispatch_load_out_batches l " +
            "WHERE l.batch_code = b.batch_code COLLATE NOCASE), 0) AS committed " +
            "FROM production_batches b " +
            "WHERE NOT EXISTS (SELECT 1 FROM production_recalls rc " +
            "WHERE rc.batch_code = b.batch_code COLLATE NOCASE) " +
            (productSku.Length > 0 ? "AND b.product_sku = ? COLLATE NOCASE " : string.Empty) +
            "ORDER BY b.expiry_date, b.batch_code COLLATE NOCASE";
        var rows = productSku.Length > 0
            ? _db.Exec(sql, productSku).Rows
            : _db.Exec(sql).Rows;
        var result = new List<AvailableBatch>();
        foreach (var row in rows)
        {
            var goodBags = (int)row.GetInt64("good_bags");
            var committed = (int)row.GetInt64("committed");
            var available = goodBags - committed;
            if (available <= 0)
            {
                continue;
            }
            result.Add(new AvailableBatch(
                row.GetString("batch_code"),
                row.GetString("product_sku"),
                row.GetString("expiry_date"),
                available,
                row.GetInt64("cost_per_good_bag_minor"),
                row.GetString("currency")));
        }
        return result;
    }

    private List<LoadOutBatchResponse> AllocateFefo(
        List<AvailableBatch> batches,
        int plannedTotal,
        string currency)
    {
        var result = new List<LoadOutBatchResponse>();
        var remaining = plannedTotal;
        foreach (var batch in batches)
        {
            if (remaining == 0)
            {
                break;
            }
            if (!string.Equals(batch.Currency, currency, StringComparison.OrdinalIgnoreCase))
            {
                throw new ConfigurationRefusalException(422, "Load-out · currency mismatch");
            }
            var take = Math.Min(remaining, batch.AvailableBags);
            if (take <= 0)
            {
                continue;
            }
            result.Add(new LoadOutBatchResponse(
                batch.BatchCode,
                batch.ExpiryDate,
                take,
                batch.UnitCostMinor,
                batch.Currency));
            remaining -= take;
        }
        if (remaining > 0)
        {
            throw new ConfigurationRefusalException(422, "Load-out · batch stock insufficient");
        }
        return result;
    }

    private Dictionary<int, ResolvedPrice> ResolvePrices(
        string sku,
        string routeName,
        string businessDate,
        List<PlannedStop> stops)
    {
        var priceList = new PriceListStore(_db, _clock).List(businessDate);
        var result = new Dictionary<int, ResolvedPrice>();
        foreach (var stop in stops)
        {
            var candidates = priceList.Items
                .Where(item => string.Equals(item.Sku, sku, StringComparison.OrdinalIgnoreCase)
                    && string.Equals(item.CustomerTier, stop.Tier, StringComparison.OrdinalIgnoreCase)
                    && item.Status == "current")
                .ToList();
            if (candidates.Count == 0)
            {
                throw new ConfigurationRefusalException(422, "Load-out · price required");
            }
            var exact = candidates.FirstOrDefault(item =>
                string.Equals(item.Scope, routeName, StringComparison.OrdinalIgnoreCase)
                || string.Equals(item.Scope, stop.Area, StringComparison.OrdinalIgnoreCase));
            var chosen = exact ?? candidates
                .OrderByDescending(item => item.EffectiveFrom, StringComparer.Ordinal)
                .ThenBy(item => item.Scope, StringComparer.OrdinalIgnoreCase)
                .First();
            var allowed = new PricingGuardrailStore(_db, _clock).AllowPrice(
                sku,
                stop.Tier,
                new[] { chosen.Scope, routeName, stop.Area },
                stop.CustomerCode,
                businessDate,
                chosen.PriceMinor);
            result[stop.Sequence] = new ResolvedPrice(allowed, chosen.Currency);
        }
        return result;
    }

    private (long LimitMinor, int Days) ResolveCreditTerms(
        PlannedStop stop,
        string businessDate,
        string priceCurrency)
    {
        var term = new CreditTermsStore(_db, _clock).GetInForce(stop.CustomerCode, businessDate);
        if (term is not null)
        {
            if (!string.Equals(term.Currency, priceCurrency, StringComparison.OrdinalIgnoreCase))
            {
                throw new ConfigurationRefusalException(422, "Load-out · currency mismatch");
            }
            return (term.LimitMinor, term.Days);
        }
        return (stop.CreditLimitMinor, stop.CreditDays);
    }

    private long PriorCreditReserved(string customerCode)
        => _db.Exec(
            "SELECT COALESCE(SUM(s.credit_minor), 0) AS prior " +
            "FROM dispatch_load_out_stops s " +
            "JOIN dispatch_load_outs l ON l.trip_no = s.trip_no COLLATE NOCASE " +
            "WHERE s.customer_code = ? COLLATE NOCASE " +
            "AND l.status IN ('pending_approval', 'ready', 'loaded')",
            customerCode).Rows[0].GetInt64("prior");

    private int NextCreditRequestNumber()
    {
        var count = _db.Exec("SELECT COUNT(*) AS n FROM dispatch_credit_requests")
            .Rows[0].GetInt64("n");
        return (int)count + 1;
    }

    private bool LoadOutExists(string tripNo)
        => _db.Exec(
            "SELECT COUNT(*) AS n FROM dispatch_load_outs WHERE trip_no = ? COLLATE NOCASE",
            tripNo).Rows[0].GetInt64("n") > 0;

    private static string NormalizeDate(string? value, string requiredRefusal, string invalidRefusal)
    {
        var trimmed = (value ?? string.Empty).Trim();
        if (trimmed.Length == 0)
        {
            throw new ConfigurationRefusalException(422, requiredRefusal);
        }
        if (!DateOnly.TryParseExact(
                trimmed,
                "yyyy-MM-dd",
                CultureInfo.InvariantCulture,
                DateTimeStyles.None,
                out var parsed))
        {
            throw new ConfigurationRefusalException(422, invalidRefusal);
        }
        return parsed.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
    }

    private static string NormalizeDate(string? value, string invalidRefusal)
    {
        var trimmed = (value ?? string.Empty).Trim();
        if (!DateOnly.TryParseExact(
                trimmed,
                "yyyy-MM-dd",
                CultureInfo.InvariantCulture,
                DateTimeStyles.None,
                out var parsed))
        {
            throw new ConfigurationRefusalException(422, invalidRefusal);
        }
        return parsed.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
    }

    private static string NormalizeActor(string? actor)
    {
        var name = (actor ?? string.Empty).Trim();
        if (name.Length == 0)
        {
            return "Owner";
        }
        if (name.Length > ActorMaxLength)
        {
            throw new ConfigurationRefusalException(422, "Load-out · actor too long");
        }
        return name;
    }

    private static string? NullIfBlank(string? value)
        => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static string Money(long minor)
        => (minor / 100m).ToString("N2", CultureInfo.InvariantCulture);

    private void EnsureReady() => TenantMigrations.ApplyPending(_db, _clock);

    private string Now() => _clock().ToString("O");

    private sealed record PlannedStop(
        int Sequence,
        string CustomerCode,
        string CustomerName,
        string Area,
        string Tier,
        long CreditLimitMinor,
        int CreditDays,
        int PlannedBags,
        int CreditBags,
        int RequestBags,
        bool Offline);

    private sealed record ResolvedPrice(long PriceMinor, string Currency);

    private sealed record AvailableBatch(
        string BatchCode,
        string ProductSku,
        string ExpiryDate,
        int AvailableBags,
        long UnitCostMinor,
        string Currency);

    private sealed record StopCredit(
        PlannedStop Stop,
        long UnitPriceMinor,
        long PlannedValueMinor,
        int CreditBags,
        long CreditMinor,
        int CashBags,
        long CashMinor,
        long LimitMinor,
        int CreditDays,
        int CreditRequestBags,
        int BlockedBags,
        long BlockedMinor,
        long OverLimitMinor,
        long StillAvailableMinor,
        string GateStatus);

    private sealed record PendingCredit(
        int Sequence,
        string CustomerCode,
        string CustomerName,
        long LimitMinor,
        int AlreadyOnCreditBags,
        long AlreadyOnCreditMinor,
        int RequestedBags,
        long RequestedMinor,
        long LimitUsedAfterMinor,
        long OverLimitMinor,
        string Source);
}
