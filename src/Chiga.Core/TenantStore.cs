namespace Chiga.Core;

/// <summary>
/// The tenant's own SQLite store: migrations, health, metadata, audit events
/// and the snapshot used for R2 backup and restore. Every call is scoped to one
/// tenant id; a snapshot from another tenant is refused.
/// </summary>
public sealed class TenantStore
{
    private readonly ITenantSqlDatabase _db;
    private readonly Func<DateTimeOffset> _clock;

    public string TenantId { get; }

    public TenantStore(ITenantSqlDatabase db, string tenantId, Func<DateTimeOffset>? clock = null)
    {
        _db = db ?? throw new ArgumentNullException(nameof(db));
        if (string.IsNullOrWhiteSpace(tenantId))
        {
            throw new ArgumentException("Tenant id is required.", nameof(tenantId));
        }
        TenantId = tenantId;
        _clock = clock ?? (() => DateTimeOffset.UtcNow);
    }

    public void Migrate()
    {
        TenantMigrations.ApplyPending(_db, _clock);
    }

    public TenantHealthResponse Health()
    {
        Migrate();

        var applied = 0;
        var latestVersion = 0;
        var latestName = string.Empty;
        var appliedVersions = new HashSet<int>();
        foreach (var row in _db.Exec(
                     "SELECT version, name FROM schema_migrations ORDER BY version").Rows)
        {
            applied++;
            latestVersion = (int)row.GetInt64("version");
            latestName = row.GetString("name");
            appliedVersions.Add(latestVersion);
        }

        var pending = 0;
        foreach (var migration in TenantMigrations.All)
        {
            if (!appliedVersions.Contains(migration.Version))
            {
                pending++;
            }
        }

        // Count only the tables the tenant schema owns; a Durable Object's
        // embedded SQLite also holds host-internal tables beside the schema.
        var present = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var row in _db.Exec("SELECT name FROM sqlite_master WHERE type = 'table'").Rows)
        {
            present.Add(row.GetString("name"));
        }

        var tables = 0;
        foreach (var table in TenantMigrations.OwnedTables())
        {
            if (present.Contains(table))
            {
                tables++;
            }
        }

        var name = GetMetaInternal("name") ?? TenantId;
        var lastBackup = LastCheck("backup");
        var lastRestore = LastCheck("restore");
        var schema = new TenantHealthSchema(
            applied,
            pending,
            latestVersion == 0
                ? "—"
                : TenantMigrations.FormatName(latestVersion, latestName),
            pending == 0);

