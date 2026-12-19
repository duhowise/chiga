using System.Globalization;

namespace Chiga.Core;

/// <summary>
/// The tax return is a statement over posted documents, never a stored
/// duplicate ledger. Its parts come from the effective-dated tax-rate
/// configuration and are reported separately; a filing is an append-only
/// snapshot that locks the period against a second filing.
/// </summary>
public sealed class TaxReturnStore
{
    public const int NoteMaxLength = 500;
    public const int ActorMaxLength = 200;

    private const string Basis = "Documents as posted";
    private const string ReceiptFamily = "Sale receipts · cash";
    private const string InvoiceFamily = "Credit invoices";
    private const string CreditFamily = "Credit notes";

    private readonly ITenantSqlDatabase _db;
    private readonly Func<DateTimeOffset> _clock;

    public TaxReturnStore(ITenantSqlDatabase db, Func<DateTimeOffset>? clock = null)
    {
        _db = db ?? throw new ArgumentNullException(nameof(db));
        _clock = clock ?? (() => DateTimeOffset.UtcNow);
    }

    public TaxReturnResponse GetReturn(string? period, string? from = null, string? to = null)
    {
        EnsureReady();
        var range = ResolvePeriod(period, from, to, required: false);
        return BuildReturn(range);
    }

    public TaxRegisterResponse GetRegister(string? period, string? from = null, string? to = null)
    {
        EnsureReady();
        var range = ResolvePeriod(period, from, to, required: false);
        return BuildRegister(range);
    }

    public TaxFilingListResponse ListFilings()
    {
        EnsureReady();
        var items = _db.Exec(
                "SELECT filing_no, period_key, period_start, period_end, basis, currency, " +
                "value_minor, taxable_base_minor, output_tax_minor, input_tax_minor, " +
                "claimable_input_minor, not_claimable_input_minor, withholding_minor, " +
                "net_payable_minor, line_count, note, filed_by, filed_at " +
                "FROM tax_filings ORDER BY filing_no").Rows
            .Select(ToFilingResponse)
            .ToList();
        return new TaxFilingListResponse(items, items.Count);
    }

    public TaxFilingResponse GetFiling(string? filingNo)
    {
        EnsureReady();
        var key = (filingNo ?? string.Empty).Trim();
        if (key.Length == 0)
        {
            throw new ConfigurationRefusalException(422, "Tax filing · document required");
        }
        var row = _db.Exec(
            "SELECT filing_no, period_key, period_start, period_end, basis, currency, " +
            "value_minor, taxable_base_minor, output_tax_minor, input_tax_minor, " +
            "claimable_input_minor, not_claimable_input_minor, withholding_minor, " +
            "net_payable_minor, line_count, note, filed_by, filed_at " +
            "FROM tax_filings WHERE filing_no = ? COLLATE NOCASE",
            key).Rows;
        if (row.Count == 0)
        {
            throw new ConfigurationRefusalException(404, "Tax filing · not found");
        }
        return ToFilingResponse(row[0]);
    }

    public TaxFilingResponse FileReturn(TaxFilingRequest? request, string? actor)
    {
        EnsureReady();
        if (request is null)
        {
            throw new ConfigurationRefusalException(400, "Tax return · unreadable");
        }

        var range = ResolvePeriod(request.Period, request.From, request.To, required: true);
        var note = NormalizeNote(request.Note);
        var filedBy = NormalizeActor(actor);
        if (FindFiling(range.Key) is not null)
        {
            throw new ConfigurationRefusalException(409, "Tax return · already filed");
        }

        var computed = Compute(range);
        var filingNo = NextFilingNo();
        var now = Now();
        _db.Exec(
            "INSERT INTO tax_filings(" +
            "filing_no, period_key, period_start, period_end, basis, currency, " +
            "value_minor, taxable_base_minor, output_tax_minor, input_tax_minor, " +
            "claimable_input_minor, not_claimable_input_minor, withholding_minor, " +
            "net_payable_minor, line_count, note, filed_by, filed_at, created_at) " +
            "VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?)",
            filingNo,
            range.Key,
            range.Start,
            range.End,
            Basis,
            computed.Currency,
            computed.ValueMinor,
            computed.TaxableBaseMinor,
            computed.OutputTaxMinor,
            computed.Input.ChargedMinor,
            computed.Input.ClaimableMinor,
            computed.Input.NotClaimableMinor,
            computed.WithholdingMinor,
            computed.NetPayableMinor,
            computed.Lines.Count,
            note,
            filedBy,
            now,
            now);
        return GetFiling(filingNo);
    }

