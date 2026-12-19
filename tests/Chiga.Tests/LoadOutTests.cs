using Chiga.Core;
using Microsoft.Data.Sqlite;
using Xunit;

namespace Chiga.Tests;

public class LoadOutTests
{
    private static readonly DateTimeOffset FixedNow = new(2026, 12, 1, 6, 40, 0, TimeSpan.Zero);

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
        var products = new ProductStore(db, () => FixedNow);
        products.Create(new ProductCreateRequest
        {
            LineCode = "sachet",
            Sku = "SACHET-BAG",
            Name = "Sachet water · bag",
            VolumeMl = 15000,
            ShelfLifeDays = 90,
            TaxRateCode = null,
        });
        var prices = new PriceListStore(db, () => FixedNow);
        prices.Create(new PriceListCreateRequest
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
    }

    private static RouteStore SeedRoute(
        SqliteTenantDatabase db,
        string name,
        IEnumerable<(string Code, int Bags)> stops)
    {
        var routes = new RouteStore(db, () => FixedNow);
        routes.Create(new RouteCreateRequest
        {
            Name = name,
            Weekday = "tuesday",
            RiderCode = "R-001",
            VehiclePlate = "GT-4521-24",
            EffectiveFrom = "2026-11-01",
            Stops = stops.Select(stop => new RouteStopRequest
            {
                CustomerCode = stop.Code,
                DefaultBags = stop.Bags,
            }).ToList(),
        }, "Auntie Akos");
        return routes;
    }

    private static void SeedCustomers(
        SqliteTenantDatabase db,
        IEnumerable<(string Code, string Name, int Bags, long Limit)> stops)
    {
        var customers = new CustomerStore(db, () => FixedNow);
        foreach (var stop in stops)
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
    }

    private static void SeedBatch(
        SqliteTenantDatabase db,
        string batchCode,
        string runNo,
        int goodBags,
        string expiryDate,
        long costPerBag = 560)
    {
        db.Exec(
            "INSERT INTO production_batches(" +
            "batch_code, run_no, product_sku, product_name, good_bags, " +
            "cost_per_good_bag_minor, currency, expiry_date, shelf_life_days, " +
            "released_at, released_by, film_lot, created_at) " +
            "VALUES (?, ?, 'SACHET-BAG', 'Sachet water · bag', ?, ?, 'GHS', ?, 90, " +
            "'2026-12-01T12:30:00Z', 'Auntie Akos', 'FL-2026-118', '2026-12-01T12:30:00Z')",
            batchCode,
            runNo,
            goodBags,
            costPerBag,
            expiryDate);
    }

    private static LoadOutCreateRequest FrameRequest()
        => new()
        {
            TripNo = "T-1201-A",
            BusinessDate = "2026-12-01",
            RouteName = "ASH-01 Ashaiman",
            Stops = new List<LoadOutStopRequest>
            {
                new()
                {
                    CustomerCode = "C-001",
                    CreditBags = 12,
                    CreditRequestBags = 13,
                },
                new()
                {
                    CustomerCode = "C-002",
                    CreditBags = 8,
                },
            },
        };

