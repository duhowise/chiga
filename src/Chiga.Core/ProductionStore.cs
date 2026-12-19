using System.Globalization;

namespace Chiga.Core;

/// <summary>
/// The film norm a run is measured against: grams per bag produced and the
/// tolerance either side. Both figures are shop settings, so a run never reads a
/// compiled norm.
/// </summary>
public sealed record FilmNorm(decimal GramsPerBag, decimal TolerancePercent)
{
    public decimal? DeviationPercent(decimal? gramsPerBag)
        => gramsPerBag is null || GramsPerBag == 0m
            ? null
            : (gramsPerBag.Value - GramsPerBag) * 100m / GramsPerBag;

    public bool IsFlagged(decimal? gramsPerBag)
        => DeviationPercent(gramsPerBag) is { } deviation
            && Math.Abs(deviation) > TolerancePercent;
}

/// <summary>
/// Production runs and the material issued to them. A run yields a batch and
/// has one good-bag denominator; cost per good bag is derived on read from the
/// run's issue values and its good bags, never stored. Runs move only forward
/// along planned → treated → filled → sealed → packed → QA hold, and every move
/// appends a transition row.
/// </summary>
public sealed class ProductionStore
{
    public const int RunNoMaxLength = 32;
    public const int BatchMaxLength = 32;
    public const int MachineMaxLength = 64;
    public const int ShiftMaxLength = 32;
    public const int OperatorMaxLength = 160;
    public const int WaterSourceMaxLength = 64;
    public const int DocNoMaxLength = 32;
    public const int MaterialMaxLength = 64;
    public const int LotMaxLength = 64;
    public const int UnitMaxLength = 32;
    public const int IssuedByMaxLength = 160;
    public const string FilmGramsPerBagKey = "production.film.grams_per_bag";
    public const string FilmTolerancePercentKey = "production.film.tolerance.percent";
    public const string CurrencyFallback = "GHS";
    public const int RejectLabelMaxLength = 200;
    public const int RejectNoteMaxLength = 200;
    public const int SampleRefMaxLength = 64;
    public const int QcSpecCodeMaxLength = 32;
    public const int QaNoteMaxLength = 500;
    public const int QaActorMaxLength = 256;
    public const int QaReasonMaxLength = 32;

    public static readonly IReadOnlyList<string> Stages = new[]
    {
        "planned",
        "treated",
        "filled",
        "sealed",
        "packed",
        "qa_hold",
    };

    public static readonly IReadOnlyList<string> QaStatuses = new[]
    {
        "released",
        "held",
        "rejected",
    };

    public static readonly IReadOnlyList<string> StockedKinds = new[]
    {
        "film",
        "salt",
        "chlorine",
        "cartridge",
    };

    public static readonly IReadOnlyList<string> RateCardKinds = new[]
    {
        "electricity",
        "diesel",
        "labour",
        "raw_water",
        "transport",
        "spares",
    };

    public static readonly IReadOnlyList<string> AllocationKinds = new[]
    {
        "periodic_fee",
        "other",
    };

    public static readonly IReadOnlyList<string> CostKinds = new[]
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

    public static readonly IReadOnlyList<string> RejectReasonCodes = new[]
    {
        "seal_leak",
        "underfill",
        "puncture",
        "other",
    };

    public static readonly IReadOnlyList<string> QaReasonCodes = new[]
    {
        "seal_leak",
        "underfill",
        "turbidity",
        "coliform",
        "weight",
    };

