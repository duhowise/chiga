using System.Globalization;

namespace Chiga.Core;

/// <summary>
/// Pure evaluation of the external watchdog: freshness of the last cron
/// heartbeat, the tenant health aggregate and the TLS certificate window.
/// The Worker reads the heartbeat and tenant health and calls Evaluate; the
/// tests call the same rules without a Worker.
/// </summary>
public static class OpsWatchdog
{
    public const string ReminderSchedule = "0 6 * * *";
    public const int CronStaleMinutes = 26 * 60;
    public const int SslWarningDays = 30;
    public const string Note =
        "External watchdog · health and SSL checks · no ledger writes";
    public const string AlertsNote =
        "Queue · EVENTS · no ledger writes from cron";

    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    public static string FormatTime(DateTimeOffset value)
        => value.ToUniversalTime().ToString("d MMM HH:mm", Inv);

    public static string FormatDate(DateTimeOffset value)
        => value.ToUniversalTime().ToString("d MMM yyyy", Inv);

    public static OpsHealthResponse Evaluate(
        DateTimeOffset now,
        DateTimeOffset? lastCronRun,
        string? cron,
        string? healthTarget,
        int tenants,
        int tenantsHealthy,
        int openAlerts,
        string? sslHost,
        string? sslExpiresOn,
        bool registryOk = true,
        bool workerOk = true,
        IReadOnlyList<OpsHealthCheckResponse>? fleet = null)
    {
        var utcNow = now.ToUniversalTime();
        var schedule = string.IsNullOrWhiteSpace(cron)
            ? ReminderSchedule
            : cron!.Trim();
        var target = string.IsNullOrWhiteSpace(healthTarget)
            ? "—"
            : healthTarget!.Trim();

        var cronOk = false;
        var cronState = "stale";
        var cronLabel = "Stale";
        var cronObserved = "Never";
        var lastRunAt = string.Empty;
        var ageMinutes = 0;
        if (lastCronRun is not null)
        {
            var last = lastCronRun.Value.ToUniversalTime();
            lastRunAt = last.ToString("O", Inv);
            ageMinutes = Math.Max(0, (int)Math.Round((utcNow - last).TotalMinutes));
            cronOk = ageMinutes <= CronStaleMinutes;
            if (cronOk)
            {
                cronState = "current";
                cronLabel = "Current";
                cronObserved = FormatTime(last);
            }
            else
            {
                var hours = Math.Max(1, ageMinutes / 60);
                cronObserved = $"{FormatTime(last)} · {hours} h";
            }
        }
        var cronCheck = new OpsHealthCronResponse(
            schedule,
            lastRunAt,
            cronObserved,
            ageMinutes,
            cronState,
            cronLabel,
            cronOk);

        var healthOk = registryOk && (tenants <= 0 || tenantsHealthy == tenants);
        var healthState = healthOk ? "passing" : "failing";
        var healthLabel = healthOk ? "Passing" : "Failing";
        var healthObserved = !registryOk ? "503" : tenants <= 0 ? "—" : healthOk ? "200" : "503";
        var healthCheck = new OpsHealthCheckResponse(
            "Health check",
            target,
            healthObserved,
            healthState,
            healthLabel,
            healthOk);

        var host = string.IsNullOrWhiteSpace(sslHost) ? "—" : sslHost!.Trim();
        var sslOk = false;
        var sslState = "unknown";
        var sslLabel = "Unknown";
        var sslExpires = string.Empty;
        var sslExpiresLabel = "—";
        var sslObserved = "—";
        int? daysLeft = null;
        if (TryParseDate(sslExpiresOn, out var expires))
        {
            sslExpires = expires.ToString("yyyy-MM-dd", Inv);
            sslExpiresLabel = expires.ToString("d MMM yyyy", Inv);
            daysLeft = expires.DayNumber
                - DateOnly.FromDateTime(utcNow.UtcDateTime).DayNumber;
            var daysLabel = daysLeft == 1 ? "1 day" : $"{daysLeft!.Value} days";
            sslObserved = $"{sslExpiresLabel} · {daysLabel}";
            if (daysLeft < 0)
            {
                sslState = "expired";
                sslLabel = "Expired";
            }
            else if (daysLeft <= SslWarningDays)
            {
                sslState = "expiring";
                sslLabel = "Expiring";
            }
            else
            {
                sslState = "valid";
                sslLabel = "Valid";
                sslOk = true;
            }
        }
        var sslResponse = new OpsHealthSslResponse(
            host,
            sslExpires,
            sslExpiresLabel,
            daysLeft,
            sslState,
            sslLabel,
            sslOk);
        var sslCheck = new OpsHealthCheckResponse(
            "SSL certificate",
            host,
            sslObserved,
            sslState,
            sslLabel,
            sslOk);

        // The Worker check is a real probe of the OPS KV binding: a Worker
        // that answers but cannot read its own ops state is not healthy
        // (CHIGA-D-130).
        var workerCheck = new OpsHealthCheckResponse(
            "Worker",
            "chiga-worker",
            workerOk ? FormatTime(utcNow) : "OPS KV unreachable",
            workerOk ? "healthy" : "error",
            workerOk ? "Healthy" : "Failing",
            workerOk);
        var fleetChecks = fleet?.ToList() ?? new List<OpsHealthCheckResponse>();
        var allOk = workerCheck.Ok && cronOk && healthOk && sslOk
            && fleetChecks.All(check => check.Ok);
        return new OpsHealthResponse(
            allOk ? "healthy" : "degraded",
            allOk ? "Healthy" : "Degraded",
            utcNow.ToString("O", Inv),
            FormatDate(utcNow),
            target,
            cronCheck,
            sslResponse,
            tenants,
            tenantsHealthy,
            openAlerts,
            new List<OpsHealthCheckResponse>
            {
                workerCheck,
                new(
                    "Cron",
                    schedule,
                    cronObserved,
                    cronState,
                    cronLabel,
                    cronOk),
                healthCheck,
                sslCheck,
            },
            fleetChecks,
            Note);
    }

