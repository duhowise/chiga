using System.Globalization;
using System.Text.Json;

namespace Chiga.Core;

/// <summary>
/// Recurring obligations are templates only: an occurrence posts explicitly
/// through supplier bills. Fixed assets are registered against a cash account
/// and depreciated straight-line by period, with no posting into a closed
/// period. Loans carry an explicit principal, rate and term; disbursement and
/// repayment move cash and the ledger, and schedules never auto-post.
/// </summary>
public sealed class FinanceStore
{
    public const string TemplatesKey = "finance.recurring_templates";
    public const string TemplateSequenceKey = "finance.recurring_sequence";
    public const string AssetsKey = "finance.fixed_assets";
    public const string AssetSequenceKey = "finance.fixed_asset_sequence";
    public const string DepreciationKey = "finance.depreciation";
    public const string LoansKey = "finance.loans";
    public const string LoanSequenceKey = "finance.loan_sequence";
    public const string OccurrencesKey = "finance.recurring_occurrences";

    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    private readonly ITenantSqlDatabase _db;
    private readonly Func<DateTimeOffset> _clock;

    public FinanceStore(ITenantSqlDatabase db, Func<DateTimeOffset>? clock = null)
    {
        _db = db ?? throw new ArgumentNullException(nameof(db));
        _clock = clock ?? (() => DateTimeOffset.UtcNow);
    }

    // ---------------------------------------------------- recurring obligations

    public RecurringTemplateListResponse ListRecurring()
    {
        EnsureReady();
        var items = ReadTemplates().Select(ToRecurringResponse).ToList();
        return new RecurringTemplateListResponse(
            items,
            items.Count,
            items.Count(item => item.State == "active"));
    }

    public RecurringTemplateResponse CreateRecurring(
        RecurringTemplateCreateRequest? request, string? actor)
    {
        EnsureReady();
        if (request is null)
        {
            throw new ConfigurationRefusalException(400, "Recurring · unreadable");
        }
        var actorName = RequireText(actor, "Recurring · actor required", 160);
        var name = RequireText(request.Name, "Recurring · name required", 160);
        var category = RequireText(request.Category, "Recurring · category required", 64)
            .ToLowerInvariant();
        var supplier = RequireText(request.SupplierCode, "Recurring · supplier required", 64)
            .ToUpperInvariant();
        var expected = request.ExpectedMinor ?? 0;
        if (expected <= 0)
        {
            throw new ConfigurationRefusalException(422, "Recurring · expected amount required");
        }
        var frequency = (request.Frequency ?? "monthly").Trim().ToLowerInvariant();
        if (frequency is not ("weekly" or "monthly" or "quarterly" or "annual"))
        {
            throw new ConfigurationRefusalException(422, "Recurring · frequency invalid");
        }
        var nextDue = RequireDate(request.NextDue, "Recurring · next due invalid");
        var evidence = RequireText(request.Evidence, "Recurring · evidence required", 500);
        var templates = ReadTemplates();
        if (templates.Any(item =>
                string.Equals(item.SupplierCode, supplier, StringComparison.OrdinalIgnoreCase)
                && string.Equals(item.Name, name, StringComparison.OrdinalIgnoreCase)
                && item.State == "active"))
        {
            throw new ConfigurationRefusalException(409, "Recurring · template exists");
        }
        var number = NextNumber(TemplateSequenceKey);
        var record = new RecurringTemplateRecord
        {
            TemplateNo = $"REC-{number:D4}",
            Name = name,
            Category = category,
            SupplierCode = supplier,
            AccountRef = string.IsNullOrWhiteSpace(request.AccountRef)
                ? null
                : request.AccountRef.Trim(),
            ExpectedMinor = expected,
            Frequency = frequency,
            NextDue = nextDue,
            State = "active",
            Evidence = evidence,
            CreatedBy = actorName,
            CreatedAt = Now(),
        };
        templates.Add(record);
        WriteTemplates(templates);
        return ToRecurringResponse(record);
    }

