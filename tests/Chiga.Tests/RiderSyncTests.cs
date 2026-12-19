using Chiga.Core;
using Xunit;

namespace Chiga.Tests;

public class RiderSyncTests
{
    private static readonly DateTimeOffset FixedNow = new(2026, 12, 1, 12, 20, 0, TimeSpan.Zero);

    private static readonly (string Code, string Name, int Bags, long Limit)[] FrameStops =
    {
        ("C-001", "Maame Serwaa Provisions", 25, 20_000),
        ("C-002", "Golden Spoon Chop Bar", 30, 15_000),
        ("C-003", "Kiosk Ama", 20, 0),
        ("C-004", "Market Stall 14", 24, 0),
        ("C-005", "Nii Armah Provisions", 12, 0),
        ("C-006", "Sister Efua", 10, 0),
        ("C-007", "Tema Station Kiosk", 30, 20_000),
        ("C-008", "Alhaji Fuseini", 25, 0),
        ("C-009", "Mama Adjei", 20, 0),
        ("C-010", "Official Town Shop", 40, 0),
        ("C-011", "Zongo Junction Store", 36, 0),
        ("C-012", "Community 22 Kiosk", 28, 0),
    };

    private static void SeedLoadedTrip(SqliteTenantDatabase db)
    {
        var lines = new ProductLineStore(db, () => FixedNow);
        lines.Create(new ProductLineCreateRequest
        {
            Code = "sachet",
            AtomicUnit = "bag",
            UnitsPerSellable = 30,
            UnitVolumeMl = 500,
            Returnable = false,
        });
        new ProductStore(db, () => FixedNow).Create(new ProductCreateRequest
        {
            LineCode = "sachet",
            Sku = "SACHET-BAG",
            Name = "Sachet water · bag",
            VolumeMl = 15000,
            ShelfLifeDays = 90,
            TaxRateCode = null,
        });
        new PriceListStore(db, () => FixedNow).Create(new PriceListCreateRequest
        {
            Sku = "SACHET-BAG",
            CustomerTier = "retail",
            Scope = "Opening",
            PriceMinor = 1200,
            Currency = "GHS",
            EffectiveFrom = "2026-12-01",
            EffectiveTo = null,
        }, "Auntie Akos");
        new VehicleStore(db, () => FixedNow).Create(new VehicleCreateRequest
        {
            Plate = "GT-4521-24",
            Type = "Kia truck",
            CapacityBags = 1000,
        }, "Auntie Akos");
        new RiderStore(db, () => FixedNow).Create(new RiderCreateRequest
        {
            Code = "R-001",
            Name = "Musah Ibrahim",
            Phone = "024 400 0002",
        }, "Auntie Akos");
        db.Exec(
            "UPDATE dispatch_riders SET account_login = ? WHERE code = 'R-001'",
            "musah@nsuosika.local");
        var customers = new CustomerStore(db, () => FixedNow);
        foreach (var stop in FrameStops)
        {
            customers.Create(new CustomerCreateRequest
            {
                Code = stop.Code,
                Name = stop.Name,
                Area = "Ashaiman",
                Phone = "024 400 0001",
                Type = "Retailer",
                Tier = "Retail",
                CreditLimitMinor = stop.Limit,
                CreditDays = 7,
            }, "Auntie Akos");
        }
        new RouteStore(db, () => FixedNow).Create(new RouteCreateRequest
        {
            Name = "ASH-01 Ashaiman",
            Weekday = "tuesday",
            RiderCode = "R-001",
            VehiclePlate = "GT-4521-24",
            EffectiveFrom = "2026-11-01",
            Stops = FrameStops.Select(stop => new RouteStopRequest
            {
                CustomerCode = stop.Code,
                DefaultBags = stop.Bags,
            }).ToList(),
        }, "Auntie Akos");
        db.Exec(
            "INSERT INTO production_batches(" +
            "batch_code, run_no, product_sku, product_name, good_bags, " +
            "cost_per_good_bag_minor, currency, expiry_date, shelf_life_days, " +
            "released_at, released_by, film_lot, created_at) " +
            "VALUES ('B-0412-A', 'R-0411', 'SACHET-BAG', 'Sachet water · bag', 489, 560, " +
            "'GHS', '2027-03-01', 90, '2026-12-01T12:30:00Z', 'Auntie Akos', " +
            "'FL-2026-118', '2026-12-01T12:30:00Z')");
        var loadOuts = new LoadOutStore(db, () => FixedNow);
        var created = loadOuts.Create(new LoadOutCreateRequest
        {
            TripNo = "T-1201-A",
            BusinessDate = "2026-12-01",
            RouteName = "ASH-01 Ashaiman",
            Stops = new List<LoadOutStopRequest>
            {
                new() { CustomerCode = "C-007", CreditBags = 12 },
            },
        }, "Yaw Mensah");
        Assert.Equal("ready", created.Status);
        var confirmed = loadOuts.Confirm("T-1201-A", "Yaw Mensah");
        Assert.Equal("loaded", confirmed.Status);
    }

