using System.Globalization;

namespace Chiga.Core;

/// <summary>
/// The platform back-office ledgers (BO-01, CHIGA-D-156): two-operator
/// approvals, the platform audit trail and the shop lifecycle events. They
/// live in the singleton PLATFORM Durable Object's SQLite database and are
/// append-only: no row is ever updated or deleted except the state move of an
/// approval (pending → approved/declined → used/expired).
/// </summary>
public sealed class PlatformStore
{
    public const string ActionSuspend = "tenant.suspend";
    public const string ActionCancel = "tenant.cancel";
    public const int ApprovalMinutes = 30;

    private readonly ITenantSqlDatabase _db;
    private readonly Func<DateTimeOffset> _clock;
    private bool _ready;

    public PlatformStore(ITenantSqlDatabase db, Func<DateTimeOffset>? clock = null)
    {
        _db = db ?? throw new ArgumentNullException(nameof(db));
        _clock = clock ?? (() => DateTimeOffset.UtcNow);
    }

    private void EnsureReady()
    {
        if (_ready)
        {
            return;
        }
        _db.Exec("""
            CREATE TABLE IF NOT EXISTS platform_approvals (
                no INTEGER PRIMARY KEY,
                action TEXT NOT NULL,
                subject TEXT NOT NULL,
                reason TEXT NOT NULL DEFAULT '',
                state TEXT NOT NULL,
                requested_by TEXT NOT NULL,
                requested_at TEXT NOT NULL,
                expires_at TEXT NOT NULL,
                decided_by TEXT NOT NULL DEFAULT '',
                decided_at TEXT NOT NULL DEFAULT '',
                used_by TEXT NOT NULL DEFAULT '',
                used_at TEXT NOT NULL DEFAULT ''
            );
            CREATE TABLE IF NOT EXISTS platform_audit (
                id INTEGER PRIMARY KEY AUTOINCREMENT,
                at TEXT NOT NULL,
                actor TEXT NOT NULL,
                role TEXT NOT NULL DEFAULT '',
                action TEXT NOT NULL,
                subject TEXT NOT NULL DEFAULT '',
                detail TEXT NOT NULL DEFAULT ''
            );
            CREATE TABLE IF NOT EXISTS platform_lifecycle_events (
                id INTEGER PRIMARY KEY AUTOINCREMENT,
                at TEXT NOT NULL,
                tenant TEXT NOT NULL,
                from_state TEXT NOT NULL,
                to_state TEXT NOT NULL,
                reason_code TEXT NOT NULL DEFAULT '',
                invoice_no TEXT NOT NULL DEFAULT '',
                note TEXT NOT NULL DEFAULT '',
                actor TEXT NOT NULL,
                approval_no TEXT NOT NULL DEFAULT ''
            );
            """);
        _ready = true;
    }

    // ------------------------------------------------------------ approvals

    public PlatformApprovalResponse CreateApproval(PlatformApprovalRequest? request, string? actor)
    {
        EnsureReady();
        var action = (request?.Action ?? string.Empty).Trim().ToLowerInvariant();
        if (action is not (ActionSuspend or ActionCancel))
        {
            throw new ConfigurationRefusalException(422, "Approval · action invalid");
        }
        var subject = (request?.Subject ?? string.Empty).Trim().ToLowerInvariant();
        if (subject.Length == 0 || subject.Length > 80)
        {
            throw new ConfigurationRefusalException(422, "Approval · subject required");
        }
        var reason = (request?.Reason ?? string.Empty).Trim();
        if (reason.Length == 0)
        {
            throw new ConfigurationRefusalException(422, "Approval · reason required");
        }
        if (reason.Length > 300)
        {
            reason = reason[..300];
        }
        var actorName = Actor(actor);
        var now = _clock().ToUniversalTime();
        var next = _db.Exec("SELECT COALESCE(MAX(no), 0) + 1 AS n FROM platform_approvals")
            .Rows[0].GetInt64("n");
        _db.Exec(
            "INSERT INTO platform_approvals(no, action, subject, reason, state, requested_by, requested_at, expires_at) " +
            "VALUES (?, ?, ?, ?, 'pending', ?, ?, ?)",
            next,
            action,
            subject,
            reason,
            actorName,
            now.ToString("O", CultureInfo.InvariantCulture),
            now.AddMinutes(ApprovalMinutes).ToString("O", CultureInfo.InvariantCulture));
        return ReadApproval(next)!;
    }

