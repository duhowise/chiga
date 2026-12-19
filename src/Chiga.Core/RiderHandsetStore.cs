using System.Globalization;

namespace Chiga.Core;

/// <summary>
/// The rider handset's server contract. A rider signs in through an account
/// linked to one rider record and sees only the trip that account carries.
/// Stop captures are append-only events written on the server; the mobile
/// outbox keeps the same events sealed locally until they reach this store.
/// </summary>
public sealed class RiderHandsetStore
{
    public const int ClientEventMaxLength = 120;
    public const int DeviceIdMaxLength = 80;
    public const int DeviceLabelMaxLength = 120;
    public const int PlatformMaxLength = 40;
    public const int AppVersionMaxLength = 40;
    public const int NoteMaxLength = 500;
    public const string CurrentClientVersion = "1.4.0";

    public static readonly IReadOnlyList<string> SkipReasons = new[]
    {
        "Shop closed",
        "Owner absent",
        "Refused delivery",
    };

    public static readonly IReadOnlyList<string> SupportedClientVersions = new[]
    {
        "1.3.0",
        "1.4.0",
    };

    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    private readonly ITenantSqlDatabase _db;
    private readonly Func<DateTimeOffset> _clock;

    public RiderHandsetStore(ITenantSqlDatabase db, Func<DateTimeOffset>? clock = null)
    {
        _db = db ?? throw new ArgumentNullException(nameof(db));
        _clock = clock ?? (() => DateTimeOffset.UtcNow);
    }

    public RiderTodayResponse GetToday(string? login, string? date)
    {
        EnsureReady();
        var rider = ResolveRider(login);
        var businessDate = ResolveDate(rider, date);
        return BuildToday(rider, businessDate);
    }

    public RiderStopCaptureResponse RecordStop(
        string? login,
        string? actor,
        string? stopId,
        RiderStopCaptureRequest? request)
    {
        EnsureReady();
        if (request is null)
        {
            throw new ConfigurationRefusalException(400, "Stop · unreadable");
        }
        var rider = ResolveRider(login);
        var eventId = (request.ClientEventId ?? string.Empty).Trim();
        if (eventId.Length == 0)
        {
            throw new ConfigurationRefusalException(422, "Stop · event required");
        }
        if (eventId.Length > ClientEventMaxLength)
        {
            throw new ConfigurationRefusalException(422, "Stop · event invalid");
        }
        var deviceId = (request.DeviceId ?? string.Empty).Trim();
        if (deviceId.Length > DeviceIdMaxLength)
        {
            throw new ConfigurationRefusalException(422, "Stop · device invalid");
        }
        var note = NullIfBlank(request.Note);
        if (note is not null && note.Length > NoteMaxLength)
        {
            throw new ConfigurationRefusalException(422, "Stop · note too long");
        }

        var parsed = ParseStopId(stopId);
        var stop = LoadStop(parsed.TripNo, parsed.Sequence)
            ?? throw new ConfigurationRefusalException(404, "Stop · not found");
        if (!string.Equals(stop.RiderCode, rider.Code, StringComparison.OrdinalIgnoreCase))
        {
            throw new ConfigurationRefusalException(422, "Stop · not on trip");
        }
        if (IsSettled(stop.TripNo))
        {
            throw new ConfigurationRefusalException(422, "Trip · locked");
        }

        var duplicate = FindEvent(eventId);
        if (duplicate is not null)
        {
            var duplicateToday = BuildToday(rider, stop.BusinessDate);
            return ToCaptureResponse(duplicate, duplicate: true, duplicateToday);
        }

        var existingForStop = _db.Exec(
            "SELECT client_event_id FROM dispatch_rider_stop_events " +
            "WHERE trip_no = ? COLLATE NOCASE AND stop_seq = ? LIMIT 1",
            stop.TripNo,
            stop.Sequence).Rows;
        if (existingForStop.Count > 0)
        {
            throw new ConfigurationRefusalException(409, "Stop · already recorded");
        }

        var kind = (request.Kind ?? string.Empty).Trim().ToLowerInvariant();
        string paymentMode;
        int bags;
        long amount;
        string? reason;
        string? requestNo = null;
        string status;
        if (kind == "skip")
        {
            var rawReason = (request.Reason ?? string.Empty).Trim();
            if (rawReason.Length == 0)
            {
                throw new ConfigurationRefusalException(422, "Stop · reason required");
            }
            var canonicalReason = SkipReasons.FirstOrDefault(item =>
                string.Equals(item, rawReason, StringComparison.OrdinalIgnoreCase));
            if (canonicalReason is null)
            {
                throw new ConfigurationRefusalException(422, "Stop · reason invalid");
            }
            reason = canonicalReason;
            paymentMode = string.Empty;
            bags = 0;
            amount = 0;
            status = "skipped";
        }
        else if (kind == "sale")
        {
            paymentMode = (request.PaymentMode ?? string.Empty).Trim().ToLowerInvariant();
            if (paymentMode is not ("cash" or "momo" or "credit"))
            {
                throw new ConfigurationRefusalException(422, "Stop · mode invalid");
            }
            bags = request.Bags ?? 0;
            if (bags <= 0 || bags > stop.PlannedBags)
            {
                throw new ConfigurationRefusalException(422, "Stop · bags invalid");
            }
            amount = bags * stop.UnitPriceMinor;
            reason = null;
            if (paymentMode == "credit" && amount > stop.CreditAvailableMinor)
            {
                status = "pending_approval";
                requestNo = EnsurePendingCreditRequest(stop, bags, amount, actor, login);
            }
            else
            {
                status = "recorded";
            }
        }
        else
        {
            throw new ConfigurationRefusalException(422, "Stop · kind invalid");
        }

        var occurredAt = NullIfBlank(request.OccurredAt) ?? Now();
        _db.Exec(
            "INSERT INTO dispatch_rider_stop_events(" +
            "client_event_id, device_id, trip_no, stop_seq, customer_code, customer_name, " +
            "kind, payment_mode, bags, amount_minor, reason, note, status, request_no, " +
            "local_seq, occurred_at, received_at, received_by) " +
            "VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?)",
            eventId,
            deviceId,
            stop.TripNo,
            stop.Sequence,
            stop.CustomerCode,
            stop.CustomerName,
            kind,
            paymentMode,
            bags,
            amount,
            reason,
            note,
            status,
            requestNo,
            request.LocalSeq ?? 0,
            occurredAt,
            Now(),
            string.IsNullOrWhiteSpace(actor) ? login ?? "Rider" : actor.Trim());
        var stored = FindEvent(eventId)!;
        var today = BuildToday(rider, stop.BusinessDate);
        return ToCaptureResponse(stored, duplicate: false, today);
    }

