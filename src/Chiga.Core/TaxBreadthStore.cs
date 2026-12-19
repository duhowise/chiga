using System.Globalization;
using System.Text.Json;

namespace Chiga.Core;

/// <summary>
/// Payroll PAYE and annual corporate income tax filings. PAYE is taken from
/// posted payroll runs for the period; corporate tax is computed from the
/// trial balance with an explicit caller-supplied rate and never a hardcoded
/// statutory rate. Filings are append-only snapshots: the first filing for a
/// period locks it, and the same period cannot be filed twice.
/// </summary>
public sealed class TaxBreadthStore
{
    public const string PayeKey = "tax_breadth.paye_filings";
    public const string CorporateKey = "tax_breadth.corporate_filings";
    public const string PayeSequenceKey = "tax_breadth.paye_sequence";
    public const string CorporateSequenceKey = "tax_breadth.corporate_sequence";

    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    private readonly ITenantSqlDatabase _db;
    private readonly Func<DateTimeOffset> _clock;

    public TaxBreadthStore(ITenantSqlDatabase db, Func<DateTimeOffset>? clock = null)
    {
        _db = db ?? throw new ArgumentNullException(nameof(db));
        _clock = clock ?? (() => DateTimeOffset.UtcNow);
    }

    public PayrollTaxReturnResponse GetPaye(string? period)
    {
        EnsureReady();
        var (periodKey, start, end) = ResolveMonth(period);
        var runs = new PayrollStore(_db, _clock).ListRuns().Items
            .Where(run => string.CompareOrdinal(run.BusinessDate, start) >= 0
                && string.CompareOrdinal(run.BusinessDate, end) <= 0)
            .ToList();
        var filing = ReadPayeFilings().FirstOrDefault(item =>
            string.Equals(item.PeriodKey, periodKey, StringComparison.OrdinalIgnoreCase));
        return new PayrollTaxReturnResponse(
            periodKey,
            start,
            end,
            runs.Sum(run => run.GrossMinor),
            runs.Sum(run => run.TaxWithheldMinor),
            runs.Sum(run => run.DeductionMinor),
            runs.Sum(run => run.EmployerCostMinor),
            runs.Count,
            filing is not null,
            filing?.FilingNo,
            filing?.FiledBy,
            filing?.FiledAt);
    }

    public PayrollTaxFilingResponse FilePaye(string? period, string? actor)
    {
        EnsureReady();
        var periodKey = ResolveMonth(period).Key;
        var actorName = RequireText(actor, "Payroll tax · actor required", 160);
        var filings = ReadPayeFilings();
        if (filings.Any(item =>
                string.Equals(item.PeriodKey, periodKey, StringComparison.OrdinalIgnoreCase)))
        {
            throw new ConfigurationRefusalException(409, "Payroll tax · already filed");
        }
        var computed = GetPaye(periodKey);
        if (computed.RunCount == 0)
        {
            throw new ConfigurationRefusalException(422, "Payroll tax · no payroll runs");
        }
        var number = NextNumber(PayeSequenceKey);
        var record = new PayrollTaxFilingRecord
        {
            FilingNo = $"PAYE-{number:D4}",
            PeriodKey = periodKey,
            GrossMinor = computed.GrossMinor,
            TaxWithheldMinor = computed.TaxWithheldMinor,
            DeductionMinor = computed.DeductionMinor,
            EmployerCostMinor = computed.EmployerCostMinor,
            RunCount = computed.RunCount,
            FiledBy = actorName,
            FiledAt = Now(),
        };
        filings.Add(record);
        PutMeta(PayeKey, JsonSerializer.Serialize(
            filings, TaxBreadthJsonContext.Default.ListPayrollTaxFilingRecord));
        return new PayrollTaxFilingResponse(
            record.FilingNo, record.PeriodKey, record.GrossMinor, record.TaxWithheldMinor,
            record.FiledBy, record.FiledAt);
    }

