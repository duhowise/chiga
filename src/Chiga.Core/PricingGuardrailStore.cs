using System.Globalization;
using System.Text.Json;

namespace Chiga.Core;

/// <summary>
/// Association floor and ceiling guardrails are effective-dated shop data.
/// A route price outside the guardrail is refused at load-out unless an
/// approved override decision exists for the customer, product and date. An
/// override is requested by one actor and decided by another, and the decision
/// is appended to the approval decision log.
/// </summary>
public sealed class PricingGuardrailStore
{
    public const string GuardrailsKey = "pricing.guardrails";
    public const string OverridesKey = "pricing.overrides";
    public const string GuardrailSequenceKey = "pricing.guardrail_sequence";
    public const string OverrideSequenceKey = "pricing.override_sequence";
    public const string DecisionSequenceKey = "pricing.decision_sequence";

    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    private readonly ITenantSqlDatabase _db;
    private readonly Func<DateTimeOffset> _clock;

    public PricingGuardrailStore(ITenantSqlDatabase db, Func<DateTimeOffset>? clock = null)
    {
        _db = db ?? throw new ArgumentNullException(nameof(db));
        _clock = clock ?? (() => DateTimeOffset.UtcNow);
    }

    public PricingGuardrailListResponse ListGuardrails(string? asOf = null)
    {
        EnsureReady();
        var date = NormalizeDateOrToday(asOf);
        var items = ReadGuardrails().Select(guardrail => ToGuardrailResponse(guardrail, date)).ToList();
        return new PricingGuardrailListResponse(
            items,
            items.Count,
            items.Count(item => item.Status == "current"));
    }

    public PricingGuardrailResponse CreateGuardrail(
        PricingGuardrailCreateRequest? request, string? actor)
    {
        EnsureReady();
        if (request is null)
        {
            throw new ConfigurationRefusalException(400, "Pricing · unreadable");
        }
        var actorName = RequireText(actor, "Pricing · actor required", 160);
        var sku = RequireText(request.ProductSku, "Pricing · product required", 64);
        var tier = RequireText(request.CustomerTier, "Pricing · tier required", 32)
            .ToLowerInvariant();
        var scope = RequireText(request.Scope, "Pricing · scope required", 100);
        var floor = request.FloorMinor ?? 0;
        var ceiling = request.CeilingMinor ?? 0;
        if (floor < 0 || ceiling < floor)
        {
            throw new ConfigurationRefusalException(422, "Pricing · guardrail invalid");
        }
        var from = RequireDate(request.EffectiveFrom, "Pricing · effective from invalid");
        string? to = null;
        if (!string.IsNullOrWhiteSpace(request.EffectiveTo))
        {
            to = RequireDate(request.EffectiveTo, "Pricing · effective to invalid");
            if (string.CompareOrdinal(to, from) < 0)
            {
                throw new ConfigurationRefusalException(422, "Pricing · window invalid");
            }
        }
        var evidence = RequireText(request.Evidence, "Pricing · evidence required", 500);
        var guards = ReadGuardrails();
        if (guards.Any(item =>
                string.Equals(item.ProductSku, sku, StringComparison.OrdinalIgnoreCase)
                && string.Equals(item.CustomerTier, tier, StringComparison.OrdinalIgnoreCase)
                && string.Equals(item.Scope, scope, StringComparison.OrdinalIgnoreCase)
                && (item.EffectiveTo is null || string.CompareOrdinal(item.EffectiveTo, from) >= 0)
                && string.CompareOrdinal(item.EffectiveFrom, to ?? "9999-12-31") <= 0))
        {
            throw new ConfigurationRefusalException(409, "Pricing · guardrail overlaps");
        }
        var number = NextNumber(GuardrailSequenceKey);
        var record = new PricingGuardrailRecord
        {
            GuardrailNo = $"GR-{number:D4}",
            ProductSku = sku,
            CustomerTier = tier,
            Scope = scope,
            FloorMinor = floor,
            CeilingMinor = ceiling,
            EffectiveFrom = from,
            EffectiveTo = to,
            Evidence = evidence,
            CreatedBy = actorName,
            CreatedAt = Now(),
        };
        guards.Add(record);
        PutMeta(GuardrailsKey, JsonSerializer.Serialize(
            guards, PricingGuardrailJsonContext.Default.ListPricingGuardrailRecord));
        return ToGuardrailResponse(record, from);
    }

    public PriceOverrideListResponse ListOverrides(string? customerCode = null)
    {
        EnsureReady();
        var overrides = ReadOverrides();
        if (!string.IsNullOrWhiteSpace(customerCode))
        {
            var code = customerCode.Trim();
            overrides = overrides.Where(item =>
                string.Equals(item.CustomerCode, code, StringComparison.OrdinalIgnoreCase)).ToList();
        }
        var items = overrides.Select(ToOverrideResponse).ToList();
        return new PriceOverrideListResponse(
            items,
            items.Count,
            items.Count(item => item.Status == "pending"));
    }

