using Chiga.Core;
using Xunit;

namespace Chiga.Tests;

public class OpsReminderTests
{
    private static readonly DateTimeOffset FixedNow =
        new(2026, 12, 15, 6, 10, 0, TimeSpan.Zero);

    private static void SeedSources(SqliteTenantDatabase db)
    {
        TenantMigrations.ApplyPending(db, () => FixedNow);

        db.Exec(
            "INSERT INTO payables_suppliers(code, name, type, active, created_by, created_at) " +
            "VALUES ('PLASTIC', 'Plastic Ltd', 'Film', 1, 'Comfort Boateng', '2026-12-01T06:00:00Z')");
        InsertBill(db, "FB-DUE", "PLASTIC", "2026-12-20", 12000, "2026-12-01");
        InsertBill(db, "FB-LATE", "PLASTIC", "2026-12-10", 24000, "2026-12-01");
        InsertBill(db, "FB-FAR", "PLASTIC", "2027-02-15", 36000, "2026-12-01");
        InsertBill(db, "FB-PAID", "PLASTIC", "2026-12-16", 48000, "2026-12-01");
        InsertPayout(db, "PV-0001", "FB-PAID", 48000, "2026-12-02");

        db.Exec(
            "INSERT INTO production_recalls(recall_no, batch_code, run_no, reason, status, " +
            "good_bags, delivered_bags, depot_bags, vehicle_bags, quarantined_bags, wasted_bags, " +
            "cost_per_good_bag_minor, currency, raised_on, raised_at, raised_by, created_at) " +
            "VALUES ('RC-0001', 'B-0412-A', 'R-0411', 'Coliform after release', 'open', " +
            "489, 20, 469, 0, 0, 0, 560, 'GHS', '2026-12-14', '2026-12-14T10:00:00Z', " +
            "'Auntie Akos', '2026-12-14T10:00:00Z')");
        db.Exec(
            "INSERT INTO production_batch_allocations(batch_code, kind, bags, trip_no, stop_seq, " +
            "customer_code, customer_name, vehicle_plate, rider_name, documents, value_minor, " +
            "occurred_on, created_by, created_at) VALUES ('B-0412-A', 'delivered', 10, " +
            "'T-1201-A', 1, 'C-001', 'Maame Serwaa Provisions', 'GT-4521-24', 'Musah', " +
            "'SR-1201-A01', 12000, '2026-12-01', 'Yaw Mensah', '2026-12-01T09:00:00Z')");
        db.Exec(
            "INSERT INTO production_batch_allocations(batch_code, kind, bags, trip_no, stop_seq, " +
            "customer_code, customer_name, vehicle_plate, rider_name, documents, value_minor, " +
            "occurred_on, created_by, created_at) VALUES ('B-0412-A', 'delivered', 10, " +
            "'T-1201-A', 2, 'C-002', 'Golden Spoon Chop Bar', 'GT-4521-24', 'Musah', " +
            "'SR-1201-A02', 12000, '2026-12-01', 'Yaw Mensah', '2026-12-01T09:10:00Z')");

        db.Exec(
            "INSERT INTO dispatch_rider_devices(device_id, rider_code, rider_name, label, " +
            "platform, app_version, status, registered_at, last_seen_at, revoked_at, revoked_by, " +
            "wipe_requested, wipe_requested_at, wipe_requested_by, wiped_at) VALUES " +
            "('dev-musah-01', 'R-001', 'Musah Ibrahim', 'Musah handset', 'web', '1.4.0', " +
            "'revoked', '2026-12-01T08:00:00Z', '2026-12-14T05:00:00Z', " +
            "'2026-12-14T05:00:00Z', 'Yaw Mensah', 1, '2026-12-14T05:00:00Z', " +
            "'Yaw Mensah', NULL)");
    }

    private static void InsertBill(
        SqliteTenantDatabase db,
        string docNo,
        string supplierCode,
        string dueDate,
        long totalMinor,
        string issuedDate)
    {
        db.Exec(
            "INSERT INTO payables_supplier_bills(doc_no, supplier_code, supplier_name, " +
            "description, issued_date, due_date, basis, currency, net_minor, tax_minor, " +
            "total_minor, status, created_by, created_at) VALUES (?, ?, 'Plastic Ltd', " +
            "'Film', ?, ?, 'actual', 'GHS', ?, 0, ?, 'open', 'Comfort Boateng', " +
            "'2026-12-01T06:00:00Z')",
            docNo,
            supplierCode,
            issuedDate,
            dueDate,
            totalMinor,
            totalMinor);
    }