    public PlatformApprovalResponse DecideApproval(
        string? approvalNo, PlatformApprovalDecisionRequest? request, string? actor)
    {
        EnsureReady();
        var row = FindApproval(approvalNo)
            ?? throw new ConfigurationRefusalException(404, "Approval · not found");
        if (row.State is "approved" or "declined" or "used")
        {
            throw new ConfigurationRefusalException(409, "Approval · already decided");
        }
        if (row.State == "expired")
        {
            ExpireApproval(row);
            throw new ConfigurationRefusalException(422, "Approval · expired");
        }
        var actorName = Actor(actor);
        if (string.Equals(actorName, row.RequestedBy, StringComparison.OrdinalIgnoreCase))
        {
            throw new ConfigurationRefusalException(422, "Approval · self approval");
        }
        var decision = (request?.Decision ?? string.Empty).Trim().ToLowerInvariant();
        var state = decision switch
        {
            "approve" => "approved",
            "decline" => "declined",
            _ => string.Empty,
        };
        if (state.Length == 0)
        {
            throw new ConfigurationRefusalException(422, "Approval · decision invalid");
        }
        _db.Exec(
            "UPDATE platform_approvals SET state = ?, decided_by = ?, decided_at = ? " +
            "WHERE no = ? AND state = 'pending'",
            state,
            actorName,
            NowText(),
            ParseApprovalNo(row.ApprovalNo));
        return FindApproval(row.ApprovalNo)!;
    }

    // Marks an approved reference used. Returns the used row; any other state
    // refuses so an action can never run on an unapproved or spent reference.
    public PlatformApprovalResponse ConsumeApproval(
        string? approvalNo, string? action, string? subject, string? actor)
    {
        EnsureReady();
        var row = FindApproval(approvalNo)
            ?? throw new ConfigurationRefusalException(404, "Approval · not found");
        if (row.State == "expired")
        {
            ExpireApproval(row);
            throw new ConfigurationRefusalException(422, "Approval · expired");
        }
        if (row.State == "used")
        {
            throw new ConfigurationRefusalException(409, "Approval · already decided");
        }
        if (row.State != "approved")
        {
            throw new ConfigurationRefusalException(422, "Approval · required");
        }
        var wantedAction = (action ?? string.Empty).Trim().ToLowerInvariant();
        var wantedSubject = (subject ?? string.Empty).Trim().ToLowerInvariant();
        if (!string.Equals(row.Action, wantedAction, StringComparison.Ordinal)
            || !string.Equals(row.Subject, wantedSubject, StringComparison.Ordinal))
        {
            throw new ConfigurationRefusalException(422, "Approval · required");
        }
        _db.Exec(
            "UPDATE platform_approvals SET state = 'used', used_by = ?, used_at = ? " +
            "WHERE no = ? AND state = 'approved'",
            Actor(actor),
            NowText(),
            ParseApprovalNo(row.ApprovalNo));
        return FindApproval(row.ApprovalNo)!;
    }

    public PlatformApprovalListResponse ListApprovals(string? state = null)
    {
        EnsureReady();
        var wanted = (state ?? string.Empty).Trim().ToLowerInvariant();
        var rows = new List<PlatformApprovalResponse>();
        foreach (var row in _db.Exec(
                     "SELECT no, action, subject, reason, state, requested_by, requested_at, expires_at, " +
                     "decided_by, decided_at, used_by, used_at FROM platform_approvals ORDER BY no DESC LIMIT 100")
                     .Rows)
        {
            var approval = ToApproval(row);
            if (wanted.Length == 0 || string.Equals(approval.State, wanted, StringComparison.Ordinal))
            {
                rows.Add(approval);
            }
        }
        return new PlatformApprovalListResponse(rows.Count, rows);
    }

