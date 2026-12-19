using System.Net;
using System.Text;

namespace Chiga.Core;

/// <summary>
/// Renders the typed report-document model into the three download formats.
/// HTML and CSV are rendered here; PDF is delegated to
/// <see cref="ReportPdfRenderer"/> so the printable renderer stays an isolated
/// adapter with no domain or storage dependency.
/// </summary>
public static class ReportDocumentRenderer
{
    public static string ContentType(string format) => format switch
    {
        "html" => "text/html; charset=utf-8",
        "csv" => "text/csv; charset=utf-8",
        "pdf" => "application/pdf",
        _ => "application/json",
    };

    public static string RenderHtml(ReportDocumentResponse document)
    {
        var html = new StringBuilder();
        html.Append("<!DOCTYPE html><html lang=\"en\"><head><meta charset=\"utf-8\">")
            .Append("<meta name=\"viewport\" content=\"width=device-width, initial-scale=1\">")
            .Append("<title>").Append(E(document.Title)).Append(" · ").Append(E(document.ShopName)).Append("</title>")
            .Append("<style>")
            .Append("*{box-sizing:border-box}")
            .Append("body{font-family:Helvetica,Arial,sans-serif;color:#111;margin:0;background:#fff;line-height:1.35;")
            .Append("-webkit-print-color-adjust:exact;print-color-adjust:exact}")
            .Append(".sheet{max-width:820px;margin:0 auto;padding:32px 40px 28px}")
            .Append(".head{display:flex;justify-content:space-between;align-items:flex-start;gap:24px;padding-bottom:14px;border-bottom:2px solid #111}")
            .Append(".shop{font-size:22px;font-weight:700;line-height:1.15}")
            .Append(".shop-sub{font-size:12px;color:#555;margin-top:3px}")
            .Append(".doc{text-align:right}")
            .Append(".doc-kind{font-size:11px;font-weight:700;text-transform:uppercase;letter-spacing:.04em}")
            .Append(".doc-subject{font-size:16px;font-weight:700;margin-top:2px}")
            .Append(".doc-asof{font-size:11px;color:#555;margin-top:2px}")
            .Append(".meta{display:grid;grid-template-columns:repeat(4,1fr);gap:8px;margin-top:14px}")
            .Append(".meta-cell{background:#f4f5f6;padding:8px 10px;border-radius:2px;min-width:0}")
            .Append(".meta-label{font-size:9px;letter-spacing:.02em;color:#555}")
            .Append(".meta-value{font-size:12px;font-weight:700;margin-top:2px}")
            .Append(".banner{margin-top:12px;padding:8px 10px;background:#eef2f3;border-left:4px solid #333;font-size:11px}")
            .Append(".section{margin-top:22px}")
            .Append(".section-head{display:flex;justify-content:space-between;align-items:baseline;gap:16px;border-bottom:1px solid #d5d9dc;padding-bottom:6px}")
            .Append(".section-title{font-size:14px;font-weight:700;margin:0}")
            .Append(".section-note{font-size:11px;color:#555}")
            .Append("table{border-collapse:collapse;width:100%;margin-top:8px;font-size:11.5px}")
            .Append("th,td{padding:7px 8px;text-align:left;vertical-align:top;border-bottom:1px solid #d5d9dc}")
            .Append("th{background:#f1f3f4;font-size:10px;font-weight:700;letter-spacing:.03em;text-transform:uppercase}")
            .Append("td.num,th.num{text-align:right;font-variant-numeric:tabular-nums;white-space:nowrap}")
            .Append("tr.total td{font-weight:700;background:#f7f7f8;border-top:1.5px solid #333;border-bottom:1.5px solid #333}")
            .Append(".note{font-size:10.5px;color:#555;margin-top:6px}")
            .Append(".signoff{margin-top:24px}")
            .Append(".signoff-grid{display:grid;grid-template-columns:repeat(3,1fr);gap:8px;margin-top:10px}")
            .Append(".signoff-card{background:#f4f5f6;padding:8px 10px;min-width:0}")
            .Append(".signoff-label{font-size:9px;letter-spacing:.02em;color:#555}")
            .Append(".signoff-value{font-size:12px;font-weight:600;margin-top:2px}")
            .Append(".signoff-basis{font-size:10px;color:#555;margin-top:2px}")
            .Append(".foot{display:flex;justify-content:space-between;gap:16px;border-top:1px solid #c9ced2;margin-top:26px;padding-top:8px;font-size:9.5px;color:#555}")
            .Append("@page{size:A4;margin:14mm}")
            .Append("@media print{.sheet{max-width:none;padding:0}.section{break-inside:auto}tr{break-inside:avoid}}")
            .Append("</style></head><body><div class=\"sheet\">");

        html.Append("<header class=\"head\"><div><div class=\"shop\">").Append(E(document.ShopName))
            .Append("</div><div class=\"shop-sub\">").Append(E(document.ShopSubtitle)).Append("</div></div>")
            .Append("<div class=\"doc\"><div class=\"doc-kind\">").Append(E(document.Title)).Append("</div>")
            .Append("<div class=\"doc-subject\">").Append(E(document.Subject)).Append("</div>")
            .Append("<div class=\"doc-asof\">").Append(E(document.AsOf)).Append("</div></div></header>");

        html.Append("<div class=\"meta\">");
        foreach (var (label, value) in new[]
                 {
                     ("Period", document.Period),
                     ("Basis", document.Basis),
                     ("Status", document.Status),
                     ("Currency", document.Currency),
                 })
        {
            html.Append("<div class=\"meta-cell\"><div class=\"meta-label\">").Append(E(label))
                .Append("</div><div class=\"meta-value\">").Append(E(value)).Append("</div></div>");
        }
        html.Append("</div>");

        if (!string.IsNullOrWhiteSpace(document.BannerLabel)
            || !string.IsNullOrWhiteSpace(document.BannerText))
        {
            html.Append("<div class=\"banner\">");
            if (!string.IsNullOrWhiteSpace(document.BannerLabel))
            {
                html.Append("<strong>").Append(E(document.BannerLabel!)).Append("</strong>");
            }
            if (!string.IsNullOrWhiteSpace(document.BannerLabel)
                && !string.IsNullOrWhiteSpace(document.BannerText))
            {
                html.Append(" · ");
            }
            if (!string.IsNullOrWhiteSpace(document.BannerText))
            {
                html.Append(E(document.BannerText!));
            }
            html.Append("</div>");
        }

        foreach (var section in document.Sections)
        {
            html.Append("<section class=\"section\"><div class=\"section-head\"><h2 class=\"section-title\">")
                .Append(E(section.Title)).Append("</h2>");
            if (!string.IsNullOrWhiteSpace(section.Note))
            {
                html.Append("<span class=\"section-note\">").Append(E(section.Note!)).Append("</span>");
            }
            html.Append("</div><table><thead><tr>");
            for (var i = 0; i < section.Columns.Count; i++)
            {
                html.Append("<th").Append(IsNumericColumn(section, i) ? " class=\"num\"" : string.Empty)
                    .Append(">").Append(E(section.Columns[i])).Append("</th>");
            }
            html.Append("</tr></thead><tbody>");
            foreach (var row in section.Rows)
            {
                html.Append("<tr").Append(row.Kind == "total" ? " class=\"total\"" : string.Empty).Append(">");
                for (var i = 0; i < section.Columns.Count; i++)
                {
                    var cell = i < row.Cells.Count ? row.Cells[i] : string.Empty;
                    html.Append("<td").Append(IsNumericColumn(section, i) ? " class=\"num\"" : string.Empty)
                        .Append(">").Append(E(cell)).Append("</td>");
                }
                html.Append("</tr>");
            }
            if (section.Totals is not null && section.Totals.Count > 0)
            {
                html.Append("<tr class=\"total\">");
                for (var i = 0; i < section.Columns.Count; i++)
                {
                    var cell = i < section.Totals.Count ? section.Totals[i] : string.Empty;
                    html.Append("<td").Append(IsNumericColumn(section, i) ? " class=\"num\"" : string.Empty)
                        .Append(">").Append(E(cell)).Append("</td>");
                }
                html.Append("</tr>");
            }
            html.Append("</tbody></table>");
            if (!string.IsNullOrWhiteSpace(section.FooterNote))
            {
                html.Append("<div class=\"note\">").Append(E(section.FooterNote!)).Append("</div>");
            }
            html.Append("</section>");
        }

        if (document.SignOff.Count > 0)
        {
            html.Append("<section class=\"section signoff\"><div class=\"section-head\"><h2 class=\"section-title\">Sign-off</h2></div><div class=\"signoff-grid\">");
            foreach (var item in document.SignOff)
            {
                html.Append("<div class=\"signoff-card\"><div class=\"signoff-label\">").Append(E(item.Label))
                    .Append("</div><div class=\"signoff-value\">").Append(E(item.Value)).Append("</div>");
                if (!string.IsNullOrWhiteSpace(item.Basis))
                {
                    html.Append("<div class=\"signoff-basis\">").Append(E(item.Basis)).Append("</div>");
                }
                html.Append("</div>");
            }
            html.Append("</div></section>");
        }

        html.Append("<footer class=\"foot\"><span>").Append(E(document.FooterLeft)).Append("</span><span>")
            .Append(E(document.FooterRight)).Append("</span></footer></div></body></html>");
        return html.ToString();
    }