    public CorporateTaxReturnResponse GetCorporate(string? year, int? taxRateBps)
    {
        EnsureReady();
        var yearText = ResolveYear(year);
        var trial = new ReportingStore(_db, _clock).GetTrialBalance($"{yearText}-12-31", null);
        var balances = trial.Rows.ToDictionary(row => row.Code, row => row.ClosingMinor);
        long Balance(string code) => balances.TryGetValue(code, out var value) ? value : 0;
        var revenue = -(Balance("40" + "00") + Balance("43" + "00"));
        var expenses = 0L;
        foreach (var row in trial.Rows)
        {
            if (row.Code.StartsWith("50", StringComparison.Ordinal)
                || row.Code.StartsWith("51", StringComparison.Ordinal)
                || row.Code.StartsWith("52", StringComparison.Ordinal)
                || row.Code.StartsWith("53", StringComparison.Ordinal)
                || row.Code.StartsWith("56", StringComparison.Ordinal)
                || row.Code.StartsWith("57", StringComparison.Ordinal))
            {
                expenses += row.ClosingMinor;
            }
        }
        var taxable = revenue - expenses;
        var filing = ReadCorporateFilings().FirstOrDefault(item =>
            string.Equals(item.Year, yearText, StringComparison.OrdinalIgnoreCase));
        var rate = filing?.TaxRateBps ?? taxRateBps ?? 0;
        if (filing is null && (rate < 0 || rate > 10000))
        {
            throw new ConfigurationRefusalException(422, "Corporate tax · rate invalid");
        }
        var tax = taxable > 0 ? RoundMoney((decimal)taxable * rate / 10000m) : 0;
        if (filing is not null)
        {
            revenue = filing.RevenueMinor;
            expenses = filing.ExpensesMinor;
            taxable = filing.TaxableProfitMinor;
            tax = filing.TaxMinor;
        }
        return new CorporateTaxReturnResponse(
            yearText,
            $"{yearText}-01-01",
            $"{yearText}-12-31",
            revenue,
            expenses,
            taxable,
            rate,
            tax,
            $"{rate / 100m:0.##}%",
            filing is not null,
            filing?.FilingNo,
            filing?.FiledBy,
            filing?.FiledAt,
            filing?.Note);
    }

    public CorporateTaxFilingResponse FileCorporate(
        CorporateTaxFilingRequest? request, string? actor)
    {
        EnsureReady();
        if (request is null)
        {
            throw new ConfigurationRefusalException(400, "Corporate tax · unreadable");
        }
        var actorName = RequireText(actor, "Corporate tax · actor required", 160);
        var year = ResolveYear(request.Year);
        var rate = request.TaxRateBps ?? 0;
        if (rate < 0 || rate > 10000)
        {
            throw new ConfigurationRefusalException(422, "Corporate tax · rate invalid");
        }
        var filings = ReadCorporateFilings();
        if (filings.Any(item =>
                string.Equals(item.Year, year, StringComparison.OrdinalIgnoreCase)))
        {
            throw new ConfigurationRefusalException(409, "Corporate tax · already filed");
        }
        var computed = GetCorporate(year, rate);
        var number = NextNumber(CorporateSequenceKey);
        var note = string.IsNullOrWhiteSpace(request.Note) ? null : request.Note.Trim();
        var record = new CorporateTaxFilingRecord
        {
            FilingNo = $"CIT-{number:D4}",
            Year = year,
            RevenueMinor = computed.RevenueMinor,
            ExpensesMinor = computed.ExpensesMinor,
            TaxableProfitMinor = computed.TaxableProfitMinor,
            TaxRateBps = rate,
            TaxMinor = computed.TaxMinor,
            Note = note,
            FiledBy = actorName,
            FiledAt = Now(),
        };
        filings.Add(record);
        PutMeta(CorporateKey, JsonSerializer.Serialize(
            filings, TaxBreadthJsonContext.Default.ListCorporateTaxFilingRecord));
        return new CorporateTaxFilingResponse(
            record.FilingNo,
            record.Year,
            record.RevenueMinor,
            record.ExpensesMinor,
            record.TaxableProfitMinor,
            record.TaxRateBps,
            record.TaxMinor,
            record.FiledBy,
            record.FiledAt,
            record.Note);
    }

