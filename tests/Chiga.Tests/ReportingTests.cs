using System.Text;
using System.Text.RegularExpressions;
using Chiga.Core;
using Xunit;

namespace Chiga.Tests;

public class ReportingTests
{
    private static readonly TimeSpan Zero = TimeSpan.Zero;

    [Fact]
    public void Owner_View_Ledger_Trial_Balance_And_Statements_Tie_On_The_Fixture_Day()
    {
        using var db = new SqliteTenantDatabase();
        var now = new DateTimeOffset(2026, 12, 1, 18, 40, 0, Zero);
        new FixtureStore(db, "ashaiman", () => now).Load(FixtureJson());
        var store = new ReportingStore(db, () => now);

        var owner = store.GetOwnerOverview("2026-12-01");
        Assert.Equal("Ashaiman Pure Water · Tuesday 1 December 2026", owner.Subtitle);
        Assert.Equal("Bags and money check out", owner.BannerTitle);
        Assert.Equal("1 Dec 2026 · checked 18:40 · ready to close", owner.BannerDetail);
        Assert.True(owner.IdentitiesBalance);
        Assert.True(owner.ReadyToClose);
        Assert.Equal(3, owner.Positions.Count);
        Assert.Equal(424_340, owner.Positions.Single(row => row.Key == "stock").ValueMinor);
        Assert.Equal(537_500, owner.Positions.Single(row => row.Key == "cash").ValueMinor);
        Assert.Equal(24_000, owner.Positions.Single(row => row.Key == "debt").ValueMinor);
        Assert.Equal("30 bags at 5.60 + 473 bags at 5.80 + 18.5 kg film at 72.00",
            owner.Positions.Single(row => row.Key == "stock").Detail);
        Assert.Equal("Cash 3,880.00 · MTN MoMo 1,495.00",
            owner.Positions.Single(row => row.Key == "cash").Detail);
        Assert.Equal("2 customers · oldest due 8 Dec 2026",
            owner.Positions.Single(row => row.Key == "debt").Detail);
        Assert.Equal(1_000, owner.Production.Produced);
        Assert.Equal(22, owner.Production.Rejected);
        Assert.Equal(978, owner.Production.GoodBags);
        Assert.Equal(570, owner.Production.BlendedCostPerGoodBagMinor);
        Assert.Equal("Cost per good bag · blended 5.70 reporting only", owner.Production.BlendedLabel);
        Assert.Equal(570_000, owner.MoneyIn.RevenueMinor);
        Assert.Equal(266_320, owner.MoneyIn.CogsMinor);
        Assert.Equal(303_680, owner.MoneyIn.GrossMinor);
        Assert.Equal(295_180, owner.MoneyIn.NetMinor);
        Assert.All(owner.Blockers, blocker => Assert.True(blocker.Clear));
        Assert.Equal(
            "6,240.00 = 3,880.00 + 1,495.00 + 240.00 + 540.00 + 85.00 short · difference 0.00",
            owner.MoneyIdentityLabel);

        var trial = store.GetTrialBalance("2026-12-01", null);
        Assert.Equal(9, trial.AccountCount);
        Assert.Equal(9, trial.Rows.Count);
        Assert.Equal(1_260_660, trial.TotalDebitsMinor);
        Assert.Equal(1_260_660, trial.TotalCreditsMinor);
        Assert.Equal(0, trial.DifferenceMinor);
        Assert.Equal("Balanced", trial.StatusLabel);
        Assert.Equal("v3", trial.MappingVersion);
        Assert.Equal(7, trial.Mapping.Count);
        Assert.Equal(388_000, Balance(trial, "11" + "00"));
        Assert.Equal(149_500, Balance(trial, "11" + "10"));
        Assert.Equal(24_000, Balance(trial, "12" + "00"));
        Assert.Equal(291_140, Balance(trial, "13" + "00"));
        Assert.Equal(133_200, Balance(trial, "13" + "10"));
        Assert.Equal(-690_660, Balance(trial, "21" + "00"));
        Assert.Equal(-570_000, Balance(trial, "40" + "00"));
        Assert.Equal(266_320, Balance(trial, "50" + "00"));
        Assert.Equal(8_500, Balance(trial, "51" + "00"));
        Assert.DoesNotContain(trial.Rows, row => row.Code == "21" + "50");
        Assert.EndsWith("not yet billed",
            trial.Mapping.Single(rule => rule.Name == "Bill received").Debit);
        Assert.Contains(trial.Checks, check =>
            check.Label == "Revenue · from sale documents" && check.Value == "5,700.00" && check.Holds);
        Assert.Contains(trial.Checks, check =>
            check.Label == "Payables · bills less payouts" && check.Value == "6,906.60" && check.Holds);
        Assert.Contains(trial.Checks, check =>
            check.Label == "Receivables · control account" && check.Value == "240.00" && check.Holds);
        Assert.Contains(trial.Checks, check =>
            check.Label == "Mapping" && check.Value == "unproven" && check.Tone == "warning");

        var ledger = store.GetLedgerAccount("12" + "00", "2026-12-01", "2026-12-01");
        Assert.Equal(2, ledger.Rows.Count);
        Assert.Equal(2, ledger.PartyCount);
        Assert.Equal("All 2", ledger.PartyLabel);
        Assert.Equal(0, ledger.OpeningMinor);
        Assert.Equal(24_000, ledger.DebitsMinor);
        Assert.Equal(0, ledger.CreditsMinor);
        Assert.Equal(24_000, ledger.ClosingMinor);
        Assert.Equal("INV-0891", ledger.Rows[0].Document);
        Assert.Equal("Maame Serwaa Provisions", ledger.Rows[0].Party);
        Assert.Equal("8 Dec 2026", ledger.Rows[0].DueLabel);
        Assert.Equal(14_400, ledger.Rows[0].DebitMinor);
        Assert.Equal(14_400, ledger.Rows[0].BalanceMinor);
        Assert.Equal("INV-0892", ledger.Rows[1].Document);
        Assert.Equal(24_000, ledger.Rows[1].BalanceMinor);
        Assert.Contains(ledger.Controls, check =>
            check.Label == "Sum of open items" && check.Value == "240.00" && check.Holds);
        Assert.Contains(ledger.Controls, check =>
            check.Label == "Aging · oldest open" && check.Value == "7 days");
        Assert.Equal("asset · control", ledger.TypeLabel);
        Assert.Equal("— no movement · 0.00 moved nothing", ledger.EmptyNote);

        var statements = store.GetStatements("2026-12-01", null);
        Assert.Equal(570_000, statements.SalesMinor);
        Assert.Equal(266_320, statements.CogsMinor);
        Assert.Equal(303_680, statements.GrossMinor);
        Assert.Equal(-8_500, statements.RiderVarianceMinor);
        Assert.Equal(295_180, statements.NetMinor);
        Assert.Equal("Cost of bags sold · 459 × 5.60 + 16 × 5.80 = 2,663.20",
            statements.CostOfBagsSoldCheck);
        Assert.Equal(985_840, statements.TotalAssetsMinor);
        Assert.Equal(985_840, statements.TotalLiabilitiesEquityMinor);
        Assert.Equal(0, statements.BalanceSheetDifferenceMinor);
        Assert.True(statements.BalanceSheetBalanced);
        Assert.Equal(0, statements.CashOpeningMinor);
        Assert.Equal(537_500, statements.CashReceiptsMinor);
        Assert.Equal(0, statements.CashPayoutsMinor);
        Assert.Equal(537_500, statements.CashClosingMinor);
        Assert.Equal(0, statements.CashFlowDifferenceMinor);
        Assert.Equal("No payout posted", statements.CashFlowNote);
        Assert.Contains(statements.CashFlowLines, line =>
            line.Label == "Investing" && line.AmountLabel == "0.00");
        Assert.Contains(statements.CashFlowLines, line =>
            line.Label == "Financing" && line.AmountLabel == "0.00");
        Assert.All(statements.Checks, check => Assert.True(check.Balanced, check.Section));
        Assert.Equal("unclosed period", statements.PeriodStatus);

        var catalogue = store.GetCatalogue("2026-12-01");
        Assert.Equal(6, catalogue.Count);
        Assert.Equal("Reports · 1 December 2026", catalogue.Title);
        Assert.Equal("6 report documents", catalogue.Chip);
        Assert.Equal(new[] { "customer_statement", "day_close_pack", "trial_balance", "profit_and_loss", "balance_sheet", "cash_flow" },
            catalogue.Reports.Select(row => row.Kind));
        Assert.Contains("Maame Serwaa Provisions", catalogue.Customers);
        Assert.Equal("pdf", catalogue.Reports[0].DefaultFormat);
    }

