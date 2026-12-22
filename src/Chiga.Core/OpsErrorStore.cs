using System.Globalization;

namespace Chiga.Core;

/// <summary>
/// Per-tenant counters of refused and failed requests, kept as counts by day,
/// route class and status. No payload, body, person or amount is stored: the
/// operator sees that something refused, where and how often, never what the
/// shop typed (CHIGA-D-130). Client beacons use the same table with status 0.
/// </summary>
public sealed class OpsErrorStore
{
    public const int KeepDays = 30;
    public const int DefaultDays = 7;
    public const string ClientLabel = "Client";

    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
    private readonly ITenantSqlDatabase _db;
    private readonly Func<DateTimeOffset> _clock;

    public OpsErrorStore(ITenantSqlDatabase db, Func<DateTimeOffset>? clock = null)
    {
        _db = db ?? throw new ArgumentNullException(nameof(db));
        _clock = clock ?? (() => DateTimeOffset.UtcNow);
        EnsureReady();
    }

    public static string NormalizeRoute(string? route)
    {
        var text = (route ?? string.Empty).Trim().ToLowerInvariant();
        var kept = text
            .Where(ch => char.IsLetterOrDigit(ch) || ch is '-' or '_' or ':' or '/')
            .ToArray();
        var cleaned = new string(kept).Trim('/');
        if (cleaned.Length == 0)
        {
            return "root";
        }
        return cleaned.Length <= 48 ? cleaned : cleaned[..48];
    }

    public static string StatusLabel(int status)
        => status == 0 ? ClientLabel : status.ToString(Inv);

    public OpsErrorRowResponse Record(
        string? route,
        int status,
        string? reference,
        DateTimeOffset? at = null)
    {
        EnsureReady();
        var now = (at ?? _clock()).ToUniversalTime();
        var day = now.ToString("yyyy-MM-dd", Inv);
        var nowText = now.ToString("O", Inv);
        var normalizedRoute = NormalizeRoute(route);
        var normalizedRef = (reference ?? string.Empty).Trim();
        if (normalizedRef.Length > 64)
        {
            normalizedRef = normalizedRef[..64];
        }
        _db.Exec(
            "INSERT INTO ops_request_errors(day, route, status, count, last_at, last_ref) " +
            "VALUES (?, ?, ?, 1, ?, ?) " +
            "ON CONFLICT(day, route, status) DO UPDATE SET count = count + 1, " +
            "last_at = excluded.last_at, last_ref = excluded.last_ref",
            day,
            normalizedRoute,
            status,
            nowText,
            normalizedRef);
        _db.Exec(
            "DELETE FROM ops_request_errors WHERE day < ?",
            now.Date.AddDays(-KeepDays).ToString("yyyy-MM-dd", Inv));
        var count = _db.Exec(
            "SELECT count FROM ops_request_errors " +
            "WHERE day = ? AND route = ? AND status = ?",
            day,
            normalizedRoute,
            status).Rows[0].GetInt64("count");
        return new OpsErrorRowResponse(
            day,
            normalizedRoute,
            status,
            StatusLabel(status),
            count,
            nowText,
            OpsWatchdog.FormatTime(now),
            normalizedRef);
    }

    public OpsErrorsResponse List(int days = DefaultDays, DateTimeOffset? at = null)
    {
        EnsureReady();
        var now = (at ?? _clock()).ToUniversalTime();
        var span = Math.Clamp(days, 1, KeepDays);
        var from = now.Date.AddDays(-(span - 1)).ToString("yyyy-MM-dd", Inv);
        var rows = new List<OpsErrorRowResponse>();
        foreach (var row in _db.Exec(
                     "SELECT day, route, status, count, last_at, last_ref " +
                     "FROM ops_request_errors WHERE day >= ? " +
                     "ORDER BY last_at DESC, count DESC, route, status",
                     from).Rows)
        {
            var status = (int)row.GetInt64("status");
            var lastAt = row.GetString("last_at");
            rows.Add(new OpsErrorRowResponse(
                row.GetString("day"),
                row.GetString("route"),
                status,
                StatusLabel(status),
                row.GetInt64("count"),
                lastAt,
                StoredTime(lastAt),
                row.GetString("last_ref")));
        }
        var total = rows.Sum(row => row.Count);
        var checks = new List<OpsCheckResponse>
        {
            new(
                $"Check · {rows.Count} route rows · {total} occurrences",
                total.ToString(Inv),
                total >= 0),
        };
        return new OpsErrorsResponse(
            now.ToString("yyyy-MM-dd", Inv),
            OpsWatchdog.FormatDate(now),
            span,
            total,
            rows,
            checks);
    }

    private static string StoredTime(string iso)
        => DateTimeOffset.TryParse(
            iso,
            Inv,
            DateTimeStyles.RoundtripKind,
            out var parsed)
            ? OpsWatchdog.FormatTime(parsed)
            : iso;

    private void EnsureReady() => TenantMigrations.ApplyPending(_db, _clock);
}
