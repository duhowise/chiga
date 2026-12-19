using System.Globalization;

namespace Chiga.Core;

/// <summary>
/// The tenant's close-and-posting audit trail. Stored rows are append-only;
/// posted documents, settlements and approvals that already live in their own
/// append-only tables are projected into the same read so the trail names every
/// object without copying a second ledger.
/// </summary>
public sealed class AuditTrailStore
{
    private readonly ITenantSqlDatabase _db;
    private readonly Func<DateTimeOffset> _clock;

    public AuditTrailStore(ITenantSqlDatabase db, Func<DateTimeOffset>? clock = null)
    {
        _db = db ?? throw new ArgumentNullException(nameof(db));
        _clock = clock ?? (() => DateTimeOffset.UtcNow);
    }

    public AuditTrailEntryRow Append(
        string actor,
        string objectLabel,
        string action,
        string? reason,
        string? document,
        string kind,
        string? recordedAt = null)
    {
        EnsureReady();
        var at = string.IsNullOrWhiteSpace(recordedAt) ? Now() : recordedAt!;
        _db.Exec(
            "INSERT INTO audit_trail(recorded_at, actor, object, action, reason, document, kind, created_at) " +
            "VALUES (?, ?, ?, ?, ?, ?, ?, ?)",
            at,
            Trim(actor, "System"),
            Trim(objectLabel, "Record"),
            Trim(action, "Posted"),
            (reason ?? string.Empty).Trim(),
            (document ?? string.Empty).Trim(),
            (kind ?? string.Empty).Trim(),
            Now());
        var id = _db.Exec("SELECT last_insert_rowid() AS id").Rows[0].GetInt64("id");
        return new AuditTrailEntryRow(
            id,
            at,
            Trim(actor, "System"),
            Trim(objectLabel, "Record"),
            Trim(action, "Posted"),
            (reason ?? string.Empty).Trim(),
            (document ?? string.Empty).Trim(),
            (kind ?? string.Empty).Trim());
    }

    public AuditTrailResponse List(string? from = null, string? to = null, int? limit = null,
        DayCloseProofResponse? proof = null)
    {
        EnsureReady();
        var start = ResolveDate(from, _clock().ToString("yyyy-MM-01", CultureInfo.InvariantCulture),
            "Audit trail · period invalid");
        var end = ResolveDate(to, _clock().ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            "Audit trail · period invalid");
        if (string.CompareOrdinal(start, end) > 0)
        {
            throw new ConfigurationRefusalException(422, "Audit trail · period invalid");
        }
        var cap = limit is null or <= 0 ? 200 : Math.Min(limit.Value, 500);
        var rows = CollectRows(start, end);
        var ordered = rows
            .OrderByDescending(item => item.At, StringComparer.Ordinal)
            .ThenByDescending(item => item.Row.Id)
            .Take(cap)
            .Select(item => item.Row)
            .ToList();
        var documents = ordered
            .Where(row => row.Document.Length > 0)
            .Select(row => row.Document)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Count();
        var checks = new List<CloseCheckRowResponse>
        {
            new("rows", "Audit rows", ordered.Count.ToString(CultureInfo.InvariantCulture),
                ordered.Count > 0 ? "success" : "foreground", ordered.Count > 0),
            new("documents", "Documents named", documents.ToString(CultureInfo.InvariantCulture),
                documents > 0 ? "success" : "foreground", documents > 0),
            new("period", "Period bounded", $"{start} – {end}", "success", true),
        };
        return new AuditTrailResponse(
            start,
            end,
            PeriodLabel(start, end),
            "Audit rows",
            "Posted",
            proof,
            ordered,
            ordered.Count,
            documents,
            $"{ordered.Count} rows · {documents} documents",
            checks);
    }

    public List<AuditTrailRowResponse> ExportRows(string? from = null, string? to = null)
    {
        EnsureReady();
        var start = ResolveDate(from, _clock().ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            "Audit trail · period invalid");
        var end = ResolveDate(to, _clock().ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            "Audit trail · period invalid");
        if (string.CompareOrdinal(start, end) > 0)
        {
            throw new ConfigurationRefusalException(422, "Audit trail · period invalid");
        }
        return CollectRows(start, end)
            .OrderByDescending(item => item.At, StringComparer.Ordinal)
            .ThenByDescending(item => item.Row.Id)
            .Select(item => item.Row)
            .ToList();
    }

    private List<(string At, AuditTrailRowResponse Row)> CollectRows(string start, string end)
    {
        var rows = new List<(string At, AuditTrailRowResponse Row)>();
        foreach (var row in ReadStored())
        {
            AddIfInRange(rows, start, end, row.RecordedAt, ToResponse(row, "stored"));
        }
        foreach (var row in ReadSaleDocuments())
        {
            AddIfInRange(rows, start, end, row.RecordedAt, row);
        }
        foreach (var row in ReadCreditNotes())
        {
            AddIfInRange(rows, start, end, row.RecordedAt, row);
        }
        foreach (var row in ReadSettlements())
        {
            AddIfInRange(rows, start, end, row.RecordedAt, row);
        }
        foreach (var row in ReadApprovals())
        {
            AddIfInRange(rows, start, end, row.RecordedAt, row);
        }
        return rows;
    }