    [Fact]
    public void Report_Documents_Render_Html_Csv_And_Pdf_From_The_Same_Model()
    {
        using var db = new SqliteTenantDatabase();
        var now = new DateTimeOffset(2026, 12, 1, 18, 40, 0, Zero);
        new FixtureStore(db, "ashaiman", () => now).Load(FixtureJson());
        var store = new ReportingStore(db, () => now);
        var close = new CloseStore(db, () => now);
        close.CloseDay("2026-12-01", "Auntie Akos");
        close.PrepareReportSignature("day_close_pack", "2026-12-01", null, "Comfort Boateng");
        close.ApproveReportSignature("day_close_pack", "2026-12-01", null, "Auntie Akos");

        var pack = store.GetDayClosePackDocument("2026-12-01");
        Assert.Equal("day_close_pack", pack.Kind);
        Assert.Equal("Closed", pack.Status);
        Assert.Equal("Closed", pack.BannerLabel);
        Assert.Contains("period locked", pack.BannerText);
        var signOff = pack.SignOff.ToDictionary(item => item.Label, item => item.Value);
        Assert.Equal("Auntie Akos", signOff["Closed by"]);
        Assert.Equal("Comfort Boateng", signOff["Prepared by"]);
        Assert.Equal("Auntie Akos", signOff["Approved by"]);
        Assert.Contains(pack.Sections, section =>
            section.Title == "Money · GH¢" && section.Totals!.Contains("6,155.00"));
        Assert.Contains(pack.Sections, section =>
            section.Title == "Money · GH¢"
            && section.FooterNote == "Variance · 85.00 short · Value loaded out 6,240.00");
        Assert.Contains(pack.Sections, section =>
            section.Title == "Bags · this day" && section.Rows.Any(row => row.Cells[0] == "Sold to customers"));
        var packParity = Parity(pack);
        Assert.Contains("6,155.00", packParity.PdfText);
        Assert.Contains("12,606.60", Parity(store.GetTrialBalanceDocument(null, "2026-12")).PdfText);

        var statement = store.GetCustomerStatementDocument("C-001", "2026-12-01", "2026-12-13", "Comfort Boateng");
        Assert.Equal("customer_statement", statement.Kind);
        Assert.Contains(statement.Sections, section =>
            section.Title == "Invoices" && section.Rows.Count == 1
            && section.Rows[0].Cells[0] == "INV-0891");
        var namedStatement = store.GetCustomerStatementDocument(
            "Maame Serwaa Provisions", "2026-12-01", "2026-12-13", "Comfort Boateng");
        Assert.Equal(statement.FileName, namedStatement.FileName);
        Assert.Contains(namedStatement.Sections, section =>
            section.Title == "Account" && section.Rows.Any(row =>
                row.Cells.Count == 2 && row.Cells[0] == "Code" && row.Cells[1] == "C-001"));

        var trial = store.GetTrialBalanceDocument(null, "2026-12");
        Assert.Equal("trial_balance", trial.Kind);
        Assert.Equal("December 2026", trial.Subject);
        Assert.Equal("Balanced", trial.Status);
        Assert.Contains(trial.Sections, section =>
            section.Title == "Accounts" && section.Totals!.Contains("12,606.60"));
        var trialParity = Parity(trial);
        Assert.Contains("12,606.60", trialParity.PdfText);
        Assert.Contains("Difference", trialParity.PdfText);
    }