    private static void InsertPayout(
        SqliteTenantDatabase db,
        string voucherNo,
        string billDocNo,
        long amountMinor,
        string businessDate)
    {
        db.Exec(
            "INSERT INTO payables_payouts(voucher_no, bill_doc_no, supplier_code, " +
            "supplier_name, bill_description, amount_minor, discount_minor, currency, " +
            "account_code, account_name, account_kind, business_date, reference, note, " +
            "bill_open_before_minor, bill_open_after_minor, payables_before_minor, " +
            "payables_after_minor, cash_before_minor, cash_after_minor, posted_at, " +
            "posted_by, created_at) VALUES (?, ?, 'PLASTIC', 'Plastic Ltd', 'Film', ?, 0, " +
            "'GHS', 'cash', 'Cash box', 'cash', ?, NULL, NULL, ?, 0, ?, 0, 0, 0, ?, " +
            "'Comfort Boateng', ?)",
            voucherNo,
            billDocNo,
            amountMinor,
            businessDate,
            amountMinor,
            amountMinor,
            $"{businessDate}T08:00:00Z",
            $"{businessDate}T08:00:00Z");
    }

    private static long Count(SqliteTenantDatabase db, string table)
        => db.Exec($"SELECT COUNT(*) AS n FROM {table}").Rows[0].GetInt64("n");

    [Fact]
    public void Sweep_Raises_Due_Bill_Recall_And_Revocation_Reminders()
    {
        using var db = new SqliteTenantDatabase();
        SeedSources(db);
        var store = new OpsStore(db, () => FixedNow);

        var sweep = store.Sweep("0 6 * * *", FixedNow);

        Assert.Equal("0 6 * * *", sweep.Schedule);
        Assert.Equal(4, sweep.Raised);
        Assert.Equal(0, sweep.Existing);
        Assert.Equal(0, sweep.Resolved);
        Assert.Equal(4, sweep.OpenCount);
        Assert.Equal(4, sweep.Rows.Count);
        Assert.Equal(
            new[] { "bill_due", "bill_due", "recall_follow_up", "revocation_expiry" },
            sweep.Rows.Select(row => row.Kind).OrderBy(kind => kind).ToArray());
        var due = sweep.Rows.Single(row => row.Subject == "FB-DUE · PLASTIC");
        Assert.Equal("Bill due", due.KindLabel);
        Assert.Equal("Due 20 Dec 2026", due.Basis);
        Assert.Equal("Open", due.StateLabel);
        Assert.Equal("2026-12-20", due.DueOn);
        var late = sweep.Rows.Single(row => row.Subject == "FB-LATE · PLASTIC");
        Assert.Equal("Overdue · 10 Dec 2026", late.Basis);
        Assert.DoesNotContain(sweep.Rows, row => row.Subject.StartsWith("FB-FAR"));
        Assert.DoesNotContain(sweep.Rows, row => row.Subject.StartsWith("FB-PAID"));
        var recall = sweep.Rows.Single(row => row.Kind == OpsStore.RecallFollowUpKind);
        Assert.Equal("Recall follow-up", recall.KindLabel);
        Assert.Equal("RC-0001 · B-0412-A", recall.Subject);
        Assert.Equal("2 stops pending", recall.Basis);
        var revocation = sweep.Rows.Single(row => row.Kind == OpsStore.RevocationExpiryKind);
        Assert.Equal("Revocation expiry", revocation.KindLabel);
        Assert.Equal("dev-musah-01", revocation.Subject);
        Assert.Equal("Wipe pending · 14 Dec 2026", revocation.Basis);

        var list = store.List();
        Assert.Equal(4, list.OpenCount);
        Assert.Equal(0, list.ClearCount);
        Assert.Equal("15 Dec 2026", list.AsOfLabel);
        Assert.Equal(FixedNow.ToString("O"), list.LastSweptAt);
        Assert.Equal("15 Dec 06:10", list.LastSweptLabel);
        Assert.Equal(
            "Check · 4 open + 0 clear = 4 alerts",
            list.Checks.Single().Label);
        Assert.True(list.Checks.Single().Holds);
    }

