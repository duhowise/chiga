using Chiga.Core;
using Xunit;

namespace Chiga.Tests;

public class CloseAuditTests
{
    private static readonly TimeSpan Zero = TimeSpan.Zero;

    [Fact]
    public void Day_Close_Identities_Accepted_Differences_Signatures_Reopen_And_Audit()
    {
        using var db = new SqliteTenantDatabase();
        var now = new DateTimeOffset(2026, 12, 1, 18, 40, 0, Zero);
        var fixture = new FixtureStore(db, "ashaiman", () => now);
        fixture.Load(FixtureJson());
        SeedAcceptedDifference(db, now);
        var close = new CloseStore(db, () => now);

        var report = close.GetDayClose("2026-12-01");
        Assert.Equal("2026-12-01", report.BusinessDate);
        Assert.Equal("1 December 2026", report.DateLabel);
        Assert.Equal("1 Dec – 1 Dec 2026", report.PeriodLabel);
        Assert.Equal("Documents as posted", report.Basis);
        Assert.Equal("balanced", report.Status);
        Assert.Equal("Balanced 18:40 · not yet closed", report.StatusLabel);
        Assert.Equal("Balanced", report.StatusBarLabel);
        Assert.True(report.IsBalanced);
        Assert.True(report.CanClose);
        Assert.Equal(1_000, report.Bags.LeftMinorOrQty);
        Assert.Equal(1_000, report.Bags.RightMinorOrQty);
        Assert.Equal(0, report.Bags.DifferenceMinorOrQty);
        Assert.Equal(5, report.Bags.Terms.Count);
        Assert.Equal(624_000, report.Money.LeftMinorOrQty);
        Assert.Equal(624_000, report.Money.RightMinorOrQty);
        Assert.Equal(0, report.Money.DifferenceMinorOrQty);
        // The money rows add up to the right-hand total: the 85.00 short is a
        // positive row, never a minus in front of a negative amount.
        var varianceRow = Assert.Single(report.Money.Terms,
            term => term.Name.StartsWith("Variance", StringComparison.Ordinal));
        Assert.Equal("Variance · short", varianceRow.Name);
        Assert.Equal("+", varianceRow.Operator);
        Assert.Equal(8_500, varianceRow.Value);
        Assert.Equal(624_000, report.Money.Terms.Sum(term =>
            term.Operator == "−" ? -term.Value : term.Value));
        Assert.Equal(424_340, report.Positions.InStockMinor);
        Assert.Equal(537_500, report.Positions.InCashMinor);
        Assert.Equal(24_000, report.Positions.InDebtMinor);
        Assert.Equal(24_000, report.DebtorsRowsTotalMinor);
        Assert.Equal("240.00 = 240.00", report.DebtorsTieLabel);
        Assert.True(report.DebtorsTieHolds);
        Assert.Empty(report.Blockers);
        Assert.Equal(2, report.Routes.Trips);
        Assert.Equal(2, report.Routes.Vehicles);
        Assert.Equal(19, report.Routes.StopsServed);
        Assert.Equal(475, report.Routes.BagsDelivered);
        Assert.Equal(2, report.TripsSettled);
        Assert.Equal(2, report.TripsTotal);
        Assert.Equal(1, report.CashAccountsCounted);
        Assert.Equal(1, report.CashAccountsTotal);
        Assert.Equal("18:45", report.LastCountedLabel);
        Assert.Equal(-100, report.AcceptedDifferenceMinor);
        var accepted = Assert.Single(report.AcceptedDifferences);
        Assert.Equal("MTN MoMo", accepted.AccountName);
        Assert.Equal(-100, accepted.DifferenceMinor);
        Assert.Equal("Auntie Akos", accepted.AcceptedBy);
        Assert.Equal("18:47", accepted.AcceptedAtLabel);
        Assert.Equal("Runs 2 · trips 2 · receipts 19 · invoices 2", report.DocumentsRead);
        Assert.Contains(report.Rows, row => row.Label == "Trips not settled" && row.Value == "none");
        Assert.Contains(report.Rows, row => row.Label == "Cash box counted" && row.Value == "1 of 1 · 18:45");
        Assert.Contains(report.Rows, row => row.Label == "Counted differences · accepted"
            && row.Value == "−1.00 · Auntie Akos");

        now = new DateTimeOffset(2026, 12, 1, 18, 52, 0, Zero);
        var closed = close.CloseDay("2026-12-01", "Auntie Akos");
        Assert.Equal("closed", closed.Status);
        Assert.Equal("Closed 18:52 · period locked", closed.StatusLabel);
        Assert.Equal("Closed · locked", closed.StatusBarLabel);
        Assert.False(closed.CanClose);
        Assert.Equal("Auntie Akos", closed.ClosedBy);
        Assert.Equal("18:52", closed.ClosedAtLabel);
        Assert.Equal(1, closed.Attempt);

        var proof = close.GetDayProof("2026-12-01");
        Assert.Equal("1 Dec – 1 Dec 2026", proof.PeriodLabel);
        Assert.Equal("v2", proof.MappingVersion);
        Assert.Equal("Runs 2 · trips 2 · receipts 19 · invoices 2", proof.DocumentsRead);
        Assert.Equal(2, proof.RunsCount);
        Assert.Equal(2, proof.TripsCount);
        Assert.Equal(19, proof.ReceiptsCount);
        Assert.Equal(2, proof.InvoicesCount);
        Assert.Equal(1, proof.Attempt);
        Assert.Equal(2, proof.Checks.Count);
        Assert.All(proof.Checks, check => Assert.True(check.Balanced, check.Label));
        Assert.Contains(proof.Rows, row => row.Label == "Closed by" && row.Value == "Auntie Akos 18:52");
        Assert.Equal("Auntie Akos 18:52", proof.ClosedByLabel);

        var duplicate = Assert.Throws<ConfigurationRefusalException>(() =>
            close.CloseDay("2026-12-01", "Auntie Akos"));
        Assert.Equal(409, duplicate.Status);
        Assert.Equal("Day close · already closed", duplicate.State);

        var prepared = close.PrepareReportSignature("day_close_pack", "2026-12-01", null, "Comfort Boateng");
        Assert.Equal("prepared", prepared.Status);
        Assert.Equal("Comfort Boateng", prepared.Prepared!.Actor);
        var sameActor = Assert.Throws<ConfigurationRefusalException>(() =>
            close.ApproveReportSignature("day_close_pack", "2026-12-01", null, "Comfort Boateng"));
        Assert.Equal(409, sameActor.Status);
        Assert.Equal("Report signature · same actor", sameActor.State);
        var approved = close.ApproveReportSignature("day_close_pack", "2026-12-01", null, "Auntie Akos");
        Assert.True(approved.SignedOff);
        Assert.Equal("Auntie Akos", approved.Approved!.Actor);
        var signatureLink = close.GetReportSignatures("day_close_pack", "2026-12-01", null);
        Assert.Equal(1, signatureLink.Revision);
        Assert.True(signatureLink.SignedOff);

        var audit = close.GetAuditTrail("2026-12-01", "2026-12-01");
        Assert.NotNull(audit.Proof);
        Assert.Equal("1 Dec – 1 Dec 2026", audit.Proof!.PeriodLabel);
        Assert.Contains(audit.Rows, row => row.Object == "Day close 2026-12-01"
            && row.Action == "Closed" && row.Actor == "Auntie Akos");
        Assert.Contains(audit.Rows, row => row.Object.StartsWith("Sale invoice INV-0891", StringComparison.Ordinal));
        Assert.Contains(audit.Rows, row => row.Object == "Settlement T-1201-B" && row.Action == "Settled");

        Assert.ThrowsAny<Exception>(() => db.Exec(
            "UPDATE audit_trail SET action = 'rewritten' WHERE id = 1"));
        Assert.ThrowsAny<Exception>(() => db.Exec("DELETE FROM audit_trail WHERE id = 1"));
        Assert.ThrowsAny<Exception>(() => db.Exec(
            "UPDATE day_close_attempts SET bags_difference = 1 WHERE attempt = 1"));
        Assert.ThrowsAny<Exception>(() => db.Exec("DELETE FROM day_close_attempts WHERE attempt = 1"));
        Assert.ThrowsAny<Exception>(() => db.Exec(
            "UPDATE report_signatures SET actor = 'rewritten' WHERE signature_no = 'SIG-0001'"));
        Assert.ThrowsAny<Exception>(() => db.Exec(
            "DELETE FROM report_signatures WHERE signature_no = 'SIG-0001'"));

        var noReason = Assert.Throws<ConfigurationRefusalException>(() =>
            close.ReopenDay("2026-12-01", "   ", "Auntie Akos"));
        Assert.Equal(422, noReason.Status);
        Assert.Equal("Day close · reason required", noReason.State);

        var reopened = close.ReopenDay("2026-12-01", "Cash count corrected", "Auntie Akos");
        Assert.Equal("balanced", reopened.Status);
        Assert.Equal("Auntie Akos", reopened.ReopenedBy);
        Assert.Equal("Cash count corrected", reopened.ReopenReason);
        Assert.Single(reopened.Reopens);
        Assert.Null(reopened.ClosedBy);
        Assert.True(reopened.CanClose);

        Assert.ThrowsAny<Exception>(() => db.Exec(
            "UPDATE day_close_reopens SET reason = 'rewritten' WHERE id = 1"));
        Assert.ThrowsAny<Exception>(() => db.Exec("DELETE FROM day_close_reopens WHERE id = 1"));

        now = new DateTimeOffset(2026, 12, 1, 18, 58, 0, Zero);
        var reclosed = close.CloseDay("2026-12-01", "Auntie Akos");
        Assert.Equal(2, reclosed.Attempt);
        Assert.Equal("Closed 18:58 · period locked", reclosed.StatusLabel);
        var secondProof = close.GetDayProof("2026-12-01");
        Assert.Equal(2, secondProof.Attempt);
        Assert.Equal("Bags · attempt 2", secondProof.Checks[0].Label);
        Assert.Single(secondProof.Reopens);
        Assert.Contains(close.ListDayCloses().Items, item => item.BusinessDate == "2026-12-01");
    }

