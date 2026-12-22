using Chiga.Core;
using Xunit;

namespace Chiga.Tests;

public class SettlementTests
{
    private static readonly DateTimeOffset FixedNow = new(2026, 12, 1, 18, 40, 0, TimeSpan.Zero);

    private static readonly (string Code, string Name, int Planned, int CreditBags)[] AStops =
    {
        ("C-001", "Maame Serwaa Provisions", 25, 12),
        ("C-002", "Golden Spoon Chop Bar", 30, 8),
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

    private static readonly (string Code, string Name, int Planned, int CreditBags)[] BStops =
    {
        ("C-013", "Sebrepor Cold Store", 30, 0),
        ("C-014", "Kwame Asare", 25, 0),
        ("C-015", "Afienya Junction Shop", 20, 0),
        ("C-016", "Michel Camp Canteen", 35, 0),
        ("C-017", "Gbetsile Kiosk", 25, 0),
        ("C-018", "Katamanso Store", 20, 0),
        ("C-019", "Oyibi Market Stall", 15, 0),
        ("C-020", "Adjei Kojo Provisions", 40, 0),
        ("C-021", "Santeo Kiosk", 10, 0),
    };

    private static void SeedTrip(
        SqliteTenantDatabase db,
        string tripNo,
        string routeName,
        string riderCode,
        string riderName,
        string plate,
        (string Code, string Name, int Planned, int CreditBags)[] stops,
        (string BatchCode, int Bags)[] batches)
    {
        TenantMigrations.ApplyPending(db, () => FixedNow);
        var plannedBags = stops.Sum(stop => stop.Planned);
        var creditBags = stops.Sum(stop => stop.CreditBags);
        var creditMinor = creditBags * 1200L;
        var totalValue = stops.Sum(stop => stop.Planned * 1200L);
        db.Exec(
            "INSERT INTO dispatch_trip_snapshots(" +
            "trip_no, business_date, route_name, route_version, rider_code, rider_name, " +
            "vehicle_plate, vehicle_type, vehicle_capacity_bags, created_at) " +
            "VALUES (?, '2026-12-01', ?, 1, ?, ?, ?, 'Kia truck', 1000, '2026-12-01T06:00:00Z')",
            tripNo, routeName, riderCode, riderName, plate);
        db.Exec(
            "INSERT INTO dispatch_load_outs(" +
            "trip_no, business_date, route_name, route_version, status, planned_bags, " +
            "credit_bags, credit_minor, cash_bags, cash_minor, blocked_bags, blocked_minor, " +
            "total_value_minor, currency, created_by, created_at, confirmed_at, confirmed_by) " +
            "VALUES (?, '2026-12-01', ?, 1, 'loaded', ?, ?, ?, ?, ?, 0, 0, ?, 'GHS', " +
            "'Yaw Mensah', '2026-12-01T06:00:00Z', '2026-12-01T06:40:00Z', 'Yaw Mensah')",
            tripNo, routeName, plannedBags, creditBags, creditMinor,
            plannedBags - creditBags, totalValue - creditMinor, totalValue);
        for (var index = 0; index < stops.Length; index++)
        {
            var stop = stops[index];
            db.Exec(
                "INSERT INTO dispatch_load_out_stops(" +
                "trip_no, seq, customer_code, customer_name, planned_bags, unit_price_minor, " +
                "planned_value_minor, credit_bags, credit_minor, cash_bags, cash_minor, " +
                "credit_limit_minor, credit_days, credit_request_bags, blocked_bags, " +
                "blocked_minor, over_limit_minor, still_available_minor, gate_status, " +
                "pending_request_no, offline) " +
                "VALUES (?, ?, ?, ?, ?, 1200, ?, ?, ?, ?, ?, 100000, 7, 0, 0, 0, 0, 100000, ?, NULL, 0)",
                tripNo, index + 1, stop.Code, stop.Name, stop.Planned,
                stop.Planned * 1200, stop.CreditBags, stop.CreditBags * 1200,
                stop.Planned - stop.CreditBags, (stop.Planned - stop.CreditBags) * 1200,
                stop.CreditBags > 0 ? "approved" : "cash_at_stop");
        }
        var seq = 1;
        foreach (var batch in batches)
        {
            db.Exec(
                "INSERT INTO dispatch_load_out_batches(" +
                "trip_no, seq, batch_code, expiry_date, bags, unit_cost_minor, currency, created_at) " +
                "VALUES (?, ?, ?, '2027-03-01', ?, 560, 'GHS', '2026-12-01T06:00:00Z')",
                tripNo, seq++, batch.BatchCode, batch.Bags);
        }
    }

    private static void InsertAllocation(
        SqliteTenantDatabase db,
        string tripNo,
        int seq,
        string code,
        string name,
        string plate,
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
            batchCode, kind, bags, tripNo, seq, code, name, plate, riderName,
            documents, kind == "delivered" ? bags * 1200 : null);
    }