    private static RiderSyncEventRequest SaleEvent(
        string eventId,
        string stopId,
        string mode,
        int bags,
        int seq)
        => new()
        {
            StopId = stopId,
            ClientEventId = eventId,
            LocalSeq = seq,
            OccurredAt = "2026-12-01T12:20:00Z",
            Kind = "sale",
            PaymentMode = mode,
            Bags = bags,
        };

    private static RiderSyncRequest SyncRequest(
        string deviceId,
        string version,
        params RiderSyncEventRequest[] events)
        => new()
        {
            ClientVersion = version,
            DeviceId = deviceId,
            DeviceLabel = "Musah handset",
            Platform = "web",
            AppVersion = version,
            Events = events.ToList(),
        };

    [Fact]
    public void Client_Version_Unsupported_Pauses_Without_Writing()
    {
        using var db = new SqliteTenantDatabase();
        SeedLoadedTrip(db);
        var store = new RiderHandsetStore(db, () => FixedNow);

        var unsupported = store.Sync(
            "musah@nsuosika.local",
            "Musah Ibrahim",
            SyncRequest(
                "dev-01",
                "0.9.0",
                SaleEvent("evt-old-1", "T-1201-A:2", "cash", 10, 1)));
        Assert.False(unsupported.ClientVersionSupported);
        Assert.True(unsupported.Paused);
        Assert.Equal("version", unsupported.PauseReason);
        Assert.True(unsupported.QueueKept);
        Assert.Equal("Update · required", unsupported.Message);
        Assert.Equal("1.3.0, 1.4.0", unsupported.SupportedVersions);
        Assert.Equal(0, unsupported.Accepted);
        Assert.Empty(unsupported.Results);
        Assert.Equal(0, store.ListDevices().Total);
        var unchanged = store.GetToday("musah@nsuosika.local", "2026-12-01");
        Assert.Equal("to_record", unchanged.Stops.Single(stop => stop.Sequence == 2).Status);
        Assert.Equal(0, unchanged.RecordedCount);

        var previous = store.Sync(
            "musah@nsuosika.local",
            "Musah Ibrahim",
            SyncRequest("dev-01", "1.3.0"));
        Assert.True(previous.ClientVersionSupported);
        Assert.False(previous.Paused);
        Assert.Equal("active", previous.DeviceState);
        Assert.Equal(1, store.ListDevices().Active);
    }

