using System.Globalization;

namespace Chiga.Core;

/// <summary>
/// Finished-goods batches, their allocation lineage, recalls and the notice
/// register. A batch is born from a QA release and never carries a second
/// financial ledger: the allocation rows are a custody trace, valued at the
/// batch's own cost per good bag for the recall document.
/// </summary>
public sealed class BatchStore
{
    public const int BatchCodeMaxLength = ProductionStore.BatchMaxLength;
    public const int RecallNoMaxLength = 32;
    public const int ReasonMaxLength = 200;
    public const int TripNoMaxLength = 32;
    public const int VehiclePlateMaxLength = 32;
    public const int RiderNameMaxLength = 160;
    public const int DocumentsMaxLength = 200;
    public const int CustomerCodeMaxLength = CustomerStore.CodeMaxLength;
    public const int NoticeNoteMaxLength = 200;
    public const int ActorMaxLength = 256;
    public const string CurrencyFallback = "GHS";
    public const string CreditNoteKind = "credit_note";
    public const string RefundKind = "refund";

    public static readonly IReadOnlyList<string> AllocationKinds = new[]
    {
        "delivered", "unsold_return", "on_vehicle", "wasted",
    };

    public static readonly IReadOnlyList<string> NoticeOutcomes = new[]
    {
        "told", "unreachable", "returned", "written_off",
    };

    private readonly ITenantSqlDatabase _db;
    private readonly Func<DateTimeOffset> _clock;

    public BatchStore(ITenantSqlDatabase db, Func<DateTimeOffset>? clock = null)
    {
        _db = db ?? throw new ArgumentNullException(nameof(db));
        _clock = clock ?? (() => DateTimeOffset.UtcNow);
        EnsureReady();
    }

    // Release integration --------------------------------------------------

    internal void UpsertFromRelease(
        string batchCode,
        string runNo,
        string productSku,
        string productName,
        int goodBags,
        long costPerGoodBagMinor,
        string currency,
        string expiryDate,
        int shelfLifeDays,
        string releasedAt,
        string releasedBy,
        string? filmLot,
        string createdAt)
    {
        EnsureReady();
        var existing = _db.Exec(
            "SELECT batch_code FROM production_batches WHERE batch_code = ? COLLATE NOCASE",
            batchCode).Rows;
        if (existing.Count == 0)
        {
            _db.Exec(
                "INSERT INTO production_batches(" +
                "batch_code, run_no, product_sku, product_name, good_bags, " +
                "cost_per_good_bag_minor, currency, expiry_date, shelf_life_days, " +
                "released_at, released_by, film_lot, created_at) " +
                "VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?)",
                batchCode,
                runNo,
                productSku,
                productName,
                goodBags,
                costPerGoodBagMinor,
                currency,
                expiryDate,
                shelfLifeDays,
                releasedAt,
                releasedBy,
                filmLot,
                createdAt);
            return;
        }

        _db.Exec(
            "UPDATE production_batches SET expiry_date = ?, shelf_life_days = ?, " +
            "released_at = ?, released_by = ?, film_lot = COALESCE(film_lot, ?) " +
            "WHERE batch_code = ? COLLATE NOCASE",
            expiryDate,
            shelfLifeDays,
            releasedAt,
            releasedBy,
            filmLot,
            batchCode);
    }

    // Batches --------------------------------------------------------------

    public BatchListResponse ListBatches(
        string? runNo = null,
        string? product = null,
        string? expiringOnOrBefore = null)
    {
        EnsureReady();
        var where = new List<string>();
        var bindings = new List<object?>();
        if (!string.IsNullOrWhiteSpace(runNo))
        {
            where.Add("b.run_no = ? COLLATE NOCASE");
            bindings.Add(runNo.Trim());
        }
        if (!string.IsNullOrWhiteSpace(product))
        {
            where.Add("(b.product_sku = ? COLLATE NOCASE OR b.product_name = ? COLLATE NOCASE)");
            bindings.Add(product.Trim());
            bindings.Add(product.Trim());
        }
        if (!string.IsNullOrWhiteSpace(expiringOnOrBefore))
        {
            var text = expiringOnOrBefore.Trim();
            if (!DateOnly.TryParseExact(
                    text,
                    "yyyy-MM-dd",
                    CultureInfo.InvariantCulture,
                    DateTimeStyles.None,
                    out _))
            {
                throw new ConfigurationRefusalException(422, "Batch · date invalid");
            }
            where.Add("b.expiry_date <= ?");
            bindings.Add(text);
        }

        var sql =
            "SELECT b.batch_code, b.run_no, b.product_sku, b.product_name, " +
            "b.good_bags, b.cost_per_good_bag_minor, b.currency, b.expiry_date, " +
            "b.shelf_life_days, b.released_at, b.released_by, b.film_lot, " +
            "r.recall_no " +
            "FROM production_batches b " +
            "LEFT JOIN production_recalls r ON r.batch_code = b.batch_code COLLATE NOCASE " +
            (where.Count == 0 ? string.Empty : "WHERE " + string.Join(" AND ", where) + " ") +
            "ORDER BY b.expiry_date, b.batch_code COLLATE NOCASE";
        var items = _db.Exec(sql, bindings.ToArray()).Rows
            .Select(ReadBatch)
            .ToList();
        return new BatchListResponse(items, items.Count);
    }

