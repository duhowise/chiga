using System.Globalization;

namespace Chiga.Core;

/// <summary>
/// Reminder sweeps over the tenant's own operational facts: supplier bills due
/// in the lead window, open recalls with stops still to call, and revoked rider
/// handsets whose wipe request has not been acknowledged. The sweep writes
/// only ops_alerts — it never posts a ledger row, so replaying it is safe.
/// </summary>
public sealed class OpsStore
{
    public const string BillDueKind = "bill_due";
    public const string RecallFollowUpKind = "recall_follow_up";
    public const string RevocationExpiryKind = "revocation_expiry";
    public const string LowStockKind = "low_stock";
    public const int BillLeadDays = 30;
    public const string SweepActor = "Reminder sweep";
    public const string LastSweepKey = "ops.last_sweep_at";

    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
    private readonly ITenantSqlDatabase _db;
    private readonly Func<DateTimeOffset> _clock;

    public OpsStore(ITenantSqlDatabase db, Func<DateTimeOffset>? clock = null)
    {
        _db = db ?? throw new ArgumentNullException(nameof(db));
        _clock = clock ?? (() => DateTimeOffset.UtcNow);
        EnsureReady();
    }

    public static string KindLabel(string kind)
        => kind switch
        {
            BillDueKind => "Bill due",
            RecallFollowUpKind => "Recall follow-up",
            RevocationExpiryKind => "Revocation expiry",
            LowStockKind => "Low stock",
            _ => kind,
        };

    public OpsSweepResponse Sweep(string? schedule, DateTimeOffset? at = null)
    {
        EnsureReady();
        var now = (at ?? _clock()).ToUniversalTime();
        var today = DateOnly.FromDateTime(now.UtcDateTime);
        var todayText = today.ToString("yyyy-MM-dd", Inv);
        var leadText = today.AddDays(BillLeadDays).ToString("yyyy-MM-dd", Inv);

        var candidates = new List<Candidate>();
        candidates.AddRange(BillCandidates(today, todayText, leadText));
        candidates.AddRange(RecallCandidates());
        candidates.AddRange(RevocationCandidates());
        candidates.AddRange(LowStockCandidates(todayText));

        var nowText = now.ToString("O", Inv);
        var raised = 0;
        var existing = 0;
        foreach (var candidate in candidates)
        {
            var existingRows = _db.Exec(
                "SELECT state FROM ops_alerts WHERE alert_key = ?",
                candidate.Key).Rows;
            if (existingRows.Count == 0)
            {
                _db.Exec(
                    "INSERT INTO ops_alerts(alert_key, kind, subject, basis, due_on, " +
                    "state, raised_at, updated_at) VALUES (?, ?, ?, ?, ?, 'open', ?, ?)",
                    candidate.Key,
                    candidate.Kind,
                    candidate.Subject,
                    candidate.Basis,
                    candidate.DueOn,
                    nowText,
                    nowText);
                raised++;
                continue;
            }
            if (existingRows[0].GetString("state") == "open")
            {
                _db.Exec(
                    "UPDATE ops_alerts SET kind = ?, subject = ?, basis = ?, due_on = ?, " +
                    "updated_at = ? WHERE alert_key = ?",
                    candidate.Kind,
                    candidate.Subject,
                    candidate.Basis,
                    candidate.DueOn,
                    nowText,
                    candidate.Key);
                existing++;
                continue;
            }
            _db.Exec(
                "UPDATE ops_alerts SET kind = ?, subject = ?, basis = ?, due_on = ?, " +
                "state = 'open', raised_at = ?, updated_at = ?, resolved_at = NULL, " +
                "resolved_by = NULL WHERE alert_key = ?",
                candidate.Kind,
                candidate.Subject,
                candidate.Basis,
                candidate.DueOn,
                nowText,
                nowText,
                candidate.Key);
            raised++;
        }

        var candidateKeys = new HashSet<string>(
            candidates.Select(item => item.Key),
            StringComparer.OrdinalIgnoreCase);
        var resolved = 0;
        foreach (var row in _db.Exec(
                     "SELECT alert_key FROM ops_alerts WHERE state = 'open' " +
                     "AND kind IN (?, ?, ?, ?)",
                     BillDueKind,
                     RecallFollowUpKind,
                     RevocationExpiryKind,
                     LowStockKind).Rows)
        {
            var key = row.GetString("alert_key");
            if (candidateKeys.Contains(key))
            {
                continue;
            }
            _db.Exec(
                "UPDATE ops_alerts SET state = 'resolved', resolved_at = ?, " +
                "resolved_by = ?, updated_at = ? WHERE alert_key = ?",
                nowText,
                SweepActor,
                nowText,
                key);
            resolved++;
        }

        var openRows = ReadRows("WHERE state = 'open'");
        // The platform watchdog reads the last sweep time from here to flag a
        // missed daily sweep; it lives in tenant_meta, not in a ledger table.
        _db.Exec(
            "INSERT INTO tenant_meta(key, value, updated_at) VALUES (?, ?, ?) " +
            "ON CONFLICT(key) DO UPDATE SET value = excluded.value, " +
            "updated_at = excluded.updated_at",
            LastSweepKey,
            nowText,
            nowText);
        return new OpsSweepResponse(
            string.IsNullOrWhiteSpace(schedule)
                ? OpsWatchdog.ReminderSchedule
                : schedule!.Trim(),
            nowText,
            OpsWatchdog.FormatTime(now),
            raised,
            existing,
            resolved,
            openRows.Count,
            openRows);
    }