    public RecurringOccurrenceResponse PostRecurringOccurrence(
        string? templateNo, RecurringOccurrenceRequest? request, string? actor)
    {
        EnsureReady();
        if (request is null)
        {
            throw new ConfigurationRefusalException(400, "Recurring · unreadable");
        }
        var actorName = RequireText(actor, "Recurring · actor required", 160);
        var businessDate = RequireDate(request.BusinessDate, "Recurring · date invalid");
        OpeningBalanceStore.EnsurePostingOpen(_db, businessDate);
        var evidence = RequireText(request.Evidence, "Recurring · evidence required", 500);
        var templates = ReadTemplates();
        var template = templates.FirstOrDefault(item =>
            string.Equals(item.TemplateNo, (templateNo ?? string.Empty).Trim(),
                StringComparison.OrdinalIgnoreCase))
            ?? throw new ConfigurationRefusalException(404, "Recurring · not found");
        if (template.State != "active")
        {
            throw new ConfigurationRefusalException(409, "Recurring · template paused");
        }
        var occurrences = ReadOccurrences();
        if (occurrences.Any(item =>
                string.Equals(item.TemplateNo, template.TemplateNo, StringComparison.OrdinalIgnoreCase)
                && string.Equals(item.BusinessDate, businessDate, StringComparison.Ordinal)))
        {
            throw new ConfigurationRefusalException(409, "Recurring · already posted");
        }
        var amount = request.ActualMinor ?? template.ExpectedMinor;
        if (amount <= 0)
        {
            throw new ConfigurationRefusalException(422, "Recurring · amount required");
        }
        var billNo = $"RECB-{template.TemplateNo[4..]}";
        var bill = new StockStore(_db, _clock).RecordBill(new SupplierBillCreateRequest
        {
            DocNo = billNo,
            SupplierCode = template.SupplierCode,
            Description = template.Name,
            IssuedDate = businessDate,
            DueDate = businessDate,
            Basis = "actual",
            Currency = "GHS",
            Reference = template.TemplateNo,
            Note = evidence,
            Lines = new List<SupplierBillLineCreateRequest>
            {
                new()
                {
                    Item = template.Name,
                    CostKind = template.Category,
                    Quantity = 1,
                    Unit = "lump_sum",
                    UnitPriceMinor = amount,
                    Currency = "GHS",
                },
            },
        }, actorName);
        template.LastPostedDate = businessDate;
        template.LastBillDocNo = bill.DocNo;
        template.NextDue = NextDue(template.NextDue, template.Frequency);
        WriteTemplates(templates);
        occurrences.Add(new RecurringOccurrenceRecord
        {
            TemplateNo = template.TemplateNo,
            BusinessDate = businessDate,
            AmountMinor = amount,
            BillDocNo = bill.DocNo,
            Evidence = evidence,
            CreatedBy = actorName,
            CreatedAt = Now(),
        });
        WriteOccurrences(occurrences);
        return new RecurringOccurrenceResponse(
            ToRecurringResponse(template), bill.DocNo, amount, businessDate);
    }

    // ------------------------------------------------------------ fixed assets

    public FixedAssetListResponse ListAssets()
    {
        EnsureReady();
        var assets = ReadAssets();
        var depreciation = ReadDepreciation();
        var items = assets.Select(asset => ToAssetResponse(asset, depreciation)).ToList();
        return new FixedAssetListResponse(
            items,
            items.Count,
            items.Sum(item => item.CostMinor),
            items.Sum(item => item.NetBookValueMinor));
    }

    public FixedAssetResponse RegisterAsset(
        FixedAssetCreateRequest? request, string? actor)
    {
        EnsureReady();
        if (request is null)
        {
            throw new ConfigurationRefusalException(400, "Fixed asset · unreadable");
        }
        var actorName = RequireText(actor, "Fixed asset · actor required", 160);
        var acquisitionDate = RequireDate(
            request.AcquisitionDate, "Fixed asset · acquisition date invalid");
        OpeningBalanceStore.EnsurePostingOpen(_db, acquisitionDate);
        var name = RequireText(request.Name, "Fixed asset · name required", 160);
        var category = RequireText(request.Category, "Fixed asset · category required", 64);
        var cost = request.CostMinor ?? 0;
        if (cost <= 0)
        {
            throw new ConfigurationRefusalException(422, "Fixed asset · cost required");
        }
        var residual = request.ResidualMinor ?? 0;
        if (residual < 0 || residual > cost)
        {
            throw new ConfigurationRefusalException(422, "Fixed asset · residual invalid");
        }
        var life = request.UsefulLifeMonths ?? 0;
        if (life <= 0 || life > 600)
        {
            throw new ConfigurationRefusalException(422, "Fixed asset · useful life invalid");
        }
        var evidence = RequireText(request.Evidence, "Fixed asset · evidence required", 500);
        var account = ResolveAccount(request.AccountCode, "Fixed asset · account not found");
        var assets = ReadAssets();
        var number = NextNumber(AssetSequenceKey);
        var assetNo = $"FA-{number:D4}";
        PostMovement(
            account,
            acquisitionDate,
            "asset_purchase",
            -cost,
            $"Fixed asset · {name}",
            assetNo,
            evidence,
            actorName,
            "fixed_asset");
        var record = new FixedAssetRecord
        {
            AssetNo = assetNo,
            Name = name,
            Category = category,
            AcquisitionDate = acquisitionDate,
            CostMinor = cost,
            ResidualMinor = residual,
            UsefulLifeMonths = life,
            Evidence = evidence,
            CreatedBy = actorName,
            CreatedAt = Now(),
        };
        assets.Add(record);
        WriteAssets(assets);
        return ToAssetResponse(record, ReadDepreciation());
    }