    public RiderDeviceResponse RegisterDevice(
        string? login,
        RiderDeviceRegisterRequest? request)
    {
        EnsureReady();
        if (request is null)
        {
            throw new ConfigurationRefusalException(400, "Device · unreadable");
        }
        var rider = ResolveRider(login);
        var deviceId = RequireDeviceId(request.DeviceId);
        var label = RequireOptionalText(request.Label, DeviceLabelMaxLength, "Device · label too long");
        var platform = RequireOptionalText(request.Platform, PlatformMaxLength, "Device · platform too long");
        var appVersion = RequireOptionalText(request.AppVersion, AppVersionMaxLength, "Device · version too long");
        var existing = FindDevice(deviceId);
        var now = Now();
        if (existing is not null)
        {
            if (existing.Status is "revoked" or "wiped")
            {
                throw new ConfigurationRefusalException(422, "Device · revoked");
            }
            if (!string.Equals(existing.RiderCode, rider.Code, StringComparison.OrdinalIgnoreCase))
            {
                throw new ConfigurationRefusalException(422, "Device · not on rider");
            }
            UpdateDevice(existing, rider, label, platform, appVersion, now);
        }
        else
        {
            InsertDevice(deviceId, rider, label, platform, appVersion, now);
        }
        return ToDeviceResponse(FindDevice(deviceId)!);
    }

    public RiderDeviceListResponse ListDevices()
    {
        EnsureReady();
        var items = new List<RiderDeviceResponse>();
        foreach (var row in _db.Exec(
                     "SELECT device_id, rider_code, rider_name, label, platform, " +
                     "app_version, status, registered_at, last_seen_at, revoked_at, " +
                     "revoked_by, wipe_requested, wipe_requested_at, wipe_requested_by, " +
                     "wiped_at FROM dispatch_rider_devices ORDER BY " +
                     "CASE status WHEN 'active' THEN 0 WHEN 'revoked' THEN 1 ELSE 2 END, " +
                     "last_seen_at DESC, device_id COLLATE NOCASE").Rows)
        {
            items.Add(ToDeviceResponse(ReadDevice(row)));
        }
        return new RiderDeviceListResponse(
            items,
            items.Count,
            items.Count(item => item.Status == "active"),
            items.Count(item => item.Status == "revoked"),
            items.Count(item => item.Status == "wiped"));
    }

    public RiderDeviceResponse RevokeDevice(string? deviceId, bool? wipe, string? actor)
    {
        EnsureReady();
        var id = RequireDeviceId(deviceId);
        var existing = FindDevice(id)
            ?? throw new ConfigurationRefusalException(404, "Device · not found");
        if (existing.Status == "wiped")
        {
            throw new ConfigurationRefusalException(409, "Device · already wiped");
        }
        var now = Now();
        var actorText = string.IsNullOrWhiteSpace(actor) ? "Supervisor" : actor.Trim();
        var wipeNow = wipe ?? true;
        if (existing.Status == "active")
        {
            _db.Exec(
                "UPDATE dispatch_rider_devices SET status = 'revoked', revoked_at = ?, " +
                "revoked_by = ?, wipe_requested = ?, wipe_requested_at = ?, " +
                "wipe_requested_by = ? WHERE device_id = ? COLLATE NOCASE",
                now,
                actorText,
                wipeNow ? 1 : 0,
                wipeNow ? now : null,
                wipeNow ? actorText : null,
                id);
        }
        else if (wipeNow && !existing.WipeRequested)
        {
            _db.Exec(
                "UPDATE dispatch_rider_devices SET wipe_requested = 1, " +
                "wipe_requested_at = ?, wipe_requested_by = ? " +
                "WHERE device_id = ? COLLATE NOCASE",
                now,
                actorText,
                id);
        }
        return ToDeviceResponse(FindDevice(id)!);
    }

    public RiderDeviceResponse AcknowledgeWipe(string? login, string? deviceId)
    {
        EnsureReady();
        var rider = ResolveRider(login);
        var id = RequireDeviceId(deviceId);
        var existing = FindDevice(id)
            ?? throw new ConfigurationRefusalException(404, "Device · not found");
        if (!string.Equals(existing.RiderCode, rider.Code, StringComparison.OrdinalIgnoreCase))
        {
            throw new ConfigurationRefusalException(422, "Device · not on rider");
        }
        if (existing.Status == "active")
        {
            throw new ConfigurationRefusalException(409, "Device · not revoked");
        }
        if (existing.Status == "wiped")
        {
            return ToDeviceResponse(existing);
        }
        var now = Now();
        _db.Exec(
            "UPDATE dispatch_rider_devices SET status = 'wiped', wiped_at = ?, " +
            "last_seen_at = ? WHERE device_id = ? COLLATE NOCASE",
            now,
            now,
            id);
        return ToDeviceResponse(FindDevice(id)!);
    }

