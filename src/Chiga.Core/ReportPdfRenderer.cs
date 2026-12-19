using System.Globalization;
using System.Text;

namespace Chiga.Core;

/// <summary>
/// Stateless printable-document renderer. It receives only the typed
/// <see cref="ReportDocumentResponse"/> model and produces a PDF 1.4 byte
/// stream laid out like the HTML report template: shop header, meta strip,
/// tables with right-aligned numeric columns, total rows, sign-off cards and a
/// page footer. No tenant database or domain state is read here.
/// </summary>
internal static class ReportPdfRenderer
{
    private const double PageWidth = 595;
    private const double PageHeight = 842;
    private const double MarginLeft = 40;
    private const double MarginRight = 40;
    private const double ContentWidth = PageWidth - MarginLeft - MarginRight;
    private const double ContentTop = 44;
    private const double ContentBottom = PageHeight - 58;
    private const double HeaderRowHeight = 16;
    private const double RowHeight = 13.5;

    private const double Ink = 0.067;
    private const double Muted = 0.333;
    private const double RuleLight = 0.855;
    private const double RuleStrong = 0.2;

    // Helvetica AFM advance widths for ASCII 32..126 (1000-unit em).
    private static readonly int[] HelveticaWidths =
    {
        278, 278, 355, 556, 556, 889, 667, 191, 333, 333, 389, 584, 278, 333, 278, 278,
        556, 556, 556, 556, 556, 556, 556, 556, 556, 556,
        278, 278, 584, 584, 584, 556, 1015,
        667, 667, 722, 722, 667, 611, 778, 722, 278, 500, 667, 556, 833, 722, 778, 667, 778, 722, 667, 611, 722, 667, 944, 667, 667, 611,
        278, 278, 278, 469, 556, 333,
        556, 556, 500, 556, 556, 278, 556, 556, 222, 222, 500, 222, 833, 556, 556, 556, 556, 333, 500, 278, 556, 500, 722, 500, 500, 500,
        334, 260, 334, 584,
    };

    // Helvetica-Bold AFM advance widths for ASCII 32..126 (1000-unit em).
    private static readonly int[] HelveticaBoldWidths =
    {
        278, 333, 474, 556, 556, 889, 722, 238, 333, 333, 389, 584, 278, 333, 278, 278,
        556, 556, 556, 556, 556, 556, 556, 556, 556, 556,
        333, 333, 584, 584, 584, 611, 975,
        722, 722, 722, 722, 667, 611, 778, 722, 278, 556, 722, 611, 833, 722, 778, 667, 778, 722, 667, 611, 722, 667, 944, 667, 667, 611,
        333, 278, 333, 584, 556, 333,
        556, 611, 556, 611, 556, 333, 611, 611, 278, 278, 556, 278, 889, 611, 611, 611, 611, 389, 556, 333, 611, 556, 778, 556, 556, 500,
        389, 280, 389, 584,
    };

    private sealed class PageCanvas
    {
        public List<string> Ops { get; } = new();

        public double Top { get; set; } = ContentTop;

        public double Remaining => ContentBottom - Top;
    }

    private sealed class DocumentLayout
    {
        public List<PageCanvas> Pages { get; } = new();

        public PageCanvas Current { get; private set; }

        public DocumentLayout()
        {
            Current = new PageCanvas();
            Pages.Add(Current);
        }

        public void NewPage(ReportDocumentResponse document)
        {
            Current = new PageCanvas();
            Pages.Add(Current);
            DrawContinuationHeader(Current, document);
        }

        public void Ensure(double height, ReportDocumentResponse document)
        {
            if (Current.Remaining < height)
            {
                NewPage(document);
            }
        }
    }

    private sealed record TableLayout(double[] Widths, bool[] Right, double Size);

    public static byte[] Render(ReportDocumentResponse document)
    {
        var layout = new DocumentLayout();
        DrawFirstHeader(layout.Current, document);
        foreach (var section in document.Sections)
        {
            DrawSection(layout, document, section);
        }
        DrawSignOff(layout, document);
        for (var i = 0; i < layout.Pages.Count; i++)
        {
            DrawFooter(layout.Pages[i], document, i + 1, layout.Pages.Count);
        }
        return Write(layout.Pages);
    }

