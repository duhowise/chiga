using System.Globalization;
using System.Text.Json.Serialization;

namespace Chiga.Core;

// The day-verification drill: the identity checks `scripts/assert-day.py`
// runs against a fixture-loaded day (bags check, money check, positions,
// debtors tie, dispatch reconciliation, cost per good bag), ported to run
// inside the tenant Durable Object so the platform admin can run them on
// demand (CHIGA-D-119). Every figure is read back from the tenant's own
// fixture store; a check that cannot be evaluated says `n/a`, never a silent
// pass.

public sealed record VerificationRow(
    string Label,
    string Value,
    string? Expected,
    string State);

public sealed record VerificationResponse(
    string Tenant,
    string BusinessDate,
    bool Evaluated,
    int Checked,
    int Failed,
    int Skipped,
    bool Holds,
    string Summary,
    List<VerificationRow> Rows);

public static class DayVerification
{
    public const string Pass = "PASS";
    public const string Fail = "FAIL";
    public const string NotEvaluable = "n/a";

    public static VerificationResponse Run(
        string tenant,
        string? businessDate,
        FixtureStore fixture)
    {
        var date = fixture.ResolveBusinessDate(businessDate);
        var close = string.IsNullOrWhiteSpace(date) ? null : fixture.GetDayClose(date);
        if (string.IsNullOrWhiteSpace(date) || close is null)
        {
            return new VerificationResponse(
                tenant,
                date ?? string.Empty,
                false,
                0,
                0,
                0,
                false,
                "no fixture day loaded for this tenant",
                new List<VerificationRow>());
        }

        var rows = new List<VerificationRow>();
        Identities(rows, close);
        Dispatch(rows, fixture.GetDispatchSummary(date));
        Cost(rows, date, fixture.GetRuns(date));

        var skipped = rows.Count(row => row.State == NotEvaluable);
        var checkedCount = rows.Count - skipped;
        var failed = rows.Count(row => row.State == Fail);
        return new VerificationResponse(
            tenant,
            date,
            true,
            checkedCount,
            failed,
            skipped,
            failed == 0 && checkedCount > 0,
            $"{checkedCount} checked · {failed} failed · {skipped} not evaluable",
            rows);
    }

    private static string Figure(long value)
        => value.ToString(CultureInfo.InvariantCulture);

    private static string Figure(double value)
        => value.ToString("0.##", CultureInfo.InvariantCulture);

    private static void Add(
        List<VerificationRow> rows,
        string label,
        string value,
        string? expected,
        bool holds)
        => rows.Add(new VerificationRow(label, value, expected, holds ? Pass : Fail));

    private static void Skip(List<VerificationRow> rows, string label, string why)
        => rows.Add(new VerificationRow(label, why, null, NotEvaluable));

    private static void Identities(List<VerificationRow> rows, DayCloseResponse close)
    {
        var bags = close.Bags;
        Add(rows, "Bags check · bags left", Figure(bags.LeftMinorOrQty),
            Figure(bags.RightMinorOrQty), bags.Balanced);
        Add(rows, "Bags check · difference", Figure(bags.DifferenceMinorOrQty),
            "0", bags.DifferenceMinorOrQty == 0);
        Add(rows, "Bags check · terms", Figure(bags.Terms.Count), null,
            bags.Terms.Count > 0);

        var money = close.Money;
        Add(rows, "Money check · value left", Figure(money.LeftMinorOrQty),
            Figure(money.RightMinorOrQty), money.Balanced);
        Add(rows, "Money check · difference", Figure(money.DifferenceMinorOrQty),
            "0", money.DifferenceMinorOrQty == 0);
        // The card is read as a sum: every term adds, or subtracts, to the
        // right-hand side. A short is a positive row that adds.
        var moneyTerms = money.Terms.Sum(term =>
            term.Operator == "\u2212" ? -term.Value : term.Value);
        Add(rows, "Money check · terms add up", Figure(moneyTerms),
            Figure(money.RightMinorOrQty), moneyTerms == money.RightMinorOrQty);
        var variance = money.Terms.FirstOrDefault(term =>
            term.Name.StartsWith("Variance", StringComparison.Ordinal));
        if (variance is null)
        {
            Skip(rows, "Money check · variance direction", "not reported on this day");
        }
        else
        {
            var direction = variance.Name.EndsWith("· short", StringComparison.Ordinal) ? "short"
                : variance.Name.EndsWith("· over", StringComparison.Ordinal) ? "over"
                : variance.Name == "Variance" ? "none"
                : "unknown";
            var holds = direction switch
            {
                "short" => variance.Operator == "+" && variance.Value > 0,
                "over" => variance.Operator == "\u2212" && variance.Value > 0,
                "none" => variance.Operator == "+" && variance.Value == 0,
                _ => false,
            };
            Add(rows, "Money check · variance direction",
                $"{direction} {Figure(variance.Value)}", "short adds · over subtracts", holds);
        }

        var positions = close.Positions;
        Add(rows, "Positions · in stock", Figure(positions.InStockMinor), null, true);
        Add(rows, "Positions · in cash is not negative", Figure(positions.InCashMinor),
            "0 or more", positions.InCashMinor >= 0);
        Add(rows, "Positions · in debt", Figure(positions.InDebtMinor), null, true);
        Add(rows, "Positions · debtors tie to in debt",
            Figure(close.DebtorsRowsTotalMinor), Figure(positions.InDebtMinor),
            close.DebtorsRowsTotalMinor == positions.InDebtMinor);
        Add(rows, "Positions · closing depot bags", Figure(close.ClosingDepotBags),
            null, true);
    }