    public BatchTraceResponse GetTrace(string? batchCode)
    {
        EnsureReady();
        var batch = FindBatchRow(batchCode);
        var batchCodeValue = batch.GetString("batch_code");
        var runNo = batch.GetString("run_no");
        var runRows = _db.Exec(
            "SELECT run_no, business_date, machine, shift, operator_name, " +
            "product_sku, product_name, status, shelf_life_days, expiry_date " +
            "FROM production_runs WHERE run_no = ? COLLATE NOCASE",
            runNo).Rows;
        if (runRows.Count == 0)
        {
            throw new ConfigurationRefusalException(404, "Run · not found");
        }
        var run = runRows[0];

        var allocations = ReadAllocations(batchCodeValue);
        var delivered = allocations
            .Where(row => row.Kind == "delivered")
            .Sum(row => row.Bags);
        var unsold = allocations
            .Where(row => row.Kind == "unsold_return")
            .Sum(row => row.Bags);
        var onVehicle = allocations
            .Where(row => row.Kind == "on_vehicle")
            .Sum(row => row.Bags);
        var wasted = allocations
            .Where(row => row.Kind == "wasted")
            .Sum(row => row.Bags);
        var goodBags = (int)batch.GetInt64("good_bags");
        var undispatched = goodBags - delivered - unsold - onVehicle - wasted;
        var depot = goodBags - delivered - onVehicle - wasted;

        var rows = BuildTraceRows(allocations);
        var stops = rows.Count;
        var trips = rows.Where(row => !string.IsNullOrWhiteSpace(row.TripNo))
            .Select(row => row.TripNo)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Count();
        var vehicles = rows.Where(row => !string.IsNullOrWhiteSpace(row.VehiclePlate))
            .Select(row => row.VehiclePlate!)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Count();
        var servedStops = rows.Count(row => row.DeliveredBags > 0);
        var skippedStops = rows.Count(row => row.DeliveredBags == 0);
        var documents = rows.Count(row =>
            row.DeliveredBags > 0 && !string.IsNullOrWhiteSpace(row.Documents));
        var valueMinor = rows.Sum(row => row.ValueMinor);
        var totals = new BatchTraceTotalsResponse(
            stops,
            trips,
            vehicles,
            documents,
            servedStops,
            skippedStops,
            delivered,
            unsold,
            valueMinor);

        var recallRow = FindRecallByBatch(batchCodeValue);
        var recall = recallRow is null ? null : ReadRecall(recallRow);
        var custodyDepot = recall?.DepotBags ?? depot;
        var custodyVehicle = recall?.VehicleBags ?? onVehicle;
        var custodyQuarantine = recall?.QuarantinedBags ?? 0;
        var disposition = new BatchDispositionResponse(
            delivered,
            unsold,
            onVehicle,
            undispatched,
            wasted,
            custodyDepot,
            custodyQuarantine);

        var checks = new List<RecallCheckResponse>
        {
            new(
                "Check · "
                + string.Join(
                    " + ",
                    new[] { delivered, unsold, onVehicle, undispatched, wasted }
                        .Select(value => value.ToString(CultureInfo.InvariantCulture)))
                + $" = {goodBags}",
                goodBags.ToString(CultureInfo.InvariantCulture),
                delivered + unsold + onVehicle + undispatched + wasted == goodBags),
        };
        if (recall is not null)
        {
            checks.Add(new RecallCheckResponse(
                $"Check · {recall.CustomerReturns} + {recall.WrittenOff} + " +
                $"{recall.WithCustomers} = {recall.DeliveredBags} delivered",
                recall.DeliveredBags.ToString(CultureInfo.InvariantCulture),
                recall.CustomerReturns + recall.WrittenOff + recall.WithCustomers
                    == recall.DeliveredBags));
        }
        if (rows.Count > 0)
        {
            checks.Add(new RecallCheckResponse(
                $"Check · {servedStops} served + {skippedStops} skipped = {stops} stops",
                stops.ToString(CultureInfo.InvariantCulture),
                servedStops + skippedStops == stops));
            checks.Add(new RecallCheckResponse(
                $"Check · {documents} documents = {servedStops} served stops",
                servedStops.ToString(CultureInfo.InvariantCulture),
                documents == servedStops));
        }

        var costPerGoodBag = batch.GetInt64("cost_per_good_bag_minor");
        return new BatchTraceResponse(
            batchCodeValue,
            runNo,
            run.GetString("business_date"),
            run.GetString("machine"),
            run.GetString("shift"),
            run.GetString("operator_name"),
            batch.GetString("product_sku"),
            batch.GetString("product_name"),
            goodBags,
            costPerGoodBag,
            batch.GetString("currency"),
            goodBags * costPerGoodBag,
            batch.GetString("expiry_date"),
            (int)batch.GetInt64("shelf_life_days"),
            batch.GetString("released_at"),
            batch.GetString("released_by"),
            NullIfBlank(batch.GetNullableString("film_lot")),
            run.GetString("status"),
            recall is not null,
            disposition,
            rows,
            totals,
            recall,
            checks);
    }

    /// <summary>
    /// The public, read-only passport for one batch: product, best-before,
    /// release and — when one exists — the recall. It reads no customer,
    /// rider, price or ledger column, so the cached copy cannot carry one.
    /// </summary>
    public BatchPassportResponse GetPassport(string? batchCode, string? shopCode)
    {
        EnsureReady();
        var code = (batchCode ?? string.Empty).Trim();
        if (code.Length == 0)
        {
            throw new ConfigurationRefusalException(404, "Passport · not found");
        }
        TenantSqlRow batch;
        try
        {
            batch = FindBatchRow(code);
        }
        catch (ConfigurationRefusalException)
        {
            throw new ConfigurationRefusalException(404, "Passport · not found");
        }
        var batchCodeValue = batch.GetString("batch_code");
        var recallRow = FindRecallByBatch(batchCodeValue);
        var expiry = batch.GetString("expiry_date");
        string? recallNo = null;
        string? recallReason = null;
        string? recallRaisedLabel = null;
        string? action = null;
        var status = "released";
        var statusLabel = "Released";
        if (recallRow is not null)
        {
            status = "recalled";
            statusLabel = "Recalled";
            recallNo = recallRow.GetString("recall_no");
            recallReason = recallRow.GetString("reason");
            recallRaisedLabel = FormatDateLabel(recallRow.GetString("raised_on"), "d MMMM yyyy");
            action = PassportCache.RecalledAction;
        }
        return new BatchPassportResponse(
            (shopCode ?? string.Empty).Trim().ToLowerInvariant(),
            ShopNameFor(shopCode),
            batchCodeValue,
            batch.GetString("product_name"),
            expiry,
            FormatDateLabel(expiry, "d MMM yyyy"),
            status,
            statusLabel,
            FormatReleasedLabel(batch.GetString("released_at")),
            recallNo,
            recallReason,
            recallRaisedLabel,
            action,
            PassportCache.Note,
            PassportCache.PathFor(shopCode, batchCodeValue));
    }

    /// <summary>The batch a run released, for cache invalidation on release.</summary>
    public string? FindBatchCodeForRun(string? runNo)
    {
        EnsureReady();
        var rows = _db.Exec(
            "SELECT batch_code FROM production_batches " +
            "WHERE run_no = ? COLLATE NOCASE LIMIT 1",
            (runNo ?? string.Empty).Trim()).Rows;
        return rows.Count == 0 ? null : rows[0].GetString("batch_code");
    }

    private string ShopNameFor(string? shopCode)
    {
        var rows = _db.Exec("SELECT value FROM tenant_meta WHERE key = 'name'").Rows;
        var name = rows.Count == 0 ? null : rows[0].GetNullableString("value");
        return string.IsNullOrWhiteSpace(name)
            ? (shopCode ?? string.Empty).Trim()
            : name!;
    }

    private static string FormatDateLabel(string value, string format)
    {
        if (DateOnly.TryParseExact(
                value,
                "yyyy-MM-dd",
                CultureInfo.InvariantCulture,
                DateTimeStyles.None,
                out var day))
        {
            return day.ToString(format, CultureInfo.InvariantCulture);
        }
        return DateTimeOffset.TryParse(
            value,
            CultureInfo.InvariantCulture,
            DateTimeStyles.RoundtripKind,
            out var parsed)
            ? parsed.ToUniversalTime().ToString(format, CultureInfo.InvariantCulture)
            : value;
    }

    private static string FormatReleasedLabel(string value)
    {
        if (!DateTimeOffset.TryParse(
                value,
                CultureInfo.InvariantCulture,
                DateTimeStyles.RoundtripKind,
                out var parsed))
        {
            return value;
        }
        var utc = parsed.ToUniversalTime();
        return string.Concat(
            utc.ToString("d MMMM yyyy", CultureInfo.InvariantCulture),
            " · ",
            utc.ToString("HH:mm", CultureInfo.InvariantCulture));
    }

