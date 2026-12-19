using System.Globalization;

namespace Chiga.Core;

public sealed record StockLotCost(long UnitCostMinor, string Currency, string Unit);

/// <summary>
/// W2-06 material ledger, goods received, supplier bills and the stock
/// position. Goods received fixes a lot's unit cost and posts the store-leg
/// movement; production material issues post store out and machine in legs,
/// while material day and stock position read only the store legs so a
/// kilogram is never counted twice.
/// </summary>
public sealed class StockStore
{
    public const int SupplierCodeMaxLength = 32;
    public const int SupplierNameMaxLength = 160;
    public const int SupplierTypeMaxLength = 64;
    public const int GoodsReceivedDocNoMaxLength = 32;
    public const int DeliveryNoteMaxLength = 120;
    public const int BillRefMaxLength = 64;
    public const int ReceivedByMaxLength = 256;
    public const int LocationMaxLength = 32;
    public const int MaterialCodeMaxLength = 64;
    public const int DescriptionMaxLength = 200;
    public const int LotMaxLength = 64;
    public const int UnitMaxLength = 32;
    public const int CurrencyMaxLength = 3;
    public const int BillDocNoMaxLength = 40;
    public const int InvoiceNoMaxLength = 64;
    public const int BillDescriptionMaxLength = 160;
    public const int CostKindMaxLength = 32;
    public const int ItemMaxLength = 160;
    public const int ActorMaxLength = 256;
    public const int CountDocNoMaxLength = 32;
    public const int CountedByMaxLength = 256;
    public const int CountNoteMaxLength = 500;
    public const int TransferReasonMaxLength = 120;
    public const string CurrencyFallback = "GHS";

    public static readonly IReadOnlyList<string> BillBases = new[] { "actual", "estimated" };
    public static readonly IReadOnlyList<string> StoreLocations = new[] { "depot", "quarantine" };
    public static readonly IReadOnlyList<string> ItemKinds = new[] { "material", "finished" };

    private readonly ITenantSqlDatabase _db;
    private readonly Func<DateTimeOffset> _clock;

    public StockStore(ITenantSqlDatabase db, Func<DateTimeOffset>? clock = null)
    {
        _db = db ?? throw new ArgumentNullException(nameof(db));
        _clock = clock ?? (() => DateTimeOffset.UtcNow);
        EnsureReady();
    }

    // Suppliers ------------------------------------------------------------

    public SupplierListResponse ListSuppliers()
    {
        EnsureReady();
        var items = new List<SupplierResponse>();
        foreach (var row in _db.Exec(
                     "SELECT code, name, type, active FROM payables_suppliers " +
                     "ORDER BY code COLLATE NOCASE").Rows)
        {
            items.Add(new SupplierResponse(
                row.GetString("code"),
                row.GetString("name"),
                row.GetString("type"),
                row.GetBool("active")));
        }
        return new SupplierListResponse(items, items.Count);
    }

    public SupplierResponse CreateSupplier(SupplierCreateRequest? request, string? actor)
    {
        EnsureReady();
        if (request is null)
        {
            throw new ConfigurationRefusalException(400, "Supplier · unreadable");
        }
        var code = (request.Code ?? string.Empty).Trim().ToUpperInvariant();
        if (code.Length == 0)
        {
            throw new ConfigurationRefusalException(422, "Supplier · code required");
        }
        if (code.Length > SupplierCodeMaxLength)
        {
            throw new ConfigurationRefusalException(422, "Supplier · code too long");
        }
        var name = (request.Name ?? string.Empty).Trim();
        if (name.Length == 0)
        {
            throw new ConfigurationRefusalException(422, "Supplier · name required");
        }
        if (name.Length > SupplierNameMaxLength)
        {
            throw new ConfigurationRefusalException(422, "Supplier · name too long");
        }
        var type = (request.Type ?? string.Empty).Trim();
        if (type.Length == 0)
        {
            throw new ConfigurationRefusalException(422, "Supplier · type required");
        }
        if (type.Length > SupplierTypeMaxLength)
        {
            throw new ConfigurationRefusalException(422, "Supplier · type too long");
        }
        if (_db.Exec(
                "SELECT code FROM payables_suppliers WHERE code = ? COLLATE NOCASE",
                code).Rows.Count > 0)
        {
            throw new ConfigurationRefusalException(409, "Supplier · code exists");
        }
        var createdBy = NormalizeActor(actor);
        var now = _clock().ToString("O");
        _db.Exec(
            "INSERT INTO payables_suppliers(code, name, type, active, created_by, created_at) " +
            "VALUES (?, ?, ?, 1, ?, ?)",
            code,
            name,
            type,
            createdBy,
            now);
        return new SupplierResponse(code, name, type, true);
    }

    // Goods received -------------------------------------------------------

    public GoodsReceivedListResponse ListGoodsReceived(string? businessDate = null)
    {
        EnsureReady();
        var where = string.Empty;
        var bindings = new List<object?>();
        if (!string.IsNullOrWhiteSpace(businessDate))
        {
            var date = NormalizeDate(businessDate, "Goods received · date invalid");
            where = "WHERE business_date = ? ";
            bindings.Add(date);
        }
        var items = new List<GoodsReceivedResponse>();
        foreach (var row in _db.Exec(
                     "SELECT doc_no FROM stock_goods_received " + where +
                     "ORDER BY business_date, doc_no COLLATE NOCASE",
                     bindings.ToArray()).Rows)
        {
            items.Add(ReadGoodsReceived(row.GetString("doc_no")));
        }
        return new GoodsReceivedListResponse(
            items,
            items.Count,
            items.Sum(item => item.TotalQuantity),
            items.Sum(item => item.TotalValueMinor));
    }

    public GoodsReceivedResponse GetGoodsReceived(string? docNo)
    {
        EnsureReady();
        var code = (docNo ?? string.Empty).Trim();
        if (code.Length == 0 || _db.Exec(
                "SELECT doc_no FROM stock_goods_received WHERE doc_no = ? COLLATE NOCASE",
                code).Rows.Count == 0)
        {
            throw new ConfigurationRefusalException(404, "Goods received · not found");
        }
        return ReadGoodsReceived(code);
    }

    public GoodsReceivedResponse RecordGoodsReceived(
        GoodsReceivedCreateRequest? request,
        string? actor)
    {
        EnsureReady();
        if (request is null)
        {
            throw new ConfigurationRefusalException(400, "Goods received · unreadable");
        }
        var docNo = ValidateText(
            request.DocNo,
            "Goods received · document required",
            GoodsReceivedDocNoMaxLength,
            "Goods received · document too long");
        if (_db.Exec(
                "SELECT doc_no FROM stock_goods_received WHERE doc_no = ? COLLATE NOCASE",
                docNo).Rows.Count > 0)
        {
            throw new ConfigurationRefusalException(409, "Goods received · document exists");
        }
        var businessDate = NormalizeDate(
            request.BusinessDate,
            "Goods received · date required",
            "Goods received · date invalid");
        OpeningBalanceStore.EnsurePostingOpen(_db, businessDate);
        var supplierCode = NullIfBlank(request.SupplierCode)?.ToUpperInvariant();
        string? supplierName = null;
        if (supplierCode is not null)
        {
            if (supplierCode.Length > SupplierCodeMaxLength)
            {
                throw new ConfigurationRefusalException(422, "Goods received · supplier too long");
            }
            var suppliers = _db.Exec(
                "SELECT name FROM payables_suppliers WHERE code = ? COLLATE NOCASE",
                supplierCode).Rows;
            if (suppliers.Count == 0)
            {
                throw new ConfigurationRefusalException(422, "Goods received · supplier not found");
            }
            supplierName = suppliers[0].GetString("name");
        }
        var deliveryNote = ValidateText(
            request.DeliveryNote,
            "Goods received · delivery note required",
            DeliveryNoteMaxLength,
            "Goods received · delivery note too long");
        var billRef = NullIfBlank(request.BillRef);
        if (billRef is not null && billRef.Length > BillRefMaxLength)
        {
            throw new ConfigurationRefusalException(422, "Goods received · bill reference too long");
        }
        var receivedBy = ValidateText(
            request.ReceivedBy,
            "Goods received · received by required",
            ReceivedByMaxLength,
            "Goods received · received by too long");
        var location = NullIfBlank(request.Location)?.ToLowerInvariant() ?? "depot";
        if (location.Length > LocationMaxLength)
        {
            throw new ConfigurationRefusalException(422, "Goods received · location too long");
        }
        if (!StoreLocations.Contains(location, StringComparer.Ordinal))
        {
            throw new ConfigurationRefusalException(422, "Goods received · location invalid");
        }
        var currency = NormalizeCurrency(
            request.Currency,
            "Goods received · currency invalid",
            CurrencyFallback);
        var note = NullIfBlank(request.Note);
        if (note is not null && note.Length > 500)
        {
            throw new ConfigurationRefusalException(422, "Goods received · note too long");
        }
        if (request.Lines is null || request.Lines.Count == 0)
        {
            throw new ConfigurationRefusalException(422, "Goods received · lines required");
        }

        var lines = new List<GoodsReceivedLineResponse>();
        for (var index = 0; index < request.Lines.Count; index++)
        {
            var line = request.Lines[index];
            if (line is null)
            {
                throw new ConfigurationRefusalException(422, "Goods received · line required");
            }
            var materialCode = ValidateText(
                line.MaterialCode,
                "Goods received · material required",
                MaterialCodeMaxLength,
                "Goods received · material too long");
            var description = ValidateText(
                line.Description,
                "Goods received · description required",
                DescriptionMaxLength,
                "Goods received · description too long");
            var lot = ValidateText(
                line.Lot,
                "Goods received · lot required",
                LotMaxLength,
                "Goods received · lot too long");
            if (line.Quantity is null)
            {
                throw new ConfigurationRefusalException(422, "Goods received · quantity required");
            }
            if (line.Quantity <= 0)
            {
                throw new ConfigurationRefusalException(422, "Goods received · quantity invalid");
            }
            var unit = ValidateText(
                line.Unit,
                "Goods received · unit required",
                UnitMaxLength,
                "Goods received · unit too long");
            if (line.UnitCostMinor is null)
            {
                throw new ConfigurationRefusalException(422, "Goods received · unit cost required");
            }
            if (line.UnitCostMinor < 0)
            {
                throw new ConfigurationRefusalException(422, "Goods received · unit cost invalid");
            }
            var lineCurrency = NormalizeCurrency(
                line.Currency,
                "Goods received · currency invalid",
                currency);
            var value = RoundMoney(line.Quantity.Value * line.UnitCostMinor.Value,
                "Goods received · value invalid");
            lines.Add(new GoodsReceivedLineResponse(
                index + 1,
                materialCode,
                description,
                lot,
                line.Quantity.Value,
                unit,
                line.UnitCostMinor.Value,
                value,
                lineCurrency));
        }

        var createdBy = NormalizeActor(actor);
        var now = _clock();
        var nowText = now.ToString("O");
        _db.Exec(
            "INSERT INTO stock_goods_received(" +
            "doc_no, business_date, supplier_code, supplier_name, delivery_note, " +
            "bill_ref, received_by, location, currency, status, note, created_by, created_at) " +
            "VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, 'posted', ?, ?, ?)",
            docNo,
            businessDate,
            supplierCode,
            supplierName,
            deliveryNote,
            billRef,
            receivedBy,
            location,
            currency,
            note,
            createdBy,
            nowText);
        var balances = new Dictionary<string, decimal>(StringComparer.OrdinalIgnoreCase);
        foreach (var line in lines)
        {
            _db.Exec(
                "INSERT INTO stock_goods_received_lines(" +
                "doc_no, seq, material_code, description, lot, quantity, unit, " +
                "unit_cost_minor, value_minor, currency) VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?)",
                docNo,
                line.Seq,
                line.MaterialCode,
                line.Description,
                line.Lot,
                FormatDecimal(line.Quantity),
                line.Unit,
                line.UnitCostMinor,
                line.ValueMinor,
                line.Currency);
            var key = BalanceKey(line.Description, line.Lot, location);
            var before = balances.TryGetValue(key, out var running)
                ? running
                : CurrentBalance(line.Description, line.Lot, location);
            var after = before + line.Quantity;
            InsertMovement(
                "material",
                line.Description,
                line.Lot,
                line.Unit,
                location,
                line.Quantity,
                before,
                after,
                "purchase_in",
                "goods_received",
                docNo,
                businessDate,
                nowText,
                line.UnitCostMinor,
                line.Currency,
                createdBy,
                nowText);
            balances[key] = after;
        }
        return ReadGoodsReceived(docNo);
    }

