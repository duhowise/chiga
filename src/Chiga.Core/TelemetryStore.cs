using System.Globalization;

namespace Chiga.Core;

/// <summary>
/// Factory-floor telemetry: append-only machine events from sealing counts,
/// film scales and water/ECG pulse meters. Dedupe is on the client event id
/// and the machine/channel/sequence stream; a duplicate is rejected, logged as
/// a rejection and never reaches the event table. Film g/bag is derived on read
/// from the accepted bag and film events for a run.
/// </summary>
public sealed class TelemetryStore
{
    public const string ChannelSealerCount = "sealer_count";
    public const string ChannelFilmKg = "film_kg";
    public const string ChannelWaterPulse = "water_pulse";
    public const string ChannelEcgPulse = "ecg_pulse";
    public const string RejectReasonDuplicate = "duplicate";
    public const string DuplicateError = "Telemetry · duplicate";
    public const string UnreadableError = "Telemetry · unreadable";
    public const string Note = "Append-only events · duplicate stream rejected";
    public const int EventIdMaxLength = 80;
    public const int MachineMaxLength = 64;
    public const string GatewayActor = "Telemetry gateway";
    public const string IntakeActor = "Telemetry intake";

    public static readonly IReadOnlyList<string> Channels = new[]
    {
        ChannelSealerCount,
        ChannelFilmKg,
        ChannelWaterPulse,
        ChannelEcgPulse,
    };

    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
    private readonly ITenantSqlDatabase _db;
    private readonly Func<DateTimeOffset> _clock;
    private readonly SettingsStore _settings;

    public TelemetryStore(ITenantSqlDatabase db, Func<DateTimeOffset>? clock = null)
    {
        _db = db ?? throw new ArgumentNullException(nameof(db));
        _clock = clock ?? (() => DateTimeOffset.UtcNow);
        _settings = new SettingsStore(_db, _clock);
        EnsureReady();
    }

    public static string ChannelLabel(string channel)
        => channel switch
        {
            ChannelSealerCount => "Sealing count",
            ChannelFilmKg => "Film",
            ChannelWaterPulse => "Water pulse",
            ChannelEcgPulse => "ECG pulse",
            _ => channel,
        };

    public static string ChannelUnit(string channel)
        => channel switch
        {
            ChannelSealerCount => "bags",
            ChannelFilmKg => "kg",
            _ => "pulses",
        };

    public static string FormatQuantity(decimal value)
    {
        var rounded = Math.Round(value, 3, MidpointRounding.AwayFromZero);
        return rounded == decimal.Truncate(rounded)
            ? rounded.ToString("N0", Inv)
            : rounded.ToString("0.###", Inv);
    }

    public TelemetryEventRequest Prepare(TelemetryEventRequest? request)
    {
        var item = Validate(request);
        return new TelemetryEventRequest
        {
            EventId = item.EventId,
            Machine = item.Machine,
            Channel = item.Channel,
            Sequence = item.Sequence,
            Reading = item.Reading,
            RunNo = item.RunNo,
            OccurredAt = item.OccurredAt,
        };
    }

    public TelemetryIngestResponse Ingest(TelemetryEventRequest? request, string? actor)
    {
        var item = Validate(request);
        var now = _clock().ToUniversalTime();
        var nowText = now.ToString("O", Inv);
        var actorName = string.IsNullOrWhiteSpace(actor)
            ? IntakeActor
            : actor!.Trim();
        if (actorName.Length > 160)
        {
            actorName = actorName[..160];
        }
        var duplicates = _db.Exec(
            "SELECT 1 FROM production_telemetry_events WHERE event_id = ? COLLATE NOCASE " +
            "OR (machine = ? COLLATE NOCASE AND channel = ? AND sequence = ?) LIMIT 1",
            item.EventId,
            item.Machine,
            item.Channel,
            item.Sequence).Rows;
        var film = RunSummaryOrNull(item.RunNo)?.FilmGramsPerBag;
        if (duplicates.Count > 0)
        {
            _db.Exec(
                "INSERT INTO production_telemetry_rejections(event_id, machine, channel, " +
                "sequence, reading, unit, run_no, reason, rejected_at) " +
                "VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?)",
                item.EventId,
                item.Machine,
                item.Channel,
                item.Sequence,
                (double)item.Reading,
                item.Unit,
                item.RunNo,
                RejectReasonDuplicate,
                nowText);
            return new TelemetryIngestResponse(
                false,
                true,
                "duplicate",
                "Duplicate",
                DuplicateError,
                item.EventId,
                item.Machine,
                item.Channel,
                ChannelLabel(item.Channel),
                item.Sequence,
                item.Reading,
                ReadingLabel(item.Reading, item.Unit),
                item.Unit,
                item.RunNo,
                film,
                nowText);
        }
        _db.Exec(
            "INSERT INTO production_telemetry_events(event_id, machine, channel, sequence, " +
            "reading, unit, run_no, occurred_at, received_at, received_by) " +
            "VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?)",
            item.EventId,
            item.Machine,
            item.Channel,
            item.Sequence,
            (double)item.Reading,
            item.Unit,
            item.RunNo,
            item.OccurredAt,
            nowText,
            actorName);
        var updated = RunSummaryOrNull(item.RunNo)?.FilmGramsPerBag;
        return new TelemetryIngestResponse(
            true,
            false,
            "accepted",
            "Accepted",
            null,
            item.EventId,
            item.Machine,
            item.Channel,
            ChannelLabel(item.Channel),
            item.Sequence,
            item.Reading,
            ReadingLabel(item.Reading, item.Unit),
            item.Unit,
            item.RunNo,
            updated,
            nowText);
    }