    public RiderSyncResponse Sync(string? login, string? actor, RiderSyncRequest? request)
    {
        EnsureReady();
        if (request is null)
        {
            throw new ConfigurationRefusalException(400, "Sync · unreadable");
        }
        var version = (request.ClientVersion ?? string.Empty).Trim();
        var supportedText = string.Join(", ", SupportedClientVersions);
        if (!SupportedClientVersions.Contains(version, StringComparer.Ordinal))
        {
            return new RiderSyncResponse(
                version,
                false,
                supportedText,
                true,
                "version",
                false,
                request.DeviceId ?? string.Empty,
                string.Empty,
                true,
                0,
                0,
                0,
                0,
                0,
                "Update · required",
                new List<RiderSyncEventResultResponse>(),
                null);
        }
        var rider = ResolveRider(login);
        var deviceId = RequireDeviceId(request.DeviceId);
        var label = RequireOptionalText(request.DeviceLabel, DeviceLabelMaxLength, "Device · label too long");
        var platform = RequireOptionalText(request.Platform, PlatformMaxLength, "Device · platform too long");
        var appVersion = string.IsNullOrWhiteSpace(request.AppVersion)
            ? version
            : RequireOptionalText(request.AppVersion, AppVersionMaxLength, "Device · version too long");
        var existing = FindDevice(deviceId);
        if (existing is not null
            && !string.Equals(existing.RiderCode, rider.Code, StringComparison.OrdinalIgnoreCase))
        {
            throw new ConfigurationRefusalException(422, "Device · not on rider");
        }
        var events = request.Events ?? new List<RiderSyncEventRequest>();
        if (existing is not null && existing.Status is "revoked" or "wiped")
        {
            _db.Exec(
                "UPDATE dispatch_rider_devices SET last_seen_at = ?, app_version = ? " +
                "WHERE device_id = ? COLLATE NOCASE",
                Now(),
                string.IsNullOrWhiteSpace(appVersion) ? existing.AppVersion : appVersion,
                deviceId);
            var revokedResults = events.Select(DeviceRevokedResult).ToList();
            return new RiderSyncResponse(
                version,
                true,
                supportedText,
                false,
                null,
                existing.Status == "revoked" && existing.WipeRequested,
                deviceId,
                existing.Status,
                false,
                0,
                0,
                0,
                0,
                revokedResults.Count,
                "Device · revoked",
                revokedResults,
                null);
        }
        var now = Now();
        if (existing is null)
        {
            InsertDevice(deviceId, rider, label, platform, appVersion, now);
        }
        else
        {
            UpdateDevice(existing, rider, label, platform, appVersion, now);
        }
        var actorText = string.IsNullOrWhiteSpace(actor) ? login ?? "Rider" : actor.Trim();
        var results = new List<RiderSyncEventResultResponse>();
        foreach (var item in events)
        {
            var eventDeviceId = string.IsNullOrWhiteSpace(item.DeviceId)
                ? deviceId
                : item.DeviceId!.Trim();
            try
            {
                var capture = RecordStop(
                    login,
                    actorText,
                    item.StopId,
                    new RiderStopCaptureRequest(
                        item.ClientEventId,
                        eventDeviceId,
                        item.LocalSeq,
                        item.OccurredAt,
                        item.Kind,
                        item.PaymentMode,
                        item.Bags,
                        item.Reason,
                        item.Note));
                results.Add(ToSyncResult(capture));
            }
            catch (ConfigurationRefusalException refused) when (refused.State == "Stop · already recorded")
            {
                results.Add(BuildConflictResult(item, eventDeviceId, actorText));
            }
            catch (ConfigurationRefusalException refused)
            {
                results.Add(RefusedResult(item, refused));
            }
        }
        var accepted = 0;
        var duplicate = 0;
        var pending = 0;
        var conflicts = 0;
        var refusedCount = 0;
        foreach (var result in results)
        {
            if (result.Duplicate)
            {
                duplicate++;
            }
            if (result.Conflict)
            {
                conflicts++;
            }
            else if (result.Refused)
            {
                refusedCount++;
            }
            else if (result.Pending)
            {
                pending++;
            }
            else if (result.Accepted && !result.Duplicate)
            {
                accepted++;
            }
        }
        RiderTodayResponse? today = null;
        try
        {
            today = GetToday(login, null);
        }
        catch (ConfigurationRefusalException)
        {
            today = null;
        }
        return new RiderSyncResponse(
            version,
            true,
            supportedText,
            false,
            null,
            false,
            deviceId,
            "active",
            false,
            accepted,
            duplicate,
            pending,
            conflicts,
            refusedCount,
            null,
            results,
            today);
    }

    private RiderSyncEventResultResponse BuildConflictResult(
        RiderSyncEventRequest item,
        string deviceId,
        string actorText)
    {
        (string TripNo, int Sequence) parsed;
        try
        {
            parsed = ParseStopId(item.StopId);
        }
        catch (ConfigurationRefusalException refused)
        {
            return RefusedResult(item, refused);
        }
        var stop = LoadStop(parsed.TripNo, parsed.Sequence);
        if (stop is null)
        {
            return RefusedResult(item, new ConfigurationRefusalException(404, "Stop · not found"));
        }
        var winnerRows = _db.Exec(
            "SELECT client_event_id, device_id, trip_no, stop_seq, customer_code, " +
            "customer_name, kind, payment_mode, bags, amount_minor, reason, note, status, " +
            "request_no, local_seq, occurred_at, received_at, received_by " +
            "FROM dispatch_rider_stop_events WHERE trip_no = ? COLLATE NOCASE " +
            "AND stop_seq = ? ORDER BY local_seq, received_at, client_event_id LIMIT 1",
            stop.TripNo,
            stop.Sequence).Rows;
        if (winnerRows.Count == 0)
        {
            return RefusedResult(item, new ConfigurationRefusalException(409, "Stop · already recorded"));
        }
        var winner = ToEventRow(winnerRows[0]);
        var eventId = (item.ClientEventId ?? string.Empty).Trim();
        var duplicate = SuggestionExists(eventId);
        if (!duplicate)
        {
            InsertSuggestion(eventId, item, stop, winner, deviceId, actorText);
        }
        var currency = CurrencyOf(stop.TripNo);
        var kind = (item.Kind ?? string.Empty).Trim().ToLowerInvariant();
        var paymentMode = (item.PaymentMode ?? string.Empty).Trim().ToLowerInvariant();
        var bags = item.Bags ?? 0;
        var amount = string.Equals(kind, "sale", StringComparison.OrdinalIgnoreCase)
            ? Math.Max(0, bags) * stop.UnitPriceMinor
            : 0L;
        return new RiderSyncEventResultResponse(
            string.Concat(stop.TripNo, ":", parsed.Sequence.ToString(Inv)),
            eventId,
            parsed.Sequence,
            stop.CustomerCode,
            stop.CustomerName,
            false,
            duplicate,
            false,
            true,
            false,
            "stop_outcome_conflict",
            string.Concat("Stop ", parsed.Sequence.ToString(Inv), " · two devices"),
            bags,
            paymentMode,
            amount,
            FormatMoney(amount, currency),
            NullIfBlank(item.Reason),
            null,
            "Earlier receipt wins · late one kept as a suggestion",
            winner.DeviceId,
            EventLabel(winner, parsed.Sequence, currency),
            (int)winner.Bags,
            winner.PaymentMode,
            winner.AmountMinor);
    }