    private static void DrawFirstHeader(PageCanvas page, ReportDocumentResponse document)
    {
        var ops = page.Ops;
        Text(ops, MarginLeft, 34, document.ShopName, 17, true, Ink);
        Text(ops, MarginLeft, 56, document.ShopSubtitle, 8.5, false, Muted);
        TextRight(ops, PageWidth - MarginRight, 34, document.Title.ToUpperInvariant(), 10, true, Ink);
        TextRight(ops, PageWidth - MarginRight, 47, document.Subject, 9.5, true, Ink);
        TextRight(ops, PageWidth - MarginRight, 60, document.AsOf, 8.5, false, Muted);
        Line(ops, MarginLeft, 74, PageWidth - MarginRight, 74, 1.1, RuleStrong);
        page.Top = 84;

        const double gap = 6;
        const double cellHeight = 28;
        var cells = new (string Label, string Value)[]
        {
            ("Period", document.Period),
            ("Basis", document.Basis),
            ("Status", document.Status),
            ("Currency", document.Currency),
        };
        var cellWidth = (ContentWidth - gap * 3) / 4;
        for (var i = 0; i < cells.Length; i++)
        {
            var x = MarginLeft + i * (cellWidth + gap);
            FillRect(ops, x, page.Top, cellWidth, cellHeight, 0.955, 0.957, 0.96);
            Text(ops, x + 6, page.Top + 4, cells[i].Label, 6.5, false, Muted);
            var size = 8.5;
            while (size > 6.5 && Measure(cells[i].Value, size, true) > cellWidth - 12)
            {
                size -= 0.5;
            }
            Text(ops, x + 6, page.Top + 13, cells[i].Value, size, true, Ink);
        }
        page.Top += cellHeight;

        if (!string.IsNullOrWhiteSpace(document.BannerLabel)
            || !string.IsNullOrWhiteSpace(document.BannerText))
        {
            page.Top += 6;
            const double bannerHeight = 20;
            FillRect(ops, MarginLeft, page.Top, ContentWidth, bannerHeight, 0.93, 0.94, 0.945);
            Line(ops, MarginLeft, page.Top + 0.6, MarginLeft, page.Top + bannerHeight - 0.6, 3, RuleStrong);
            var x = MarginLeft + 10;
            var label = document.BannerLabel ?? string.Empty;
            if (label.Length > 0)
            {
                Text(ops, x, page.Top + 5.5, label, 8, true, Ink);
                x += Measure(label, 8, true) + 8;
            }
            var banner = document.BannerText ?? string.Empty;
            if (banner.Length > 0)
            {
                var size = 8.0;
                while (size > 6.5 && Measure(banner, size, false) > PageWidth - MarginRight - 10 - x)
                {
                    size -= 0.5;
                }
                Text(ops, x, page.Top + 5.5, banner, size, false, Ink);
            }
            page.Top += bannerHeight;
        }
        page.Top += 8;
    }

    private static void DrawContinuationHeader(PageCanvas page, ReportDocumentResponse document)
    {
        Text(page.Ops, MarginLeft, ContentTop - 10, document.ShopName, 9, true, Ink);
        TextRight(
            page.Ops,
            PageWidth - MarginRight,
            ContentTop - 10,
            $"{document.Title.ToUpperInvariant()} · {document.Subject}",
            8.5,
            false,
            Muted);
        Line(page.Ops, MarginLeft, ContentTop, PageWidth - MarginRight, ContentTop, 0.7, RuleLight);
        page.Top = ContentTop + 8;
    }