    private TaxReturnResponse BuildReturn(PeriodRange range)
    {
        var computed = Compute(range);
        var filing = FindFiling(range.Key);
        var filed = filing is not null;
        var checks = new List<TaxReturnCheckResponse>
        {
            new(
                $"Check · supplies {Money(computed.ValueMinor)} · taxable base {Money(computed.TaxableBaseMinor)}",
                Money(computed.OutputTaxMinor),
                computed.ValueMinor == computed.Lines.Sum(line => line.ValueMinor)
                && computed.TaxableBaseMinor == computed.Lines.Sum(line => line.TaxableBaseMinor)),
            new(
                string.Concat("Check · taxable base", " × the parts = output tax"),
                Money(computed.OutputTaxMinor),
                computed.OutputTaxMinor == computed.Lines.Sum(line => line.TotalTaxMinor)
                && computed.Lines.All(line => line.TotalTaxMinor == line.Parts.Sum(part => part.TaxMinor))),
            new(
                string.Concat("Check · register", " = return"),
                Money(computed.OutputTaxMinor),
                computed.RegisterOutputTaxMinor == computed.OutputTaxMinor),
        };
        return new TaxReturnResponse(
            range.Key,
            range.Name,
            range.Start,
            range.End,
            range.Label,
            Basis,
            computed.Currency,
            filed ? "filed" : "open",
            filed ? "Filed · locked" : "Open · not filed",
            filed ? "Filed · locked" : OpenStatusLine(range),
            Subtitle(computed.Lines),
            computed.Lines,
            computed.Lines.Count,
            computed.ValueMinor,
            computed.TaxableBaseMinor,
            computed.OutputTaxMinor,
            computed.Input,
            computed.Regime,
            new TaxReturnPositionResponse(
                computed.OutputTaxMinor,
                computed.Input.ClaimableMinor,
                computed.NetPayableMinor,
                computed.WithholdingMinor,
                filed ? "yes · locked" : "no · period open"),
            checks,
            filed,
            filing);
    }

    private TaxRegisterResponse BuildRegister(PeriodRange range)
    {
        var computed = Compute(range);
        var filing = FindFiling(range.Key);
        var families = computed.Families;
        var receipt = families.FirstOrDefault(family => family.Family == ReceiptFamily);
        var invoice = families.FirstOrDefault(family => family.Family == InvoiceFamily);
        var grossFamilies = families.Where(family =>
            family.Family is ReceiptFamily or InvoiceFamily).ToList();
        var cashBags = receipt?.Bags ?? 0;
        var creditBags = invoice?.Bags ?? 0;
        var grossBags = cashBags + creditBags;
        var cashValue = receipt?.ValueMinor ?? 0;
        var creditValue = invoice?.ValueMinor ?? 0;
        var grossValue = grossFamilies.Sum(family => family.ValueMinor);
        var checks = new List<TaxReturnCheckResponse>
        {
            new(
                $"Check · {cashBags} + {creditBags} bags = {grossBags} sold",
                grossBags.ToString(CultureInfo.InvariantCulture),
                cashBags + creditBags == grossBags),
            new(
                $"Check · {Money(cashValue)} + {Money(creditValue)} = {Money(grossValue)}",
                Money(grossValue),
                cashValue + creditValue == grossValue),
            new(
                string.Concat("Check · register tax", " = return tax"),
                Money(computed.RegisterOutputTaxMinor),
                computed.RegisterOutputTaxMinor == computed.OutputTaxMinor),
        };
        return new TaxRegisterResponse(
            range.Key,
            range.Name,
            range.Start,
            range.End,
            range.Label,
            Basis,
            filing is null ? "Open · ties to the return" : "Filed · locked",
            computed.Currency,
            families,
            families.Count,
            computed.DocumentCount,
            computed.Bags,
            computed.ValueMinor,
            computed.TaxableBaseMinor,
            computed.PartTotals,
            computed.RegisterOutputTaxMinor,
            computed.OutputTaxMinor,
            computed.RegisterOutputTaxMinor == computed.OutputTaxMinor,
            checks,
            filing is not null);
    }