    private void InsertSuggestion(
        string eventId,
        RiderSyncEventRequest item,
        StopRow stop,
        RiderStopEventRow winner,
        string deviceId,
        string actorText)
    {
        var currency = CurrencyOf(stop.TripNo);
        _db.Exec(
            "INSERT INTO dispatch_rider_stop_suggestions(" +
            "client_event_id, device_id, trip_no, stop_seq, customer_code, customer_name, " +
            "kind, payment_mode, bags, amount_minor, reason, note, local_seq, occurred_at, " +
            "winner_client_event_id, winner_device_id, winner_status, winner_bags, " +
            "winner_payment_mode, winner_amount_minor, winner_recorded_label, status, " +
            "received_at, received_by) VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, " +
            "?, ?, ?, ?, ?, ?, ?, ?, ?, ?)",
            eventId,
            deviceId,
            stop.TripNo,
            stop.Sequence,
            stop.CustomerCode,
            stop.CustomerName,
            (item.Kind ?? string.Empty).Trim().ToLowerInvariant(),
            (item.PaymentMode ?? string.Empty).Trim().ToLowerInvariant(),
            item.Bags ?? 0,
            (item.Bags ?? 0) * stop.UnitPriceMinor,
            NullIfBlank(item.Reason),
            NullIfBlank(item.Note),
            item.LocalSeq ?? 0,
            NullIfBlank(item.OccurredAt),
            winner.ClientEventId,
            winner.DeviceId,
            winner.Status,
            (int)winner.Bags,
            winner.PaymentMode,
            winner.AmountMinor,
            EventLabel(winner, stop.Sequence, currency),
            "kept_as_suggestion",
            Now(),
            actorText);
    }

    private bool SuggestionExists(string eventId)
    {
        if (string.IsNullOrWhiteSpace(eventId))
        {
            return false;
        }
        return _db.Exec(
            "SELECT client_event_id FROM dispatch_rider_stop_suggestions " +
            "WHERE client_event_id = ? LIMIT 1",
            eventId).Rows.Count > 0;
    }

    private RiderSyncEventResultResponse ToSyncResult(RiderStopCaptureResponse capture)
        => new(
            capture.StopId,
            capture.ClientEventId,
            capture.Sequence,
            capture.CustomerCode,
            capture.CustomerName,
            capture.Accepted,
            capture.Duplicate,
            capture.Pending,
            false,
            false,
            capture.ResultCode,
            capture.ResultLabel,
            capture.Bags,
            capture.PaymentMode,
            capture.AmountMinor,
            capture.AmountLabel,
            capture.Reason,
            capture.PendingRequestNo,
            capture.Message,
            null,
            null,
            null,
            null,
            null);

    private RiderSyncEventResultResponse DeviceRevokedResult(RiderSyncEventRequest item)
    {
        var sequence = 0;
        var customerCode = string.Empty;
        var customerName = string.Empty;
        try
        {
            var parsed = ParseStopId(item.StopId);
            sequence = parsed.Sequence;
            var stop = LoadStop(parsed.TripNo, parsed.Sequence);
            if (stop is not null)
            {
                customerCode = stop.CustomerCode;
                customerName = stop.CustomerName;
            }
        }
        catch (ConfigurationRefusalException)
        {
            sequence = 0;
        }
        return new RiderSyncEventResultResponse(
            item.StopId ?? string.Empty,
            item.ClientEventId ?? string.Empty,
            sequence,
            customerCode,
            customerName,
            false,
            false,
            false,
            false,
            true,
            "device_revoked",
            "Device · revoked",
            item.Bags ?? 0,
            (item.PaymentMode ?? string.Empty).Trim().ToLowerInvariant(),
            0,
            FormatMoney(0, "GHS"),
            NullIfBlank(item.Reason),
            null,
            "Device · revoked",
            null,
            null,
            null,
            null,
            null);
    }

    private RiderSyncEventResultResponse RefusedResult(
        RiderSyncEventRequest item,
        ConfigurationRefusalException refused)
        => new(
            item.StopId ?? string.Empty,
            item.ClientEventId ?? string.Empty,
            0,
            string.Empty,
            string.Empty,
            false,
            false,
            false,
            false,
            true,
            RefusalCode(refused.State),
            refused.State,
            item.Bags ?? 0,
            (item.PaymentMode ?? string.Empty).Trim().ToLowerInvariant(),
            0,
            FormatMoney(0, "GHS"),
            NullIfBlank(item.Reason),
            null,
            refused.State,
            null,
            null,
            null,
            null,
            null);

    private static string RefusalCode(string state)
        => state switch
        {
            "Trip · locked" => "trip_locked",
            "Stop · not on trip" => "rider_not_on_trip",
            "Stop · not found" => "stop_not_found",
            "Stop · bags invalid" => "stop_bags_invalid",
            "Stop · mode invalid" => "stop_mode_invalid",
            "Stop · kind invalid" => "stop_kind_invalid",
            "Stop · reason required" => "stop_reason_required",
            "Stop · reason invalid" => "stop_reason_invalid",
            "Stop · event required" => "stop_event_required",
            "Stop · event invalid" => "stop_event_invalid",
            "Stop · device invalid" => "stop_device_invalid",
            "Stop · note too long" => "stop_note_too_long",
            _ => "refused",
        };

    private static string EventLabel(RiderStopEventRow row, int sequence, string currency)
    {
        if (row.Status == "pending_approval")
        {
            return string.Concat(
                row.Bags.ToString(Inv), " bags · ",
                FormatMoney(row.AmountMinor, currency), " credit · stop ",
                sequence.ToString(Inv));
        }
        if (row.Status == "skipped")
        {
            return "Skipped · no document";
        }
        return string.Concat(
            row.Bags.ToString(Inv), " bags · ",
            FormatMoney(row.AmountMinor, currency), " ",
            ModeLabel(row.PaymentMode), " · stop ",
            sequence.ToString(Inv));
    }

    private RiderDeviceRow? FindDevice(string deviceId)
    {
        var rows = _db.Exec(
            "SELECT device_id, rider_code, rider_name, label, platform, app_version, " +
            "status, registered_at, last_seen_at, revoked_at, revoked_by, " +
            "wipe_requested, wipe_requested_at, wipe_requested_by, wiped_at " +
            "FROM dispatch_rider_devices WHERE device_id = ? COLLATE NOCASE LIMIT 1",
            deviceId).Rows;
        return rows.Count == 0 ? null : ReadDevice(rows[0]);
    }