    internal static bool IsNumericColumn(ReportDocumentSectionResponse section, int index)
    {
        if (index <= 0 || index >= section.Columns.Count)
        {
            return false;
        }
        var values = new List<string>();
        foreach (var row in section.Rows)
        {
            var cell = index < row.Cells.Count ? row.Cells[index] : string.Empty;
            if (!string.IsNullOrWhiteSpace(cell) && cell.Trim() != "—")
            {
                values.Add(cell.Trim());
            }
        }
        if (section.Totals is not null && index < section.Totals.Count)
        {
            var cell = section.Totals[index];
            if (!string.IsNullOrWhiteSpace(cell) && cell.Trim() != "—")
            {
                values.Add(cell.Trim());
            }
        }
        return values.Count > 0 && values.All(IsNumericish);
    }

    private static bool IsNumericish(string value)
    {
        var hasDigit = false;
        foreach (var ch in value)
        {
            if (char.IsDigit(ch))
            {
                hasDigit = true;
                continue;
            }
            if (ch is ',' or '.' or ':' or '%' or '·' or ' ' or '(' or ')' or '-' or '−' or '+')
            {
                continue;
            }
            return false;
        }
        return hasDigit;
    }

    public static string RenderCsv(ReportDocumentResponse document)
    {
        var csv = new StringBuilder();
        csv.Append("Section,Kind,Item,Value,Detail\r\n");
        Csv(csv, "Profile", "Meta", "Shop", document.ShopName, document.ShopSubtitle);
        Csv(csv, "Profile", "Meta", "Document", document.Title, document.Subject);
        Csv(csv, "Profile", "Meta", "As of", document.AsOf, string.Empty);
        Csv(csv, "Profile", "Meta", "Period", document.Period, document.Basis);
        Csv(csv, "Profile", "Meta", "Status", document.Status, document.Currency);
        if (!string.IsNullOrWhiteSpace(document.BannerLabel) || !string.IsNullOrWhiteSpace(document.BannerText))
        {
            Csv(csv, "Profile", "Banner", document.BannerLabel ?? string.Empty, document.BannerText ?? string.Empty, string.Empty);
        }
        foreach (var section in document.Sections)
        {
            Csv(csv, section.Title, "Header", string.Join(" | ", section.Columns), section.Note ?? string.Empty, string.Empty);
            foreach (var row in section.Rows)
            {
                var first = row.Cells.Count > 0 ? row.Cells[0] : string.Empty;
                var rest = row.Cells.Count > 1 ? string.Join(" | ", row.Cells.Skip(1)) : string.Empty;
                Csv(csv, section.Title, row.Kind == "total" ? "Total" : "Row", first, rest, string.Empty);
            }
            if (section.Totals is not null && section.Totals.Count > 0)
            {
                var first = section.Totals.Count > 0 ? section.Totals[0] : string.Empty;
                var rest = section.Totals.Count > 1 ? string.Join(" | ", section.Totals.Skip(1)) : string.Empty;
                Csv(csv, section.Title, "Total", first, rest, string.Empty);
            }
            if (!string.IsNullOrWhiteSpace(section.FooterNote))
            {
                Csv(csv, section.Title, "Note", section.FooterNote!, string.Empty, string.Empty);
            }
        }
        foreach (var item in document.SignOff)
        {
            Csv(csv, "Sign-off", "Row", item.Label, item.Value, item.Basis);
        }
        Csv(csv, "Footer", "Note", document.FooterLeft, document.FooterRight, string.Empty);
        return csv.ToString();
    }

    public static byte[] RenderPdf(ReportDocumentResponse document) => ReportPdfRenderer.Render(document);

    private static void Csv(StringBuilder builder, string section, string kind, string item, string value, string detail)
    {
        builder.Append(Q(section)).Append(',')
            .Append(Q(kind)).Append(',')
            .Append(Q(item)).Append(',')
            .Append(Q(value)).Append(',')
            .Append(Q(detail)).Append("\r\n");
    }

    private static string Q(string value)
    {
        if (value.Contains('"') || value.Contains(',') || value.Contains('\n') || value.Contains('\r'))
        {
            return "\"" + value.Replace("\"", "\"\"", StringComparison.Ordinal) + "\"";
        }
        return value;
    }

    private static string E(string value) => WebUtility.HtmlEncode(value);
}