    private static void Dispatch(List<VerificationRow> rows, DispatchSummaryResponse? summary)
    {
        if (summary is null)
        {
            Skip(rows, "Dispatch · dispatch summary", "no dispatch on this day");
            return;
        }

        if (summary.StopsPlanned == 0)
        {
            Skip(rows, "Dispatch · stops reconcile", "no stops planned on this day");
        }
        else
        {
            Add(rows, "Dispatch · stops reconcile",
                $"{Figure(summary.StopsServed)} + {Figure(summary.StopsSkipped)}",
                Figure(summary.StopsPlanned),
                summary.StopsServed + summary.StopsSkipped == summary.StopsPlanned);
        }

        if (summary.StopsPlanned == 0 && summary.Trips == 0)
        {
            Skip(rows, "Dispatch · trips", "no dispatch on this day");
            Skip(rows, "Dispatch · vehicles", "no dispatch on this day");
            Skip(rows, "Dispatch · loaded covers delivered", "no dispatch on this day");
            return;
        }

        Add(rows, "Dispatch · trips", Figure(summary.Trips), null, summary.Trips > 0);
        Add(rows, "Dispatch · vehicles", Figure(summary.VehiclesActive), null,
            summary.VehiclesActive > 0);
        Add(rows, "Dispatch · loaded covers delivered", Figure(summary.BagsLoaded),
            Figure(summary.BagsDelivered), summary.BagsLoaded >= summary.BagsDelivered);

        foreach (var trip in summary.Rows)
        {
            Add(rows, $"Dispatch · {trip.TripNo} stops reconcile",
                $"{Figure(trip.StopsServed)} + {Figure(trip.StopsSkipped)}",
                Figure(trip.StopsPlanned),
                trip.StopsServed + trip.StopsSkipped == trip.StopsPlanned);
        }
    }

    private static void Cost(
        List<VerificationRow> rows,
        string businessDate,
        ProductionRunsResponse runs)
    {
        // A zero cost per good bag is the trap an uncosted run prints; it is
        // checked on every run, not only this day's, because the defect is not
        // date-bound.
        foreach (var run in runs.Items)
        {
            if (run.CostPerGoodBagMinor == 0)
            {
                Add(rows, $"Run {run.RunNo} · cost withheld not zero", "0",
                    "withheld or positive", false);
            }
        }

        var todays = runs.Items
            .Where(run => run.BusinessDate == businessDate)
            .ToList();
        if (todays.Count == 0)
        {
            Skip(rows, "Cost per good bag", $"no run dated {businessDate}");
            return;
        }

        foreach (var run in todays)
        {
            Add(rows, $"Run {run.RunNo} · cost per good bag has its denominator",
                Figure(run.CostPerGoodBagMinor), null,
                run.GoodBags != 0 && run.TotalCostMinor != 0);
        }
    }
}

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(VerificationResponse))]
[JsonSerializable(typeof(VerificationRow))]
public partial class VerificationJsonContext : JsonSerializerContext;