    [Fact]
    public void Open_Trip_Blocks_Close_Refuses_And_Writes_No_Frozen_Day()
    {
        using var db = new SqliteTenantDatabase();
        var now = new DateTimeOffset(2026, 12, 1, 18, 40, 0, Zero);
        new FixtureStore(db, "ashaiman", () => now).Load(FixtureJson());
        db.Exec("UPDATE fixture_trips SET settled_at = '' WHERE trip_no = 'T-1201-A'");
        var close = new CloseStore(db, () => now);

        var report = close.GetDayClose("2026-12-01");
        Assert.Equal("blocked", report.Status);
        Assert.Equal("Blocked 18:40 · T-1201-A open", report.StatusLabel);
        Assert.Equal("Blocked · T-1201-A open", report.StatusBarLabel);
        Assert.False(report.CanClose);
        Assert.Equal(1, report.TripsSettled);
        Assert.Equal(2, report.TripsTotal);
        var blocker = Assert.Single(report.Blockers, row => row.Code == "trips_not_settled");
        Assert.Equal("Trips not settled", blocker.Label);
        Assert.Contains("T-1201-A", blocker.Detail);
        Assert.Contains(report.Rows, row => row.Code == "trips_not_settled"
            && !row.Clear && row.Value == "T-1201-A");

        var refused = Assert.Throws<ConfigurationRefusalException>(() =>
            close.CloseDay("2026-12-01", "Auntie Akos"));
        Assert.Equal(409, refused.Status);
        Assert.Equal("Day close · blocked", refused.State);
        Assert.Equal(0, db.Exec("SELECT COUNT(*) AS count FROM day_closes").Rows[0].GetInt64("count"));
        Assert.Equal(0, db.Exec("SELECT COUNT(*) AS count FROM day_close_attempts").Rows[0].GetInt64("count"));
    }