    private static RiderDeviceRow ReadDevice(TenantSqlRow row)
        => new(
            row.GetString("device_id"),
            row.GetString("rider_code"),
            row.GetString("rider_name"),
            row.GetString("label"),
            row.GetString("platform"),
            row.GetString("app_version"),
            row.GetString("status"),
            row.GetString("registered_at"),
            row.GetString("last_seen_at"),
            row.GetNullableString("revoked_at"),
            row.GetNullableString("revoked_by"),
            row.GetBool("wipe_requested"),
            row.GetNullableString("wipe_requested_at"),
            row.GetNullableString("wipe_requested_by"),
            row.GetNullableString("wiped_at"));

    private void InsertDevice(
        string deviceId,
        RiderIdentity rider,
        string label,
        string platform,
        string appVersion,
        string now)
    {
        _db.Exec(
            "INSERT INTO dispatch_rider_devices(" +
            "device_id, rider_code, rider_name, label, platform, app_version, status, " +
            "registered_at, last_seen_at, wipe_requested) " +
            "VALUES (?, ?, ?, ?, ?, ?, 'active', ?, ?, 0)",
            deviceId,
            rider.Code,
            rider.Name,
            label,
            platform,
            appVersion,
            now,
            now);
    }

    private void UpdateDevice(
        RiderDeviceRow existing,
        RiderIdentity rider,
        string label,
        string platform,
        string appVersion,
        string now)
    {
        _db.Exec(
            "UPDATE dispatch_rider_devices SET rider_code = ?, rider_name = ?, " +
            "label = ?, platform = ?, app_version = ?, last_seen_at = ? " +
            "WHERE device_id = ? COLLATE NOCASE",
            rider.Code,
            rider.Name,
            string.IsNullOrEmpty(label) ? existing.Label : label,
            string.IsNullOrEmpty(platform) ? existing.Platform : platform,
            string.IsNullOrEmpty(appVersion) ? existing.AppVersion : appVersion,
            now,
            existing.DeviceId);
    }

    private static RiderDeviceResponse ToDeviceResponse(RiderDeviceRow row)
    {
        var stateLabel = row.Status switch
        {
            "active" => "Active",
            "revoked" => row.WipeRequested
                ? "Revoked · wipe on next connection"
                : "Revoked",
            "wiped" => "Wiped",
            _ => row.Status,
        };
        return new RiderDeviceResponse(
            row.DeviceId,
            row.RiderCode,
            row.RiderName,
            row.Label,
            row.Platform,
            row.AppVersion,
            row.Status,
            stateLabel,
            row.WipeRequested,
            row.LastSeenAt,
            FormatSeen(row.LastSeenAt),
            row.RevokedAt,
            row.WipedAt);
    }

    private static string RequireDeviceId(string? value)
    {
        var trimmed = (value ?? string.Empty).Trim();
        if (trimmed.Length == 0)
        {
            throw new ConfigurationRefusalException(422, "Device · id required");
        }
        if (trimmed.Length > DeviceIdMaxLength)
        {
            throw new ConfigurationRefusalException(422, "Device · id invalid");
        }
        return trimmed;
    }

    private static string RequireOptionalText(string? value, int maxLength, string error)
    {
        var trimmed = (value ?? string.Empty).Trim();
        if (trimmed.Length > maxLength)
        {
            throw new ConfigurationRefusalException(422, error);
        }
        return trimmed;
    }