    [Fact]
    public void Sweep_Is_Idempotent_And_Clears_Reminders_When_Facts_Clear()
    {
        using var db = new SqliteTenantDatabase();
        SeedSources(db);
        var store = new OpsStore(db, () => FixedNow);

        var first = store.Sweep("0 6 * * *", FixedNow);
        Assert.Equal(4, first.Raised);
        var replay = store.Sweep("0 6 * * *", FixedNow);
        Assert.Equal(0, replay.Raised);
        Assert.Equal(4, replay.Existing);
        Assert.Equal(0, replay.Resolved);
        Assert.Equal(4, replay.OpenCount);
        Assert.Equal(4, Count(db, "ops_alerts"));

        InsertPayout(db, "PV-0002", "FB-DUE", 12000, "2026-12-15");
        InsertPayout(db, "PV-0003", "FB-LATE", 24000, "2026-12-15");
        db.Exec(
            "UPDATE dispatch_rider_devices SET status = 'wiped', wiped_at = '2026-12-15T06:05:00Z' " +
            "WHERE device_id = 'dev-musah-01'");
        db.Exec(
            "INSERT INTO production_recall_notices(recall_no, stop_id, outcome, bags, note, " +
            "noted_at, noted_by) SELECT 'RC-0001', id, 'told', NULL, NULL, " +
            "'2026-12-15T06:06:00Z', 'Auntie Akos' FROM production_batch_allocations " +
            "WHERE batch_code = 'B-0412-A' AND kind = 'delivered'");

        var cleared = store.Sweep("0 6 * * *", FixedNow);
        Assert.Equal(0, cleared.Raised);
        Assert.Equal(0, cleared.Existing);
        Assert.Equal(4, cleared.Resolved);
        Assert.Equal(0, cleared.OpenCount);
        Assert.Empty(cleared.Rows);
        Assert.Equal(4, Count(db, "ops_alerts"));
        var list = store.List();
        Assert.Equal(0, list.OpenCount);
        Assert.Equal(4, list.ClearCount);
        Assert.All(list.Rows, row => Assert.Equal("Clear", row.StateLabel));
        Assert.All(list.Rows, row => Assert.Equal("resolved", row.State));
    }

    [Fact]
    public void Sweep_Writes_Only_Ops_Alerts_And_No_Ledger_Rows()
    {
        using var db = new SqliteTenantDatabase();
        SeedSources(db);
        var store = new OpsStore(db, () => FixedNow);
        var ledgerTables = new[]
        {
            "payables_supplier_bills", "payables_payouts", "money_movements",
            "stock_movements", "sale_documents", "trip_settlements",
            "production_recall_notices", "production_batch_allocations",
            "dispatch_rider_devices", "audit_events", "audit_trail", "access_sessions",
        };
        var before = ledgerTables.ToDictionary(table => table, table => Count(db, table));

        store.Sweep("0 6 * * *", FixedNow);
        store.Sweep("0 6 * * *", FixedNow);

        foreach (var table in ledgerTables)
        {
            Assert.Equal(before[table], Count(db, table));
        }
        Assert.Equal(4, Count(db, "ops_alerts"));
    }

    [Fact]
    public void List_Reports_Empty_State_With_A_Holding_Check()
    {
        using var db = new SqliteTenantDatabase();
        var store = new OpsStore(db, () => FixedNow);

        var list = store.List();

        Assert.Equal(0, list.OpenCount);
        Assert.Equal(0, list.ClearCount);
        Assert.Empty(list.Rows);
        Assert.Equal(string.Empty, list.LastSweptAt);
        Assert.Equal("Never", list.LastSweptLabel);
        Assert.Equal("Check · 0 open + 0 clear = 0 alerts", list.Checks.Single().Label);
        Assert.True(list.Checks.Single().Holds);
    }