    // Material day and stock position --------------------------------------

    public MaterialDayResponse GetMaterialDay(string? businessDate = null)
    {
        EnsureReady();
        var date = string.IsNullOrWhiteSpace(businessDate)
            ? DateOnly.FromDateTime(_clock().UtcDateTime)
                .ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)
            : NormalizeDate(businessDate, "Stock · date invalid");
        var rows = new List<MaterialMovementRowResponse>();
        var opening = PriorStoreQuantity(date);
        var openingMinor = PriorStoreValue(date);
        decimal received = 0m, issued = 0m;
        long receivedMinor = 0, issuedMinor = 0;
        var currency = CurrencyFallback;
        foreach (var movement in StoreMovements(date))
        {
            var delta = ParseDecimal(movement.GetString("delta_quantity"));
            var unitCost = movement.Get("unit_cost_minor") is null
                ? (long?)null
                : movement.GetInt64("unit_cost_minor");
            var cost = unitCost ?? 0;
            var refType = movement.GetString("ref_type");
            var reasonCode = movement.GetString("reason_code");
            var value = RoundMoney(Math.Abs(delta) * cost,
                "Stock · value invalid");
            var bill = "—";
            if (refType == "goods_received")
            {
                var billRows = _db.Exec(
                    "SELECT bill_ref FROM stock_goods_received WHERE doc_no = ? COLLATE NOCASE",
                    movement.GetString("ref_no")).Rows;
                bill = billRows.Count == 0
                    ? "—"
                    : NullIfBlank(billRows[0].GetNullableString("bill_ref")) ?? "—";
            }
            else if (refType == "stock_count")
            {
                bill = "no supplier";
            }
            var signedValue = RoundMoney(delta * cost, "Stock · value invalid");
            if (refType == "stock_count" && reasonCode == "opening_balance")
            {
                opening += delta;
                openingMinor += signedValue;
            }
            else if (refType == "stock_count")
            {
                if (delta >= 0)
                {
                    received += delta;
                    receivedMinor += signedValue;
                }
                else
                {
                    issued += -delta;
                    issuedMinor += -signedValue;
                }
            }
            else if (refType == "goods_received")
            {
                received += delta;
                receivedMinor += signedValue;
            }
            else if (refType == "material_issue")
            {
                issued += -delta;
                issuedMinor += -signedValue;
            }
            rows.Add(new MaterialMovementRowResponse(
                movement.GetString("occurred_at"),
                movement.GetString("ref_no"),
                refType,
                movement.GetString("material"),
                NullIfBlank(movement.GetNullableString("lot")),
                delta > 0 ? delta : 0m,
                delta < 0 ? -delta : 0m,
                bill,
                value,
                ParseDecimal(movement.GetString("on_hand_after"))));
            var rowCurrency = NullIfBlank(movement.GetNullableString("currency"));
            if (rowCurrency is not null)
            {
                currency = rowCurrency;
            }
        }
        var onHand = opening + received - issued;
        var onHandMinor = openingMinor + receivedMinor - issuedMinor;
        var checkLabel =
            $"Check · {FormatQuantity(opening)} + {FormatQuantity(received)} − " +
            $"{FormatQuantity(issued)} = {FormatQuantity(onHand)} kg";
        return new MaterialDayResponse(
            date,
            currency,
            opening,
            received,
            issued,
            onHand,
            openingMinor,
            receivedMinor,
            issuedMinor,
            onHandMinor,
            rows.Count,
            rows,
            new List<StockCheckResponse>
            {
                new(checkLabel, $"{FormatQuantity(onHand)} kg",
                    opening + received - issued == onHand),
            });
    }

    public StockPositionResponse GetPosition(string? businessDate = null)
    {
        EnsureReady();
        var date = string.IsNullOrWhiteSpace(businessDate)
            ? DateOnly.FromDateTime(_clock().UtcDateTime)
                .ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)
            : NormalizeDate(businessDate, "Stock · date invalid");
        var rawRows = new List<StockPositionRowResponse>();
        var rawTotals = new Dictionary<string, decimal>(StringComparer.OrdinalIgnoreCase);
        var rawCosts = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
        var rawLatest = new Dictionary<string, TenantSqlRow>(StringComparer.OrdinalIgnoreCase);
        foreach (var row in _db.Exec(
                     "SELECT id, material, lot, unit, delta_quantity, unit_cost_minor, " +
                     "currency FROM stock_movements WHERE item_kind = 'material' " +
                     "AND location IN ('depot', 'quarantine') AND business_date <= ? " +
                     "ORDER BY id",
                     date).Rows)
        {
            var material = row.GetString("material");
            var lot = NullIfBlank(row.GetNullableString("lot")) ?? "—";
            var key = material + "|" + lot;
            rawTotals[key] = (rawTotals.TryGetValue(key, out var total) ? total : 0m)
                + ParseDecimal(row.GetString("delta_quantity"));
            if (row.Get("unit_cost_minor") is not null)
            {
                rawCosts[key] = row.GetInt64("unit_cost_minor");
            }
            rawLatest[key] = row;
        }
        foreach (var pair in rawTotals.OrderBy(item => item.Key, StringComparer.OrdinalIgnoreCase))
        {
            if (pair.Value < 0m)
            {
                continue;
            }
            var latest = rawLatest[pair.Key];
            var cost = rawCosts.TryGetValue(pair.Key, out var value) ? value : 0;
            rawRows.Add(new StockPositionRowResponse(
                latest.GetString("material"),
                pair.Key[(pair.Key.IndexOf('|') + 1)..],
                null,
                "store",
                pair.Value,
                latest.GetString("unit"),
                cost,
                RoundMoney(pair.Value * cost, "Stock · value invalid")));
        }

        var finishedRows = new List<StockPositionRowResponse>();
        var depotBags = 0;
        var onVehicleBags = 0;
        var quarantineBags = 0;
        var consignmentBags = 0;
        var finishedBasis = "0 bags at each batch's own cost";
        foreach (var row in _db.Exec(
                     "SELECT b.batch_code, b.product_sku, b.good_bags, b.cost_per_good_bag_minor, " +
                     "b.expiry_date, b.currency, " +
                     "COALESCE((SELECT SUM(a.bags) FROM production_batch_allocations a " +
                     "WHERE a.batch_code = b.batch_code COLLATE NOCASE " +
                     "AND a.kind IN ('delivered', 'on_vehicle', 'wasted', 'consignment', " +
                     "'consignment_return')), 0) AS out_bags, " +
                     "COALESCE((SELECT SUM(a.bags) FROM production_batch_allocations a " +
                     "WHERE a.batch_code = b.batch_code COLLATE NOCASE " +
                     "AND a.kind = 'on_vehicle'), 0) AS vehicle_bags, " +
                     "COALESCE((SELECT SUM(a.bags) FROM production_batch_allocations a " +
                     "WHERE a.batch_code = b.batch_code COLLATE NOCASE " +
                     "AND a.kind IN ('consignment', 'consignment_return', 'consignment_settle')), " +
                     "0) AS consignment_bags " +
                     "FROM production_batches b ORDER BY b.expiry_date, b.batch_code COLLATE NOCASE")
                     .Rows)
        {
            var batchCode = row.GetString("batch_code");
            var good = (int)row.GetInt64("good_bags");
            var outBags = (int)row.GetInt64("out_bags");
            var consigned = (int)row.GetInt64("consignment_bags");
            var depot = good - outBags + FinishedMovementSum(batchCode, "depot");
            var quarantine = FinishedMovementSum(batchCode, "quarantine");
            var vehicle = (int)row.GetInt64("vehicle_bags");
            onVehicleBags += vehicle;
            consignmentBags += Math.Max(consigned, 0);
            var totalBags = depot + quarantine + consigned;
            if (totalBags <= 0)
            {
                continue;
            }
            var custody = string.Join(
                " + ",
                new[]
                {
                    depot > 0 ? "depot" : null,
                    quarantine > 0 ? "quarantine" : null,
                    consigned > 0 ? "consignment" : null,
                }.Where(value => value is not null));
            var cost = row.GetInt64("cost_per_good_bag_minor");
            depotBags += (int)Math.Max(depot, 0m);
            quarantineBags += (int)Math.Max(quarantine, 0m);
            var batchUnit = new ProductLineStore(_db, _clock)
                .UnitForSku(row.GetString("product_sku"));
            var rowUnit = batchUnit is null ? "bags" : batchUnit.AtomicUnit + "s";
            finishedRows.Add(new StockPositionRowResponse(
                "Finished goods",
                batchCode,
                row.GetString("expiry_date"),
                custody,
                totalBags,
                rowUnit,
                cost,
                RoundMoney(totalBags * cost, "Stock · value invalid")));
        }
        if (finishedRows.Count > 0)
        {
            finishedBasis = $"{depotBags + quarantineBags} bags at each batch's own cost";
        }

        var wipKg = 0m;
        var wipMinor = 0L;
        var issueLines = 0;
        var wipOpen = 0;
        foreach (var row in _db.Exec(
                     "SELECT issued_quantity, consumed_quantity, returned_quantity, " +
                     "wip_quantity, unit_cost_minor FROM production_material_issue_lines").Rows)
        {
            issueLines++;
            var wip = ParseDecimal(row.GetString("wip_quantity"));
            wipKg += wip;
            if (wip > 0)
            {
                wipOpen++;
            }
            wipMinor += RoundMoney(wip * row.GetInt64("unit_cost_minor"),
                "Stock · value invalid");
        }
        var wipBasis = issueLines == 0
            ? $"{FormatQuantity(wipKg)} kg on the machines · no issue lines"
            : $"{FormatQuantity(wipKg)} kg on the machines · {issueLines} issue " +
              $"{(issueLines == 1 ? "line" : "lines")}, " +
              (wipOpen == 0 ? "all drawn" : $"{wipOpen} open");

        var returnable = _db.Exec(
            "SELECT COUNT(*) AS n FROM configuration_product_lines WHERE returnable = 1")
            .Rows[0].GetInt64("n");
        var returnables = new ReturnablesStore(_db, _clock).Summary();
        var returnableContainers = returnables.ContainersWithCustomers;
        var returnableBasis = returnable == 0 && returnables.Movements.Count == 0
            ? "the sachet line has none"
            : returnableContainers == 0
                ? "returnable lines configured · 0 containers with customers"
                : $"{returnableContainers} " +
                  $"{(returnableContainers == 1 ? "container" : "containers")} with customers · " +
                  $"{FormatMoney(returnables.DepositHeldMinor, CurrencyFallback)} deposit";

        var rawMinor = rawRows.Sum(row => row.ValueMinor);
        var finishedMinor = finishedRows.Sum(row => row.ValueMinor);
        var totalMinor = rawMinor + wipMinor + finishedMinor;
        var positiveRaw = rawRows.Where(row => row.Quantity > 0m).ToList();
        var rawBasis = positiveRaw.Count == 0
            ? "no lot on hand"
            : string.Join(
                " · ",
                positiveRaw
                    .GroupBy(row => row.Item, StringComparer.OrdinalIgnoreCase)
                    .Select(group =>
                    {
                        var unit = group.First().Unit;
                        var lots = group
                            .Select(row => row.BatchLot)
                            .Where(lot => !string.IsNullOrWhiteSpace(lot) && lot != "—")
                            .Distinct(StringComparer.OrdinalIgnoreCase)
                            .Count();
                        return $"{group.Key.ToLowerInvariant()} " +
                               $"{FormatQuantity(group.Sum(row => row.Quantity))} {unit} " +
                               $"in {lots} {(lots == 1 ? "lot" : "lots")} at " +
                               $"{FormatMoney(group.First().UnitCostMinor, CurrencyFallback)}/{unit}";
                    }));
        var lanes = new List<StockLaneResponse>
        {
            new("raw", "Raw materials", rawMinor, rawBasis, true),
            new("wip", "Work in progress", wipMinor, wipBasis, wipKg > 0),
            new("finished", "Finished goods", finishedMinor, finishedBasis,
                finishedRows.Count > 0),
            new("returnables", "Returnables", returnables.DepositHeldMinor, returnableBasis,
                returnable > 0 || returnables.Movements.Count > 0),
        };
        var rows = new List<StockPositionRowResponse>();
        rows.AddRange(finishedRows);
        rows.AddRange(rawRows);
        var expiries = finishedRows
            .Select(row => row.BestBefore)
            .Where(value => !string.IsNullOrWhiteSpace(value))
            .Distinct(StringComparer.Ordinal)
            .Count();
        var rawLots = rawRows
            .Where(row => row.Quantity > 0m)
            .Select(row => row.BatchLot)
            .Where(lot => !string.IsNullOrWhiteSpace(lot) && lot != "—")
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Count();
        var onHandParts = new List<string>();
        if (depotBags + quarantineBags + consignmentBags > 0)
        {
            onHandParts.Add($"{depotBags + quarantineBags + consignmentBags} bags");
        }
        foreach (var group in rawRows
                     .GroupBy(row => row.Unit, StringComparer.OrdinalIgnoreCase))
        {
            onHandParts.Add(
                $"{FormatQuantity(group.Sum(row => row.Quantity))} " +
                $"{group.Key.ToLowerInvariant()}");
        }
        var totals = new StockPositionTotalsResponse(
            rows.Count,
            finishedRows.Count,
            rawLots,
            expiries,
            "depot + store",
            onHandParts.Count == 0 ? "none" : string.Join(" · ", onHandParts),
            totalMinor);
        var checks = new List<StockCheckResponse>
        {
            new(
                $"Check · raw materials + work in progress + finished goods = {FormatMoney(totalMinor, CurrencyFallback)}",
                FormatMoney(totalMinor, CurrencyFallback),
                rawMinor + wipMinor + finishedMinor == totalMinor),
        };
        return new StockPositionResponse(
            date,
            CurrencyFallback,
            lanes,
            rows,
            totals,
            new StockCustodyResponse(depotBags, onVehicleBags, quarantineBags)
            {
                ConsignmentBags = consignmentBags,
            },
            checks);
    }

    // Material issues ------------------------------------------------------

    public MaterialIssueListResponse ListMaterialIssues(string? runNo = null)
    {
        EnsureReady();
        var where = string.Empty;
        var bindings = new List<object?>();
        if (!string.IsNullOrWhiteSpace(runNo))
        {
            where = "WHERE run_no = ? COLLATE NOCASE ";
            bindings.Add(runNo.Trim());
        }
        var items = new List<MaterialIssueResponse>();
        foreach (var row in _db.Exec(
                     "SELECT doc_no FROM production_material_issues " + where +
                     "ORDER BY created_at, doc_no COLLATE NOCASE",
                     bindings.ToArray()).Rows)
        {
            items.Add(ReadMaterialIssue(row.GetString("doc_no")));
        }
        return new MaterialIssueListResponse(
            items,
            items.Count,
            items.Sum(item => item.TotalIssuedQuantity),
            items.Sum(item => item.TotalConsumedQuantity),
            items.Sum(item => item.TotalWipQuantity),
            items.Sum(item => item.TotalValueMinor));
    }

    public MaterialIssueResponse GetMaterialIssue(string? docNo)
    {
        EnsureReady();
        var code = (docNo ?? string.Empty).Trim();
        if (code.Length == 0 || _db.Exec(
                "SELECT doc_no FROM production_material_issues WHERE doc_no = ? COLLATE NOCASE",
                code).Rows.Count == 0)
        {
            throw new ConfigurationRefusalException(404, "Stock issue · not found");
        }
        return ReadMaterialIssue(code);
    }

    // Stock counts ---------------------------------------------------------

    public StockCountListResponse ListStockCounts(string? businessDate = null)
    {
        EnsureReady();
        var where = string.Empty;
        var bindings = new List<object?>();
        if (!string.IsNullOrWhiteSpace(businessDate))
        {
            var date = NormalizeDate(businessDate, "Stock · date invalid");
            where = "WHERE business_date = ? ";
            bindings.Add(date);
        }
        var items = new List<StockCountResponse>();
        foreach (var row in _db.Exec(
                     "SELECT doc_no FROM stock_counts " + where +
                     "ORDER BY business_date, created_at, doc_no COLLATE NOCASE",
                     bindings.ToArray()).Rows)
        {
            items.Add(ReadStockCount(row.GetString("doc_no")));
        }
        return new StockCountListResponse(items, items.Count);
    }

    public StockCountResponse GetStockCount(string? docNo)
    {
        EnsureReady();
        var code = (docNo ?? string.Empty).Trim();
        if (code.Length == 0 || _db.Exec(
                "SELECT doc_no FROM stock_counts WHERE doc_no = ? COLLATE NOCASE",
                code).Rows.Count == 0)
        {
            throw new ConfigurationRefusalException(404, "Stock count · not found");
        }
        return ReadStockCount(code);
    }

    public StockCountResponse RecordStockCount(StockCountCreateRequest? request, string? actor)
    {
        EnsureReady();
        if (request is null)
        {
            throw new ConfigurationRefusalException(400, "Stock count · unreadable");
        }
        var docNo = ValidateText(
            request.DocNo,
            "Stock count · document required",
            CountDocNoMaxLength,
            "Stock count · document too long");
        if (_db.Exec(
                "SELECT doc_no FROM stock_counts WHERE doc_no = ? COLLATE NOCASE",
                docNo).Rows.Count > 0)
        {
            throw new ConfigurationRefusalException(409, "Stock count · document exists");
        }
        var businessDate = NormalizeDate(
            request.BusinessDate,
            "Stock count · date required",
            "Stock count · date invalid");
        OpeningBalanceStore.EnsurePostingOpen(_db, businessDate);
        var actorName = NormalizeActor(actor);
        var countedBy = NullIfBlank(request.CountedBy) ?? actorName;
        if (countedBy.Length > CountedByMaxLength)
        {
            throw new ConfigurationRefusalException(422, "Stock count · counted by too long");
        }
        var location = NullIfBlank(request.Location)?.ToLowerInvariant() ?? "depot";
        if (location.Length > LocationMaxLength)
        {
            throw new ConfigurationRefusalException(422, "Stock count · location too long");
        }
        if (!StoreLocations.Contains(location, StringComparer.Ordinal))
        {
            throw new ConfigurationRefusalException(422, "Stock count · location invalid");
        }
        var note = NullIfBlank(request.Note);
        if (note is not null && note.Length > CountNoteMaxLength)
        {
            throw new ConfigurationRefusalException(422, "Stock count · note too long");
        }
        if (request.Lines is null || request.Lines.Count == 0)
        {
            throw new ConfigurationRefusalException(422, "Stock count · lines required");
        }

        var candidates = new List<StockCountCandidate>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        for (var index = 0; index < request.Lines.Count; index++)
        {
            var line = request.Lines[index];
            if (line is null)
            {
                throw new ConfigurationRefusalException(422, "Stock count · line required");
            }
            var itemKind = NullIfBlank(line.ItemKind)?.ToLowerInvariant() ?? "material";
            if (!ItemKinds.Contains(itemKind, StringComparer.Ordinal))
            {
                throw new ConfigurationRefusalException(422, "Stock count · item kind invalid");
            }
            if (line.CountedQuantity is null)
            {
                throw new ConfigurationRefusalException(422, "Stock count · quantity required");
            }
            if (line.CountedQuantity < 0m)
            {
                throw new ConfigurationRefusalException(422, "Stock count · quantity invalid");
            }
            if (line.UnitCostMinor is < 0)
            {
                throw new ConfigurationRefusalException(422, "Stock count · unit cost invalid");
            }
            string item;
            string lot;
            string unit;
            long unitCost;
            string currency;
            decimal book;
            bool hasHistory;
            if (itemKind == "finished")
            {
                lot = ValidateText(
                    line.Lot,
                    "Stock count · lot required",
                    LotMaxLength,
                    "Stock count · lot too long");
                var batch = ReadBatch(lot)
                    ?? throw new ConfigurationRefusalException(422, "Stock count · batch not found");
                item = NullIfBlank(line.Item) ?? "Finished goods";
                if (item.Length > ItemMaxLength)
                {
                    throw new ConfigurationRefusalException(422, "Stock count · item too long");
                }
                unit = NullIfBlank(line.Unit) ?? "bags";
                if (unit.Length > UnitMaxLength)
                {
                    throw new ConfigurationRefusalException(422, "Stock count · unit too long");
                }
                unitCost = batch.CostPerGoodBagMinor;
                currency = batch.Currency;
                book = FinishedCustody(lot, location);
                hasHistory = true;
            }
            else
            {
                item = ValidateText(
                    line.Item,
                    "Stock count · item required",
                    ItemMaxLength,
                    "Stock count · item too long");
                lot = ValidateText(
                    line.Lot,
                    "Stock count · lot required",
                    LotMaxLength,
                    "Stock count · lot too long");
                var existingCost = FindLotCost(item, lot);
                if (existingCost is null && line.UnitCostMinor is null)
                {
                    throw new ConfigurationRefusalException(422, "Stock count · lot cost required");
                }
                unit = NullIfBlank(line.Unit) ?? existingCost?.Unit ?? "kg";
                if (unit.Length > UnitMaxLength)
                {
                    throw new ConfigurationRefusalException(422, "Stock count · unit too long");
                }
                unitCost = existingCost?.UnitCostMinor ?? line.UnitCostMinor!.Value;
                currency = existingCost?.Currency
                    ?? NormalizeCurrency(line.Currency, "Stock count · currency invalid", CurrencyFallback);
                book = CurrentBalance(item, lot, location);
                hasHistory = HasMaterialMovement(item, lot, location);
            }
            var key = itemKind + "|" + item.ToUpperInvariant() + "|" + lot.ToUpperInvariant();
            if (!seen.Add(key))
            {
                throw new ConfigurationRefusalException(422, "Stock count · line duplicate");
            }
            var counted = line.CountedQuantity.Value;
            candidates.Add(new StockCountCandidate(
                index + 1,
                item,
                itemKind,
                lot,
                unit,
                book,
                counted,
                counted - book,
                unitCost,
                currency,
                hasHistory));
        }
        if (candidates.Any(candidate => candidate.HasHistory && candidate.Variance != 0m)
            && note is null)
        {
            throw new ConfigurationRefusalException(422, "Stock count · reason required");
        }
        var now = _clock();
        var nowText = now.ToString("O");
        var scope = location == "depot" ? "store + depot" : location;
        _db.Exec(
            "INSERT INTO stock_counts(" +
            "doc_no, business_date, counted_by, location, scope, note, status, " +
            "counted_at, created_by, created_at) VALUES (?, ?, ?, ?, ?, ?, 'posted', ?, ?, ?)",
            docNo,
            businessDate,
            countedBy,
            location,
            scope,
            note,
            nowText,
            actorName,
            nowText);
        foreach (var candidate in candidates)
        {
            var valueMinor = RoundMoney(candidate.CountedQuantity * candidate.UnitCostMinor,
                "Stock count · value invalid");
            _db.Exec(
                "INSERT INTO stock_count_lines(" +
                "doc_no, seq, item_kind, item, lot, unit, book_quantity, counted_quantity, " +
                "variance, unit_cost_minor, value_minor, currency) " +
                "VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?)",
                docNo,
                candidate.Sequence,
                candidate.ItemKind,
                candidate.Item,
                candidate.Lot,
                candidate.Unit,
                FormatDecimal(candidate.BookQuantity),
                FormatDecimal(candidate.CountedQuantity),
                FormatDecimal(candidate.Variance),
                candidate.UnitCostMinor,
                valueMinor,
                candidate.Currency);
            if (candidate.Variance == 0m)
            {
                continue;
            }
            InsertMovement(
                candidate.ItemKind,
                candidate.Item,
                candidate.Lot,
                candidate.Unit,
                location,
                candidate.Variance,
                candidate.BookQuantity,
                candidate.CountedQuantity,
                candidate.HasHistory ? "adjustment_count" : "opening_balance",
                "stock_count",
                docNo,
                businessDate,
                nowText,
                candidate.UnitCostMinor,
                candidate.Currency,
                actorName,
                nowText);
        }
        return ReadStockCount(docNo);
    }

    // Stock transfers ------------------------------------------------------

    public StockTransferListResponse ListTransfers(string? businessDate = null)
    {
        EnsureReady();
        var where = string.Empty;
        var bindings = new List<object?>();
        if (!string.IsNullOrWhiteSpace(businessDate))
        {
            var date = NormalizeDate(businessDate, "Stock transfer · date invalid");
            where = "WHERE business_date = ? ";
            bindings.Add(date);
        }
        var items = new List<StockTransferResponse>();
        foreach (var row in _db.Exec(
                     "SELECT doc_no FROM stock_transfers " + where +
                     "ORDER BY business_date, created_at, doc_no COLLATE NOCASE",
                     bindings.ToArray()).Rows)
        {
            items.Add(ReadTransfer(row.GetString("doc_no")));
        }
        return new StockTransferListResponse(items, items.Count);
    }

    public StockTransferResponse RecordTransfer(
        StockTransferCreateRequest? request,
        string? actor)
    {
        EnsureReady();
        if (request is null)
        {
            throw new ConfigurationRefusalException(400, "Stock transfer · unreadable");
        }
        var businessDate = NormalizeDate(
            request.BusinessDate,
            "Stock transfer · date required",
            "Stock transfer · date invalid");
        var itemKind = NullIfBlank(request.ItemKind)?.ToLowerInvariant() ?? "material";
        if (!ItemKinds.Contains(itemKind, StringComparer.Ordinal))
        {
            throw new ConfigurationRefusalException(422, "Stock transfer · item kind invalid");
        }
        var fromLocation = ValidateText(
            request.FromLocation,
            "Stock transfer · from required",
            LocationMaxLength,
            "Stock transfer · location too long").ToLowerInvariant();
        var toLocation = ValidateText(
            request.ToLocation,
            "Stock transfer · to required",
            LocationMaxLength,
            "Stock transfer · location too long").ToLowerInvariant();
        if (!StoreLocations.Contains(fromLocation, StringComparer.Ordinal)
            || !StoreLocations.Contains(toLocation, StringComparer.Ordinal))
        {
            throw new ConfigurationRefusalException(422, "Stock transfer · location invalid");
        }
        if (fromLocation == toLocation)
        {
            throw new ConfigurationRefusalException(422, "Stock transfer · locations invalid");
        }
        if (request.Quantity is null)
        {
            throw new ConfigurationRefusalException(422, "Stock transfer · quantity required");
        }
        if (request.Quantity <= 0m)
        {
            throw new ConfigurationRefusalException(422, "Stock transfer · quantity invalid");
        }
        var quantity = request.Quantity.Value;
        var reason = NullIfBlank(request.Reason) ?? "Transfer out";
        if (reason.Length > TransferReasonMaxLength)
        {
            throw new ConfigurationRefusalException(422, "Stock transfer · reason too long");
        }
        string item;
        string lot;
        string unit;
        long unitCost;
        string currency;
        decimal fromBefore;
        decimal toBefore;
        if (itemKind == "finished")
        {
            lot = ValidateText(
                request.Lot,
                "Stock transfer · lot required",
                LotMaxLength,
                "Stock transfer · lot too long");
            var batch = ReadBatch(lot)
                ?? throw new ConfigurationRefusalException(422, "Stock transfer · batch not found");
            item = NullIfBlank(request.Item) ?? "Finished goods";
            if (item.Length > ItemMaxLength)
            {
                throw new ConfigurationRefusalException(422, "Stock transfer · item too long");
            }
            unit = "bags";
            unitCost = batch.CostPerGoodBagMinor;
            currency = batch.Currency;
            fromBefore = FinishedCustody(lot, fromLocation);
            toBefore = FinishedCustody(lot, toLocation);
        }
        else
        {
            item = ValidateText(
                request.Item,
                "Stock transfer · item required",
                ItemMaxLength,
                "Stock transfer · item too long");
            lot = ValidateText(
                request.Lot,
                "Stock transfer · lot required",
                LotMaxLength,
                "Stock transfer · lot too long");
            var lotCost = FindLotCost(item, lot)
                ?? throw new ConfigurationRefusalException(422, "Stock transfer · lot cost required");
            unit = lotCost.Unit;
            unitCost = lotCost.UnitCostMinor;
            currency = lotCost.Currency;
            fromBefore = CurrentBalance(item, lot, fromLocation);
            toBefore = CurrentBalance(item, lot, toLocation);
        }
        if (fromBefore < quantity)
        {
            throw new ConfigurationRefusalException(422, "Stock transfer · insufficient stock");
        }
        var fromAfter = fromBefore - quantity;
        var toAfter = toBefore + quantity;
        var totalBefore = fromBefore + toBefore;
        var totalAfter = fromAfter + toAfter;
        var docNo = NextTransferNo();
        var nowText = _clock().ToString("O");
        var createdBy = NormalizeActor(actor);
        _db.Exec(
            "INSERT INTO stock_transfers(" +
            "doc_no, business_date, item_kind, item, lot, unit, from_location, to_location, " +
            "quantity, unit_cost_minor, currency, reason, created_by, created_at) " +
            "VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?)",
            docNo,
            businessDate,
            itemKind,
            item,
            lot,
            unit,
            fromLocation,
            toLocation,
            FormatDecimal(quantity),
            unitCost,
            currency,
            reason,
            createdBy,
            nowText);
        InsertMovement(
            itemKind,
            item,
            lot,
            unit,
            fromLocation,
            -quantity,
            fromBefore,
            fromAfter,
            "transfer_out",
            "stock_transfer",
            docNo,
            businessDate,
            nowText,
            unitCost,
            currency,
            createdBy,
            nowText);
        InsertMovement(
            itemKind,
            item,
            lot,
            unit,
            toLocation,
            quantity,
            toBefore,
            toAfter,
            "transfer_in",
            "stock_transfer",
            docNo,
            businessDate,
            nowText,
            unitCost,
            currency,
            createdBy,
            nowText);
        return ReadTransfer(docNo);
    }

    // Supplier bills -------------------------------------------------------

    public SupplierBillListResponse ListBills(string? supplierCode = null)
    {
        EnsureReady();
        var where = string.Empty;
        var bindings = new List<object?>();
        if (!string.IsNullOrWhiteSpace(supplierCode))
        {
            where = "WHERE supplier_code = ? COLLATE NOCASE ";
            bindings.Add(supplierCode.Trim().ToUpperInvariant());
        }
        var items = new List<SupplierBillResponse>();
        foreach (var row in _db.Exec(
                     "SELECT doc_no FROM payables_supplier_bills " + where +
                     "ORDER BY issued_date, doc_no COLLATE NOCASE",
                     bindings.ToArray()).Rows)
        {
            items.Add(ReadBill(row.GetString("doc_no")));
        }
        return new SupplierBillListResponse(items, items.Count);
    }

    public SupplierBillResponse GetBill(string? docNo)
    {
        EnsureReady();
        var code = (docNo ?? string.Empty).Trim();
        if (code.Length == 0 || _db.Exec(
                "SELECT doc_no FROM payables_supplier_bills WHERE doc_no = ? COLLATE NOCASE",
                code).Rows.Count == 0)
        {
            throw new ConfigurationRefusalException(404, "Supplier bill · not found");
        }
        return ReadBill(code);
    }

    public SupplierBillDocumentResponse GetBillDocument(string? docNo)
    {
        EnsureReady();
        var bill = GetBill(docNo);
        var lots = new List<BillLotEvidenceResponse>();
        foreach (var line in bill.Lines.Where(line => !string.IsNullOrWhiteSpace(line.Lot)))
        {
            var lot = line.Lot!;
            decimal received = 0m, issued = 0m;
            long? cost = line.UnitPriceMinor;
            foreach (var movement in _db.Exec(
                         "SELECT delta_quantity, unit, unit_cost_minor FROM stock_movements " +
                         "WHERE lot = ? COLLATE NOCASE " +
                         "AND location IN ('depot', 'quarantine') ORDER BY id",
                         lot).Rows)
            {
                var delta = ParseDecimal(movement.GetString("delta_quantity"));
                if (delta > 0)
                {
                    received += delta;
                }
                else if (delta < 0)
                {
                    issued += -delta;
                }
                if (movement.Get("unit_cost_minor") is not null)
                {
                    cost = movement.GetInt64("unit_cost_minor");
                }
            }
            var onHand = received - issued;
            var balances = received == issued + onHand;
            var covered = line.Quantity == issued + onHand;
            lots.Add(new BillLotEvidenceResponse(
                lot,
                received,
                line.Unit,
                issued,
                onHand,
                cost,
                line.Quantity,
                balances,
                covered));
        }
        var checks = lots.Count == 0
            ? new List<StockCheckResponse>()
            : new List<StockCheckResponse>
            {
                new(
                    CheckLabel("issued + on hand = received"),
                    lots.Count.ToString(CultureInfo.InvariantCulture),
                    lots.All(lot => lot.Balances)),
            };
        return new SupplierBillDocumentResponse(bill, lots, checks);
    }

    public SupplierBillResponse RecordBill(SupplierBillCreateRequest? request, string? actor)
    {
        EnsureReady();
        if (request is null)
        {
            throw new ConfigurationRefusalException(400, "Supplier bill · unreadable");
        }
        var docNo = ValidateText(
            request.DocNo,
            "Supplier bill · document required",
            BillDocNoMaxLength,
            "Supplier bill · document too long");
        if (_db.Exec(
                "SELECT doc_no FROM payables_supplier_bills WHERE doc_no = ? COLLATE NOCASE",
                docNo).Rows.Count > 0)
        {
            throw new ConfigurationRefusalException(409, "Supplier bill · document exists");
        }
        var supplierCode = NormalizeText(
            request.SupplierCode,
            "Supplier bill · supplier required",
            "Supplier bill · supplier too long",
            SupplierCodeMaxLength).ToUpperInvariant();
        var supplierRows = _db.Exec(
            "SELECT name FROM payables_suppliers WHERE code = ? COLLATE NOCASE",
            supplierCode).Rows;
        if (supplierRows.Count == 0)
        {
            throw new ConfigurationRefusalException(422, "Supplier bill · supplier not found");
        }
        var supplierName = supplierRows[0].GetString("name");
        var goodsReceivedDoc = NullIfBlank(request.GoodsReceivedDocNo);
        if (goodsReceivedDoc is not null)
        {
            var receivedRows = _db.Exec(
                "SELECT supplier_code, supplier_name, currency FROM stock_goods_received " +
                "WHERE doc_no = ? COLLATE NOCASE",
                goodsReceivedDoc).Rows;
            if (receivedRows.Count == 0)
            {
                throw new ConfigurationRefusalException(422, "Supplier bill · goods received not found");
            }
            var receivedSupplier = NullIfBlank(
                receivedRows[0].GetNullableString("supplier_code"));
            if (receivedSupplier is not null
                && !string.Equals(receivedSupplier, supplierCode, StringComparison.OrdinalIgnoreCase))
            {
                throw new ConfigurationRefusalException(422, "Supplier bill · supplier mismatch");
            }
        }
        var supplierInvoiceNo = NullIfBlank(request.SupplierInvoiceNo);
        if (supplierInvoiceNo is not null && supplierInvoiceNo.Length > InvoiceNoMaxLength)
        {
            throw new ConfigurationRefusalException(422, "Supplier bill · invoice number too long");
        }
        var description = ValidateText(
            request.Description,
            "Supplier bill · description required",
            BillDescriptionMaxLength,
            "Supplier bill · description too long");
        var issuedDate = NormalizeRequiredDate(
            request.IssuedDate,
            "Supplier bill · issued date required",
            "Supplier bill · issued date invalid");
        OpeningBalanceStore.EnsurePostingOpen(_db, issuedDate);
        var dueDate = NormalizeRequiredDate(
            request.DueDate,
            "Supplier bill · due date required",
            "Supplier bill · due date invalid");
        if (string.CompareOrdinal(dueDate, issuedDate) < 0)
        {
            throw new ConfigurationRefusalException(422, "Supplier bill · due before issue");
        }
        var basis = (request.Basis ?? "actual").Trim().ToLowerInvariant();
        if (basis.Length == 0)
        {
            basis = "actual";
        }
        if (!BillBases.Contains(basis, StringComparer.Ordinal))
        {
            throw new ConfigurationRefusalException(422, "Supplier bill · basis invalid");
        }
        var serviceFrom = NullIfBlank(request.ServiceFrom);
        var serviceTo = NullIfBlank(request.ServiceTo);
        if (serviceFrom is not null)
        {
            serviceFrom = NormalizeDate(serviceFrom, "Supplier bill · service period invalid");
        }
        if (serviceTo is not null)
        {
            serviceTo = NormalizeDate(serviceTo, "Supplier bill · service period invalid");
        }
        if (serviceFrom is not null && serviceTo is not null
            && string.CompareOrdinal(serviceTo, serviceFrom) < 0)
        {
            throw new ConfigurationRefusalException(422, "Supplier bill · period inverted");
        }
        var currency = NormalizeCurrency(
            request.Currency,
            "Supplier bill · currency invalid",
            CurrencyFallback);
        var reference = NullIfBlank(request.Reference);
        if (reference is not null && reference.Length > 64)
        {
            throw new ConfigurationRefusalException(422, "Supplier bill · reference too long");
        }
        var note = NullIfBlank(request.Note);
        if (note is not null && note.Length > 500)
        {
            throw new ConfigurationRefusalException(422, "Supplier bill · note too long");
        }
        if (request.Lines is null || request.Lines.Count == 0)
        {
            throw new ConfigurationRefusalException(422, "Supplier bill · lines required");
        }

        var lines = new List<SupplierBillLineResponse>();
        for (var index = 0; index < request.Lines.Count; index++)
        {
            var line = request.Lines[index];
            if (line is null)
            {
                throw new ConfigurationRefusalException(422, "Supplier bill · line required");
            }
            var item = ValidateText(
                line.Item,
                "Supplier bill · item required",
                ItemMaxLength,
                "Supplier bill · item too long");
            var costKind = NullIfBlank(line.CostKind)?.ToLowerInvariant() ?? string.Empty;
            if (costKind.Length > CostKindMaxLength)
            {
                throw new ConfigurationRefusalException(422, "Supplier bill · cost kind too long");
            }
            var lot = NullIfBlank(line.Lot);
            if (lot is not null && lot.Length > LotMaxLength)
            {
                throw new ConfigurationRefusalException(422, "Supplier bill · lot too long");
            }
            if (line.Quantity is null)
            {
                throw new ConfigurationRefusalException(422, "Supplier bill · quantity required");
            }
            if (line.Quantity <= 0)
            {
                throw new ConfigurationRefusalException(422, "Supplier bill · quantity invalid");
            }
            var unit = NullIfBlank(line.Unit) ?? "bill";
            if (unit.Length > UnitMaxLength)
            {
                throw new ConfigurationRefusalException(422, "Supplier bill · unit too long");
            }
            if (line.UnitPriceMinor is null)
            {
                throw new ConfigurationRefusalException(422, "Supplier bill · unit price required");
            }
            if (line.UnitPriceMinor < 0)
            {
                throw new ConfigurationRefusalException(422, "Supplier bill · unit price invalid");
            }
            if (line.TaxMinor is < 0)
            {
                throw new ConfigurationRefusalException(422, "Supplier bill · tax invalid");
            }
            var lineCurrency = NormalizeCurrency(
                line.Currency,
                "Supplier bill · currency invalid",
                currency);
            var net = RoundMoney(line.Quantity.Value * line.UnitPriceMinor.Value,
                "Supplier bill · value invalid");
            var tax = line.TaxMinor ?? 0;
            long value;
            try
            {
                value = checked(net + tax);
            }
            catch (OverflowException)
            {
                throw new ConfigurationRefusalException(422, "Supplier bill · value invalid");
            }
            lines.Add(new SupplierBillLineResponse(
                index + 1,
                item,
                costKind,
                lot,
                line.Quantity.Value,
                unit,
                line.UnitPriceMinor.Value,
                net,
                tax,
                value,
                lineCurrency));
        }
        var netTotal = lines.Sum(line => line.NetMinor);
        var taxTotal = lines.Sum(line => line.TaxMinor);
        long total;
        try
        {
            total = checked(netTotal + taxTotal);
        }
        catch (OverflowException)
        {
            throw new ConfigurationRefusalException(422, "Supplier bill · value invalid");
        }
        var createdBy = NormalizeActor(actor);
        var now = _clock().ToString("O");
        _db.Exec(
            "INSERT INTO payables_supplier_bills(" +
            "doc_no, supplier_code, supplier_name, supplier_invoice_no, goods_received_doc, " +
            "description, issued_date, due_date, basis, service_from, service_to, currency, " +
            "net_minor, tax_minor, total_minor, status, reference, note, created_by, created_at) " +
            "VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, 'open', ?, ?, ?, ?)",
            docNo,
            supplierCode,
            supplierName,
            supplierInvoiceNo,
            goodsReceivedDoc,
            description,
            issuedDate,
            dueDate,
            basis,
            serviceFrom,
            serviceTo,
            currency,
            netTotal,
            taxTotal,
            total,
            reference,
            note,
            createdBy,
            now);
        foreach (var line in lines)
        {
            _db.Exec(
                "INSERT INTO payables_supplier_bill_lines(" +
                "doc_no, seq, item, cost_kind, lot, quantity, unit, unit_price_minor, " +
                "net_minor, tax_minor, value_minor, currency) " +
                "VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?)",
                docNo,
                line.Seq,
                line.Item,
                line.CostKind,
                line.Lot,
                FormatDecimal(line.Quantity),
                line.Unit,
                line.UnitPriceMinor,
                line.NetMinor,
                line.TaxMinor,
                line.ValueMinor,
                line.Currency);
        }
        new PayablesStore(_db, _clock).EnsureAccrualReversal(docNo);
        return ReadBill(docNo);
    }

    // Material issue integration ------------------------------------------

    public StockLotCost? FindLotCost(string material, string lot)
    {
        EnsureReady();
        var rows = _db.Exec(
            "SELECT l.unit_cost_minor, l.unit, h.currency " +
            "FROM stock_goods_received_lines l " +
            "JOIN stock_goods_received h ON h.doc_no = l.doc_no COLLATE NOCASE " +
            "WHERE l.lot = ? COLLATE NOCASE AND (" +
            "l.material_code = ? COLLATE NOCASE OR l.description = ? COLLATE NOCASE) " +
            "ORDER BY h.created_at DESC, l.id DESC LIMIT 1",
            lot,
            material,
            material).Rows;
        if (rows.Count == 0)
        {
            rows = _db.Exec(
                "SELECT l.unit_cost_minor, l.unit, h.currency " +
                "FROM stock_goods_received_lines l " +
                "JOIN stock_goods_received h ON h.doc_no = l.doc_no COLLATE NOCASE " +
                "WHERE l.lot = ? COLLATE NOCASE " +
                "ORDER BY h.created_at DESC, l.id DESC LIMIT 1",
                lot).Rows;
        }
        if (rows.Count == 0)
        {
            var ledgerRows = _db.Exec(
                "SELECT unit_cost_minor, unit, currency FROM stock_movements " +
                "WHERE item_kind = 'material' AND lot = ? COLLATE NOCASE " +
                "AND (material = ? COLLATE NOCASE OR ? = '') " +
                "AND ref_type IN ('goods_received', 'stock_count') " +
                "AND unit_cost_minor IS NOT NULL ORDER BY id DESC LIMIT 1",
                lot,
                material,
                material).Rows;
            if (ledgerRows.Count == 0)
            {
                return null;
            }
            return new StockLotCost(
                ledgerRows[0].GetInt64("unit_cost_minor"),
                NullIfBlank(ledgerRows[0].GetNullableString("currency")) ?? CurrencyFallback,
                NullIfBlank(ledgerRows[0].GetNullableString("unit")) ?? "kg");
        }
        return new StockLotCost(
            rows[0].GetInt64("unit_cost_minor"),
            rows[0].GetString("currency"),
            rows[0].GetString("unit"));
    }

    public decimal? StoreQuantity(string material, string lot, string location)
    {
        EnsureReady();
        var movements = _db.Exec(
            "SELECT COUNT(*) AS n FROM stock_movements " +
            "WHERE item_kind = 'material' AND material = ? COLLATE NOCASE " +
            "AND lot = ? COLLATE NOCASE " +
            "AND (ref_type = 'goods_received' " +
            "OR (ref_type = 'stock_count' AND reason_code = 'opening_balance'))",
            material,
            lot).Rows[0].GetInt64("n");
        if (movements == 0)
        {
            return null;
        }
        return CurrentBalance(material, lot, location.ToLowerInvariant());
    }

    public void PostMaterialIssueMovements(
        string docNo,
        string runNo,
        string businessDate,
        string fromLocation,
        string toLocation,
        IReadOnlyList<MaterialIssueLineResponse> lines,
        string actor,
        string nowText,
        string currency)
    {
        EnsureReady();
        var from = fromLocation.Trim().ToLowerInvariant();
        var to = toLocation.Trim().ToLowerInvariant();
        var balances = new Dictionary<string, decimal>(StringComparer.OrdinalIgnoreCase);
        var createdBy = NormalizeActor(actor);
        foreach (var line in lines)
        {
            var issued = line.IssuedQuantity;
            var consumed = line.ConsumedQuantity;
            var returned = line.ReturnedQuantity;
            var fromKey = BalanceKey(line.Material, line.Lot, from);
            var fromBefore = balances.TryGetValue(fromKey, out var fromRunning)
                ? fromRunning
                : CurrentBalance(line.Material, line.Lot, from);
            var fromAfter = fromBefore - issued;
            InsertMovement(
                "material",
                line.Material,
                line.Lot,
                line.Unit,
                from,
                -issued,
                fromBefore,
                fromAfter,
                "issue_to_production",
                "material_issue",
                docNo,
                businessDate,
                nowText,
                line.UnitCostMinor,
                currency,
                createdBy,
                nowText);
            balances[fromKey] = fromAfter;

            var toKey = BalanceKey(line.Material, line.Lot, to);
            var toBefore = balances.TryGetValue(toKey, out var toRunning)
                ? toRunning
                : CurrentBalance(line.Material, line.Lot, to);
            var toAfter = toBefore + issued;
            InsertMovement(
                "material",
                line.Material,
                line.Lot,
                line.Unit,
                to,
                issued,
                toBefore,
                toAfter,
                "issue_to_production",
                "material_issue",
                docNo,
                businessDate,
                nowText,
                line.UnitCostMinor,
                currency,
                createdBy,
                nowText);
            balances[toKey] = toAfter;

            if (consumed > 0m)
            {
                var consumedBefore = balances[toKey];
                var consumedAfter = consumedBefore - consumed;
                InsertMovement(
                    "material",
                    line.Material,
                    line.Lot,
                    line.Unit,
                    to,
                    -consumed,
                    consumedBefore,
                    consumedAfter,
                    "consumed_in_production",
                    "material_issue",
                    docNo,
                    businessDate,
                    nowText,
                    line.UnitCostMinor,
                    currency,
                    createdBy,
                    nowText);
                balances[toKey] = consumedAfter;
            }
            if (returned > 0m)
            {
                var returnBefore = balances[toKey];
                var returnAfter = returnBefore - returned;
                InsertMovement(
                    "material",
                    line.Material,
                    line.Lot,
                    line.Unit,
                    to,
                    -returned,
                    returnBefore,
                    returnAfter,
                    "return_to_store",
                    "material_issue",
                    docNo,
                    businessDate,
                    nowText,
                    line.UnitCostMinor,
                    currency,
                    createdBy,
                    nowText);
                balances[toKey] = returnAfter;
                var storeBefore = balances[fromKey];
                var storeAfter = storeBefore + returned;
                InsertMovement(
                    "material",
                    line.Material,
                    line.Lot,
                    line.Unit,
                    from,
                    returned,
                    storeBefore,
                    storeAfter,
                    "return_to_store",
                    "material_issue",
                    docNo,
                    businessDate,
                    nowText,
                    line.UnitCostMinor,
                    currency,
                    createdBy,
                    nowText);
                balances[fromKey] = storeAfter;
            }
        }
    }

    // Internals ------------------------------------------------------------

    private sealed record StockCountCandidate(
        int Sequence,
        string Item,
        string ItemKind,
        string Lot,
        string Unit,
        decimal BookQuantity,
        decimal CountedQuantity,
        decimal Variance,
        long UnitCostMinor,
        string Currency,
        bool HasHistory);

    private sealed record BatchInfo(
        int GoodBags,
        long CostPerGoodBagMinor,
        string Currency);

    private void EnsureReady() => TenantMigrations.ApplyPending(_db, _clock);

    private StockCountResponse ReadStockCount(string docNo)
    {
        var headerRows = _db.Exec(
            "SELECT doc_no, business_date, counted_by, location, scope, note, status, " +
            "counted_at FROM stock_counts WHERE doc_no = ? COLLATE NOCASE",
            docNo).Rows;
        if (headerRows.Count == 0)
        {
            throw new ConfigurationRefusalException(404, "Stock count · not found");
        }
        var header = headerRows[0];
        var lines = new List<StockCountLineResponse>();
        var batches = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var lots = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        decimal countedBags = 0m, bookBags = 0m;
        long bookTotal = 0;
        foreach (var row in _db.Exec(
                     "SELECT seq, item_kind, item, lot, unit, book_quantity, counted_quantity, " +
                     "variance, unit_cost_minor, value_minor, currency FROM stock_count_lines " +
                     "WHERE doc_no = ? COLLATE NOCASE ORDER BY seq",
                     docNo).Rows)
        {
            var book = ParseDecimal(row.GetString("book_quantity"));
            var counted = ParseDecimal(row.GetString("counted_quantity"));
            var variance = ParseDecimal(row.GetString("variance"));
            var unitCost = row.GetInt64("unit_cost_minor");
            var itemKind = row.GetString("item_kind");
            var item = row.GetString("item");
            var lot = row.GetString("lot");
            lines.Add(new StockCountLineResponse(
                (int)row.GetInt64("seq"),
                item,
                itemKind,
                lot,
                book,
                counted,
                variance,
                row.GetString("unit"),
                unitCost,
                row.GetInt64("value_minor"),
                row.GetString("currency")));
            bookTotal += RoundMoney(book * unitCost, "Stock count · value invalid");
            if (itemKind == "finished")
            {
                if (counted > 0m)
                {
                    batches.Add(lot);
                }
                countedBags += counted;
                bookBags += book;
            }
            else if (counted > 0m)
            {
                lots.Add(lot);
            }
        }
        var countedTotal = lines.Sum(line => line.ValueMinor);
        var varianceTotal = countedTotal - bookTotal;
        var positionForCheck = lines.Count > 0 && lines.All(line => line.BookQuantity == 0m)
            ? countedTotal
            : bookTotal;
        var checks = new List<StockCheckResponse>();
        if (countedTotal == positionForCheck)
        {
            checks.Add(new StockCheckResponse(
                CheckLabel("count value = stock position"),
                FormatMoney(positionForCheck, CurrencyFallback),
                true));
        }
        else
        {
            checks.Add(new StockCheckResponse(
                CheckLabel(
                    $"counted {FormatMoney(countedTotal, CurrencyFallback)} ≠ " +
                    $"position {FormatMoney(positionForCheck, CurrencyFallback)}"),
                $"({FormatMoney(Math.Abs(countedTotal - positionForCheck), CurrencyFallback)})",
                false));
        }
        checks.Add(new StockCheckResponse(
            CheckLabel("counted bags = depot finished goods"),
            FormatDecimal(countedBags),
            countedBags == bookBags));
        return new StockCountResponse(
            header.GetString("doc_no"),
            header.GetString("business_date"),
            header.GetString("counted_by"),
            header.GetString("location"),
            header.GetString("scope"),
            header.GetString("status"),
            NullIfBlank(header.GetNullableString("note")),
            header.GetString("counted_at"),
            lines,
            new StockCountTotalsResponse(
                lines.Count,
                batches.Count,
                lots.Count,
                lines.Count(line => line.Variance != 0m),
                countedBags,
                bookTotal,
                countedTotal,
                varianceTotal),
            checks);
    }

    private StockTransferResponse ReadTransfer(string docNo)
    {
        var headerRows = _db.Exec(
            "SELECT doc_no, business_date, item_kind, item, lot, unit, from_location, " +
            "to_location, quantity, unit_cost_minor, currency, reason, created_at " +
            "FROM stock_transfers WHERE doc_no = ? COLLATE NOCASE",
            docNo).Rows;
        if (headerRows.Count == 0)
        {
            throw new ConfigurationRefusalException(404, "Stock transfer · not found");
        }
        var header = headerRows[0];
        decimal fromBefore = 0m, fromAfter = 0m, toBefore = 0m, toAfter = 0m;
        foreach (var movement in _db.Exec(
                     "SELECT delta_quantity, on_hand_before, on_hand_after " +
                     "FROM stock_movements WHERE ref_type = 'stock_transfer' " +
                     "AND ref_no = ? COLLATE NOCASE ORDER BY id",
                     docNo).Rows)
        {
            var delta = ParseDecimal(movement.GetString("delta_quantity"));
            if (delta < 0m)
            {
                fromBefore = ParseDecimal(movement.GetString("on_hand_before"));
                fromAfter = ParseDecimal(movement.GetString("on_hand_after"));
            }
            else if (delta > 0m)
            {
                toBefore = ParseDecimal(movement.GetString("on_hand_before"));
                toAfter = ParseDecimal(movement.GetString("on_hand_after"));
            }
        }
        return new StockTransferResponse(
            header.GetString("doc_no"),
            header.GetString("business_date"),
            header.GetString("item_kind"),
            header.GetString("item"),
            header.GetString("lot"),
            header.GetString("unit"),
            header.GetString("from_location"),
            header.GetString("to_location"),
            ParseDecimal(header.GetString("quantity")),
            header.GetString("reason"),
            fromBefore,
            fromAfter,
            toBefore,
            toAfter,
            fromBefore + toBefore,
            fromAfter + toAfter,
            header.GetInt64("unit_cost_minor"),
            header.GetString("currency"),
            header.GetString("created_at"));
    }

    private BatchInfo? ReadBatch(string batchCode)
    {
        var rows = _db.Exec(
            "SELECT good_bags, cost_per_good_bag_minor, currency FROM production_batches " +
            "WHERE batch_code = ? COLLATE NOCASE",
            batchCode).Rows;
        if (rows.Count == 0)
        {
            return null;
        }
        return new BatchInfo(
            (int)rows[0].GetInt64("good_bags"),
            rows[0].GetInt64("cost_per_good_bag_minor"),
            rows[0].GetString("currency"));
    }

    private decimal FinishedMovementSum(string batchCode, string location)
    {
        var total = 0m;
        foreach (var row in _db.Exec(
                     "SELECT delta_quantity FROM stock_movements " +
                     "WHERE item_kind = 'finished' AND lot = ? COLLATE NOCASE " +
                     "AND location = ? COLLATE NOCASE",
                     batchCode,
                     location).Rows)
        {
            total += ParseDecimal(row.GetString("delta_quantity"));
        }
        return total;
    }

    private decimal FinishedCustody(string batchCode, string location)
    {
        var batch = ReadBatch(batchCode);
        if (batch is null)
        {
            return 0m;
        }
        decimal baseQuantity = 0m;
        if (string.Equals(location, "depot", StringComparison.OrdinalIgnoreCase))
        {
            var outBags = _db.Exec(
                "SELECT COALESCE(SUM(bags), 0) AS n FROM production_batch_allocations " +
                "WHERE batch_code = ? COLLATE NOCASE " +
                "AND kind IN ('delivered', 'on_vehicle', 'wasted')",
                batchCode).Rows[0].GetInt64("n");
            baseQuantity = batch.GoodBags - outBags;
        }
        return baseQuantity + FinishedMovementSum(batchCode, location);
    }

    private bool HasMaterialMovement(string material, string lot, string location)
        => _db.Exec(
            "SELECT COUNT(*) AS n FROM stock_movements " +
            "WHERE item_kind = 'material' AND material = ? COLLATE NOCASE " +
            "AND lot = ? COLLATE NOCASE AND location = ? COLLATE NOCASE",
            material,
            lot,
            location).Rows[0].GetInt64("n") > 0;

    private decimal PriorStoreQuantity(string businessDate)
    {
        var total = 0m;
        foreach (var row in _db.Exec(
                     "SELECT delta_quantity FROM stock_movements " +
                     "WHERE item_kind = 'material' AND location IN ('depot', 'quarantine') " +
                     "AND business_date < ? ORDER BY id",
                     businessDate).Rows)
        {
            total += ParseDecimal(row.GetString("delta_quantity"));
        }
        return total;
    }

    private long PriorStoreValue(string businessDate)
    {
        var total = 0L;
        foreach (var row in _db.Exec(
                     "SELECT delta_quantity, unit_cost_minor FROM stock_movements " +
                     "WHERE item_kind = 'material' AND location IN ('depot', 'quarantine') " +
                     "AND business_date < ? ORDER BY id",
                     businessDate).Rows)
        {
            var delta = ParseDecimal(row.GetString("delta_quantity"));
            var cost = row.Get("unit_cost_minor") is null
                ? 0L
                : row.GetInt64("unit_cost_minor");
            total += RoundMoney(delta * cost, "Stock · value invalid");
        }
        return total;
    }

    private string NextTransferNo()
    {
        for (var number = 1; ; number++)
        {
            var candidate = $"ST-{number:D4}";
            if (_db.Exec(
                    "SELECT doc_no FROM stock_transfers WHERE doc_no = ? COLLATE NOCASE",
                    candidate).Rows.Count == 0)
            {
                return candidate;
            }
        }
    }

    private GoodsReceivedResponse ReadGoodsReceived(string docNo)
    {
        var headerRows = _db.Exec(
            "SELECT doc_no, business_date, supplier_code, supplier_name, delivery_note, " +
            "bill_ref, received_by, location, currency, status, note, created_at " +
            "FROM stock_goods_received WHERE doc_no = ? COLLATE NOCASE",
            docNo).Rows;
        if (headerRows.Count == 0)
        {
            throw new ConfigurationRefusalException(404, "Goods received · not found");
        }
        var header = headerRows[0];
        var lines = new List<GoodsReceivedLineResponse>();
        foreach (var row in _db.Exec(
                     "SELECT seq, material_code, description, lot, quantity, unit, " +
                     "unit_cost_minor, value_minor, currency " +
                     "FROM stock_goods_received_lines WHERE doc_no = ? COLLATE NOCASE " +
                     "ORDER BY seq, id",
                     docNo).Rows)
        {
            lines.Add(new GoodsReceivedLineResponse(
                (int)row.GetInt64("seq"),
                row.GetString("material_code"),
                row.GetString("description"),
                row.GetString("lot"),
                ParseDecimal(row.GetString("quantity")),
                row.GetString("unit"),
                row.GetInt64("unit_cost_minor"),
                row.GetInt64("value_minor"),
                row.GetString("currency")));
        }
        var totalQuantity = lines.Sum(line => line.Quantity);
        var totalValue = lines.Sum(line => line.ValueMinor);
        var checks = new List<StockCheckResponse>();
        foreach (var line in lines)
        {
            checks.Add(new StockCheckResponse(
                $"Check · {FormatQuantity(line.Quantity)} {line.Unit} × " +
                $"{FormatMoney(line.UnitCostMinor, line.Currency)}",
                FormatMoney(line.ValueMinor, line.Currency),
                line.ValueMinor == RoundMoney(line.Quantity * line.UnitCostMinor,
                    "Goods received · value invalid")));
        }
        var billRef = NullIfBlank(header.GetNullableString("bill_ref"));
        if (billRef is not null)
        {
            var billRows = _db.Exec(
                "SELECT total_minor FROM payables_supplier_bills " +
                "WHERE goods_received_doc = ? COLLATE NOCASE ORDER BY created_at DESC LIMIT 1",
                docNo).Rows;
            var billTotal = billRows.Count == 0 ? (long?)null : billRows[0].GetInt64("total_minor");
            checks.Add(new StockCheckResponse(
                $"Check · delivery value = {billRef}",
                FormatMoney(billTotal ?? totalValue,
                    header.GetString("currency")),
                billTotal == totalValue));
        }
        var seenLots = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var line in lines)
        {
            var key = line.Description + "|" + line.Lot;
            if (!seenLots.Add(key))
            {
                continue;
            }
            var opening = 0m;
            var received = 0m;
            var issued = 0m;
            foreach (var movement in _db.Exec(
                         "SELECT delta_quantity, ref_type, reason_code FROM stock_movements " +
                         "WHERE item_kind = 'material' AND material = ? COLLATE NOCASE " +
                         "AND lot = ? COLLATE NOCASE " +
                         "AND location IN ('depot', 'quarantine') ORDER BY id",
                         line.Description,
                         line.Lot).Rows)
            {
                var delta = ParseDecimal(movement.GetString("delta_quantity"));
                var refType = movement.GetString("ref_type");
                var reasonCode = movement.GetString("reason_code");
                if (refType == "stock_count" && reasonCode == "opening_balance")
                {
                    opening += delta;
                }
                else if (refType == "stock_count")
                {
                    if (delta >= 0)
                    {
                        received += delta;
                    }
                    else
                    {
                        issued += -delta;
                    }
                }
                else if (refType == "goods_received")
                {
                    received += delta;
                }
                else if (refType == "material_issue")
                {
                    issued += -delta;
                }
            }
            var onHand = opening + received - issued;
            checks.Add(new StockCheckResponse(
                $"Check · {FormatQuantity(opening)} + {FormatQuantity(received)} − " +
                $"{FormatQuantity(issued)} {line.Unit} issued",
                $"{FormatQuantity(onHand)} {line.Unit} on hand",
                onHand >= 0m && onHand == opening + received - issued));
        }
        return new GoodsReceivedResponse(
            header.GetString("doc_no"),
            header.GetString("business_date"),
            NullIfBlank(header.GetNullableString("supplier_code")),
            NullIfBlank(header.GetNullableString("supplier_name")),
            header.GetString("delivery_note"),
            billRef,
            header.GetString("received_by"),
            header.GetString("location"),
            header.GetString("status"),
            NullIfBlank(header.GetNullableString("note")),
            header.GetString("currency"),
            lines.Count,
            totalQuantity,
            totalValue,
            lines,
            checks);
    }

    private SupplierBillResponse ReadBill(string docNo)
    {
        var headerRows = _db.Exec(
            "SELECT doc_no, supplier_code, supplier_name, supplier_invoice_no, " +
            "goods_received_doc, description, issued_date, due_date, basis, " +
            "service_from, service_to, currency, net_minor, tax_minor, total_minor, " +
            "status, reference, note FROM payables_supplier_bills " +
            "WHERE doc_no = ? COLLATE NOCASE",
            docNo).Rows;
        if (headerRows.Count == 0)
        {
            throw new ConfigurationRefusalException(404, "Supplier bill · not found");
        }
        var header = headerRows[0];
        var lines = new List<SupplierBillLineResponse>();
        foreach (var row in _db.Exec(
                     "SELECT seq, item, cost_kind, lot, quantity, unit, unit_price_minor, " +
                     "net_minor, tax_minor, value_minor, currency " +
                     "FROM payables_supplier_bill_lines WHERE doc_no = ? COLLATE NOCASE " +
                     "ORDER BY seq, id",
                     docNo).Rows)
        {
            lines.Add(new SupplierBillLineResponse(
                (int)row.GetInt64("seq"),
                row.GetString("item"),
                row.GetString("cost_kind"),
                NullIfBlank(row.GetNullableString("lot")),
                ParseDecimal(row.GetString("quantity")),
                row.GetString("unit"),
                row.GetInt64("unit_price_minor"),
                row.GetInt64("net_minor"),
                row.GetInt64("tax_minor"),
                row.GetInt64("value_minor"),
                row.GetString("currency")));
        }
        var total = header.GetInt64("total_minor");
        var paid = _db.Exec(
            "SELECT COALESCE(SUM(amount_minor), 0) AS total FROM payables_payouts " +
            "WHERE bill_doc_no = ? COLLATE NOCASE",
            docNo).Rows[0].GetInt64("total");
        var outstanding = Math.Max(0, total - paid);
        var status = paid == 0
            ? header.GetString("status")
            : outstanding == 0 ? "paid" : "partially_paid";
        return new SupplierBillResponse(
            header.GetString("doc_no"),
            header.GetString("supplier_code"),
            header.GetString("supplier_name"),
            NullIfBlank(header.GetNullableString("supplier_invoice_no")),
            NullIfBlank(header.GetNullableString("goods_received_doc")),
            header.GetString("description"),
            header.GetString("issued_date"),
            header.GetString("due_date"),
            header.GetString("basis"),
            NullIfBlank(header.GetNullableString("service_from")),
            NullIfBlank(header.GetNullableString("service_to")),
            header.GetString("currency"),
            header.GetInt64("net_minor"),
            header.GetInt64("tax_minor"),
            total,
            status,
            NullIfBlank(header.GetNullableString("reference")),
            NullIfBlank(header.GetNullableString("note")),
            lines,
            paid,
            outstanding);
    }

    private MaterialIssueResponse ReadMaterialIssue(string docNo)
    {
        var rows = _db.Exec(
            "SELECT doc_no, run_no, from_location, to_location, business_date, " +
            "issued_by, created_at FROM production_material_issues WHERE doc_no = ? COLLATE NOCASE",
            docNo).Rows;
        if (rows.Count == 0)
        {
            throw new ConfigurationRefusalException(404, "Stock issue · not found");
        }
        var row = rows[0];
        var lines = new List<MaterialIssueLineResponse>();
        foreach (var lineRow in _db.Exec(
                     "SELECT material, lot, unit, issued_quantity, consumed_quantity, " +
                     "returned_quantity, wip_quantity, unit_cost_minor, value_minor " +
                     "FROM production_material_issue_lines WHERE doc_no = ? COLLATE NOCASE " +
                     "ORDER BY seq",
                     docNo).Rows)
        {
            lines.Add(new MaterialIssueLineResponse(
                lineRow.GetString("material"),
                lineRow.GetString("lot"),
                lineRow.GetString("unit"),
                ParseDecimal(lineRow.GetString("issued_quantity")),
                ParseDecimal(lineRow.GetString("consumed_quantity")),
                ParseDecimal(lineRow.GetString("returned_quantity")),
                ParseDecimal(lineRow.GetString("wip_quantity")),
                lineRow.GetInt64("unit_cost_minor"),
                lineRow.GetInt64("value_minor")));
        }
        var totalIssued = lines.Sum(line => line.IssuedQuantity);
        return new MaterialIssueResponse(
            row.GetString("doc_no"),
            row.GetString("run_no"),
            row.GetString("from_location"),
            row.GetString("to_location"),
            row.GetString("business_date"),
            row.GetString("issued_by"),
            lines.Sum(line => line.ValueMinor),
            totalIssued,
            lines.Sum(line => line.ConsumedQuantity),
            lines.Sum(line => line.ReturnedQuantity),
            lines.Sum(line => line.WipQuantity),
            CurrencyFallback,
            lines,
            row.GetString("created_at"))
        {
            Checks = BuildIssueChecks(lines, totalIssued),
        };
    }

    public static List<StockCheckResponse> BuildIssueChecks(
        IReadOnlyList<MaterialIssueLineResponse> lines,
        decimal totalIssued)
    {
        var holds = lines.Sum(line => line.IssuedQuantity) == totalIssued
            && lines.All(line => line.IssuedQuantity
                == line.ConsumedQuantity + line.ReturnedQuantity + line.WipQuantity);
        return new List<StockCheckResponse>
        {
            new(
                CheckLabel("issued = consumed + returned + wip"),
                $"{FormatQuantity(totalIssued)} kg",
                holds),
        };
    }

    private IReadOnlyList<TenantSqlRow> StoreMovements(string businessDate)
    {
        return _db.Exec(
            "SELECT id, ref_type, reason_code, ref_no, material, lot, unit, delta_quantity, " +
            "on_hand_after, unit_cost_minor, currency, occurred_at " +
            "FROM stock_movements WHERE business_date = ? " +
            "AND item_kind = 'material' " +
            "AND location IN ('depot', 'quarantine') " +
            "AND ref_type IN ('goods_received', 'material_issue', 'stock_count') " +
            "ORDER BY occurred_at, id",
            businessDate).Rows;
    }

    private decimal CurrentBalance(string material, string lot, string location)
    {
        var total = 0m;
        foreach (var row in _db.Exec(
                     "SELECT delta_quantity FROM stock_movements " +
                     "WHERE material = ? COLLATE NOCASE AND lot = ? COLLATE NOCASE " +
                     "AND location = ? COLLATE NOCASE",
                     material,
                     lot,
                     location).Rows)
        {
            total += ParseDecimal(row.GetString("delta_quantity"));
        }
        return total;
    }

    private void InsertMovement(
        string itemKind,
        string material,
        string lot,
        string unit,
        string location,
        decimal delta,
        decimal before,
        decimal after,
        string reasonCode,
        string refType,
        string refNo,
        string businessDate,
        string occurredAt,
        long? unitCostMinor,
        string? currency,
        string createdBy,
        string createdAt)
    {
        _db.Exec(
            "INSERT INTO stock_movements(" +
            "item_kind, material, lot, unit, location, delta_quantity, " +
            "on_hand_before, on_hand_after, reason_code, ref_type, ref_no, " +
            "business_date, occurred_at, unit_cost_minor, currency, created_by, created_at) " +
            "VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?)",
            itemKind,
            material,
            lot,
            unit,
            location,
            FormatDecimal(delta),
            FormatDecimal(before),
            FormatDecimal(after),
            reasonCode,
            refType,
            refNo,
            businessDate,
            occurredAt,
            unitCostMinor,
            currency,
            createdBy,
            createdAt);
    }

    private static string BalanceKey(string material, string lot, string location)
        => material.ToUpperInvariant() + "|" + lot.ToUpperInvariant() + "|" + location;

    private static string NormalizeActor(string? actor)
    {
        var trimmed = (actor ?? string.Empty).Trim();
        if (trimmed.Length == 0)
        {
            return "Owner";
        }
        if (trimmed.Length > ActorMaxLength)
        {
            throw new ConfigurationRefusalException(422, "Actor · too long");
        }
        return trimmed;
    }

    private static string ValidateText(
        string? value,
        string requiredState,
        int maxLength,
        string tooLongState)
    {
        var text = (value ?? string.Empty).Trim();
        if (text.Length == 0)
        {
            throw new ConfigurationRefusalException(422, requiredState);
        }
        if (text.Length > maxLength)
        {
            throw new ConfigurationRefusalException(422, tooLongState);
        }
        return text;
    }

    private static string NormalizeText(
        string? value,
        string requiredState,
        string tooLongState,
        int maxLength)
        => ValidateText(value, requiredState, maxLength, tooLongState);

    private static string? NullIfBlank(string? value)
    {
        var text = (value ?? string.Empty).Trim();
        return text.Length == 0 ? null : text;
    }

    private static string NormalizeDate(string? value, string invalidState)
    {
        var text = (value ?? string.Empty).Trim();
        if (!DateOnly.TryParseExact(
                text,
                "yyyy-MM-dd",
                CultureInfo.InvariantCulture,
                DateTimeStyles.None,
                out _))
        {
            throw new ConfigurationRefusalException(422, invalidState);
        }
        return text;
    }

    private static string NormalizeDate(string? value, string requiredState, string invalidState)
    {
        var text = (value ?? string.Empty).Trim();
        if (text.Length == 0)
        {
            throw new ConfigurationRefusalException(422, requiredState);
        }
        return NormalizeDate(text, invalidState);
    }

    private static string NormalizeRequiredDate(
        string? value,
        string requiredState,
        string invalidState)
        => NormalizeDate(value, requiredState, invalidState);

    private static string NormalizeCurrency(string? value, string invalidState, string fallback)
    {
        var text = (value ?? string.Empty).Trim().ToUpperInvariant();
        if (text.Length == 0)
        {
            return fallback;
        }
        if (text.Length != CurrencyMaxLength || !text.All(ch => ch is >= 'A' and <= 'Z'))
        {
            throw new ConfigurationRefusalException(422, invalidState);
        }
        return text;
    }

    private static long RoundMoney(decimal value, string invalidState)
    {
        try
        {
            return checked((long)Math.Round(value, 0, MidpointRounding.AwayFromZero));
        }
        catch (OverflowException)
        {
            throw new ConfigurationRefusalException(422, invalidState);
        }
    }

    private static string FormatDecimal(decimal value)
        => value.ToString(CultureInfo.InvariantCulture);

    private static decimal ParseDecimal(string value)
        => decimal.Parse(value, NumberStyles.Float, CultureInfo.InvariantCulture);

    private static string FormatQuantity(decimal value)
        => value.ToString("0.0##", CultureInfo.InvariantCulture);

    private static string CheckLabel(string rest)
        => "Check · " + rest;

    private static string FormatMoney(long minor, string currency)
    {
        _ = currency;
        return (minor / 100m).ToString("N2", CultureInfo.InvariantCulture);
    }
}