    public DepreciationPostResponse PostDepreciation(
        DepreciationPostRequest? request, string? actor)
    {
        EnsureReady();
        if (request is null)
        {
            throw new ConfigurationRefusalException(400, "Depreciation · unreadable");
        }
        var actorName = RequireText(actor, "Depreciation · actor required", 160);
        var periodKey = RequirePeriodKey(request.PeriodKey);
        var businessDate = string.IsNullOrWhiteSpace(request.BusinessDate)
            ? PeriodEnd(periodKey)
            : RequireDate(request.BusinessDate, "Depreciation · date invalid");
        OpeningBalanceStore.EnsurePostingOpen(_db, businessDate);
        var periodClosed = _db.Exec(
            "SELECT status FROM period_snapshots WHERE period_key = ? COLLATE NOCASE",
            periodKey).Rows;
        if (periodClosed.Count > 0
            && string.Equals(periodClosed[0].GetString("status"), "closed",
                StringComparison.OrdinalIgnoreCase))
        {
            throw new ConfigurationRefusalException(409, "Depreciation · period closed");
        }
        var evidence = RequireText(request.Evidence, "Depreciation · evidence required", 500);
        var assets = ReadAssets();
        var depreciation = ReadDepreciation();
        var periodEnd = PeriodEnd(periodKey);
        var rows = new List<DepreciationRowResponse>();
        var now = Now();
        foreach (var asset in assets)
        {
            if (string.CompareOrdinal(asset.AcquisitionDate, periodEnd) > 0)
            {
                continue;
            }
            if (depreciation.Any(row =>
                    string.Equals(row.AssetNo, asset.AssetNo, StringComparison.OrdinalIgnoreCase)
                    && string.Equals(row.PeriodKey, periodKey, StringComparison.OrdinalIgnoreCase)))
            {
                continue;
            }
            var monthly = MonthlyDepreciation(asset);
            var accumulated = depreciation
                .Where(row => string.Equals(row.AssetNo, asset.AssetNo,
                    StringComparison.OrdinalIgnoreCase))
                .Sum(row => row.AmountMinor);
            var remaining = asset.CostMinor - asset.ResidualMinor - accumulated;
            if (remaining <= 0)
            {
                continue;
            }
            var amount = Math.Min(monthly, remaining);
            if (amount <= 0)
            {
                continue;
            }
            var row = new DepreciationRecord
            {
                AssetNo = asset.AssetNo,
                PeriodKey = periodKey,
                BusinessDate = businessDate,
                AmountMinor = amount,
                Evidence = evidence,
                CreatedBy = actorName,
                CreatedAt = now,
            };
            depreciation.Add(row);
            rows.Add(new DepreciationRowResponse(
                asset.AssetNo, asset.Name, periodKey, businessDate, amount));
        }
        if (rows.Count == 0)
        {
            var already = assets.Any(asset =>
                string.CompareOrdinal(asset.AcquisitionDate, periodEnd) <= 0);
            throw new ConfigurationRefusalException(
                409, already ? "Depreciation · already posted" : "Depreciation · no assets");
        }
        WriteDepreciation(depreciation);
        return new DepreciationPostResponse(
            periodKey, rows, rows.Sum(row => row.AmountMinor), evidence);
    }

    // ------------------------------------------------------------------ loans