    public PriceOverrideResponse RequestOverride(
        PriceOverrideCreateRequest? request, string? actor)
    {
        EnsureReady();
        if (request is null)
        {
            throw new ConfigurationRefusalException(400, "Pricing · unreadable");
        }
        var actorName = RequireText(actor, "Pricing · actor required", 160);
        var businessDate = RequireDate(request.BusinessDate, "Pricing · date invalid");
        var customerCode = RequireText(request.CustomerCode, "Pricing · customer required", 64);
        var customerName = RequireText(request.CustomerName, "Pricing · customer name required", 160);
        var sku = RequireText(request.ProductSku, "Pricing · product required", 64);
        var tier = (string.IsNullOrWhiteSpace(request.CustomerTier)
                ? "retail" : request.CustomerTier.Trim().ToLowerInvariant());
        var scope = string.IsNullOrWhiteSpace(request.Scope) ? "association" : request.Scope.Trim();
        var proposed = request.ProposedPriceMinor ?? 0;
        if (proposed <= 0)
        {
            throw new ConfigurationRefusalException(422, "Pricing · price required");
        }
        var reason = RequireText(request.Reason, "Pricing · reason required", 500);
        var evidence = RequireText(request.Evidence, "Pricing · evidence required", 500);
        var guard = EffectiveGuardrail(sku, tier, new[] { scope, "association" }, businessDate)
            ?? new PricingGuardrailRecord
            {
                ProductSku = sku,
                CustomerTier = tier,
                Scope = scope,
                FloorMinor = 0,
                CeilingMinor = long.MaxValue,
                EffectiveFrom = businessDate,
            };
        if (proposed >= guard.FloorMinor && proposed <= guard.CeilingMinor)
        {
            throw new ConfigurationRefusalException(422, "Pricing · within guardrail");
        }
        var overrides = ReadOverrides();
        if (overrides.Any(item =>
                string.Equals(item.CustomerCode, customerCode, StringComparison.OrdinalIgnoreCase)
                && string.Equals(item.ProductSku, sku, StringComparison.OrdinalIgnoreCase)
                && string.Equals(item.BusinessDate, businessDate, StringComparison.Ordinal)
                && item.Status == "pending"))
        {
            throw new ConfigurationRefusalException(409, "Pricing · override pending");
        }
        var number = NextNumber(OverrideSequenceKey);
        var record = new PriceOverrideRecord
        {
            OverrideNo = $"PO-{number:D4}",
            BusinessDate = businessDate,
            CustomerCode = customerCode,
            CustomerName = customerName,
            ProductSku = sku,
            CustomerTier = tier,
            Scope = guard.Scope,
            ProposedPriceMinor = proposed,
            FloorMinor = guard.FloorMinor,
            CeilingMinor = guard.CeilingMinor,
            Reason = reason,
            Evidence = evidence,
            Status = "pending",
            RequestedBy = actorName,
            RequestedAt = Now(),
        };
        overrides.Add(record);
        PutMeta(OverridesKey, JsonSerializer.Serialize(
            overrides, PricingGuardrailJsonContext.Default.ListPriceOverrideRecord));
        return ToOverrideResponse(record);
    }

    public PriceOverrideResponse DecideOverride(
        string? overrideNo, PriceOverrideDecisionRequest? request, string? actor)
    {
        EnsureReady();
        if (request is null)
        {
            throw new ConfigurationRefusalException(400, "Pricing · unreadable");
        }
        var actorName = RequireText(actor, "Pricing · actor required", 160);
        var outcome = (request.Outcome ?? string.Empty).Trim().ToLowerInvariant();
        if (outcome is not ("approved" or "rejected"))
        {
            throw new ConfigurationRefusalException(422, "Pricing · outcome invalid");
        }
        var overrides = ReadOverrides();
        var record = overrides.FirstOrDefault(item =>
            string.Equals(item.OverrideNo, (overrideNo ?? string.Empty).Trim(),
                StringComparison.OrdinalIgnoreCase))
            ?? throw new ConfigurationRefusalException(404, "Pricing · override not found");
        if (record.Status != "pending")
        {
            throw new ConfigurationRefusalException(409, "Pricing · already decided");
        }
        if (string.Equals(record.RequestedBy, actorName, StringComparison.OrdinalIgnoreCase))
        {
            throw new ConfigurationRefusalException(409, "Pricing · self approval");
        }
        var decisionNumber = NextNumber(DecisionSequenceKey);
        var decisionNo = $"PD-{decisionNumber:D4}";
        var now = Now();
        _db.Exec(
            "INSERT INTO approval_decisions(" +
            "decision_no, kind, subject, outcome, reason, note, amount_minor, decided_by, decided_at) " +
            "VALUES (?, 'price_override', ?, ?, ?, ?, ?, ?, ?)",
            decisionNo,
            record.OverrideNo,
            outcome == "approved" ? "approved" : "rejected",
            record.Reason,
            string.IsNullOrWhiteSpace(request.Note) ? null : request.Note.Trim(),
            record.ProposedPriceMinor,
            actorName,
            now);
        record.Status = outcome;
        record.DecisionNo = decisionNo;
        record.DecidedBy = actorName;
        record.DecidedAt = now;
        record.DecisionNote = string.IsNullOrWhiteSpace(request.Note) ? null : request.Note.Trim();
        PutMeta(OverridesKey, JsonSerializer.Serialize(
            overrides, PricingGuardrailJsonContext.Default.ListPriceOverrideRecord));
        return ToOverrideResponse(record);
    }

