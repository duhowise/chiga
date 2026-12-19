using Chiga.Core;
using Xunit;

namespace Chiga.Tests;

public class ApprovalTests
{
    private static readonly DateTimeOffset FixedNow = new(2026, 12, 1, 18, 40, 0, TimeSpan.Zero);

    private static void SeedCreditA(SqliteTenantDatabase db)
    {
        TenantMigrations.ApplyPending(db, () => FixedNow);
        db.Exec(
            "INSERT INTO dispatch_trip_snapshots(" +
            "trip_no, business_date, route_name, route_version, rider_code, rider_name, " +
            "vehicle_plate, vehicle_type, vehicle_capacity_bags, created_at) " +
            "VALUES ('T-1201-A', '2026-12-01', 'ASH-01 Ashaiman', 1, 'R-001', " +
            "'Musah Ibrahim', 'GT-4521-24', 'Kia truck', 1000, '2026-12-01T06:00:00Z')");
        db.Exec(
            "INSERT INTO dispatch_load_outs(" +
            "trip_no, business_date, route_name, route_version, status, planned_bags, " +
            "credit_bags, credit_minor, cash_bags, cash_minor, blocked_bags, blocked_minor, " +
            "total_value_minor, currency, created_by, created_at) " +
            "VALUES ('T-1201-A', '2026-12-01', 'ASH-01 Ashaiman', 1, 'pending_approval', " +
            "55, 20, 24000, 22, 26400, 13, 15600, 66000, 'GHS', 'Yaw Mensah', " +
            "'2026-12-01T06:40:00Z')");
        db.Exec(
            "INSERT INTO dispatch_load_out_stops(" +
            "trip_no, seq, customer_code, customer_name, planned_bags, unit_price_minor, " +
            "planned_value_minor, credit_bags, credit_minor, cash_bags, cash_minor, " +
            "credit_limit_minor, credit_days, credit_request_bags, blocked_bags, " +
            "blocked_minor, over_limit_minor, still_available_minor, gate_status, " +
            "pending_request_no, offline) VALUES ('T-1201-A', 1, 'C-001', " +
            "'Maame Serwaa Provisions', 25, 1200, 30000, 12, 14400, 0, 0, 20000, 7, " +
            "13, 13, 15600, 10000, 5600, 'pending_approval', 'CR-0001', 0)");
        db.Exec(
            "INSERT INTO dispatch_load_out_stops(" +
            "trip_no, seq, customer_code, customer_name, planned_bags, unit_price_minor, " +
            "planned_value_minor, credit_bags, credit_minor, cash_bags, cash_minor, " +
            "credit_limit_minor, credit_days, credit_request_bags, blocked_bags, " +
            "blocked_minor, over_limit_minor, still_available_minor, gate_status, " +
            "pending_request_no, offline) VALUES ('T-1201-A', 2, 'C-002', " +
            "'Golden Spoon Chop Bar', 30, 1200, 36000, 8, 9600, 22, 26400, 15000, 7, " +
            "0, 0, 0, 0, 5400, 'approved', NULL, 0)");
        db.Exec(
            "INSERT INTO dispatch_load_out_batches(" +
            "trip_no, seq, batch_code, expiry_date, bags, unit_cost_minor, currency, created_at) " +
            "VALUES ('T-1201-A', 1, 'B-0412-A', '2027-03-01', 55, 560, 'GHS', " +
            "'2026-12-01T06:40:00Z')");
        db.Exec(
            "INSERT INTO dispatch_credit_requests(" +
            "request_no, trip_no, stop_seq, customer_code, customer_name, business_date, " +
            "limit_minor, already_on_credit_bags, already_on_credit_minor, requested_bags, " +
            "requested_minor, limit_used_after_minor, over_limit_minor, status, source, " +
            "created_by, created_at) VALUES ('CR-0001', 'T-1201-A', 1, 'C-001', " +
            "'Maame Serwaa Provisions', '2026-12-01', 20000, 12, 14400, 13, 15600, " +
            "30000, 10000, 'pending', 'load_out', 'Yaw Mensah', '2026-12-01T06:40:00Z')");
    }

