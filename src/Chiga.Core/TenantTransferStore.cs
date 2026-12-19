using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace Chiga.Core;

/// <summary>
/// Full tenant export and import for backup administration: every schema-owned
/// table is serialised to portable rows, checksummed, and imported only into an
/// empty tenant object with the same tenant id. Restore verification reads the
/// fixture day's two identities back from the imported rows.
/// </summary>
public sealed class TenantTransferStore
{
    public const int ExportFormat = 2;
    public const string ImportNote = "Restore preserves both identities";
    public const string BackupNote =
        "Restore preserves both identities · blank retention withholds purge";
    public const string PurgeNote = "Retention gate · no rows removed";

    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
    private readonly ITenantSqlDatabase _db;
    private readonly string _tenant;
    private readonly Func<DateTimeOffset> _clock;

    public string TenantId => _tenant;

    public TenantTransferStore(
        ITenantSqlDatabase db,
        string tenant,
        Func<DateTimeOffset>? clock = null)
    {
        _db = db ?? throw new ArgumentNullException(nameof(db));
        if (string.IsNullOrWhiteSpace(tenant))
        {
            throw new ArgumentException("Tenant is required.", nameof(tenant));
        }
        _tenant = tenant;
        _clock = clock ?? (() => DateTimeOffset.UtcNow);
    }

    public TenantExportPackage Export()
    {
        TenantMigrations.ApplyPending(_db, _clock);
        var tables = new List<TenantExportTable>();
        var rowCount = 0;
        foreach (var table in ExportTables())
        {
            var columns = ReadColumns(table);
            var rows = new List<List<string?>>();
            foreach (var row in _db.Exec($"SELECT * FROM {QuoteIdent(table)} ORDER BY rowid").Rows)
            {
                var values = new List<string?>(columns.Count);
                foreach (var column in columns)
                {
                    values.Add(ToExportValue(row.Get(column)));
                }
                rows.Add(values);
                rowCount++;
            }
            tables.Add(new TenantExportTable(table, columns, rows));
        }
        var now = _clock().ToUniversalTime().ToString("O", Inv);
        return new TenantExportPackage(
            ExportFormat,
            _tenant,
            LatestSchemaVersion(),
            now,
            tables.Count,
            rowCount,
            ComputeChecksum(tables),
            tables);
    }

    public TenantImportResult Import(TenantExportPackage? package)
    {
        var packageTables = ValidatePackage(package, requireRetention: true, requireEmpty: true);
        var expected = ExportTables().ToList();
        var insertedRows = InsertPrepared(expected, packageTables);
        var now = _clock().ToUniversalTime();
        var nowText = now.ToString("O", Inv);
        var checks = ReadIdentityChecks();
        var verified = checks.Count > 0 && checks.All(check => check.Holds);
        _db.Exec(
            "INSERT INTO backup_checks(kind, object_key, checked_at, ok) VALUES (?, ?, ?, ?)",
            "restore",
            $"ops/import/{_tenant}",
            nowText,
            verified ? 1 : 0);
        return new TenantImportResult(
            _tenant,
            package!.Tenant,
            package.Format,
            expected.Count - 1,
            insertedRows,
            nowText,
            verified,
            checks);
    }

    public TenantRestoreResult RestoreInPlace(TenantExportPackage? package, string objectKey)
    {
        var packageTables = ValidatePackage(package, requireRetention: false, requireEmpty: false);
        var expected = ExportTables().ToList();
        var keptChecks = ReadBackupChecks();
        foreach (var table in expected.AsEnumerable().Reverse())
        {
            _db.Exec($"DROP TABLE IF EXISTS {QuoteIdent(table)}");
        }
        TenantMigrations.ApplyPending(_db, _clock);
        InsertPrepared(expected, packageTables, "backup_checks");
        foreach (var row in keptChecks)
        {
            _db.Exec(
                "INSERT INTO backup_checks(id, kind, object_key, checked_at, ok) " +
                "VALUES (?, ?, ?, ?, ?)",
                row.Id,
                row.Kind,
                row.ObjectKey,
                row.CheckedAt,
                row.Ok);
        }
        var restoredAt = _clock().ToUniversalTime().ToString("O", Inv);
        var checks = ReadIdentityChecks();
        var verified = checks.Count > 0 && checks.All(check => check.Holds);
        _db.Exec(
            "INSERT INTO backup_checks(kind, object_key, checked_at, ok) VALUES (?, ?, ?, ?)",
            "restore",
            objectKey,
            restoredAt,
            verified ? 1 : 0);
        return new TenantRestoreResult(_tenant, objectKey, restoredAt, verified);
    }