    [Fact]
    public void Period_Snapshot_Reopen_And_Restore_Audit()
    {
        using var db = new SqliteTenantDatabase();
        var now = new DateTimeOffset(2026, 12, 1, 19, 0, 0, Zero);
        new FixtureStore(db, "ashaiman", () => now).Load(FixtureJson());
        var close = new CloseStore(db, () => now);
        close.CloseDay("2026-12-01", "Auntie Akos");
        for (var day = 2; day <= 31; day++)
        {
            close.CloseDay($"2026-12-{day:D2}", "Auntie Akos");
        }
        new TaxReturnStore(db, () => now).FileReturn(new TaxFilingRequest
        {
            Period = "2026-12",
            Note = "December return checked",
        }, "Comfort Boateng");

        var period = close.GetPeriodClose("2026-12");
        Assert.Equal("2026-12", period.PeriodKey);
        Assert.Equal("December 2026", period.MonthLabel);
        Assert.Equal("1 Dec – 31 Dec 2026", period.PeriodLabel);
        Assert.Equal(31, period.DaysClosed);
        Assert.Equal(31, period.DaysInMonth);
        Assert.Equal(0, period.DaysRemaining);
        Assert.Equal(2, period.TripsSettled);
        Assert.Equal(2, period.TripsTotal);
        Assert.Equal(1, period.ReturnsFiled);
        Assert.Equal(1, period.ReturnsTotal);
        Assert.All(period.Blockers, row => Assert.True(row.Clear, row.Label));
        Assert.True(period.CanClose);
        Assert.Equal("ready", period.Status);

        var closed = close.ClosePeriod("2026-12", "Auntie Akos");
        Assert.Equal("closed", closed.Status);
        Assert.Equal("Auntie Akos", closed.ClosedBy);
        Assert.Equal("v2", closed.MappingVersion);
        Assert.Equal(closed.DebitMinor, closed.CreditMinor);
        Assert.Equal(0, closed.DifferenceMinor);
        Assert.Equal(24_000, closed.ReceivablesMinor);
        Assert.Equal(1, closed.Revision);
        Assert.NotEmpty(closed.Documents);
        Assert.Empty(closed.Reopens);
        Assert.Single(close.ListPeriods().Items);

        var duplicate = Assert.Throws<ConfigurationRefusalException>(() =>
            close.ClosePeriod("2026-12", "Auntie Akos"));
        Assert.Equal(409, duplicate.Status);
        Assert.Equal("Period close · already closed", duplicate.State);

        var noReason = Assert.Throws<ConfigurationRefusalException>(() =>
            close.ReopenPeriod("2026-12", "", "Auntie Akos"));
        Assert.Equal(422, noReason.Status);
        Assert.Equal("Period close · reason required", noReason.State);

        var reopened = close.ReopenPeriod("2026-12", "Late supplier bill correction", "Auntie Akos");
        Assert.Equal("reopened", reopened.Status);
        Assert.Equal("Auntie Akos", reopened.ReopenedBy);
        Assert.Equal("Late supplier bill correction", reopened.ReopenReason);
        Assert.Single(reopened.Reopens);

        Assert.ThrowsAny<Exception>(() => db.Exec(
            "UPDATE period_reopens SET reason = 'rewritten' WHERE id = 1"));
        Assert.ThrowsAny<Exception>(() => db.Exec("DELETE FROM period_reopens WHERE id = 1"));

        var reclosed = close.ClosePeriod("2026-12", "Auntie Akos");
        Assert.Equal("closed", reclosed.Status);
        Assert.Equal(2, reclosed.Revision);
        Assert.Single(reclosed.Reopens);
        Assert.Equal("Late supplier bill correction", reclosed.Reopens[0].Reason);

        var tenant = new TenantStore(db, "ashaiman", () => now);
        var snapshot = tenant.ExportSnapshot();
        Assert.NotNull(snapshot.AuditTrail);
        var snapshotAuditCount = snapshot.AuditTrail!.Count;
        Assert.True(snapshotAuditCount > 0);
        new AuditTrailStore(db, () => now).Append(
            "Auntie Akos", "Audit probe", "Restored", "after backup", "AUDIT-PROBE", "probe");
        Assert.True(db.Exec("SELECT COUNT(*) AS count FROM audit_trail").Rows[0].GetInt64("count")
            > snapshotAuditCount);
        tenant.RestoreSnapshot(snapshot, "tenants/ashaiman/backup.json");
        Assert.Equal(snapshotAuditCount, db.Exec("SELECT COUNT(*) AS count FROM audit_trail")
            .Rows[0].GetInt64("count"));
        Assert.Equal(0, db.Exec(
            "SELECT COUNT(*) AS count FROM audit_trail WHERE document = 'AUDIT-PROBE'")
            .Rows[0].GetInt64("count"));
        Assert.ThrowsAny<Exception>(() => db.Exec("DELETE FROM audit_trail WHERE id = 1"));
    }

