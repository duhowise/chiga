using Chiga.Core;
using Xunit;

namespace Chiga.Tests;

public class DispatchOpsTests
{
    private static readonly DateTimeOffset FixedNow = new(2026, 12, 1, 18, 40, 0, TimeSpan.Zero);

    private static readonly (string Name, int Bags)[] TripAServed =
    {
        ("Maame Serwaa Provisions", 25),
        ("Golden Spoon Chop Bar", 28),
        ("Kiosk Ama", 20),
        ("Market Stall 14", 24),
        ("Nii Armah Provisions", 12),
        ("Sister Efua", 10),
        ("Tema Station Kiosk", 30),
        ("Alhaji Fuseini", 25),
        ("Mama Adjei", 20),
        ("Official Town Shop", 40),
        ("Zongo Junction Store", 36),
    };

    private static readonly (string Name, int Bags)[] TripBServed =
    {
        ("Sebrepor Cold Store", 30),
        ("Kwame Asare", 25),
        ("Afienya Junction Shop", 20),
        ("Michel Camp Canteen", 35),
        ("Gbetsile Kiosk", 25),
        ("Katamanso Store", 20),
        ("Oyibi Market Stall", 15),
        ("Adjei Kojo Provisions", 19),
    };

    private static void SeedDay(SqliteTenantDatabase db)
    {
        TenantMigrations.ApplyPending(db, () => FixedNow);
        SeedTrip(db, "T-1201-A", "ASH-01 Ashaiman", "R-001", "Musah Ibrahim",
            "GT-4521-24", 300, 12, 24_000, 360_000,
            TripAServed, ("Community 22 Kiosk", 30));
        SeedTrip(db, "T-1201-B", "ASH-02 Afienya", "R-002", "Kofi Ansah",
            "GT-8832-22", 220, 9, 0, 264_000,
            TripBServed, ("Santeo Kiosk", 15));
        db.Exec(
            "INSERT INTO production_batches(" +
            "batch_code, run_no, product_sku, product_name, good_bags, " +
            "cost_per_good_bag_minor, currency, expiry_date, shelf_life_days, " +
            "released_at, released_by, film_lot, created_at) " +
            "VALUES ('B-0412-A', 'R-0411', 'SACHET-BAG', 'Sachet water · bag', 489, " +
            "560, 'GHS', '2027-03-01', 90, '2026-12-01T12:30:00Z', 'Auntie Akos', " +
            "'FL-2026-118', '2026-12-01T12:30:00Z')");
        db.Exec(
            "INSERT INTO production_batches(" +
            "batch_code, run_no, product_sku, product_name, good_bags, " +
            "cost_per_good_bag_minor, currency, expiry_date, shelf_life_days, " +
            "released_at, released_by, film_lot, created_at) " +
            "VALUES ('B-0412-B', 'R-0412', 'SACHET-BAG', 'Sachet water · bag', 489, " +
            "580, 'GHS', '2027-03-01', 90, '2026-12-01T16:00:00Z', 'Auntie Akos', " +
            "'FL-2026-119', '2026-12-01T16:00:00Z')");
        InsertAllocation(db, "T-1201-B", 1, "Sebrepor Cold Store", "GT-8832-22",
            "Kofi Ansah", 16, "delivered", "SR-B01", "B-0412-B");
    }

