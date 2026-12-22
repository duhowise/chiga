namespace Chiga.Core;

// The rider variance is signed: variance = accounted − value loaded, negative
// when the rider is short, positive when the rider is over. Every money
// identity reads `value loaded = accounted − variance`. Written out as a sum
// of positive amounts a short adds to the accounted side and an over
// subtracts, so no card, check line or backup summary prints a double negative
// such as `− −85.00`.
internal static class VarianceReading
{
    // The day-close money card row: the name carries the direction, the
    // operator is the arithmetic that makes the row add up, the amount is the
    // magnitude.
    public static string Name(long variance)
        => variance < 0 ? "Variance · short" : variance > 0 ? "Variance · over" : "Variance";

    public static string Operator(long variance) => variance > 0 ? "−" : "+";

    public static long Amount(long variance) => Math.Abs(variance);

    public static string Direction(long variance)
        => variance < 0 ? "short" : variance > 0 ? "over" : "none";

    // The direction read back from a printed term name, for the verification
    // drill that has only the row (name, operator, amount) to go on.
    public static string DirectionOf(string name)
        => name == Name(-1) ? "short"
            : name == Name(1) ? "over"
            : name == Name(0) ? "none"
            : "unknown";

    // Inline wording for a check line: ` + 85.00 short`, ` − 85.00 over`, or
    // empty when there is no variance.
    public static string Inline(long variance, Func<long, string> money)
        => variance == 0
            ? string.Empty
            : $" {Operator(variance)} {money(Amount(variance))} {Direction(variance)}";
}