    private static void SeedA(SqliteTenantDatabase db)
    {
        SeedTrip(db, "T-1201-A", "ASH-01 Ashaiman", "R-001", "Musah Ibrahim",
            "GT-4521-24", AStops, new[] { ("B-0412-A", 300) });
        int[] delivered = { 25, 28, 20, 24, 12, 10, 30, 25, 20, 40, 36 };
        for (var index = 0; index < delivered.Length; index++)
        {
            var stop = AStops[index];
            InsertAllocation(db, "T-1201-A", index + 1, stop.Code, stop.Name,
                "GT-4521-24", "Musah Ibrahim", delivered[index], "delivered",
                $"SR-A{index + 1:D2}");
        }
        InsertAllocation(db, "T-1201-A", 2, AStops[1].Code, AStops[1].Name,
            "GT-4521-24", "Musah Ibrahim", 2, "unsold_return", null);
        InsertAllocation(db, "T-1201-A", 12, AStops[11].Code, AStops[11].Name,
            "GT-4521-24", "Musah Ibrahim", 28, "unsold_return", null);
    }

    private static void SeedB(SqliteTenantDatabase db)
    {
        SeedTrip(db, "T-1201-B", "ASH-02 Afienya", "R-002", "Kofi Ansah",
            "GT-8832-22", BStops,
            new[] { ("B-0412-A", 189), ("B-0412-B", 31) });
        int[] deliveredA = { 30, 25, 20, 35, 25, 20, 15, 19 };
        for (var index = 0; index < deliveredA.Length; index++)
        {
            var stop = BStops[index];
            InsertAllocation(db, "T-1201-B", index + 1, stop.Code, stop.Name,
                "GT-8832-22", "Kofi Ansah", deliveredA[index], "delivered",
                $"SR-B{index + 1:D2}");
        }
        InsertAllocation(db, "T-1201-B", 8, BStops[7].Code, BStops[7].Name,
            "GT-8832-22", "Kofi Ansah", 16, "delivered", "SR-B08", "B-0412-B");
        InsertAllocation(db, "T-1201-B", 8, BStops[7].Code, BStops[7].Name,
            "GT-8832-22", "Kofi Ansah", 5, "unsold_return", null, "B-0412-B");
        InsertAllocation(db, "T-1201-B", 9, BStops[8].Code, BStops[8].Name,
            "GT-8832-22", "Kofi Ansah", 10, "unsold_return", null, "B-0412-B");
    }

    private static TripSettlementPostRequest ARequest()
    {
        return new TripSettlementPostRequest
        {
            Stops = new List<SettlementStopPostRequest>
            {
                Stop(1, "served", 25, 0, 12_000, 3_600, 14_400),
                Stop(2, "partial", 28, 2, 24_000, 0, 9_600, returnReason: "unsold"),
                Stop(3, "served", 20, 0, 0, 24_000, 0),
                Stop(4, "served", 24, 0, 28_800, 0, 0),
                Stop(5, "served", 12, 0, 14_400, 0, 0),
                Stop(6, "served", 10, 0, 12_000, 0, 0),
                Stop(7, "served", 30, 0, 36_000, 0, 0),
                Stop(8, "served", 25, 0, 30_000, 0, 0),
                Stop(9, "served", 20, 0, 24_000, 0, 0),
                Stop(10, "served", 40, 0, 0, 48_000, 0),
                Stop(11, "served", 36, 0, 16_800, 26_400, 0),
                Stop(12, "skipped", 0, 28, 0, 0, 0, skipReason: "shop_closed"),
            },
        };
    }