    private static string FormatSeen(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return "—";
        }
        return DateTimeOffset.TryParse(value, Inv, DateTimeStyles.RoundtripKind, out var parsed)
            ? parsed.ToString("d MMM HH:mm", Inv)
            : value!;
    }

    private string? EnsurePendingCreditRequest(
        StopRow stop,
        int bags,
        long amount,
        string? actor,
        string? login)
    {
        var existing = _db.Exec(
            "SELECT request_no FROM dispatch_credit_requests " +
            "WHERE trip_no = ? COLLATE NOCASE AND stop_seq = ? AND status = 'pending' " +
            "ORDER BY request_no LIMIT 1",
            stop.TripNo,
            stop.Sequence).Rows;
        if (existing.Count > 0)
        {
            return existing[0].GetString("request_no");
        }
        var count = _db.Exec("SELECT COUNT(*) AS n FROM dispatch_credit_requests")
            .Rows[0].GetInt64("n");
        var requestNo = string.Concat("CR-", (count + 1).ToString("D4", Inv));
        var alreadyBags = stop.CreditBags;
        var alreadyMinor = stop.CreditMinor;
        var requestedMinor = amount;
        var afterMinor = alreadyMinor + requestedMinor;
        var overMinor = Math.Max(0, afterMinor - stop.CreditLimitMinor);
        _db.Exec(
            "INSERT INTO dispatch_credit_requests(" +
            "request_no, trip_no, stop_seq, customer_code, customer_name, business_date, " +
            "limit_minor, already_on_credit_bags, already_on_credit_minor, requested_bags, " +
            "requested_minor, limit_used_after_minor, over_limit_minor, status, source, " +
            "created_by, created_at) VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?)",
            requestNo,
            stop.TripNo,
            stop.Sequence,
            stop.CustomerCode,
            stop.CustomerName,
            stop.BusinessDate,
            stop.CreditLimitMinor,
            alreadyBags,
            alreadyMinor,
            bags,
            requestedMinor,
            afterMinor,
            overMinor,
            "pending",
            "rider_offline",
            string.IsNullOrWhiteSpace(actor) ? login ?? "Rider" : actor.Trim(),
            Now());
        return requestNo;
    }

    private RiderTodayResponse BuildToday(RiderIdentity rider, string businessDate)
    {
        var tripRows = _db.Exec(
            "SELECT l.trip_no, l.business_date, l.route_name, l.route_version, l.currency, " +
            "s.rider_code, s.rider_name, s.vehicle_plate, s.vehicle_type, " +
            "CASE WHEN ts.trip_no IS NULL THEN 'open' ELSE 'settled' END AS trip_state " +
            "FROM dispatch_load_outs l " +
            "JOIN dispatch_trip_snapshots s ON s.trip_no = l.trip_no COLLATE NOCASE " +
            "LEFT JOIN trip_settlements ts ON ts.trip_no = l.trip_no COLLATE NOCASE " +
            "WHERE s.rider_code = ? COLLATE NOCASE AND l.business_date = ? " +
            "AND l.status = 'loaded' " +
            "ORDER BY CASE WHEN ts.trip_no IS NULL THEN 0 ELSE 1 END, l.trip_no DESC " +
            "LIMIT 1",
            rider.Code,
            businessDate).Rows;
        if (tripRows.Count == 0)
        {
            throw new ConfigurationRefusalException(404, "Rider · no trip");
        }
        var trip = tripRows[0];
        var tripNo = trip.GetString("trip_no");
        var routeName = trip.GetString("route_name");
        var routeCode = routeName.Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .FirstOrDefault() ?? routeName;
        var currency = trip.GetString("currency");
        var settled = string.Equals(trip.GetString("trip_state"), "settled",
            StringComparison.OrdinalIgnoreCase);
        var settlement = settled ? LoadSettlement(tripNo) : null;
        var settlementStops = settled ? LoadSettlementStops(tripNo) : new Dictionary<int, SettlementStopRow>();
        var events = LoadEvents(tripNo);
        var stops = new List<RiderTodayStopResponse>();
        foreach (var row in _db.Exec(
                     "SELECT seq, customer_code, customer_name, planned_bags, unit_price_minor, " +
                     "planned_value_minor, credit_bags, credit_minor, credit_limit_minor, " +
                     "still_available_minor FROM dispatch_load_out_stops " +
                     "WHERE trip_no = ? COLLATE NOCASE ORDER BY seq",
                     tripNo).Rows)
        {
            var sequence = (int)row.GetInt64("seq");
            var plannedBags = (int)row.GetInt64("planned_bags");
            var unitPrice = row.GetInt64("unit_price_minor");
            var plannedValue = row.GetInt64("planned_value_minor");
            var creditLimit = row.GetInt64("credit_limit_minor");
            var available = row.GetInt64("still_available_minor");
            var status = "to_record";
            var statusLabel = "To record";
            var recordedBags = 0;
            var paymentMode = string.Empty;
            var recordedValue = 0L;
            string? eventReason = null;
            string? pendingRequestNo = null;
            var pendingBags = 0;
            var pendingValue = 0L;
            var counted = false;
            if (settlementStops.TryGetValue(sequence, out var settledStop))
            {
                if (string.Equals(settledStop.Outcome, "skipped", StringComparison.OrdinalIgnoreCase))
                {
                    status = "skipped";
                    statusLabel = "Skipped · no document";
                    eventReason = settledStop.SkipReason;
                }
                else
                {
                    status = "recorded";
                    statusLabel = "Recorded";
                    recordedBags = settledStop.DeliveredBags;
                    paymentMode = settledStop.CreditMinor > 0
                        ? "credit"
                        : settledStop.MomoMinor > 0 ? "momo" : "cash";
                    recordedValue = settledStop.SaleValueMinor > 0
                        ? settledStop.SaleValueMinor
                        : recordedBags * unitPrice;
                    counted = true;
                }
            }
            else if (events.TryGetValue(sequence, out var captured))
            {
                eventReason = captured.Reason;
                pendingRequestNo = captured.RequestNo;
                if (captured.Status == "skipped")
                {
                    status = "skipped";
                    statusLabel = "Skipped · no document";
                }
                else if (captured.Status == "pending_approval")
                {
                    status = "pending_approval";
                    statusLabel = "Pending approval";
                    pendingBags = (int)captured.Bags;
                    pendingValue = captured.AmountMinor;
                }
                else
                {
                    status = "recorded";
                    statusLabel = "Recorded";
                    recordedBags = (int)captured.Bags;
                    paymentMode = captured.PaymentMode;
                    recordedValue = captured.AmountMinor;
                    counted = true;
                }
            }
            var paymentModeLabel = ModeLabel(paymentMode);
            var recordedValueLabel = FormatMoney(recordedValue, currency);
            var pendingValueLabel = FormatMoney(pendingValue, currency);
            var recordedLabel = status == "recorded"
                ? string.Concat(
                    recordedBags.ToString(Inv), " bags · ",
                    recordedValueLabel, " ",
                    paymentModeLabel, " · stop ",
                    sequence.ToString(Inv))
                : status == "skipped" ? "Skipped · no document" : string.Empty;
            var pendingLabel = status == "pending_approval"
                ? string.Concat(
                    pendingBags.ToString(Inv), " bags · ",
                    pendingValueLabel, " credit · stop ",
                    sequence.ToString(Inv))
                : string.Empty;
            stops.Add(new RiderTodayStopResponse(
                string.Concat(tripNo, ":", sequence.ToString(Inv)),
                sequence,
                row.GetString("customer_code"),
                row.GetString("customer_name"),
                plannedBags,
                unitPrice,
                FormatMoney(unitPrice, currency),
                plannedValue,
                FormatMoney(plannedValue, currency),
                creditLimit,
                FormatMoney(creditLimit, currency),
                available,
                FormatMoney(available, currency),
                status,
                statusLabel,
                recordedBags,
                paymentMode,
                paymentModeLabel,
                recordedValue,
                recordedValueLabel,
                recordedLabel,
                pendingBags,
                pendingValue,
                pendingValueLabel,
                pendingLabel,
                pendingRequestNo,
                counted,
                eventReason));
        }

        long cash;
        long momo;
        long credit;
        if (settlement is not null)
        {
            cash = settlement.CashMinor;
            momo = settlement.MomoMinor;
            credit = settlement.CreditMinor;
        }
        else
        {
            cash = stops.Where(item => item.Status == "recorded" && item.PaymentMode == "cash")
                .Sum(item => item.RecordedValueMinor);
            momo = stops.Where(item => item.Status == "recorded" && item.PaymentMode == "momo")
                .Sum(item => item.RecordedValueMinor);
            credit = stops.Where(item => item.Status == "recorded" && item.PaymentMode == "credit")
                .Sum(item => item.RecordedValueMinor);
        }
        var recordedCount = stops.Count(item => item.Status == "recorded");
        var skippedCount = stops.Count(item => item.Status == "skipped");
        var pendingCount = stops.Count(item => item.Status == "pending_approval");
        var shopName = ShopName();
        var now = _clock();
        return new RiderTodayResponse(
            businessDate,
            DateLabel(businessDate),
            shopName,
            rider.Code,
            trip.GetString("rider_name"),
            trip.GetString("vehicle_plate"),
            tripNo,
            routeName,
            routeCode,
            string.Concat(routeCode, " · ", tripNo),
            settled ? "settled" : "open",
            !settled,
            now.ToString("O", Inv),
            now.ToString("HH:mm", Inv),
            stops.Count,
            recordedCount,
            skippedCount,
            pendingCount,
            string.Concat(
                recordedCount.ToString(Inv), " of ", stops.Count.ToString(Inv),
                " stops recorded"),
            stops,
            SkipReasons.ToList(),
            new RiderTripMoneyResponse(
                cash,
                FormatMoney(cash, currency),
                momo,
                FormatMoney(momo, currency),
                credit,
                FormatMoney(credit, currency)));
    }

    private RiderStopCaptureResponse ToCaptureResponse(
        RiderStopEventRow row,
        bool duplicate,
        RiderTodayResponse today)
    {
        var currency = CurrencyOf(row.TripNo);
        var pending = row.Status == "pending_approval";
        var skipped = row.Status == "skipped";
        var resultCode = pending
            ? "credit_approval_pending"
            : skipped ? "skipped" : "recorded";
        var resultLabel = pending
            ? "Pending approval"
            : skipped ? "Skipped · no document" : "Recorded";
        return new RiderStopCaptureResponse(
            Accepted: !pending,
            Duplicate: duplicate,
            Pending: pending,
            ResultCode: resultCode,
            ResultLabel: resultLabel,
            ClientEventId: row.ClientEventId,
            TripNo: row.TripNo,
            StopId: string.Concat(row.TripNo, ":", row.StopSeq.ToString(Inv)),
            Sequence: row.StopSeq,
            CustomerCode: row.CustomerCode,
            CustomerName: row.CustomerName,
            Status: row.Status,
            StatusLabel: resultLabel,
            Bags: (int)row.Bags,
            PaymentMode: row.PaymentMode,
            AmountMinor: row.AmountMinor,
            AmountLabel: FormatMoney(row.AmountMinor, currency),
            Reason: row.Reason,
            PendingRequestNo: row.RequestNo,
            Message: pending ? "Stop stays open · not counted as served" : null,
            Today: today);
    }

    private RiderIdentity ResolveRider(string? login)
    {
        var normalized = (login ?? string.Empty).Trim();
        if (normalized.Length == 0)
        {
            throw new ConfigurationRefusalException(422, "Rider · not linked");
        }
        var rows = _db.Exec(
            "SELECT code, name, active FROM dispatch_riders " +
            "WHERE account_login = ? COLLATE NOCASE LIMIT 1",
            normalized).Rows;
        if (rows.Count == 0)
        {
            throw new ConfigurationRefusalException(422, "Rider · not linked");
        }
        if (!rows[0].GetBool("active"))
        {
            throw new ConfigurationRefusalException(422, "Rider · inactive");
        }
        return new RiderIdentity(rows[0].GetString("code"), rows[0].GetString("name"));
    }

    private string ResolveDate(RiderIdentity rider, string? date)
    {
        if (!string.IsNullOrWhiteSpace(date))
        {
            return NormalizeDate(date!);
        }
        var rows = _db.Exec(
            "SELECT MAX(l.business_date) AS latest FROM dispatch_load_outs l " +
            "JOIN dispatch_trip_snapshots s ON s.trip_no = l.trip_no COLLATE NOCASE " +
            "WHERE s.rider_code = ? COLLATE NOCASE AND l.status = 'loaded'",
            rider.Code).Rows;
        var latest = rows.Count == 0 ? null : rows[0].GetNullableString("latest");
        if (string.IsNullOrWhiteSpace(latest))
        {
            throw new ConfigurationRefusalException(404, "Rider · no trip");
        }
        return NormalizeDate(latest!);
    }

    private static string NormalizeDate(string value)
    {
        var trimmed = value.Trim();
        if (!DateOnly.TryParseExact(
                trimmed,
                "yyyy-MM-dd",
                Inv,
                DateTimeStyles.None,
                out var parsed))
        {
            throw new ConfigurationRefusalException(422, "Rider · date invalid");
        }
        return parsed.ToString("yyyy-MM-dd", Inv);
    }

    private static (string TripNo, int Sequence) ParseStopId(string? stopId)
    {
        var text = (stopId ?? string.Empty).Trim();
        var marker = text.LastIndexOf(':');
        if (marker <= 0
            || marker >= text.Length - 1
            || !int.TryParse(text[(marker + 1)..], NumberStyles.Integer, Inv, out var sequence))
        {
            throw new ConfigurationRefusalException(404, "Stop · not found");
        }
        return (text[..marker], sequence);
    }

    private StopRow? LoadStop(string tripNo, int sequence)
    {
        var rows = _db.Exec(
            "SELECT l.trip_no, l.business_date, l.route_name, l.currency, " +
            "s.rider_code, st.seq, st.customer_code, st.customer_name, st.planned_bags, " +
            "st.unit_price_minor, st.planned_value_minor, st.credit_bags, st.credit_minor, " +
            "st.credit_limit_minor, st.still_available_minor, st.pending_request_no " +
            "FROM dispatch_load_outs l " +
            "JOIN dispatch_trip_snapshots s ON s.trip_no = l.trip_no COLLATE NOCASE " +
            "JOIN dispatch_load_out_stops st ON st.trip_no = l.trip_no COLLATE NOCASE " +
            "WHERE l.trip_no = ? COLLATE NOCASE AND st.seq = ? AND l.status = 'loaded' " +
            "LIMIT 1",
            tripNo,
            sequence).Rows;
        if (rows.Count == 0)
        {
            return null;
        }
        var row = rows[0];
        return new StopRow(
            row.GetString("trip_no"),
            row.GetString("business_date"),
            row.GetString("route_name"),
            row.GetString("currency"),
            row.GetString("rider_code"),
            (int)row.GetInt64("seq"),
            row.GetString("customer_code"),
            row.GetString("customer_name"),
            (int)row.GetInt64("planned_bags"),
            row.GetInt64("unit_price_minor"),
            row.GetInt64("planned_value_minor"),
            (int)row.GetInt64("credit_bags"),
            row.GetInt64("credit_minor"),
            row.GetInt64("credit_limit_minor"),
            row.GetInt64("still_available_minor"),
            NullIfBlank(row.GetNullableString("pending_request_no")));
    }

    private bool IsSettled(string tripNo)
        => _db.Exec(
            "SELECT COUNT(*) AS n FROM trip_settlements WHERE trip_no = ? COLLATE NOCASE",
            tripNo).Rows[0].GetInt64("n") > 0;

    private RiderStopEventRow? FindEvent(string clientEventId)
    {
        var rows = _db.Exec(
            "SELECT client_event_id, device_id, trip_no, stop_seq, customer_code, " +
            "customer_name, kind, payment_mode, bags, amount_minor, reason, note, status, " +
            "request_no, local_seq, occurred_at, received_at, received_by " +
            "FROM dispatch_rider_stop_events WHERE client_event_id = ? LIMIT 1",
            clientEventId).Rows;
        return rows.Count == 0 ? null : ToEventRow(rows[0]);
    }

    private Dictionary<int, RiderStopEventRow> LoadEvents(string tripNo)
    {
        var result = new Dictionary<int, RiderStopEventRow>();
        foreach (var row in _db.Exec(
                     "SELECT client_event_id, device_id, trip_no, stop_seq, customer_code, " +
                     "customer_name, kind, payment_mode, bags, amount_minor, reason, note, status, " +
                     "request_no, local_seq, occurred_at, received_at, received_by " +
                     "FROM dispatch_rider_stop_events WHERE trip_no = ? COLLATE NOCASE " +
                     "ORDER BY local_seq, received_at, client_event_id",
                     tripNo).Rows)
        {
            var item = ToEventRow(row);
            result.TryAdd(item.StopSeq, item);
        }
        return result;
    }

    private SettlementRow? LoadSettlement(string tripNo)
    {
        var rows = _db.Exec(
            "SELECT cash_minor, momo_minor, credit_minor FROM trip_settlements " +
            "WHERE trip_no = ? COLLATE NOCASE LIMIT 1",
            tripNo).Rows;
        return rows.Count == 0
            ? null
            : new SettlementRow(
                rows[0].GetInt64("cash_minor"),
                rows[0].GetInt64("momo_minor"),
                rows[0].GetInt64("credit_minor"));
    }

    private Dictionary<int, SettlementStopRow> LoadSettlementStops(string tripNo)
    {
        var result = new Dictionary<int, SettlementStopRow>();
        foreach (var row in _db.Exec(
                     "SELECT seq, outcome, delivered_bags, skip_reason, sale_value_minor, " +
                     "cash_minor, momo_minor, credit_minor FROM trip_settlement_stops " +
                     "WHERE trip_no = ? COLLATE NOCASE",
                     tripNo).Rows)
        {
            result[(int)row.GetInt64("seq")] = new SettlementStopRow(
                row.GetString("outcome"),
                (int)row.GetInt64("delivered_bags"),
                NullIfBlank(row.GetNullableString("skip_reason")),
                row.GetInt64("sale_value_minor"),
                row.GetInt64("cash_minor"),
                row.GetInt64("momo_minor"),
                row.GetInt64("credit_minor"));
        }
        return result;
    }

    private string CurrencyOf(string tripNo)
    {
        var rows = _db.Exec(
            "SELECT currency FROM dispatch_load_outs WHERE trip_no = ? COLLATE NOCASE LIMIT 1",
            tripNo).Rows;
        var currency = rows.Count == 0 ? null : rows[0].GetNullableString("currency");
        return string.IsNullOrWhiteSpace(currency) ? "GHS" : currency!;
    }

    private string ShopName()
    {
        var rows = _db.Exec("SELECT value FROM tenant_meta WHERE key = 'name'").Rows;
        var value = rows.Count == 0 ? null : rows[0].GetNullableString("value");
        return string.IsNullOrWhiteSpace(value) ? "NsuoSika" : value!;
    }

    private static RiderStopEventRow ToEventRow(TenantSqlRow row)
        => new(
            row.GetString("client_event_id"),
            row.GetString("device_id"),
            row.GetString("trip_no"),
            (int)row.GetInt64("stop_seq"),
            row.GetString("customer_code"),
            row.GetString("customer_name"),
            row.GetString("kind"),
            row.GetString("payment_mode"),
            row.GetInt64("bags"),
            row.GetInt64("amount_minor"),
            NullIfBlank(row.GetNullableString("reason")),
            NullIfBlank(row.GetNullableString("note")),
            row.GetString("status"),
            NullIfBlank(row.GetNullableString("request_no")),
            row.GetInt64("local_seq"),
            NullIfBlank(row.GetNullableString("occurred_at")),
            row.GetString("received_at"),
            row.GetString("received_by"));

    private static string ModeLabel(string mode)
        => mode switch
        {
            "cash" => "cash",
            "momo" => "MoMo",
            "credit" => "credit",
            _ => string.Empty,
        };

    private static string DateLabel(string date)
        => DateOnly.ParseExact(date, "yyyy-MM-dd", Inv).ToString("d MMMM yyyy", Inv);

    private static string FormatMoney(long minor, string currency)
    {
        var mark = currency == "GHS" ? "GH¢" : string.Concat(currency, " ");
        return string.Concat(
            mark,
            (minor / 100m).ToString("N2", Inv));
    }

    private static string? NullIfBlank(string? value)
        => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private void EnsureReady() => TenantMigrations.ApplyPending(_db, _clock);

    private string Now() => _clock().ToString("O", Inv);

    private sealed record RiderIdentity(string Code, string Name);

    private sealed record RiderDeviceRow(
        string DeviceId,
        string RiderCode,
        string RiderName,
        string Label,
        string Platform,
        string AppVersion,
        string Status,
        string RegisteredAt,
        string LastSeenAt,
        string? RevokedAt,
        string? RevokedBy,
        bool WipeRequested,
        string? WipeRequestedAt,
        string? WipeRequestedBy,
        string? WipedAt);

    private sealed record StopRow(
        string TripNo,
        string BusinessDate,
        string RouteName,
        string Currency,
        string RiderCode,
        int Sequence,
        string CustomerCode,
        string CustomerName,
        int PlannedBags,
        long UnitPriceMinor,
        long PlannedValueMinor,
        int CreditBags,
        long CreditMinor,
        long CreditLimitMinor,
        long CreditAvailableMinor,
        string? PendingRequestNo);

    private sealed record RiderStopEventRow(
        string ClientEventId,
        string DeviceId,
        string TripNo,
        int StopSeq,
        string CustomerCode,
        string CustomerName,
        string Kind,
        string PaymentMode,
        long Bags,
        long AmountMinor,
        string? Reason,
        string? Note,
        string Status,
        string? RequestNo,
        long LocalSeq,
        string? OccurredAt,
        string ReceivedAt,
        string ReceivedBy);

    private sealed record SettlementRow(long CashMinor, long MomoMinor, long CreditMinor);

    private sealed record SettlementStopRow(
        string Outcome,
        int DeliveredBags,
        string? SkipReason,
        long SaleValueMinor,
        long CashMinor,
        long MomoMinor,
        long CreditMinor);
}