        return new TenantHealthResponse(
            Tenant: TenantId,
            Name: name,
            Object: $"tenant:{TenantId}",
            State: pending == 0 ? "Healthy" : "Error",
            Schema: schema,
            Storage: new TenantHealthStorage(_db.DatabaseSizeBytes, tables),
            Backup: new TenantHealthBackup(
                lastBackup?.Key,
                lastBackup?.At,
                lastRestore?.At,
                lastRestore?.Ok),
            CheckedAt: Now());
    }

    public string? GetMeta(string key)
    {
        Migrate();
        return GetMetaInternal(key);
    }

    public TenantAdminResponse GetAdmin()
    {
        Migrate();
        return new TenantAdminResponse(
            TenantId,
            GetMeta("name") ?? TenantId,
            GetMeta("tenant.plan") ?? "standard",
            string.Equals(GetMeta("tenant.suspended"), "1", StringComparison.Ordinal),
            GetMeta("tenant.suspended.reason"),
            GetMeta("tenant.suspended.at"),
            GetMeta("tenant.suspended.by"),
            GetMeta("tenant.updated_at") ?? _clock().ToString("O"));
    }

    public bool IsSuspended()
    {
        Migrate();
        return string.Equals(GetMeta("tenant.suspended"), "1", StringComparison.Ordinal);
    }

    public TenantAdminResponse UpdateAdmin(TenantAdminUpdateRequest? request, string? actor)
    {
        Migrate();
        if (request is null)
        {
            throw new ConfigurationRefusalException(400, "Tenant · unreadable");
        }
        var actorName = (actor ?? request.Actor ?? string.Empty).Trim();
        if (actorName.Length == 0 || actorName.Length > 160)
        {
            throw new ConfigurationRefusalException(422, "Tenant · actor required");
        }
        // Validate every supplied field before writing any of them, so a
        // refused edit never leaves half of it behind (CHIGA-D-152).
        var name = request.Name?.Trim();
        if (name is not null && (name.Length == 0 || name.Length > 160))
        {
            throw new ConfigurationRefusalException(422, "Tenant · name invalid");
        }
        var plan = request.Plan?.Trim();
        if (plan is not null && (plan.Length == 0 || plan.Length > 64))
        {
            throw new ConfigurationRefusalException(422, "Tenant · plan invalid");
        }
        var reason = request.Suspended == true ? (request.Reason ?? string.Empty).Trim() : string.Empty;
        if (reason.Length > 500)
        {
            throw new ConfigurationRefusalException(422, "Tenant · reason too long");
        }
        // Every platform edit lands in the shop's own append-only audit trail
        // so the owner can see who changed what and why (CHIGA-D-131). Only
        // fields that actually change are written and audited, so a repeated
        // or retried update is a no-op (CHIGA-D-152).
        var now = _clock().ToUniversalTime().ToString("O");
        var changes = new List<string>();
        if (name is not null && !string.Equals(GetMeta("name"), name, StringComparison.Ordinal))
        {
            PutMeta("name", name);
            changes.Add($"Name → {name}");
        }
        if (plan is not null && !string.Equals(GetMeta("tenant.plan"), plan, StringComparison.Ordinal))
        {
            PutMeta("tenant.plan", plan);
            changes.Add($"Plan → {plan}");
        }
        bool? switched = null;
        if (request.Suspended is not null)
        {
            var suspendedNow = string.Equals(GetMeta("tenant.suspended"), "1", StringComparison.Ordinal);
            if (suspendedNow != request.Suspended.Value)
            {
                switched = request.Suspended.Value;
                if (request.Suspended.Value)
                {
                    PutMeta("tenant.suspended", "1");
                    PutMeta("tenant.suspended.reason", reason);
                    PutMeta("tenant.suspended.at", now);
                    PutMeta("tenant.suspended.by", actorName);
                    changes.Add(reason.Length == 0 ? "Suspended" : $"Suspended · {reason}");
                }
                else
                {
                    PutMeta("tenant.suspended", "0");
                    PutMeta("tenant.suspended.reason", string.Empty);
                    PutMeta("tenant.suspended.at", string.Empty);
                    PutMeta("tenant.suspended.by", actorName);
                    changes.Add("Resumed");
                }
            }
        }
        if (changes.Count > 0)
        {
            PutMeta("tenant.updated_at", now);
            var action = switched is true ? "Suspended"
                : switched is false ? "Resumed"
                : "Edited";
            new AuditTrailStore(_db, _clock).Append(
                actorName,
                "Platform admin",
                action,
                string.Join(" · ", changes),
                null,
                "platform_admin");
        }
        return GetAdmin();
    }

    public void PutMeta(string key, string value)
    {
        Migrate();
        _db.Exec(
            "INSERT INTO tenant_meta(key, value, updated_at) VALUES (?, ?, ?) " +
            "ON CONFLICT(key) DO UPDATE SET value = excluded.value, updated_at = excluded.updated_at",
            key,
            value,
            Now());
    }

    public AuditEventRow AppendAuditEvent(string kind, string payload)
    {
        Migrate();
        var createdAt = Now();
        _db.Exec(
            "INSERT INTO audit_events(kind, payload, created_at) VALUES (?, ?, ?)",
            kind,
            payload,
            createdAt);
        var id = _db.Exec("SELECT last_insert_rowid() AS id").Rows[0].GetInt64("id");
        return new AuditEventRow(id, kind, payload, createdAt);
    }

    public List<AuditEventRow> ListAuditEvents()
    {
        Migrate();
        return ReadAuditEvents();
    }

    public void RecordBackup(string objectKey, string at)
    {
        Migrate();
        _db.Exec(
            "INSERT INTO backup_checks(kind, object_key, checked_at, ok) VALUES (?, ?, ?, ?)",
            "backup",
            objectKey,
            at,
            1);
    }

    public void RecordRestore(string objectKey, string at, bool ok)
    {
        Migrate();
        _db.Exec(
            "INSERT INTO backup_checks(kind, object_key, checked_at, ok) VALUES (?, ?, ?, ?)",
            "restore",
            objectKey,
            at,
            ok ? 1 : 0);
    }

    public TenantSnapshot ExportSnapshot()
    {
        Migrate();

        var schemaVersion = (int)_db.Exec(
            "SELECT COALESCE(MAX(version), 0) AS latest FROM schema_migrations"
        ).Rows[0].GetInt64("latest");

        var meta = new List<TenantMetaRow>();
        foreach (var row in _db.Exec(
                     "SELECT key, value, updated_at FROM tenant_meta ORDER BY key").Rows)
        {
            meta.Add(new TenantMetaRow(
                row.GetString("key"),
                row.GetString("value"),
                row.GetString("updated_at")));
        }

        return new TenantSnapshot(
            Format: 1,
            Tenant: TenantId,
            SchemaVersion: schemaVersion,
            TakenAt: Now(),
            TenantMeta: meta,
            AuditEvents: ReadAuditEvents(),
            AuditTrail: ReadAuditTrail());
    }

    public TenantRestoreResult RestoreSnapshot(TenantSnapshot snapshot, string objectKey)
    {
        Migrate();

        if (snapshot.Format != 1)
        {
            throw new InvalidOperationException("Unsupported tenant snapshot format.");
        }

        if (!string.Equals(snapshot.Tenant, TenantId, StringComparison.Ordinal))
        {
            throw new TenantIsolationException("Snapshot tenant does not match this tenant.");
        }

        var currentVersion = (int)_db.Exec(
            "SELECT COALESCE(MAX(version), 0) AS latest FROM schema_migrations"
        ).Rows[0].GetInt64("latest");

        if (snapshot.SchemaVersion > currentVersion)
        {
            throw new InvalidOperationException("Snapshot schema is newer than this tenant.");
        }

        _db.Exec("DELETE FROM audit_events");
        _db.Exec("DELETE FROM tenant_meta");

        foreach (var row in snapshot.TenantMeta)
        {
            _db.Exec(
                "INSERT INTO tenant_meta(key, value, updated_at) VALUES (?, ?, ?)",
                row.Key,
                row.Value,
                row.UpdatedAt);
        }

        foreach (var row in snapshot.AuditEvents)
        {
            _db.Exec(
                "INSERT INTO audit_events(id, kind, payload, created_at) VALUES (?, ?, ?, ?)",
                row.Id,
                row.Kind,
                row.Payload,
                row.CreatedAt);
        }

        if (snapshot.SchemaVersion >= 24)
        {
            AuditTrailStore.RestoreRows(
                _db,
                snapshot.AuditTrail ?? new List<AuditTrailEntryRow>(),
                _clock);
        }

        var restoredAt = Now();
        RecordRestore(objectKey, restoredAt, true);
        return new TenantRestoreResult(TenantId, objectKey, restoredAt, true);
    }

    private string? GetMetaInternal(string key)
    {
        var rows = _db.Exec("SELECT value FROM tenant_meta WHERE key = ?", key).Rows;
        return rows.Count == 0 ? null : rows[0].GetString("value");
    }

    private List<AuditEventRow> ReadAuditEvents()
    {
        var events = new List<AuditEventRow>();
        foreach (var row in _db.Exec(
                     "SELECT id, kind, payload, created_at FROM audit_events ORDER BY id").Rows)
        {
            events.Add(new AuditEventRow(
                row.GetInt64("id"),
                row.GetString("kind"),
                row.GetString("payload"),
                row.GetString("created_at")));
        }
        return events;
    }

    private List<AuditTrailEntryRow> ReadAuditTrail()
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

    private CheckInfo? LastCheck(string kind)
    {
        var rows = _db.Exec(
            "SELECT object_key, checked_at, ok FROM backup_checks WHERE kind = ? ORDER BY id DESC LIMIT 1",
            kind).Rows;
        if (rows.Count == 0)
        {
            return null;
        }

        var row = rows[0];
        return new CheckInfo(
            row.GetString("object_key"),
            row.GetString("checked_at"),
            row.GetBool("ok"));
    }

    private string Now() => _clock().ToString("O");

    private sealed record CheckInfo(string Key, string At, bool Ok);
}