    public BatchAllocationResponse RecordAllocation(
        string? batchCode,
        BatchAllocationCreateRequest? request,
        string? actor)
    {
        EnsureReady();
        var batch = FindBatchRow(batchCode);
        if (request is null)
        {
            throw new ConfigurationRefusalException(400, "Batch allocation · unreadable");
        }
        var batchCodeValue = batch.GetString("batch_code");
        if (FindRecallByBatch(batchCodeValue) is not null)
        {
            throw new ConfigurationRefusalException(422, "Batch allocation · recalled");
        }
        var runNo = batch.GetString("run_no");
        var runRows = _db.Exec(
            "SELECT status FROM production_runs WHERE run_no = ? COLLATE NOCASE",
            runNo).Rows;
        if (runRows.Count == 0 || runRows[0].GetString("status") != "released")
        {
            throw new ConfigurationRefusalException(422, "Batch allocation · batch not released");
        }

        var kind = (request.Kind ?? string.Empty).Trim().ToLowerInvariant();
        if (kind.Length == 0)
        {
            throw new ConfigurationRefusalException(422, "Batch allocation · kind required");
        }
        if (!AllocationKinds.Contains(kind, StringComparer.Ordinal))
        {
            throw new ConfigurationRefusalException(422, "Batch allocation · kind invalid");
        }
        if (request.Bags is null)
        {
            throw new ConfigurationRefusalException(422, "Batch allocation · bags required");
        }
        if (request.Bags <= 0)
        {
            throw new ConfigurationRefusalException(422, "Batch allocation · bags invalid");
        }
        var actorName = (actor ?? string.Empty).Trim();
        if (actorName.Length == 0)
        {
            throw new ConfigurationRefusalException(422, "Batch allocation · actor required");
        }
        if (actorName.Length > ActorMaxLength)
        {
            throw new ConfigurationRefusalException(422, "Batch allocation · actor too long");
        }

        var tripNo = NullIfBlank(request.TripNo);
        if (tripNo is not null && tripNo.Length > TripNoMaxLength)
        {
            throw new ConfigurationRefusalException(422, "Batch allocation · trip too long");
        }
        var vehiclePlate = NullIfBlank(request.VehiclePlate);
        if (vehiclePlate is not null && vehiclePlate.Length > VehiclePlateMaxLength)
        {
            throw new ConfigurationRefusalException(422, "Batch allocation · vehicle too long");
        }
        var riderName = NullIfBlank(request.RiderName);
        if (riderName is not null && riderName.Length > RiderNameMaxLength)
        {
            throw new ConfigurationRefusalException(422, "Batch allocation · rider too long");
        }
        var documents = NullIfBlank(request.Documents);
        if (documents is not null && documents.Length > DocumentsMaxLength)
        {
            throw new ConfigurationRefusalException(422, "Batch allocation · documents too long");
        }
        if (request.ValueMinor is < 0)
        {
            throw new ConfigurationRefusalException(422, "Batch allocation · value invalid");
        }
        var occurredOn = NormalizeDate(request.OccurredOn);
        var now = _clock().ToString("O");

        int? stopSeq = null;
        string? customerCode = null;
        string? customerName = null;
        long? valueMinor = null;
        if (kind is "delivered" or "unsold_return")
        {
            if (tripNo is null)
            {
                throw new ConfigurationRefusalException(422, "Batch allocation · trip required");
            }
            if (request.StopSeq is null)
            {
                throw new ConfigurationRefusalException(422, "Batch allocation · stop required");
            }
            if (request.StopSeq <= 0)
            {
                throw new ConfigurationRefusalException(422, "Batch allocation · stop invalid");
            }
            stopSeq = request.StopSeq;
            customerCode = NullIfBlank(request.CustomerCode)?.ToUpperInvariant();
            if (customerCode is null)
            {
                throw new ConfigurationRefusalException(422, "Batch allocation · customer required");
            }
            if (customerCode.Length > CustomerCodeMaxLength)
            {
                throw new ConfigurationRefusalException(422, "Batch allocation · customer too long");
            }
            var customerRows = _db.Exec(
                "SELECT name FROM dispatch_customers WHERE code = ? COLLATE NOCASE",
                customerCode).Rows;
            if (customerRows.Count == 0)
            {
                throw new ConfigurationRefusalException(422, "Batch allocation · customer not found");
            }
            customerName = customerRows[0].GetString("name");
            var exists = _db.Exec(
                "SELECT id FROM production_batch_allocations " +
                "WHERE batch_code = ? COLLATE NOCASE AND kind = ? " +
                "AND trip_no = ? COLLATE NOCASE AND stop_seq = ?",
                batchCodeValue,
                kind,
                tripNo,
                stopSeq).Rows;
            if (exists.Count > 0)
            {
                throw new ConfigurationRefusalException(409, "Batch allocation · stop exists");
            }
            if (kind == "delivered")
            {
                valueMinor = request.ValueMinor;
            }
        }
        else
        {
            stopSeq = null;
            customerCode = null;
            customerName = null;
            documents = null;
            valueMinor = null;
        }

        var already = _db.Exec(
            "SELECT COALESCE(SUM(bags), 0) AS total FROM production_batch_allocations " +
            "WHERE batch_code = ? COLLATE NOCASE",
            batchCodeValue).Rows[0].GetInt64("total");
        var goodBags = batch.GetInt64("good_bags");
        if (already + request.Bags.Value > goodBags)
        {
            throw new ConfigurationRefusalException(422, "Batch allocation · exceeds good bags");
        }

        _db.Exec(
            "INSERT INTO production_batch_allocations(" +
            "batch_code, kind, bags, trip_no, stop_seq, customer_code, " +
            "customer_name, vehicle_plate, rider_name, documents, value_minor, " +
            "occurred_on, created_by, created_at) " +
            "VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?)",
            batchCodeValue,
            kind,
            request.Bags.Value,
            tripNo,
            stopSeq,
            customerCode,
            customerName,
            vehiclePlate,
            riderName,
            documents,
            valueMinor,
            occurredOn,
            actorName,
            now);
        var id = _db.Exec("SELECT last_insert_rowid() AS id").Rows[0].GetInt64("id");
        return ReadAllocation(id)
            ?? throw new InvalidOperationException("Inserted batch allocation is missing.");
    }

    // Recalls --------------------------------------------------------------

    public RecallResponse RaiseRecall(
        string? batchCode,
        RecallCreateRequest? request,
        string? actor)
    {
        EnsureReady();
        var batch = FindBatchRow(batchCode);
        if (request is null)
        {
            throw new ConfigurationRefusalException(400, "Recall · unreadable");
        }
        var reason = (request.Reason ?? string.Empty).Trim();
        if (reason.Length == 0)
        {
            throw new ConfigurationRefusalException(422, "Recall · reason required");
        }
        if (reason.Length > ReasonMaxLength)
        {
            throw new ConfigurationRefusalException(422, "Recall · reason too long");
        }
        var actorName = (actor ?? string.Empty).Trim();
        if (actorName.Length == 0)
        {
            throw new ConfigurationRefusalException(422, "Recall · actor required");
        }
        if (actorName.Length > ActorMaxLength)
        {
            throw new ConfigurationRefusalException(422, "Recall · actor too long");
        }
        var batchCodeValue = batch.GetString("batch_code");
        if (FindRecallByBatch(batchCodeValue) is not null)
        {
            throw new ConfigurationRefusalException(409, "Recall · already raised");
        }
        var runNo = batch.GetString("run_no");
        var runRows = _db.Exec(
            "SELECT status FROM production_runs WHERE run_no = ? COLLATE NOCASE",
            runNo).Rows;
        if (runRows.Count == 0 || runRows[0].GetString("status") != "released")
        {
            throw new ConfigurationRefusalException(422, "Recall · batch not released");
        }

        var allocations = ReadAllocations(batchCodeValue);
        var goodBags = (int)batch.GetInt64("good_bags");
        var delivered = allocations
            .Where(row => row.Kind == "delivered")
            .Sum(row => row.Bags);
        var onVehicle = allocations
            .Where(row => row.Kind == "on_vehicle")
            .Sum(row => row.Bags);
        var wasted = allocations
            .Where(row => row.Kind == "wasted")
            .Sum(row => row.Bags);
        var depot = goodBags - delivered - onVehicle - wasted;
        var costPerGoodBag = batch.GetInt64("cost_per_good_bag_minor");
        var now = _clock();
        var nowText = now.ToString("O");
        var raisedOn = DateOnly.FromDateTime(now.UtcDateTime)
            .ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        var recallNo = NextRecallNo();
        _db.Exec(
            "INSERT INTO production_recalls(" +
            "recall_no, batch_code, run_no, reason, status, good_bags, " +
            "delivered_bags, depot_bags, vehicle_bags, quarantined_bags, " +
            "wasted_bags, cost_per_good_bag_minor, currency, raised_on, " +
            "raised_at, raised_by, created_at) " +
            "VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?)",
            recallNo,
            batchCodeValue,
            runNo,
            reason,
            "open",
            goodBags,
            delivered,
            depot,
            onVehicle,
            0,
            wasted,
            costPerGoodBag,
            batch.GetString("currency"),
            raisedOn,
            nowText,
            actorName,
            nowText);
        return ReadRecall(FindRecallRow(recallNo)
            ?? throw new InvalidOperationException("Inserted recall is missing."));
    }