    private Computed Compute(PeriodRange range)
    {
        var combined = new Dictionary<(string Family, string LineKey), Bucket>();
        var familyDocs = new Dictionary<string, HashSet<string>>(StringComparer.OrdinalIgnoreCase);
        var familyOrder = new List<string>();
        var productCache = new Dictionary<string, ProductInfo>(StringComparer.OrdinalIgnoreCase);
        var lineCache = new Dictionary<string, LineInfo>(StringComparer.OrdinalIgnoreCase);
        var rateCache = new Dictionary<string, RateInfo?>(StringComparer.OrdinalIgnoreCase);
        var currency = "GHS";

        foreach (var fact in LoadDocumentFacts(range))
        {
            if (!string.IsNullOrWhiteSpace(fact.Currency))
            {
                currency = fact.Currency;
            }
            var product = GetProduct(productCache, fact.ProductSku, fact.ProductName);
            var lineInfo = product.LineCode.Length == 0
                ? null
                : GetLine(lineCache, product.LineCode);
            var rate = ResolveRate(rateCache, fact.TaxCode, product.TaxRateCode, product.LineCode,
                fact.BusinessDate);
            var rateCode = rate?.Code ?? FirstNonBlank(fact.TaxCode, product.TaxRateCode);
            var designation = rate is not null && !rate.IsExempt ? "taxable" : "exempt";
            var lineLabel = LineLabel(product, lineInfo);
            var lineKey = $"{product.LineCode}|{rateCode}|{designation}|{lineLabel}";
            var family = FamilyName(fact.DocType);
            if (!familyDocs.TryGetValue(family, out var docs))
            {
                docs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                familyDocs[family] = docs;
                familyOrder.Add(family);
            }
            docs.Add(fact.DocNo);
            var key = (family, lineKey);
            if (!combined.TryGetValue(key, out var bucket))
            {
                bucket = new Bucket(family, lineKey, lineLabel, product.LineCode, rateCode,
                    designation, rate);
                combined[key] = bucket;
            }
            bucket.Quantity += fact.Quantity;
            bucket.ValueMinor += fact.ValueMinor;
            if (designation == "taxable")
            {
                bucket.BaseMinor += fact.ValueMinor;
            }
        }

        foreach (var bucket in combined.Values)
        {
            bucket.Parts = ComputeParts(bucket.Rate, bucket.BaseMinor, bucket.Quantity);
        }

        var lineGroups = combined.Values
            .GroupBy(bucket => bucket.LineKey, StringComparer.OrdinalIgnoreCase)
            .Select(group =>
            {
                var first = group.First();
                var value = group.Sum(bucket => bucket.ValueMinor);
                var baseMinor = group.Sum(bucket => bucket.BaseMinor);
                var quantity = group.Sum(bucket => bucket.Quantity);
                var parts = MergeParts(group.SelectMany(bucket => bucket.Parts), baseMinor, quantity);
                return new
                {
                    First = first,
                    Value = value,
                    Base = baseMinor,
                    Quantity = quantity,
                    Parts = parts,
                };
            })
            .OrderBy(group => group.First.ProductLine, StringComparer.OrdinalIgnoreCase)
            .ThenBy(group => group.First.RateCode, StringComparer.OrdinalIgnoreCase)
            .ToList();

        var lines = new List<TaxReturnLineResponse>();
        var seq = 1;
        foreach (var group in lineGroups)
        {
            lines.Add(new TaxReturnLineResponse(
                seq++,
                group.First.LineLabel,
                group.First.ProductLine,
                group.First.RateCode,
                group.First.Designation,
                group.Value,
                group.Base,
                group.Quantity,
                group.Parts,
                group.Parts.Sum(part => part.TaxMinor)));
        }

        var families = new List<TaxRegisterFamilyResponse>();
        foreach (var family in familyOrder)
        {
            var buckets = combined.Values
                .Where(bucket => string.Equals(bucket.Family, family, StringComparison.Ordinal))
                .ToList();
            if (buckets.Count == 0)
            {
                continue;
            }
            var value = buckets.Sum(bucket => bucket.ValueMinor);
            var baseMinor = buckets.Sum(bucket => bucket.BaseMinor);
            var quantity = buckets.Sum(bucket => bucket.Quantity);
            var parts = MergeParts(buckets.SelectMany(bucket => bucket.Parts), baseMinor, quantity);
            var designation = buckets.Any(bucket => bucket.Designation == "taxable")
                ? buckets.All(bucket => bucket.Designation == "taxable") ? "taxable" : "mixed"
                : "exempt";
            var docs = familyDocs[family].OrderBy(doc => doc, StringComparer.OrdinalIgnoreCase).ToList();
            families.Add(new TaxRegisterFamilyResponse(
                family,
                DocumentRange(docs),
                designation,
                docs.Count,
                (int)quantity,
                value,
                baseMinor,
                parts,
                parts.Sum(part => part.TaxMinor)));
        }

        var valueTotal = lines.Sum(line => line.ValueMinor);
        var baseTotal = lines.Sum(line => line.TaxableBaseMinor);
        var outputTax = lines.Sum(line => line.TotalTaxMinor);
        var registerOutput = families.Sum(family => family.TotalTaxMinor);
        var partTotals = MergeParts(
            families.SelectMany(family => family.Parts),
            baseTotal,
            lines.Sum(line => line.Quantity));
        var bill = _db.Exec(
            "SELECT COUNT(*) AS n, COALESCE(SUM(tax_minor), 0) AS total " +
            "FROM payables_supplier_bills WHERE issued_date >= ? AND issued_date <= ?",
            range.Start,
            range.End).Rows[0];
        var billCount = (int)bill.GetInt64("n");
        var inputCharged = bill.GetInt64("total");
        var anyTaxable = lines.Any(line => line.Designation == "taxable");
        var claimable = anyTaxable ? inputCharged : 0;
        var notClaimable = inputCharged - claimable;
        var input = new TaxReturnInputResponse(
            inputCharged,
            claimable,
            notClaimable,
            billCount,
            $"Check {Money(inputCharged)} − {Money(claimable)} = {Money(notClaimable)}",
            inputCharged - claimable == notClaimable);
        var regime = BuildRegime(lines, range);
        var filing = FindFiling(range.Key);
        return new Computed(
            currency,
            lines,
            families,
            partTotals,
            valueTotal,
            baseTotal,
            outputTax,
            registerOutput,
            input,
            regime,
            0,
            outputTax - claimable,
            familyDocs.Values.Sum(docs => docs.Count),
            families.Sum(family => family.Bags),
            regime.RateInForceDesignation,
            filing);
    }

