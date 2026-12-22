using System.Text.Json;
using Chiga.Core;
using Xunit;

namespace Chiga.Tests;

public class BackupTransferTests
{
    private static readonly DateTimeOffset FixedNow =
        new(2026, 12, 15, 6, 10, 0, TimeSpan.Zero);

    private static AshaimanFixtureDocument ReadFixture()
    {
        var path = FindFixture();
        var json = File.ReadAllText(path);
        var document = JsonSerializer.Deserialize(
            json,
            FixtureJsonContext.Default.AshaimanFixtureDocument);
        Assert.NotNull(document);
        return document!;
    }

    private static string FindFixture()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null)
        {
            var candidate = Path.Combine(
                directory.FullName,
                "docs",
                "product",
                "fixtures",
                "ashaiman-tuesday.json");
            if (File.Exists(candidate))
            {
                return candidate;
            }
            directory = directory.Parent;
        }
        throw new FileNotFoundException("docs/product/fixtures/ashaiman-tuesday.json not found");
    }

    private static SqliteTenantDatabase FixtureTenant()
    {
        var db = new SqliteTenantDatabase();
        new FixtureStore(db, "ashaiman", () => FixedNow).Load(ReadFixture());
        return db;
    }

    private static void SetAllRetention(SqliteTenantDatabase db)
    {
        var retention = new RetentionStore(db, () => FixedNow);
        foreach (var recordClass in RetentionStore.RecordClasses)
        {
            retention.Set(
                new RetentionSetRequest
                {
                    RecordClass = recordClass,
                    PeriodMonths = RetentionStore.StatutoryFloorMonths,
                    EffectiveFrom = "2026-11-01",
                    Authority = "counsel",
                },
                "owner");
        }
    }

    private static void AssertRefused(Action action, int status, string state)
    {
        var refused = Assert.Throws<ConfigurationRefusalException>(action);
        Assert.Equal(status, refused.Status);
        Assert.Equal(state, refused.State);
    }

    [Fact]
    public void Export_Import_RoundTrip_Preserves_Both_Identities_And_Verifies()
    {
        using var source = FixtureTenant();
        SetAllRetention(source);
        var sourceStore = new TenantStore(source, "ashaiman", () => FixedNow);
        sourceStore.RecordBackup(
            "tenants/ashaiman/backup.json",
            "2026-12-15T06:00:00.0000000+00:00");
        sourceStore.RecordRestore(
            "tenants/ashaiman/backup.json",
            "2026-12-15T06:05:00.0000000+00:00",
            true);
        var transfer = new TenantTransferStore(source, "ashaiman", () => FixedNow);
        var package = transfer.Export();

        Assert.Equal(2, package.Format);
        Assert.Equal("ashaiman", package.Tenant);
        Assert.Equal(28, package.SchemaVersion);
        Assert.Equal(96, package.TableCount);
        Assert.Equal(96, package.Tables.Count);
        Assert.True(package.RowCount > 0);
        Assert.Equal(64, package.Checksum.Length);
        Assert.Contains(package.Tables, table => table.Name == "fixture_days");
        Assert.Contains(package.Tables, table => table.Name == "production_telemetry_events");
        Assert.Contains(package.Tables, table => table.Name == "configuration_retention_policies");
        var second = transfer.Export();
        Assert.Equal(package.Checksum, second.Checksum);
        var sourceSummary = transfer.Summary();
        Assert.Equal("verified", sourceSummary.State);
        Assert.Equal("Verified", sourceSummary.StateLabel);
        Assert.Equal("format 2 · 96 tables", sourceSummary.SnapshotLabel);
        Assert.Equal("15 Dec 06:00 · format 2", sourceSummary.BackupLabel);
        Assert.Equal("15 Dec 06:05 · Verified", sourceSummary.RestoreLabel);
        Assert.Equal("6 of 6 set", sourceSummary.RetentionLabel);
        Assert.Equal("Allowed", sourceSummary.PurgeLabel);
        Assert.Equal(2, sourceSummary.Checks.Count);
        Assert.Equal(
            "Check · 475 + 45 + 22 + 0 + 458 = 1,000 bags",
            sourceSummary.Checks[0].Label);
        Assert.Equal(
            "Check · 6,155.00 + 85.00 short = 6,240.00 value loaded",
            sourceSummary.Checks[1].Label);
        Assert.All(sourceSummary.Checks, check => Assert.True(check.Holds));

        using var target = new SqliteTenantDatabase();
        var import = new TenantTransferStore(target, "ashaiman", () => FixedNow).Import(package);
        Assert.Equal("ashaiman", import.Tenant);
        Assert.Equal("ashaiman", import.SourceTenant);
        Assert.Equal(2, import.Format);
        Assert.Equal(95, import.Tables);
        Assert.True(import.Rows > 0);
        Assert.True(import.Verified);
        Assert.Equal(2, import.Checks.Count);
        Assert.Equal(
            "Check · 475 + 45 + 22 + 0 + 458 = 1,000 bags",
            import.Checks[0].Label);
        Assert.Equal("1,000", import.Checks[0].Value);
        Assert.Equal(
            "Check · 6,155.00 + 85.00 short = 6,240.00 value loaded",
            import.Checks[1].Label);
        Assert.Equal("6,240.00", import.Checks[1].Value);
        Assert.All(import.Checks, check => Assert.True(check.Holds));

        var close = new FixtureStore(target, "ashaiman", () => FixedNow)
            .GetDayClose("2026-12-01");
        Assert.NotNull(close);
        Assert.Equal(1000, close!.ProducedBags);
        Assert.True(close.Bags.Balanced);
        Assert.True(close.Money.Balanced);
        Assert.Equal(624000, close.Money.LeftMinorOrQty);
        Assert.Equal(
            "Ashaiman Pure Water",
            new TenantStore(target, "ashaiman", () => FixedNow).GetMeta("name"));
        var health = new TenantStore(target, "ashaiman", () => FixedNow).Health();
        Assert.Equal(28, health.Schema.Applied);
        Assert.Equal(96, health.Storage.Tables);
        Assert.True(health.Backup.RestoreOk);
        var targetSummary = new TenantTransferStore(target, "ashaiman", () => FixedNow).Summary();
        Assert.Equal("verified", targetSummary.State);
        Assert.Equal("Verified", targetSummary.StateLabel);
        Assert.Equal("15 Dec 06:00 · format 2", targetSummary.BackupLabel);
        Assert.Equal("6 of 6 set", targetSummary.RetentionLabel);
        Assert.Equal("Allowed", targetSummary.PurgeLabel);
    }

    [Fact]
    public void Full_Backup_Restores_Live_Tenant_In_Place_And_Verifies_Non_Fixture_Invariants()
    {
        using var db = new SqliteTenantDatabase();
        TenantMigrations.ApplyPending(db, () => FixedNow);
        SetAllRetention(db);
        var store = new TenantStore(db, "tema", () => FixedNow);
        store.PutMeta("name", "Tema Pure Water");
        var cashBook = new CashBookStore(db, () => FixedNow);
        cashBook.OpenAccount(new MoneyAccountOpenRequest
        {
            Code = "CASH-01",
            Name = "Cash box",
            Kind = "Cash",
            Currency = "GHS",
            FloatTargetMinor = 0,
        }, "owner");
        cashBook.PostMovement(new MoneyMovementPostRequest
        {
            AccountCode = "CASH-01",
            Reason = "Opening float",
            Direction = "In",
            BusinessDate = "2026-12-15",
            AmountMinor = 50_000,
        }, "owner");
        store.RecordBackup("tenants/tema/backup.json", "2026-12-15T06:00:00.0000000+00:00");

        var transfer = new TenantTransferStore(db, "tema", () => FixedNow);
        var package = transfer.Export();
        Assert.Equal(2, package.Format);
        Assert.Equal(96, package.TableCount);

        store.PutMeta("name", "Mutated name");
        store.PutMeta("stale", "after backup");
        cashBook.OpenAccount(new MoneyAccountOpenRequest
        {
            Code = "CASH-02",
            Name = "Second box",
            Kind = "Cash",
            Currency = "GHS",
            FloatTargetMinor = 0,
        }, "owner");

        AssertRefused(
            () => transfer.RestoreInPlace(package with { Checksum = new string('0', 64) },
                "tenants/tema/backup.json"),
            422,
            "Backup · checksum mismatch");
        Assert.Equal("Mutated name", store.GetMeta("name"));

        var restored = transfer.RestoreInPlace(package, "tenants/tema/backup.json");
        Assert.True(restored.Ok);
        Assert.Equal("tema", restored.Tenant);
        Assert.Equal("Tema Pure Water", store.GetMeta("name"));
        Assert.Null(store.GetMeta("stale"));
        var accounts = cashBook.ListAccounts();
        Assert.Single(accounts.Accounts);
        Assert.Equal("CASH-01", accounts.Accounts[0].Code);
        Assert.Equal(50_000, accounts.Accounts[0].BalanceMinor);

        var checks = transfer.ReadIdentityChecks();
        Assert.Equal(4, checks.Count);
        Assert.All(checks, check => Assert.True(check.Holds, check.Label));
        Assert.Contains(checks, check => check.Label.Contains("tables present"));
        var summary = transfer.Summary();
        Assert.Equal("verified", summary.State);
        Assert.Equal("Verified", summary.StateLabel);
        Assert.Equal("format 2 · 96 tables", summary.SnapshotLabel);
        Assert.EndsWith(" · Verified", summary.RestoreLabel);
        Assert.All(summary.Checks, check => Assert.True(check.Holds));

        using var target = new SqliteTenantDatabase();
        var imported = new TenantTransferStore(target, "tema", () => FixedNow).Import(package);
        Assert.True(imported.Verified);
        Assert.Equal(4, imported.Checks.Count);
        Assert.All(imported.Checks, check => Assert.True(check.Holds, check.Label));
    }

    [Fact]
    public void Import_Refuses_Blank_Retention_NonEmpty_Target_Mismatch_Checksum_And_Format()
    {
        using var blankSource = FixtureTenant();
        var blankTransfer = new TenantTransferStore(blankSource, "ashaiman", () => FixedNow);
        var blankSummary = blankTransfer.Summary();
        Assert.Equal("blocked", blankSummary.State);
        Assert.Equal("Blocked", blankSummary.StateLabel);
        Assert.Equal("Blank · purge withheld", blankSummary.RetentionLabel);
        Assert.Equal("Withheld", blankSummary.PurgeLabel);
        AssertRefused(
            () => new RetentionStore(blankSource, () => FixedNow).CheckPurge(),
            409,
            "Retention · not configured");
        var blankPackage = blankTransfer.Export();
        using var blankTarget = new SqliteTenantDatabase();
        AssertRefused(
            () => new TenantTransferStore(blankTarget, "ashaiman", () => FixedNow).Import(blankPackage),
            409,
            "Retention · not configured");
        Assert.Equal(
            0,
            blankTarget.Exec("SELECT COUNT(*) AS n FROM fixture_days").Rows[0].GetInt64("n"));

        using var source = FixtureTenant();
        SetAllRetention(source);
        var package = new TenantTransferStore(source, "ashaiman", () => FixedNow).Export();

        using var target = new SqliteTenantDatabase();
        var targetTransfer = new TenantTransferStore(target, "ashaiman", () => FixedNow);
        targetTransfer.Import(package);
        AssertRefused(
            () => targetTransfer.Import(package),
            409,
            "Backup · target not empty");

        using var other = new SqliteTenantDatabase();
        AssertRefused(
            () => new TenantTransferStore(other, "tema", () => FixedNow).Import(package),
            409,
            "Backup · tenant mismatch");

        using var tamperedDb = new SqliteTenantDatabase();
        var tampered = package with { Checksum = new string('0', 64) };
        AssertRefused(
            () => new TenantTransferStore(tamperedDb, "ashaiman", () => FixedNow).Import(tampered),
            422,
            "Backup · checksum mismatch");

        using var missingDb = new SqliteTenantDatabase();
        var missing = package with
        {
            Tables = package.Tables.Where(table => table.Name != "fixture_days").ToList(),
        };
        AssertRefused(
            () => new TenantTransferStore(missingDb, "ashaiman", () => FixedNow).Import(missing),
            422,
            "Backup · table missing");

        using var formatDb = new SqliteTenantDatabase();
        AssertRefused(
            () => new TenantTransferStore(formatDb, "ashaiman", () => FixedNow)
                .Import(package with { Format = 1 }),
            422,
            "Backup · format invalid");

        using var newerDb = new SqliteTenantDatabase();
        AssertRefused(
            () => new TenantTransferStore(newerDb, "ashaiman", () => FixedNow)
                .Import(package with { SchemaVersion = 99 }),
            422,
            "Backup · newer schema");

        using var nullDb = new SqliteTenantDatabase();
        AssertRefused(
            () => new TenantTransferStore(nullDb, "ashaiman", () => FixedNow).Import(null),
            400,
            "Backup · unreadable");
    }

    [Fact]
    public void Retention_Purge_Gate_Refuses_Blank_And_Allows_Answered_Classes()
    {
        using var db = FixtureTenant();
        var retention = new RetentionStore(db, () => FixedNow);
        AssertRefused(() => retention.CheckPurge(), 409, "Retention · not configured");
        SetAllRetention(db);

        var purge = retention.CheckPurge();
        Assert.False(purge.Blocked);
        Assert.Equal("ready", purge.State);
        Assert.Equal("Ready", purge.StateLabel);
        Assert.Equal("Retention gate · no rows removed", purge.Note);
        Assert.Equal(6, purge.Classes.Count);
        Assert.All(purge.Classes, item =>
        {
            Assert.Equal(72, item.PeriodMonths);
            Assert.Equal("2020-12-15", item.CutoffDate);
            Assert.Equal("Set", item.StateLabel);
        });
    }

    [Fact]
    public void Audit_Export_Rows_And_Checksum_Tie()
    {
        using var db = FixtureTenant();
        new AuditTrailStore(db, () => FixedNow).Append(
            "Auntie Akos",
            "Recall RC-0001",
            "Raised",
            "Coliform after release",
            "RC-0001",
            "recall");
        var close = new CloseStore(db, () => FixedNow);
        var export = close.ExportAudit("ashaiman");

        Assert.Equal("AUD-0001", export.ExportNo);
        Assert.Equal("ashaiman", export.Tenant);
        Assert.Equal("2000-01-01", export.From);
        Assert.Equal("2026-12-15", export.To);
        Assert.True(export.RowCount > 0);
        Assert.Equal(export.RowCount, export.Rows.Count);
        Assert.Equal(64, export.Checksum.Length);
        Assert.Contains(export.Rows, row =>
            row.Object == "Recall RC-0001" && row.Actor == "Auntie Akos");
        var csv = AuditExportCsv.Render(export.Rows);
        Assert.StartsWith(
            "recorded_at,recorded_label,actor,object,action,reason,document,kind,source\n",
            csv);
        Assert.Equal(export.RowCount + 1, csv.Split('\n', StringSplitOptions.RemoveEmptyEntries).Length);
        Assert.Equal(export.Checksum, AuditExportCsv.Checksum(csv));

        var filtered = close.ExportAudit("ashaiman", "2026-12-01", "2026-12-01");
        Assert.Equal("2026-12-01", filtered.From);
        Assert.Equal("2026-12-01", filtered.To);
        Assert.NotEqual(export.Checksum, filtered.Checksum);
        AssertRefused(
            () => close.ExportAudit("ashaiman", "2026-12-02", "2026-12-01"),
            422,
            "Audit export · period invalid");
        AssertRefused(
            () => close.ExportAudit("ashaiman", "bad-date", null),
            422,
            "Audit export · period invalid");
    }

    [Fact]
    public void Live_Tenant_Summary_Resolves_The_Newest_Posting_Date_Without_A_Fixture()
    {
        using var db = new SqliteTenantDatabase();
        TenantMigrations.ApplyPending(db, () => FixedNow);
        var cashBook = new CashBookStore(db, () => FixedNow);
        cashBook.OpenAccount(new MoneyAccountOpenRequest
        {
            Code = "CASH-01",
            Name = "Cash box",
            Kind = "cash",
            Currency = "GHS",
        }, "owner");
        cashBook.PostMovement(new MoneyMovementPostRequest
        {
            AccountCode = "CASH-01",
            Reason = "Adjustment",
            Direction = "In",
            BusinessDate = "2026-12-10",
            AmountMinor = 50_000,
            Note = "Opening float",
        }, "owner");

        var transfer = new TenantTransferStore(db, "tema", () => FixedNow);
        var checks = transfer.ReadIdentityChecks();
        Assert.Equal(4, checks.Count);
        Assert.All(checks, check => Assert.True(check.Holds, check.Label));
        Assert.Contains(checks, check => check.Label.Contains("tables present"));
        Assert.Contains(checks, check => check.Label.Contains("debits = "));

        var summary = transfer.Summary();
        Assert.Equal("blocked", summary.State);
        Assert.Equal("Blocked", summary.StateLabel);
        Assert.Equal("Blank · purge withheld", summary.RetentionLabel);
        Assert.Equal("Withheld", summary.PurgeLabel);
        Assert.Equal("format 2 · 96 tables", summary.SnapshotLabel);
        Assert.Equal("AUD-0001 · 0 rows", summary.AuditExportLabel);
        Assert.All(summary.Checks, check => Assert.True(check.Holds, check.Label));

        var trial = new ReportingStore(db, () => FixedNow).GetTrialBalance(null, null);
        Assert.Equal("2026-12-10", trial.AsOfDate);
        Assert.Equal(0, trial.DifferenceMinor);
    }
}