    [Fact]
    public void Watchdog_Reports_Healthy_Current_Passing_And_Valid()
    {
        var now = new DateTimeOffset(2026, 12, 15, 6, 10, 0, TimeSpan.Zero);
        var health = OpsWatchdog.Evaluate(
            now,
            new DateTimeOffset(2026, 12, 15, 6, 0, 0, TimeSpan.Zero),
            "0 6 * * *",
            "tenant:ashaiman",
            1,
            1,
            3,
            "ashaiman.example.test",
            "2027-03-14");

        Assert.Equal("healthy", health.State);
        Assert.Equal("Healthy", health.StateLabel);
        Assert.Equal("15 Dec 2026", health.CheckedAtLabel);
        Assert.Equal(4, health.Checks.Count);
        Assert.Equal(
            new[] { "Worker", "Cron", "Health check", "SSL certificate" },
            health.Checks.Select(check => check.Check).ToArray());
        Assert.Equal(
            new[] { "Healthy", "Current", "Passing", "Valid" },
            health.Checks.Select(check => check.StateLabel).ToArray());
        Assert.All(health.Checks, check => Assert.True(check.Ok));
        Assert.Equal("tenant:ashaiman", health.HealthTarget);
        Assert.Equal(3, health.OpenAlerts);
        Assert.Equal(89, health.Ssl.DaysLeft);
        Assert.Equal("14 Mar 2027 · 89 days", health.Checks[3].Observed);
        Assert.Equal(OpsWatchdog.Note, health.Note);
    }

    [Fact]
    public void Watchdog_Reports_Stale_Cron_Failing_Health_And_Expiring_Ssl()
    {
        var now = new DateTimeOffset(2026, 12, 15, 8, 30, 0, TimeSpan.Zero);
        var health = OpsWatchdog.Evaluate(
            now,
            new DateTimeOffset(2026, 12, 14, 6, 0, 0, TimeSpan.Zero),
            "0 6 * * *",
            "tenant:ashaiman",
            1,
            0,
            4,
            "ashaiman.example.test",
            "2027-01-05");

        Assert.Equal("degraded", health.State);
        Assert.Equal("Degraded", health.StateLabel);
        Assert.Equal("stale", health.Cron.State);
        Assert.Equal("Stale", health.Cron.StateLabel);
        Assert.Equal("14 Dec 06:00 · 26 h", health.Cron.LastRunLabel);
        Assert.Equal("failing", health.Checks[2].State);
        Assert.Equal("503", health.Checks[2].Observed);
        Assert.Equal("expiring", health.Ssl.State);
        Assert.Equal(21, health.Ssl.DaysLeft);
        Assert.Equal("5 Jan 2027 · 21 days", health.Checks[3].Observed);
        Assert.False(health.Checks[1].Ok);
        Assert.False(health.Checks[2].Ok);
        Assert.False(health.Checks[3].Ok);
    }

    [Fact]
    public void Watchdog_Treats_Expired_Or_Unknown_Ssl_And_Never_Cron_As_Degraded()
    {
        var now = new DateTimeOffset(2026, 12, 15, 6, 10, 0, TimeSpan.Zero);
        var expired = OpsWatchdog.Evaluate(
            now,
            now,
            "0 6 * * *",
            "tenant:ashaiman",
            1,
            1,
            0,
            "ashaiman.example.test",
            "2026-12-01");
        Assert.Equal("degraded", expired.State);
        Assert.Equal("expired", expired.Ssl.State);
        Assert.Equal("Expired", expired.Ssl.StateLabel);
        Assert.False(expired.Ssl.Ok);

        var unknown = OpsWatchdog.Evaluate(
            now,
            now,
            "0 6 * * *",
            "tenant:ashaiman",
            1,
            1,
            0,
            null,
            null);
        Assert.Equal("degraded", unknown.State);
        Assert.Equal("unknown", unknown.Ssl.State);
        Assert.Equal("Unknown", unknown.Ssl.StateLabel);
        Assert.Equal("—", unknown.Ssl.Host);
        Assert.Null(unknown.Ssl.DaysLeft);

        var never = OpsWatchdog.Evaluate(
            now,
            null,
            "0 6 * * *",
            "tenant:ashaiman",
            1,
            1,
            0,
            "ashaiman.example.test",
            "2027-03-14");
        Assert.Equal("degraded", never.State);
        Assert.Equal("stale", never.Cron.State);
        Assert.Equal("Never", never.Cron.LastRunLabel);
        Assert.Equal("Never", never.Checks[1].Observed);
    }