    private Dictionary<string, TenantExportTable> ValidatePackage(
        TenantExportPackage? package,
        bool requireRetention,
        bool requireEmpty)
    {
        TenantMigrations.ApplyPending(_db, _clock);
        if (package is null)
        {
            throw new ConfigurationRefusalException(400, "Backup · unreadable");
        }
        if (package.Format != ExportFormat)
        {
            throw new ConfigurationRefusalException(422, "Backup · format invalid");
        }
        if (!string.Equals(package.Tenant, _tenant, StringComparison.OrdinalIgnoreCase))
        {
            throw new ConfigurationRefusalException(409, "Backup · tenant mismatch");
        }
        if (package.SchemaVersion > LatestSchemaVersion())
        {
            throw new ConfigurationRefusalException(422, "Backup · newer schema");
        }
        if (package.Tables is null || package.Tables.Count == 0)
        {
            throw new ConfigurationRefusalException(400, "Backup · unreadable");
        }
        var expected = ExportTables().ToList();
        var expectedSet = new HashSet<string>(expected, StringComparer.OrdinalIgnoreCase);
        var packageTables = new Dictionary<string, TenantExportTable>(
            StringComparer.OrdinalIgnoreCase);
        foreach (var table in package.Tables)
        {
            if (table is null
                || string.IsNullOrWhiteSpace(table.Name)
                || !expectedSet.Contains(table.Name))
            {
                throw new ConfigurationRefusalException(422, "Backup · table invalid");
            }
            if (!packageTables.TryAdd(table.Name, table))
            {
                throw new ConfigurationRefusalException(422, "Backup · table invalid");
            }
        }
        foreach (var table in expected)
        {
            if (!packageTables.ContainsKey(table))
            {
                throw new ConfigurationRefusalException(422, "Backup · table missing");
            }
        }
        if (package.TableCount != expected.Count)
        {
            throw new ConfigurationRefusalException(422, "Backup · table count invalid");
        }
        long totalRows = 0;
        foreach (var table in expected)
        {
            var source = packageTables[table];
            var columns = ReadColumns(table);
            if (source.Columns is null
                || source.Columns.Count != columns.Count
                || !source.Columns.SequenceEqual(columns, StringComparer.OrdinalIgnoreCase))
            {
                throw new ConfigurationRefusalException(422, "Backup · column invalid");
            }
            if (source.Rows is null)
            {
                throw new ConfigurationRefusalException(422, "Backup · row invalid");
            }
            foreach (var row in source.Rows)
            {
                if (row is null || row.Count != columns.Count)
                {
                    throw new ConfigurationRefusalException(422, "Backup · row invalid");
                }
                totalRows++;
            }
        }
        if (package.RowCount != totalRows)
        {
            throw new ConfigurationRefusalException(422, "Backup · row count invalid");
        }
        if (!string.Equals(
                ComputeChecksum(package.Tables),
                package.Checksum ?? string.Empty,
                StringComparison.OrdinalIgnoreCase))
        {
            throw new ConfigurationRefusalException(422, "Backup · checksum mismatch");
        }
        if (requireRetention && !RetentionConfigured(packageTables))
        {
            throw new ConfigurationRefusalException(409, "Retention · not configured");
        }
        if (requireEmpty)
        {
            foreach (var table in expected)
            {
                if (string.Equals(table, "schema_migrations", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }
                var count = _db.Exec($"SELECT COUNT(*) AS n FROM {QuoteIdent(table)}").Rows[0]
                    .GetInt64("n");
                if (count > 0)
                {
                    throw new ConfigurationRefusalException(409, "Backup · target not empty");
                }
            }
        }
        return packageTables;
    }

    private int InsertPrepared(
        List<string> expected,
        Dictionary<string, TenantExportTable> packageTables,
        params string[] skip)
    {
        var skipped = new HashSet<string>(skip, StringComparer.OrdinalIgnoreCase)
        {
            "schema_migrations",
        };
        var insertedRows = 0;
        foreach (var table in expected)
        {
            if (skipped.Contains(table))
            {
                continue;
            }
            var source = packageTables[table];
            var columns = ReadColumns(table);
            var placeholders = string.Join(", ", columns.Select(_ => "?"));
            var columnList = string.Join(", ", columns.Select(QuoteIdent));
            var insert = $"INSERT INTO {QuoteIdent(table)} ({columnList}) VALUES ({placeholders})";
            foreach (var row in source.Rows)
            {
                var bindings = new object?[columns.Count];
                for (var i = 0; i < columns.Count; i++)
                {
                    bindings[i] = row[i];
                }
                _db.Exec(insert, bindings);
                insertedRows++;
            }
        }
        return insertedRows;
    }

    private List<BackupCheckSnapshot> ReadBackupChecks()
    {
        var rows = new List<BackupCheckSnapshot>();
        foreach (var row in _db.Exec(
                     "SELECT id, kind, object_key, checked_at, ok FROM backup_checks ORDER BY id").Rows)
        {
            rows.Add(new BackupCheckSnapshot(
                row.GetInt64("id"),
                row.GetString("kind"),
                row.GetString("object_key"),
                row.GetString("checked_at"),
                row.GetInt64("ok")));
        }
        return rows;
    }

    public TenantBackupSummaryResponse Summary()
    {
        TenantMigrations.ApplyPending(_db, _clock);
        var now = _clock().ToUniversalTime();
        var retention = new RetentionStore(_db, _clock).GetRegister();
        var retentionBlocked = retention.ImportBlocked;
        var lastBackup = LastCheck("backup");
        var lastRestore = LastCheck("restore");
        var auditCount = new AuditTrailStore(_db, _clock)
            .ExportRows("2000-01-01", now.ToString("yyyy-MM-dd", Inv))
            .Count;
        var tableCount = TenantMigrations.OwnedTables().Count;
        var state = "no_backup";
        var stateLabel = "No backup";
        if (retentionBlocked)
        {
            state = "blocked";
            stateLabel = "Blocked";
        }
        else if (lastBackup is not null && lastRestore is { Ok: true })
        {
            state = "verified";
            stateLabel = "Verified";
        }
        else if (lastBackup is not null)
        {
            state = "unverified";
            stateLabel = "Unverified";
        }
        var backupLabel = lastBackup is null
            ? "—"
            : $"{StoredTime(lastBackup.Value.At)} · format {ExportFormat}";
        var restoreLabel = lastRestore is null
            ? "—"
            : $"{StoredTime(lastRestore.Value.At)} · " +
              (lastRestore.Value.Ok ? "Verified" : "Failed");
        var retentionSet = retention.Classes.Count - retention.ClassesUnconfigured;
        var retentionLabel = retentionBlocked
            ? (retention.ClassesUnconfigured == retention.Classes.Count
                ? "Blank · purge withheld"
                : $"{retention.ClassesUnconfigured} blank · purge withheld")
            : $"{retentionSet} of {retention.Classes.Count} set";
        return new TenantBackupSummaryResponse(
            _tenant,
            now.ToString("yyyy-MM-dd", Inv),
            now.ToString("d MMM yyyy", Inv),
            ExportFormat,
            $"format {ExportFormat} · {tableCount} tables",
            backupLabel,
            restoreLabel,
            $"AUD-0001 · {auditCount.ToString("N0", Inv)} rows",
            retentionLabel,
            retentionBlocked ? "Withheld" : "Allowed",
            state,
            stateLabel,
            ReadIdentityChecks());
    }

    public List<BackupIdentityCheckResponse> ReadIdentityChecks()
    {
        var checks = new List<BackupIdentityCheckResponse>();
        var dateRows = _db.Exec(
            "SELECT business_date FROM fixture_days ORDER BY business_date LIMIT 1").Rows;
        if (dateRows.Count > 0)
        {
            var close = new FixtureStore(_db, _tenant, _clock)
                .GetDayClose(dateRows[0].GetString("business_date"));
            if (close is null)
            {
                return checks;
            }
            var bags = close.Bags;
            var bagParts = string.Join(
                " + ",
                bags.Terms.Select(term => term.Value.ToString("N0", Inv)));
            var produced = bags.LeftMinorOrQty.ToString("N0", Inv);
            checks.Add(new BackupIdentityCheckResponse(
                $"Check · {bagParts} = {produced} bags",
                produced,
                bags.Balanced));
            var money = close.Money;
            var accounted = money.Terms
                .Where(term => !string.Equals(term.Name, "Variance", StringComparison.OrdinalIgnoreCase))
                .Sum(term => term.Value);
            var variance = money.Terms
                .FirstOrDefault(term => string.Equals(
                    term.Name, "Variance", StringComparison.OrdinalIgnoreCase))?.Value ?? 0;
            var loaded = money.LeftMinorOrQty;
            checks.Add(new BackupIdentityCheckResponse(
                $"Check · {Money(accounted)} − ({SignedMoney(variance)}) = " +
                $"{Money(loaded)} value loaded",
                Money(loaded),
                money.Balanced && accounted - variance == loaded));
            return checks;
        }

        var live = _db.Exec(
            "SELECT MAX(value) AS latest FROM (" +
            "SELECT MAX(business_date) AS value FROM production_runs " +
            "UNION ALL SELECT MAX(business_date) FROM dispatch_load_outs " +
            "UNION ALL SELECT MAX(business_date) FROM trip_settlements " +
            "UNION ALL SELECT MAX(business_date) FROM sale_documents WHERE status = 'posted' " +
            "UNION ALL SELECT MAX(business_date) FROM money_movements " +
            "UNION ALL SELECT MAX(business_date) FROM day_closes)").Rows;
        var latest = live.Count == 0 ? null : live[0].GetNullableString("latest");
        var date = string.IsNullOrWhiteSpace(latest)
            ? _clock().ToUniversalTime().ToString("yyyy-MM-dd", Inv)
            : latest!;
        var trial = new ReportingStore(_db, _clock).GetTrialBalance(date, null);
        checks.Add(new BackupIdentityCheckResponse(
            $"Check · {Money(trial.TotalDebitsMinor)} debits = {Money(trial.TotalCreditsMinor)} credits",
            Money(trial.TotalDebitsMinor),
            trial.DifferenceMinor == 0));
        var owned = TenantMigrations.OwnedTables();
        var present = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var row in _db.Exec("SELECT name FROM sqlite_master WHERE type = 'table'").Rows)
        {
            present.Add(row.GetString("name"));
        }
        var presentCount = owned.Count(present.Contains);
        checks.Add(new BackupIdentityCheckResponse(
            $"Check · {presentCount} of {owned.Count} tables present",
            presentCount.ToString(Inv),
            presentCount == owned.Count));
        var debtors = new ReceivablesStore(_db, _clock).GetDebtors(date, null, null);
        var debtorRows = debtors.Rows.Sum(row => row.BalanceMinor);
        checks.Add(new BackupIdentityCheckResponse(
            $"Check · {Money(debtors.TotalOwedMinor)} debtors = {Money(debtorRows)} rows owed",
            Money(debtors.TotalOwedMinor),
            debtors.TotalOwedMinor == debtorRows));
        var cashBook = new CashBookStore(_db, _clock).GetCashBook(date);
        var cashRows = cashBook.Accounts.Sum(row => row.ClosingMinor);
        checks.Add(new BackupIdentityCheckResponse(
            $"Check · {Money(cashBook.Totals.ClosingMinor)} cash = {Money(cashRows)} accounts",
            Money(cashBook.Totals.ClosingMinor),
            cashBook.Totals.ClosingMinor == cashRows));
        return checks;
    }

