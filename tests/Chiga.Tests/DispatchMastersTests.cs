using System.Text.Json;
using Chiga.Core;
using Xunit;

namespace Chiga.Tests;

public class DispatchMastersTests
{
    private static readonly DateTimeOffset FixedNow = new(2026, 12, 18, 9, 0, 0, TimeSpan.Zero);

    private static CustomerCreateRequest CustomerRequest(Action<CustomerCreateRequest>? mutate = null)
    {
        var request = new CustomerCreateRequest
        {
            Code = "C-014",
            Name = "Maame Serwaa Provisions",
            Area = "Ashaiman",
            Phone = "0244 000 010",
            Type = "Retailer",
            Tier = "Retail",
            CreditLimitMinor = 20_000,
            CreditDays = 7,
        };
        mutate?.Invoke(request);
        return request;
    }

    private static VehicleCreateRequest VehicleRequest(Action<VehicleCreateRequest>? mutate = null)
    {
        var request = new VehicleCreateRequest
        {
            Plate = "GT-4521-24",
            Type = "Tricycle",
            CapacityBags = 500,
        };
        mutate?.Invoke(request);
        return request;
    }

    private static RiderCreateRequest RiderRequest(string code, string name)
        => new()
        {
            Code = code,
            Name = name,
            Phone = "0244 000 001",
            AccountLogin = null,
        };

    private static RouteStopRequest Stop(string customerCode, int bags)
        => new() { CustomerCode = customerCode, DefaultBags = bags };

    private static void SeedMasters(
        SqliteTenantDatabase db,
        out CustomerStore customers,
        out VehicleStore vehicles,
        out RiderStore riders)
    {
        customers = new CustomerStore(db, () => FixedNow);
        vehicles = new VehicleStore(db, () => FixedNow);
        riders = new RiderStore(db, () => FixedNow);

        customers.Create(CustomerRequest(), "Auntie Akos");
        customers.Create(
            CustomerRequest(request =>
            {
                request.Code = "C-002";
                request.Name = "Golden Spoon Chop Bar";
                request.CreditLimitMinor = 15_000;
            }),
            "Auntie Akos");
        vehicles.Create(VehicleRequest(), "Auntie Akos");
        vehicles.Create(
            VehicleRequest(request =>
            {
                request.Plate = "GT-8832-22";
                request.Type = "Motor king";
                request.CapacityBags = 300;
            }),
            "Auntie Akos");
        riders.Create(RiderRequest("R-MUS", "Musah Abdulai"), "Auntie Akos");
        riders.Create(RiderRequest("R-KOF", "Kofi Ansah"), "Auntie Akos");
    }

    private static void ThrowsRefusal(Action action, int status, string state)
    {
        var refused = Assert.Throws<ConfigurationRefusalException>(action);
        Assert.Equal(status, refused.Status);
        Assert.Equal(state, refused.State);
    }