    private static readonly IReadOnlyDictionary<string, string> CostKindLabels =
        new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["film"] = "Film",
            ["salt"] = "Salt",
            ["chlorine"] = "Chlorine",
            ["cartridge"] = "Cartridge",
            ["electricity"] = "Electricity",
            ["diesel"] = "Generator diesel",
            ["labour"] = "Labour",
            ["raw_water"] = "Borehole pumping",
            ["transport"] = "Transport",
            ["spares"] = "Spares",
            ["periodic_fee"] = "Periodic fees",
            ["other"] = "Other",
        };

    private static readonly IReadOnlyDictionary<string, string> DefaultRejectLabels =
        new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["seal_leak"] = "Seal leak",
            ["underfill"] = "Underfill",
            ["puncture"] = "Puncture",
            ["other"] = "Other",
        };

    private static readonly IReadOnlyDictionary<string, string> DefaultQaReasonLabels =
        new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["seal_leak"] = "Seal leak",
            ["underfill"] = "Underfill",
            ["turbidity"] = "Turbidity",
            ["coliform"] = "Coliform",
            ["weight"] = "Weight below spec",
        };

    private static readonly IReadOnlyDictionary<string, string> PreviousStage =
        new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["treated"] = "planned",
            ["filled"] = "treated",
            ["sealed"] = "filled",
            ["packed"] = "sealed",
            ["qa_hold"] = "packed",
        };

    private readonly ITenantSqlDatabase _db;
    private readonly Func<DateTimeOffset> _clock;
    private readonly SettingsStore _settings;
    private readonly RateCardStore _rateCards;
    private readonly QcSpecStore _qcSpecs;
    private readonly BatchStore _batches;
    private readonly StockStore _stock;

    public ProductionStore(ITenantSqlDatabase db, Func<DateTimeOffset>? clock = null)
    {
        _db = db ?? throw new ArgumentNullException(nameof(db));
        _clock = clock ?? (() => DateTimeOffset.UtcNow);
        _settings = new SettingsStore(_db, _clock);
        _rateCards = new RateCardStore(_db, _clock);
        _qcSpecs = new QcSpecStore(_db, _clock);
        _batches = new BatchStore(_db, _clock);
        _stock = new StockStore(_db, _clock);
    }

    public FilmNormResponse? GetFilmNorm(string? asOf = null)
    {
        EnsureReady();
        var date = string.IsNullOrWhiteSpace(asOf)
            ? Today()
            : NormalizeDate(asOf, "Run · date invalid");
        var norm = ReadFilmNorm(date);
        return norm is null
            ? null
            : new FilmNormResponse(norm.GramsPerBag, norm.TolerancePercent);
    }

    public ProductionRunListResponse ListRuns(string? businessDate = null, string? status = null)
    {
        EnsureReady();
        string? date = null;
        if (!string.IsNullOrWhiteSpace(businessDate))
        {
            date = NormalizeDate(businessDate, "Run · date invalid");
        }
        string? stage = null;
        if (!string.IsNullOrWhiteSpace(status))
        {
            stage = NormalizeStatusFilter(status);
        }

        var sql = "SELECT run_no, batch_code, business_date, machine, shift, operator_name, " +
                  "product_sku, product_name, shelf_life_days, expiry_date, water_source, " +
                  "water_drawn_litres, bags_produced, bags_rejected, status, submitted_at, " +
                  "created_by, created_at FROM production_runs";
        var clauses = new List<string>();
        var args = new List<object?>();
        if (date is not null)
        {
            clauses.Add("business_date = ?");
            args.Add(date);
        }
        if (stage is not null)
        {
            clauses.Add("status = ?");
            args.Add(stage);
        }
        if (clauses.Count > 0)
        {
            sql += " WHERE " + string.Join(" AND ", clauses);
        }
        sql += " ORDER BY business_date, run_no";

        var items = new List<ProductionRunResponse>();
        foreach (var row in _db.Exec(sql, args.ToArray()).Rows)
        {
            items.Add(ReadRun(row));
        }
        return new ProductionRunListResponse(
            items,
            items.Count,
            items.Sum(item => item.BagsProduced),
            items.Sum(item => item.BagsRejected),
            items.Sum(item => item.GoodBags),
            items.Sum(item => item.TotalCostMinor));
    }

    public ProductionRunResponse? GetRun(string? runNo)
    {
        EnsureReady();
        var normalized = (runNo ?? string.Empty).Trim();
        if (normalized.Length == 0)
        {
            return null;
        }
        var rows = _db.Exec(
            "SELECT run_no, batch_code, business_date, machine, shift, operator_name, " +
            "product_sku, product_name, shelf_life_days, expiry_date, water_source, " +
            "water_drawn_litres, bags_produced, bags_rejected, status, submitted_at, " +
            "created_by, created_at FROM production_runs WHERE run_no = ? COLLATE NOCASE",
            normalized).Rows;
        return rows.Count == 0 ? null : ReadRun(rows[0]);
    }

    public ProductionRunResponse CreateRun(ProductionRunCreateRequest? request, string? actor)
    {
        EnsureReady();
        if (request is null)
        {
            throw new ConfigurationRefusalException(400, "Run · unreadable");
        }

        var runNo = ValidateText(request.RunNo, "Run · run number required", RunNoMaxLength,
            "Run · run number too long");
        var batchCode = ValidateText(request.BatchCode, "Run · batch required", BatchMaxLength,
            "Run · batch too long");
        if (RunNoExists(runNo))
        {
            throw new ConfigurationRefusalException(409, "Run · run number exists");
        }
        if (BatchExists(batchCode))
        {
            throw new ConfigurationRefusalException(409, "Run · batch exists");
        }

        var businessDate = NormalizeDate(request.BusinessDate, "Run · date required",
            "Run · date invalid");
        OpeningBalanceStore.EnsurePostingOpen(_db, businessDate);
        var machine = ValidateText(request.Machine, "Run · machine required", MachineMaxLength,
            "Run · machine too long");
        var shift = ValidateText(request.Shift, "Run · shift required", ShiftMaxLength,
            "Run · shift too long");
        var operatorName = ValidateText(request.Operator, "Run · operator required",
            OperatorMaxLength, "Run · operator too long");
        var productSku = ValidateText(request.ProductSku, "Run · product required",
            MachineMaxLength, "Run · product too long");
        var productRows = _db.Exec(
            "SELECT name, shelf_life_days FROM configuration_products WHERE sku = ? COLLATE NOCASE",
            productSku).Rows;
        if (productRows.Count == 0)
        {
            throw new ConfigurationRefusalException(404, "Run · product not found");
        }
        var productName = productRows[0].GetString("name");
        var shelfLifeDays = (int)productRows[0].GetInt64("shelf_life_days");
        if (shelfLifeDays <= 0)
        {
            throw new ConfigurationRefusalException(422, "Run · shelf life invalid");
        }

        var waterSource = ValidateText(request.WaterSource, "Run · water source required",
            WaterSourceMaxLength, "Run · water source too long");
        var waterDrawn = request.WaterDrawnLitres;
        if (waterDrawn is not null && waterDrawn <= 0)
        {
            throw new ConfigurationRefusalException(422, "Run · water drawn invalid");
        }

        if (request.BagsProduced is null)
        {
            throw new ConfigurationRefusalException(422, "Run · produced required");
        }
        if (request.BagsProduced < 0)
        {
            throw new ConfigurationRefusalException(422, "Run · produced invalid");
        }
        var produced = request.BagsProduced.Value;
        var rejected = request.BagsRejected ?? 0;
        if (rejected < 0)
        {
            throw new ConfigurationRefusalException(422, "Run · rejected invalid");
        }
        if (rejected > produced)
        {
            throw new ConfigurationRefusalException(422, "Run · rejected exceeds produced");
        }
        var validatedRejects = ValidateRunRejects(request.Rejects, rejected);

        var expiryDate = DateOnly.ParseExact(
                businessDate,
                "yyyy-MM-dd",
                CultureInfo.InvariantCulture)
            .AddDays(shelfLifeDays)
            .ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        var createdBy = string.IsNullOrWhiteSpace(actor) ? "Owner" : actor.Trim();
        var now = Now();

        _db.Exec(
            "INSERT INTO production_runs(" +
            "run_no, batch_code, business_date, machine, shift, operator_name, " +
            "product_sku, product_name, shelf_life_days, expiry_date, water_source, " +
            "water_drawn_litres, bags_produced, bags_rejected, status, submitted_at, " +
            "created_by, created_at) VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, NULL, ?, ?)",
            runNo,
            batchCode,
            businessDate,
            machine,
            shift,
            operatorName,
            productSku,
            productName,
            shelfLifeDays,
            expiryDate,
            waterSource,
            waterDrawn is null ? null : FormatDecimal(waterDrawn.Value),
            produced,
            rejected,
            "planned",
            createdBy,
            now);
        InsertTransition(runNo, null, "planned", createdBy, now);
        foreach (var reject in validatedRejects)
        {
            _db.Exec(
                "INSERT INTO production_run_rejects(" +
                "run_no, seq, code, label, bags, note, created_by, created_at) " +
                "VALUES (?, ?, ?, ?, ?, ?, ?, ?)",
                runNo,
                reject.Sequence,
                reject.Code,
                reject.Label,
                reject.Bags,
                reject.Note,
                createdBy,
                now);
        }
        return GetRun(runNo)!;
    }

    public MaterialIssueResponse RecordMaterialIssue(
        string? runNo,
        MaterialIssueCreateRequest? request,
        string? actor)
    {
        EnsureReady();
        if (request is null)
        {
            throw new ConfigurationRefusalException(400, "Material issue · unreadable");
        }

        var run = FindRunRow(runNo)
            ?? throw new ConfigurationRefusalException(404, "Run · not found");
        var canonicalRunNo = run.GetString("run_no");
        if (IsProductionLocked(run.GetString("status")))
        {
            throw new ConfigurationRefusalException(422, "Run · submitted");
        }

        var docNo = ValidateText(request.DocNo, "Material issue · document required",
            DocNoMaxLength, "Material issue · document too long");
        if (DocNoExists(docNo))
        {
            throw new ConfigurationRefusalException(409, "Material issue · document exists");
        }
        var fromLocation = ValidateText(request.FromLocation, "Material issue · from required",
            MachineMaxLength, "Material issue · from too long");
        var toLocation = ValidateText(request.ToLocation, "Material issue · to required",
            MachineMaxLength, "Material issue · to too long");
        if (string.Equals(fromLocation, toLocation, StringComparison.OrdinalIgnoreCase))
        {
            throw new ConfigurationRefusalException(422, "Material issue · locations invalid");
        }
        var businessDate = NormalizeDate(request.BusinessDate, "Material issue · date required",
            "Material issue · date invalid");
        OpeningBalanceStore.EnsurePostingOpen(_db, businessDate);
        var issuedBy = string.IsNullOrWhiteSpace(request.IssuedBy)
            ? (string.IsNullOrWhiteSpace(actor) ? "Owner" : actor.Trim())
            : request.IssuedBy.Trim();
        if (issuedBy.Length > IssuedByMaxLength)
        {
            throw new ConfigurationRefusalException(422, "Material issue · issued by too long");
        }

        if (request.Lines is null || request.Lines.Count == 0)
        {
            throw new ConfigurationRefusalException(422, "Material issue · lines required");
        }
        var lines = new List<MaterialIssueLineResponse>(request.Lines.Count);
        var lotRequests = new Dictionary<string, decimal>(StringComparer.OrdinalIgnoreCase);
        for (var index = 0; index < request.Lines.Count; index++)
        {
            var line = request.Lines[index];
            if (line is null)
            {
                throw new ConfigurationRefusalException(422, "Material issue · line required");
            }
            var material = ValidateText(line.Material, "Material issue · material required",
                MaterialMaxLength, "Material issue · material too long");
            var lot = ValidateText(line.Lot, "Material issue · lot required",
                LotMaxLength, "Material issue · lot too long");
            var unit = ValidateText(line.Unit, "Material issue · unit required",
                UnitMaxLength, "Material issue · unit too long");
            var issued = line.IssuedQuantity ?? 0m;
            var consumed = line.ConsumedQuantity ?? 0m;
            var returned = line.ReturnedQuantity ?? 0m;
            if (issued <= 0)
            {
                throw new ConfigurationRefusalException(422, "Material issue · issued invalid");
            }
            if (consumed < 0 || returned < 0)
            {
                throw new ConfigurationRefusalException(422, "Material issue · quantity invalid");
            }
            if (consumed + returned > issued)
            {
                throw new ConfigurationRefusalException(422, "Material issue · issue identity invalid");
            }
            if (line.UnitCostMinor is null)
            {
                throw new ConfigurationRefusalException(422, "Material issue · unit cost required");
            }
            if (line.UnitCostMinor < 0)
            {
                throw new ConfigurationRefusalException(422, "Material issue · unit cost invalid");
            }
            var unitCost = line.UnitCostMinor.Value;
            var lotCost = _stock.FindLotCost(material, lot);
            if (lotCost is not null)
            {
                var available = _stock.StoreQuantity(material, lot, fromLocation) ?? 0m;
                var lotKey = material.ToUpperInvariant() + "|" + lot.ToUpperInvariant();
                var requested = lotRequests.TryGetValue(lotKey, out var already)
                    ? already
                    : 0m;
                if (available - requested < issued)
                {
                    throw new ConfigurationRefusalException(422, "Material issue · insufficient stock");
                }
                lotRequests[lotKey] = requested + issued;
                unitCost = lotCost.UnitCostMinor;
            }
            var wip = issued - consumed - returned;
            long value;
            try
            {
                value = checked((long)Math.Round(
                    consumed * unitCost,
                    0,
                    MidpointRounding.AwayFromZero));
            }
            catch (OverflowException)
            {
                throw new ConfigurationRefusalException(422, "Material issue · value invalid");
            }
            lines.Add(new MaterialIssueLineResponse(
                material,
                lot,
                unit,
                issued,
                consumed,
                returned,
                wip,
                unitCost,
                value));
        }

        var createdBy = string.IsNullOrWhiteSpace(actor) ? "Owner" : actor.Trim();
        var now = Now();
        _db.Exec(
            "INSERT INTO production_material_issues(" +
            "doc_no, run_no, from_location, to_location, business_date, issued_by, " +
            "created_by, created_at) VALUES (?, ?, ?, ?, ?, ?, ?, ?)",
            docNo,
            canonicalRunNo,
            fromLocation,
            toLocation,
            businessDate,
            issuedBy,
            createdBy,
            now);
        for (var index = 0; index < lines.Count; index++)
        {
            var line = lines[index];
            _db.Exec(
                "INSERT INTO production_material_issue_lines(" +
                "doc_no, seq, material, lot, unit, issued_quantity, consumed_quantity, " +
                "returned_quantity, wip_quantity, unit_cost_minor, value_minor) " +
                "VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?)",
                docNo,
                index + 1,
                line.Material,
                line.Lot,
                line.Unit,
                FormatDecimal(line.IssuedQuantity),
                FormatDecimal(line.ConsumedQuantity),
                FormatDecimal(line.ReturnedQuantity),
                FormatDecimal(line.WipQuantity),
                line.UnitCostMinor,
                line.ValueMinor);
        }
        _stock.PostMaterialIssueMovements(
            docNo,
            canonicalRunNo,
            businessDate,
            fromLocation,
            toLocation,
            lines,
            createdBy,
            now,
            GetCurrency());
        return ReadIssue(docNo)!;
    }

    public ProductionRunResponse AdvanceRun(string? runNo, string? target, string? actor)
    {
        EnsureReady();
        var run = FindRunRow(runNo)
            ?? throw new ConfigurationRefusalException(404, "Run · not found");
        var canonicalRunNo = run.GetString("run_no");
        var current = run.GetString("status");
        var targetStage = NormalizeStage(target);
        if (!PreviousStage.TryGetValue(targetStage, out var expected)
            || !string.Equals(current, expected, StringComparison.Ordinal))
        {
            throw new ConfigurationRefusalException(422, "Run · stage transition invalid");
        }

        var movedBy = string.IsNullOrWhiteSpace(actor) ? "Owner" : actor.Trim();
        var now = Now();
        if (string.Equals(targetStage, "qa_hold", StringComparison.Ordinal))
        {
            _db.Exec(
                "UPDATE production_runs SET status = ?, submitted_at = ? " +
                "WHERE run_no = ? COLLATE NOCASE",
                targetStage,
                now,
                canonicalRunNo);
        }
        else
        {
            _db.Exec(
                "UPDATE production_runs SET status = ? WHERE run_no = ? COLLATE NOCASE",
                targetStage,
                canonicalRunNo);
        }
        InsertTransition(canonicalRunNo, current, targetStage, movedBy, now);
        return GetRun(canonicalRunNo)!;
    }

    public RejectReasonListResponse ListRejectReasons()
    {
        EnsureReady();
        EnsureRejectReasons();
        var items = new List<RejectReasonResponse>();
        foreach (var code in RejectReasonCodes)
        {
            var rows = _db.Exec(
                "SELECT label, counts_as_loss FROM production_reject_reasons " +
                "WHERE code = ? COLLATE NOCASE",
                code).Rows;
            if (rows.Count > 0)
            {
                items.Add(new RejectReasonResponse(
                    code,
                    rows[0].GetString("label"),
                    rows[0].GetBool("counts_as_loss")));
            }
        }
        return new RejectReasonListResponse(
            items,
            items.Count,
            items.Count(item => item.CountsAsLoss));
    }

    public RejectReasonResponse RelabelRejectReason(
        string? code,
        RejectReasonRelabelRequest? request,
        string? actor)
    {
        EnsureReady();
        if (request is null)
        {
            throw new ConfigurationRefusalException(400, "Reject reason · unreadable");
        }
        var normalized = (code ?? string.Empty).Trim().ToLowerInvariant();
        if (!RejectReasonCodes.Contains(normalized, StringComparer.Ordinal))
        {
            throw new ConfigurationRefusalException(404, "Reject reason · not found");
        }
        var label = ValidateText(request.Label, "Reject reason · label required",
            RejectLabelMaxLength, "Reject reason · label too long");
        EnsureRejectReasons();
        var rows = _db.Exec(
            "SELECT counts_as_loss FROM production_reject_reasons WHERE code = ? COLLATE NOCASE",
            normalized).Rows;
        var countsAsLoss = request.CountsAsLoss ?? rows[0].GetBool("counts_as_loss");
        var updatedBy = string.IsNullOrWhiteSpace(actor) ? "Owner" : actor.Trim();
        _db.Exec(
            "UPDATE production_reject_reasons SET label = ?, counts_as_loss = ?, " +
            "updated_by = ?, updated_at = ? WHERE code = ? COLLATE NOCASE",
            label,
            countsAsLoss ? 1 : 0,
            updatedBy,
            Now(),
            normalized);
        return new RejectReasonResponse(normalized, label, countsAsLoss);
    }

    public QaReasonListResponse ListQaReasons()
    {
        EnsureReady();
        EnsureRejectReasons();
        var items = QaReasonCodes
            .Select(code => new QaReasonResponse(code, ReadQaReasonLabel(code)))
            .ToList();
        return new QaReasonListResponse(items, items.Count);
    }

    public QaDecisionResponse? GetLatestQaDecision(string? runNo)
    {
        EnsureReady();
        var run = FindRunRow(runNo)
            ?? throw new ConfigurationRefusalException(404, "Run · not found");
        return ReadLatestDecision(run.GetString("run_no"));
    }

    public QaDecisionResponse ReleaseRun(
        string? runNo,
        QaDecisionRequest? request,
        string? actor)
    {
        var prepared = PrepareDecision(
            runNo,
            request,
            actor,
            "QA release",
            new[] { "qa_hold", "held" },
            requireReason: false);
        if (string.Equals(
                prepared.Run.GetString("operator_name").Trim(),
                prepared.Actor,
                StringComparison.OrdinalIgnoreCase))
        {
            throw new ConfigurationRefusalException(422, "QA release · self released");
        }
        var shelfLifeDays = (int)prepared.Run.GetInt64("shelf_life_days");
        if (shelfLifeDays <= 0)
        {
            throw new ConfigurationRefusalException(422, "QA release · expiry invalid");
        }
        var current = ReadRun(prepared.Run);
        if (current.GoodBags <= 0 || current.CostPerGoodBagMinor is null)
        {
            throw new ConfigurationRefusalException(422, "QA release · cost required");
        }
        var checks = ValidateQaChecks(
            prepared.Spec,
            request!.Checks,
            prepared.SampleTakenAt,
            requireComplete: true);
        var releaseDate = DateOnly.FromDateTime(prepared.Now.UtcDateTime);
        var expiryDate = releaseDate
            .AddDays(shelfLifeDays)
            .ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        var decision = InsertDecision(
            prepared,
            "released",
            "released",
            expiryDate,
            checks);
        _db.Exec(
            "UPDATE production_runs SET status = ?, expiry_date = ? " +
            "WHERE run_no = ? COLLATE NOCASE",
            "released",
            expiryDate,
            prepared.RunNo);
        InsertTransition(
            prepared.RunNo,
            prepared.CurrentStatus,
            "released",
            prepared.Actor,
            prepared.DecidedAt);
        _batches.UpsertFromRelease(
            prepared.Run.GetString("batch_code"),
            prepared.RunNo,
            current.ProductSku,
            current.ProductName,
            current.GoodBags,
            current.CostPerGoodBagMinor.Value,
            current.Currency,
            expiryDate,
            shelfLifeDays,
            prepared.DecidedAt,
            prepared.Actor,
            ReadFilmLot(prepared.RunNo),
            prepared.DecidedAt);
        return decision;
    }

    public QaDecisionResponse HoldRun(
        string? runNo,
        QaDecisionRequest? request,
        string? actor)
    {
        var prepared = PrepareDecision(
            runNo,
            request,
            actor,
            "QA hold",
            new[] { "qa_hold", "released" },
            requireReason: true);
        var checks = ValidateQaChecks(
            prepared.Spec,
            request!.Checks,
            prepared.SampleTakenAt,
            requireComplete: false);
        var decision = InsertDecision(
            prepared,
            "held",
            "held",
            prepared.Run.GetString("expiry_date"),
            checks);
        _db.Exec(
            "UPDATE production_runs SET status = ? WHERE run_no = ? COLLATE NOCASE",
            "held",
            prepared.RunNo);
        InsertTransition(
            prepared.RunNo,
            prepared.CurrentStatus,
            "held",
            prepared.Actor,
            prepared.DecidedAt);
        return decision;
    }

    public QaDecisionResponse RejectRun(
        string? runNo,
        QaDecisionRequest? request,
        string? actor)
    {
        var prepared = PrepareDecision(
            runNo,
            request,
            actor,
            "QA reject",
            new[] { "qa_hold", "held" },
            requireReason: true);
        var checks = ValidateQaChecks(
            prepared.Spec,
            request!.Checks,
            prepared.SampleTakenAt,
            requireComplete: false);
        var decision = InsertDecision(
            prepared,
            "rejected",
            "rejected",
            prepared.Run.GetString("expiry_date"),
            checks);
        _db.Exec(
            "UPDATE production_runs SET status = ? WHERE run_no = ? COLLATE NOCASE",
            "rejected",
            prepared.RunNo);
        InsertTransition(
            prepared.RunNo,
            prepared.CurrentStatus,
            "rejected",
            prepared.Actor,
            prepared.DecidedAt);
        return decision;
    }

    private PreparedDecision PrepareDecision(
        string? runNo,
        QaDecisionRequest? request,
        string? actor,
        string prefix,
        IReadOnlyList<string> allowedStatuses,
        bool requireReason)
    {
        EnsureReady();
        var run = FindRunRow(runNo)
            ?? throw new ConfigurationRefusalException(404, "Run · not found");
        if (request is null)
        {
            throw new ConfigurationRefusalException(400, $"{prefix} · unreadable");
        }
        var currentStatus = run.GetString("status");
        if (!allowedStatuses.Contains(currentStatus, StringComparer.Ordinal))
        {
            throw new ConfigurationRefusalException(422, $"{prefix} · status invalid");
        }
        var sampleRef = ValidateText(request.SampleRef, "QA decision · sample required",
            SampleRefMaxLength, "QA decision · sample too long");
        var sampleRaw = (request.SampleTakenAt ?? string.Empty).Trim();
        if (sampleRaw.Length == 0)
        {
            throw new ConfigurationRefusalException(422, "QA decision · sample taken required");
        }
        if (!DateTimeOffset.TryParse(
                sampleRaw,
                CultureInfo.InvariantCulture,
                DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal,
                out var sampleTakenAt))
        {
            throw new ConfigurationRefusalException(422, "QA decision · sample taken invalid");
        }
        var now = _clock();
        if (sampleTakenAt > now)
        {
            throw new ConfigurationRefusalException(422, "QA decision · sample taken in future");
        }
        var runNoValue = run.GetString("run_no");
        var spec = _qcSpecs.FindByProduct(run.GetString("product_sku"))
            ?? throw new ConfigurationRefusalException(422, "QA decision · spec missing");
        var specCode = ValidateText(request.QcSpecCode, "QA decision · spec required",
            QcSpecCodeMaxLength, "QA decision · spec too long");
        if (!string.Equals(spec.Code, specCode, StringComparison.Ordinal))
        {
            throw new ConfigurationRefusalException(422, "QA decision · spec mismatch");
        }
        var note = (request.Note ?? string.Empty).Trim();
        if (note.Length > QaNoteMaxLength)
        {
            throw new ConfigurationRefusalException(422, "QA decision · note too long");
        }
        var actorName = (actor ?? string.Empty).Trim();
        if (actorName.Length == 0)
        {
            throw new ConfigurationRefusalException(422, "QA decision · actor required");
        }
        if (actorName.Length > QaActorMaxLength)
        {
            throw new ConfigurationRefusalException(422, "QA decision · actor too long");
        }
        string? reasonCode = null;
        string? reasonLabel = null;
        if (requireReason)
        {
            reasonCode = (request.ReasonCode ?? string.Empty).Trim().ToLowerInvariant();
            if (reasonCode.Length == 0)
            {
                throw new ConfigurationRefusalException(422, $"{prefix} · reason required");
            }
            if (!QaReasonCodes.Contains(reasonCode, StringComparer.Ordinal))
            {
                throw new ConfigurationRefusalException(422, $"{prefix} · reason invalid");
            }
            reasonLabel = ReadQaReasonLabel(reasonCode);
        }
        return new PreparedDecision(
            run,
            runNoValue,
            currentStatus,
            spec,
            sampleRef,
            sampleTakenAt,
            actorName,
            now,
            now.ToString("O"),
            note.Length == 0 ? null : note,
            reasonCode,
            reasonLabel);
    }

    private List<QaCheckResponse> ValidateQaChecks(
        QcSpecResponse spec,
        List<QaCheckRequest>? inputs,
        DateTimeOffset sampleTakenAt,
        bool requireComplete)
    {
        var tests = spec.Tests.ToDictionary(test => test.Code, StringComparer.Ordinal);
        var checks = new List<QaCheckResponse>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        if (inputs is not null)
        {
            foreach (var input in inputs)
            {
                if (input is null)
                {
                    throw new ConfigurationRefusalException(422, "QA decision · check code required");
                }
                var code = (input.Code ?? string.Empty).Trim();
                if (code.Length == 0)
                {
                    throw new ConfigurationRefusalException(422, "QA decision · check code required");
                }
                if (!tests.TryGetValue(code, out var test))
                {
                    throw new ConfigurationRefusalException(422, "QA decision · check unknown");
                }
                var block = NormalizeQaBlock(input.Block);
                if (!string.Equals(block, test.Block, StringComparison.Ordinal))
                {
                    throw new ConfigurationRefusalException(422, "QA decision · check block mismatch");
                }
                var outcome = NormalizeQaOutcome(input.Outcome);
                if (!seen.Add(code))
                {
                    throw new ConfigurationRefusalException(422, "QA decision · check duplicate");
                }
                var result = (input.Result ?? string.Empty).Trim();
                string? dueAt = null;
                if (string.Equals(test.Block, "micro", StringComparison.Ordinal)
                    && test.IncubationHours is { } hours)
                {
                    dueAt = sampleTakenAt.AddHours(hours).ToString("O");
                }
                checks.Add(new QaCheckResponse(
                    checks.Count + 1,
                    test.Code,
                    test.Name,
                    test.Method,
                    test.Limit,
                    test.Block,
                    outcome,
                    result.Length == 0 ? null : result,
                    dueAt));
            }
        }
        if (!requireComplete)
        {
            return checks;
        }
        foreach (var gate in spec.Tests.Where(test => test.Block == "gate"))
        {
            var check = checks.FirstOrDefault(item => item.Code == gate.Code);
            if (check is null)
            {
                throw new ConfigurationRefusalException(422, "QA decision · gate missing");
            }
            if (!string.Equals(check.Outcome, "pass", StringComparison.Ordinal))
            {
                throw new ConfigurationRefusalException(422, "QA decision · gate failed");
            }
            if (string.IsNullOrWhiteSpace(check.Result))
            {
                throw new ConfigurationRefusalException(422, "QA decision · check result required");
            }
        }
        foreach (var micro in spec.Tests.Where(test => test.Block == "micro"))
        {
            var check = checks.FirstOrDefault(item => item.Code == micro.Code);
            if (check is null)
            {
                throw new ConfigurationRefusalException(422, "QA decision · micro missing");
            }
            if (string.Equals(check.Outcome, "fail", StringComparison.Ordinal))
            {
                throw new ConfigurationRefusalException(422, "QA decision · micro failed");
            }
        }
        return checks;
    }

    private QaDecisionResponse InsertDecision(
        PreparedDecision prepared,
        string result,
        string status,
        string expiryDate,
        List<QaCheckResponse> checks)
    {
        _db.Exec(
            "INSERT INTO production_qa_decisions(" +
            "run_no, result, status, sample_ref, sample_taken_at, qc_spec_code, qc_spec_name, " +
            "reason_code, reason_label, note, expiry_date, decided_at, decided_by) " +
            "VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?)",
            prepared.RunNo,
            result,
            status,
            prepared.SampleRef,
            prepared.SampleTakenAt.ToString("O"),
            prepared.Spec.Code,
            prepared.Spec.Name,
            prepared.ReasonCode,
            prepared.ReasonLabel,
            prepared.Note,
            expiryDate,
            prepared.DecidedAt,
            prepared.Actor);
        var decisionId = _db.Exec("SELECT last_insert_rowid() AS id").Rows[0].GetInt64("id");
        foreach (var check in checks)
        {
            _db.Exec(
                "INSERT INTO production_qa_checks(" +
                "decision_id, seq, code, name, method, limit_text, block, outcome, result, due_at) " +
                "VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?)",
                decisionId,
                check.Sequence,
                check.Code,
                check.Name,
                check.Method,
                check.Limit,
                check.Block,
                check.Outcome,
                check.Result,
                check.DueAt);
        }
        return ReadDecision(decisionId)!;
    }

    private QaDecisionResponse? ReadLatestDecision(string runNo)
    {
        var rows = _db.Exec(
            "SELECT id FROM production_qa_decisions WHERE run_no = ? COLLATE NOCASE " +
            "ORDER BY id DESC LIMIT 1",
            runNo).Rows;
        return rows.Count == 0 ? null : ReadDecision(rows[0].GetInt64("id"));
    }

    private QaDecisionResponse? ReadDecision(long id)
    {
        var rows = _db.Exec(
            "SELECT id, run_no, result, status, sample_ref, sample_taken_at, qc_spec_code, " +
            "qc_spec_name, reason_code, reason_label, note, expiry_date, decided_at, decided_by " +
            "FROM production_qa_decisions WHERE id = ?",
            id).Rows;
        if (rows.Count == 0)
        {
            return null;
        }
        var row = rows[0];
        var checks = new List<QaCheckResponse>();
        foreach (var checkRow in _db.Exec(
                     "SELECT seq, code, name, method, limit_text, block, outcome, result, due_at " +
                     "FROM production_qa_checks WHERE decision_id = ? ORDER BY seq, id",
                     id).Rows)
        {
            checks.Add(new QaCheckResponse(
                (int)checkRow.GetInt64("seq"),
                checkRow.GetString("code"),
                checkRow.GetString("name"),
                checkRow.GetString("method"),
                checkRow.GetString("limit_text"),
                checkRow.GetString("block"),
                checkRow.GetString("outcome"),
                NullIfBlank(checkRow.GetNullableString("result")),
                NullIfBlank(checkRow.GetNullableString("due_at"))));
        }
        var microChecks = checks
            .Where(check => string.Equals(check.Block, "micro", StringComparison.Ordinal))
            .ToList();
        var microDueAt = microChecks
            .Where(check => check.DueAt is not null)
            .Select(check => check.DueAt!)
            .OrderBy(value => value, StringComparer.Ordinal)
            .FirstOrDefault();
        return new QaDecisionResponse(
            id,
            row.GetString("run_no"),
            row.GetString("result"),
            row.GetString("status"),
            row.GetString("sample_ref"),
            row.GetString("sample_taken_at"),
            row.GetString("qc_spec_code"),
            row.GetString("qc_spec_name"),
            NullIfBlank(row.GetNullableString("reason_code")),
            NullIfBlank(row.GetNullableString("reason_label")),
            NullIfBlank(row.GetNullableString("note")),
            row.GetString("expiry_date"),
            microDueAt,
            microChecks.Any(check => check.Outcome == "pending"),
            row.GetString("decided_at"),
            row.GetString("decided_by"),
            checks);
    }

    private string? ReadFilmLot(string runNo)
    {
        var rows = _db.Exec(
            "SELECT l.lot FROM production_material_issue_lines l " +
            "JOIN production_material_issues i ON i.doc_no = l.doc_no " +
            "WHERE i.run_no = ? COLLATE NOCASE AND lower(l.material) = 'film' " +
            "ORDER BY i.created_at, l.seq LIMIT 1",
            runNo).Rows;
        if (rows.Count == 0)
        {
            return null;
        }
        var lot = rows[0].GetString("lot").Trim();
        return lot.Length == 0 ? null : lot;
    }

    private string ReadQaReasonLabel(string code)
    {
        var key = (code ?? string.Empty).Trim().ToLowerInvariant();
        if (key is "seal_leak" or "underfill")
        {
            var rows = _db.Exec(
                "SELECT label FROM production_reject_reasons WHERE code = ? COLLATE NOCASE",
                key).Rows;
            if (rows.Count > 0 && !string.IsNullOrWhiteSpace(rows[0].GetString("label")))
            {
                return rows[0].GetString("label");
            }
        }
        return DefaultQaReasonLabels.TryGetValue(key, out var label)
            ? label
            : key;
    }

    private static string NormalizeQaBlock(string? value)
    {
        var key = (value ?? string.Empty).Trim().ToLowerInvariant();
        if (key is not ("gate" or "micro"))
        {
            throw new ConfigurationRefusalException(422, "QA decision · check invalid");
        }
        return key;
    }

    private static string NormalizeQaOutcome(string? value)
    {
        var key = (value ?? string.Empty).Trim().ToLowerInvariant();
        if (key is not ("pass" or "fail" or "pending"))
        {
            throw new ConfigurationRefusalException(422, "QA decision · check invalid");
        }
        return key;
    }

    public RunCostLineResponse AddCostLine(
        string? runNo,
        RunCostLineCreateRequest? request,
        string? actor)
    {
        EnsureReady();
        if (request is null)
        {
            throw new ConfigurationRefusalException(400, "Run cost · unreadable");
        }
        var run = FindRunRow(runNo)
            ?? throw new ConfigurationRefusalException(404, "Run · not found");
        var canonicalRunNo = run.GetString("run_no");
        if (IsProductionLocked(run.GetString("status")))
        {
            throw new ConfigurationRefusalException(422, "Run · submitted");
        }

        var kind = NormalizeCostKind(request.Kind);
        if (request.Quantity is null)
        {
            throw new ConfigurationRefusalException(422, "Run cost · quantity required");
        }
        var quantity = request.Quantity.Value;
        if (quantity <= 0)
        {
            throw new ConfigurationRefusalException(422, "Run cost · quantity invalid");
        }
        if (StockedKinds.Contains(kind, StringComparer.Ordinal))
        {
            throw new ConfigurationRefusalException(422, "Run cost · issue required");
        }

        string unit;
        long rateMinor;
        string currency;
        string? rateCardCode = null;
        string? rateCardFrom = null;
        string source;
        if (RateCardKinds.Contains(kind, StringComparer.Ordinal))
        {
            var requestedCard = (request.RateCardCode ?? string.Empty).Trim();
            if (requestedCard.Length == 0)
            {
                throw new ConfigurationRefusalException(422, "Run cost · rate card required");
            }
            var card = _rateCards.GetEffective(requestedCard, run.GetString("business_date"))
                ?? throw new ConfigurationRefusalException(422, "Run cost · rate card not in force");
            var requestedUnit = (request.Unit ?? string.Empty).Trim();
            if (requestedUnit.Length > 0
                && !string.Equals(requestedUnit, card.Unit, StringComparison.OrdinalIgnoreCase))
            {
                throw new ConfigurationRefusalException(422, "Run cost · unit mismatch");
            }
            if (request.RateMinor is not null && request.RateMinor.Value != card.RateMinor)
            {
                throw new ConfigurationRefusalException(422, "Run cost · rate mismatch");
            }
            var requestedCurrency = (request.Currency ?? string.Empty).Trim();
            if (requestedCurrency.Length > 0
                && !string.Equals(requestedCurrency, card.Currency, StringComparison.OrdinalIgnoreCase))
            {
                throw new ConfigurationRefusalException(422, "Run cost · currency mismatch");
            }
            unit = card.Unit;
            rateMinor = card.RateMinor;
            currency = card.Currency;
            rateCardCode = card.Code;
            rateCardFrom = card.EffectiveFrom;
            source = "rate_card";
        }
        else
        {
            if (!string.IsNullOrWhiteSpace(request.RateCardCode))
            {
                throw new ConfigurationRefusalException(422, "Run cost · rate card invalid");
            }
            unit = ValidateText(request.Unit, "Run cost · unit required", UnitMaxLength,
                "Run cost · unit too long");
            if (request.RateMinor is null)
            {
                throw new ConfigurationRefusalException(422, "Run cost · rate required");
            }
            if (request.RateMinor < 0)
            {
                throw new ConfigurationRefusalException(422, "Run cost · rate invalid");
            }
            rateMinor = request.RateMinor.Value;
            var requestedCurrency = (request.Currency ?? string.Empty).Trim().ToUpperInvariant();
            currency = requestedCurrency.Length == 0 ? GetCurrency() : requestedCurrency;
            if (currency.Length != 3 || !currency.All(ch => ch is >= 'A' and <= 'Z'))
            {
                throw new ConfigurationRefusalException(422, "Run cost · currency invalid");
            }
            source = "allocation";
        }

        long amountMinor;
        try
        {
            amountMinor = checked((long)Math.Round(
                quantity * rateMinor,
                0,
                MidpointRounding.AwayFromZero));
        }
        catch (OverflowException)
        {
            throw new ConfigurationRefusalException(422, "Run cost · amount invalid");
        }

        var sequence = NextCostLineSequence(canonicalRunNo);
        var createdBy = string.IsNullOrWhiteSpace(actor) ? "Owner" : actor.Trim();
        var now = Now();
        _db.Exec(
            "INSERT INTO production_run_cost_lines(" +
            "run_no, seq, kind, quantity, unit, rate_minor, amount_minor, currency, " +
            "rate_card_code, rate_card_from, material_issue_doc, material_issue_seq, " +
            "lot, source, created_by, created_at) " +
            "VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?, NULL, NULL, NULL, ?, ?, ?)",
            canonicalRunNo,
            sequence,
            kind,
            FormatDecimal(quantity),
            unit,
            rateMinor,
            amountMinor,
            currency,
            rateCardCode,
            rateCardFrom,
            source,
            createdBy,
            now);
        return new RunCostLineResponse(
            sequence,
            kind,
            CostKindLabels[kind],
            quantity,
            unit,
            rateMinor,
            amountMinor,
            currency,
            rateCardCode,
            rateCardFrom,
            null,
            null,
            null,
            source,
            createdBy,
            now);
    }

    public ProductionRunResponse CostFromIssues(string? runNo, string? actor)
    {
        EnsureReady();
        var run = FindRunRow(runNo)
            ?? throw new ConfigurationRefusalException(404, "Run · not found");
        var canonicalRunNo = run.GetString("run_no");
        if (IsProductionLocked(run.GetString("status")))
        {
            throw new ConfigurationRefusalException(422, "Run · submitted");
        }

        var issues = ReadIssues(canonicalRunNo);
        var existing = ReadCostLines(canonicalRunNo);
        var priced = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var costLine in existing)
        {
            if (!string.IsNullOrWhiteSpace(costLine.MaterialIssueDoc)
                && costLine.MaterialIssueSequence is not null)
            {
                priced.Add($"{costLine.MaterialIssueDoc}|{costLine.MaterialIssueSequence.Value}");
            }
        }

        var pending = new List<(MaterialIssueResponse Issue, int LineIndex, MaterialIssueLineResponse Line, string Kind)>();
        foreach (var issue in issues)
        {
            for (var index = 0; index < issue.Lines.Count; index++)
            {
                var line = issue.Lines[index];
                if (line.ConsumedQuantity <= 0)
                {
                    continue;
                }
                if (priced.Contains($"{issue.DocNo}|{index + 1}"))
                {
                    continue;
                }
                var kind = MaterialToStockedKind(line.Material)
                    ?? throw new ConfigurationRefusalException(422, "Run cost · issue kind invalid");
                pending.Add((issue, index, line, kind));
            }
        }

        var createdBy = string.IsNullOrWhiteSpace(actor) ? "Owner" : actor.Trim();
        var now = Now();
        var sequence = existing.Count == 0
            ? 1
            : existing.Max(line => line.Sequence) + 1;
        foreach (var item in pending)
        {
            _db.Exec(
                "INSERT INTO production_run_cost_lines(" +
                "run_no, seq, kind, quantity, unit, rate_minor, amount_minor, currency, " +
                "rate_card_code, rate_card_from, material_issue_doc, material_issue_seq, " +
                "lot, source, created_by, created_at) " +
                "VALUES (?, ?, ?, ?, ?, ?, ?, ?, NULL, NULL, ?, ?, ?, 'issue', ?, ?)",
                canonicalRunNo,
                sequence,
                item.Kind,
                FormatDecimal(item.Line.ConsumedQuantity),
                item.Line.Unit,
                item.Line.UnitCostMinor,
                item.Line.ValueMinor,
                item.Issue.Currency,
                item.Issue.DocNo,
                item.LineIndex + 1,
                item.Line.Lot,
                createdBy,
                now);
            sequence++;
        }
        return GetRun(canonicalRunNo)!;
    }

    private ProductionRunResponse ReadRun(TenantSqlRow row)
    {
        var runNo = row.GetString("run_no");
        var businessDate = row.GetString("business_date");
        var issues = ReadIssues(runNo);
        var costLines = ReadCostLines(runNo);
        var rejects = ReadRunRejects(runNo);
        var qaDecision = ReadLatestDecision(runNo);
        var transitions = new List<ProductionTransitionResponse>();
        foreach (var transitionRow in _db.Exec(
                     "SELECT from_status, to_status, moved_by, moved_at " +
                     "FROM production_run_transitions WHERE run_no = ? COLLATE NOCASE " +
                     "ORDER BY id",
                     runNo).Rows)
        {
            transitions.Add(new ProductionTransitionResponse(
                transitions.Count + 1,
                NullIfBlank(transitionRow.GetNullableString("from_status")),
                transitionRow.GetString("to_status"),
                transitionRow.GetString("moved_by"),
                transitionRow.GetString("moved_at")));
        }

        var lines = issues.SelectMany(issue => issue.Lines).ToList();
        var filmLines = lines
            .Where(line => string.Equals(line.Material, "film", StringComparison.OrdinalIgnoreCase))
            .ToList();
        var filmConsumed = filmLines.Sum(line => line.ConsumedQuantity);
        var hasFilm = filmLines.Count > 0;
        var pricedIssueKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var costLine in costLines)
        {
            if (!string.IsNullOrWhiteSpace(costLine.MaterialIssueDoc)
                && costLine.MaterialIssueSequence is not null)
            {
                pricedIssueKeys.Add($"{costLine.MaterialIssueDoc}|{costLine.MaterialIssueSequence.Value}");
            }
        }
        long unpricedIssueValue = 0;
        foreach (var issue in issues)
        {
            for (var index = 0; index < issue.Lines.Count; index++)
            {
                if (!pricedIssueKeys.Contains($"{issue.DocNo}|{index + 1}"))
                {
                    unpricedIssueValue += issue.Lines[index].ValueMinor;
                }
            }
        }
        var totalCost = costLines.Sum(line => line.AmountMinor) + unpricedIssueValue;
        var produced = (int)row.GetInt64("bags_produced");
        var rejected = (int)row.GetInt64("bags_rejected");
        var good = produced - rejected;
        long? cpgb = good > 0 && (lines.Count > 0 || costLines.Count > 0)
            ? totalCost / good
            : null;
        decimal? gramsRaw = hasFilm && produced > 0
            ? filmConsumed * 1000m / produced
            : null;
        var norm = ReadFilmNorm(businessDate);
        decimal? grams = gramsRaw is null
            ? null
            : decimal.Round(gramsRaw.Value, 3, MidpointRounding.AwayFromZero);
        decimal? deviation = norm?.DeviationPercent(gramsRaw) is { } rawDeviation
            ? decimal.Round(rawDeviation, 1, MidpointRounding.AwayFromZero)
            : null;
        var flagged = norm is not null && norm.IsFlagged(gramsRaw);

        var unit = new ProductLineStore(_db, () => DateTimeOffset.UtcNow)
            .UnitForSku(row.GetString("product_sku"));
        return new ProductionRunResponse(
            runNo,
            row.GetString("batch_code"),
            businessDate,
            row.GetString("machine"),
            row.GetString("shift"),
            row.GetString("operator_name"),
            row.GetString("product_sku"),
            row.GetString("product_name"),
            (int)row.GetInt64("shelf_life_days"),
            row.GetString("expiry_date"),
            row.GetString("water_source"),
            ParseNullableDecimal(row, "water_drawn_litres"),
            produced,
            rejected,
            good,
            row.GetString("status"),
            NullIfBlank(row.GetNullableString("submitted_at")),
            totalCost,
            cpgb,
            GetCurrency(),
            filmConsumed,
            grams,
            norm?.GramsPerBag,
            norm?.TolerancePercent,
            deviation,
            flagged,
            issues,
            costLines,
            rejects,
            qaDecision,
            transitions,
            row.GetString("created_by"),
            row.GetString("created_at"))
        {
            UnitLabel = unit?.AtomicUnit ?? "bag",
            UnitsPerSellable = unit?.UnitsPerSellable ?? 1,
            CapacityUnit = unit?.CapacityUnit ?? "bags/hour",
        };
    }

    private List<MaterialIssueResponse> ReadIssues(string runNo)
    {
        var issues = new List<MaterialIssueResponse>();
        foreach (var row in _db.Exec(
                     "SELECT doc_no, run_no, from_location, to_location, business_date, " +
                     "issued_by, created_at FROM production_material_issues " +
                     "WHERE run_no = ? COLLATE NOCASE ORDER BY created_at, doc_no",
                     runNo).Rows)
        {
            issues.Add(ReadIssue(row));
        }
        return issues;
    }

    private MaterialIssueResponse? ReadIssue(string? docNo)
    {
        var rows = _db.Exec(
            "SELECT doc_no, run_no, from_location, to_location, business_date, " +
            "issued_by, created_at FROM production_material_issues WHERE doc_no = ? COLLATE NOCASE",
            (docNo ?? string.Empty).Trim()).Rows;
        return rows.Count == 0 ? null : ReadIssue(rows[0]);
    }

    private MaterialIssueResponse ReadIssue(TenantSqlRow row)
    {
        var docNo = row.GetString("doc_no");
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
                ParseDecimal(lineRow, "issued_quantity"),
                ParseDecimal(lineRow, "consumed_quantity"),
                ParseDecimal(lineRow, "returned_quantity"),
                ParseDecimal(lineRow, "wip_quantity"),
                lineRow.GetInt64("unit_cost_minor"),
                lineRow.GetInt64("value_minor")));
        }
        return new MaterialIssueResponse(
            docNo,
            row.GetString("run_no"),
            row.GetString("from_location"),
            row.GetString("to_location"),
            row.GetString("business_date"),
            row.GetString("issued_by"),
            lines.Sum(line => line.ValueMinor),
            lines.Sum(line => line.IssuedQuantity),
            lines.Sum(line => line.ConsumedQuantity),
            lines.Sum(line => line.ReturnedQuantity),
            lines.Sum(line => line.WipQuantity),
            GetCurrency(),
            lines,
            row.GetString("created_at"))
        {
            Checks = StockStore.BuildIssueChecks(
                lines,
                lines.Sum(line => line.IssuedQuantity)),
        };
    }

    private List<RunCostLineResponse> ReadCostLines(string runNo)
    {
        var lines = new List<RunCostLineResponse>();
        foreach (var row in _db.Exec(
                     "SELECT seq, kind, quantity, unit, rate_minor, amount_minor, currency, " +
                     "rate_card_code, rate_card_from, material_issue_doc, material_issue_seq, " +
                     "lot, source, created_by, created_at FROM production_run_cost_lines " +
                     "WHERE run_no = ? COLLATE NOCASE ORDER BY seq, id",
                     runNo).Rows)
        {
            var kind = row.GetString("kind");
            lines.Add(new RunCostLineResponse(
                (int)row.GetInt64("seq"),
                kind,
                CostKindLabels.TryGetValue(kind, out var label) ? label : kind,
                ParseDecimal(row, "quantity"),
                row.GetString("unit"),
                row.GetInt64("rate_minor"),
                row.GetInt64("amount_minor"),
                row.GetString("currency"),
                NullIfBlank(row.GetNullableString("rate_card_code")),
                NullIfBlank(row.GetNullableString("rate_card_from")),
                NullIfBlank(row.GetNullableString("material_issue_doc")),
                string.IsNullOrWhiteSpace(row.GetNullableString("material_issue_seq"))
                    ? null
                    : (int)row.GetInt64("material_issue_seq"),
                NullIfBlank(row.GetNullableString("lot")),
                row.GetString("source"),
                row.GetString("created_by"),
                row.GetString("created_at")));
        }
        return lines;
    }

    private List<RunRejectResponse> ReadRunRejects(string runNo)
    {
        var rejects = new List<RunRejectResponse>();
        foreach (var row in _db.Exec(
                     "SELECT seq, code, label, bags, note FROM production_run_rejects " +
                     "WHERE run_no = ? COLLATE NOCASE ORDER BY seq, id",
                     runNo).Rows)
        {
            rejects.Add(new RunRejectResponse(
                (int)row.GetInt64("seq"),
                row.GetString("code"),
                row.GetString("label"),
                (int)row.GetInt64("bags"),
                NullIfBlank(row.GetNullableString("note"))));
        }
        return rejects;
    }

    private List<RunRejectResponse> ValidateRunRejects(
        List<RunRejectRequest>? rejects,
        int bagsRejected)
    {
        if (bagsRejected > 0 && (rejects is null || rejects.Count == 0))
        {
            throw new ConfigurationRefusalException(422, "Run · reject reason required");
        }
        if (bagsRejected == 0 && rejects is { Count: > 0 })
        {
            throw new ConfigurationRefusalException(422, "Run · rejects disagree");
        }
        if (rejects is null || rejects.Count == 0)
        {
            return [];
        }

        var validated = new List<RunRejectResponse>();
        var totalBags = 0;
        foreach (var line in rejects)
        {
            if (line is null)
            {
                throw new ConfigurationRefusalException(422, "Run · reject line required");
            }
            var code = (line.Code ?? string.Empty).Trim().ToLowerInvariant();
            if (!RejectReasonCodes.Contains(code, StringComparer.Ordinal))
            {
                throw new ConfigurationRefusalException(422, "Run · reject reason unknown");
            }
            if (line.Bags is null)
            {
                throw new ConfigurationRefusalException(422, "Run · reject bags invalid");
            }
            var bags = line.Bags.Value;
            if (bags <= 0)
            {
                throw new ConfigurationRefusalException(422, "Run · reject bags invalid");
            }
            var note = (line.Note ?? string.Empty).Trim();
            if (note.Length > RejectNoteMaxLength)
            {
                throw new ConfigurationRefusalException(422, "Run · reject note too long");
            }
            var labelRows = _db.Exec(
                "SELECT label FROM production_reject_reasons WHERE code = ? COLLATE NOCASE",
                code).Rows;
            var label = labelRows.Count > 0 ? labelRows[0].GetString("label") : DefaultRejectLabels[code];
            totalBags += bags;
            validated.Add(new RunRejectResponse(
                validated.Count + 1,
                code,
                label,
                bags,
                note.Length == 0 ? null : note));
        }
        if (totalBags != bagsRejected)
        {
            throw new ConfigurationRefusalException(422, "Run · rejects disagree");
        }
        return validated;
    }

    private void EnsureRejectReasons()
    {
        var createdBy = "Owner";
        var now = Now();
        foreach (var code in RejectReasonCodes)
        {
            _db.Exec(
                "INSERT OR IGNORE INTO production_reject_reasons(" +
                "code, label, counts_as_loss, created_by, created_at) VALUES (?, ?, 1, ?, ?)",
                code,
                DefaultRejectLabels[code],
                createdBy,
                now);
        }
    }

    private int NextCostLineSequence(string runNo)
    {
        var rows = _db.Exec(
            "SELECT COALESCE(MAX(seq), 0) AS n FROM production_run_cost_lines " +
            "WHERE run_no = ? COLLATE NOCASE",
            runNo).Rows;
        return (int)rows[0].GetInt64("n") + 1;
    }

    private static string NormalizeCostKind(string? value)
    {
        var key = (value ?? string.Empty).Trim().ToLowerInvariant().Replace('-', '_').Replace(' ', '_');
        if (key.Length == 0)
        {
            throw new ConfigurationRefusalException(422, "Run cost · kind required");
        }
        key = key switch
        {
            "generator_diesel" => "diesel",
            "borehole_pumping" => "raw_water",
            "periodic_fees" => "periodic_fee",
            _ => key,
        };
        if (!CostKinds.Contains(key, StringComparer.Ordinal))
        {
            throw new ConfigurationRefusalException(422, "Run cost · kind invalid");
        }
        return key;
    }

    private static string? MaterialToStockedKind(string? material)
    {
        var key = (material ?? string.Empty).Trim().ToLowerInvariant();
        return StockedKinds.Contains(key, StringComparer.Ordinal) ? key : null;
    }

    private FilmNorm? ReadFilmNorm(string date)
    {
        var gramsRow = _settings.Get(FilmGramsPerBagKey, date);
        var toleranceRow = _settings.Get(FilmTolerancePercentKey, date);
        if (gramsRow is null || toleranceRow is null)
        {
            return null;
        }
        if (!decimal.TryParse(
                gramsRow.Value,
                NumberStyles.Float,
                CultureInfo.InvariantCulture,
                out var grams)
            || !decimal.TryParse(
                toleranceRow.Value,
                NumberStyles.Float,
                CultureInfo.InvariantCulture,
                out var tolerance)
            || grams < 0
            || tolerance < 0)
        {
            throw new ConfigurationRefusalException(422, "Run · film norm invalid");
        }
        return new FilmNorm(grams, tolerance);
    }

    private TenantSqlRow? FindRunRow(string? runNo)
    {
        var normalized = (runNo ?? string.Empty).Trim();
        if (normalized.Length == 0)
        {
            return null;
        }
        var rows = _db.Exec(
            "SELECT run_no, batch_code, business_date, machine, shift, operator_name, " +
            "product_sku, product_name, shelf_life_days, expiry_date, water_source, " +
            "water_drawn_litres, bags_produced, bags_rejected, status, submitted_at, " +
            "created_by, created_at FROM production_runs WHERE run_no = ? COLLATE NOCASE",
            normalized).Rows;
        return rows.Count == 0 ? null : rows[0];
    }

    private void InsertTransition(
        string runNo,
        string? fromStatus,
        string toStatus,
        string movedBy,
        string movedAt)
    {
        _db.Exec(
            "INSERT INTO production_run_transitions(" +
            "run_no, from_status, to_status, moved_by, moved_at) VALUES (?, ?, ?, ?, ?)",
            runNo,
            fromStatus,
            toStatus,
            movedBy,
            movedAt);
    }

    private string GetCurrency()
    {
        var rows = _db.Exec(
            "SELECT currency FROM money_accounts ORDER BY code LIMIT 1").Rows;
        if (rows.Count > 0 && !string.IsNullOrWhiteSpace(rows[0].GetString("currency")))
        {
            return rows[0].GetString("currency");
        }
        rows = _db.Exec(
            "SELECT currency FROM configuration_price_items " +
            "ORDER BY effective_from DESC LIMIT 1").Rows;
        if (rows.Count > 0 && !string.IsNullOrWhiteSpace(rows[0].GetString("currency")))
        {
            return rows[0].GetString("currency");
        }
        rows = _db.Exec(
            "SELECT value FROM tenant_meta WHERE key IN ('currency', 'shop.currency') " +
            "ORDER BY key LIMIT 1").Rows;
        return rows.Count > 0 && !string.IsNullOrWhiteSpace(rows[0].GetString("value"))
            ? rows[0].GetString("value")
            : CurrencyFallback;
    }

    private bool RunNoExists(string runNo)
        => _db.Exec(
            "SELECT COUNT(*) AS n FROM production_runs WHERE run_no = ? COLLATE NOCASE",
            runNo).Rows[0].GetInt64("n") > 0;

    private bool BatchExists(string batchCode)
        => _db.Exec(
            "SELECT COUNT(*) AS n FROM production_runs WHERE batch_code = ? COLLATE NOCASE",
            batchCode).Rows[0].GetInt64("n") > 0;

    private bool DocNoExists(string docNo)
        => _db.Exec(
            "SELECT COUNT(*) AS n FROM production_material_issues WHERE doc_no = ? COLLATE NOCASE",
            docNo).Rows[0].GetInt64("n") > 0;

    private static string ValidateText(
        string? value,
        string requiredRefusal,
        int maxLength,
        string tooLongRefusal)
    {
        var trimmed = (value ?? string.Empty).Trim();
        if (trimmed.Length == 0)
        {
            throw new ConfigurationRefusalException(422, requiredRefusal);
        }
        if (trimmed.Length > maxLength)
        {
            throw new ConfigurationRefusalException(422, tooLongRefusal);
        }
        return trimmed;
    }

    private static string NormalizeDate(string? value, string invalidRefusal)
        => NormalizeDate(value, invalidRefusal, invalidRefusal);

    private static string NormalizeDate(
        string? value,
        string requiredRefusal,
        string invalidRefusal)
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

    private static string NormalizeStage(string? value)
    {
        var trimmed = (value ?? string.Empty).Trim().ToLowerInvariant().Replace(' ', '_');
        if (!Stages.Contains(trimmed, StringComparer.Ordinal))
        {
            throw new ConfigurationRefusalException(422, "Run · stage invalid");
        }
        return trimmed;
    }

    private static string NormalizeStatusFilter(string? value)
    {
        var trimmed = (value ?? string.Empty).Trim().ToLowerInvariant().Replace(' ', '_');
        if (!Stages.Contains(trimmed, StringComparer.Ordinal)
            && !QaStatuses.Contains(trimmed, StringComparer.Ordinal))
        {
            throw new ConfigurationRefusalException(422, "Run · stage invalid");
        }
        return trimmed;
    }

    private static bool IsProductionLocked(string status)
        => string.Equals(status, "qa_hold", StringComparison.Ordinal)
            || QaStatuses.Contains(status, StringComparer.Ordinal);

    private sealed record PreparedDecision(
        TenantSqlRow Run,
        string RunNo,
        string CurrentStatus,
        QcSpecResponse Spec,
        string SampleRef,
        DateTimeOffset SampleTakenAt,
        string Actor,
        DateTimeOffset Now,
        string DecidedAt,
        string? Note,
        string? ReasonCode,
        string? ReasonLabel);

    private void EnsureReady() => TenantMigrations.ApplyPending(_db, _clock);

    private string Today()
        => DateOnly.FromDateTime(_clock().UtcDateTime)
            .ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    private string Now() => _clock().ToString("O");

    private static string? NullIfBlank(string? value)
        => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static string FormatDecimal(decimal value)
        => value.ToString(CultureInfo.InvariantCulture);

    private static decimal ParseDecimal(TenantSqlRow row, string column)
        => decimal.Parse(row.GetString(column), NumberStyles.Float, CultureInfo.InvariantCulture);

    private static decimal? ParseNullableDecimal(TenantSqlRow row, string column)
    {
        var raw = row.GetNullableString(column);
        return string.IsNullOrWhiteSpace(raw)
            ? null
            : decimal.Parse(raw, NumberStyles.Float, CultureInfo.InvariantCulture);
    }
}