    private static void DrawSection(
        DocumentLayout layout,
        ReportDocumentResponse document,
        ReportDocumentSectionResponse section)
    {
        if (section.Columns.Count == 0)
        {
            layout.Ensure(30, document);
            DrawSectionTitle(layout.Current, section, false);
            foreach (var row in section.Rows)
            {
                layout.Ensure(RowHeight, document);
                Text(
                    layout.Current.Ops,
                    MarginLeft,
                    layout.Current.Top + 2.5,
                    string.Join(" · ", row.Cells),
                    8.5,
                    false,
                    Ink);
                layout.Current.Top += RowHeight;
            }
            layout.Current.Top += 10;
            return;
        }

        var table = LayoutTable(section);
        layout.Ensure(18 + HeaderRowHeight + RowHeight, document);
        DrawSectionTitle(layout.Current, section, false);
        DrawHeaderRow(layout.Current, section, table);

        foreach (var row in section.Rows)
        {
            if (layout.Current.Remaining < RowHeight)
            {
                layout.NewPage(document);
                DrawSectionTitle(layout.Current, section, true);
                DrawHeaderRow(layout.Current, section, table);
            }
            DrawDataRow(layout.Current, table, row.Cells, row.Kind == "total");
        }

        if (section.Totals is not null && section.Totals.Count > 0)
        {
            if (layout.Current.Remaining < RowHeight)
            {
                layout.NewPage(document);
                DrawSectionTitle(layout.Current, section, true);
                DrawHeaderRow(layout.Current, section, table);
            }
            DrawDataRow(layout.Current, table, section.Totals, true);
        }

        Line(
            layout.Current.Ops,
            MarginLeft,
            layout.Current.Top,
            PageWidth - MarginRight,
            layout.Current.Top,
            0.8,
            RuleStrong);
        layout.Current.Top += 5;

        if (!string.IsNullOrWhiteSpace(section.FooterNote))
        {
            foreach (var noteLine in WrapText(section.FooterNote!, 8, false, ContentWidth))
            {
                if (layout.Current.Remaining < 10)
                {
                    layout.NewPage(document);
                }
                Text(layout.Current.Ops, MarginLeft, layout.Current.Top, noteLine, 8, false, Muted);
                layout.Current.Top += 10;
            }
        }
        layout.Current.Top += 9;
    }

    private static void DrawSectionTitle(
        PageCanvas page,
        ReportDocumentSectionResponse section,
        bool continuation)
    {
        var title = continuation ? $"{section.Title} · continued" : section.Title;
        Text(page.Ops, MarginLeft, page.Top, title, 10.5, true, Ink);
        if (!continuation && !string.IsNullOrWhiteSpace(section.Note))
        {
            TextRight(page.Ops, PageWidth - MarginRight, page.Top + 1.5, section.Note!, 8, false, Muted);
        }
        page.Top += 13;
        Line(page.Ops, MarginLeft, page.Top, PageWidth - MarginRight, page.Top, 0.7, RuleLight);
        page.Top += 5;
    }

    private static void DrawHeaderRow(
        PageCanvas page,
        ReportDocumentSectionResponse section,
        TableLayout table)
    {
        FillRect(page.Ops, MarginLeft, page.Top, ContentWidth, HeaderRowHeight, 0.945, 0.953, 0.957);
        var x = MarginLeft;
        for (var i = 0; i < section.Columns.Count; i++)
        {
            var cell = section.Columns[i].ToUpperInvariant();
            var size = table.Size;
            while (size > 5.5 && Measure(cell, size, true) > table.Widths[i] - 10)
            {
                size -= 0.25;
            }
            var textX = table.Right[i]
                ? x + table.Widths[i] - 5 - Measure(cell, size, true)
                : x + 5;
            Text(page.Ops, textX, page.Top + 3.5, cell, size, true, Ink);
            x += table.Widths[i];
        }
        page.Top += HeaderRowHeight;
    }

    private static void DrawDataRow(
        PageCanvas page,
        TableLayout table,
        List<string> cells,
        bool total)
    {
        if (total)
        {
            FillRect(page.Ops, MarginLeft, page.Top, ContentWidth, RowHeight, 0.965, 0.967, 0.97);
            Line(page.Ops, MarginLeft, page.Top + 0.4, PageWidth - MarginRight, page.Top + 0.4, 0.7, RuleStrong);
        }
        var x = MarginLeft;
        for (var i = 0; i < table.Widths.Length; i++)
        {
            var cell = i < cells.Count ? cells[i] : string.Empty;
            if (!string.IsNullOrWhiteSpace(cell))
            {
                var size = table.Size;
                while (size > 5.5 && Measure(cell, size, total) > table.Widths[i] - 10)
                {
                    size -= 0.25;
                }
                var textX = table.Right[i]
                    ? x + table.Widths[i] - 5 - Measure(cell, size, total)
                    : x + 5;
                Text(page.Ops, textX, page.Top + 2.5, cell, size, total, Ink);
            }
            x += table.Widths[i];
        }
        Line(
            page.Ops,
            MarginLeft,
            page.Top + RowHeight,
            PageWidth - MarginRight,
            page.Top + RowHeight,
            total ? 0.8 : 0.4,
            total ? RuleStrong : RuleLight);
        page.Top += RowHeight;
    }