    private static bool RetentionConfigured(
        Dictionary<string, TenantExportTable> tables)
    {
        if (!tables.TryGetValue("configuration_retention_policies", out var table)
            || table.Columns is null
            || table.Rows is null)
        {
            return false;
        }
        var columns = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        for (var i = 0; i < table.Columns.Count; i++)
        {
            columns[table.Columns[i]] = i;
        }
        if (!columns.TryGetValue("record_class", out var classIndex)
            || !columns.TryGetValue("period_months", out var periodIndex)
            || !columns.TryGetValue("effective_from", out var fromIndex))
        {
            return false;
        }
        var idIndex = columns.TryGetValue("id", out var foundId) ? foundId : -1;
        var newest = new Dictionary<string, (string From, int Id, int? Period)>(
            StringComparer.OrdinalIgnoreCase);
        foreach (var row in table.Rows)
        {
            if (row is null || row.Count != table.Columns.Count)
            {
                continue;
            }
            var recordClass = (row[classIndex] ?? string.Empty).Trim().ToLowerInvariant();
            if (recordClass.Length == 0)
            {
                continue;
            }
            int? period = int.TryParse(
                row[periodIndex],
                NumberStyles.Integer,
                Inv,
                out var parsedPeriod)
                ? parsedPeriod
                : null;
            var effectiveFrom = row[fromIndex] ?? string.Empty;
            var id = idIndex >= 0
                && int.TryParse(row[idIndex], NumberStyles.Integer, Inv, out var parsedId)
                ? parsedId
                : 0;
            if (!newest.TryGetValue(recordClass, out var current)
                || string.CompareOrdinal(effectiveFrom, current.From) > 0
                || (string.Equals(effectiveFrom, current.From, StringComparison.Ordinal)
                    && id > current.Id))
            {
                newest[recordClass] = (effectiveFrom, id, period);
            }
        }
        foreach (var recordClass in RetentionStore.RecordClasses)
        {
            if (!newest.TryGetValue(recordClass, out var current)
                || current.Period is null or <= 0)
            {
                return false;
            }
        }
        return true;
    }