    [Fact]
    public void Sync_Registers_Device_Records_Events_And_Replays_Duplicate()
    {
        using var db = new SqliteTenantDatabase();
        SeedLoadedTrip(db);
        var store = new RiderHandsetStore(db, () => FixedNow);

        var first = store.Sync(
            "musah@nsuosika.local",
            "Musah Ibrahim",
            SyncRequest(
                "dev-01",
                "1.4.0",
                SaleEvent("evt-cash-2", "T-1201-A:2", "cash", 10, 1),
                new RiderSyncEventRequest
                {
                    StopId = "T-1201-A:3",
                    ClientEventId = "evt-skip-3",
                    LocalSeq = 2,
                    OccurredAt = "2026-12-01T12:21:00Z",
                    Kind = "skip",
                    Reason = "Shop closed",
                }));
        Assert.True(first.ClientVersionSupported);
        Assert.False(first.Paused);
        Assert.False(first.Wipe);
        Assert.Equal("active", first.DeviceState);
        Assert.Equal(2, first.Accepted);
        Assert.Equal(0, first.Duplicate);
        Assert.Equal(0, first.Conflicts);
        Assert.Equal(0, first.Refused);
        Assert.Equal(2, first.Results.Count);
        Assert.Equal("recorded", first.Results[0].ResultCode);
        Assert.Equal("T-1201-A:2", first.Results[0].StopId);
        Assert.Equal("GH¢120.00", first.Results[0].AmountLabel);
        Assert.Equal("skipped", first.Results[1].ResultCode);
        Assert.Equal("Skipped · no document", first.Results[1].ResultLabel);
        Assert.NotNull(first.Today);
        Assert.Equal(1, first.Today!.RecordedCount);
        Assert.Equal(1, first.Today.SkippedCount);
        Assert.Equal(12_000, first.Today.Money.CashMinor);

        var devices = store.ListDevices();
        Assert.Equal(1, devices.Total);
        Assert.Equal(1, devices.Active);
        var device = devices.Items.Single();
        Assert.Equal("dev-01", device.DeviceId);
        Assert.Equal("R-001", device.RiderCode);
        Assert.Equal("Musah Ibrahim", device.RiderName);
        Assert.Equal("Musah handset", device.Label);
        Assert.Equal("web", device.Platform);
        Assert.Equal("1.4.0", device.AppVersion);
        Assert.Equal("Active", device.StateLabel);
        Assert.NotEqual("—", device.LastSeenLabel);

        var replay = store.Sync(
            "musah@nsuosika.local",
            "Musah Ibrahim",
            SyncRequest(
                "dev-01",
                "1.4.0",
                SaleEvent("evt-cash-2", "T-1201-A:2", "cash", 10, 1),
                new RiderSyncEventRequest
                {
                    StopId = "T-1201-A:3",
                    ClientEventId = "evt-skip-3",
                    LocalSeq = 2,
                    OccurredAt = "2026-12-01T12:21:00Z",
                    Kind = "skip",
                    Reason = "Shop closed",
                }));
        Assert.Equal(0, replay.Accepted);
        Assert.Equal(2, replay.Duplicate);
        Assert.All(replay.Results, result => Assert.True(result.Duplicate));
        Assert.Equal(1, replay.Today!.RecordedCount);
        Assert.Equal(1, replay.Today.SkippedCount);
        var eventCount = db.Exec("SELECT COUNT(*) AS n FROM dispatch_rider_stop_events")
            .Rows[0].GetInt64("n");
        Assert.Equal(2, eventCount);

        var pending = store.Sync(
            "musah@nsuosika.local",
            "Musah Ibrahim",
            SyncRequest(
                "dev-01",
                "1.4.0",
                SaleEvent("evt-credit-7", "T-1201-A:7", "credit", 12, 3)));
        Assert.Equal(0, pending.Accepted);
        Assert.Equal(1, pending.Pending);
        Assert.Equal("credit_approval_pending", pending.Results[0].ResultCode);
        Assert.Equal("CR-0001", pending.Results[0].PendingRequestNo);
        Assert.Equal(14_400, pending.Results[0].AmountMinor);
        Assert.Equal(1, pending.Today!.PendingCount);
        Assert.Equal(0, pending.Today.Money.CreditMinor);
    }