    private List<AuditTrailEntryRow> ReadStored()
    {
        var rows = new List<AuditTrailEntryRow>();
        foreach (var row in _db.Exec(
                     "SELECT id, recorded_at, actor, object, action, reason, document, kind " +
                     "FROM audit_trail ORDER BY id").Rows)
        {
            rows.Add(new AuditTrailEntryRow(
                row.GetInt64("id"),
                row.GetString("recorded_at"),
                row.GetString("actor"),
                row.GetString("object"),
                row.GetString("action"),
                row.GetString("reason"),
                row.GetString("document"),
                row.GetString("kind")));
        }
        return rows;
    }

    private IEnumerable<AuditTrailRowResponse> ReadSaleDocuments()
    {
        var rows = new List<AuditTrailRowResponse>();
        foreach (var row in _db.Exec(
                     "SELECT doc_no, doc_type, business_date, customer_name, credit_minor, " +
                     "posted_at, posted_by FROM sale_documents ORDER BY posted_at, doc_no").Rows)
        {
            var receipt = string.Equals(row.GetString("doc_type"), "sale_receipt",
                StringComparison.OrdinalIgnoreCase);
            var docNo = row.GetString("doc_no");
            var reason = receipt ? "Cash sale" : "Credit sale";
            rows.Add(Derived(
                row.GetString("posted_at"),
                row.GetString("posted_by"),
                $"{(receipt ? "Sale receipt" : "Sale invoice")} {docNo}",
                "Posted",
                reason,
                docNo,
                receipt ? "sale_receipt" : "sale_invoice"));
        }
        return rows;
    }

    private IEnumerable<AuditTrailRowResponse> ReadCreditNotes()
    {
        var rows = new List<AuditTrailRowResponse>();
        foreach (var row in _db.Exec(
                     "SELECT doc_no, business_date, reason, posted_at, posted_by " +
                     "FROM credit_notes ORDER BY posted_at, doc_no").Rows)
        {
            var docNo = row.GetString("doc_no");
            rows.Add(Derived(
                row.GetString("posted_at"),
                row.GetString("posted_by"),
                $"Credit note {docNo}",
                "Posted",
                row.GetString("reason"),
                docNo,
                "credit_note"));
        }
        return rows;
    }