    /// <summary>
    /// Fleet checks over each tenant's facts: a daily backup that went stale,
    /// a missed reminder sweep, a pending migration, and a verification drill
    /// that failed. Findings are the open rows the platform Alerts read adds.
    /// </summary>
    public static OpsFleetEvaluation EvaluateFleet(
        DateTimeOffset now,
        IReadOnlyList<OpsTenantSignal> tenants,
        IReadOnlyList<OpsVerificationSignal>? verifications = null)
    {
        var utcNow = now.ToUniversalTime();
        var findings = new List<OpsFleetFinding>();

        var backupsStale = 0;
        var sweepsMissed = 0;
        var pendingMigrations = 0;
        var pendingTenants = 0;
        foreach (var tenant in tenants)
        {
            if (IsStale(utcNow, tenant.LastBackupAt))
            {
                backupsStale++;
                findings.Add(new OpsFleetFinding(
                    "backup_stale",
                    "Backup stale",
                    tenant.Tenant,
                    "daily backup",
                    tenant.LastBackupAt is null
                        ? "Never backed up"
                        : $"Last backup {FormatTime(tenant.LastBackupAt.Value)} · {AgeHours(utcNow, tenant.LastBackupAt.Value)}"));
            }
            if (IsStale(utcNow, tenant.LastSweepAt))
            {
                sweepsMissed++;
                findings.Add(new OpsFleetFinding(
                    "sweep_missed",
                    "Sweep missed",
                    tenant.Tenant,
                    "daily sweep",
                    tenant.LastSweepAt is null
                        ? "Never swept"
                        : $"Last sweep {FormatTime(tenant.LastSweepAt.Value)} · {AgeHours(utcNow, tenant.LastSweepAt.Value)}"));
            }
            if (tenant.SchemaPending > 0)
            {
                pendingTenants++;
                pendingMigrations += tenant.SchemaPending;
                findings.Add(new OpsFleetFinding(
                    "schema_pending",
                    "Schema pending",
                    tenant.Tenant,
                    "migrations",
                    $"{tenant.SchemaPending} pending"));
            }
        }
        var backupCheck = FleetCheck(
            "Backup",
            "daily backup",
            tenants.Count == 0
                ? "—"
                : $"{tenants.Count - backupsStale} of {tenants.Count} fresh",
            backupsStale == 0);
        var sweepCheck = FleetCheck(
            "Sweep",
            "daily sweep",
            tenants.Count == 0
                ? "—"
                : $"{tenants.Count - sweepsMissed} of {tenants.Count} swept",
            sweepsMissed == 0);
        var schemaCheck = FleetCheck(
            "Schema",
            "tenant migrations",
            pendingTenants == 0
                ? "0 pending"
                : $"{pendingMigrations} pending · {pendingTenants} tenants",
            pendingMigrations == 0);

        var evaluated = (verifications ?? Array.Empty<OpsVerificationSignal>())
            .Where(item => item.Evaluated)
            .ToList();
        var failed = evaluated.Where(item => !item.Holds).ToList();
        var verificationCheck = FleetCheck(
            "Verification",
            "daily day checks",
            evaluated.Count == 0
                ? "Not yet run"
                : $"{evaluated.Count - failed.Count} of {evaluated.Count} hold",
            failed.Count == 0);
        return new OpsFleetEvaluation(
            new List<OpsHealthCheckResponse>
            {
                backupCheck,
                sweepCheck,
                schemaCheck,
                verificationCheck,
            },
            findings);
    }

    private static bool IsStale(DateTimeOffset now, DateTimeOffset? at)
        => at is null
            || (now - at.Value.ToUniversalTime()).TotalMinutes > CronStaleMinutes;

    private static OpsHealthCheckResponse FleetCheck(
        string check,
        string target,
        string observed,
        bool ok)
        => new(
            check,
            target,
            observed,
            ok ? "passing" : "failing",
            ok ? "Passing" : "Failing",
            ok);

    private static string AgeHours(DateTimeOffset now, DateTimeOffset at)
    {
        var hours = Math.Max(1, (int)Math.Round((now - at.ToUniversalTime()).TotalHours));
        return $"{hours} h";
    }

    public static bool TryParseDate(string? value, out DateOnly date)
    {
        var text = (value ?? string.Empty).Trim();
        if (DateOnly.TryParseExact(
                text,
                "yyyy-MM-dd",
                Inv,
                DateTimeStyles.None,
                out date))
        {
            return true;
        }
        if (DateTimeOffset.TryParse(
                text,
                Inv,
                DateTimeStyles.RoundtripKind,
                out var parsed))
        {
            date = DateOnly.FromDateTime(parsed.UtcDateTime);
            return true;
        }
        date = default;
        return false;
    }
}