    [Fact]
    public void Sync_Conflict_Keeps_Winner_And_Writes_One_Suggestion()
    {
        using var db = new SqliteTenantDatabase();
        SeedLoadedTrip(db);
        var store = new RiderHandsetStore(db, () => FixedNow);

        var winner = store.Sync(
            "musah@nsuosika.local",
            "Musah Ibrahim",
            SyncRequest(
                "dev-01",
                "1.4.0",
                SaleEvent("evt-win-6", "T-1201-A:6", "cash", 10, 1)));
        Assert.Equal(1, winner.Accepted);

        var losing = store.Sync(
            "musah@nsuosika.local",
            "Musah Ibrahim",
            SyncRequest(
                "dev-02",
                "1.4.0",
                SaleEvent("evt-lose-6", "T-1201-A:6", "cash", 10, 1)));
        Assert.Equal(0, losing.Accepted);
        Assert.Equal(0, losing.Refused);
        Assert.Equal(1, losing.Conflicts);
        Assert.Equal(0, losing.Duplicate);
        var conflict = losing.Results.Single();
        Assert.True(conflict.Conflict);
        Assert.False(conflict.Accepted);
        Assert.False(conflict.Refused);
        Assert.False(conflict.Duplicate);
        Assert.Equal("stop_outcome_conflict", conflict.ResultCode);
        Assert.Equal("Stop 6 · two devices", conflict.ResultLabel);
        Assert.Equal("Earlier receipt wins · late one kept as a suggestion", conflict.Message);
        Assert.Equal("evt-lose-6", conflict.ClientEventId);
        Assert.Equal("dev-01", conflict.WinnerDeviceId);
        Assert.Equal("Sister Efua", conflict.CustomerName);
        Assert.Equal(6, conflict.Sequence);
        Assert.Equal("10 bags · GH¢120.00 cash · stop 6", conflict.WinnerRecordedLabel);
        Assert.Equal(10, conflict.WinnerBags);
        Assert.Equal("cash", conflict.WinnerPaymentMode);
        Assert.Equal(12_000, conflict.WinnerAmountMinor);
        Assert.Null(conflict.PendingRequestNo);
        Assert.NotNull(losing.Today);
        var sister = losing.Today!.Stops.Single(stop => stop.Sequence == 6);
        Assert.Equal("recorded", sister.Status);
        Assert.Equal("10 bags · GH¢120.00 cash · stop 6", sister.RecordedLabel);
        Assert.Equal(1, losing.Today.RecordedCount);

        var replay = store.Sync(
            "musah@nsuosika.local",
            "Musah Ibrahim",
            SyncRequest(
                "dev-02",
                "1.4.0",
                SaleEvent("evt-lose-6", "T-1201-A:6", "cash", 10, 1)));
        Assert.Equal(1, replay.Conflicts);
        Assert.Equal(1, replay.Duplicate);
        var replayConflict = replay.Results.Single();
        Assert.True(replayConflict.Conflict);
        Assert.True(replayConflict.Duplicate);
        Assert.Equal("stop_outcome_conflict", replayConflict.ResultCode);
        Assert.Equal("dev-01", replayConflict.WinnerDeviceId);
        Assert.Equal(1, replay.Today!.RecordedCount);

        var suggestions = db.Exec(
            "SELECT client_event_id, winner_client_event_id, winner_device_id, " +
            "winner_recorded_label, status FROM dispatch_rider_stop_suggestions").Rows;
        Assert.Single(suggestions);
        Assert.Equal("evt-lose-6", suggestions[0].GetString("client_event_id"));
        Assert.Equal("evt-win-6", suggestions[0].GetString("winner_client_event_id"));
        Assert.Equal("dev-01", suggestions[0].GetString("winner_device_id"));
        Assert.Equal("10 bags · GH¢120.00 cash · stop 6",
            suggestions[0].GetString("winner_recorded_label"));
        Assert.Equal("kept_as_suggestion", suggestions[0].GetString("status"));
        Assert.Equal(2, store.ListDevices().Active);
    }

    [Fact]
    public void Revoked_Device_Is_Refused_Before_Apply_And_Wipe_Ack_Closes()
    {
        using var db = new SqliteTenantDatabase();
        SeedLoadedTrip(db);
        var store = new RiderHandsetStore(db, () => FixedNow);

        var registered = store.Sync(
            "musah@nsuosika.local",
            "Musah Ibrahim",
            SyncRequest("dev-01", "1.4.0"));
        Assert.Equal("active", registered.DeviceState);

        var revoked = store.RevokeDevice("dev-01", true, "Yaw Mensah");
        Assert.Equal("revoked", revoked.Status);
        Assert.Equal("Revoked · wipe on next connection", revoked.StateLabel);
        Assert.True(revoked.WipeRequested);
        Assert.NotNull(revoked.RevokedAt);
        var listed = store.ListDevices();
        Assert.Equal(1, listed.Revoked);
        Assert.Equal(0, listed.Active);

        var next = store.Sync(
            "musah@nsuosika.local",
            "Musah Ibrahim",
            SyncRequest(
                "dev-01",
                "1.4.0",
                SaleEvent("evt-after-revoke", "T-1201-A:2", "cash", 10, 1)));
        Assert.True(next.ClientVersionSupported);
        Assert.False(next.Paused);
        Assert.True(next.Wipe);
        Assert.False(next.QueueKept);
        Assert.Equal("revoked", next.DeviceState);
        Assert.Equal("Device · revoked", next.Message);
        Assert.Equal(0, next.Accepted);
        Assert.Equal(1, next.Refused);
        Assert.Equal(0, next.Conflicts);
        var refused = next.Results.Single();
        Assert.True(refused.Refused);
        Assert.False(refused.Accepted);
        Assert.False(refused.Conflict);
        Assert.Equal("device_revoked", refused.ResultCode);
        Assert.Equal("Device · revoked", refused.ResultLabel);
        Assert.Equal("T-1201-A:2", refused.StopId);
        Assert.Null(next.Today);
        var today = store.GetToday("musah@nsuosika.local", "2026-12-01");
        Assert.Equal("to_record", today.Stops.Single(stop => stop.Sequence == 2).Status);
        Assert.Equal(0, today.RecordedCount);
        Assert.Equal(0, db.Exec("SELECT COUNT(*) AS n FROM dispatch_rider_stop_events")
            .Rows[0].GetInt64("n"));

        var wiped = store.AcknowledgeWipe("musah@nsuosika.local", "dev-01");
        Assert.Equal("wiped", wiped.Status);
        Assert.Equal("Wiped", wiped.StateLabel);
        Assert.NotNull(wiped.WipedAt);
        Assert.Equal("wiped", store.AcknowledgeWipe("musah@nsuosika.local", "dev-01").Status);
        Assert.Equal(1, store.ListDevices().Wiped);

        var afterWipe = store.Sync(
            "musah@nsuosika.local",
            "Musah Ibrahim",
            SyncRequest(
                "dev-01",
                "1.4.0",
                SaleEvent("evt-after-wipe", "T-1201-A:2", "cash", 10, 1)));
        Assert.Equal("wiped", afterWipe.DeviceState);
        Assert.False(afterWipe.Wipe);
        Assert.Equal("device_revoked", afterWipe.Results.Single().ResultCode);
        Assert.Equal(0, afterWipe.Accepted);

        var reRegister = Assert.Throws<ConfigurationRefusalException>(() =>
            store.RegisterDevice("musah@nsuosika.local", new RiderDeviceRegisterRequest
            {
                DeviceId = "dev-01",
                Label = "Musah handset",
            }));
        Assert.Equal(422, reRegister.Status);
        Assert.Equal("Device · revoked", reRegister.State);
    }