    private IEnumerable<AuditTrailRowResponse> ReadSettlements()
    {
        var rows = new List<AuditTrailRowResponse>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var row in _db.Exec(
                     "SELECT trip_no, status, variance_minor, variance_reason, variance_note, " +
                     "settled_at, settled_by FROM trip_settlements ORDER BY settled_at, trip_no").Rows)
        {
            var tripNo = row.GetString("trip_no");
            seen.Add(tripNo);
            var variance = row.GetInt64("variance_minor");
            rows.Add(Derived(
                row.GetString("settled_at"),
                row.GetString("settled_by"),
                $"Settlement {tripNo}",
                string.Equals(row.GetString("status"), "settled", StringComparison.OrdinalIgnoreCase)
                    ? "Settled"
                    : "Variance pending",
                variance == 0
                    ? "Balanced"
                    : JoinReason(row.GetNullableString("variance_reason"), "variance"),
                tripNo,
                "settlement"));
        }
        var fixtureMode = _db.Exec(
            "SELECT value FROM tenant_meta WHERE key = 'fixture_mode'").Rows.Count > 0;
        if (fixtureMode)
        {
            foreach (var row in _db.Exec(
                         "SELECT trip_no, rider, variance_minor, variance_reason, settled_at, " +
                         "owner_approved_by, variance_note FROM fixture_trips " +
                         "WHERE settled_at IS NOT NULL AND TRIM(settled_at) <> '' " +
                         "ORDER BY settled_at, trip_no").Rows)
            {
                var tripNo = row.GetString("trip_no");
                if (!seen.Add(tripNo))
                {
                    continue;
                }
                var variance = row.GetInt64("variance_minor");
                var reason = variance == 0
                    ? "Balanced"
                    : JoinReason(row.GetString("variance_reason"), "variance");
                if (variance != 0 && !string.IsNullOrWhiteSpace(row.GetNullableString("owner_approved_by")))
                {
                    reason = $"{reason} · approved";
                }
                rows.Add(Derived(
                    row.GetString("settled_at"),
                    row.GetString("rider"),
                    $"Settlement {tripNo}",
                    "Settled",
                    reason,
                    tripNo,
                    "settlement"));
            }
        }
        return rows;
    }

    private IEnumerable<AuditTrailRowResponse> ReadApprovals()
    {
        var rows = new List<AuditTrailRowResponse>();
        foreach (var row in _db.Exec(
                     "SELECT decision_no, kind, subject, outcome, reason, decided_at, decided_by " +
                     "FROM approval_decisions ORDER BY decided_at, decision_no").Rows)
        {
            var subject = row.GetString("subject");
            rows.Add(Derived(
                row.GetString("decided_at"),
                row.GetString("decided_by"),
                $"Approval {subject}",
                Humanize(row.GetString("outcome")),
                row.GetString("reason"),
                subject,
                "approval"));
        }
        return rows;
    }

    private static void AddIfInRange(
        List<(string At, AuditTrailRowResponse Row)> target,
        string start,
        string end,
        string at,
        AuditTrailRowResponse row)
    {
        var day = DayPart(at);
        if (string.CompareOrdinal(day, start) >= 0 && string.CompareOrdinal(day, end) <= 0)
        {
            target.Add((at, row));
        }
    }

    private static AuditTrailRowResponse ToResponse(AuditTrailEntryRow row, string source)
        => new(
            row.Id,
            row.RecordedAt,
            RecordedLabel(row.RecordedAt),
            row.Actor,
            row.Object,
            row.Action,
            row.Reason,
            row.Document,
            row.Kind,
            source);

    private static AuditTrailRowResponse Derived(
        string recordedAt,
        string actor,
        string objectLabel,
        string action,
        string reason,
        string document,
        string kind)
        => new(
            -(long)((uint)(recordedAt + "|" + objectLabel + "|" + action)
                .GetHashCode(StringComparison.Ordinal)
                & 0x7fffffff),
            recordedAt,
            RecordedLabel(recordedAt),
            string.IsNullOrWhiteSpace(actor) ? "System" : actor,
            objectLabel,
            action,
            reason ?? string.Empty,
            document,
            kind,
            "derived");

    private static string JoinReason(string? code, string fallback)
    {
        if (string.IsNullOrWhiteSpace(code))
        {
            return fallback;
        }
        var words = code.Trim().Replace('_', ' ').Replace('-', ' ');
        return char.ToUpperInvariant(words[0]) + words[1..];
    }

    private static string Humanize(string? value)
    {
        var text = (value ?? string.Empty).Trim().Replace('_', ' ');
        return text.Length == 0 ? "Decided" : char.ToUpperInvariant(text[0]) + text[1..];
    }

    private static string ResolveDate(string? value, string fallback, string refusal)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return fallback;
        }
        var text = value.Trim();
        if (!DateOnly.TryParseExact(text, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None,
                out var date))
        {
            throw new ConfigurationRefusalException(422, refusal);
        }
        return date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
    }

    private static string DayPart(string timestamp)
    {
        if (DateTimeOffset.TryParse(timestamp, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal,
                out var parsed))
        {
            return parsed.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        }
        return timestamp.Length >= 10 ? timestamp[..10] : timestamp;
    }

    private static string RecordedLabel(string timestamp)
    {
        if (DateTimeOffset.TryParse(timestamp, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal,
                out var parsed))
        {
            return parsed.ToUniversalTime().ToString("d MMM HH:mm", CultureInfo.InvariantCulture);
        }
        return timestamp;
    }

    private static string PeriodLabel(string start, string end)
    {
        var from = DateOnly.ParseExact(start, "yyyy-MM-dd", CultureInfo.InvariantCulture);
        var to = DateOnly.ParseExact(end, "yyyy-MM-dd", CultureInfo.InvariantCulture);
        return $"{from.ToString("d MMM", CultureInfo.InvariantCulture)} – " +
               $"{to.ToString("d MMM yyyy", CultureInfo.InvariantCulture)}";
    }

    private static string Trim(string? value, string fallback)
        => string.IsNullOrWhiteSpace(value) ? fallback : value.Trim();

    private string Now() => _clock().ToString("O");

    internal void EnsureReady() => TenantMigrations.ApplyPending(_db, _clock);

    internal static void RestoreRows(
        ITenantSqlDatabase db,
        IEnumerable<AuditTrailEntryRow> rows,
        Func<DateTimeOffset> clock)
    {
        TenantMigrations.ApplyPending(db, clock);
        db.Exec("DROP TRIGGER IF EXISTS trg_audit_trail_no_update");
        db.Exec("DROP TRIGGER IF EXISTS trg_audit_trail_no_delete");
        db.Exec("DELETE FROM audit_trail");
        foreach (var row in rows)
        {
            db.Exec(
                "INSERT INTO audit_trail(id, recorded_at, actor, object, action, reason, document, kind, created_at) " +
                "VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?)",
                row.Id,
                row.RecordedAt,
                row.Actor,
                row.Object,
                row.Action,
                row.Reason,
                row.Document,
                row.Kind,
                row.RecordedAt);
        }
        EnsureTriggers(db);
    }

    private static void EnsureTriggers(ITenantSqlDatabase db)
    {
        db.Exec("""
            CREATE TRIGGER IF NOT EXISTS trg_audit_trail_no_update
                BEFORE UPDATE ON audit_trail
                BEGIN
                    SELECT RAISE(ABORT, 'audit trail is append-only');
                END;
            """);
        db.Exec("""
            CREATE TRIGGER IF NOT EXISTS trg_audit_trail_no_delete
                BEFORE DELETE ON audit_trail
                BEGIN
                    SELECT RAISE(ABORT, 'audit trail is append-only');
                END;
            """);
    }
}