    public LoanListResponse ListLoans()
    {
        EnsureReady();
        var items = ReadLoans().Select(ToLoanResponse).ToList();
        return new LoanListResponse(
            items,
            items.Count,
            items.Sum(item => item.OutstandingPrincipalMinor));
    }

    public LoanResponse CreateLoan(LoanCreateRequest? request, string? actor)
    {
        EnsureReady();
        if (request is null)
        {
            throw new ConfigurationRefusalException(400, "Loan · unreadable");
        }
        var actorName = RequireText(actor, "Loan · actor required", 160);
        var startDate = RequireDate(request.StartDate, "Loan · start date invalid");
        OpeningBalanceStore.EnsurePostingOpen(_db, startDate);
        var lender = RequireText(request.LenderName, "Loan · lender required", 160);
        var principal = request.PrincipalMinor ?? 0;
        if (principal <= 0)
        {
            throw new ConfigurationRefusalException(422, "Loan · principal required");
        }
        var rate = request.AnnualRateBps ?? 0;
        if (rate < 0 || rate > 10000)
        {
            throw new ConfigurationRefusalException(422, "Loan · rate invalid");
        }
        var term = request.TermMonths ?? 0;
        if (term <= 0 || term > 360)
        {
            throw new ConfigurationRefusalException(422, "Loan · term invalid");
        }
        var evidence = RequireText(request.Evidence, "Loan · evidence required", 500);
        var account = ResolveAccount(request.AccountCode, "Loan · account not found");
        var loans = ReadLoans();
        var number = NextNumber(LoanSequenceKey);
        var loanNo = $"LN-{number:D4}";
        var schedule = BuildSchedule(principal, rate, term, startDate);
        var record = new LoanRecord
        {
            LoanNo = loanNo,
            LenderName = lender,
            PrincipalMinor = principal,
            AnnualRateBps = rate,
            TermMonths = term,
            StartDate = startDate,
            AccountCode = account.Code,
            Evidence = evidence,
            CreatedBy = actorName,
            CreatedAt = Now(),
            Schedule = schedule,
        };
        PostMovement(
            account,
            startDate,
            "loan_drawdown",
            principal,
            $"Loan drawdown · {lender}",
            loanNo,
            evidence,
            actorName,
            "loan");
        loans.Add(record);
        WriteLoans(loans);
        return ToLoanResponse(record);
    }

    public LoanPaymentResponse PostLoanPayment(
        string? loanNo, LoanPaymentRequest? request, string? actor)
    {
        EnsureReady();
        if (request is null)
        {
            throw new ConfigurationRefusalException(400, "Loan · unreadable");
        }
        var actorName = RequireText(actor, "Loan · actor required", 160);
        var businessDate = RequireDate(request.BusinessDate, "Loan · date invalid");
        OpeningBalanceStore.EnsurePostingOpen(_db, businessDate);
        var evidence = RequireText(request.Evidence, "Loan · evidence required", 500);
        var installmentNo = request.InstallmentNo ?? 0;
        if (installmentNo <= 0)
        {
            throw new ConfigurationRefusalException(422, "Loan · installment required");
        }
        var loans = ReadLoans();
        var loan = loans.FirstOrDefault(item =>
            string.Equals(item.LoanNo, (loanNo ?? string.Empty).Trim(),
                StringComparison.OrdinalIgnoreCase))
            ?? throw new ConfigurationRefusalException(404, "Loan · not found");
        var installment = loan.Schedule.FirstOrDefault(item =>
            item.InstallmentNo == installmentNo)
            ?? throw new ConfigurationRefusalException(422, "Loan · installment not found");
        if (!string.IsNullOrWhiteSpace(installment.PaidDate))
        {
            throw new ConfigurationRefusalException(409, "Loan · installment already paid");
        }
        var nextUnpaid = loan.Schedule
            .Where(item => string.IsNullOrWhiteSpace(item.PaidDate))
            .OrderBy(item => item.InstallmentNo)
            .First();
        if (nextUnpaid.InstallmentNo != installmentNo)
        {
            throw new ConfigurationRefusalException(409, "Loan · installment out of order");
        }
        var account = ResolveAccount(
            string.IsNullOrWhiteSpace(request.AccountCode) ? loan.AccountCode : request.AccountCode,
            "Loan · account not found");
        var total = installment.PrincipalMinor + installment.InterestMinor;
        var movementNo = PostMovement(
            account,
            businessDate,
            "loan_payment",
            -total,
            $"Loan repayment · {loan.LenderName} · installment {installmentNo}",
            $"{loan.LoanNo}-I{installmentNo}",
            evidence,
            actorName,
            "loan");
        installment.PaidDate = businessDate;
        installment.MovementNo = movementNo;
        WriteLoans(loans);
        return new LoanPaymentResponse(
            ToLoanResponse(loan),
            new LoanInstallmentResponse(
                installment.InstallmentNo,
                installment.DueDate,
                installment.PrincipalMinor,
                installment.InterestMinor,
                total,
                "paid"),
            movementNo);
    }