    [Fact]
    public void Device_Registration_List_And_Refusals()
    {
        using var db = new SqliteTenantDatabase();
        SeedLoadedTrip(db);
        var store = new RiderHandsetStore(db, () => FixedNow);

        var created = store.RegisterDevice("musah@nsuosika.local", new RiderDeviceRegisterRequest
        {
            DeviceId = "dev-01",
            Label = "Musah handset",
            Platform = "web",
            AppVersion = "1.4.0",
        });
        Assert.Equal("active", created.Status);
        Assert.Equal("Active", created.StateLabel);
        Assert.Equal("dev-01", created.DeviceId);
        var updated = store.RegisterDevice("musah@nsuosika.local", new RiderDeviceRegisterRequest
        {
            DeviceId = "dev-01",
            Label = "Musah phone",
        });
        Assert.Equal("Musah phone", updated.Label);
        Assert.Equal("web", updated.Platform);
        Assert.Equal(1, store.ListDevices().Total);

        var activeWipe = Assert.Throws<ConfigurationRefusalException>(() =>
            store.AcknowledgeWipe("musah@nsuosika.local", "dev-01"));
        Assert.Equal(409, activeWipe.Status);
        Assert.Equal("Device · not revoked", activeWipe.State);
        var unknownRevoke = Assert.Throws<ConfigurationRefusalException>(() =>
            store.RevokeDevice("dev-unknown", true, "Yaw Mensah"));
        Assert.Equal(404, unknownRevoke.Status);
        Assert.Equal("Device · not found", unknownRevoke.State);
        var missingId = Assert.Throws<ConfigurationRefusalException>(() =>
            store.RegisterDevice("musah@nsuosika.local", new RiderDeviceRegisterRequest()));
        Assert.Equal(422, missingId.Status);
        Assert.Equal("Device · id required", missingId.State);
        var tooLong = Assert.Throws<ConfigurationRefusalException>(() =>
            store.RegisterDevice("musah@nsuosika.local", new RiderDeviceRegisterRequest
            {
                DeviceId = "dev-02",
                Label = new string('x', 121),
            }));
        Assert.Equal(422, tooLong.Status);
        Assert.Equal("Device · label too long", tooLong.State);

        var noWipe = store.RevokeDevice("dev-01", false, "Yaw Mensah");
        Assert.Equal("revoked", noWipe.Status);
        Assert.False(noWipe.WipeRequested);
        Assert.Equal("Revoked", noWipe.StateLabel);
        var wipeNow = store.RevokeDevice("dev-01", true, "Yaw Mensah");
        Assert.True(wipeNow.WipeRequested);
        Assert.Equal("Revoked · wipe on next connection", wipeNow.StateLabel);
        var wiped = store.AcknowledgeWipe("musah@nsuosika.local", "dev-01");
        var alreadyWiped = Assert.Throws<ConfigurationRefusalException>(() =>
            store.RevokeDevice("dev-01", true, "Yaw Mensah"));
        Assert.Equal(409, alreadyWiped.Status);
        Assert.Equal("Device · already wiped", alreadyWiped.State);
        Assert.Equal("wiped", wiped.Status);
    }
}