    public TelemetryResponse List(string? runNo = null)
    {
        EnsureReady();
        var now = _clock().ToUniversalTime();
        var filter = string.IsNullOrWhiteSpace(runNo) ? null : runNo!.Trim();
        var rows = new List<TelemetryEventRowResponse>();
        var accepted = 0;
        var duplicate = 0;
        var runs = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);

        var acceptedRows = filter is null
            ? _db.Exec(
                "SELECT event_id, machine, channel, sequence, reading, unit, run_no, " +
                "received_at FROM production_telemetry_events " +
                "ORDER BY received_at, event_id").Rows
            : _db.Exec(
                "SELECT event_id, machine, channel, sequence, reading, unit, run_no, " +
                "received_at FROM production_telemetry_events " +
                "WHERE run_no = ? COLLATE NOCASE ORDER BY received_at, event_id",
                filter).Rows;
        foreach (var row in acceptedRows)
        {
            var channel = row.GetString("channel");
            var reading = (decimal)row.GetDouble("reading");
            var unit = row.GetString("unit");
            var receivedAt = row.GetString("received_at");
            var run = row.GetString("run_no");
            accepted++;
            runs.Add(run);
            rows.Add(new TelemetryEventRowResponse(
                row.GetString("event_id"),
                row.GetString("machine"),
                channel,
                ChannelLabel(channel),
                row.GetInt64("sequence"),
                reading,
                ReadingLabel(reading, unit),
                unit,
                run,
                "accepted",
                "Accepted",
                receivedAt,
                StoredTime(receivedAt)));
        }

        var rejectionRows = filter is null
            ? _db.Exec(
                "SELECT event_id, machine, channel, sequence, reading, unit, run_no, " +
                "rejected_at FROM production_telemetry_rejections " +
                "WHERE reason = ? ORDER BY rejected_at, id",
                RejectReasonDuplicate).Rows
            : _db.Exec(
                "SELECT event_id, machine, channel, sequence, reading, unit, run_no, " +
                "rejected_at FROM production_telemetry_rejections " +
                "WHERE reason = ? AND run_no = ? COLLATE NOCASE " +
                "ORDER BY rejected_at, id",
                RejectReasonDuplicate,
                filter).Rows;
        foreach (var row in rejectionRows)
        {
            var channel = row.GetString("channel");
            var reading = (decimal)row.GetDouble("reading");
            var unit = row.GetString("unit");
            var rejectedAt = row.GetString("rejected_at");
            duplicate++;
            rows.Add(new TelemetryEventRowResponse(
                row.GetString("event_id"),
                row.GetString("machine"),
                channel,
                ChannelLabel(channel),
                row.GetInt64("sequence"),
                reading,
                ReadingLabel(reading, unit),
                unit,
                row.GetString("run_no"),
                "duplicate",
                "Duplicate",
                rejectedAt,
                StoredTime(rejectedAt)));
        }

        var summaries = new List<TelemetryRunSummaryResponse>();
        foreach (var run in runs)
        {
            var summary = BuildRunSummary(run);
            if (summary is not null)
            {
                summaries.Add(summary);
            }
        }