    private static void SeedCreditB(SqliteTenantDatabase db)
    {
        db.Exec(
            "INSERT INTO dispatch_trip_snapshots(" +
            "trip_no, business_date, route_name, route_version, rider_code, rider_name, " +
            "vehicle_plate, vehicle_type, vehicle_capacity_bags, created_at) " +
            "VALUES ('T-1201-B', '2026-12-01', 'ASH-02 Afienya', 1, 'R-002', " +
            "'Kofi Ansah', 'GT-8832-22', 'Kia truck', 800, '2026-12-01T06:00:00Z')");
        db.Exec(
            "INSERT INTO dispatch_load_outs(" +
            "trip_no, business_date, route_name, route_version, status, planned_bags, " +
            "credit_bags, credit_minor, cash_bags, cash_minor, blocked_bags, blocked_minor, " +
            "total_value_minor, currency, created_by, created_at) " +
            "VALUES ('T-1201-B', '2026-12-01', 'ASH-02 Afienya', 1, 'pending_approval', " +
            "10, 0, 0, 9, 10800, 1, 1200, 12000, 'GHS', 'Auntie Akos', " +
            "'2026-12-01T07:00:00Z')");
        db.Exec(
            "INSERT INTO dispatch_load_out_stops(" +
            "trip_no, seq, customer_code, customer_name, planned_bags, unit_price_minor, " +
            "planned_value_minor, credit_bags, credit_minor, cash_bags, cash_minor, " +
            "credit_limit_minor, credit_days, credit_request_bags, blocked_bags, " +
            "blocked_minor, over_limit_minor, still_available_minor, gate_status, " +
            "pending_request_no, offline) VALUES ('T-1201-B', 1, 'C-003', 'Kiosk Ama', " +
            "10, 1200, 12000, 0, 0, 9, 10800, 1000, 7, 1, 1, 1200, 200, 1000, " +
            "'pending_approval', 'CR-0002', 0)");
        db.Exec(
            "INSERT INTO dispatch_load_out_batches(" +
            "trip_no, seq, batch_code, expiry_date, bags, unit_cost_minor, currency, created_at) " +
            "VALUES ('T-1201-B', 1, 'B-0412-A', '2027-03-01', 10, 560, 'GHS', " +
            "'2026-12-01T07:00:00Z')");
        db.Exec(
            "INSERT INTO dispatch_credit_requests(" +
            "request_no, trip_no, stop_seq, customer_code, customer_name, business_date, " +
            "limit_minor, already_on_credit_bags, already_on_credit_minor, requested_bags, " +
            "requested_minor, limit_used_after_minor, over_limit_minor, status, source, " +
            "created_by, created_at) VALUES ('CR-0002', 'T-1201-B', 1, 'C-003', " +
            "'Kiosk Ama', '2026-12-01', 1000, 0, 0, 1, 1200, 1200, 200, 'pending', " +
            "'load_out', 'Auntie Akos', '2026-12-01T07:00:00Z')");
    }

    private static void SeedSettlementB(SqliteTenantDatabase db, string tripNo, long variance)
    {
        var settledBy = tripNo == "T-1201-B" ? "Yaw Mensah" : "Kofi Ansah";
        db.Exec(
            "INSERT INTO trip_settlements(" +
            "trip_no, business_date, route_name, route_version, rider_code, rider_name, " +
            "vehicle_plate, vehicle_type, status, loaded_bags, sold_bags, returned_bags, " +
            "credit_bags, damaged_bags, value_loaded_minor, cash_minor, momo_minor, " +
            "credit_minor, unsold_minor, discounts_minor, price_overrides_minor, tax_minor, " +
            "tax_code, accounted_minor, variance_minor, variance_reason, variance_note, " +
            "settled_at, settled_by, created_at) VALUES (?, '2026-12-01', 'ASH-02 Afienya', " +
            "1, 'R-002', 'Kofi Ansah', 'GT-8832-22', 'Kia truck', ?, 220, 205, 15, 0, 0, " +
            "264000, 190000, 47500, 0, 18000, 0, 0, 0, '', 255500, ?, ?, ?, " +
            "'2026-12-01T18:05:00Z', ?, '2026-12-01T18:05:00Z')",
            tripNo,
            variance == 0 ? "settled" : "variance pending",
            variance,
            variance == 0 ? null : "cash_short",
            variance == 0 ? null : "GH¢85 short on cash",
            settledBy);
    }