    private static void DrawSignOff(DocumentLayout layout, ReportDocumentResponse document)
    {
        if (document.SignOff.Count == 0)
        {
            return;
        }
        layout.Ensure(48, document);
        layout.Current.Top += 2;
        Text(layout.Current.Ops, MarginLeft, layout.Current.Top, "Sign-off", 10.5, true, Ink);
        layout.Current.Top += 13;
        Line(
            layout.Current.Ops,
            MarginLeft,
            layout.Current.Top,
            PageWidth - MarginRight,
            layout.Current.Top,
            0.7,
            RuleLight);
        layout.Current.Top += 6;

        const double gap = 6;
        const double cardHeight = 30;
        var perRow = Math.Min(3, document.SignOff.Count);
        var cardWidth = (ContentWidth - gap * (perRow - 1)) / perRow;
        for (var i = 0; i < document.SignOff.Count; i += perRow)
        {
            var batch = document.SignOff.Skip(i).Take(perRow).ToList();
            layout.Ensure(cardHeight, document);
            for (var j = 0; j < batch.Count; j++)
            {
                var item = batch[j];
                var x = MarginLeft + j * (cardWidth + gap);
                FillRect(layout.Current.Ops, x, layout.Current.Top, cardWidth, cardHeight, 0.955, 0.957, 0.96);
                Text(
                    layout.Current.Ops,
                    x + 6,
                    layout.Current.Top + 3.5,
                    item.Label,
                    6.5,
                    false,
                    Muted);
                var valueSize = 9.5;
                while (valueSize > 7 && Measure(item.Value, valueSize, true) > cardWidth - 12)
                {
                    valueSize -= 0.5;
                }
                Text(
                    layout.Current.Ops,
                    x + 6,
                    layout.Current.Top + 11,
                    item.Value,
                    valueSize,
                    true,
                    Ink);
                if (!string.IsNullOrWhiteSpace(item.Basis))
                {
                    var basisSize = 7.5;
                    while (basisSize > 6 && Measure(item.Basis, basisSize, false) > cardWidth - 12)
                    {
                        basisSize -= 0.25;
                    }
                    Text(
                        layout.Current.Ops,
                        x + 6,
                        layout.Current.Top + 21,
                        item.Basis,
                        basisSize,
                        false,
                        Muted);
                }
            }
            layout.Current.Top += cardHeight + gap;
        }
    }

    private static void DrawFooter(
        PageCanvas page,
        ReportDocumentResponse document,
        int pageNumber,
        int pageCount)
    {
        var top = PageHeight - 42;
        Line(page.Ops, MarginLeft, top - 7, PageWidth - MarginRight, top - 7, 0.5, RuleLight);
        Text(page.Ops, MarginLeft, top, document.FooterLeft, 7.5, false, Muted);
        TextRight(
            page.Ops,
            PageWidth - MarginRight,
            top,
            FooterRight(document.FooterRight, pageNumber, pageCount),
            7.5,
            false,
            Muted);
    }

    private static string FooterRight(string footerRight, int pageNumber, int pageCount)
    {
        if (pageCount <= 1)
        {
            return footerRight;
        }
        var marker = footerRight.LastIndexOf("page ", StringComparison.Ordinal);
        var prefix = marker >= 0 ? footerRight[..marker].TrimEnd(' ', '·') : footerRight;
        return prefix.Length == 0
            ? $"page {pageNumber} of {pageCount}"
            : $"{prefix} · page {pageNumber} of {pageCount}";
    }

    private static TableLayout LayoutTable(ReportDocumentSectionResponse section)
    {
        var count = section.Columns.Count;
        var right = new bool[count];
        for (var i = 1; i < count; i++)
        {
            right[i] = ReportDocumentRenderer.IsNumericColumn(section, i);
        }

        foreach (var size in new[] { 8.5, 8.0, 7.5, 7.0, 6.5 })
        {
            var natural = NaturalWidths(section, size);
            var total = natural.Sum();
            if (total <= ContentWidth)
            {
                var scale = ContentWidth / total;
                return new TableLayout(
                    natural.Select(width => width * scale).ToArray(),
                    right,
                    size);
            }
        }

        var smallest = NaturalWidths(section, 6.5);
        var smallestTotal = smallest.Sum();
        var fitted = smallest
            .Select(width => Math.Max(18, width * ContentWidth / smallestTotal))
            .ToArray();
        var fittedTotal = fitted.Sum();
        if (fittedTotal > ContentWidth)
        {
            var scale = ContentWidth / fittedTotal;
            fitted = fitted.Select(width => width * scale).ToArray();
        }
        return new TableLayout(fitted, right, 6.5);
    }