    private static IEnumerable<string> ExportTables()
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var list = new List<string> { "schema_migrations" };
        seen.Add("schema_migrations");
        foreach (var migration in TenantMigrations.All)
        {
            foreach (var table in migration.Tables)
            {
                if (seen.Add(table))
                {
                    list.Add(table);
                }
            }
        }
        return list;
    }

    private List<string> ReadColumns(string table)
    {
        var columns = new List<string>();
        foreach (var row in _db.Exec($"PRAGMA table_info({QuoteIdent(table)})").Rows)
        {
            var name = row.GetString("name");
            if (name.Length == 0)
            {
                continue;
            }
            columns.Add(name);
        }
        if (columns.Count == 0)
        {
            throw new ConfigurationRefusalException(422, "Backup · table invalid");
        }
        return columns;
    }

    private int LatestSchemaVersion()
        => (int)_db.Exec(
            "SELECT COALESCE(MAX(version), 0) AS latest FROM schema_migrations"
        ).Rows[0].GetInt64("latest");

    private (string At, bool Ok)? LastCheck(string kind)
    {
        var rows = _db.Exec(
            "SELECT checked_at, ok FROM backup_checks WHERE kind = ? " +
            "ORDER BY id DESC LIMIT 1",
            kind).Rows;
        if (rows.Count == 0)
        {
            return null;
        }
        var row = rows[0];
        return (row.GetString("checked_at"), row.GetInt64("ok") != 0);
    }

    private static string ComputeChecksum(IEnumerable<TenantExportTable> tables)
    {
        var builder = new StringBuilder();
        foreach (var table in tables)
        {
            builder.Append("table:").Append(table.Name).Append('\n');
            builder.Append("columns:").Append(string.Join(",", table.Columns)).Append('\n');
            foreach (var row in table.Rows)
            {
                builder.Append("row:");
                for (var i = 0; i < row.Count; i++)
                {
                    if (i > 0)
                    {
                        builder.Append('\u001f');
                    }
                    builder.Append(row[i] is null ? "\u0000" : "=" + row[i]);
                }
                builder.Append('\n');
            }
        }
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(builder.ToString()));
        return Convert.ToHexString(hash).ToLowerInvariant();
    }

    private static string? ToExportValue(object? value)
        => value switch
        {
            null => null,
            string text => text,
            long number => number.ToString(Inv),
            int number => number.ToString(Inv),
            double number => number.ToString("R", Inv),
            float number => number.ToString("R", Inv),
            bool flag => flag ? "1" : "0",
            _ => Convert.ToString(value, Inv),
        };

    private static string QuoteIdent(string name)
    {
        if (name.Length == 0)
        {
            throw new ConfigurationRefusalException(422, "Backup · table invalid");
        }
        foreach (var ch in name)
        {
            if (!(char.IsLetterOrDigit(ch) || ch == '_'))
            {
                throw new ConfigurationRefusalException(422, "Backup · table invalid");
            }
        }
        return "\"" + name + "\"";
    }

    private sealed record BackupCheckSnapshot(
        long Id,
        string Kind,
        string ObjectKey,
        string CheckedAt,
        long Ok);

    private static string StoredTime(string iso)
        => DateTimeOffset.TryParse(
            iso,
            Inv,
            DateTimeStyles.RoundtripKind,
            out var parsed)
            ? OpsWatchdog.FormatTime(parsed)
            : iso;

    private static string Money(long minor)
        => (minor / 100m).ToString("N2", Inv);

    private static string SignedMoney(long minor)
        => minor < 0
            ? "−" + Money(Math.Abs(minor))
            : "+" + Money(minor);
}