    [Fact]
    public void Load_Out_Gates_Credit_And_Preserves_Route_Snapshot()
    {
        using var db = new SqliteTenantDatabase();
        SeedMasters(db);
        SeedCustomers(db, FrameStops);
        var routes = SeedRoute(db, "ASH-01 Ashaiman", FrameStops.Select(stop => (stop.Code, stop.Bags)));
        SeedBatch(db, "B-0412-A", "R-0411", 489, "2027-03-01");
        var loadOuts = new LoadOutStore(db, () => FixedNow);

        var created = loadOuts.Create(FrameRequest(), "Yaw Mensah");
        Assert.Equal("T-1201-A", created.TripNo);
        Assert.Equal("pending_approval", created.Status);
        Assert.False(created.Confirmable);
        Assert.Equal("ASH-01 Ashaiman", created.RouteName);
        Assert.Equal(1, created.RouteVersion);
        Assert.Equal("Musah Ibrahim", created.RiderName);
        Assert.Equal("GT-4521-24", created.VehiclePlate);
        Assert.Equal(1000, created.VehicleCapacityBags);
        Assert.Equal(300, created.PlannedBags);
        Assert.Equal(20, created.CreditBags);
        Assert.Equal(24_000, created.CreditMinor);
        Assert.Equal(267, created.CashBags);
        Assert.Equal(13, created.BlockedBags);
        Assert.Equal(15_600, created.BlockedMinor);
        Assert.Equal(360_000, created.TotalValueMinor);
        Assert.Equal(12, created.Stops.Count);
        Assert.Single(created.Batches);
        Assert.Equal("B-0412-A", created.Batches[0].BatchCode);
        Assert.Equal(300, created.Batches[0].Bags);
        Assert.Equal("2027-03-01", created.Batches[0].ExpiryDate);

        var maame = created.Stops.Single(stop => stop.CustomerCode == "C-001");
        Assert.Equal(25, maame.PlannedBags);
        Assert.Equal(12, maame.CreditBags);
        Assert.Equal(14_400, maame.CreditMinor);
        Assert.Equal(0, maame.CashBags);
        Assert.Equal(20_000, maame.CreditLimitMinor);
        Assert.Equal(7, maame.CreditDays);
        Assert.Equal(13, maame.CreditRequestBags);
        Assert.Equal(13, maame.BlockedBags);
        Assert.Equal(15_600, maame.BlockedMinor);
        Assert.Equal(10_000, maame.OverLimitMinor);
        Assert.Equal(5_600, maame.StillAvailableMinor);
        Assert.Equal("pending_approval", maame.GateStatus);
        Assert.Equal("CR-0001", maame.PendingRequestNo);

        var golden = created.Stops.Single(stop => stop.CustomerCode == "C-002");
        Assert.Equal(30, golden.PlannedBags);
        Assert.Equal(8, golden.CreditBags);
        Assert.Equal(9_600, golden.CreditMinor);
        Assert.Equal(22, golden.CashBags);
        Assert.Equal(26_400, golden.CashMinor);
        Assert.Equal(5_400, golden.StillAvailableMinor);
        Assert.Equal("approved", golden.GateStatus);
        Assert.Null(golden.PendingRequestNo);

        var request = Assert.Single(created.CreditRequests);
        Assert.Equal("CR-0001", request.RequestNo);
        Assert.Equal("T-1201-A", request.TripNo);
        Assert.Equal(1, request.StopSeq);
        Assert.Equal("Maame Serwaa Provisions", request.CustomerName);
        Assert.Equal(20_000, request.LimitMinor);
        Assert.Equal(12, request.AlreadyOnCreditBags);
        Assert.Equal(14_400, request.AlreadyOnCreditMinor);
        Assert.Equal(13, request.RequestedBags);
        Assert.Equal(15_600, request.RequestedMinor);
        Assert.Equal(30_000, request.LimitUsedAfterMinor);
        Assert.Equal(10_000, request.OverLimitMinor);
        Assert.Equal("pending", request.Status);
        Assert.Equal("load_out", request.Source);

        Assert.Contains(created.Checks, check =>
            check.Label == "Check · 300 planned = 300 bags allocated" && check.Holds);
        Assert.Contains(created.Checks, check =>
            check.Label == "Check · 20 credit + 13 blocked + 267 cash = 300 bags" && check.Holds);
        Assert.Contains(created.Checks, check =>
            check.Label == "Check 144.00 + 156.00 = 300.00 · 25 bags"
            && check.Value == "300.00"
            && check.Holds);

        var pending = Assert.Throws<ConfigurationRefusalException>(() =>
            loadOuts.Confirm("T-1201-A", "Yaw Mensah"));
        Assert.Equal(422, pending.Status);
        Assert.Equal("Load-out · approval pending", pending.State);

        new VehicleStore(db, () => FixedNow).Create(new VehicleCreateRequest
        {
            Plate = "GT-8832-22",
            Type = "Kia truck",
            CapacityBags = 800,
        }, "Auntie Akos");
        new RiderStore(db, () => FixedNow).Create(new RiderCreateRequest
        {
            Code = "R-002",
            Name = "Kofi Ansah",
            Phone = "024 400 0003",
        }, "Auntie Akos");
        routes.AddVersion("ASH-01 Ashaiman", new RouteVersionCreateRequest
        {
            RiderCode = "R-002",
            VehiclePlate = "GT-8832-22",
            EffectiveFrom = "2026-11-15",
            Stops = new List<RouteStopRequest>
            {
                new() { CustomerCode = "C-003", DefaultBags = 20 },
            },
        }, "Auntie Akos");

        var snapshot = new TripSnapshotStore(db, () => FixedNow).Get("T-1201-A");
        Assert.NotNull(snapshot);
        Assert.Equal(1, snapshot!.RouteVersion);
        Assert.Equal("R-001", snapshot.RiderCode);
        Assert.Equal("Musah Ibrahim", snapshot.RiderName);
        Assert.Equal("GT-4521-24", snapshot.VehiclePlate);
        Assert.Equal(12, snapshot.Stops.Count);
        Assert.Equal(25, snapshot.Stops[0].DefaultBags);

        var afterRouteEdit = loadOuts.Get("T-1201-A");
        Assert.NotNull(afterRouteEdit);
        Assert.Equal(1, afterRouteEdit!.RouteVersion);
        Assert.Equal("GT-4521-24", afterRouteEdit.VehiclePlate);
        Assert.Equal("Musah Ibrahim", afterRouteEdit.RiderName);
        Assert.Equal(12, afterRouteEdit.Stops.Count);
        Assert.Equal(300, afterRouteEdit.PlannedBags);
        Assert.Equal(25, afterRouteEdit.Stops[0].PlannedBags);

        var list = loadOuts.List("2026-12-01");
        Assert.Equal(1, list.Total);
        Assert.Equal(300, list.PlannedBags);
        Assert.Equal(24_000, list.CreditMinor);
        Assert.Equal(1, list.PendingApproval);
    }