    // --------------------------------------------------------------- internals

    private static List<LoanInstallmentRecord> BuildSchedule(
        long principal, int annualRateBps, int termMonths, string startDate)
    {
        var schedule = new List<LoanInstallmentRecord>();
        var remaining = principal;
        var basePrincipal = principal / termMonths;
        var remainder = principal - (basePrincipal * termMonths);
        var start = DateOnly.ParseExact(startDate, "yyyy-MM-dd", Inv);
        for (var month = 1; month <= termMonths; month++)
        {
            var installmentPrincipal = basePrincipal + (month == termMonths ? remainder : 0);
            var interest = annualRateBps == 0
                ? 0
                : RoundMoney((decimal)remaining * annualRateBps / 10000m / 12m);
            schedule.Add(new LoanInstallmentRecord
            {
                InstallmentNo = month,
                DueDate = start.AddMonths(month).ToString("yyyy-MM-dd", Inv),
                PrincipalMinor = installmentPrincipal,
                InterestMinor = interest,
            });
            remaining -= installmentPrincipal;
        }
        return schedule;
    }

    private LoanResponse ToLoanResponse(LoanRecord loan)
    {
        var paidPrincipal = loan.Schedule.Where(item => item.PaidDate is not null)
            .Sum(item => item.PrincipalMinor);
        var paidInterest = loan.Schedule.Where(item => item.PaidDate is not null)
            .Sum(item => item.InterestMinor);
        var outstanding = loan.PrincipalMinor - paidPrincipal;
        return new LoanResponse(
            loan.LoanNo,
            loan.LenderName,
            loan.PrincipalMinor,
            loan.AnnualRateBps,
            loan.TermMonths,
            loan.StartDate,
            loan.AccountCode,
            paidPrincipal,
            paidInterest,
            outstanding,
            outstanding == 0 ? "settled" : paidPrincipal > 0 ? "repaying" : "active",
            loan.Evidence,
            loan.CreatedBy,
            loan.CreatedAt,
            loan.Schedule.Select(item => new LoanInstallmentResponse(
                item.InstallmentNo,
                item.DueDate,
                item.PrincipalMinor,
                item.InterestMinor,
                item.PrincipalMinor + item.InterestMinor,
                item.PaidDate is null ? "due" : "paid")).ToList());
    }

    private FixedAssetResponse ToAssetResponse(
        FixedAssetRecord asset, List<DepreciationRecord> depreciation)
    {
        var accumulated = depreciation
            .Where(row => string.Equals(row.AssetNo, asset.AssetNo, StringComparison.OrdinalIgnoreCase))
            .Sum(row => row.AmountMinor);
        var net = asset.CostMinor - accumulated;
        return new FixedAssetResponse(
            asset.AssetNo,
            asset.Name,
            asset.Category,
            asset.AcquisitionDate,
            asset.CostMinor,
            asset.ResidualMinor,
            asset.UsefulLifeMonths,
            MonthlyDepreciation(asset),
            accumulated,
            net,
            net <= asset.ResidualMinor ? "depreciated" : "active",
            asset.Evidence,
            asset.CreatedBy,
            asset.CreatedAt);
    }

    private static long MonthlyDepreciation(FixedAssetRecord asset)
        => RoundMoney((decimal)(asset.CostMinor - asset.ResidualMinor) / asset.UsefulLifeMonths);

    private static RecurringTemplateResponse ToRecurringResponse(RecurringTemplateRecord record)
        => new(
            record.TemplateNo,
            record.Name,
            record.Category,
            record.SupplierCode,
            record.AccountRef,
            record.ExpectedMinor,
            record.Frequency,
            record.NextDue,
            record.State,
            record.LastPostedDate,
            record.LastBillDocNo,
            record.Evidence,
            record.CreatedBy,
            record.CreatedAt);