    private static void SeedTrip(
        SqliteTenantDatabase db,
        string tripNo,
        string routeName,
        string riderCode,
        string riderName,
        string vehiclePlate,
        int plannedBags,
        int stoppedPlanned,
        long creditMinor,
        long totalValueMinor,
        (string Name, int Bags)[] served,
        (string Name, int Bags) returned)
    {
        db.Exec(
            "INSERT INTO dispatch_trip_snapshots(" +
            "trip_no, business_date, route_name, route_version, rider_code, rider_name, " +
            "vehicle_plate, vehicle_type, vehicle_capacity_bags, created_at) " +
            "VALUES (?, '2026-12-01', ?, 1, ?, ?, ?, 'Kia truck', 1000, '2026-12-01T06:00:00Z')",
            tripNo,
            routeName,
            riderCode,
            riderName,
            vehiclePlate);
        db.Exec(
            "INSERT INTO dispatch_load_outs(" +
            "trip_no, business_date, route_name, route_version, status, " +
            "planned_bags, credit_bags, credit_minor, cash_bags, cash_minor, " +
            "blocked_bags, blocked_minor, total_value_minor, currency, " +
            "created_by, created_at, confirmed_at, confirmed_by) " +
            "VALUES (?, '2026-12-01', ?, 1, 'loaded', ?, ?, ?, ?, ?, 0, 0, ?, 'GHS', " +
            "'Yaw Mensah', '2026-12-01T06:00:00Z', '2026-12-01T06:40:00Z', 'Yaw Mensah')",
            tripNo,
            routeName,
            plannedBags,
            creditMinor > 0 ? 20 : 0,
            creditMinor,
            plannedBags - (creditMinor > 0 ? 20 : 0),
            totalValueMinor - creditMinor,
            totalValueMinor);
        for (var seq = 1; seq <= stoppedPlanned; seq++)
        {
            db.Exec(
                "INSERT INTO dispatch_load_out_stops(" +
                "trip_no, seq, customer_code, customer_name, planned_bags, unit_price_minor, " +
                "planned_value_minor, credit_bags, credit_minor, cash_bags, cash_minor, " +
                "credit_limit_minor, credit_days, credit_request_bags, blocked_bags, " +
                "blocked_minor, over_limit_minor, still_available_minor, gate_status, " +
                "pending_request_no, offline) " +
                "VALUES (?, ?, ?, ?, 25, 1200, 30000, 0, 0, 25, 30000, 20000, 7, 0, 0, 0, 0, " +
                "20000, 'cash_at_stop', NULL, 0)",
                tripNo,
                seq,
                $"C-{tripNo[^1]}{seq:D2}",
                seq <= served.Length ? served[seq - 1].Name : returned.Name);
        }
        for (var index = 0; index < served.Length; index++)
        {
            var customer = served[index];
            InsertAllocation(db, tripNo, index + 1, customer.Name, vehiclePlate, riderName,
                customer.Bags, "delivered", $"SR-{tripNo[^1]}{index + 1:D2}");
        }
        InsertAllocation(db, tripNo, stoppedPlanned, returned.Name, vehiclePlate, riderName,
            returned.Bags, "unsold_return", null);
    }

    private static void InsertAllocation(
        SqliteTenantDatabase db,
        string tripNo,
        int stopSeq,
        string customerName,
        string vehiclePlate,
        string riderName,
        int bags,
        string kind,
        string? documents,
        string batchCode = "B-0412-A")
    {
        db.Exec(
            "INSERT INTO production_batch_allocations(" +
            "batch_code, kind, bags, trip_no, stop_seq, customer_code, customer_name, " +
            "vehicle_plate, rider_name, documents, value_minor, occurred_on, created_by, created_at) " +
            "VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, '2026-12-01', 'Yaw Mensah', " +
            "'2026-12-01T18:00:00Z')",
            batchCode,
            kind,
            bags,
            tripNo,
            stopSeq,
            $"C-{tripNo[^1]}{stopSeq:D2}",
            customerName,
            vehiclePlate,
            riderName,
            documents,
            kind == "delivered" ? bags * 1200 : null);
    }