    private static double[] NaturalWidths(ReportDocumentSectionResponse section, double size)
    {
        var widths = new double[section.Columns.Count];
        for (var i = 0; i < widths.Length; i++)
        {
            widths[i] = Math.Max(20, Measure(section.Columns[i], size, true) + 10);
        }
        foreach (var row in section.Rows)
        {
            for (var i = 0; i < widths.Length; i++)
            {
                var cell = i < row.Cells.Count ? row.Cells[i] : string.Empty;
                widths[i] = Math.Max(widths[i], Measure(cell, size, row.Kind == "total") + 10);
            }
        }
        if (section.Totals is not null)
        {
            for (var i = 0; i < widths.Length; i++)
            {
                var cell = i < section.Totals.Count ? section.Totals[i] : string.Empty;
                widths[i] = Math.Max(widths[i], Measure(cell, size, true) + 10);
            }
        }
        return widths;
    }

    private static IEnumerable<string> WrapText(string text, double size, bool bold, double maxWidth)
    {
        var words = text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var line = new StringBuilder();
        foreach (var word in words)
        {
            var candidate = line.Length == 0 ? word : string.Concat(line, " ", word);
            if (line.Length > 0 && Measure(candidate, size, bold) > maxWidth)
            {
                yield return line.ToString();
                line.Clear();
                line.Append(word);
            }
            else
            {
                line.Clear();
                line.Append(candidate);
            }
        }
        if (line.Length > 0)
        {
            yield return line.ToString();
        }
    }

    private static double Measure(string text, double size, bool bold)
    {
        var widths = bold ? HelveticaBoldWidths : HelveticaWidths;
        var total = 0;
        foreach (var ch in text)
        {
            total += ch >= 32 && ch <= 126 ? widths[ch - 32] : NonAsciiWidth(ch);
        }
        return total * size / 1000.0;
    }

    private static int NonAsciiWidth(char c) => c switch
    {
        '·' => 278,
        '–' or '—' => 556,
        '−' => 584,
        '‘' or '’' => 222,
        '“' or '”' => 333,
        '…' => 1000,
        '•' => 350,
        '¢' or '£' or '¥' => 556,
        '\u00a0' => 278,
        _ => 556,
    };

    private static void Text(
        List<string> ops,
        double x,
        double top,
        string text,
        double size,
        bool bold,
        double gray)
    {
        if (string.IsNullOrEmpty(text))
        {
            return;
        }
        var baseline = PageHeight - top - size * 0.8;
        var font = bold ? "/F2" : "/F1";
        ops.Add(FormattableString.Invariant(
            $"BT {font} {size:0.##} Tf {gray:0.###} {gray:0.###} {gray:0.###} rg 1 0 0 1 {x:0.##} {baseline:0.##} Tm ({EscapePdf(text)}) Tj ET"));
    }

    private static void TextRight(
        List<string> ops,
        double right,
        double top,
        string text,
        double size,
        bool bold,
        double gray)
    {
        Text(ops, right - Measure(text, size, bold), top, text, size, bold, gray);
    }

    private static void Line(
        List<string> ops,
        double x1,
        double top1,
        double x2,
        double top2,
        double width,
        double gray)
    {
        ops.Add(FormattableString.Invariant(
            $"q {gray:0.###} {gray:0.###} {gray:0.###} RG {width:0.##} w {x1:0.##} {PageHeight - top1:0.##} m {x2:0.##} {PageHeight - top2:0.##} l S Q"));
    }

    private static void FillRect(
        List<string> ops,
        double x,
        double top,
        double width,
        double height,
        double red,
        double green,
        double blue)
    {
        ops.Add(FormattableString.Invariant(
            $"q {red:0.###} {green:0.###} {blue:0.###} rg {x:0.##} {PageHeight - (top + height):0.##} {width:0.##} {height:0.##} re f Q"));
    }

