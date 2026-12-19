using Chiga.Core;
using Xunit;

namespace Chiga.Tests;

public class StatementImportTests
{
    private static readonly DateTimeOffset FixedNow = new(2026, 12, 12, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Import_Dedupes_Queues_And_Posts_Only_Explicitly_Accepted_Lines()
    {
        using var db = new SqliteTenantDatabase();
        var now = FixedNow;
        TenantMigrations.ApplyPending(db, () => now);
        new OpeningBalanceStore(db, () => now).PostCash(new OpeningCashRequest
        {
            BusinessDate = "2026-12-01",
            AccountCode = "CASH-01",
            AccountName = "Cash box",
            AccountKind = "Cash",
            AmountMinor = 100_000,
            Currency = "GHS",
            Evidence = "opening count",
        }, "owner");
        var cashBook = new CashBookStore(db, () => now);
        var existing = cashBook.PostMovement(new MoneyMovementPostRequest
        {
            AccountCode = "CASH-01",
            Reason = "Bank charges",
            Direction = "Out",
            BusinessDate = "2026-12-10",
            AmountMinor = 5_000,
        }, "owner");

        var imports = new StatementImportStore(db, () => now);
        var request = new StatementImportRequest
        {
            AccountCode = "CASH-01",
            SourceName = "GCB statement",
            StatementRef = "ST-12",
            Lines = new List<StatementImportLineRequest>
            {
                new()
                {
                    LineNo = 1,
                    ValueDate = "2026-12-10",
                    Narration = "Bank charges",
                    Payee = "GCB",
                    AmountMinor = 5_000,
                    Direction = "out",
                    Reference = "ST-12-1",
                },
                new()
                {
                    LineNo = 2,
                    ValueDate = "2026-12-11",
                    Narration = "Diesel for generator",
                    Payee = "GOIL",
                    AmountMinor = 2_000,
                    Direction = "out",
                    Reference = "ST-12-2",
                },
            },
        };
        var batch = imports.Import(request, "owner");
        Assert.Equal("STMT-0001", batch.BatchNo);
        Assert.Equal(2, batch.AddedCount);
        Assert.Equal(0, batch.DuplicateCount);
        Assert.Equal(1, batch.MatchedCount);
        Assert.Equal(1, batch.UnmatchedCount);
        Assert.Equal(2, batch.Lines.Count);
        var matched = batch.Lines.Single(line => line.LineNo == 1);
        Assert.Equal("matched", matched.State);
        Assert.Equal(existing.MovementNo, matched.MatchedMovementNo);
        var unmatched = batch.Lines.Single(line => line.LineNo == 2);
        Assert.Equal("unmatched", unmatched.State);
        Assert.Equal("Diesel for generator", unmatched.Narration);
        Assert.Equal("GOIL", unmatched.Payee);
        Assert.Null(unmatched.PostedMovementNo);

        var again = imports.Import(request, "owner");
        Assert.Equal(0, again.AddedCount);
        Assert.Equal(2, again.DuplicateCount);
        Assert.Equal(1, imports.ListBatches().Count);
        Assert.Equal(2, imports.ListBatches().LineCount);
        Assert.Equal(2, db.Exec("SELECT COUNT(*) AS n FROM money_movements").Rows[0].GetInt64("n"));

        var acceptedMatch = imports.AcceptLine("STMT-0001", 1, "owner");
        var acceptedMatched = acceptedMatch.Lines.Single(line => line.LineNo == 1);
        Assert.Equal("accepted", acceptedMatched.State);
        Assert.Equal(existing.MovementNo, acceptedMatched.PostedMovementNo);
        Assert.Equal(2, db.Exec("SELECT COUNT(*) AS n FROM money_movements").Rows[0].GetInt64("n"));
        var repeatMatch = Assert.Throws<ConfigurationRefusalException>(() =>
            imports.AcceptLine("STMT-0001", 1, "owner"));
        Assert.Equal(409, repeatMatch.Status);
        Assert.Equal("Statement import · already accepted", repeatMatch.State);

        var acceptedUnmatched = imports.AcceptLine("STMT-0001", 2, "owner");
        var posted = acceptedUnmatched.Lines.Single(line => line.LineNo == 2);
        Assert.Equal("accepted", posted.State);
        Assert.Equal("SI-0002", posted.PostedMovementNo);
        Assert.Equal(3, db.Exec("SELECT COUNT(*) AS n FROM money_movements").Rows[0].GetInt64("n"));
        var movement = db.Exec(
            "SELECT kind, reason, counterparty, note, source_type, source_ref " +
            "FROM money_movements WHERE movement_no = 'SI-0002'").Rows.Single();
        Assert.Equal("statement_import", movement.GetString("kind"));
        Assert.Equal("Diesel for generator", movement.GetString("reason"));
        Assert.Equal("GOIL", movement.GetString("counterparty"));
        Assert.Contains("GCB statement", movement.GetString("note"));
        Assert.Contains("STMT-0001", movement.GetString("note"));
        Assert.Contains("line 2", movement.GetString("note"));
        Assert.Equal("statement_import", movement.GetString("source_type"));
        Assert.Equal("STMT-0001:2", movement.GetString("source_ref"));
        Assert.Equal("Diesel for generator", imports.GetBatch("stmt-0001")!.Lines
            .Single(line => line.LineNo == 2).Narration);
        Assert.Equal(93_000, cashBook.GetCashBook("2026-12-12").Totals.ClosingMinor);

        var trial = new ReportingStore(db, () => now).GetTrialBalance("2026-12-12", null);
        Assert.Equal(0, trial.DifferenceMinor);
        Assert.Equal(93_000, trial.Rows.Single(row => row.Code == "11" + "00").ClosingMinor);
        Assert.Equal(5_000, trial.Rows.Single(row => row.Code == "53" + "50").ClosingMinor);
        Assert.Equal(2_000, trial.Rows.Single(row => row.Code == "53" + "60").ClosingMinor);
        var statements = new ReportingStore(db, () => now).GetStatements("2026-12-12", null);
        Assert.Equal(-7_000, statements.NetMinor);
        Assert.True(statements.BalanceSheetBalanced);
        Assert.True(statements.CashFlowBalanced);

        var rejectedBatch = imports.Import(new StatementImportRequest
        {
            AccountCode = "CASH-01",
            SourceName = "GCB statement",
            StatementRef = "ST-12b",
            Lines = new List<StatementImportLineRequest>
            {
                new()
                {
                    LineNo = 1,
                    ValueDate = "2026-12-12",
                    Narration = "Unknown transfer",
                    Payee = "Unknown",
                    AmountMinor = 1_000,
                    Direction = "out",
                },
            },
        }, "owner");
        var rejected = imports.RejectLine(
            rejectedBatch.BatchNo, 1,
            new StatementImportLineActionRequest { Reason = "Not ours" },
            "owner");
        Assert.Equal("rejected", rejected.Lines.Single().State);
        Assert.Equal("Not ours", rejected.Lines.Single().RejectReason);
        var acceptRejected = Assert.Throws<ConfigurationRefusalException>(() =>
            imports.AcceptLine(rejectedBatch.BatchNo, 1, "owner"));
        Assert.Equal(409, acceptRejected.Status);
        Assert.Equal("Statement import · already rejected", acceptRejected.State);
        Assert.Equal(3, db.Exec("SELECT COUNT(*) AS n FROM money_movements").Rows[0].GetInt64("n"));
    }
}