    public long AllowPrice(
        string sku,
        string customerTier,
        IEnumerable<string?> scopes,
        string customerCode,
        string businessDate,
        long proposedPriceMinor)
    {
        EnsureReady();
        var scopeList = scopes
            .Where(scope => !string.IsNullOrWhiteSpace(scope))
            .Select(scope => scope!.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        if (!scopeList.Contains("association", StringComparer.OrdinalIgnoreCase))
        {
            scopeList.Add("association");
        }
        var guard = EffectiveGuardrail(sku, customerTier, scopeList, businessDate);
        if (guard is null
            || (proposedPriceMinor >= guard.FloorMinor && proposedPriceMinor <= guard.CeilingMinor))
        {
            return proposedPriceMinor;
        }
        var approved = ReadOverrides()
            .Where(item => item.Status == "approved"
                && string.Equals(item.CustomerCode, customerCode, StringComparison.OrdinalIgnoreCase)
                && string.Equals(item.ProductSku, sku, StringComparison.OrdinalIgnoreCase)
                && string.Equals(item.CustomerTier, customerTier, StringComparison.OrdinalIgnoreCase)
                && string.Equals(item.BusinessDate, businessDate, StringComparison.Ordinal))
            .OrderByDescending(item => item.RequestedAt, StringComparer.Ordinal)
            .FirstOrDefault();
        if (approved is null)
        {
            throw new ConfigurationRefusalException(422, "Pricing · override approval required");
        }
        return approved.ProposedPriceMinor;
    }

    private PricingGuardrailRecord? EffectiveGuardrail(
        string sku, string tier, IEnumerable<string> scopes, string date)
    {
        var scopeSet = new HashSet<string>(scopes, StringComparer.OrdinalIgnoreCase);
        return ReadGuardrails()
            .Where(item => string.Equals(item.ProductSku, sku, StringComparison.OrdinalIgnoreCase)
                && string.Equals(item.CustomerTier, tier, StringComparison.OrdinalIgnoreCase)
                && scopeSet.Contains(item.Scope)
                && string.CompareOrdinal(item.EffectiveFrom, date) <= 0
                && (item.EffectiveTo is null || string.CompareOrdinal(item.EffectiveTo, date) >= 0))
            .OrderByDescending(item => string.Equals(item.Scope, "association",
                StringComparison.OrdinalIgnoreCase) ? 0 : 1)
            .ThenByDescending(item => item.EffectiveFrom, StringComparer.Ordinal)
            .FirstOrDefault();
    }

    private static PricingGuardrailResponse ToGuardrailResponse(
        PricingGuardrailRecord record, string asOf)
    {
        var current = string.CompareOrdinal(record.EffectiveFrom, asOf) <= 0
            && (record.EffectiveTo is null || string.CompareOrdinal(record.EffectiveTo, asOf) >= 0);
        var status = current ? "current"
            : string.CompareOrdinal(record.EffectiveFrom, asOf) > 0 ? "scheduled" : "expired";
        return new PricingGuardrailResponse(
            record.GuardrailNo,
            record.ProductSku,
            record.CustomerTier,
            record.Scope,
            record.FloorMinor,
            record.CeilingMinor,
            record.EffectiveFrom,
            record.EffectiveTo,
            record.Evidence,
            record.CreatedBy,
            record.CreatedAt,
            status);
    }

    private static PriceOverrideResponse ToOverrideResponse(PriceOverrideRecord record)
        => new(
            record.OverrideNo,
            record.BusinessDate,
            record.CustomerCode,
            record.CustomerName,
            record.ProductSku,
            record.CustomerTier,
            record.Scope,
            record.ProposedPriceMinor,
            record.FloorMinor,
            record.CeilingMinor,
            record.Reason,
            record.Evidence,
            record.Status,
            record.DecisionNo,
            record.DecidedBy,
            record.DecidedAt,
            record.DecisionNote,
            record.RequestedBy,
            record.RequestedAt);

    private List<PricingGuardrailRecord> ReadGuardrails() => ReadList(
        GuardrailsKey, PricingGuardrailJsonContext.Default.ListPricingGuardrailRecord)
        ?? new List<PricingGuardrailRecord>();

    private List<PriceOverrideRecord> ReadOverrides() => ReadList(
        OverridesKey, PricingGuardrailJsonContext.Default.ListPriceOverrideRecord)
        ?? new List<PriceOverrideRecord>();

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

    private static string NormalizeDateOrToday(string? value)
        => string.IsNullOrWhiteSpace(value)
            ? DateOnly.FromDateTime(DateTime.UtcNow).ToString("yyyy-MM-dd", Inv)
            : RequireDate(value, "Pricing · date invalid");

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

    private string Now() => _clock().ToUniversalTime().ToString("O", Inv);

    private void EnsureReady() => TenantMigrations.ApplyPending(_db, _clock);
}