    [Fact]
    public void Customers_And_Vehicles_Store_Masters_With_Canonical_Labels_And_Refusals()
    {
        using var db = new SqliteTenantDatabase();
        var customers = new CustomerStore(db, () => FixedNow);
        var vehicles = new VehicleStore(db, () => FixedNow);

        var created = customers.Create(
            CustomerRequest(request =>
            {
                request.Code = " c-014 ";
                request.Type = "retailer";
                request.Tier = "distributor";
                request.Phone = "  ";
            }),
            "Auntie Akos");
        Assert.Equal("c-014", created.Code);
        Assert.Equal("Maame Serwaa Provisions", created.Name);
        Assert.Equal("Ashaiman", created.Area);
        Assert.Null(created.Phone);
        Assert.Equal("Retailer", created.Type);
        Assert.Equal("Distributor", created.Tier);
        Assert.Equal(20_000, created.CreditLimitMinor);
        Assert.Equal(7, created.CreditDays);
        Assert.True(created.Active);
        Assert.Null(created.RouteName);
        Assert.Equal("Auntie Akos", created.CreatedBy);

        var second = customers.Create(
            CustomerRequest(request =>
            {
                request.Code = "C-002";
                request.Name = "Golden Spoon Chop Bar";
                request.CreditLimitMinor = 15_000;
                request.CreditDays = 0;
            }),
            "Auntie Akos");
        Assert.Equal(15_000, second.CreditLimitMinor);
        Assert.Equal(0, second.CreditDays);

        var list = customers.List();
        Assert.Equal(2, list.Total);
        Assert.Equal(35_000, list.LimitsMinor);
        Assert.Contains(list.Items, item => item.Code == "c-014");
        Assert.Contains(list.Items, item => item.Code == "C-002");
        Assert.Equal("c-014", customers.Get("C-014")!.Code);
        Assert.Null(customers.Get("C-999"));

        ThrowsRefusal(
            () => customers.Create(CustomerRequest(), "Auntie Akos"),
            409,
            "Customer · code exists");
        ThrowsRefusal(
            () => customers.Create(CustomerRequest(request => request.Code = " "), "Auntie Akos"),
            422,
            "Customer · code required");
        ThrowsRefusal(
            () => customers.Create(CustomerRequest(request =>
            {
                request.Code = "C-900";
                request.Name = " ";
            }), "Auntie Akos"),
            422,
            "Customer · name required");
        ThrowsRefusal(
            () => customers.Create(CustomerRequest(request =>
            {
                request.Code = "C-900";
                request.Area = " ";
            }), "Auntie Akos"),
            422,
            "Customer · area required");
        ThrowsRefusal(
            () => customers.Create(CustomerRequest(request =>
            {
                request.Code = "C-900";
                request.Type = "market";
            }), "Auntie Akos"),
            422,
            "Customer · type invalid");
        ThrowsRefusal(
            () => customers.Create(CustomerRequest(request =>
            {
                request.Code = "C-900";
                request.Tier = "market";
            }), "Auntie Akos"),
            422,
            "Customer · tier invalid");
        ThrowsRefusal(
            () => customers.Create(CustomerRequest(request =>
            {
                request.Code = "C-900";
                request.CreditLimitMinor = null;
            }), "Auntie Akos"),
            422,
            "Customer · credit limit required");
        ThrowsRefusal(
            () => customers.Create(CustomerRequest(request =>
            {
                request.Code = "C-900";
                request.CreditLimitMinor = -1;
            }), "Auntie Akos"),
            422,
            "Customer · credit limit invalid");
        ThrowsRefusal(
            () => customers.Create(CustomerRequest(request =>
            {
                request.Code = "C-900";
                request.CreditDays = null;
            }), "Auntie Akos"),
            422,
            "Customer · credit days required");
        ThrowsRefusal(
            () => customers.Create(CustomerRequest(request =>
            {
                request.Code = "C-900";
                request.CreditDays = -1;
            }), "Auntie Akos"),
            422,
            "Customer · credit days invalid");

        var vehicle = vehicles.Create(VehicleRequest(), "Auntie Akos");
        Assert.Equal("GT-4521-24", vehicle.Plate);
        Assert.Equal("Tricycle", vehicle.Type);
        Assert.Equal(500, vehicle.CapacityBags);
        Assert.True(vehicle.Active);
        vehicles.Create(
            VehicleRequest(request =>
            {
                request.Plate = "GT-8832-22";
                request.CapacityBags = 300;
            }),
            "Auntie Akos");
        Assert.Equal(2, vehicles.List().Total);
        Assert.Equal(2, vehicles.List().Active);
        Assert.Equal("GT-4521-24", vehicles.Get("gt-4521-24")!.Plate);
        Assert.Null(vehicles.Get("GT-0000-00"));

        ThrowsRefusal(
            () => vehicles.Create(VehicleRequest(), "Auntie Akos"),
            409,
            "Vehicle · plate exists");
        ThrowsRefusal(
            () => vehicles.Create(VehicleRequest(request => request.Plate = " "), "Auntie Akos"),
            422,
            "Vehicle · plate required");
        ThrowsRefusal(
            () => vehicles.Create(VehicleRequest(request =>
            {
                request.Plate = "GT-9000-00";
                request.Type = " ";
            }), "Auntie Akos"),
            422,
            "Vehicle · type required");
        ThrowsRefusal(
            () => vehicles.Create(VehicleRequest(request =>
            {
                request.Plate = "GT-9000-00";
                request.CapacityBags = 0;
            }), "Auntie Akos"),
            422,
            "Vehicle · capacity invalid");
        ThrowsRefusal(
            () => vehicles.Create(VehicleRequest(request =>
            {
                request.Plate = "GT-9000-00";
                request.CapacityBags = null;
            }), "Auntie Akos"),
            422,
            "Vehicle · capacity invalid");
    }