    public OpsAlertsResponse List()
    {
        EnsureReady();
        var today = DateOnly.FromDateTime(_clock().UtcDateTime);
        var rows = ReadRows(string.Empty);
        var open = rows.Count(row => row.State == "open");
        var clear = rows.Count - open;
        var total = rows.Count;
        var lastSweptAt = ReadMeta(LastSweepKey);
        var checks = new List<OpsCheckResponse>
        {
            new(
                $"Check · {open} open + {clear} clear = {total} alerts",
                total.ToString(Inv),
                open + clear == total),
        };
        return new OpsAlertsResponse(
            today.ToString("yyyy-MM-dd", Inv),
            today.ToString("d MMM yyyy", Inv),
            open,
            clear,
            lastSweptAt,
            string.IsNullOrWhiteSpace(lastSweptAt) ? "Never" : StoredTime(lastSweptAt),
            rows,
            checks);
    }

    private string ReadMeta(string key)
    {
        var rows = _db.Exec(
            "SELECT value FROM tenant_meta WHERE key = ?",
            key).Rows;
        return rows.Count == 0
            ? string.Empty
            : rows[0].GetNullableString("value") ?? string.Empty;
    }

    private List<Candidate> BillCandidates(DateOnly today, string todayText, string leadText)
    {
        var list = new List<Candidate>();
        foreach (var row in _db.Exec(
                     "SELECT b.doc_no, b.supplier_code, b.due_date, b.total_minor, " +
                     "COALESCE((SELECT SUM(p.amount_minor) FROM payables_payouts p " +
                     "WHERE p.bill_doc_no = b.doc_no COLLATE NOCASE " +
                     "AND p.business_date <= ?), 0) AS paid " +
                     "FROM payables_supplier_bills b WHERE b.issued_date <= ? " +
                     "ORDER BY b.due_date, b.doc_no COLLATE NOCASE",
                     todayText,
                     todayText).Rows)
        {
            var total = row.GetInt64("total_minor");
            var paid = row.GetInt64("paid");
            if (total - paid <= 0)
            {
                continue;
            }
            var due = row.GetString("due_date");
            if (string.CompareOrdinal(due, leadText) > 0)
            {
                continue;
            }
            var docNo = row.GetString("doc_no");
            var supplierCode = row.GetString("supplier_code").Trim().ToUpperInvariant();
            var dueLabel = DayLabel(due);
            var basis = string.CompareOrdinal(due, todayText) < 0
                ? $"Overdue · {dueLabel}"
                : $"Due {dueLabel}";
            list.Add(new Candidate(
                $"bill_due:{docNo.ToLowerInvariant()}",
                BillDueKind,
                $"{docNo} · {supplierCode}",
                basis,
                due));
        }
        return list;
    }

    private List<Candidate> LowStockCandidates(string todayText)
    {
        var list = new List<Candidate>();
        foreach (var item in new ReplenishmentStore(_db, _clock).GetDashboard(todayText).Items)
        {
            if (item.State != "low")
            {
                continue;
            }
            var cover = item.DaysCover is null
                ? "no recent use"
                : $"{item.DaysCover.Value.ToString("0.0", Inv)} days cover";
            var basis = item.OnHandQuantity < item.ReorderPointQuantity
                ? $"{item.OnHandQuantity.ToString("0.##", Inv)} {item.Unit} on hand · reorder " +
                  $"{item.ReorderPointQuantity.ToString("0.##", Inv)} {item.Unit} · {cover}"
                : $"{item.OnHandQuantity.ToString("0.##", Inv)} {item.Unit} on hand · {cover} · target " +
                  $"{item.CoverDays.ToString("0.#", Inv)} days";
            list.Add(new Candidate(
                $"low_stock:{item.Material.ToLowerInvariant()}",
                LowStockKind,
                item.Material.ToUpperInvariant(),
                basis,
                todayText));
        }
        return list;
    }