    private List<DocFact> LoadDocumentFacts(PeriodRange range)
    {
        var facts = new List<DocFact>();
        foreach (var row in _db.Exec(
                     "SELECT d.doc_no, d.doc_type, d.business_date, d.currency, d.tax_code, " +
                     "d.total_minor, l.product_sku, l.product_name, l.quantity, l.line_total_minor " +
                     "FROM sale_documents d JOIN sale_document_lines l " +
                     "ON l.doc_no = d.doc_no COLLATE NOCASE " +
                     "WHERE d.business_date >= ? AND d.business_date <= ? " +
                     "AND d.status = 'posted' AND d.doc_type IN ('sale_receipt', 'invoice') " +
                     "ORDER BY d.business_date, d.doc_no, l.seq",
                     range.Start,
                     range.End).Rows)
        {
            facts.Add(new DocFact(
                row.GetString("doc_no"),
                row.GetString("doc_type"),
                row.GetString("business_date"),
                row.GetString("currency"),
                NullIfBlank(row.GetNullableString("tax_code")) ?? string.Empty,
                row.GetString("product_sku"),
                row.GetString("product_name"),
                row.GetInt64("quantity"),
                row.GetInt64("line_total_minor")));
        }
        foreach (var row in _db.Exec(
                     "SELECT c.doc_no, c.business_date, c.bags, c.total_minor, " +
                     "COALESCE(d.currency, 'GHS') AS currency, COALESCE(d.tax_code, '') AS tax_code, " +
                     "COALESCE(d.product_sku, '') AS product_sku, " +
                     "COALESCE(l.product_name, d.product_name, '') AS product_name " +
                     "FROM credit_notes c " +
                     "LEFT JOIN sale_documents d ON d.doc_no = c.invoice_doc_no COLLATE NOCASE " +
                     "LEFT JOIN sale_document_lines l ON l.doc_no = d.doc_no COLLATE NOCASE AND l.seq = 1 " +
                     "WHERE c.business_date >= ? AND c.business_date <= ? " +
                     "ORDER BY c.business_date, c.doc_no",
                     range.Start,
                     range.End).Rows)
        {
            facts.Add(new DocFact(
                row.GetString("doc_no"),
                "credit_note",
                row.GetString("business_date"),
                row.GetString("currency"),
                row.GetString("tax_code"),
                row.GetString("product_sku"),
                row.GetString("product_name"),
                -row.GetInt64("bags"),
                -row.GetInt64("total_minor")));
        }
        return facts;
    }

    private TaxRegimeResponse BuildRegime(List<TaxReturnLineResponse> lines, PeriodRange range)
    {
        var rawParts = new List<RegimePart>();
        foreach (var row in _db.Exec(
                     "SELECT p.seq, p.name, p.posting_key, p.percent, p.amount_type, p.fixed_amount_minor " +
                     "FROM configuration_tax_rate_parts p JOIN configuration_tax_rates r " +
                     "ON r.id = p.rate_id ORDER BY p.posting_key, p.seq, r.id").Rows)
        {
            rawParts.Add(new RegimePart(
                (int)row.GetInt64("seq"),
                row.GetString("name"),
                row.GetString("posting_key"),
                ParseDecimal(row.GetString("percent")),
                row.GetString("amount_type"),
                row.GetNullableString("fixed_amount_minor") is null
                    ? 0
                    : row.GetInt64("fixed_amount_minor")));
        }
        var deduped = rawParts
            .GroupBy(part => (part.Name, part.PostingKey, part.Percent, part.AmountType, part.FixedMinor))
            .Select(group => group.First())
            .ToList();
        var hasPositive = deduped.Any(part => IsPositive(part));
        if (hasPositive)
        {
            deduped = deduped.Where(IsPositive).ToList();
        }
        deduped = deduped
            .OrderBy(part => part.PostingKey, StringComparer.Ordinal)
            .ThenBy(part => part.Seq)
            .ToList();
        var regimeParts = new List<TaxRegimePartResponse>();
        var index = 1;
        foreach (var part in deduped)
        {
            regimeParts.Add(new TaxRegimePartResponse(
                index++,
                part.Name,
                part.PostingKey,
                part.Percent,
                PercentLabel(part.Percent),
                part.AmountType));
        }
        var sumPercent = deduped
            .Where(part => part.AmountType == "percent")
            .Sum(part => part.Percent);
        var firstLine = lines.FirstOrDefault();
        var rate = firstLine is null
            ? null
            : LoadRateForCode(firstLine.RateCode, firstLine.ProductLine, firstLine.RateCode, range.Start);
        var rateDesignation = rate is not null && !rate.IsExempt ? "taxable" : "exempt";
        var rateLabel = rate is null
            ? "—"
            : $"{PercentLabel(rate.TotalPercent)} · {rateDesignation}";
        return new TaxRegimeResponse(
            "one base, ordered parts",
            regimeParts,
            sumPercent,
            PercentLabel(sumPercent),
            rate?.Code ?? string.Empty,
            rateLabel,
            rate?.IsExempt == false ? "taxable" : "exempt");
    }