        var total = accepted + duplicate;
        var checks = new List<TelemetryCheckResponse>
        {
            new(
                $"Check · {accepted} accepted + {duplicate} duplicate = {total} events",
                total.ToString(Inv),
                total == rows.Count),
        };
        foreach (var summary in summaries)
        {
            if (summary.Bags <= 0 || summary.FilmKg <= 0m || summary.FilmGramsPerBag is null)
            {
                continue;
            }
            var gramsText = summary.FilmGramsPerBag.Value.ToString("0.00", Inv);
            checks.Add(new TelemetryCheckResponse(
                $"Check · {FormatQuantity(summary.FilmKg)} kg × 1000 ÷ {summary.Bags} bags = {gramsText} g/bag",
                gramsText,
                Math.Round(
                    summary.FilmKg * 1000m / summary.Bags,
                    2,
                    MidpointRounding.AwayFromZero) == summary.FilmGramsPerBag.Value));
        }
        return new TelemetryResponse(
            now.ToString("yyyy-MM-dd", Inv),
            now.ToString("d MMM yyyy", Inv),
            accepted,
            duplicate,
            rows,
            summaries,
            checks,
            Note);
    }

    public TelemetryRunSummaryResponse? GetRunSummary(string? runNo)
    {
        EnsureReady();
        var filter = string.IsNullOrWhiteSpace(runNo) ? null : runNo!.Trim();
        return filter is null ? null : BuildRunSummary(filter);
    }

    private TelemetryRunSummaryResponse? RunSummaryOrNull(string runNo) => BuildRunSummary(runNo);

    private TelemetryRunSummaryResponse? BuildRunSummary(string runNo)
    {
        var run = FindRun(runNo);
        if (run is null)
        {
            return null;
        }
        int bags = 0;
        decimal filmKg = 0m;
        int waterPulses = 0;
        int ecgPulses = 0;
        var acceptedEvents = 0;
        foreach (var row in _db.Exec(
                     "SELECT channel, SUM(reading) AS total, COUNT(*) AS rows " +
                     "FROM production_telemetry_events WHERE run_no = ? COLLATE NOCASE " +
                     "GROUP BY channel",
                     run.RunNo).Rows)
        {
            var channel = row.GetString("channel");
            var total = (decimal)row.GetDouble("total");
            acceptedEvents += (int)row.GetInt64("rows");
            switch (channel)
            {
                case ChannelSealerCount:
                    bags = (int)Math.Round(total, MidpointRounding.AwayFromZero);
                    break;
                case ChannelFilmKg:
                    filmKg = Math.Round(total, 3, MidpointRounding.AwayFromZero);
                    break;
                case ChannelWaterPulse:
                    waterPulses = (int)Math.Round(total, MidpointRounding.AwayFromZero);
                    break;
                case ChannelEcgPulse:
                    ecgPulses = (int)Math.Round(total, MidpointRounding.AwayFromZero);
                    break;
            }
        }
        decimal? grams = bags > 0 && filmKg > 0m
            ? Math.Round(filmKg * 1000m / bags, 2, MidpointRounding.AwayFromZero)
            : null;
        var (normGrams, tolerance) = ReadNorm(run.BusinessDate);
        decimal? deviation = null;
        var normState = "no_norm";
        var normLabel = "No norm";
        if (normGrams is not null)
        {
            if (grams is null)
            {
                normState = "no_reading";
                normLabel = "No reading";
            }
            else
            {
                deviation = Math.Round(
                    (grams.Value - normGrams.Value) * 100m / normGrams.Value,
                    2,
                    MidpointRounding.AwayFromZero);
                var flagged = tolerance is not null
                    && Math.Abs(deviation.Value) > tolerance.Value;
                normState = flagged ? "flagged" : "in_norm";
                normLabel = flagged ? "Flagged" : "In norm";
            }
        }
        return new TelemetryRunSummaryResponse(
            run.RunNo,
            run.BatchCode,
            run.Machine,
            bags,
            filmKg,
            grams,
            normGrams,
            tolerance,
            deviation,
            normState,
            normLabel,
            waterPulses,
            ecgPulses,
            acceptedEvents);
    }

    private (decimal? Grams, decimal? Tolerance) ReadNorm(string date)
    {
        var gramsRow = _settings.Get(ProductionStore.FilmGramsPerBagKey, date);
        var toleranceRow = _settings.Get(ProductionStore.FilmTolerancePercentKey, date);
        if (gramsRow is null || toleranceRow is null)
        {
            return (null, null);
        }
        if (!decimal.TryParse(
                gramsRow.Value,
                NumberStyles.Float,
                Inv,
                out var grams)
            || !decimal.TryParse(
                toleranceRow.Value,
                NumberStyles.Float,
                Inv,
                out var tolerance)
            || grams <= 0m
            || tolerance < 0m)
        {
            return (null, null);
        }
        return (grams, tolerance);
    }

    private PreparedTelemetry Validate(TelemetryEventRequest? request)
    {
        EnsureReady();
        if (request is null)
        {
            throw new ConfigurationRefusalException(400, UnreadableError);
        }
        var eventId = (request.EventId ?? string.Empty).Trim();
        if (eventId.Length == 0)
        {
            throw new ConfigurationRefusalException(422, "Telemetry · event required");
        }
        if (eventId.Length > EventIdMaxLength)
        {
            throw new ConfigurationRefusalException(422, "Telemetry · event too long");
        }
        var machine = (request.Machine ?? string.Empty).Trim().ToUpperInvariant();
        if (machine.Length == 0)
        {
            throw new ConfigurationRefusalException(422, "Telemetry · machine required");
        }
        if (machine.Length > MachineMaxLength)
        {
            throw new ConfigurationRefusalException(422, "Telemetry · machine too long");
        }
        var channel = (request.Channel ?? string.Empty).Trim().ToLowerInvariant();
        if (!Channels.Contains(channel, StringComparer.Ordinal))
        {
            throw new ConfigurationRefusalException(422, "Telemetry · channel invalid");
        }
        if (request.Sequence is null || request.Sequence <= 0)
        {
            throw new ConfigurationRefusalException(422, "Telemetry · sequence invalid");
        }
        if (request.Reading is null)
        {
            throw new ConfigurationRefusalException(422, "Telemetry · reading required");
        }
        var reading = request.Reading.Value;
        var wholeNumber = channel != ChannelFilmKg;
        if (reading <= 0m
            || reading > 1_000_000_000m
            || (wholeNumber && reading != decimal.Truncate(reading)))
        {
            throw new ConfigurationRefusalException(422, "Telemetry · reading invalid");
        }
        var runNo = (request.RunNo ?? string.Empty).Trim();
        if (runNo.Length == 0)
        {
            throw new ConfigurationRefusalException(422, "Telemetry · run required");
        }
        var run = FindRun(runNo)
            ?? throw new ConfigurationRefusalException(422, "Telemetry · run not found");
        if (!string.Equals(
                run.Machine.Trim(),
                machine,
                StringComparison.OrdinalIgnoreCase))
        {
            throw new ConfigurationRefusalException(422, "Telemetry · machine mismatch");
        }
        var now = _clock().ToUniversalTime();
        var occurredAt = now;
        if (!string.IsNullOrWhiteSpace(request.OccurredAt))
        {
            if (!DateTimeOffset.TryParse(
                    request.OccurredAt.Trim(),
                    Inv,
                    DateTimeStyles.RoundtripKind,
                    out occurredAt))
            {
                throw new ConfigurationRefusalException(422, "Telemetry · occurred invalid");
            }
            occurredAt = occurredAt.ToUniversalTime();
        }
        return new PreparedTelemetry(
            eventId,
            machine,
            channel,
            request.Sequence.Value,
            reading,
            ChannelUnit(channel),
            run.RunNo,
            run.BatchCode,
            run.Machine,
            run.BusinessDate,
            occurredAt.ToString("O", Inv));
    }

    private RunInfo? FindRun(string runNo)
    {
        var rows = _db.Exec(
            "SELECT run_no, batch_code, machine, business_date FROM production_runs " +
            "WHERE run_no = ? COLLATE NOCASE",
            runNo.Trim()).Rows;
        if (rows.Count == 0)
        {
            return null;
        }
        var row = rows[0];
        return new RunInfo(
            row.GetString("run_no"),
            row.GetString("batch_code"),
            row.GetString("machine"),
            row.GetString("business_date"));
    }

    private static string ReadingLabel(decimal reading, string unit)
        => $"{FormatQuantity(reading)} {unit}";

    private static string StoredTime(string iso)
        => DateTimeOffset.TryParse(
            iso,
            Inv,
            DateTimeStyles.RoundtripKind,
            out var parsed)
            ? OpsWatchdog.FormatTime(parsed)
            : iso;

    private void EnsureReady() => TenantMigrations.ApplyPending(_db, _clock);

    private sealed record RunInfo(
        string RunNo,
        string BatchCode,
        string Machine,
        string BusinessDate);

    private sealed record PreparedTelemetry(
        string EventId,
        string Machine,
        string Channel,
        long Sequence,
        decimal Reading,
        string Unit,
        string RunNo,
        string BatchCode,
        string RunMachine,
        string BusinessDate,
        string OccurredAt);
}