    [Fact]
    public void Watchdog_Degrades_When_The_Tenant_Registry_Is_Unreadable()
    {
        var now = new DateTimeOffset(2026, 12, 15, 6, 10, 0, TimeSpan.Zero);
        var health = OpsWatchdog.Evaluate(
            now,
            now,
            "0 6 * * *",
            "—",
            0,
            0,
            0,
            "ashaiman.example.test",
            "2027-03-14",
            registryOk: false);

        Assert.Equal("degraded", health.State);
        Assert.Equal("failing", health.Checks[2].State);
        Assert.Equal("Failing", health.Checks[2].StateLabel);
        Assert.Equal("503", health.Checks[2].Observed);
        Assert.False(health.Checks[2].Ok);
        Assert.Empty(health.Fleet);
    }

    [Fact]
    public void Watchdog_Worker_Check_Fails_When_The_OPS_Store_Cannot_Be_Read()
    {
        var now = new DateTimeOffset(2026, 12, 15, 6, 10, 0, TimeSpan.Zero);
        var health = OpsWatchdog.Evaluate(
            now,
            now,
            "0 6 * * *",
            "tenant:ashaiman",
            1,
            1,
            0,
            "ashaiman.example.test",
            "2027-03-14",
            workerOk: false);

        Assert.Equal("degraded", health.State);
        Assert.Equal("Worker", health.Checks[0].Check);
        Assert.Equal("error", health.Checks[0].State);
        Assert.Equal("Failing", health.Checks[0].StateLabel);
        Assert.Equal("OPS KV unreachable", health.Checks[0].Observed);
        Assert.False(health.Checks[0].Ok);
    }

    [Fact]
    public void Watchdog_Fleet_Flags_Stale_Backups_Sweeps_Schema_And_A_Failed_Drill()
    {
        var now = new DateTimeOffset(2026, 12, 15, 6, 10, 0, TimeSpan.Zero);
        var fleet = OpsWatchdog.EvaluateFleet(
            now,
            new[]
            {
                new OpsTenantSignal(
                    "ashaiman", 0, now.AddHours(-1), now.AddHours(-1)),
                new OpsTenantSignal(
                    "tema", 2, null, now.AddHours(-30)),
            },
            new[]
            {
                new OpsVerificationSignal(
                    "tema", "2026-12-14", "18 checked · 1 failed · 0 not evaluable", 1, true, false),
            });

        Assert.Equal(
            new[] { "Backup", "Sweep", "Schema", "Verification" },
            fleet.Checks.Select(check => check.Check).ToArray());
        Assert.Equal("1 of 2 fresh", fleet.Checks[0].Observed);
        Assert.False(fleet.Checks[0].Ok);
        Assert.Equal("1 of 2 swept", fleet.Checks[1].Observed);
        Assert.False(fleet.Checks[1].Ok);
        Assert.Equal("2 pending · 1 tenants", fleet.Checks[2].Observed);
        Assert.False(fleet.Checks[2].Ok);
        Assert.Equal("0 of 1 hold", fleet.Checks[3].Observed);
        Assert.False(fleet.Checks[3].Ok);
        Assert.Equal(
            new[] { "backup_stale", "sweep_missed", "schema_pending" },
            fleet.Findings.Select(finding => finding.Kind).ToArray());
        Assert.Equal("tema", fleet.Findings[0].Tenant);
        Assert.Equal("Never backed up", fleet.Findings[0].Basis);
        Assert.Equal("Last sweep 14 Dec 00:10 · 30 h", fleet.Findings[1].Basis);
        Assert.Equal("2 pending", fleet.Findings[2].Basis);

        var healthy = OpsWatchdog.EvaluateFleet(
            now,
            new[]
            {
                new OpsTenantSignal(
                    "ashaiman", 0, now.AddHours(-1), now.AddHours(-1)),
            },
            new[]
            {
                new OpsVerificationSignal(
                    "ashaiman", "2026-12-14", "18 checked · 0 failed · 0 not evaluable", 0, true, true),
            });
        Assert.All(healthy.Checks, check => Assert.True(check.Ok));
        Assert.Empty(healthy.Findings);
        Assert.Equal("1 of 1 hold", healthy.Checks[3].Observed);

        var health = OpsWatchdog.Evaluate(
            now,
            now,
            "0 6 * * *",
            "tenant:tema",
            1,
            1,
            0,
            "ashaiman.example.test",
            "2027-03-14",
            fleet: fleet.Checks);
        Assert.Equal("degraded", health.State);
        Assert.Equal(4, health.Fleet.Count);
        Assert.Equal(4, health.Checks.Count);
    }
}