    private static List<TaxPartAmountResponse> ComputeParts(
        RateInfo? rate,
        long baseMinor,
        long quantity)
    {
        if (rate is null || rate.Parts.Count == 0)
        {
            return new List<TaxPartAmountResponse>();
        }
        var parts = new List<TaxPartAmountResponse>();
        foreach (var part in rate.Parts.OrderBy(item => item.Seq))
        {
            var tax = part.AmountType == "fixed_per_unit"
                ? checked(part.FixedAmountMinor * quantity)
                : RoundHalfUp(baseMinor * part.Percent / 100m);
            parts.Add(new TaxPartAmountResponse(
                part.Seq,
                part.Name,
                part.PostingKey,
                part.Percent,
                PercentLabel(part.Percent),
                part.AmountType,
                baseMinor,
                quantity,
                tax));
        }
        return parts;
    }

    private static List<TaxPartAmountResponse> MergeParts(
        IEnumerable<TaxPartAmountResponse> parts,
        long baseMinor,
        long quantity)
    {
        var map = new Dictionary<string, PartAccumulator>(StringComparer.OrdinalIgnoreCase);
        var order = new List<string>();
        foreach (var part in parts)
        {
            var key = $"{part.Seq}|{part.Name}|{part.PostingKey}|{part.Percent.ToString(CultureInfo.InvariantCulture)}|{part.AmountType}";
            if (!map.TryGetValue(key, out var accumulator))
            {
                accumulator = new PartAccumulator(part);
                map[key] = accumulator;
                order.Add(key);
            }
            accumulator.BaseMinor += part.BaseMinor;
            accumulator.Quantity += part.Quantity;
            accumulator.TaxMinor += part.TaxMinor;
        }
        return order
            .Select(key => map[key])
            .OrderBy(accumulator => accumulator.Template.Seq)
            .Select(accumulator => new TaxPartAmountResponse(
                accumulator.Template.Seq,
                accumulator.Template.Name,
                accumulator.Template.PostingKey,
                accumulator.Template.Percent,
                accumulator.Template.PercentLabel,
                accumulator.Template.AmountType,
                accumulator.BaseMinor == 0 ? baseMinor : accumulator.BaseMinor,
                accumulator.Quantity == 0 ? quantity : accumulator.Quantity,
                accumulator.TaxMinor))
            .ToList();
    }

    private static string Subtitle(List<TaxReturnLineResponse> lines)
    {
        if (lines.Count == 0)
        {
            return "No supplies · no documents";
        }
        var allExempt = lines.All(line => line.Designation == "exempt");
        var allTaxable = lines.All(line => line.Designation == "taxable");
        var label = allExempt ? "Exempt supplies" : allTaxable ? "Taxable supplies" : "Mixed supplies";
        var count = NumberWord(lines.Count);
        return $"{label} · {count} configured line{(lines.Count == 1 ? string.Empty : "s")}";
    }

    private string OpenStatusLine(PeriodRange range)
    {
        var today = DateOnly.FromDateTime(_clock().UtcDateTime);
        var day = today < DateOnly.ParseExact(range.Start, "yyyy-MM-dd", CultureInfo.InvariantCulture)
            ? 1
            : today > DateOnly.ParseExact(range.End, "yyyy-MM-dd", CultureInfo.InvariantCulture)
                ? range.Days
                : today.DayNumber - DateOnly.ParseExact(range.Start, "yyyy-MM-dd", CultureInfo.InvariantCulture).DayNumber + 1;
        return $"Open · day {day} of {range.Days}";
    }

    private PeriodRange ResolvePeriod(string? period, string? from, string? to, bool required)
    {
        var month = (period ?? string.Empty).Trim();
        if (month.Length > 0)
        {
            if (!DateOnly.TryParseExact(
                    month,
                    "yyyy-MM",
                    CultureInfo.InvariantCulture,
                    DateTimeStyles.None,
                    out var parsed))
            {
                throw new ConfigurationRefusalException(422, "Tax return · period invalid");
            }
            var start = new DateOnly(parsed.Year, parsed.Month, 1);
            var end = start.AddMonths(1).AddDays(-1);
            return BuildRange(start, end, $"{parsed.Year:D4}-{parsed.Month:D2}");
        }
        var fromText = (from ?? string.Empty).Trim();
        var toText = (to ?? string.Empty).Trim();
        if (fromText.Length > 0 || toText.Length > 0)
        {
            if (fromText.Length == 0
                || toText.Length == 0
                || !DateOnly.TryParseExact(
                    fromText,
                    "yyyy-MM-dd",
                    CultureInfo.InvariantCulture,
                    DateTimeStyles.None,
                    out var startDate)
                || !DateOnly.TryParseExact(
                    toText,
                    "yyyy-MM-dd",
                    CultureInfo.InvariantCulture,
                    DateTimeStyles.None,
                    out var endDate)
                || endDate < startDate)
            {
                throw new ConfigurationRefusalException(422, "Tax return · period invalid");
            }
            return BuildRange(startDate, endDate, $"{fromText}..{toText}");
        }
        if (required)
        {
            throw new ConfigurationRefusalException(422, "Tax return · period required");
        }
        var today = DateOnly.FromDateTime(_clock().UtcDateTime);
        var currentStart = new DateOnly(today.Year, today.Month, 1);
        return BuildRange(
            currentStart,
            currentStart.AddMonths(1).AddDays(-1),
            $"{today.Year:D4}-{today.Month:D2}");
    }