    private static void SeedAcceptedDifference(SqliteTenantDatabase db, DateTimeOffset now)
    {
        var at = now.ToString("O");
        db.Exec(
            "INSERT INTO money_accounts(code, name, kind, msisdn, float_target_minor, currency, created_at) " +
            "VALUES ('MTN-02', 'MTN MoMo', 'momo', NULL, 0, 'GHS', ?)", at);
        db.Exec(
            "INSERT INTO money_reconciliations(" +
            "reconciliation_no, account_code, account_name, account_kind, period_start, period_end, " +
            "opening_minor, in_minor, out_minor, closing_minor, line_count, counted_minor, " +
            "statement_closing_minor, device_closing_minor, observed_minor, difference_minor, " +
            "statement_ref, note, counted_by, counted_at, created_by, created_at) " +
            "VALUES ('RC-9001', 'MTN-02', 'MTN MoMo', 'momo', '2026-12-01', '2026-12-01', 0, 60000, 0, " +
            "60000, 1, 59900, NULL, NULL, 59900, -100, NULL, 'Notes short at the counter', " +
            "'Comfort Boateng', '2026-12-01T18:46:00+00:00', 'Comfort Boateng', ?)", at);
        db.Exec(
            "INSERT INTO money_reconciliation_locks(reconciliation_no, locked_by, locked_at, created_at) " +
            "VALUES ('RC-9001', 'Comfort Boateng', '2026-12-01T18:46:00+00:00', ?)", at);
        db.Exec(
            "INSERT INTO money_reconciliation_acceptances(reconciliation_no, reason, accepted_by, accepted_at, created_at) " +
            "VALUES ('RC-9001', 'Notes short at the counter', 'Auntie Akos', " +
            "'2026-12-01T18:47:00+00:00', ?)", at);
    }

    private static string FixtureJson() => File.ReadAllText(FindFixture());

    private static string FindFixture()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            var candidate = Path.Combine(
                dir.FullName, "docs", "product", "fixtures", "ashaiman-tuesday.json");
            if (File.Exists(candidate))
            {
                return candidate;
            }
            dir = dir.Parent;
        }
        throw new FileNotFoundException("docs/product/fixtures/ashaiman-tuesday.json not found");
    }
}