    private static TripSettlementPostRequest BRequest(string? reason = "cash_short", string? note = "cash short")
    {
        return new TripSettlementPostRequest
        {
            VarianceReason = reason,
            VarianceNote = note,
            Stops = new List<SettlementStopPostRequest>
            {
                Stop(1, "served", 30, 0, 0, 36_000, 0),
                Stop(2, "served", 25, 0, 18_500, 11_500, 0),
                Stop(3, "served", 20, 0, 24_000, 0, 0),
                Stop(4, "served", 35, 0, 42_000, 0, 0),
                Stop(5, "served", 25, 0, 30_000, 0, 0),
                Stop(6, "served", 20, 0, 24_000, 0, 0),
                Stop(7, "served", 15, 0, 18_000, 0, 0),
                Stop(8, "partial", 35, 5, 33_500, 0, 0, returnReason: "unsold"),
                Stop(9, "skipped", 0, 10, 0, 0, 0, skipReason: "owner_absent"),
            },
        };
    }

    private static SettlementStopPostRequest Stop(
        int seq,
        string outcome,
        int delivered,
        int returned,
        long cash,
        long momo,
        long credit,
        string? returnReason = null,
        string? skipReason = null)
    {
        return new SettlementStopPostRequest
        {
            Seq = seq,
            Outcome = outcome,
            DeliveredBags = delivered,
            ReturnedBags = returned,
            CashMinor = cash,
            MomoMinor = momo,
            CreditMinor = credit,
            ReturnReason = returnReason,
            SkipReason = skipReason,
        };
    }

    [Fact]
    public void Settlement_A_Zero_Variance_Posts_And_Locks_The_Document()
    {
        using var db = new SqliteTenantDatabase();
        SeedA(db);
        var store = new SettlementStore(db, () => FixedNow);

        var before = Assert.Throws<ConfigurationRefusalException>(() => store.Get("T-1201-A"));
        Assert.Equal(404, before.Status);
        Assert.Equal("Settlement · not posted", before.State);
        var missing = Assert.Throws<ConfigurationRefusalException>(() => store.Get("T-NOPE"));
        Assert.Equal(404, missing.Status);
        Assert.Equal("Settlement · not found", missing.State);

        var posted = store.Post("T-1201-A", ARequest(), "Yaw Mensah");
        Assert.Equal("T-1201-A", posted.TripNo);
        Assert.Equal("settled", posted.Status);
        Assert.True(posted.Posted);
        Assert.Equal("none", posted.VarianceState);
        Assert.Equal(0, posted.VarianceMinor);
        Assert.Null(posted.VarianceReason);
        Assert.Equal(300, posted.LoadedBags);
        Assert.Equal(270, posted.SoldBags);
        Assert.Equal(30, posted.ReturnedBags);
        Assert.Equal(20, posted.CreditBags);
        Assert.Equal(2, posted.PartialReturnedBags);
        Assert.Equal(28, posted.SkippedReturnedBags);
        Assert.Equal(0, posted.DamagedBags);
        Assert.Equal(360_000, posted.ValueLoadedMinor);
        Assert.Equal(198_000, posted.CashMinor);
        Assert.Equal(102_000, posted.MomoMinor);
        Assert.Equal(24_000, posted.CreditMinor);
        Assert.Equal(36_000, posted.UnsoldMinor);
        Assert.Equal(360_000, posted.AccountedMinor);
        Assert.Equal(string.Empty, posted.TaxCode);
        Assert.Equal(0, posted.TaxMinor);
        Assert.Equal("Yaw Mensah", posted.SettledBy);
        Assert.Equal(12, posted.Stops.Count);
        Assert.Equal("served", posted.Stops[0].Outcome);
        Assert.Equal(14_400, posted.Stops[0].CreditMinor);
        Assert.Equal("partial", posted.Stops[1].Outcome);
        Assert.Equal(2, posted.Stops[1].ReturnedBags);
        Assert.Equal("skipped", posted.Stops[11].Outcome);
        Assert.Equal(28, posted.Stops[11].ReturnedBags);
        Assert.Equal("shop_closed", posted.Stops[11].SkipReason);
        Assert.Single(posted.LoadBatches);
        Assert.Equal(300, posted.LoadBatches[0].Bags);
        Assert.All(posted.Checks, check => Assert.True(check.Holds));
        Assert.Contains(posted.Checks, check =>
            check.Label == "Check · 300 loaded = 270 sold + 30 returned"
            && check.Value == "300");
        Assert.Contains(posted.Checks, check =>
            check.Label == "Check · 1,980.00 + 1,020.00 + 240.00 + 360.00 = 3,600.00 accounted"
            && check.Value == "3,600.00");
        Assert.Contains(posted.Checks, check =>
            check.Label == "Check · 3,600.00 accounted = 3,600.00 loaded"
            && check.Value == "3,600.00");

        var fetched = store.Get("T-1201-A");
        Assert.Equal(posted.AccountedMinor, fetched.AccountedMinor);
        Assert.Equal(posted.Stops.Count, fetched.Stops.Count);
        var repeat = Assert.Throws<ConfigurationRefusalException>(() =>
            store.Post("T-1201-A", ARequest(), "Yaw Mensah"));
        Assert.Equal(409, repeat.Status);
        Assert.Equal("Settlement · already posted", repeat.State);
        Assert.ThrowsAny<Exception>(() =>
            db.Exec("UPDATE trip_settlements SET cash_minor = 1 WHERE trip_no = 'T-1201-A'"));
        Assert.ThrowsAny<Exception>(() =>
            db.Exec("DELETE FROM trip_settlement_stops WHERE trip_no = 'T-1201-A'"));
    }