    [Fact]
    public void Riders_Are_People_With_Optional_Unique_Accounts_And_Retire_With_A_Reason()
    {
        using var db = new SqliteTenantDatabase();
        var access = new AccessStore(db, "ashaiman", () => FixedNow, 1000);
        access.BootstrapOwner("Auntie Akos", "owner@nsuosika.local", "owner-password");
        access.CreateUser("Musah Abdulai", "musah@nsuosika.local", "musah-password");
        access.CreateUser("Kofi Ansah", "kofi@nsuosika.local", "kofi-password");

        var riders = new RiderStore(db, () => FixedNow);
        var musah = riders.Create(
            new RiderCreateRequest
            {
                Code = " r-mus ",
                Name = "Musah Abdulai",
                Phone = "0244 000 001",
                AccountLogin = "musah@nsuosika.local",
            },
            "Auntie Akos");
        Assert.Equal("R-MUS", musah.Code);
        Assert.Equal("musah@nsuosika.local", musah.AccountLogin);
        Assert.True(musah.Active);
        Assert.Equal(0, musah.Trips);
        Assert.Equal(0, musah.OpenVarianceMinor);

        var kofi = riders.Create(RiderRequest("R-KOF", "Kofi Ansah"), "Auntie Akos");
        Assert.Null(kofi.AccountLogin);

        ThrowsRefusal(
            () => riders.Create(RiderRequest("R-MUS", "Another"), "Auntie Akos"),
            409,
            "Rider · code exists");
        ThrowsRefusal(
            () => riders.Create(
                new RiderCreateRequest
                {
                    Code = "R-BAD",
                    Name = "Unknown Account",
                    AccountLogin = "nobody@nsuosika.local",
                },
                "Auntie Akos"),
            404,
            "Rider · account not found");
        ThrowsRefusal(
            () => riders.Create(
                new RiderCreateRequest
                {
                    Code = "R-BAD",
                    Name = "Taken Account",
                    AccountLogin = "musah@nsuosika.local",
                },
                "Auntie Akos"),
            409,
            "Rider · account taken");
        ThrowsRefusal(
            () => riders.Create(RiderRequest("R-BAD", " "), "Auntie Akos"),
            422,
            "Rider · name required");
        ThrowsRefusal(
            () => riders.Create(RiderRequest(" ", "No Code"), "Auntie Akos"),
            422,
            "Rider · code required");

        var corrected = riders.Update(
            "r-kof",
            new RiderUpdateRequest { Name = "Kofi Ansah Jr", Phone = "0244 000 002" });
        Assert.Equal("Kofi Ansah Jr", corrected.Name);
        Assert.Equal("0244 000 002", corrected.Phone);

        var linked = riders.LinkAccount(
            "R-KOF",
            new RiderAccountRequest { AccountLogin = "kofi@nsuosika.local" });
        Assert.Equal("kofi@nsuosika.local", linked.AccountLogin);
        ThrowsRefusal(
            () => riders.LinkAccount(
                "R-KOF",
                new RiderAccountRequest { AccountLogin = "musah@nsuosika.local" }),
            409,
            "Rider · account taken");
        ThrowsRefusal(
            () => riders.LinkAccount(
                "R-KOF",
                new RiderAccountRequest { AccountLogin = "nobody@nsuosika.local" }),
            404,
            "Rider · account not found");

        ThrowsRefusal(
            () => riders.SetActive("R-KOF", new RiderActiveRequest { Active = false, Reason = " " }),
            422,
            "Rider · reason required");
        var retired = riders.SetActive(
            "R-KOF",
            new RiderActiveRequest { Active = false, Reason = "Left for another shop" });
        Assert.False(retired.Active);
        Assert.Null(retired.AccountLogin);
        Assert.Equal("Left for another shop", retired.InactiveReason);
        ThrowsRefusal(
            () => riders.LinkAccount(
                "R-KOF",
                new RiderAccountRequest { AccountLogin = "kofi@nsuosika.local" }),
            422,
            "Rider · inactive");
        ThrowsRefusal(
            () => riders.SetActive("R-KOF", new RiderActiveRequest { Active = false, Reason = "Again" }),
            422,
            "Rider · already inactive");

        var restored = riders.SetActive("R-KOF", new RiderActiveRequest { Active = true });
        Assert.True(restored.Active);
        Assert.Null(restored.InactiveReason);
        ThrowsRefusal(
            () => riders.SetActive("R-KOF", new RiderActiveRequest { Active = true }),
            422,
            "Rider · already active");
        Assert.Equal(
            "kofi@nsuosika.local",
            riders.LinkAccount(
                "R-KOF",
                new RiderAccountRequest { AccountLogin = "kofi@nsuosika.local" }).AccountLogin);

        var all = riders.List();
        Assert.Equal(2, all.Total);
        Assert.Equal(2, all.Active);
        Assert.Equal(0, all.Trips);
        Assert.Equal(0, all.OpenVarianceMinor);
        Assert.Equal(3, access.ListUsers().Count);
        Assert.Null(riders.Get("R-NOBODY"));
        ThrowsRefusal(
            () => riders.Update("R-NOBODY", new RiderUpdateRequest { Name = "Nobody", Phone = "" }),
            404,
            "Rider · not found");
    }