    [Fact]
    public void Credit_Override_Approves_And_Declines_With_LoadOut_Projection()
    {
        using var db = new SqliteTenantDatabase();
        SeedCreditA(db);
        SeedCreditB(db);
        var approvals = new ApprovalStore(db, () => FixedNow);
        var loadOuts = new LoadOutStore(db, () => FixedNow);

        var list = approvals.List();
        Assert.Equal(2, list.Pending);
        Assert.Equal(2, list.Held);
        Assert.Equal(0, list.Decided);
        Assert.Equal(2, list.Items.Count);
        var credit = list.Items.Single(item => item.Reference == "CR-0001");
        Assert.Equal("Credit override · Maame Serwaa Provisions", credit.Title);
        Assert.Equal("13 bags · 100.00 over the limit", credit.Detail);
        Assert.Equal("Yaw Mensah · 06:40", credit.AskedBy);
        Assert.Equal("pending", credit.State);
        Assert.Equal(15_600, credit.AmountMinor);
        Assert.Equal(20_000, credit.LimitMinor);
        Assert.Equal(10_000, credit.OverLimitMinor);
        Assert.All(list.Checks, check => Assert.True(check.Holds));

        var approved = approvals.DecideCredit(
            "CR-0001",
            new ApprovalCreditDecisionRequest { Outcome = "approve" },
            "Auntie Akos");
        Assert.Equal("AD-0001", approved.DecisionNo);
        Assert.Equal("credit_override", approved.Kind);
        Assert.Equal("approved", approved.Outcome);
        Assert.Equal("cash at the stop", approved.Effect);
        Assert.True(approved.OverrideUsed);
        Assert.Equal(20_000, approved.LimitMinor);
        Assert.Equal(5_600, approved.HeadroomMinor);
        Assert.Equal(10_000, approved.OverLimitMinor);
        Assert.All(approved.Checks, check => Assert.True(check.Holds));
        Assert.Contains(approved.Checks, check =>
            check.Label == "Check · 156.00 − 56.00 = 100.00 over limit"
            && check.Value == "100.00");
        Assert.Contains(approved.Checks, check =>
            check.Label == "Check · limit 200.00 unchanged"
            && check.Value == "200.00");

        var projected = loadOuts.Get("T-1201-A")!;
        Assert.Equal("ready", projected.Status);
        Assert.True(projected.Confirmable);
        Assert.Equal(0, projected.BlockedBags);
        Assert.Equal(0, projected.BlockedMinor);
        Assert.Equal(35, projected.CashBags);
        Assert.Equal(42_000, projected.CashMinor);
        Assert.Equal(20, projected.CreditBags);
        Assert.Equal(24_000, projected.CreditMinor);
        var maame = projected.Stops.Single(stop => stop.CustomerCode == "C-001");
        Assert.Equal("approved", maame.GateStatus);
        Assert.Equal(0, maame.BlockedBags);
        Assert.Equal(13, maame.CashBags);
        Assert.Equal(15_600, maame.CashMinor);
        Assert.Null(maame.PendingRequestNo);
        Assert.Equal("approved", projected.CreditRequests[0].Status);
        Assert.All(projected.Checks, check => Assert.True(check.Holds));
        var confirmed = loadOuts.Confirm("T-1201-A", "Yaw Mensah");
        Assert.Equal("loaded", confirmed.Status);
        var repeat = Assert.Throws<ConfigurationRefusalException>(() =>
            approvals.DecideCredit(
                "CR-0001",
                new ApprovalCreditDecisionRequest { Outcome = "decline", Reason = "late" },
                "Auntie Akos"));
        Assert.Equal(409, repeat.Status);
        Assert.Equal("Approval · already decided", repeat.State);

        var missingReason = Assert.Throws<ConfigurationRefusalException>(() =>
            approvals.DecideCredit(
                "CR-0002",
                new ApprovalCreditDecisionRequest { Outcome = "decline" },
                "Owner Two"));
        Assert.Equal(422, missingReason.Status);
        Assert.Equal("Approval · reason required", missingReason.State);
        var invalid = Assert.Throws<ConfigurationRefusalException>(() =>
            approvals.DecideCredit(
                "CR-0002",
                new ApprovalCreditDecisionRequest { Outcome = "maybe" },
                "Owner Two"));
        Assert.Equal(422, invalid.Status);
        Assert.Equal("Approval · outcome invalid", invalid.State);
        var self = Assert.Throws<ConfigurationRefusalException>(() =>
            approvals.DecideCredit(
                "CR-0002",
                new ApprovalCreditDecisionRequest { Outcome = "decline", Reason = "Unpaid invoice" },
                "Auntie Akos"));
        Assert.Equal(422, self.Status);
        Assert.Equal("Approval · self approval", self.State);

        var declined = approvals.DecideCredit(
            "CR-0002",
            new ApprovalCreditDecisionRequest { Outcome = "decline", Reason = "Unpaid invoice" },
            "Owner Two");
        Assert.Equal("AD-0002", declined.DecisionNo);
        Assert.Equal("declined", declined.Outcome);
        Assert.False(declined.OverrideUsed);
        Assert.Equal("Unpaid invoice", declined.Reason);
        Assert.Equal("cash at the stop", declined.Effect);
        Assert.Equal(1_000, declined.LimitMinor);
        Assert.Equal(1_000, declined.HeadroomMinor);
        Assert.Equal(200, declined.OverLimitMinor);
        var projectedB = loadOuts.Get("T-1201-B")!;
        Assert.Equal("ready", projectedB.Status);
        Assert.True(projectedB.Confirmable);
        Assert.Equal(0, projectedB.BlockedBags);
        Assert.Equal(10, projectedB.CashBags);
        Assert.Equal(12_000, projectedB.CashMinor);
        Assert.Equal("cash_at_stop", projectedB.Stops[0].GateStatus);
        Assert.Equal("declined", projectedB.CreditRequests[0].Status);
        var decisionGet = approvals.GetDecision("AD-0002");
        Assert.NotNull(decisionGet);
        Assert.Equal("Unpaid invoice", decisionGet!.Reason);
        Assert.Null(approvals.GetDecision("AD-9999"));
        Assert.ThrowsAny<Exception>(() =>
            db.Exec("UPDATE approval_decisions SET outcome = 'approved' WHERE decision_no = 'AD-0001'"));
        Assert.ThrowsAny<Exception>(() =>
            db.Exec("DELETE FROM approval_decisions WHERE decision_no = 'AD-0001'"));
    }