    public PlatformApprovalResponse? FindApproval(string? approvalNo)
    {
        EnsureReady();
        var no = ParseApprovalNo(approvalNo);
        if (no <= 0)
        {
            return null;
        }
        var rows = _db.Exec(
            "SELECT no, action, subject, reason, state, requested_by, requested_at, expires_at, " +
            "decided_by, decided_at, used_by, used_at FROM platform_approvals WHERE no = ?",
            no).Rows;
        return rows.Count == 0 ? null : ToApproval(rows[0]);
    }

    private PlatformApprovalResponse? ReadApproval(long no)
    {
        var rows = _db.Exec(
            "SELECT no, action, subject, reason, state, requested_by, requested_at, expires_at, " +
            "decided_by, decided_at, used_by, used_at FROM platform_approvals WHERE no = ?",
            no).Rows;
        return rows.Count == 0 ? null : ToApproval(rows[0]);
    }

    private PlatformApprovalResponse ToApproval(TenantSqlRow row)
    {
        var state = row.GetString("state");
        var expiresAt = row.GetString("expires_at");
        if (string.Equals(state, "pending", StringComparison.Ordinal)
            && DateTimeOffset.TryParse(
                expiresAt,
                CultureInfo.InvariantCulture,
                DateTimeStyles.RoundtripKind,
                out var expiry)
            && expiry <= _clock().ToUniversalTime())
        {
            state = "expired";
        }
        return new PlatformApprovalResponse(
            FormatApprovalNo(row.GetInt64("no")),
            row.GetString("action"),
            row.GetString("subject"),
            row.GetString("reason"),
            state,
            row.GetString("requested_by"),
            row.GetString("requested_at"),
            expiresAt,
            row.GetString("decided_by"),
            row.GetString("decided_at"),
            row.GetString("used_by"),
            row.GetString("used_at"));
    }

    private void ExpireApproval(PlatformApprovalResponse row)
        => _db.Exec(
            "UPDATE platform_approvals SET state = 'expired' WHERE no = ? AND state = 'pending'",
            ParseApprovalNo(row.ApprovalNo));

    public static string FormatApprovalNo(long no) => "AP-" + no.ToString("D4", CultureInfo.InvariantCulture);

    public static long ParseApprovalNo(string? approvalNo)
    {
        var raw = (approvalNo ?? string.Empty).Trim();
        if (raw.StartsWith("AP-", StringComparison.OrdinalIgnoreCase))
        {
            raw = raw[3..];
        }
        return long.TryParse(raw, NumberStyles.None, CultureInfo.InvariantCulture, out var no) && no > 0
            ? no
            : 0;
    }

    // ------------------------------------------------------------- audit

    public PlatformAuditRow AppendAudit(PlatformAuditRequest? request)
    {
        EnsureReady();
        var actor = Actor(request?.Actor);
        var role = Trim(request?.Role, 32);
        var action = Trim(request?.Action, 160);
        if (action.Length == 0)
        {
            throw new ConfigurationRefusalException(400, "Audit · action required");
        }
        var subject = Trim(request?.Subject, 120);
        var detail = Trim(request?.Detail, 500);
        var at = NowText();
        _db.Exec(
            "INSERT INTO platform_audit(at, actor, role, action, subject, detail) VALUES (?, ?, ?, ?, ?, ?)",
            at,
            actor,
            role,
            action,
            subject,
            detail);
        var id = _db.Exec("SELECT last_insert_rowid() AS id").Rows[0].GetInt64("id");
        return new PlatformAuditRow(id, at, actor, role, action, subject, detail);
    }