    [Fact]
    public void Routes_Append_Versions_And_Stop_Overlap_With_Refusal()
    {
        using var db = new SqliteTenantDatabase();
        SeedMasters(db, out var customers, out _, out var riders);

        var routes = new RouteStore(db, () => FixedNow);
        var created = routes.Create(
            new RouteCreateRequest
            {
                Name = "ASH-01 Ashaiman",
                Weekday = "Tuesday",
                RiderCode = "r-mus",
                VehiclePlate = "gt-4521-24",
                EffectiveFrom = "2026-11-01",
                Stops = new List<RouteStopRequest>
                {
                    Stop("C-014", 12),
                    Stop("C-002", 8),
                },
            },
            "Auntie Akos");
        Assert.Equal("ASH-01 Ashaiman", created.Name);
        Assert.Equal("tuesday", created.Weekday);
        Assert.True(created.Active);
        var version1 = Assert.Single(created.Versions);
        Assert.Equal(1, version1.Version);
        Assert.Equal("R-MUS", version1.RiderCode);
        Assert.Equal("Musah Abdulai", version1.RiderName);
        Assert.Equal("GT-4521-24", version1.VehiclePlate);
        Assert.Equal("Tricycle", version1.VehicleType);
        Assert.Equal("2026-11-01", version1.EffectiveFrom);
        Assert.Null(version1.EffectiveTo);
        Assert.Equal(new[] { 1, 2 }, version1.Stops.Select(stop => stop.Sequence));
        Assert.Equal(
            new[] { "Maame Serwaa Provisions", "Golden Spoon Chop Bar" },
            version1.Stops.Select(stop => stop.CustomerName));
        Assert.Equal(12, version1.Stops[0].DefaultBags);
        Assert.Equal("ASH-01 Ashaiman", customers.Get("C-014")!.RouteName);

        var listed = routes.List();
        Assert.Equal(1, listed.Total);
        Assert.Equal(2, listed.Stops);
        Assert.Equal(1, listed.Vehicles);
        Assert.Equal(20, listed.PlannedBags);

        var version2 = routes.AddVersion(
            "ash-01 ashaiman",
            new RouteVersionCreateRequest
            {
                RiderCode = "R-KOF",
                VehiclePlate = "GT-8832-22",
                EffectiveFrom = "2026-11-15",
                Stops = new List<RouteStopRequest>
                {
                    Stop("C-002", 10),
                    Stop("C-014", 14),
                },
            },
            "Auntie Akos");
        Assert.Equal(2, version2.Versions.Count);
        Assert.Equal(2, version2.Versions[0].Version);
        Assert.Equal("R-KOF", version2.Versions[0].RiderCode);
        Assert.Equal("2026-11-15", version2.Versions[0].EffectiveFrom);
        Assert.Null(version2.Versions[0].EffectiveTo);
        Assert.Equal("2026-11-14", version2.Versions[1].EffectiveTo);
        Assert.Equal(new[] { "C-002", "C-014" }, version2.Versions[0].Stops.Select(stop => stop.CustomerCode));
        Assert.Equal(24, routes.List().PlannedBags);

        ThrowsRefusal(
            () => routes.AddVersion(
                "ASH-01 Ashaiman",
                new RouteVersionCreateRequest
                {
                    RiderCode = "R-KOF",
                    VehiclePlate = "GT-8832-22",
                    EffectiveFrom = "2026-11-15",
                    Stops = new List<RouteStopRequest> { Stop("C-014", 1) },
                },
                "Auntie Akos"),
            422,
            "Route · version window invalid");

        // Closing a version with an explicit end date refuses a new version
        // that starts inside the closed window.
        var version3 = routes.AddVersion(
            "ASH-01 Ashaiman",
            new RouteVersionCreateRequest
            {
                RiderCode = "R-KOF",
                VehiclePlate = "GT-4521-24",
                EffectiveFrom = "2026-12-01",
                EffectiveTo = "2026-12-15",
                Stops = new List<RouteStopRequest> { Stop("C-014", 12) },
            },
            "Auntie Akos");
        Assert.Equal("2026-11-30", version3.Versions[1].EffectiveTo);
        Assert.Equal("2026-12-15", version3.Versions[0].EffectiveTo);
        ThrowsRefusal(
            () => routes.AddVersion(
                "ASH-01 Ashaiman",
                new RouteVersionCreateRequest
                {
                    RiderCode = "R-KOF",
                    VehiclePlate = "GT-4521-24",
                    EffectiveFrom = "2026-12-10",
                    Stops = new List<RouteStopRequest> { Stop("C-014", 12) },
                },
                "Auntie Akos"),
            422,
            "Route · version overlaps");
        var version4 = routes.AddVersion(
            "ASH-01 Ashaiman",
            new RouteVersionCreateRequest
            {
                RiderCode = "R-KOF",
                VehiclePlate = "GT-4521-24",
                EffectiveFrom = "2026-12-16",
                Stops = new List<RouteStopRequest> { Stop("C-014", 12) },
            },
            "Auntie Akos");
        Assert.Equal(4, version4.Versions[0].Version);

        ThrowsRefusal(
            () => routes.Create(
                new RouteCreateRequest
                {
                    Name = "ASH-01 Ashaiman",
                    Weekday = "Tuesday",
                    RiderCode = "R-MUS",
                    VehiclePlate = "GT-4521-24",
                    EffectiveFrom = "2026-11-01",
                    Stops = new List<RouteStopRequest> { Stop("C-014", 1) },
                },
                "Auntie Akos"),
            409,
            "Route · name exists");
        ThrowsRefusal(
            () => routes.Create(
                new RouteCreateRequest
                {
                    Name = "ASH-02 Afienya",
                    Weekday = "Funday",
                    RiderCode = "R-MUS",
                    VehiclePlate = "GT-4521-24",
                    EffectiveFrom = "2026-11-01",
                    Stops = new List<RouteStopRequest> { Stop("C-014", 1) },
                },
                "Auntie Akos"),
            422,
            "Route · weekday invalid");
        ThrowsRefusal(
            () => routes.Create(
                new RouteCreateRequest
                {
                    Name = "ASH-02 Afienya",
                    Weekday = "Tuesday",
                    RiderCode = "R-MUS",
                    VehiclePlate = "GT-4521-24",
                    EffectiveFrom = "2026-11-01",
                    Stops = new List<RouteStopRequest>
                    {
                        Stop("C-014", 1),
                        Stop("c-014", 2),
                    },
                },
                "Auntie Akos"),
            422,
            "Route · stop duplicate");
        ThrowsRefusal(
            () => routes.Create(
                new RouteCreateRequest
                {
                    Name = "ASH-02 Afienya",
                    Weekday = "Tuesday",
                    RiderCode = "R-MUS",
                    VehiclePlate = "GT-4521-24",
                    EffectiveFrom = "2026-11-01",
                    Stops = new List<RouteStopRequest> { Stop("C-999", 1) },
                },
                "Auntie Akos"),
            404,
            "Route · customer not found");
        ThrowsRefusal(
            () => routes.Create(
                new RouteCreateRequest
                {
                    Name = "ASH-02 Afienya",
                    Weekday = "Tuesday",
                    RiderCode = "R-MUS",
                    VehiclePlate = "GT-4521-24",
                    EffectiveFrom = "2026-11-10",
                    EffectiveTo = "2026-11-01",
                    Stops = new List<RouteStopRequest> { Stop("C-014", 1) },
                },
                "Auntie Akos"),
            422,
            "Route · window invalid");

        riders.SetActive("R-MUS", new RiderActiveRequest { Active = false, Reason = "On leave" });
        ThrowsRefusal(
            () => routes.Create(
                new RouteCreateRequest
                {
                    Name = "ASH-02 Afienya",
                    Weekday = "Tuesday",
                    RiderCode = "R-MUS",
                    VehiclePlate = "GT-4521-24",
                    EffectiveFrom = "2026-11-01",
                    Stops = new List<RouteStopRequest> { Stop("C-014", 1) },
                },
                "Auntie Akos"),
            422,
            "Route · rider inactive");
        Assert.Null(routes.Get("ASH-02 Afienya"));
        Assert.Equal("ASH-01 Ashaiman", routes.Get("ash-01 ashaiman")!.Name);
    }

