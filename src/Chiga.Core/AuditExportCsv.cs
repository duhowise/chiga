using System.Security.Cryptography;
using System.Text;

namespace Chiga.Core;

/// <summary>
/// Audit export: the same live audit rows the trail screen reads, rendered as
/// CSV with a stable checksum so an exported file can be verified later.
/// </summary>
public static class AuditExportCsv
{
    private const string Header =
        "recorded_at,recorded_label,actor,object,action,reason,document,kind,source";

    public static string Render(IEnumerable<AuditTrailRowResponse> rows)
    {
        var builder = new StringBuilder();
        builder.Append(Header).Append('\n');
        foreach (var row in rows)
        {
            builder.Append(string.Join(",", new[]
            {
                Escape(row.RecordedAt),
                Escape(row.RecordedLabel),
                Escape(row.Actor),
                Escape(row.Object),
                Escape(row.Action),
                Escape(row.Reason),
                Escape(row.Document),
                Escape(row.Kind),
                Escape(row.Source),
            })).Append('\n');
        }
        return builder.ToString();
    }

    public static string Checksum(string csv)
    {
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(csv));
        return Convert.ToHexString(hash).ToLowerInvariant();
    }

    private static string Escape(string? value)
    {
        var text = value ?? string.Empty;
        if (text.IndexOfAny(new[] { ',', '"', '\n', '\r' }) < 0)
        {
            return text;
        }
        return "\"" + text.Replace("\"", "\"\"") + "\"";
    }
}