    [Fact]
    public void Report_Documents_Preserve_Template_Formatting_In_Html_And_Pdf()
    {
        using var db = new SqliteTenantDatabase();
        var now = new DateTimeOffset(2026, 12, 1, 18, 40, 0, Zero);
        new FixtureStore(db, "ashaiman", () => now).Load(FixtureJson());
        var store = new ReportingStore(db, () => now);
        var statement = store.GetCustomerStatementDocument("C-001", "2026-12-01", "2026-12-01", "Auntie Akos");

        var html = ReportDocumentRenderer.RenderHtml(statement);
        Assert.Contains("<header class=\"head\">", html);
        Assert.Contains("<div class=\"meta\">", html);
        Assert.Contains("<td class=\"num\">144.00</td>", html);
        Assert.Contains("<div class=\"signoff-card\">", html);
        Assert.Contains("@page{size:A4", html);
        Assert.Contains("<table>", html);

        var pdf = ReportDocumentRenderer.RenderPdf(statement);
        Assert.Equal("%PDF-1.4", Encoding.ASCII.GetString(pdf, 0, 8));
        var raw = Encoding.Latin1.GetString(pdf);
        Assert.Contains("/BaseFont /Helvetica-Bold", raw);
        Assert.Contains(" re f", raw);
        var text = PdfText(pdf);
        Assert.Contains("STATEMENT OF ACCOUNT", text);
        Assert.Contains("Period", text);
        Assert.Contains("Documents as posted", text);
        Assert.Contains("Prepared by", text);
        Assert.Contains("Auntie Akos · 1 Dec 2026", text);
    }

