using Chiga.Core;
using Xunit;

namespace Chiga.Tests;

public class RiderHandsetTests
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
        ("C-007", "Tema Station Kiosk", 30, 0),
        ("C-008", "Alhaji Fuseini", 25, 0),
        ("C-009", "Mama Adjei", 20, 0),
        ("C-010", "Official Town Shop", 40, 0),
        ("C-011", "Zongo Junction Store", 36, 0),
        ("C-012", "Community 22 Kiosk", 28, 0),
    };

    private static void SeedMasters(SqliteTenantDatabase db)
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
    }

    private static void SeedLoadedTrip(SqliteTenantDatabase db)
    {
        SeedMasters(db);
        var loadOuts = new LoadOutStore(db, () => FixedNow);
        var created = loadOuts.Create(new LoadOutCreateRequest
        {
            TripNo = "T-1201-A",
            BusinessDate = "2026-12-01",
            RouteName = "ASH-01 Ashaiman",
            Stops = new List<LoadOutStopRequest>
            {
                new() { CustomerCode = "C-001", CreditBags = 12 },
                new() { CustomerCode = "C-002" },
                new() { CustomerCode = "C-003" },
            },
        }, "Yaw Mensah");
        Assert.Equal("ready", created.Status);
        var confirmed = loadOuts.Confirm("T-1201-A", "Yaw Mensah");
        Assert.Equal("loaded", confirmed.Status);
    }

    [Fact]
    public void Today_Returns_The_Linked_Riders_Own_Trip_And_Skip_Reasons()
    {
        using var db = new SqliteTenantDatabase();
        SeedLoadedTrip(db);
        var store = new RiderHandsetStore(db, () => FixedNow);

        var today = store.GetToday("musah@nsuosika.local", "2026-12-01");
        Assert.Equal("2026-12-01", today.BusinessDate);
        Assert.Equal("ASH-01 · T-1201-A", today.HeaderLabel);
        Assert.Equal("ASH-01", today.RouteCode);
        Assert.Equal("T-1201-A", today.TripNo);
        Assert.Equal("Musah Ibrahim", today.RiderName);
        Assert.Equal("GT-4521-24", today.VehiclePlate);
        Assert.Equal("open", today.TripStatus);
        Assert.True(today.TripOpen);
        Assert.Equal(12, today.StopCount);
        Assert.Equal(0, today.RecordedCount);
        Assert.Equal("0 of 12 stops recorded", today.ProgressLabel);
        Assert.Equal(3, today.SkipReasons.Count);
        Assert.Contains("Shop closed", today.SkipReasons);
        Assert.Contains("Owner absent", today.SkipReasons);
        Assert.Contains("Refused delivery", today.SkipReasons);
        var maame = today.Stops.Single(stop => stop.Sequence == 1);
        Assert.Equal("to_record", maame.Status);
        Assert.Equal(20_000, maame.CreditLimitMinor);
        Assert.Equal(5_600, maame.CreditAvailableMinor);
        Assert.Equal("GH¢200.00", maame.CreditLimitLabel);
        Assert.Equal("GH¢56.00", maame.CreditAvailableLabel);
        Assert.Equal("To record", maame.StatusLabel);
        Assert.Equal(0, today.Money.CashMinor);
        Assert.Equal("GH¢0.00", today.Money.CashLabel);
    }

    [Fact]
    public void Stop_Capture_Records_Cash_Skip_And_Offline_Credit_Pending()
    {
        using var db = new SqliteTenantDatabase();
        SeedLoadedTrip(db);
        var store = new RiderHandsetStore(db, () => FixedNow);

        var pending = store.RecordStop(
            "musah@nsuosika.local",
            "Musah Ibrahim",
            "T-1201-A:1",
            new RiderStopCaptureRequest(
                "evt-credit-1", "dev-01", 1, "2026-12-01T12:20:00Z",
                "sale", "credit", 12, null, null));
        Assert.False(pending.Accepted);
        Assert.True(pending.Pending);
        Assert.Equal("credit_approval_pending", pending.ResultCode);
        Assert.Equal("Pending approval", pending.ResultLabel);
        Assert.Equal("CR-0001", pending.PendingRequestNo);
        Assert.Equal(14_400, pending.AmountMinor);
        Assert.Equal("GH¢144.00", pending.AmountLabel);
        Assert.Equal("Stop stays open · not counted as served", pending.Message);
        var pendingStop = pending.Today.Stops.Single(stop => stop.Sequence == 1);
        Assert.Equal("pending_approval", pendingStop.Status);
        Assert.Equal("12 bags · GH¢144.00 credit · stop 1", pendingStop.PendingLabel);
        Assert.Equal(0, pending.Today.RecordedCount);
        Assert.Equal(1, pending.Today.PendingCount);
        Assert.Equal(0, pending.Today.Money.CreditMinor);
        var credit = db.Exec(
            "SELECT request_no, requested_bags, requested_minor, limit_minor, " +
            "over_limit_minor, status, source FROM dispatch_credit_requests " +
            "WHERE request_no = 'CR-0001'").Rows[0];
        Assert.Equal(12, credit.GetInt64("requested_bags"));
        Assert.Equal(14_400, credit.GetInt64("requested_minor"));
        Assert.Equal(20_000, credit.GetInt64("limit_minor"));
        Assert.Equal(8_800, credit.GetInt64("over_limit_minor"));
        Assert.Equal("pending", credit.GetString("status"));
        Assert.Equal("rider_offline", credit.GetString("source"));

        var duplicate = store.RecordStop(
            "musah@nsuosika.local",
            "Musah Ibrahim",
            "T-1201-A:1",
            new RiderStopCaptureRequest(
                "evt-credit-1", "dev-01", 1, "2026-12-01T12:20:00Z",
                "sale", "credit", 12, null, null));
        Assert.True(duplicate.Duplicate);
        Assert.Equal(1, duplicate.Today.PendingCount);
        var requestCount = db.Exec("SELECT COUNT(*) AS n FROM dispatch_credit_requests")
            .Rows[0].GetInt64("n");
        Assert.Equal(1, requestCount);

        var cash = store.RecordStop(
            "musah@nsuosika.local",
            "Musah Ibrahim",
            "T-1201-A:2",
            new RiderStopCaptureRequest(
                "evt-cash-2", "dev-01", 2, "2026-12-01T12:21:00Z",
                "sale", "cash", 10, null, null));
        Assert.True(cash.Accepted);
        Assert.False(cash.Duplicate);
        Assert.Equal("recorded", cash.ResultCode);
        Assert.Equal(12_000, cash.AmountMinor);
        Assert.Equal(1, cash.Today.RecordedCount);
        Assert.Equal(12_000, cash.Today.Money.CashMinor);
        Assert.Equal("GH¢120.00", cash.Today.Money.CashLabel);
        var cashStop = cash.Today.Stops.Single(stop => stop.Sequence == 2);
        Assert.Equal("recorded", cashStop.Status);
        Assert.Equal("10 bags · GH¢120.00 cash · stop 2", cashStop.RecordedLabel);
        Assert.True(cashStop.CountedAsServed);

        var refusedReason = Assert.Throws<ConfigurationRefusalException>(() => store.RecordStop(
            "musah@nsuosika.local",
            "Musah Ibrahim",
            "T-1201-A:3",
            new RiderStopCaptureRequest(
                "evt-skip-4", "dev-01", 4, "2026-12-01T12:24:00Z",
                "skip", null, null, "Weather", null)));
        Assert.Equal(422, refusedReason.Status);
        Assert.Equal("Stop · reason invalid", refusedReason.State);

        var refusedBags = Assert.Throws<ConfigurationRefusalException>(() => store.RecordStop(
            "musah@nsuosika.local",
            "Musah Ibrahim",
            "T-1201-A:3",
            new RiderStopCaptureRequest(
                "evt-sale-big", "dev-01", 5, "2026-12-01T12:25:00Z",
                "sale", "cash", 31, null, null)));
        Assert.Equal(422, refusedBags.Status);
        Assert.Equal("Stop · bags invalid", refusedBags.State);

        var skip = store.RecordStop(
            "musah@nsuosika.local",
            "Musah Ibrahim",
            "T-1201-A:3",
            new RiderStopCaptureRequest(
                "evt-skip-3", "dev-01", 6, "2026-12-01T12:22:00Z",
                "skip", null, null, "Shop closed", null));
        Assert.True(skip.Accepted);
        Assert.Equal("skipped", skip.ResultCode);
        Assert.Equal("Skipped · no document", skip.ResultLabel);
        Assert.Equal(1, skip.Today.RecordedCount);
        Assert.Equal(1, skip.Today.SkippedCount);
        Assert.Equal(1, skip.Today.PendingCount);
        Assert.Equal("Skipped · no document",
            skip.Today.Stops.Single(stop => stop.Sequence == 3).StatusLabel);

        var refusedRepeat = Assert.Throws<ConfigurationRefusalException>(() => store.RecordStop(
            "musah@nsuosika.local",
            "Musah Ibrahim",
            "T-1201-A:2",
            new RiderStopCaptureRequest(
                "evt-cash-other", "dev-01", 7, "2026-12-01T12:23:00Z",
                "sale", "cash", 10, null, null)));
        Assert.Equal(409, refusedRepeat.Status);
        Assert.Equal("Stop · already recorded", refusedRepeat.State);
    }

    [Fact]
    public void Unlinked_Account_And_Wrong_Stop_Are_Refused()
    {
        using var db = new SqliteTenantDatabase();
        SeedLoadedTrip(db);
        var store = new RiderHandsetStore(db, () => FixedNow);
        var unlinked = Assert.Throws<ConfigurationRefusalException>(() =>
            store.GetToday("nobody@nsuosika.local", "2026-12-01"));
        Assert.Equal(422, unlinked.Status);
        Assert.Equal("Rider · not linked", unlinked.State);

        var unknownStop = Assert.Throws<ConfigurationRefusalException>(() => store.RecordStop(
            "musah@nsuosika.local",
            "Musah Ibrahim",
            "T-1201-A:99",
            new RiderStopCaptureRequest(
                "evt-unknown", "dev-01", 1, "2026-12-01T12:20:00Z",
                "sale", "cash", 1, null, null)));
        Assert.Equal(404, unknownStop.Status);
        Assert.Equal("Stop · not found", unknownStop.State);

        var missingEvent = Assert.Throws<ConfigurationRefusalException>(() => store.RecordStop(
            "musah@nsuosika.local",
            "Musah Ibrahim",
            "T-1201-A:1",
            new RiderStopCaptureRequest(
                "", "dev-01", 1, "2026-12-01T12:20:00Z",
                "sale", "cash", 1, null, null)));
        Assert.Equal(422, missingEvent.Status);
        Assert.Equal("Stop · event required", missingEvent.State);
    }
}