    public RecallResponse GetRecall(string? recallNo)
    {
        EnsureReady();
        var code = (recallNo ?? string.Empty).Trim();
        var row = code.Length == 0 ? null : FindRecallRow(code);
        if (row is null)
        {
            throw new ConfigurationRefusalException(404, "Recall · not found");
        }
        return ReadRecall(row);
    }

    public RecallNoticesResponse GetNotices(string? recallNo)
    {
        EnsureReady();
        var code = (recallNo ?? string.Empty).Trim();
        var recall = code.Length == 0 ? null : FindRecallRow(code);
        if (recall is null)
        {
            throw new ConfigurationRefusalException(404, "Recall · not found");
        }
        var register = BuildRegister(recall);
        var delivered = (int)recall.GetInt64("delivered_bags");
        var stops = register.Rows.Count;
        var bags = register.Rows.Sum(row => row.Bags);
        var told = register.Rows.Count(row => row.State == "told");
        var unreachable = register.Rows.Count(row => row.State == "unreachable");
        var pending = stops - told - unreachable;
        var toldBags = register.Rows
            .Where(row => row.State is "told" or "unreachable")
            .Sum(row => row.Bags);
        var pendingBags = bags - toldBags;
        var stopLabel = unreachable > 0
            ? $"Check · {told} told + {unreachable} unreachable + {pending} pending = {stops} stops"
            : $"Check · {told} told + {pending} pending = {stops} stops";
        var checks = new List<RecallCheckResponse>
        {
            new(
                stopLabel,
                stops.ToString(CultureInfo.InvariantCulture),
                told + unreachable + pending == stops),
            new(
                $"Check · {toldBags} told bags + {pendingBags} pending bags = {delivered} delivered",
                bags.ToString(CultureInfo.InvariantCulture),
                bags == delivered && toldBags + pendingBags == bags),
        };
        var asOf = DateOnly.FromDateTime(_clock().UtcDateTime)
            .ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        return new RecallNoticesResponse(
            recall.GetString("recall_no"),
            recall.GetString("batch_code"),
            asOf,
            stops,
            bags,
            told,
            unreachable,
            pending,
            register.Rows.Sum(row => row.ReturnedBags),
            register.Rows.Sum(row => row.WrittenOffBags),
            register.Rows,
            checks);
    }

    public RecallNoticeRowResponse RecordNotice(
        string? recallNo,
        RecallNoticeRecordRequest? request,
        string? actor)
    {
        EnsureReady();
        var code = (recallNo ?? string.Empty).Trim();
        var recall = code.Length == 0 ? null : FindRecallRow(code);
        if (recall is null)
        {
            throw new ConfigurationRefusalException(404, "Recall · not found");
        }
        if (request is null)
        {
            throw new ConfigurationRefusalException(400, "Recall notice · unreadable");
        }
        if (recall.GetString("status") != "open")
        {
            throw new ConfigurationRefusalException(422, "Recall notice · recall closed");
        }
        var outcome = (request.Outcome ?? string.Empty).Trim().ToLowerInvariant();
        if (outcome.Length == 0)
        {
            throw new ConfigurationRefusalException(422, "Recall notice · outcome required");
        }
        if (!NoticeOutcomes.Contains(outcome, StringComparer.Ordinal))
        {
            throw new ConfigurationRefusalException(422, "Recall notice · outcome invalid");
        }
        var actorName = (actor ?? string.Empty).Trim();
        if (actorName.Length == 0)
        {
            throw new ConfigurationRefusalException(422, "Recall notice · actor required");
        }
        if (actorName.Length > ActorMaxLength)
        {
            throw new ConfigurationRefusalException(422, "Recall notice · actor too long");
        }
        var note = NullIfBlank(request.Note);
        if (note is not null && note.Length > NoticeNoteMaxLength)
        {
            throw new ConfigurationRefusalException(422, "Recall notice · note too long");
        }
        if (request.StopId is null)
        {
            throw new ConfigurationRefusalException(422, "Recall notice · stop required");
        }
        var batchCode = recall.GetString("batch_code");
        var stopRows = _db.Exec(
            "SELECT id, trip_no, stop_seq, customer_code, customer_name, bags " +
            "FROM production_batch_allocations " +
            "WHERE batch_code = ? COLLATE NOCASE AND kind = 'delivered' " +
            "AND id = ? AND bags > 0",
            batchCode,
            request.StopId.Value).Rows;
        if (stopRows.Count == 0)
        {
            throw new ConfigurationRefusalException(422, "Recall notice · stop unknown");
        }
        var stop = stopRows[0];
        var nowText = _clock().ToString("O");
        var recallNoValue = recall.GetString("recall_no");

        if (outcome is "told" or "unreachable")
        {
            if (request.Bags is > 0)
            {
                throw new ConfigurationRefusalException(422, "Recall notice · bags not allowed");
            }
            if (request.Bags is < 0)
            {
                throw new ConfigurationRefusalException(422, "Recall notice · bags invalid");
            }
            var customerCode = stop.GetNullableString("customer_code");
            var stops = _db.Exec(
                "SELECT id FROM production_batch_allocations " +
                "WHERE batch_code = ? COLLATE NOCASE AND kind = 'delivered' " +
                "AND bags > 0 AND customer_code = ? COLLATE NOCASE " +
                "ORDER BY id",
                batchCode,
                customerCode ?? string.Empty).Rows;
            var latest = LatestConversationOutcomes(recallNoValue);
            foreach (var row in stops)
            {
                var stopId = row.GetInt64("id");
                var isSelected = stopId == request.StopId.Value;
                if (!isSelected
                    && latest.TryGetValue(stopId, out var previous)
                    && previous == outcome)
                {
                    continue;
                }
                InsertNotice(recallNoValue, stopId, outcome, null, note, nowText, actorName);
            }
        }
        else
        {
            if (request.Bags is null)
            {
                throw new ConfigurationRefusalException(422, "Recall notice · bags required");
            }
            if (request.Bags <= 0)
            {
                throw new ConfigurationRefusalException(422, "Recall notice · bags invalid");
            }
            var stopBags = (int)stop.GetInt64("bags");
            var settled = _db.Exec(
                "SELECT COALESCE(SUM(bags), 0) AS total FROM production_recall_notices " +
                "WHERE recall_no = ? COLLATE NOCASE AND stop_id = ? " +
                "AND outcome IN ('returned', 'written_off')",
                recallNoValue,
                request.StopId.Value).Rows[0].GetInt64("total");
            if (settled + request.Bags.Value > stopBags)
            {
                throw new ConfigurationRefusalException(422, "Recall notice · bags exceed");
            }
            InsertNotice(
                recallNoValue,
                request.StopId.Value,
                outcome,
                request.Bags.Value,
                note,
                nowText,
                actorName);
        }

        var register = BuildRegister(recall);
        return register.Rows.First(row => row.StopId == request.StopId.Value);
    }