    [Fact]
    public void Daily_Dispatch_And_Delivery_List_Tie_Out_19_Of_21_Stops()
    {
        using var db = new SqliteTenantDatabase();
        SeedDay(db);
        var store = new DispatchOpsStore(db, () => FixedNow);

        var daily = store.GetDaily("2026-12-01");
        Assert.Equal("2026-12-01", daily.BusinessDate);
        Assert.Equal(2, daily.Trips);
        Assert.Equal(2, daily.VehiclesActive);
        Assert.Equal(21, daily.StopsPlanned);
        Assert.Equal(19, daily.StopsServed);
        Assert.Equal(2, daily.StopsSkipped);
        Assert.Equal(520, daily.BagsLoaded);
        Assert.Equal(475, daily.BagsDelivered);
        Assert.Equal(45, daily.BagsReturned);
        Assert.Equal(624_000, daily.ValueLoadedMinor);
        Assert.Equal(24_000, daily.CreditMinor);
        Assert.Equal(2, daily.Rows.Count);
        var tripA = daily.Rows.Single(row => row.TripNo == "T-1201-A");
        Assert.Equal("Musah Ibrahim", tripA.Rider);
        Assert.Equal("GT-4521-24", tripA.Vehicle);
        Assert.Equal("ASH-01 Ashaiman", tripA.RouteName);
        Assert.Equal("loaded", tripA.Status);
        Assert.Equal(12, tripA.StopsPlanned);
        Assert.Equal(11, tripA.StopsServed);
        Assert.Equal(1, tripA.StopsSkipped);
        Assert.Equal(300, tripA.Loaded);
        Assert.Equal(270, tripA.Delivered);
        Assert.Equal(30, tripA.Returned);
        var tripB = daily.Rows.Single(row => row.TripNo == "T-1201-B");
        Assert.Equal("Kofi Ansah", tripB.Rider);
        Assert.Equal(9, tripB.StopsPlanned);
        Assert.Equal(8, tripB.StopsServed);
        Assert.Equal(1, tripB.StopsSkipped);
        Assert.Equal(220, tripB.Loaded);
        Assert.Equal(205, tripB.Delivered);
        Assert.Equal(15, tripB.Returned);
        Assert.All(daily.Checks, check => Assert.True(check.Holds));
        Assert.Contains(daily.Checks, check =>
            check.Label == "Check · 19 served + 2 skipped = 21 stops" && check.Holds);
        Assert.Contains(daily.Checks, check =>
            check.Label == "Check · 475 delivered + 45 returned = 520 loaded" && check.Holds);

        var list = store.GetDeliveryList("B-0412-A", "Auntie Akos");
        Assert.Equal("B-0412-A", list.BatchCode);
        Assert.Equal("R-0411", list.RunNo);
        Assert.Equal("Sachet water · bag", list.ProductName);
        Assert.Equal("2027-03-01", list.ExpiryDate);
        Assert.Equal(459, list.DeliveredBags);
        Assert.Equal(19, list.Customers);
        Assert.Equal("Distribution record", list.Purpose);
        Assert.Null(list.RecallNo);
        Assert.Equal("Auntie Akos", list.GeneratedBy);
        Assert.Equal(19, list.Rows.Count);
        Assert.Equal(19, list.Totals.Customers);
        Assert.Equal(2, list.Totals.Trips);
        Assert.Equal(2, list.Totals.Vehicles);
        Assert.Equal(459, list.Totals.Bags);
        Assert.Equal(19, list.Totals.Documents);
        Assert.Equal("Maame Serwaa Provisions", list.Rows[0].CustomerName);
        Assert.Equal("ASH-01 Ashaiman", list.Rows[0].RouteName);
        Assert.Equal(25, list.Rows[0].Bags);
        Assert.Equal("SR-A01", list.Rows[0].Documents);
        Assert.All(list.Rows, row => Assert.False(string.IsNullOrWhiteSpace(row.Documents)));
        Assert.Contains(list.Checks, check =>
            check.Label == "Check · 459 bags listed = 459 delivered"
            && check.Value == "459" && check.Holds);
        Assert.Contains(list.Checks, check =>
            check.Label == "Check · 19 documents = 19 served stops"
            && check.Value == "19" && check.Holds);

        var badDate = Assert.Throws<ConfigurationRefusalException>(() => store.GetDaily("1 Dec 2026"));
        Assert.Equal(422, badDate.Status);
        Assert.Equal("Dispatch · date invalid", badDate.State);
        var missingBatch = Assert.Throws<ConfigurationRefusalException>(() =>
            store.GetDeliveryList("B-NOPE", "Auntie Akos"));
        Assert.Equal(404, missingBatch.Status);
        Assert.Equal("Batch · not found", missingBatch.State);
    }
}