    [Fact]
    public void Settlement_B_Signed_Variance_Requires_Reason_And_Keeps_The_Sign()
    {
        using var db = new SqliteTenantDatabase();
        SeedB(db);
        var store = new SettlementStore(db, () => FixedNow);

        var noReason = Assert.Throws<ConfigurationRefusalException>(() =>
            store.Post("T-1201-B", BRequest(null, null), "Yaw Mensah"));
        Assert.Equal(422, noReason.Status);
        Assert.Equal("Settlement · variance reason required", noReason.State);
        var badReason = Assert.Throws<ConfigurationRefusalException>(() =>
            store.Post("T-1201-B", BRequest("mystery", "note"), "Yaw Mensah"));
        Assert.Equal(422, badReason.Status);
        Assert.Equal("Settlement · variance reason invalid", badReason.State);
        var noNote = Assert.Throws<ConfigurationRefusalException>(() =>
            store.Post("T-1201-B", BRequest("cash_short", null), "Yaw Mensah"));
        Assert.Equal(422, noNote.Status);
        Assert.Equal("Settlement · variance note required", noNote.State);
        var creditMismatchRequest = BRequest();
        creditMismatchRequest.Stops![0].CreditMinor = 1_200;
        var creditMismatch = Assert.Throws<ConfigurationRefusalException>(() =>
            store.Post("T-1201-B", creditMismatchRequest, "Yaw Mensah"));
        Assert.Equal(422, creditMismatch.Status);
        Assert.Equal("Settlement · credit mismatch", creditMismatch.State);

        var posted = store.Post("T-1201-B", BRequest(), "Yaw Mensah");
        Assert.Equal("variance pending", posted.Status);
        Assert.Equal("pending_approval", posted.VarianceState);
        Assert.Equal(-8_500, posted.VarianceMinor);
        Assert.Equal("cash_short", posted.VarianceReason);
        Assert.Equal("Cash short", posted.VarianceLabel);
        Assert.Null(posted.ApprovedBy);
        Assert.Equal(220, posted.LoadedBags);
        Assert.Equal(205, posted.SoldBags);
        Assert.Equal(15, posted.ReturnedBags);
        Assert.Equal(5, posted.PartialReturnedBags);
        Assert.Equal(10, posted.SkippedReturnedBags);
        Assert.Equal(264_000, posted.ValueLoadedMinor);
        Assert.Equal(190_000, posted.CashMinor);
        Assert.Equal(47_500, posted.MomoMinor);
        Assert.Equal(0, posted.CreditMinor);
        Assert.Equal(18_000, posted.UnsoldMinor);
        Assert.Equal(255_500, posted.AccountedMinor);
        Assert.Equal(2, posted.LoadBatches.Count);
        Assert.Equal("Kofi Ansah", posted.RiderName);
        Assert.Equal("GT-8832-22", posted.VehiclePlate);
        var stop8 = posted.Stops[7];
        Assert.Equal("partial", stop8.Outcome);
        Assert.Equal(2, stop8.Batches.Count);
        Assert.Equal("B-0412-A", stop8.Batches[0].BatchCode);
        Assert.Equal(19, stop8.Batches[0].DeliveredBags);
        Assert.Equal("B-0412-B", stop8.Batches[1].BatchCode);
        Assert.Equal(16, stop8.Batches[1].DeliveredBags);
        Assert.Equal(5, stop8.Batches[1].ReturnedBags);
        Assert.Equal(-8_500, stop8.ShortfallMinor);
        var stop9 = posted.Stops[8];
        Assert.Equal("skipped", stop9.Outcome);
        Assert.Single(stop9.Batches);
        Assert.Equal("B-0412-B", stop9.Batches[0].BatchCode);
        Assert.Equal(10, stop9.Batches[0].ReturnedBags);
        Assert.All(posted.Checks, check => Assert.True(check.Holds));
        var identity = posted.Checks.Single(check =>
            check.Label == "Check · 2,555.00 accounted + 85.00 short = 2,640.00 loaded");
        Assert.Equal("2,640.00", identity.Value);
        Assert.True(identity.Holds);
    }