    [Fact]
    public void Variance_Resolution_Requires_Reason_Refuses_Self_And_Does_Not_Net()
    {
        using var db = new SqliteTenantDatabase();
        TenantMigrations.ApplyPending(db, () => FixedNow);
        SeedSettlementB(db, "T-1201-B", -8_500);
        SeedSettlementB(db, "T-1201-A", 0);
        var approvals = new ApprovalStore(db, () => FixedNow);
        var settlements = new SettlementStore(db, () => FixedNow);

        var list = approvals.List();
        var varianceItem = Assert.Single(list.Items);
        Assert.Equal("variance", varianceItem.Kind);
        Assert.Equal("T-1201-B", varianceItem.Reference);
        Assert.Equal("Variance · T-1201-B", varianceItem.Title);
        Assert.Equal("cash short against Kofi Ansah", varianceItem.Detail);
        Assert.Equal("Kofi Ansah · 18:05", varianceItem.AskedBy);
        Assert.Equal("pending", varianceItem.State);
        Assert.Equal(8_500, varianceItem.AmountMinor);
        Assert.Equal(-8_500, varianceItem.VarianceMinor);

        var zero = Assert.Throws<ConfigurationRefusalException>(() =>
            approvals.ResolveVariance(
                "T-1201-A",
                new VarianceResolutionRequest { Resolution = "charged", Reason = "not needed" },
                "Auntie Akos"));
        Assert.Equal(422, zero.Status);
        Assert.Equal("Variance · not required", zero.State);
        var missing = Assert.Throws<ConfigurationRefusalException>(() =>
            approvals.ResolveVariance(
                "T-1201-B",
                new VarianceResolutionRequest { Resolution = "charged" },
                "Auntie Akos"));
        Assert.Equal(422, missing.Status);
        Assert.Equal("Variance · reason required", missing.State);
        var invalid = Assert.Throws<ConfigurationRefusalException>(() =>
            approvals.ResolveVariance(
                "T-1201-B",
                new VarianceResolutionRequest { Resolution = "ignore", Reason = "x" },
                "Auntie Akos"));
        Assert.Equal(422, invalid.Status);
        Assert.Equal("Variance · resolution invalid", invalid.State);
        var self = Assert.Throws<ConfigurationRefusalException>(() =>
            approvals.ResolveVariance(
                "T-1201-B",
                new VarianceResolutionRequest { Resolution = "charged", Reason = "Charge the rider" },
                "Yaw Mensah"));
        Assert.Equal(422, self.Status);
        Assert.Equal("Approval · self approval", self.State);
        Assert.Equal("variance pending", settlements.Get("T-1201-B").Status);

        var resolved = approvals.ResolveVariance(
            "T-1201-B",
            new VarianceResolutionRequest
            {
                Resolution = "written off",
                Reason = "Owner accepts the loss",
                Note = "Agreed at the morning review",
            },
            "Auntie Akos");
        Assert.Equal("AD-0001", resolved.DecisionNo);
        Assert.Equal("variance", resolved.Kind);
        Assert.Equal("T-1201-B", resolved.Subject);
        Assert.Equal("written_off", resolved.Outcome);
        Assert.Equal("Written off", resolved.Effect);
        Assert.Equal("Owner accepts the loss", resolved.Reason);
        Assert.Equal("Agreed at the morning review", resolved.Note);
        Assert.Equal(-8_500, resolved.AmountMinor);
        Assert.False(resolved.OverrideUsed);
        Assert.Equal("written_off", resolved.Resolution);
        Assert.All(resolved.Checks, check => Assert.True(check.Holds));
        Assert.Contains(resolved.Checks, check =>
            check.Label == "Check · −85.00 variance unchanged"
            && check.Value == "−85.00");
        Assert.Contains(resolved.Checks, check =>
            check.Label == "Check · 2,555.00 accounted unchanged"
            && check.Value == "2,555.00");

        var after = settlements.Get("T-1201-B");
        Assert.Equal("variance approved", after.Status);
        Assert.Equal("approved", after.VarianceState);
        Assert.Equal("AD-0001", after.VarianceDecisionNo);
        Assert.Equal("written_off", after.Resolution);
        Assert.Equal("Owner accepts the loss", after.ResolutionReason);
        Assert.Equal("Auntie Akos", after.ApprovedBy);
        Assert.NotNull(after.ApprovedAt);
        Assert.Equal(-8_500, after.VarianceMinor);
        Assert.Equal(255_500, after.AccountedMinor);
        Assert.Equal(264_000, after.ValueLoadedMinor);
        var repeat = Assert.Throws<ConfigurationRefusalException>(() =>
            approvals.ResolveVariance(
                "T-1201-B",
                new VarianceResolutionRequest { Resolution = "resolved", Reason = "again" },
                "Auntie Akos"));
        Assert.Equal(409, repeat.Status);
        Assert.Equal("Variance · already resolved", repeat.State);
        var decision = approvals.GetDecision("AD-0001");
        Assert.NotNull(decision);
        Assert.Equal("Written off", decision!.Effect);
        Assert.Equal(-8_500, decision.AmountMinor);
        Assert.ThrowsAny<Exception>(() =>
            db.Exec("UPDATE approval_decisions SET outcome = 'resolved' WHERE decision_no = 'AD-0001'"));
    }
}