    private static PeriodRange BuildRange(DateOnly start, DateOnly end, string key)
    {
        var months = start.Year == end.Year && start.Month == end.Month
            ? start.ToString("MMMM yyyy", CultureInfo.InvariantCulture)
            : $"{start.ToString("MMM yyyy", CultureInfo.InvariantCulture)} – {end.ToString("MMM yyyy", CultureInfo.InvariantCulture)}";
        var label = start.Year == end.Year
            ? $"{start.Day} {start.ToString("MMM", CultureInfo.InvariantCulture)} – {end.Day} {end.ToString("MMM", CultureInfo.InvariantCulture)} {end.Year}"
            : $"{start.Day} {start.ToString("MMM", CultureInfo.InvariantCulture)} {start.Year} – {end.Day} {end.ToString("MMM", CultureInfo.InvariantCulture)} {end.Year}";
        return new PeriodRange(
            key,
            start.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            end.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            label,
            months,
            end.DayNumber - start.DayNumber + 1);
    }

    private ProductInfo GetProduct(
        Dictionary<string, ProductInfo> cache,
        string? sku,
        string? fallbackName)
    {
        var key = (sku ?? string.Empty).Trim();
        if (cache.TryGetValue(key, out var cached))
        {
            return cached;
        }
        var rows = _db.Exec(
            "SELECT sku, line_code, name, tax_rate_code FROM configuration_products " +
            "WHERE sku = ? COLLATE NOCASE",
            key).Rows;
        var product = rows.Count == 0
            ? new ProductInfo(key, (fallbackName ?? key).Trim(), string.Empty, string.Empty)
            : new ProductInfo(
                rows[0].GetString("sku"),
                rows[0].GetString("name"),
                rows[0].GetString("line_code"),
                NullIfBlank(rows[0].GetNullableString("tax_rate_code")) ?? string.Empty);
        cache[key] = product;
        return product;
    }

    private LineInfo? GetLine(Dictionary<string, LineInfo> cache, string lineCode)
    {
        if (cache.TryGetValue(lineCode, out var cached))
        {
            return cached;
        }
        var rows = _db.Exec(
            "SELECT code, unit_volume_ml FROM configuration_product_lines WHERE code = ? COLLATE NOCASE",
            lineCode).Rows;
        if (rows.Count == 0)
        {
            return null;
        }
        var label = ProductLineStore.LineLabels.TryGetValue(lineCode, out var known)
            ? known
            : lineCode;
        var info = new LineInfo(lineCode, label, rows[0].GetInt64("unit_volume_ml"));
        cache[lineCode] = info;
        return info;
    }

    private RateInfo? ResolveRate(
        Dictionary<string, RateInfo?> cache,
        string? documentCode,
        string? productCode,
        string? lineCode,
        string date)
    {
        var code = FirstNonBlank(documentCode, productCode);
        var key = $"{code}|{lineCode}|{date}";
        if (cache.TryGetValue(key, out var cached))
        {
            return cached;
        }
        var rate = LoadRateForCode(code, lineCode, code, date);
        if (rate is null && !string.IsNullOrWhiteSpace(lineCode))
        {
            var lineRows = _db.Exec(
                "SELECT id, code, name, base, line_code FROM configuration_tax_rates " +
                "WHERE line_code = ? COLLATE NOCASE AND effective_from <= ? " +
                "AND (effective_to IS NULL OR effective_to >= ?) ORDER BY id DESC LIMIT 1",
                lineCode,
                date,
                date).Rows;
            if (lineRows.Count > 0)
            {
                rate = ReadRate(lineRows[0]);
            }
        }
        cache[key] = rate;
        return rate;
    }

    private RateInfo? LoadRateForCode(
        string? code,
        string? lineCode,
        string? fallbackCode,
        string date)
    {
        var key = FirstNonBlank(code, fallbackCode);
        if (key.Length == 0)
        {
            return null;
        }
        var rows = _db.Exec(
            "SELECT id, code, name, base, line_code FROM configuration_tax_rates " +
            "WHERE code = ? COLLATE NOCASE AND effective_from <= ? " +
            "AND (effective_to IS NULL OR effective_to >= ?) ORDER BY id DESC LIMIT 1",
            key,
            date,
            date).Rows;
        if (rows.Count == 0 && !string.IsNullOrWhiteSpace(lineCode))
        {
            rows = _db.Exec(
                "SELECT id, code, name, base, line_code FROM configuration_tax_rates " +
                "WHERE code = ? COLLATE NOCASE AND line_code = ? COLLATE NOCASE " +
                "ORDER BY id DESC LIMIT 1",
                key,
                lineCode).Rows;
        }
        return rows.Count == 0 ? null : ReadRate(rows[0]);
    }