    public PlatformAuditListResponse ListAudit(int limit = 100, string? subject = null)
    {
        EnsureReady();
        var capped = Math.Clamp(limit, 1, 200);
        var wanted = (subject ?? string.Empty).Trim().ToLowerInvariant();
        var rows = new List<PlatformAuditRow>();
        var result = wanted.Length == 0
            ? _db.Exec(
                "SELECT id, at, actor, role, action, subject, detail FROM platform_audit ORDER BY id DESC LIMIT " +
                capped.ToString(CultureInfo.InvariantCulture))
            : _db.Exec(
                "SELECT id, at, actor, role, action, subject, detail FROM platform_audit " +
                "WHERE subject = ? ORDER BY id DESC LIMIT " + capped.ToString(CultureInfo.InvariantCulture),
                wanted);
        foreach (var row in result.Rows)
        {
            rows.Add(new PlatformAuditRow(
                row.GetInt64("id"),
                row.GetString("at"),
                row.GetString("actor"),
                row.GetString("role"),
                row.GetString("action"),
                row.GetString("subject"),
                row.GetString("detail")));
        }
        return new PlatformAuditListResponse(rows.Count, rows);
    }

    // -------------------------------------------------- lifecycle events

    public PlatformLifecycleEventRow AppendLifecycleEvent(PlatformLifecycleEventRequest? request)
    {
        EnsureReady();
        var tenant = (request?.Tenant ?? string.Empty).Trim().ToLowerInvariant();
        if (tenant.Length == 0)
        {
            throw new ConfigurationRefusalException(400, "Shop state · unreadable");
        }
        var actor = Actor(request?.Actor);
        var at = NowText();
        _db.Exec(
            "INSERT INTO platform_lifecycle_events(at, tenant, from_state, to_state, reason_code, invoice_no, note, actor, approval_no) " +
            "VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?)",
            at,
            tenant,
            TenantLifecycle.Normalize(request?.FromState),
            TenantLifecycle.Normalize(request?.ToState),
            Trim(request?.ReasonCode, 32),
            Trim(request?.InvoiceNo, 64),
            Trim(request?.Note, 500),
            actor,
            Trim(request?.ApprovalNo, 16));
        var id = _db.Exec("SELECT last_insert_rowid() AS id").Rows[0].GetInt64("id");
        return new PlatformLifecycleEventRow(
            id,
            at,
            tenant,
            TenantLifecycle.Normalize(request?.FromState),
            TenantLifecycle.Normalize(request?.ToState),
            Trim(request?.ReasonCode, 32),
            Trim(request?.InvoiceNo, 64),
            Trim(request?.Note, 500),
            actor,
            Trim(request?.ApprovalNo, 16));
    }

    public PlatformLifecycleEventListResponse ListLifecycleEvents(string? tenant = null, int limit = 100)
    {
        EnsureReady();
        var capped = Math.Clamp(limit, 1, 200);
        var wanted = (tenant ?? string.Empty).Trim().ToLowerInvariant();
        var sql = "SELECT id, at, tenant, from_state, to_state, reason_code, invoice_no, note, actor, approval_no " +
                  "FROM platform_lifecycle_events ";
        var rows = new List<PlatformLifecycleEventRow>();
        var result = wanted.Length == 0
            ? _db.Exec(sql + "ORDER BY id DESC LIMIT " + capped.ToString(CultureInfo.InvariantCulture))
            : _db.Exec(
                sql + "WHERE tenant = ? ORDER BY id DESC LIMIT " + capped.ToString(CultureInfo.InvariantCulture),
                wanted);
        foreach (var row in result.Rows)
        {
            rows.Add(new PlatformLifecycleEventRow(
                row.GetInt64("id"),
                row.GetString("at"),
                row.GetString("tenant"),
                row.GetString("from_state"),
                row.GetString("to_state"),
                row.GetString("reason_code"),
                row.GetString("invoice_no"),
                row.GetString("note"),
                row.GetString("actor"),
                row.GetString("approval_no")));
        }
        return new PlatformLifecycleEventListResponse(rows.Count, rows);
    }

    private string NowText() => _clock().ToUniversalTime().ToString("O", CultureInfo.InvariantCulture);

    private static string Actor(string? actor)
    {
        var trimmed = (actor ?? string.Empty).Trim();
        if (trimmed.Length == 0)
        {
            trimmed = "platform";
        }
        return trimmed.Length > 160 ? trimmed[..160] : trimmed;
    }

    private static string Trim(string? value, int max)
    {
        var trimmed = (value ?? string.Empty).Trim();
        return trimmed.Length > max ? trimmed[..max] : trimmed;
    }
}