    public RecallResponse CloseRecall(string? recallNo, string? actor)
    {
        EnsureReady();
        var code = (recallNo ?? string.Empty).Trim();
        var recall = code.Length == 0 ? null : FindRecallRow(code);
        if (recall is null)
        {
            throw new ConfigurationRefusalException(404, "Recall · not found");
        }
        var actorName = (actor ?? string.Empty).Trim();
        if (actorName.Length == 0)
        {
            throw new ConfigurationRefusalException(422, "Recall close · actor required");
        }
        if (actorName.Length > ActorMaxLength)
        {
            throw new ConfigurationRefusalException(422, "Recall close · actor too long");
        }
        if (recall.GetString("status") != "open")
        {
            throw new ConfigurationRefusalException(409, "Recall close · already closed");
        }

        var register = BuildRegister(recall);
        var pending = register.Rows.Count(row =>
            row.State is not ("told" or "unreachable"));
        if (pending > 0)
        {
            throw new ConfigurationRefusalException(422, "Recall close · notice pending");
        }
        var delivered = (int)recall.GetInt64("delivered_bags");
        var settled = register.Rows.Sum(row => row.ReturnedBags + row.WrittenOffBags);
        if (settled != delivered)
        {
            throw new ConfigurationRefusalException(422, "Recall close · bags unaccounted");
        }

        var nowText = _clock().ToString("O");
        _db.Exec(
            "UPDATE production_recalls SET status = 'closed', closed_at = ?, closed_by = ? " +
            "WHERE recall_no = ? COLLATE NOCASE AND status = 'open'",
            nowText,
            actorName,
            recall.GetString("recall_no"));
        return ReadRecall(FindRecallRow(recall.GetString("recall_no"))
            ?? throw new InvalidOperationException("Closed recall is missing."));
    }

    public RecallResponse CreditRecall(string? recallNo, string? actor)
    {
        EnsureReady();
        var code = (recallNo ?? string.Empty).Trim();
        var recall = code.Length == 0 ? null : FindRecallRow(code);
        if (recall is null)
        {
            throw new ConfigurationRefusalException(404, "Recall · not found");
        }
        var actorName = (actor ?? string.Empty).Trim();
        if (actorName.Length == 0)
        {
            throw new ConfigurationRefusalException(422, "Recall credit · actor required");
        }
        if (actorName.Length > ActorMaxLength)
        {
            throw new ConfigurationRefusalException(422, "Recall credit · actor too long");
        }
        var recallNoValue = recall.GetString("recall_no");
        if (recall.GetString("status") != "closed")
        {
            throw new ConfigurationRefusalException(409, "Recall credit · recall not closed");
        }
        var creditedAlready = _db.Exec(
            "SELECT COUNT(*) AS n FROM production_recall_credits " +
            "WHERE recall_no = ? COLLATE NOCASE",
            recallNoValue).Rows[0].GetInt64("n");
        if (creditedAlready > 0)
        {
            throw new ConfigurationRefusalException(409, "Recall credit · already credited");
        }

        var register = BuildRegister(recall);
        var settledStops = register.Rows
            .Where(row => row.ReturnedBags + row.WrittenOffBags > 0)
            .GroupBy(row => row.StopId)
            .Select(group => group.First())
            .ToList();
        if (settledStops.Count == 0)
        {
            throw new ConfigurationRefusalException(422, "Recall credit · nothing to credit");
        }

        var batchCode = recall.GetString("batch_code");
        var currency = recall.GetString("currency");
        var businessDate = recall.GetString("raised_on");
        var cpgb = recall.GetInt64("cost_per_good_bag_minor");
        var inclusivePercent = InclusiveTaxPercent(batchCode, businessDate);
        var nowText = _clock().ToString("O");
        var drafts = new List<CreditDraft>();
        for (var index = 0; index < settledStops.Count; index++)
        {
            var stop = settledStops[index];
            var settledBags = stop.ReturnedBags + stop.WrittenOffBags;
            var allocationRows = _db.Exec(
                "SELECT bags, documents, value_minor, trip_no, stop_seq, " +
                "customer_code, customer_name FROM production_batch_allocations " +
                "WHERE id = ? AND batch_code = ? COLLATE NOCASE " +
                "AND kind = 'delivered' AND bags > 0",
                stop.StopId,
                batchCode).Rows;
            if (allocationRows.Count == 0)
            {
                throw new ConfigurationRefusalException(422, "Recall credit · stop unknown");
            }
            var allocation = allocationRows[0];
            var documents = NullIfBlank(allocation.GetNullableString("documents"));
            if (documents is null)
            {
                throw new ConfigurationRefusalException(422, "Recall credit · document missing");
            }
            if (allocation.Get("value_minor") is null)
            {
                throw new ConfigurationRefusalException(422, "Recall credit · value missing");
            }
            var valueMinor = allocation.GetInt64("value_minor");
            if (valueMinor <= 0)
            {
                throw new ConfigurationRefusalException(422, "Recall credit · value invalid");
            }
            var stopBags = (int)allocation.GetInt64("bags");
            if (settledBags > stopBags)
            {
                throw new ConfigurationRefusalException(422, "Recall credit · bags exceed");
            }
            var gross = settledBags == stopBags
                ? valueMinor
                : RoundHalfUp((decimal)valueMinor * settledBags / stopBags);
            var kind = documents.ToUpperInvariant().Contains("INV", StringComparison.Ordinal)
                ? CreditNoteKind
                : RefundKind;
            var tax = TaxInside(gross, inclusivePercent);
            var lossAtCost = checked((long)settledBags * cpgb);
            var prefix = kind == CreditNoteKind ? "CN" : "RF";
            var sequence = (index + 1).ToString("00", CultureInfo.InvariantCulture);
            drafts.Add(new CreditDraft(
                stop.StopId,
                allocation.GetString("trip_no"),
                (int)allocation.GetInt64("stop_seq"),
                allocation.GetString("customer_code"),
                allocation.GetString("customer_name"),
                kind,
                $"{prefix}-{recallNoValue}-{sequence}",
                settledBags,
                gross,
                tax,
                kind == RefundKind ? gross : 0,
                lossAtCost,
                currency,
                businessDate,
                nowText,
                actorName));
        }

        foreach (var draft in drafts)
        {
            _db.Exec(
                "INSERT INTO production_recall_credits(" +
                "recall_no, stop_id, trip_no, stop_seq, customer_code, customer_name, " +
                "kind, doc_no, settled_bags, gross_minor, tax_minor, refund_minor, " +
                "loss_at_cost_minor, currency, business_date, posted_at, posted_by) " +
                "VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?)",
                recallNoValue,
                draft.StopId,
                draft.TripNo,
                draft.StopSeq,
                draft.CustomerCode,
                draft.CustomerName,
                draft.Kind,
                draft.DocNo,
                draft.SettledBags,
                draft.GrossMinor,
                draft.TaxMinor,
                draft.RefundMinor,
                draft.LossAtCostMinor,
                draft.Currency,
                draft.BusinessDate,
                draft.PostedAt,
                draft.PostedBy);
        }
        return ReadRecall(FindRecallRow(recallNoValue)
            ?? throw new InvalidOperationException("Credited recall is missing."));
    }

    // Internals ------------------------------------------------------------

    private void EnsureReady() => TenantMigrations.ApplyPending(_db, _clock);

    private TenantSqlRow FindBatchRow(string? batchCode)
    {
        EnsureReady();
        var code = (batchCode ?? string.Empty).Trim();
        if (code.Length == 0)
        {
            throw new ConfigurationRefusalException(404, "Batch · not found");
        }
        var rows = _db.Exec(
            "SELECT batch_code, run_no, product_sku, product_name, good_bags, " +
            "cost_per_good_bag_minor, currency, expiry_date, shelf_life_days, " +
            "released_at, released_by, film_lot FROM production_batches " +
            "WHERE batch_code = ? COLLATE NOCASE",
            code).Rows;
        if (rows.Count == 0)
        {
            throw new ConfigurationRefusalException(404, "Batch · not found");
        }
        return rows[0];
    }