    [Fact]
    public void Load_Out_Refuses_Over_Limit_And_Reuses_Credit_Reservations()
    {
        using var db = new SqliteTenantDatabase();
        SeedMasters(db);
        SeedCustomers(db, new[]
        {
            ("C-001", "Maame Serwaa Provisions", 25, 20_000L),
        });
        SeedRoute(db, "ASH-01 Ashaiman", new[] { ("C-001", 25) });
        SeedBatch(db, "B-0412-A", "R-0411", 489, "2027-03-01");
        var loadOuts = new LoadOutStore(db, () => FixedNow);

        var overLimit = Assert.Throws<ConfigurationRefusalException>(() =>
            loadOuts.Create(new LoadOutCreateRequest
            {
                TripNo = "T-OVER",
                BusinessDate = "2026-12-01",
                RouteName = "ASH-01 Ashaiman",
                Stops = new List<LoadOutStopRequest>
                {
                    new() { CustomerCode = "C-001", CreditBags = 20 },
                },
            }, "Yaw Mensah"));
        Assert.Equal(422, overLimit.Status);
        Assert.Equal("Load-out · credit limit exceeded", overLimit.State);
        Assert.Null(loadOuts.Get("T-OVER"));
        Assert.Null(new TripSnapshotStore(db, () => FixedNow).Get("T-OVER"));

        var first = loadOuts.Create(new LoadOutCreateRequest
        {
            TripNo = "T-1201-A",
            BusinessDate = "2026-12-01",
            RouteName = "ASH-01 Ashaiman",
            Stops = new List<LoadOutStopRequest>
            {
                new() { CustomerCode = "C-001", CreditBags = 12 },
            },
        }, "Yaw Mensah");
        Assert.Equal("ready", first.Status);
        Assert.True(first.Confirmable);
        Assert.Equal(12, first.CreditBags);
        Assert.Equal(14_400, first.CreditMinor);
        Assert.Equal(5_600, first.Stops[0].StillAvailableMinor);

        var second = Assert.Throws<ConfigurationRefusalException>(() =>
            loadOuts.Create(new LoadOutCreateRequest
            {
                TripNo = "T-1201-B",
                BusinessDate = "2026-12-01",
                RouteName = "ASH-01 Ashaiman",
                Stops = new List<LoadOutStopRequest>
                {
                    new()
                    {
                        CustomerCode = "C-001",
                        PlannedBags = 5,
                        CreditBags = 5,
                    },
                },
            }, "Yaw Mensah"));
        Assert.Equal(422, second.Status);
        Assert.Equal("Load-out · credit limit exceeded", second.State);
    }