    private static string EscapePdf(string text)
    {
        var builder = new StringBuilder(text.Length + 8);
        foreach (var c in text)
        {
            switch (c)
            {
                case '(':
                    builder.Append("\\(");
                    break;
                case ')':
                    builder.Append("\\)");
                    break;
                case '\\':
                    builder.Append("\\\\");
                    break;
                case '\n':
                case '\r':
                    builder.Append(' ');
                    break;
                default:
                    var code = WinAnsiCode(c);
                    if (code >= 32 && code <= 126)
                    {
                        builder.Append((char)code);
                    }
                    else
                    {
                        builder.Append('\\')
                            .Append(Convert.ToString(code, 8).PadLeft(3, '0'));
                    }
                    break;
            }
        }
        return builder.ToString();
    }

    private static byte WinAnsiCode(char c) => c switch
    {
        '¢' => 0xA2,
        '£' => 0xA3,
        '¥' => 0xA5,
        '–' => 0x96,
        '—' => 0x97,
        '‘' => 0x91,
        '’' => 0x92,
        '“' => 0x93,
        '”' => 0x94,
        '•' => 0x95,
        '…' => 0x85,
        '−' => 0x2D,
        _ => c <= 0xFF ? (byte)c : (byte)'?',
    };

    private static byte[] Write(List<PageCanvas> pages)
    {
        var objects = new List<byte[]>
        {
            Ascii("<< /Type /Catalog /Pages 2 0 R >>"),
            Array.Empty<byte>(),
            Ascii("<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica /Encoding /WinAnsiEncoding >>"),
            Ascii("<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica-Bold /Encoding /WinAnsiEncoding >>"),
        };
        var pageObjectNumbers = new List<int>();
        foreach (var page in pages)
        {
            var content = Latin1(string.Join("\n", page.Ops) + "\n");
            var contentNumber = objects.Count + 1;
            objects.Add(BuildStream(content));
            var pageNumber = objects.Count + 1;
            pageObjectNumbers.Add(pageNumber);
            objects.Add(Ascii(
                $"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 {(int)PageWidth} {(int)PageHeight}] " +
                $"/Resources << /Font << /F1 3 0 R /F2 4 0 R >> >> /Contents {contentNumber} 0 R >>"));
        }
        var kids = string.Join(" ", pageObjectNumbers.Select(number => $"{number} 0 R"));
        objects[1] = Ascii($"<< /Type /Pages /Kids [{kids}] /Count {pageObjectNumbers.Count} >>");
        return WritePdf(objects);
    }

    private static byte[] BuildStream(byte[] content)
    {
        var header = Ascii($"<< /Length {content.Length} >>\nstream\n");
        var footer = Ascii("\nendstream");
        var result = new byte[header.Length + content.Length + footer.Length];
        Buffer.BlockCopy(header, 0, result, 0, header.Length);
        Buffer.BlockCopy(content, 0, result, header.Length, content.Length);
        Buffer.BlockCopy(footer, 0, result, header.Length + content.Length, footer.Length);
        return result;
    }

    private static byte[] WritePdf(List<byte[]> objects)
    {
        using var stream = new MemoryStream();
        var offsets = new List<long> { 0 };
        Write(stream, Ascii("%PDF-1.4\n%"));
        stream.Write(new byte[] { 0xE2, 0xE3, 0xCF, 0xD3 }, 0, 4);
        Write(stream, Ascii("\n"));
        for (var i = 0; i < objects.Count; i++)
        {
            offsets.Add(stream.Position);
            Write(stream, Ascii($"{i + 1} 0 obj\n"));
            Write(stream, objects[i]);
            Write(stream, Ascii("\nendobj\n"));
        }
        var xrefPosition = stream.Position;
        Write(stream, Ascii($"xref\n0 {objects.Count + 1}\n"));
        Write(stream, Ascii("0000000000 65535 f \n"));
        for (var i = 1; i < offsets.Count; i++)
        {
            Write(stream, Ascii($"{offsets[i]:0000000000} 00000 n \n"));
        }
        Write(stream, Ascii($"trailer\n<< /Size {objects.Count + 1} /Root 1 0 R >>\nstartxref\n{xrefPosition}\n%%EOF\n"));
        return stream.ToArray();
    }

    private static void Write(Stream stream, byte[] bytes) => stream.Write(bytes, 0, bytes.Length);

    private static byte[] Ascii(string text) => Encoding.ASCII.GetBytes(text);

    private static byte[] Latin1(string text) => Encoding.Latin1.GetBytes(text);
}