    [Fact]
    public void Settlement_Positive_Variance_And_Daily_Dispatch_Projection()
    {
        using var db = new SqliteTenantDatabase();
        SeedA(db);
        SeedTrip(db, "T-1201-C", "ASH-03 Ashaiman", "R-003", "Ama Boateng",
            "GT-1000-23",
            new[] { ("C-030", "Over Cash Kiosk", 10, 0) },
            new[] { ("B-0412-A", 10) });
        InsertAllocation(db, "T-1201-C", 1, "C-030", "Over Cash Kiosk",
            "GT-1000-23", "Ama Boateng", 10, "delivered", "SR-C01");
        var settlement = new SettlementStore(db, () => FixedNow);
        var over = settlement.Post("T-1201-C", new TripSettlementPostRequest
        {
            VarianceReason = "cash_over",
            VarianceNote = "Cash over at the stop",
            Stops = new List<SettlementStopPostRequest>
            {
                Stop(1, "served", 10, 0, 13_000, 0, 0),
            },
        }, "Yaw Mensah");
        Assert.Equal(1_000, over.VarianceMinor);
        Assert.Equal("Cash over", over.VarianceLabel);
        Assert.Equal(13_000, over.AccountedMinor);
        Assert.Equal(12_000, over.ValueLoadedMinor);
        Assert.Equal("120.00", over.Checks.Last().Value);
        Assert.Contains(over.Checks, check =>
            check.Label == "Check · 130.00 accounted − 10.00 over = 120.00 loaded"
            && check.Value == "120.00" && check.Holds);

        settlement.Post("T-1201-A", ARequest(), "Yaw Mensah");
        var daily = new DispatchOpsStore(db, () => FixedNow).GetDaily("2026-12-01");
        var tripA = daily.Rows.Single(row => row.TripNo == "T-1201-A");
        Assert.Equal("settled", tripA.Status);
        Assert.Equal(198_000, tripA.CashMinor);
        Assert.Equal(102_000, tripA.MomoMinor);
        Assert.Equal(24_000, tripA.CreditMinor);
        Assert.Equal(0, tripA.VarianceMinor);
        var tripC = daily.Rows.Single(row => row.TripNo == "T-1201-C");
        Assert.Equal("variance pending", tripC.Status);
        Assert.Equal(13_000, tripC.CashMinor);
        Assert.Equal(1_000, tripC.VarianceMinor);
        Assert.Equal(211_000, daily.CashMinor);
        Assert.Equal(1_000, daily.VarianceMinor);
        Assert.All(daily.Checks, check => Assert.True(check.Holds));
    }

