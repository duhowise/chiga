using System.Text.Json;
using Chiga.Core;
using Xunit;

namespace Chiga.Tests;

public class TenantStoreTests
{
    private static readonly DateTimeOffset FixedNow = new(2026, 12, 16, 8, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Migrate_Applies_All_Migrations_Once_And_Health_Reports_Schema()
    {
        using var db = new SqliteTenantDatabase();
        var store = new TenantStore(db, "ashaiman", () => FixedNow);

        store.Migrate();
        store.Migrate();

        var health = store.Health();
        Assert.Equal("ashaiman", health.Tenant);
        Assert.Equal("ashaiman", health.Name);
        Assert.Equal("tenant:ashaiman", health.Object);
        Assert.Equal("Healthy", health.State);
        Assert.Equal(29, health.Schema.Applied);
        Assert.Equal(0, health.Schema.Pending);
        Assert.True(health.Schema.Current);
        Assert.Equal("0029 · ops request errors", health.Schema.Latest);
        Assert.Equal(97, health.Storage.Tables);
        Assert.True(health.Storage.SqliteBytes > 0);
        Assert.Null(health.Backup.LastKey);
        Assert.Null(health.Backup.RestoreVerifiedAt);

        var migrations = db.Exec("SELECT version, name FROM schema_migrations ORDER BY version").Rows;
        Assert.Equal(new long[] { 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16, 17, 18, 19, 20, 21, 22, 23, 24, 25, 26, 27, 28, 29 }, migrations.Select(r => r.GetInt64("version")));
        Assert.Equal(
            new[]
            {
                "tenant_meta",
                "audit_events",
                "backup_checks",
                "access",
                "fixture_day",
                "configuration",
                "pricing_tax_credit",
                "dispatch_masters",
                "production_runs",
                "production_costing",
                "qa_release",
                "batch_traceability",
                "recall_credits",
                "material_ledger",
                "stock_count_transfer",
                "load_out",
                "trip_settlement",
                "approvals",
                "sale_documents",
                "cash_book",
                "receivables",
                "payables_utilities",
                "tax_return",
                "close_audit",
                "rider_handset",
                "rider_sync",
                "ops_alerts",
                "production_telemetry",
                "ops_request_errors",
            },
            migrations.Select(r => r.GetString("name")));
    }

    [Fact]
    public void Tenant_Isolation_Uses_A_Separate_Database_And_Refuses_Foreign_Snapshot()
    {
        using var dbA = new SqliteTenantDatabase();
        using var dbB = new SqliteTenantDatabase();
        var ashaiman = new TenantStore(dbA, "ashaiman", () => FixedNow);
        var tema = new TenantStore(dbB, "tema", () => FixedNow);

        ashaiman.PutMeta("name", "Ashaiman Pure Water");
        tema.PutMeta("name", "Tema Pure Water");
        ashaiman.AppendAuditEvent("smoke", "ashaiman-only");

        Assert.Equal("Ashaiman Pure Water", ashaiman.Health().Name);
        Assert.Equal("Tema Pure Water", tema.Health().Name);
        Assert.Single(ashaiman.ListAuditEvents());
        Assert.Empty(tema.ListAuditEvents());

        var snapshot = ashaiman.ExportSnapshot();
        var refused = Assert.Throws<TenantIsolationException>(
            () => tema.RestoreSnapshot(snapshot, "tenants/tema/backup.json"));
        Assert.Contains("does not match", refused.Message);

        Assert.Equal("Tema Pure Water", tema.GetMeta("name"));
        Assert.Empty(tema.ListAuditEvents());
    }

    [Fact]
    public void Backup_Snapshot_Restore_Returns_Tenant_Data_To_The_Backup_Point()
    {
        using var db = new SqliteTenantDatabase();
        var store = new TenantStore(db, "ashaiman", () => FixedNow);

        store.PutMeta("name", "Ashaiman Pure Water");
        store.AppendAuditEvent("qc", "first");
        var snapshot = store.ExportSnapshot();
        var backupKey = "tenants/ashaiman/backup.json";
        store.RecordBackup(backupKey, snapshot.TakenAt);

        store.PutMeta("name", "Changed later");
        store.AppendAuditEvent("qc", "second");
        Assert.Equal(2, store.ListAuditEvents().Count);

        var restored = store.RestoreSnapshot(snapshot, backupKey);
        Assert.True(restored.Ok);
        Assert.Equal("ashaiman", restored.Tenant);
        Assert.Equal(backupKey, restored.Key);

        Assert.Equal("Ashaiman Pure Water", store.GetMeta("name"));
        var events = store.ListAuditEvents();
        Assert.Single(events);
        Assert.Equal("first", events[0].Payload);

        var health = store.Health();
        Assert.Equal("Ashaiman Pure Water", health.Name);
        Assert.Equal(backupKey, health.Backup.LastKey);
        Assert.Equal(snapshot.TakenAt, health.Backup.LastBackupAt);
        Assert.True(health.Backup.RestoreOk);
        Assert.Equal(restored.RestoredAt, health.Backup.RestoreVerifiedAt);
        Assert.Equal(29, health.Schema.Applied);
        Assert.Equal(0, health.Schema.Pending);
        Assert.Equal(97, health.Storage.Tables);
    }

    [Fact]
    public void Snapshot_Json_Roundtrips_With_Source_Generated_Context()
    {
        using var db = new SqliteTenantDatabase();
        var store = new TenantStore(db, "ashaiman", () => FixedNow);
        store.PutMeta("name", "Ashaiman Pure Water");
        store.AppendAuditEvent("qc", "first");

        var snapshot = store.ExportSnapshot();
        var json = JsonSerializer.Serialize(snapshot, TenantJsonContext.Default.TenantSnapshot);
        Assert.Contains("\"schemaVersion\":29", json);
        Assert.Contains("\"tenant\":\"ashaiman\"", json);

        var copy = JsonSerializer.Deserialize(json, TenantJsonContext.Default.TenantSnapshot);
        Assert.NotNull(copy);
        Assert.Equal(snapshot.Tenant, copy!.Tenant);
        Assert.Equal(snapshot.SchemaVersion, copy.SchemaVersion);
        Assert.Single(copy.TenantMeta);
        Assert.Single(copy.AuditEvents);
    }
}