    private TenantSqlRow? FindRecallByBatch(string batchCode)
    {
        var rows = _db.Exec(
            "SELECT r.recall_no, r.batch_code, r.run_no, r.reason, r.status, " +
            "r.good_bags, r.delivered_bags, r.depot_bags, r.vehicle_bags, " +
            "r.quarantined_bags, r.wasted_bags, r.cost_per_good_bag_minor, " +
            "r.currency, r.raised_on, r.raised_at, r.raised_by, r.closed_at, " +
            "r.closed_by, r.created_at, b.expiry_date AS batch_expiry_date " +
            "FROM production_recalls r " +
            "JOIN production_batches b ON b.batch_code = r.batch_code COLLATE NOCASE " +
            "WHERE r.batch_code = ? COLLATE NOCASE",
            batchCode).Rows;
        return rows.Count == 0 ? null : rows[0];
    }

    private TenantSqlRow? FindRecallRow(string recallNo)
    {
        var rows = _db.Exec(
            "SELECT r.recall_no, r.batch_code, r.run_no, r.reason, r.status, " +
            "r.good_bags, r.delivered_bags, r.depot_bags, r.vehicle_bags, " +
            "r.quarantined_bags, r.wasted_bags, r.cost_per_good_bag_minor, " +
            "r.currency, r.raised_on, r.raised_at, r.raised_by, r.closed_at, " +
            "r.closed_by, r.created_at, b.expiry_date AS batch_expiry_date " +
            "FROM production_recalls r " +
            "JOIN production_batches b ON b.batch_code = r.batch_code COLLATE NOCASE " +
            "WHERE r.recall_no = ? COLLATE NOCASE",
            recallNo).Rows;
        return rows.Count == 0 ? null : rows[0];
    }

    private RecallResponse ReadRecall(TenantSqlRow row)
    {
        var recallNo = row.GetString("recall_no");
        var goodBags = (int)row.GetInt64("good_bags");
        var delivered = (int)row.GetInt64("delivered_bags");
        var depot = (int)row.GetInt64("depot_bags");
        var vehicle = (int)row.GetInt64("vehicle_bags");
        var quarantined = (int)row.GetInt64("quarantined_bags");
        var wasted = (int)row.GetInt64("wasted_bags");
        var cpgb = row.GetInt64("cost_per_good_bag_minor");
        var currency = row.GetString("currency");
        var register = BuildRegister(row);
        var isClosed = row.GetString("status") == "closed";
        var custody = new List<RecallCustodyRowResponse>
        {
            new("Delivered to customers", delivered, Value(delivered, cpgb),
                isClosed ? "notified" : "notify the stop", "no"),
            new("In the depot", depot, Value(depot, cpgb),
                isClosed ? "quarantined" : "quarantine",
                depot > 0 ? "yes · zero delta" : "no"),
            new("On a vehicle", vehicle, Value(vehicle, cpgb), "—", "no"),
            new("Already quarantined", quarantined, Value(quarantined, cpgb), "—", "no"),
        };
        if (wasted > 0)
        {
            custody.Add(new("Wasted", wasted, Value(wasted, cpgb), "—", "no"));
        }
        var account = delivered + depot + vehicle + quarantined + wasted;
        var valueMinor = Value(goodBags, cpgb);
        var checks = new List<RecallCheckResponse>
        {
            new(
                "Check · " + string.Join(" + ", custody
                    .Where(item => item.Bags > 0)
                    .Select(item => item.Bags.ToString(CultureInfo.InvariantCulture)))
                + $" = {goodBags} good bags",
                goodBags.ToString(CultureInfo.InvariantCulture),
                account == goodBags),
            new(
                $"Check · {goodBags} bags × {FormatMoney(cpgb, currency)} = " +
                $"{FormatMoney(valueMinor, currency)}",
                FormatMoney(valueMinor, currency),
                valueMinor == (long)goodBags * cpgb),
        };
        var returned = register.Rows.Sum(item => item.ReturnedBags);
        var writtenOff = register.Rows.Sum(item => item.WrittenOffBags);
        var money = ReadMoney(recallNo, currency);
        return new RecallResponse(
            recallNo,
            row.GetString("batch_code"),
            row.GetString("batch_expiry_date"),
            row.GetString("reason"),
            row.GetString("status"),
            goodBags,
            row.GetString("raised_on"),
            row.GetString("raised_at"),
            row.GetString("raised_by"),
            NullIfBlank(row.GetNullableString("closed_at")),
            NullIfBlank(row.GetNullableString("closed_by")),
            cpgb,
            currency,
            valueMinor,
            delivered,
            depot,
            vehicle,
            quarantined,
            wasted,
            register.Rows.Count(item => item.State == "told"),
            register.Rows.Count(item => item.State == "unreachable"),
            register.Rows.Count(item => item.State is not ("told" or "unreachable")),
            returned,
            writtenOff,
            Math.Max(0, delivered - returned - writtenOff),
            custody,
            checks,
            money);
    }

    private RecallMoneyResponse? ReadMoney(string recallNo, string currency)
    {
        var rows = new List<RecallMoneyRowResponse>();
        foreach (var row in _db.Exec(
                     "SELECT stop_id, trip_no, stop_seq, customer_code, customer_name, " +
                     "kind, doc_no, settled_bags, gross_minor, tax_minor, refund_minor, " +
                     "loss_at_cost_minor, business_date, posted_at, posted_by " +
                     "FROM production_recall_credits WHERE recall_no = ? COLLATE NOCASE " +
                     "ORDER BY id",
                     recallNo).Rows)
        {
            rows.Add(new RecallMoneyRowResponse(
                row.GetInt64("stop_id"),
                row.GetString("trip_no"),
                (int)row.GetInt64("stop_seq"),
                row.GetString("customer_code"),
                row.GetString("customer_name"),
                row.GetString("kind"),
                row.GetString("doc_no"),
                (int)row.GetInt64("settled_bags"),
                row.GetInt64("gross_minor"),
                row.GetInt64("tax_minor"),
                row.GetInt64("refund_minor"),
                row.Get("loss_at_cost_minor") is null
                    ? null
                    : row.GetInt64("loss_at_cost_minor"),
                row.GetString("business_date"),
                row.GetString("posted_at"),
                row.GetString("posted_by")));
        }
        if (rows.Count == 0)
        {
            return null;
        }

        var creditNotes = rows.Count(row => row.Kind == CreditNoteKind);
        var refunds = rows.Count(row => row.Kind == RefundKind);
        var noteWord = creditNotes == 1 ? "credit note" : "credit notes";
        var refundWord = refunds == 1 ? "refund" : "refunds";
        var documentWord = rows.Count == 1 ? "document" : "documents";
        var credited = rows
            .Where(row => row.Kind == CreditNoteKind)
            .Sum(row => row.GrossMinor);
        var refunded = rows.Sum(row => row.RefundMinor);
        var gross = rows.Sum(row => row.GrossMinor);
        var unrecovered = gross - credited - refunded;
        var checks = new List<RecallCheckResponse>
        {
            new(
                $"Check · {creditNotes} {noteWord} + {refunds} {refundWord} " +
                $"= {rows.Count} {documentWord}",
                rows.Count.ToString(CultureInfo.InvariantCulture),
                creditNotes + refunds == rows.Count),
            new(
                $"Check · {FormatMoney(credited, currency)} credited + " +
                $"{FormatMoney(refunded, currency)} refunded + " +
                $"{FormatMoney(unrecovered, currency)} unrecovered = " +
                $"{FormatMoney(gross, currency)} settled value",
                FormatMoney(gross, currency),
                credited + refunded + unrecovered == gross),
        };
        var byStop = rows
            .GroupBy(row => row.StopId)
            .Select(group => group.First())
            .ToList();
        var settledBags = byStop.Sum(row => row.SettledBags);
        var lossTotal = byStop.Any(row => row.LossAtCostMinor is not null)
            ? byStop.Sum(row => row.LossAtCostMinor ?? 0)
            : (long?)null;
        if (lossTotal is not null)
        {
            var costRows = _db.Exec(
                "SELECT cost_per_good_bag_minor FROM production_recalls " +
                "WHERE recall_no = ? COLLATE NOCASE",
                recallNo).Rows;
            if (costRows.Count > 0)
            {
                var rate = costRows[0].GetInt64("cost_per_good_bag_minor");
                checks.Add(new RecallCheckResponse(
                    $"Check · {settledBags} bags × {FormatMoney(rate, currency)} = " +
                    $"{FormatMoney(lossTotal.Value, currency)} loss at cost",
                    FormatMoney(lossTotal.Value, currency),
                    checked((long)settledBags * rate) == lossTotal.Value));
            }
        }
        return new RecallMoneyResponse(
            rows.Count,
            settledBags,
            gross,
            rows.Sum(row => row.TaxMinor),
            refunded,
            lossTotal,
            currency,
            rows,
            checks);
    }