    private List<Candidate> RecallCandidates()
    {
        var list = new List<Candidate>();
        foreach (var row in _db.Exec(
                     "SELECT r.recall_no, r.batch_code, " +
                     "(SELECT COUNT(*) FROM production_batch_allocations a " +
                     " WHERE a.batch_code = r.batch_code COLLATE NOCASE " +
                     " AND a.kind = 'delivered' AND a.bags > 0 " +
                     " AND NOT EXISTS (SELECT 1 FROM production_recall_notices n " +
                     "   WHERE n.recall_no = r.recall_no COLLATE NOCASE " +
                     "   AND n.stop_id = a.id " +
                     "   AND n.outcome IN ('told', 'unreachable'))) AS pending " +
                     "FROM production_recalls r WHERE r.status != 'closed' " +
                     "ORDER BY r.recall_no COLLATE NOCASE").Rows)
        {
            var pending = (int)row.GetInt64("pending");
            if (pending <= 0)
            {
                continue;
            }
            var recallNo = row.GetString("recall_no");
            var batchCode = row.GetString("batch_code");
            var pendingLabel = pending == 1
                ? "1 stop pending"
                : $"{pending} stops pending";
            list.Add(new Candidate(
                $"recall_follow_up:{recallNo.ToLowerInvariant()}",
                RecallFollowUpKind,
                $"{recallNo} · {batchCode}",
                pendingLabel,
                null));
        }
        return list;
    }

    private List<Candidate> RevocationCandidates()
    {
        var list = new List<Candidate>();
        foreach (var row in _db.Exec(
                     "SELECT device_id, revoked_at, wipe_requested_at " +
                     "FROM dispatch_rider_devices " +
                     "WHERE status = 'revoked' AND wipe_requested = 1 " +
                     "ORDER BY device_id COLLATE NOCASE").Rows)
        {
            var deviceId = row.GetString("device_id");
            var revokedAt = NullIfBlank(row.GetNullableString("revoked_at"))
                ?? NullIfBlank(row.GetNullableString("wipe_requested_at"));
            var revokedDate = StoredDate(revokedAt);
            var basis = revokedDate is null
                ? "Wipe pending"
                : $"Wipe pending · {revokedDate.Value.ToString("d MMM yyyy", Inv)}";
            var dueOn = revokedDate?.AddDays(1).ToString("yyyy-MM-dd", Inv);
            list.Add(new Candidate(
                $"revocation_expiry:{deviceId.ToLowerInvariant()}",
                RevocationExpiryKind,
                deviceId,
                basis,
                dueOn));
        }
        return list;
    }

    private List<OpsAlertRowResponse> ReadRows(string where)
    {
        var rows = new List<OpsAlertRowResponse>();
        foreach (var row in _db.Exec(
                     "SELECT alert_key, kind, subject, basis, due_on, state, " +
                     "raised_at, updated_at, resolved_at, resolved_by " +
                     "FROM ops_alerts " + where + " " +
                     "ORDER BY CASE state WHEN 'open' THEN 0 ELSE 1 END, " +
                     "COALESCE(due_on, '9999-12-31'), raised_at, alert_key").Rows)
        {
            var kind = row.GetString("kind");
            var state = row.GetString("state");
            rows.Add(new OpsAlertRowResponse(
                row.GetString("alert_key"),
                kind,
                KindLabel(kind),
                row.GetString("subject"),
                row.GetString("basis"),
                NullIfBlank(row.GetNullableString("due_on")),
                state,
                state == "open" ? "Open" : "Clear",
                row.GetString("raised_at"),
                StoredTime(row.GetString("raised_at")),
                NullIfBlank(row.GetNullableString("resolved_at")),
                NullIfBlank(row.GetNullableString("resolved_by"))));
        }
        return rows;
    }

    private static string DayLabel(string iso)
        => DateOnly.TryParseExact(
            iso,
            "yyyy-MM-dd",
            Inv,
            DateTimeStyles.None,
            out var day)
            ? day.ToString("d MMM yyyy", Inv)
            : iso;

    private static DateOnly? StoredDate(string? iso)
    {
        if (string.IsNullOrWhiteSpace(iso))
        {
            return null;
        }
        if (DateOnly.TryParseExact(
                iso.Trim(),
                "yyyy-MM-dd",
                Inv,
                DateTimeStyles.None,
                out var day))
        {
            return day;
        }
        return DateTimeOffset.TryParse(
            iso,
            Inv,
            DateTimeStyles.RoundtripKind,
            out var parsed)
            ? DateOnly.FromDateTime(parsed.UtcDateTime)
            : null;
    }

    private static string StoredTime(string iso)
        => DateTimeOffset.TryParse(
            iso,
            Inv,
            DateTimeStyles.RoundtripKind,
            out var parsed)
            ? OpsWatchdog.FormatTime(parsed)
            : iso;

    private static string? NullIfBlank(string? value)
        => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private void EnsureReady() => TenantMigrations.ApplyPending(_db, _clock);

    private sealed record Candidate(
        string Key,
        string Kind,
        string Subject,
        string Basis,
        string? DueOn);
}