    public TaxBreadthFilingListResponse ListFilings()
        => new(
            ReadPayeFilings().Select(item => new PayrollTaxFilingResponse(
                item.FilingNo, item.PeriodKey, item.GrossMinor, item.TaxWithheldMinor,
                item.FiledBy, item.FiledAt)).ToList(),
            ReadCorporateFilings().Select(item => new CorporateTaxFilingResponse(
                item.FilingNo, item.Year, item.RevenueMinor, item.ExpensesMinor,
                item.TaxableProfitMinor, item.TaxRateBps, item.TaxMinor, item.FiledBy,
                item.FiledAt, item.Note)).ToList());

    private List<PayrollTaxFilingRecord> ReadPayeFilings() => ReadList(
        PayeKey, TaxBreadthJsonContext.Default.ListPayrollTaxFilingRecord)
        ?? new List<PayrollTaxFilingRecord>();

    private List<CorporateTaxFilingRecord> ReadCorporateFilings() => ReadList(
        CorporateKey, TaxBreadthJsonContext.Default.ListCorporateTaxFilingRecord)
        ?? new List<CorporateTaxFilingRecord>();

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

    private static (string Key, string Start, string End) ResolveMonth(string? period)
    {
        var text = (period ?? string.Empty).Trim();
        if (!DateOnly.TryParseExact(text + "-01", "yyyy-MM-dd", Inv,
                DateTimeStyles.None, out var month))
        {
            throw new ConfigurationRefusalException(422, "Payroll tax · period invalid");
        }
        var key = month.ToString("yyyy-MM", Inv);
        var start = month.ToString("yyyy-MM-01", Inv);
        var end = month.AddMonths(1).AddDays(-1).ToString("yyyy-MM-dd", Inv);
        return (key, start, end);
    }

    private static string ResolveYear(string? year)
    {
        var text = (year ?? string.Empty).Trim();
        if (text.Length != 4 || !int.TryParse(text, NumberStyles.Integer, Inv, out var parsed)
            || parsed < 2000 || parsed > 2200)
        {
            throw new ConfigurationRefusalException(422, "Corporate tax · year invalid");
        }
        return text;
    }

    private int NextNumber(string key)
    {
        var rows = _db.Exec("SELECT value FROM tenant_meta WHERE key = ?", key).Rows;
        var current = rows.Count == 0 || !int.TryParse(rows[0].GetString("value"),
            NumberStyles.Integer, Inv, out var parsed)
            ? 0
            : parsed;
        var next = current + 1;
        PutMeta(key, next.ToString(Inv));
        return next;
    }

    private void PutMeta(string key, string value)
        => _db.Exec(
            "INSERT INTO tenant_meta(key, value, updated_at) VALUES (?, ?, ?) " +
            "ON CONFLICT(key) DO UPDATE SET value = excluded.value, updated_at = excluded.updated_at",
            key, value, Now());

    private static string RequireText(string? value, string refusal, int maxLength)
    {
        if (string.IsNullOrWhiteSpace(value) || value.Trim().Length > maxLength)
        {
            throw new ConfigurationRefusalException(422, refusal);
        }
        return value.Trim();
    }

    private static long RoundMoney(decimal value)
        => (long)decimal.Round(value, 0, MidpointRounding.AwayFromZero);

    private string Now() => _clock().ToUniversalTime().ToString("O", Inv);

    private void EnsureReady() => TenantMigrations.ApplyPending(_db, _clock);
}