    private NoticeRegister BuildRegister(TenantSqlRow recall)
    {
        var recallNo = recall.GetString("recall_no");
        var batchCode = recall.GetString("batch_code");
        var stops = _db.Exec(
            "SELECT id, trip_no, stop_seq, customer_code, customer_name, bags " +
            "FROM production_batch_allocations " +
            "WHERE batch_code = ? COLLATE NOCASE AND kind = 'delivered' AND bags > 0 " +
            "ORDER BY trip_no COLLATE NOCASE, stop_seq, id",
            batchCode).Rows;
        var acts = _db.Exec(
            "SELECT id, stop_id, outcome, bags, note, noted_at, noted_by " +
            "FROM production_recall_notices WHERE recall_no = ? COLLATE NOCASE " +
            "ORDER BY id",
            recallNo).Rows;
        var byStop = acts.GroupBy(act => act.GetInt64("stop_id"))
            .ToDictionary(group => group.Key, group => group.ToList());
        var rows = new List<RecallNoticeRowResponse>();
        foreach (var stop in stops)
        {
            var stopId = stop.GetInt64("id");
            var stopActs = byStop.TryGetValue(stopId, out var list)
                ? list
                : new List<TenantSqlRow>();
            var latestConversation = stopActs
                .LastOrDefault(act => act.GetString("outcome") is "told" or "unreachable");
            var latest = stopActs.LastOrDefault();
            var returned = stopActs
                .Where(act => act.GetString("outcome") == "returned")
                .Sum(act => act.GetNullableString("bags") is { } text
                    ? long.Parse(text, CultureInfo.InvariantCulture)
                    : 0);
            var writtenOff = stopActs
                .Where(act => act.GetString("outcome") == "written_off")
                .Sum(act => act.GetNullableString("bags") is { } text
                    ? long.Parse(text, CultureInfo.InvariantCulture)
                    : 0);
            var customerCode = stop.GetString("customer_code");
            var phoneRows = _db.Exec(
                "SELECT phone FROM dispatch_customers WHERE code = ? COLLATE NOCASE",
                customerCode).Rows;
            var phone = phoneRows.Count == 0
                ? null
                : NullIfBlank(phoneRows[0].GetNullableString("phone"));
            string state;
            string action;
            if (latestConversation is not null)
            {
                state = latestConversation.GetString("outcome") == "told"
                    ? "told"
                    : "unreachable";
                action = state == "told"
                    ? "—"
                    : phone is null ? "record the visit" : "record the call";
            }
            else if (phone is null)
            {
                state = "no phone";
                action = "record the visit";
            }
            else if (returned > 0 || writtenOff > 0)
            {
                state = "returned";
                action = "record the call";
            }
            else
            {
                state = "not yet";
                action = "record the call";
            }
            rows.Add(new RecallNoticeRowResponse(
                stopId,
                stop.GetString("trip_no"),
                (int)stop.GetInt64("stop_seq"),
                customerCode,
                stop.GetString("customer_name"),
                phone,
                (int)stop.GetInt64("bags"),
                state,
                action,
                (int)returned,
                (int)writtenOff,
                latest is null ? null : latest.GetString("noted_at"),
                latest is null ? null : latest.GetString("noted_by"),
                latest is null ? null : NullIfBlank(latest.GetNullableString("note"))));
        }
        return new NoticeRegister(rows);
    }

    private Dictionary<long, string> LatestConversationOutcomes(string recallNo)
    {
        var result = new Dictionary<long, string>();
        foreach (var act in _db.Exec(
                     "SELECT stop_id, outcome FROM production_recall_notices " +
                     "WHERE recall_no = ? COLLATE NOCASE " +
                     "AND outcome IN ('told', 'unreachable') ORDER BY id",
                     recallNo).Rows)
        {
            result[act.GetInt64("stop_id")] = act.GetString("outcome");
        }
        return result;
    }

    private void InsertNotice(
        string recallNo,
        long stopId,
        string outcome,
        int? bags,
        string? note,
        string notedAt,
        string notedBy)
    {
        _db.Exec(
            "INSERT INTO production_recall_notices(" +
            "recall_no, stop_id, outcome, bags, note, noted_at, noted_by) " +
            "VALUES (?, ?, ?, ?, ?, ?, ?)",
            recallNo,
            stopId,
            outcome,
            bags,
            note,
            notedAt,
            notedBy);
    }

    private List<AllocationRow> ReadAllocations(string batchCode)
    {
        var rows = new List<AllocationRow>();
        foreach (var row in _db.Exec(
                     "SELECT id, batch_code, kind, bags, trip_no, stop_seq, " +
                     "customer_code, customer_name, vehicle_plate, rider_name, " +
                     "documents, value_minor, occurred_on, created_by, created_at " +
                     "FROM production_batch_allocations " +
                     "WHERE batch_code = ? COLLATE NOCASE ORDER BY id",
                     batchCode).Rows)
        {
            rows.Add(new AllocationRow(
                row.GetInt64("id"),
                row.GetString("batch_code"),
                row.GetString("kind"),
                (int)row.GetInt64("bags"),
                NullIfBlank(row.GetNullableString("trip_no")),
                row.Get("stop_seq") is null ? null : (int)row.GetInt64("stop_seq"),
                NullIfBlank(row.GetNullableString("customer_code")),
                NullIfBlank(row.GetNullableString("customer_name")),
                NullIfBlank(row.GetNullableString("vehicle_plate")),
                NullIfBlank(row.GetNullableString("rider_name")),
                NullIfBlank(row.GetNullableString("documents")),
                row.Get("value_minor") is null ? null : row.GetInt64("value_minor"),
                row.GetString("occurred_on"),
                row.GetString("created_by"),
                row.GetString("created_at")));
        }
        return rows;
    }

    private static List<BatchTraceRowResponse> BuildTraceRows(List<AllocationRow> allocations)
    {
        var groups = new Dictionary<string, StopGroup>(StringComparer.OrdinalIgnoreCase);
        foreach (var allocation in allocations)
        {
            if (allocation.Kind is not ("delivered" or "unsold_return"))
            {
                continue;
            }
            var key = $"{allocation.TripNo}|{allocation.StopSeq}";
            if (!groups.TryGetValue(key, out var group))
            {
                group = new StopGroup
                {
                    StopId = allocation.Id,
                    StopSeq = allocation.StopSeq ?? 0,
                    TripNo = allocation.TripNo ?? string.Empty,
                    CustomerCode = allocation.CustomerCode ?? string.Empty,
                    CustomerName = allocation.CustomerName ?? string.Empty,
                    VehiclePlate = allocation.VehiclePlate,
                    RiderName = allocation.RiderName,
                };
                groups[key] = group;
            }
            if (allocation.Kind == "delivered")
            {
                group.DeliveredBags += allocation.Bags;
                group.ValueMinor += allocation.ValueMinor ?? 0;
                if (!string.IsNullOrWhiteSpace(allocation.Documents))
                {
                    group.Documents = allocation.Documents;
                }
                group.VehiclePlate ??= allocation.VehiclePlate;
                group.RiderName ??= allocation.RiderName;
            }
            else
            {
                group.ReturnedBags += allocation.Bags;
                if (!string.IsNullOrWhiteSpace(allocation.Documents))
                {
                    group.Documents ??= allocation.Documents;
                }
                group.VehiclePlate ??= allocation.VehiclePlate;
                group.RiderName ??= allocation.RiderName;
            }
        }
        return groups.Values
            .OrderBy(group => group.TripNo, StringComparer.OrdinalIgnoreCase)
            .ThenBy(group => group.StopSeq)
            .ThenBy(group => group.StopId)
            .Select(group => new BatchTraceRowResponse(
                group.StopId,
                group.StopSeq,
                group.TripNo,
                group.CustomerCode,
                group.CustomerName,
                group.VehiclePlate,
                group.RiderName,
                group.DeliveredBags,
                group.ReturnedBags,
                group.Documents,
                group.ValueMinor))
            .ToList();
    }