    [Fact]
    public void Trip_Snapshot_Keeps_The_Route_Version_Rider_And_Stops_It_Was_Planned_From()
    {
        using var db = new SqliteTenantDatabase();
        SeedMasters(db, out _, out _, out var riders);
        var routes = new RouteStore(db, () => FixedNow);
        var snapshots = new TripSnapshotStore(db, () => FixedNow);

        routes.Create(
            new RouteCreateRequest
            {
                Name = "ASH-01 Ashaiman",
                Weekday = "Tuesday",
                RiderCode = "R-MUS",
                VehiclePlate = "GT-4521-24",
                EffectiveFrom = "2026-11-01",
                Stops = new List<RouteStopRequest>
                {
                    Stop("C-014", 12),
                    Stop("C-002", 8),
                },
            },
            "Auntie Akos");

        var first = snapshots.Capture("T-1201-A", "2026-12-01", "ASH-01 Ashaiman");
        Assert.Equal("T-1201-A", first.TripNo);
        Assert.Equal("2026-12-01", first.BusinessDate);
        Assert.Equal("ASH-01 Ashaiman", first.RouteName);
        Assert.Equal(1, first.RouteVersion);
        Assert.Equal("R-MUS", first.RiderCode);
        Assert.Equal("Musah Abdulai", first.RiderName);
        Assert.Equal("GT-4521-24", first.VehiclePlate);
        Assert.Equal("Tricycle", first.VehicleType);
        Assert.Equal(500, first.VehicleCapacityBags);
        Assert.Equal(new[] { "C-014", "C-002" }, first.Stops.Select(stop => stop.CustomerCode));
        Assert.Equal(new[] { 12, 8 }, first.Stops.Select(stop => stop.DefaultBags));

        // Correct the rider's name and append a new route version with a
        // different rider, vehicle and stop order.
        riders.Update(
            "R-MUS",
            new RiderUpdateRequest { Name = "Musah Ibrahim", Phone = "0244 000 001" });
        routes.AddVersion(
            "ASH-01 Ashaiman",
            new RouteVersionCreateRequest
            {
                RiderCode = "R-KOF",
                VehiclePlate = "GT-8832-22",
                EffectiveFrom = "2026-11-15",
                Stops = new List<RouteStopRequest>
                {
                    Stop("C-002", 10),
                    Stop("C-014", 14),
                },
            },
            "Auntie Akos");

        var reread = snapshots.Get("t-1201-a");
        Assert.NotNull(reread);
        Assert.Equal(first.TripNo, reread!.TripNo);
        Assert.Equal(1, reread.RouteVersion);
        Assert.Equal("Musah Abdulai", reread.RiderName);
        Assert.Equal("GT-4521-24", reread.VehiclePlate);
        Assert.Equal("Tricycle", reread.VehicleType);
        Assert.Equal(500, reread.VehicleCapacityBags);
        Assert.Equal(new[] { "C-014", "C-002" }, reread.Stops.Select(stop => stop.CustomerCode));
        Assert.Equal(new[] { 12, 8 }, reread.Stops.Select(stop => stop.DefaultBags));

        var second = snapshots.Capture("T-1208-A", "2026-12-08", "ASH-01 Ashaiman");
        Assert.Equal(2, second.RouteVersion);
        Assert.Equal("R-KOF", second.RiderCode);
        Assert.Equal("Kofi Ansah", second.RiderName);
        Assert.Equal("GT-8832-22", second.VehiclePlate);
        Assert.Equal(300, second.VehicleCapacityBags);
        Assert.Equal(new[] { "C-002", "C-014" }, second.Stops.Select(stop => stop.CustomerCode));

        var explicitVersion = snapshots.Capture(
            "T-1208-B",
            "2026-12-08",
            "ASH-01 Ashaiman",
            1);
        Assert.Equal(1, explicitVersion.RouteVersion);
        Assert.Equal("Musah Ibrahim", explicitVersion.RiderName);
        Assert.Equal(500, explicitVersion.VehicleCapacityBags);

        var roster = riders.List();
        Assert.Equal("Musah Ibrahim", roster.Items.Single(rider => rider.Code == "R-MUS").Name);
        Assert.Equal(2, roster.Items.Single(rider => rider.Code == "R-MUS").Trips);
        Assert.Equal(1, roster.Items.Single(rider => rider.Code == "R-KOF").Trips);

        ThrowsRefusal(
            () => snapshots.Capture("T-1201-A", "2026-12-01", "ASH-01 Ashaiman"),
            409,
            "Trip snapshot · exists");
        ThrowsRefusal(
            () => snapshots.Capture("T-1300-A", "2026-12-01", "NOPE"),
            404,
            "Trip snapshot · route not found");
        ThrowsRefusal(
            () => snapshots.Capture("T-1300-A", "not-a-date", "ASH-01 Ashaiman"),
            422,
            "Trip snapshot · date invalid");
        ThrowsRefusal(
            () => snapshots.Capture("T-1300-A", "2026-12-01", "ASH-01 Ashaiman", 99),
            404,
            "Trip snapshot · route version not found");
        Assert.Null(snapshots.Get("T-NOPE"));
    }

