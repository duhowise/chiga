using System.Text.Json.Serialization;

namespace Chiga.Core;

/// <summary>
/// The public batch passport: the read-only status a buyer or inspector sees
/// for one batch code. Every field is allow-listed — no customer, rider, price
/// or ledger field exists on this projection, so the KV copy cannot leak one.
/// </summary>
public sealed record BatchPassportResponse(
    string ShopCode,
    string ShopName,
    string BatchCode,
    string ProductName,
    string BestBefore,
    string BestBeforeLabel,
    string Status,
    string StatusLabel,
    string ReleasedLabel,
    string? RecallNo,
    string? RecallReason,
    string? RecallRaisedOnLabel,
    string? ActionLabel,
    string Note,
    string PublicPath);

public static class PassportCache
{
    public const string Prefix = "passport:v1";
    public const int TtlSeconds = 300;
    public const string RecalledAction = "Do not sell · return to the shop";
    public const string Note =
        "No customer · rider · price · ledger field · status updates on QA release and recall";

    /// <summary>The KV key a recall must delete so the next read re-projects.</summary>
    public static string Key(string? tenant, string? batchCode)
        => string.Concat(
            Prefix,
            ":",
            (tenant ?? string.Empty).Trim().ToLowerInvariant(),
            ":",
            (batchCode ?? string.Empty).Trim().ToUpperInvariant());

    public static string PathFor(string? shopCode, string? batchCode)
        => string.Concat(
            "/passport/",
            Uri.EscapeDataString((shopCode ?? string.Empty).Trim().ToLowerInvariant()),
            "/",
            Uri.EscapeDataString((batchCode ?? string.Empty).Trim().ToUpperInvariant()));
}

public static class PassportPage
{
    /// <summary>
    /// The public HTML page: the frame's own sections and words, no script, no
    /// sign-in and no field outside the passport projection.
    /// </summary>
    public static string RenderHtml(BatchPassportResponse passport)
    {
        ArgumentNullException.ThrowIfNull(passport);
        var recalled = string.Equals(passport.Status, "recalled", StringComparison.OrdinalIgnoreCase);
        var rows = new List<string>
        {
            Row("Batch", passport.BatchCode),
            Row("Product", passport.ProductName),
            Row("Best before", passport.BestBeforeLabel),
            Row("Status", passport.StatusLabel, recalled ? "destructive" : "success"),
            Row("Released", passport.ReleasedLabel),
        };
        if (recalled)
        {
            if (!string.IsNullOrWhiteSpace(passport.RecallNo))
            {
                rows.Add(Row("Recall", passport.RecallNo!));
            }
            if (!string.IsNullOrWhiteSpace(passport.RecallReason))
            {
                rows.Add(Row("Reason", passport.RecallReason!));
            }
            if (!string.IsNullOrWhiteSpace(passport.RecallRaisedOnLabel))
            {
                rows.Add(Row("Raised", passport.RecallRaisedOnLabel!));
            }
            if (!string.IsNullOrWhiteSpace(passport.ActionLabel))
            {
                rows.Add(Row("Action", passport.ActionLabel!, "destructive"));
            }
        }
        var statusHeading = passport.StatusLabel;
        var style = """
            :root { color-scheme: light; }
            body { margin: 0; font-family: system-ui, -apple-system, "Segoe UI", sans-serif; background: #f6f6f5; color: #1b1b1a; }
            main { max-width: 720px; margin: 0 auto; padding: 32px 20px; }
            header { display: flex; align-items: baseline; justify-content: space-between; gap: 16px; flex-wrap: wrap; }
            h1 { margin: 0; font-size: 28px; }
            .shop { margin: 4px 0 0; color: #555; font-size: 15px; }
            .chip { border: 1px solid #d6d6d3; border-radius: 4px; padding: 4px 10px; font-size: 12px; color: #555; }
            section { margin-top: 20px; border: 1px solid #d6d6d3; border-radius: 8px; background: #fff; padding: 16px 20px; }
            h2 { margin: 0 0 8px; font-size: 12px; letter-spacing: .04em; text-transform: uppercase; color: #555; font-weight: 600; }
            dl { margin: 0; }
            .row { display: flex; justify-content: space-between; gap: 16px; padding: 5px 0; border-bottom: 1px solid #efefec; }
            .row:last-child { border-bottom: 0; }
            dt { color: #555; font-size: 14px; }
            dd { margin: 0; font-weight: 500; font-variant-numeric: tabular-nums; }
            .success { color: #1f6f43; }
            .destructive { color: #9c2a2a; }
            .note { margin: 14px 0 0; color: #666; font-size: 12px; }
            """;
        return $$"""
            <!DOCTYPE html>
            <html lang="en">
            <head>
            <meta charset="utf-8">
            <meta name="viewport" content="width=device-width, initial-scale=1">
            <title>Batch passport · {{Enc(passport.BatchCode)}}</title>
            <style>
            {{style}}
            </style>
            </head>
            <body>
            <main>
            <header>
            <div>
            <h1>Batch passport</h1>
            <p class="shop">{{Enc(passport.ShopName)}} · public batch status</p>
            </div>
            <span class="chip">Public · no sign-in</span>
            </header>
            <section>
            <h2>{{Enc(statusHeading)}}</h2>
            <dl>
            {{string.Join("\n", rows)}}
            </dl>
            </section>
            <p class="note">Public page · {{Enc(passport.PublicPath)}} · no sign-in</p>
            <p class="note">{{Enc(passport.Note)}}</p>
            </main>
            </body>
            </html>
            """;
    }

    private static string Row(string key, string value, string? tone = null)
    {
        var cls = tone is null ? string.Empty : $" class=\"{tone}\"";
        return $"<div class=\"row\"><dt>{Enc(key)}</dt><dd{cls}>{Enc(value)}</dd></div>";
    }

    private static string Enc(string? value)
        => (value ?? string.Empty)
            .Replace("&", "&amp;")
            .Replace("<", "&lt;")
            .Replace(">", "&gt;")
            .Replace("\"", "&quot;")
            .Replace("'", "&#39;");
}

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(BatchPassportResponse))]
public partial class PassportJsonContext : JsonSerializerContext;