    [Fact]
    public void Load_Out_Allocates_Fefo_Batches_And_Confirms_When_Clear()
    {
        using var db = new SqliteTenantDatabase();
        SeedMasters(db);
        SeedCustomers(db, new[]
        {
            ("C-001", "Maame Serwaa Provisions", 200, 0L),
        });
        SeedRoute(db, "ASH-02 Afienya", new[] { ("C-001", 200) });
        SeedBatch(db, "B-LATE", "R-0412", 150, "2027-03-01", 580);
        SeedBatch(db, "B-EARLY", "R-0411", 120, "2027-02-01", 560);
        var loadOuts = new LoadOutStore(db, () => FixedNow);

        var created = loadOuts.Create(new LoadOutCreateRequest
        {
            TripNo = "T-1201-B",
            BusinessDate = "2026-12-01",
            RouteName = "ASH-02 Afienya",
        }, "Yaw Mensah");

        Assert.Equal("ready", created.Status);
        Assert.True(created.Confirmable);
        Assert.Equal(2, created.Batches.Count);
        Assert.Equal("B-EARLY", created.Batches[0].BatchCode);
        Assert.Equal(120, created.Batches[0].Bags);
        Assert.Equal("B-LATE", created.Batches[1].BatchCode);
        Assert.Equal(80, created.Batches[1].Bags);
        Assert.Equal(200, created.Batches.Sum(batch => batch.Bags));
        Assert.Equal(0, created.CreditBags);

        var confirmed = loadOuts.Confirm("T-1201-B", "Yaw Mensah");
        Assert.Equal("loaded", confirmed.Status);
        Assert.False(confirmed.Confirmable);
        Assert.Equal("Yaw Mensah", confirmed.ConfirmedBy);
        Assert.NotNull(confirmed.ConfirmedAt);

        var again = Assert.Throws<ConfigurationRefusalException>(() =>
            loadOuts.Confirm("T-1201-B", "Yaw Mensah"));
        Assert.Equal(409, again.Status);
        Assert.Equal("Load-out · already loaded", again.State);
    }

    [Fact]
    public void Offline_Credit_Request_Stays_Pending_Approval()
    {
        using var db = new SqliteTenantDatabase();
        SeedMasters(db);
        SeedCustomers(db, new[]
        {
            ("C-001", "Maame Serwaa Provisions", 10, 5_000L),
        });
        SeedRoute(db, "ASH-01 Ashaiman", new[] { ("C-001", 10) });
        SeedBatch(db, "B-0412-A", "R-0411", 100, "2027-03-01");
        var loadOuts = new LoadOutStore(db, () => FixedNow);

        var created = loadOuts.Create(new LoadOutCreateRequest
        {
            TripNo = "T-OFFLINE",
            BusinessDate = "2026-12-01",
            RouteName = "ASH-01 Ashaiman",
            Stops = new List<LoadOutStopRequest>
            {
                new()
                {
                    CustomerCode = "C-001",
                    CreditBags = 4,
                    CreditRequestBags = 1,
                    Offline = true,
                },
            },
        }, "Yaw Mensah");

        Assert.Equal("pending_approval", created.Status);
        Assert.False(created.Confirmable);
        var stop = Assert.Single(created.Stops);
        Assert.True(stop.Offline);
        Assert.Equal("pending_approval", stop.GateStatus);
        Assert.Equal(4_800, stop.CreditMinor);
        Assert.Equal(1_200, stop.BlockedMinor);
        Assert.Equal(1_000, stop.OverLimitMinor);
        var request = Assert.Single(created.CreditRequests);
        Assert.Equal("offline", request.Source);
        Assert.Equal("pending", request.Status);
        var refused = Assert.Throws<ConfigurationRefusalException>(() =>
            loadOuts.Confirm("T-OFFLINE", "Yaw Mensah"));
        Assert.Equal(422, refused.Status);
        Assert.Equal("Load-out · approval pending", refused.State);
    }
}