    private MoneyAccount ResolveAccount(string? code, string refusal)
    {
        TenantSqlRow? row;
        if (string.IsNullOrWhiteSpace(code))
        {
            var rows = _db.Exec(
                "SELECT code, name, kind, currency FROM money_accounts " +
                "ORDER BY CASE kind WHEN 'Cash' THEN 1 WHEN 'MoMo' THEN 2 WHEN 'Bank' THEN 3 ELSE 9 END, code")
                .Rows;
            row = rows.Count == 0 ? null : rows[0];
        }
        else
        {
            var rows = _db.Exec(
                "SELECT code, name, kind, currency FROM money_accounts WHERE code = ? COLLATE NOCASE",
                code.Trim()).Rows;
            row = rows.Count == 0 ? null : rows[0];
        }
        if (row is null)
        {
            throw new ConfigurationRefusalException(422, refusal);
        }
        return new MoneyAccount(
            row.GetString("code"),
            row.GetString("name"),
            row.GetString("kind"),
            row.GetString("currency"));
    }

    private string PostMovement(
        MoneyAccount account,
        string businessDate,
        string kind,
        long delta,
        string reason,
        string sourceRef,
        string evidence,
        string actor,
        string sourceType)
    {
        var before = _db.Exec(
            "SELECT COALESCE(SUM(delta_minor), 0) AS before FROM money_movements " +
            "WHERE account_code = ? COLLATE NOCASE",
            account.Code).Rows[0].GetInt64("before");
        var amount = Math.Abs(delta);
        var direction = delta >= 0 ? "in" : "out";
        var prefix = kind switch
        {
            "asset_purchase" => "FAP",
            "loan_drawdown" => "LND",
            _ => "LNP",
        };
        var movementNo = $"{prefix}-{sourceRef}";
        var now = Now();
        _db.Exec(
            "INSERT INTO money_movements(" +
            "movement_no, leg, account_code, account_name, account_kind, business_date, kind, " +
            "direction, amount_minor, delta_minor, balance_before_minor, balance_after_minor, " +
            "currency, reference, reason, note, counterparty, label, transfer_no, source_type, " +
            "source_ref, posted_at, posted_by, created_at) " +
            "VALUES (?, 0, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, NULL, ?, ?, ?, ?, ?)",
            movementNo,
            account.Code,
            account.Name,
            account.Kind,
            businessDate,
            kind,
            direction,
            amount,
            delta,
            before,
            before + delta,
            account.Currency,
            sourceRef,
            reason,
            evidence,
            string.Empty,
            $"{movementNo} · {reason}",
            sourceType,
            sourceRef,
            now,
            actor,
            now);
        return movementNo;
    }

    private List<RecurringTemplateRecord> ReadTemplates() => ReadList(
        TemplatesKey, FinanceJsonContext.Default.ListRecurringTemplateRecord)
        ?? new List<RecurringTemplateRecord>();

    private void WriteTemplates(List<RecurringTemplateRecord> items) => PutMeta(
        TemplatesKey, JsonSerializer.Serialize(
            items, FinanceJsonContext.Default.ListRecurringTemplateRecord));

    private List<RecurringOccurrenceRecord> ReadOccurrences() => ReadList(
        OccurrencesKey, FinanceJsonContext.Default.ListRecurringOccurrenceRecord)
        ?? new List<RecurringOccurrenceRecord>();

    private void WriteOccurrences(List<RecurringOccurrenceRecord> items) => PutMeta(
        OccurrencesKey, JsonSerializer.Serialize(
            items, FinanceJsonContext.Default.ListRecurringOccurrenceRecord));

    private List<FixedAssetRecord> ReadAssets() => ReadList(
        AssetsKey, FinanceJsonContext.Default.ListFixedAssetRecord)
        ?? new List<FixedAssetRecord>();

    private void WriteAssets(List<FixedAssetRecord> items) => PutMeta(
        AssetsKey, JsonSerializer.Serialize(
            items, FinanceJsonContext.Default.ListFixedAssetRecord));

    private List<DepreciationRecord> ReadDepreciation() => ReadList(
        DepreciationKey, FinanceJsonContext.Default.ListDepreciationRecord)
        ?? new List<DepreciationRecord>();

    private void WriteDepreciation(List<DepreciationRecord> items) => PutMeta(
        DepreciationKey, JsonSerializer.Serialize(
            items, FinanceJsonContext.Default.ListDepreciationRecord));