    [Fact]
    public void Settlement_Derives_Allocations_From_LoadOut_Batches_When_None_Recorded()
    {
        using var db = new SqliteTenantDatabase();
        var stops = new[]
        {
            ("C-001", "Maame Serwaa Provisions", 12, 0),
            ("C-002", "Golden Spoon Chop Bar", 8, 0),
        };
        var batches = new[] { ("B-0412-A", 10), ("B-0412-B", 10) };
        SeedTrip(db, "T-1201-D", "ASH-01 Ashaiman", "R-001", "Musah Ibrahim",
            "GT-4521-24", stops, batches);
        var store = new SettlementStore(db, () => FixedNow);
        var request = new TripSettlementPostRequest
        {
            Stops = new List<SettlementStopPostRequest>
            {
                Stop(1, "served", 12, 0, 14_400, 0, 0),
                Stop(2, "partial", 7, 1, 8_400, 0, 0, returnReason: "unsold"),
            },
        };

        var posted = store.Post("T-1201-D", request, "Yaw Mensah");

        Assert.Equal("settled", posted.Status);
        Assert.Equal(0, posted.VarianceMinor);
        var first = posted.Stops[0];
        Assert.Equal(2, first.Batches.Count);
        Assert.Equal("B-0412-A", first.Batches[0].BatchCode);
        Assert.Equal(10, first.Batches[0].DeliveredBags);
        Assert.Equal("B-0412-B", first.Batches[1].BatchCode);
        Assert.Equal(2, first.Batches[1].DeliveredBags);
        var second = posted.Stops[1];
        Assert.Single(second.Batches);
        Assert.Equal("B-0412-B", second.Batches[0].BatchCode);
        Assert.Equal(7, second.Batches[0].DeliveredBags);
        Assert.Equal(1, second.Batches[0].ReturnedBags);

        Assert.Equal(4, db.Exec(
            "SELECT COUNT(*) AS n FROM production_batch_allocations WHERE trip_no = 'T-1201-D'")
            .Rows[0].GetInt64("n"));
        Assert.Equal(10, db.Exec(
            "SELECT COALESCE(SUM(bags), 0) AS n FROM production_batch_allocations " +
            "WHERE trip_no = 'T-1201-D' AND kind = 'delivered' AND batch_code = 'B-0412-A'")
            .Rows[0].GetInt64("n"));
        Assert.Equal(9, db.Exec(
            "SELECT COALESCE(SUM(bags), 0) AS n FROM production_batch_allocations " +
            "WHERE trip_no = 'T-1201-D' AND kind = 'delivered' AND batch_code = 'B-0412-B'")
            .Rows[0].GetInt64("n"));
        Assert.Equal(1, db.Exec(
            "SELECT COALESCE(SUM(bags), 0) AS n FROM production_batch_allocations " +
            "WHERE trip_no = 'T-1201-D' AND kind = 'unsold_return' AND batch_code = 'B-0412-B'")
            .Rows[0].GetInt64("n"));

        SeedTrip(db, "T-1201-E", "ASH-01 Ashaiman", "R-001", "Musah Ibrahim",
            "GT-4521-24", stops, batches);
        InsertAllocation(db, "T-1201-E", 1, "C-001", "Maame Serwaa Provisions",
            "GT-4521-24", "Musah Ibrahim", 5, "delivered", "SR-E1", "B-0412-A");
        var mismatch = Assert.Throws<ConfigurationRefusalException>(() =>
            store.Post("T-1201-E", request, "Yaw Mensah"));
        Assert.Equal(422, mismatch.Status);
        Assert.Equal("Settlement · allocations disagree", mismatch.State);
        Assert.Equal(0, db.Exec(
            "SELECT COUNT(*) AS n FROM trip_settlements WHERE trip_no = 'T-1201-E'")
            .Rows[0].GetInt64("n"));
        Assert.Equal(1, db.Exec(
            "SELECT COUNT(*) AS n FROM production_batch_allocations WHERE trip_no = 'T-1201-E'")
            .Rows[0].GetInt64("n"));
    }
}
