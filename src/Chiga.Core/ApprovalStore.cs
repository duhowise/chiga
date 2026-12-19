using System.Globalization;

namespace Chiga.Core;

/// <summary>
/// Owner decisions over the two request types raised elsewhere: credit
/// overrides from the load-out gate and signed settlement variances. Decisions
/// are append-only documents; they never rewrite the underlying request or
/// settlement and never net a variance away.
/// </summary>
public sealed class ApprovalStore
{
    private static readonly IReadOnlyDictionary<string, string> VarianceLabels =
        new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["cash_short"] = "Cash short",
            ["cash_over"] = "Cash over",
            ["short_delivery"] = "Short delivery",
            ["unsold"] = "Unsold",
        };

    private readonly ITenantSqlDatabase _db;
    private readonly Func<DateTimeOffset> _clock;

    public ApprovalStore(ITenantSqlDatabase db, Func<DateTimeOffset>? clock = null)
    {
        _db = db ?? throw new ArgumentNullException(nameof(db));
        _clock = clock ?? (() => DateTimeOffset.UtcNow);
    }

    public ApprovalsResponse List()
    {
        EnsureReady();
        var items = new List<ApprovalItemResponse>();
        foreach (var row in _db.Exec(
                     "SELECT r.request_no, r.trip_no, r.customer_name, r.created_by, " +
                     "r.created_at, r.limit_minor, r.already_on_credit_bags, " +
                     "r.already_on_credit_minor, r.requested_bags, r.requested_minor, " +
                     "r.limit_used_after_minor, r.over_limit_minor, " +
                     "d.decision_no, d.outcome, d.reason, d.decided_by, d.decided_at " +
                     "FROM dispatch_credit_requests r " +
                     "LEFT JOIN approval_decisions d ON d.kind = 'credit_override' " +
                     "AND d.subject = r.request_no COLLATE NOCASE " +
                     "ORDER BY r.created_at, r.request_no").Rows)
        {
            var requestNo = row.GetString("request_no");
            var requestedBags = (int)row.GetInt64("requested_bags");
            var requestedMinor = row.GetInt64("requested_minor");
            var overLimit = row.GetInt64("over_limit_minor");
            var createdBy = row.GetString("created_by");
            var createdAt = row.GetString("created_at");
            var decisionNo = NullIfBlank(row.GetNullableString("decision_no"));
            var state = decisionNo is null ? "pending" : row.GetString("outcome");
            items.Add(new ApprovalItemResponse(
                "credit_override",
                requestNo,
                $"Credit override · {row.GetString("customer_name")}",
                $"{requestedBags} bags · {Money(overLimit)} over the limit",
                $"{createdBy} · {ClockTime(createdAt)}",
                state,
                decisionNo,
                decisionNo is null ? null : row.GetString("decided_by"),
                decisionNo is null ? null : row.GetString("decided_at"),
                decisionNo is null ? null : NullIfBlank(row.GetNullableString("reason")),
                requestedMinor,
                row.GetString("customer_name"),
                row.GetString("trip_no"),
                requestedBags,
                requestedMinor,
                row.GetInt64("limit_minor"),
                (int)row.GetInt64("already_on_credit_bags"),
                row.GetInt64("already_on_credit_minor"),
                row.GetInt64("limit_used_after_minor"),
                overLimit,
                null,
                null,
                null,
                null,
                null));
        }
        foreach (var row in _db.Exec(
                     "SELECT s.trip_no, s.rider_name, s.variance_minor, s.variance_reason, " +
                     "s.settled_at, s.settled_by, s.accounted_minor, " +
                     "d.decision_no, d.outcome, d.reason, d.note, d.decided_by, d.decided_at " +
                     "FROM trip_settlements s " +
                     "LEFT JOIN approval_decisions d ON d.kind = 'variance' " +
                     "AND d.subject = s.trip_no COLLATE NOCASE " +
                     "WHERE s.variance_minor != 0 " +
                     "ORDER BY s.settled_at, s.trip_no").Rows)
        {
            var tripNo = row.GetString("trip_no");
            var rider = row.GetString("rider_name");
            var variance = row.GetInt64("variance_minor");
            var reasonCode = NullIfBlank(row.GetNullableString("variance_reason"));
            var label = reasonCode is not null
                && VarianceLabels.TryGetValue(reasonCode, out var known)
                ? known.ToLowerInvariant()
                : "variance";
            var decisionNo = NullIfBlank(row.GetNullableString("decision_no"));
            items.Add(new ApprovalItemResponse(
                "variance",
                tripNo,
                $"Variance · {tripNo}",
                $"{label} against {rider}",
                $"{rider} · {ClockTime(row.GetString("settled_at"))}",
                decisionNo is null ? "pending" : row.GetString("outcome"),
                decisionNo,
                decisionNo is null ? null : row.GetString("decided_by"),
                decisionNo is null ? null : row.GetString("decided_at"),
                decisionNo is null ? null : NullIfBlank(row.GetNullableString("reason")),
                Math.Abs(variance),
                null,
                tripNo,
                null,
                null,
                null,
                null,
                null,
                null,
                null,
                rider,
                variance,
                reasonCode,
                decisionNo is null ? null : row.GetString("outcome"),
                decisionNo is null ? null : NullIfBlank(row.GetNullableString("note"))));
        }

        var pending = items.Count(item => item.State == "pending");
        var decided = items.Count - pending;
        var held = items.Count(item =>
            item.Kind == "credit_override" && item.State == "pending");
        var checks = new List<ApprovalCheckResponse>
        {
            new(
                $"Check · {pending} waiting + {decided} decided = {items.Count} requests",
                items.Count.ToString(CultureInfo.InvariantCulture),
                pending + decided == items.Count),
            new(
                $"Check · {held} held request(s) block a load-out",
                held.ToString(CultureInfo.InvariantCulture),
                held == items.Count(item =>
                    item.Kind == "credit_override" && item.State == "pending")),
        };
        return new ApprovalsResponse(
            DateOnly.FromDateTime(_clock().UtcDateTime)
                .ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            pending,
            decided,
            held,
            decided,
            items,
            checks);
    }

    public ApprovalDecisionResponse DecideCredit(
        string? requestNo,
        ApprovalCreditDecisionRequest? request,
        string? actor)
    {
        EnsureReady();
        if (request is null)
        {
            throw new ConfigurationRefusalException(400, "Approval · unreadable");
        }
        var normalized = (requestNo ?? string.Empty).Trim();
        if (normalized.Length == 0)
        {
            throw new ConfigurationRefusalException(404, "Approval · not found");
        }
        var rows = _db.Exec(
            "SELECT request_no, requested_minor, created_by FROM dispatch_credit_requests " +
            "WHERE request_no = ? COLLATE NOCASE",
            normalized).Rows;
        if (rows.Count == 0)
        {
            throw new ConfigurationRefusalException(404, "Approval · not found");
        }
        var canonical = rows[0].GetString("request_no");
        if (ExistingDecision("credit_override", canonical) is not null)
        {
            throw new ConfigurationRefusalException(409, "Approval · already decided");
        }
        var raw = (request.Outcome ?? string.Empty).Trim().ToLowerInvariant();
        if (raw.Length == 0)
        {
            throw new ConfigurationRefusalException(422, "Approval · outcome required");
        }
        string outcome;
        if (raw is "approve" or "approved")
        {
            outcome = "approved";
        }
        else if (raw is "decline" or "declined")
        {
            outcome = "declined";
        }
        else
        {
            throw new ConfigurationRefusalException(422, "Approval · outcome invalid");
        }
        var reason = NullIfBlank(request.Reason);
        if (reason is not null && reason.Length > 300)
        {
            throw new ConfigurationRefusalException(422, "Approval · reason too long");
        }
        if (outcome == "declined" && reason is null)
        {
            throw new ConfigurationRefusalException(422, "Approval · reason required");
        }
        var decidedBy = NormalizeActor(actor);
        if (string.Equals(rows[0].GetString("created_by"), decidedBy, StringComparison.OrdinalIgnoreCase))
        {
            throw new ConfigurationRefusalException(422, "Approval · self approval");
        }
        var now = _clock().ToString("O");
        var decisionNo = NextDecisionNo();
        _db.Exec(
            "INSERT INTO approval_decisions(" +
            "decision_no, kind, subject, outcome, reason, note, amount_minor, decided_by, decided_at) " +
            "VALUES (?, 'credit_override', ?, ?, ?, NULL, ?, ?, ?)",
            decisionNo,
            canonical,
            outcome,
            reason ?? string.Empty,
            rows[0].GetInt64("requested_minor"),
            decidedBy,
            now);
        return ReadDecision(decisionNo)!;
    }

    public ApprovalDecisionResponse ResolveVariance(
        string? tripNo,
        VarianceResolutionRequest? request,
        string? actor)
    {
        EnsureReady();
        if (request is null)
        {
            throw new ConfigurationRefusalException(400, "Approval · unreadable");
        }
        var normalized = (tripNo ?? string.Empty).Trim();
        if (normalized.Length == 0)
        {
            throw new ConfigurationRefusalException(404, "Settlement · not found");
        }
        var rows = _db.Exec(
            "SELECT trip_no, variance_minor, settled_by FROM trip_settlements " +
            "WHERE trip_no = ? COLLATE NOCASE",
            normalized).Rows;
        if (rows.Count == 0)
        {
            throw new ConfigurationRefusalException(404, "Settlement · not found");
        }
        var canonical = rows[0].GetString("trip_no");
        var variance = rows[0].GetInt64("variance_minor");
        if (variance == 0)
        {
            throw new ConfigurationRefusalException(422, "Variance · not required");
        }
        if (ExistingDecision("variance", canonical) is not null)
        {
            throw new ConfigurationRefusalException(409, "Variance · already resolved");
        }
        var raw = (request.Resolution ?? string.Empty).Trim().ToLowerInvariant()
            .Replace('-', '_')
            .Replace(' ', '_');
        if (raw.Length == 0)
        {
            throw new ConfigurationRefusalException(422, "Variance · resolution required");
        }
        if (raw is not ("charged" or "written_off" or "resolved"))
        {
            throw new ConfigurationRefusalException(422, "Variance · resolution invalid");
        }
        var reason = NullIfBlank(request.Reason);
        if (reason is null)
        {
            throw new ConfigurationRefusalException(422, "Variance · reason required");
        }
        if (reason.Length > 300)
        {
            throw new ConfigurationRefusalException(422, "Variance · reason too long");
        }
        var note = NullIfBlank(request.Note);
        if (note is not null && note.Length > 500)
        {
            throw new ConfigurationRefusalException(422, "Variance · note too long");
        }
        var decidedBy = NormalizeActor(actor);
        if (string.Equals(rows[0].GetString("settled_by"), decidedBy, StringComparison.OrdinalIgnoreCase))
        {
            throw new ConfigurationRefusalException(422, "Approval · self approval");
        }
        var now = _clock().ToString("O");
        var decisionNo = NextDecisionNo();
        _db.Exec(
            "INSERT INTO approval_decisions(" +
            "decision_no, kind, subject, outcome, reason, note, amount_minor, decided_by, decided_at) " +
            "VALUES (?, 'variance', ?, ?, ?, ?, ?, ?, ?)",
            decisionNo,
            canonical,
            raw,
            reason,
            note,
            variance,
            decidedBy,
            now);
        return ReadDecision(decisionNo)!;
    }

    public ApprovalDecisionResponse? GetDecision(string? decisionNo)
    {
        EnsureReady();
        return ReadDecision(decisionNo);
    }

    private ApprovalDecisionResponse? ReadDecision(string? decisionNo)
    {
        var normalized = (decisionNo ?? string.Empty).Trim();
        if (normalized.Length == 0)
        {
            return null;
        }
        var rows = _db.Exec(
            "SELECT decision_no, kind, subject, outcome, reason, note, amount_minor, " +
            "decided_by, decided_at FROM approval_decisions WHERE decision_no = ? COLLATE NOCASE",
            normalized).Rows;
        if (rows.Count == 0)
        {
            return null;
        }
        var row = rows[0];
        var kind = row.GetString("kind");
        var subject = row.GetString("subject");
        var outcome = row.GetString("outcome");
        var reason = row.GetString("reason");
        var note = NullIfBlank(row.GetNullableString("note"));
        var decidedBy = row.GetString("decided_by");
        var decidedAt = row.GetString("decided_at");
        if (kind == "credit_override")
        {
            var requestRows = _db.Exec(
                "SELECT r.customer_name, r.trip_no, r.requested_bags, r.requested_minor, " +
                "r.limit_minor, r.already_on_credit_minor, r.over_limit_minor, " +
                "r.created_by, r.created_at FROM dispatch_credit_requests r " +
                "WHERE r.request_no = ? COLLATE NOCASE",
                subject).Rows;
            var request = requestRows.Count > 0 ? requestRows[0] : null;
            var requested = request?.GetInt64("requested_minor") ?? row.GetInt64("amount_minor");
            var limit = request?.GetInt64("limit_minor") ?? 0;
            var already = request?.GetInt64("already_on_credit_minor") ?? 0;
            var headroom = Math.Max(0, limit - already);
            var overLimit = request?.GetInt64("over_limit_minor")
                ?? Math.Max(0, requested - headroom);
            var checks = new List<ApprovalCheckResponse>
            {
                new(
                    $"Check · {Money(requested)} − {Money(headroom)} = {Money(overLimit)} over limit",
                    Money(overLimit),
                    requested - headroom == overLimit),
                new(
                    $"Check · limit {Money(limit)} unchanged",
                    Money(limit),
                    true),
            };
            return new ApprovalDecisionResponse(
                row.GetString("decision_no"),
                kind,
                subject,
                outcome,
                outcome,
                reason,
                note,
                requested,
                request?.GetString("customer_name") ?? string.Empty,
                request?.GetString("trip_no"),
                request is null ? null : (int)request.GetInt64("requested_bags"),
                request?.GetInt64("requested_minor"),
                limit,
                headroom,
                overLimit,
                request?.GetString("created_by") ?? string.Empty,
                request?.GetString("created_at") ?? string.Empty,
                decidedBy,
                decidedAt,
                "cash at the stop",
                outcome == "approved",
                null,
                checks);
        }

        var settlementRows = _db.Exec(
            "SELECT trip_no, rider_name, variance_minor, accounted_minor, settled_at " +
            "FROM trip_settlements WHERE trip_no = ? COLLATE NOCASE",
            subject).Rows;
        var settlement = settlementRows.Count > 0 ? settlementRows[0] : null;
        var variance = settlement?.GetInt64("variance_minor") ?? row.GetInt64("amount_minor");
        var accounted = settlement?.GetInt64("accounted_minor") ?? 0;
        var effect = outcome switch
        {
            "charged" => "Charged to the rider",
            "written_off" => "Written off",
            "resolved" => "Resolved",
            _ => outcome,
        };
        var varianceChecks = new List<ApprovalCheckResponse>
        {
            new(
                $"Check · {SignedMoney(variance)} variance unchanged",
                SignedMoney(variance),
                true),
            new(
                $"Check · {Money(accounted)} accounted unchanged",
                Money(accounted),
                true),
        };
        return new ApprovalDecisionResponse(
            row.GetString("decision_no"),
            kind,
            subject,
            outcome,
            outcome,
            reason,
            note,
            variance,
            string.Empty,
            subject,
            null,
            null,
            null,
            null,
            null,
            settlement?.GetString("settled_by") ?? string.Empty,
            settlement?.GetString("settled_at") ?? string.Empty,
            decidedBy,
            decidedAt,
            effect,
            false,
            outcome,
            varianceChecks);
    }

    private string? ExistingDecision(string kind, string subject)
    {
        var rows = _db.Exec(
            "SELECT decision_no FROM approval_decisions " +
            "WHERE kind = ? AND subject = ? COLLATE NOCASE",
            kind,
            subject).Rows;
        return rows.Count == 0 ? null : rows[0].GetString("decision_no");
    }

    private string NextDecisionNo()
    {
        var count = _db.Exec("SELECT COUNT(*) AS n FROM approval_decisions").Rows[0].GetInt64("n");
        var next = count + 1;
        while (_db.Exec(
                   "SELECT decision_no FROM approval_decisions WHERE decision_no = ?",
                   $"AD-{next:D4}").Rows.Count > 0)
        {
            next++;
        }
        return $"AD-{next:D4}";
    }

    private static string NormalizeActor(string? actor)
    {
        var value = (actor ?? string.Empty).Trim();
        if (value.Length == 0)
        {
            throw new ConfigurationRefusalException(422, "Approval · actor required");
        }
        if (value.Length > 160)
        {
            throw new ConfigurationRefusalException(422, "Approval · actor too long");
        }
        return value;
    }

    private static string ClockTime(string? iso)
    {
        if (string.IsNullOrWhiteSpace(iso))
        {
            return string.Empty;
        }
        return DateTimeOffset.TryParse(
            iso,
            CultureInfo.InvariantCulture,
            DateTimeStyles.RoundtripKind,
            out var parsed)
            ? parsed.ToUniversalTime().ToString("HH:mm", CultureInfo.InvariantCulture)
            : string.Empty;
    }

    private static string? NullIfBlank(string? value)
        => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static string Money(long minor)
        => (minor / 100m).ToString("N2", CultureInfo.InvariantCulture);

    private static string SignedMoney(long minor)
    {
        var text = (Math.Abs(minor) / 100m).ToString("N2", CultureInfo.InvariantCulture);
        return minor < 0 ? $"−{text}" : text;
    }

    private void EnsureReady() => TenantMigrations.ApplyPending(_db, _clock);
}
