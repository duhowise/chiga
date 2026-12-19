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
        bool registryOk = true)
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

        var workerCheck = new OpsHealthCheckResponse(
            "Worker",
            "chiga-worker",
            FormatTime(utcNow),
            "healthy",
            "Healthy",
            true);
        var allOk = workerCheck.Ok && cronOk && healthOk && sslOk;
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
            Note);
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