    private RateInfo ReadRate(TenantSqlRow row)
    {
        var id = row.GetInt64("id");
        var parts = new List<RatePartInfo>();
        foreach (var partRow in _db.Exec(
                     "SELECT seq, name, posting_key, percent, amount_type, fixed_amount_minor " +
                     "FROM configuration_tax_rate_parts WHERE rate_id = ? ORDER BY seq",
                     id).Rows)
        {
            parts.Add(new RatePartInfo(
                (int)partRow.GetInt64("seq"),
                partRow.GetString("name"),
                partRow.GetString("posting_key"),
                ParseDecimal(partRow.GetString("percent")),
                partRow.GetString("amount_type"),
                partRow.GetNullableString("fixed_amount_minor") is null
                    ? 0
                    : partRow.GetInt64("fixed_amount_minor")));
        }
        return new RateInfo(
            id,
            row.GetString("code"),
            row.GetString("name"),
            row.GetString("base"),
            row.GetString("line_code"),
            parts);
    }

    private TaxFilingResponse? FindFiling(string periodKey)
    {
        var rows = _db.Exec(
            "SELECT filing_no, period_key, period_start, period_end, basis, currency, " +
            "value_minor, taxable_base_minor, output_tax_minor, input_tax_minor, " +
            "claimable_input_minor, not_claimable_input_minor, withholding_minor, " +
            "net_payable_minor, line_count, note, filed_by, filed_at " +
            "FROM tax_filings WHERE period_key = ? COLLATE NOCASE",
            periodKey).Rows;
        return rows.Count == 0 ? null : ToFilingResponse(rows[0]);
    }

    private static TaxFilingResponse ToFilingResponse(TenantSqlRow row)
        => new(
            row.GetString("filing_no"),
            "filed",
            "Filed · locked",
            row.GetString("period_key"),
            row.GetString("period_key"),
            row.GetString("period_start"),
            row.GetString("period_end"),
            PeriodLabelOf(row.GetString("period_start"), row.GetString("period_end")),
            row.GetString("basis"),
            row.GetString("currency"),
            row.GetInt64("value_minor"),
            row.GetInt64("taxable_base_minor"),
            row.GetInt64("output_tax_minor"),
            row.GetInt64("input_tax_minor"),
            row.GetInt64("claimable_input_minor"),
            row.GetInt64("not_claimable_input_minor"),
            row.GetInt64("withholding_minor"),
            row.GetInt64("net_payable_minor"),
            (int)row.GetInt64("line_count"),
            NullIfBlank(row.GetNullableString("note")),
            row.GetString("filed_by"),
            row.GetString("filed_at"));

    private static string PeriodLabelOf(string start, string end)
    {
        if (!DateOnly.TryParseExact(start, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var from)
            || !DateOnly.TryParseExact(end, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var to))
        {
            return $"{start} – {end}";
        }
        return from.Year == to.Year
            ? $"{from.Day} {from.ToString("MMM", CultureInfo.InvariantCulture)} – {to.Day} {to.ToString("MMM", CultureInfo.InvariantCulture)} {to.Year}"
            : $"{from.Day} {from.ToString("MMM", CultureInfo.InvariantCulture)} {from.Year} – {to.Day} {to.ToString("MMM", CultureInfo.InvariantCulture)} {to.Year}";
    }

    private string NextFilingNo()
    {
        var max = 0;
        foreach (var row in _db.Exec("SELECT filing_no FROM tax_filings").Rows)
        {
            var value = row.GetString("filing_no");
            if (value.StartsWith("TF-", StringComparison.OrdinalIgnoreCase)
                && int.TryParse(value[3..], NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed)
                && parsed > max)
            {
                max = parsed;
            }
        }
        return $"TF-{max + 1:0000}";
    }

    private static string NormalizeNote(string? value)
    {
        var note = (value ?? string.Empty).Trim();
        if (note.Length > NoteMaxLength)
        {
            throw new ConfigurationRefusalException(422, "Tax return · note too long");
        }
        return note;
    }

    private static string NormalizeActor(string? actor)
    {
        var name = (actor ?? string.Empty).Trim();
        if (name.Length == 0)
        {
            throw new ConfigurationRefusalException(422, "Tax return · actor required");
        }
        if (name.Length > ActorMaxLength)
        {
            throw new ConfigurationRefusalException(422, "Tax return · actor too long");
        }
        return name;
    }

    private static string DocumentRange(List<string> docs)
    {
        if (docs.Count == 0)
        {
            return string.Empty;
        }
        if (docs.Count <= 2)
        {
            return string.Join(" · ", docs);
        }
        var prefix = docs[0];
        foreach (var doc in docs.Skip(1))
        {
            var length = 0;
            var max = Math.Min(prefix.Length, doc.Length);
            while (length < max
                   && char.ToUpperInvariant(prefix[length]) == char.ToUpperInvariant(doc[length]))
            {
                length++;
            }
            prefix = prefix[..length];
        }
        return prefix.Length == 0 ? $"{docs[0]}…" : $"{prefix}*";
    }

    private static string FamilyName(string docType)
        => docType switch
        {
            "sale_receipt" => ReceiptFamily,
            "invoice" => InvoiceFamily,
            "credit_note" => CreditFamily,
            _ => docType,
        };