    [Fact]
    public void Dispatch_Dtos_Serialize_CamelCase_With_Source_Generated_Context()
    {
        var customer = new CustomerResponse(
            "C-014",
            "Maame Serwaa Provisions",
            "Ashaiman",
            null,
            "Retailer",
            "Retail",
            20_000,
            7,
            true,
            "ASH-01 Ashaiman",
            "Auntie Akos",
            FixedNow.ToString("O"));
        var json = JsonSerializer.Serialize(customer, DispatchJsonContext.Default.CustomerResponse);
        Assert.Contains("\"creditLimitMinor\":20000", json);
        Assert.Contains("\"creditDays\":7", json);
        Assert.Contains("\"routeName\":\"ASH-01 Ashaiman\"", json);

        var stop = new RouteStopResponse(1, "C-014", "Maame Serwaa Provisions", 12);
        var stopJson = JsonSerializer.Serialize(stop, DispatchJsonContext.Default.RouteStopResponse);
        Assert.Contains("\"sequence\":1", stopJson);
        Assert.Contains("\"defaultBags\":12", stopJson);

        var requestJson =
            "{\"code\":\"C-014\",\"name\":\"Maame Serwaa Provisions\",\"area\":\"Ashaiman\"," +
            "\"type\":\"Retailer\",\"tier\":\"Retail\",\"creditLimitMinor\":20000,\"creditDays\":7}";
        var request = JsonSerializer.Deserialize(
            requestJson,
            DispatchJsonContext.Default.CustomerCreateRequest);
        Assert.NotNull(request);
        Assert.Equal("C-014", request!.Code);
        Assert.Equal(20_000, request.CreditLimitMinor);
        Assert.Equal(7, request.CreditDays);

        var snapshot = new TripSnapshotResponse(
            "T-1201-A",
            "2026-12-01",
            "ASH-01 Ashaiman",
            1,
            "R-MUS",
            "Musah Abdulai",
            "GT-4521-24",
            "Tricycle",
            500,
            new List<TripSnapshotStopResponse>
            {
                new(1, "C-014", "Maame Serwaa Provisions", 12),
            },
            FixedNow.ToString("O"));
        var snapshotJson = JsonSerializer.Serialize(
            snapshot,
            DispatchJsonContext.Default.TripSnapshotResponse);
        Assert.Contains("\"routeVersion\":1", snapshotJson);
        Assert.Contains("\"vehicleCapacityBags\":500", snapshotJson);
    }

}