    private List<LoanRecord> ReadLoans() => ReadList(
        LoansKey, FinanceJsonContext.Default.ListLoanRecord)
        ?? new List<LoanRecord>();

    private void WriteLoans(List<LoanRecord> items) => PutMeta(
        LoansKey, JsonSerializer.Serialize(
            items, FinanceJsonContext.Default.ListLoanRecord));

    private T? ReadList<T>(string key, System.Text.Json.Serialization.Metadata.JsonTypeInfo<T> type)
        where T : class
    {
        var rows = _db.Exec("SELECT value FROM tenant_meta WHERE key = ?", key).Rows;
        if (rows.Count == 0)
        {
            return null;
        }
        var raw = rows[0].GetNullableString("value");
        if (string.IsNullOrWhiteSpace(raw))
        {
            return null;
        }
        try
        {
            return JsonSerializer.Deserialize(raw, type);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private int NextNumber(string sequenceKey)
    {
        var rows = _db.Exec("SELECT value FROM tenant_meta WHERE key = ?", sequenceKey).Rows;
        var current = rows.Count == 0 || !int.TryParse(rows[0].GetString("value"),
            NumberStyles.Integer, Inv, out var parsed)
            ? 0
            : parsed;
        var next = current + 1;
        PutMeta(sequenceKey, next.ToString(Inv));
        return next;
    }

    private void PutMeta(string key, string value)
        => _db.Exec(
            "INSERT INTO tenant_meta(key, value, updated_at) VALUES (?, ?, ?) " +
            "ON CONFLICT(key) DO UPDATE SET value = excluded.value, updated_at = excluded.updated_at",
            key, value, Now());

    private static string NextDue(string current, string frequency)
    {
        var date = DateOnly.ParseExact(current, "yyyy-MM-dd", Inv);
        var next = frequency switch
        {
            "weekly" => date.AddDays(7),
            "quarterly" => date.AddMonths(3),
            "annual" => date.AddYears(1),
            _ => date.AddMonths(1),
        };
        return next.ToString("yyyy-MM-dd", Inv);
    }

    private static string RequirePeriodKey(string? value)
    {
        var text = (value ?? string.Empty).Trim();
        if (!DateOnly.TryParseExact(text + "-01", "yyyy-MM-dd", Inv,
                DateTimeStyles.None, out var month))
        {
            throw new ConfigurationRefusalException(422, "Depreciation · period invalid");
        }
        return month.ToString("yyyy-MM", Inv);
    }

    private static string PeriodEnd(string periodKey)
    {
        var month = DateOnly.ParseExact(periodKey + "-01", "yyyy-MM-dd", Inv);
        return month.AddMonths(1).AddDays(-1).ToString("yyyy-MM-dd", Inv);
    }

    private static string RequireDate(string? value, string refusal)
    {
        if (string.IsNullOrWhiteSpace(value)
            || !DateOnly.TryParseExact(value.Trim(), "yyyy-MM-dd", Inv,
                DateTimeStyles.None, out var date))
        {
            throw new ConfigurationRefusalException(422, refusal);
        }
        return date.ToString("yyyy-MM-dd", Inv);
    }

    private static string RequireText(string? value, string refusal, int maxLength)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            throw new ConfigurationRefusalException(422, refusal);
        }
        var trimmed = value.Trim();
        if (trimmed.Length > maxLength)
        {
            throw new ConfigurationRefusalException(422, refusal);
        }
        return trimmed;
    }

    private static long RoundMoney(decimal value)
        => (long)decimal.Round(value, 0, MidpointRounding.AwayFromZero);

    private string Now() => _clock().ToUniversalTime().ToString("O", Inv);

    private void EnsureReady() => TenantMigrations.ApplyPending(_db, _clock);

    private sealed record MoneyAccount(string Code, string Name, string Kind, string Currency);
}

public sealed class RecurringOccurrenceRecord
{
    public string TemplateNo { get; set; } = string.Empty;
    public string BusinessDate { get; set; } = string.Empty;
    public long AmountMinor { get; set; }
    public string BillDocNo { get; set; } = string.Empty;
    public string Evidence { get; set; } = string.Empty;
    public string CreatedBy { get; set; } = string.Empty;
    public string CreatedAt { get; set; } = string.Empty;
}