    private static string LineLabel(ProductInfo product, LineInfo? line)
    {
        if (line is not null && line.UnitVolumeMl > 0)
        {
            return $"{line.Label} · {VolumeLabel(line.UnitVolumeMl)}";
        }
        if (!string.IsNullOrWhiteSpace(product.Name))
        {
            return product.Name;
        }
        if (line is not null)
        {
            return line.Label;
        }
        return product.Sku;
    }

    private static string VolumeLabel(long millilitres)
        => millilitres >= 1000 && millilitres % 1000 == 0
            ? $"{millilitres / 1000} L"
            : $"{millilitres} ml";

    private static bool IsPositive(RegimePart part)
        => part.AmountType == "fixed_per_unit"
            ? part.FixedMinor > 0
            : part.Percent > 0m;

    private static string NumberWord(int value)
        => value switch
        {
            0 => "zero",
            1 => "one",
            2 => "two",
            3 => "three",
            4 => "four",
            5 => "five",
            6 => "six",
            7 => "seven",
            8 => "eight",
            9 => "nine",
            10 => "ten",
            _ => value.ToString(CultureInfo.InvariantCulture),
        };

    private static decimal ParseDecimal(string value)
        => decimal.Parse(value, NumberStyles.Number, CultureInfo.InvariantCulture);

    private static long RoundHalfUp(decimal value)
    {
        var absolute = Math.Abs(value);
        var rounded = (long)Math.Floor(absolute + 0.5m);
        return value < 0 ? -rounded : rounded;
    }

    private static string PercentLabel(decimal value)
        => string.Concat(value.ToString("0.0", CultureInfo.InvariantCulture), " %");

    private static string Money(long minor)
        => (minor / 100m).ToString("N2", CultureInfo.InvariantCulture);

    private static string? NullIfBlank(string? value)
        => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static string FirstNonBlank(params string?[] values)
    {
        foreach (var value in values)
        {
            if (!string.IsNullOrWhiteSpace(value))
            {
                return value.Trim();
            }
        }
        return string.Empty;
    }

    private string Now() => _clock().ToString("O");

    private void EnsureReady() => TenantMigrations.ApplyPending(_db, _clock);

    private sealed record PeriodRange(string Key, string Start, string End, string Label, string Name, int Days);

    private sealed record ProductInfo(string Sku, string Name, string LineCode, string TaxRateCode);

    private sealed record LineInfo(string Code, string Label, long UnitVolumeMl);

    private sealed record RatePartInfo(
        int Seq,
        string Name,
        string PostingKey,
        decimal Percent,
        string AmountType,
        long FixedAmountMinor);

    private sealed record RateInfo(
        long Id,
        string Code,
        string Name,
        string Base,
        string LineCode,
        List<RatePartInfo> Parts)
    {
        public bool IsExempt => Parts.Count == 0 || Parts.All(part =>
            part.AmountType == "fixed_per_unit" ? part.FixedAmountMinor <= 0 : part.Percent <= 0m);

        public decimal TotalPercent => Parts
            .Where(part => part.AmountType == "percent")
            .Sum(part => part.Percent);
    }

    private sealed record RegimePart(
        int Seq,
        string Name,
        string PostingKey,
        decimal Percent,
        string AmountType,
        long FixedMinor);

    private sealed record DocFact(
        string DocNo,
        string DocType,
        string BusinessDate,
        string Currency,
        string TaxCode,
        string ProductSku,
        string ProductName,
        long Quantity,
        long ValueMinor);

    private sealed class Bucket
    {
        public Bucket(
            string family,
            string lineKey,
            string lineLabel,
            string productLine,
            string rateCode,
            string designation,
            RateInfo? rate)
        {
            Family = family;
            LineKey = lineKey;
            LineLabel = lineLabel;
            ProductLine = productLine;
            RateCode = rateCode;
            Designation = designation;
            Rate = rate;
        }

        public string Family { get; }
        public string LineKey { get; }
        public string LineLabel { get; }
        public string ProductLine { get; }
        public string RateCode { get; }
        public string Designation { get; }
        public RateInfo? Rate { get; }
        public long Quantity { get; set; }
        public long ValueMinor { get; set; }
        public long BaseMinor { get; set; }
        public List<TaxPartAmountResponse> Parts { get; set; } = new();
    }

    private sealed class PartAccumulator
    {
        public PartAccumulator(TaxPartAmountResponse template)
        {
            Template = template;
        }

        public TaxPartAmountResponse Template { get; }
        public long BaseMinor { get; set; }
        public long Quantity { get; set; }
        public long TaxMinor { get; set; }
    }

    private sealed record Computed(
        string Currency,
        List<TaxReturnLineResponse> Lines,
        List<TaxRegisterFamilyResponse> Families,
        List<TaxPartAmountResponse> PartTotals,
        long ValueMinor,
        long TaxableBaseMinor,
        long OutputTaxMinor,
        long RegisterOutputTaxMinor,
        TaxReturnInputResponse Input,
        TaxRegimeResponse Regime,
        long WithholdingMinor,
        long NetPayableMinor,
        int DocumentCount,
        int Bags,
        string RateInForceDesignation,
        TaxFilingResponse? Filing);
}