    [Fact]
    public void Payout_Keeps_The_Derived_Trial_Balance_Tied_And_Removes_Cash_And_Payables()
    {
        using var db = new SqliteTenantDatabase();
        var now = new DateTimeOffset(2026, 12, 2, 10, 0, 0, Zero);
        new FixtureStore(db, "ashaiman", () => now).Load(FixtureJson());
        new PayablesStore(db, () => now).PostPayout(new PayoutPostRequest
        {
            BillDocNo = "FB-8841",
            AccountCode = "cash",
            BusinessDate = "2026-12-02",
            Reference = "PV-0007",
            VoucherNo = "PV-0007",
        }, "Comfort Boateng");
        var store = new ReportingStore(db, () => now);
        var trial = store.GetTrialBalance("2026-12-02", null);
        Assert.Equal(trial.TotalDebitsMinor, trial.TotalCreditsMinor);
        Assert.Equal(0, trial.DifferenceMinor);
        Assert.Equal(-460_260, Balance(trial, "21" + "00"));
        Assert.Equal(157_600 + 149_500, Balance(trial, "11" + "00") + Balance(trial, "11" + "10"));
        var statements = store.GetStatements("2026-12-02", null);
        Assert.True(statements.BalanceSheetBalanced);
        Assert.True(statements.CashFlowBalanced);
        Assert.Equal(230_400, statements.CashPayoutsMinor);
        Assert.NotEqual("No payout posted", statements.CashFlowNote);
    }

    private static TrialBalanceRowResponse Row(TrialBalanceResponse trial, string code)
        => trial.Rows.Single(row => row.Code == code);

    private static long Balance(TrialBalanceResponse trial, string code) => Row(trial, code).ClosingMinor;

    private static TrialBalanceRowResponse Balances(TrialBalanceResponse trial, string code) => Row(trial, code);

    private sealed record ParityResult(string Html, string Csv, string PdfText);

    private static ParityResult Parity(ReportDocumentResponse document)
    {
        var html = ReportDocumentRenderer.RenderHtml(document);
        var csv = ReportDocumentRenderer.RenderCsv(document);
        var pdfText = PdfText(ReportDocumentRenderer.RenderPdf(document));
        foreach (var section in document.Sections)
        {
            foreach (var column in section.Columns)
            {
                Assert.Contains(column, csv);
                Assert.Contains(column, pdfText, StringComparison.OrdinalIgnoreCase);
            }
            foreach (var row in section.Rows)
            {
                foreach (var cell in row.Cells.Where(cell => !string.IsNullOrWhiteSpace(cell)))
                {
                    Assert.Contains(cell, csv);
                    Assert.Contains(Normalize(cell), Normalize(pdfText));
                }
            }
            foreach (var total in section.Totals ?? Enumerable.Empty<string>())
            {
                if (string.IsNullOrWhiteSpace(total))
                {
                    continue;
                }
                Assert.Contains(total, csv);
                Assert.Contains(Normalize(total), Normalize(pdfText));
            }
        }
        foreach (var item in document.SignOff)
        {
            Assert.Contains(item.Value, csv);
            Assert.Contains(Normalize(item.Value), Normalize(pdfText));
            Assert.Contains(item.Label, html);
        }
        return new ParityResult(html, csv, pdfText);
    }

    private static string Normalize(string value)
        => value.Replace('−', '-').Replace('\u0096', '–').Replace('\u0097', '—')
            .Replace('\u0091', '‘').Replace('\u0092', '’')
            .Replace('\u0093', '“').Replace('\u0094', '”')
            .Replace('\u0095', '•').Replace('\u0085', '…');

    private static string PdfText(byte[] pdf)
    {
        Assert.Equal("%PDF-1.4", Encoding.ASCII.GetString(pdf, 0, 8));
        var raw = Encoding.Latin1.GetString(pdf);
        var builder = new StringBuilder();
        foreach (Match match in Regex.Matches(raw, @"\((?<text>(?:\\.|[^\\)])*)\)\s*Tj"))
        {
            builder.AppendLine(Unescape(match.Groups["text"].Value));
        }
        return builder.ToString();
    }

    private static string Unescape(string value)
    {
        var builder = new StringBuilder();
        for (var i = 0; i < value.Length; i++)
        {
            if (value[i] != '\\')
            {
                builder.Append(value[i]);
                continue;
            }
            if (i + 1 >= value.Length)
            {
                break;
            }
            var next = value[++i];
            if (next is >= '0' and <= '7')
            {
                var octal = new StringBuilder().Append(next);
                for (var j = 0; j < 2 && i + 1 < value.Length
                     && value[i + 1] is >= '0' and <= '7'; j++)
                {
                    octal.Append(value[++i]);
                }
                builder.Append((char)Convert.ToInt32(octal.ToString(), 8));
            }
            else
            {
                builder.Append(next switch
                {
                    'n' => '\n',
                    'r' => '\r',
                    't' => '\t',
                    _ => next,
                });
            }
        }
        return builder.ToString();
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