    private BatchAllocationResponse? ReadAllocation(long id)
    {
        var rows = _db.Exec(
            "SELECT id, batch_code, kind, bags, trip_no, stop_seq, customer_code, " +
            "customer_name, vehicle_plate, rider_name, documents, value_minor, " +
            "occurred_on, created_by, created_at " +
            "FROM production_batch_allocations WHERE id = ?",
            id).Rows;
        if (rows.Count == 0)
        {
            return null;
        }
        var row = rows[0];
        return new BatchAllocationResponse(
            row.GetInt64("id"),
            row.GetString("batch_code"),
            row.GetString("kind"),
            (int)row.GetInt64("bags"),
            NullIfBlank(row.GetNullableString("trip_no")),
            row.Get("stop_seq") is null ? null : (int)row.GetInt64("stop_seq"),
            NullIfBlank(row.GetNullableString("customer_code")),
            NullIfBlank(row.GetNullableString("customer_name")),
            NullIfBlank(row.GetNullableString("vehicle_plate")),
            NullIfBlank(row.GetNullableString("rider_name")),
            NullIfBlank(row.GetNullableString("documents")),
            row.Get("value_minor") is null ? null : row.GetInt64("value_minor"),
            row.GetString("occurred_on"),
            row.GetString("created_by"),
            row.GetString("created_at"));
    }

    private BatchResponse ReadBatch(TenantSqlRow row)
    {
        var recallNo = NullIfBlank(row.GetNullableString("recall_no"));
        var unit = new ProductLineStore(_db, () => DateTimeOffset.UtcNow)
            .UnitForSku(row.GetString("product_sku"));
        return new BatchResponse(
            row.GetString("batch_code"),
            row.GetString("run_no"),
            row.GetString("product_sku"),
            row.GetString("product_name"),
            (int)row.GetInt64("good_bags"),
            row.GetInt64("cost_per_good_bag_minor"),
            row.GetString("currency"),
            row.GetString("expiry_date"),
            (int)row.GetInt64("shelf_life_days"),
            row.GetString("released_at"),
            row.GetString("released_by"),
            NullIfBlank(row.GetNullableString("film_lot")),
            recallNo is not null,
            recallNo)
        {
            UnitLabel = unit?.AtomicUnit ?? "bag",
            UnitsPerSellable = unit?.UnitsPerSellable ?? 1,
            CapacityUnit = unit?.CapacityUnit ?? "bags/hour",
        };
    }

    private string NextRecallNo()
    {
        var rows = _db.Exec(
            "SELECT recall_no FROM production_recalls").Rows;
        var next = 1;
        foreach (var row in rows)
        {
            var text = row.GetString("recall_no");
            if (text.StartsWith("RC-", StringComparison.OrdinalIgnoreCase)
                && int.TryParse(
                    text[3..],
                    NumberStyles.Integer,
                    CultureInfo.InvariantCulture,
                    out var number)
                && number >= next)
            {
                next = number + 1;
            }
        }
        return $"RC-{next.ToString("D4", CultureInfo.InvariantCulture)}";
    }

    private decimal InclusiveTaxPercent(string batchCode, string businessDate)
    {
        var taxCodeRows = _db.Exec(
            "SELECT p.tax_rate_code FROM production_batches b " +
            "JOIN configuration_products p ON p.sku = b.product_sku " +
            "WHERE b.batch_code = ? COLLATE NOCASE",
            batchCode).Rows;
        if (taxCodeRows.Count == 0)
        {
            return 0m;
        }
        var taxCode = NullIfBlank(taxCodeRows[0].GetNullableString("tax_rate_code"));
        if (taxCode is null)
        {
            return 0m;
        }
        var rateRows = _db.Exec(
            "SELECT id FROM configuration_tax_rates WHERE code = ? COLLATE NOCASE " +
            "AND effective_from <= ? AND (effective_to IS NULL OR effective_to >= ?) " +
            "ORDER BY effective_from DESC, id DESC LIMIT 1",
            taxCode,
            businessDate,
            businessDate).Rows;
        if (rateRows.Count == 0)
        {
            return 0m;
        }
        decimal percent = 0m;
        foreach (var part in _db.Exec(
                     "SELECT percent, amount_type, inclusive " +
                     "FROM configuration_tax_rate_parts WHERE rate_id = ? ORDER BY seq",
                     rateRows[0].GetInt64("id")).Rows)
        {
            if (part.GetInt64("inclusive") != 1
                || !string.Equals(
                    part.GetString("amount_type"),
                    "percent",
                    StringComparison.Ordinal))
            {
                continue;
            }
            percent += decimal.Parse(
                part.GetString("percent"),
                NumberStyles.Number,
                CultureInfo.InvariantCulture);
        }
        return percent;
    }

    private static long TaxInside(long gross, decimal inclusivePercent)
    {
        if (gross <= 0 || inclusivePercent <= 0)
        {
            return 0;
        }
        var net = RoundHalfUp(gross * 100m / (100m + inclusivePercent));
        return Math.Max(0, gross - net);
    }

    private static long RoundHalfUp(decimal value)
        => (long)decimal.Round(value, 0, MidpointRounding.AwayFromZero);

    private string NormalizeDate(string? value)
    {
        var text = (value ?? string.Empty).Trim();
        if (text.Length == 0)
        {
            return DateOnly.FromDateTime(_clock().UtcDateTime)
                .ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        }
        if (!DateOnly.TryParseExact(
                text,
                "yyyy-MM-dd",
                CultureInfo.InvariantCulture,
                DateTimeStyles.None,
                out _))
        {
            throw new ConfigurationRefusalException(422, "Batch allocation · date invalid");
        }
        return text;
    }

    private static long Value(int bags, long costPerGoodBagMinor)
        => checked((long)bags * costPerGoodBagMinor);

    private static string FormatMoney(long minor, string currency)
    {
        _ = currency;
        return (minor / 100m).ToString("N2", CultureInfo.InvariantCulture);
    }

    private static string? NullIfBlank(string? value)
    {
        var text = (value ?? string.Empty).Trim();
        return text.Length == 0 ? null : text;
    }

    private sealed record AllocationRow(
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

    private sealed class StopGroup
    {
        public long StopId { get; set; }
        public int StopSeq { get; set; }
        public string TripNo { get; set; } = string.Empty;
        public string CustomerCode { get; set; } = string.Empty;
        public string CustomerName { get; set; } = string.Empty;
        public string? VehiclePlate { get; set; }
        public string? RiderName { get; set; }
        public int DeliveredBags { get; set; }
        public int ReturnedBags { get; set; }
        public string? Documents { get; set; }
        public long ValueMinor { get; set; }
    }

    private sealed record NoticeRegister(List<RecallNoticeRowResponse> Rows);

    private sealed record CreditDraft(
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
        string Currency,
        string BusinessDate,
        string PostedAt,
        string PostedBy);
}
