using System.Globalization;
using System.Net;
using System.Text;

namespace Tsdm.Core;

/// <summary>A pie-chart slice with its formatted value.</summary>
public sealed record ReportSlice(string Label, double Value, string FormattedValue);

/// <summary>One report block with every text resolved for display (P2-016 §4).</summary>
public sealed record ReportPageBlock(
    ReportBlock Source,
    string? Title,
    IReadOnlyList<(string Label, string Value)> Pairs,
    IReadOnlyList<string> Headers,
    IReadOnlyList<IReadOnlyList<object?>> Rows,
    IReadOnlyList<ReportSlice> Slices)
{
    public ReportBlockKind Kind => Source.Kind;

    public string FormatCell(int row, int column, CultureInfo culture) =>
        ReportValueFormatter.Format(Rows[row][column], Source.Items[column].Format, culture);
}

/// <summary>Display model of a report run, shared by the viewer and the HTML, CSV and print exports.</summary>
public sealed record ReportPage(
    string Title,
    string Subtitle,
    string? Database,
    string? Message,
    IReadOnlyList<ReportPageBlock> Blocks)
{
    /// <summary>Resolves texts and values. <paramref name="text"/> maps resource keys to display text;
    /// <paramref name="permissionMessage"/> receives the permission name and the server message.</summary>
    public static ReportPage Build(ReportDefinition definition, ReportContext context, ReportData data,
        Func<string, string> text, Func<string, string, string> subtitle,
        Func<string, string, string> permissionMessage, CultureInfo culture)
    {
        ArgumentNullException.ThrowIfNull(definition);
        ArgumentNullException.ThrowIfNull(data);
        var title = text(definition.Title);
        var heading = subtitle(context.Server, data.Timestamp.ToString("G", culture));
        if (data.Outcome == ReportOutcome.PermissionDenied)
            return new(title, heading, context.Database,
                permissionMessage(definition.Permission, data.Message ?? string.Empty), []);

        var blocks = new List<ReportPageBlock>();
        foreach (var block in definition.Blocks)
        {
            var blockTitle = block.Title is { Length: > 0 } key ? text(key) : null;
            var table = data.Table(block.Query);
            var rowCount = table?.Rows.Count ?? 0;
            switch (block.Kind)
            {
                case ReportBlockKind.Heading:
                    blocks.Add(new(block, blockTitle, [], [], [], []));
                    break;
                case ReportBlockKind.KeyValue:
                    blocks.Add(new(block, blockTitle,
                        block.Items.Select(field => (text(field.Label), rowCount > 0
                            ? ReportValueFormatter.Format(table!.Value(0, field.Column), field.Format, culture)
                            : string.Empty)).ToArray(),
                        [], [], []));
                    break;
                case ReportBlockKind.Table:
                    var rows = new List<IReadOnlyList<object?>>(rowCount);
                    for (var row = 0; row < rowCount; row++)
                        rows.Add(block.Items.Select(field => table!.Value(row, field.Column)).ToArray());
                    blocks.Add(new(block, blockTitle, [], block.Items.Select(field => text(field.Label)).ToArray(), rows, []));
                    break;
                case ReportBlockKind.PieChart:
                    var slices = new List<ReportSlice>(rowCount);
                    for (var row = 0; row < rowCount; row++)
                    {
                        var value = table!.Value(row, block.ValueColumn!);
                        if (!ReportValueFormatter.TryNumber(value, out var number) || number <= 0)
                            continue;
                        var label = ReportValueFormatter.Format(table.Value(row, block.LabelColumn!), ReportValueFormat.Text, culture);
                        // Labels named by the block's resource keys are localized (ADR-0002); other labels are data.
                        if (block.SliceLabelKeys.Contains(label, StringComparer.Ordinal))
                            label = text(label);
                        slices.Add(new(label,
                            (double)number, ReportValueFormatter.Format(value,
                            number == decimal.Truncate(number) ? ReportValueFormat.Integer : ReportValueFormat.Decimal, culture)));
                    }
                    blocks.Add(new(block, blockTitle, [], [], [], slices));
                    break;
            }
        }
        return new(title, heading, context.Database, null, blocks);
    }

    /// <summary>Slice colors shared by the viewer and HTML export.</summary>
    public static IReadOnlyList<string> SliceColors { get; } =
        ["#3B7DD8", "#E8833A", "#4BA567", "#C8475B", "#8A63C9", "#2EA6A6", "#C9A227", "#7A8794", "#D46BB0", "#5E9E2F"];

    /// <summary>Writes a self-contained HTML document: inline styles and inline SVG charts, no scripts and
    /// no external references (P2-016 §5 Export ▸ HTML..., acceptance criterion 6).</summary>
    public string ToHtml(CultureInfo culture, string emptyText)
    {
        var html = new StringBuilder();
        html.Append("<!DOCTYPE html>\n<html lang=\"").Append(Encode(culture.TwoLetterISOLanguageName))
            .Append("\">\n<head>\n<meta charset=\"utf-8\">\n<title>").Append(Encode(Title)).Append("</title>\n<style>\n")
            .Append("body{font-family:sans-serif;margin:24px;color:#1f1f1f;background:#fff}")
            .Append("h1{font-size:1.5em;margin:0}h2{font-size:1.15em;margin:20px 0 6px}")
            .Append(".subtitle{color:#555;margin:2px 0 16px}.database{float:right;color:#555}")
            .Append(".message{border:1px solid #d9a400;background:#fff8e1;padding:10px}")
            .Append("dl{display:grid;grid-template-columns:max-content auto;gap:4px 16px}dt{font-weight:bold}dd{margin:0}")
            .Append("table{border-collapse:collapse}th,td{border:1px solid #ccc;padding:3px 8px;text-align:left}")
            .Append("th{background:#eef1f5}.chart{display:flex;align-items:center;gap:16px}")
            .Append(".legend{list-style:none;padding:0}.swatch{display:inline-block;width:10px;height:10px;margin-right:6px}")
            .Append("\n</style>\n</head>\n<body>\n");
        if (Database is { Length: > 0 })
            html.Append("<div class=\"database\">[").Append(Encode(Database)).Append("]</div>\n");
        html.Append("<h1>").Append(Encode(Title)).Append("</h1>\n<p class=\"subtitle\">").Append(Encode(Subtitle)).Append("</p>\n");
        if (Message != null)
            html.Append("<p class=\"message\">").Append(Encode(Message)).Append("</p>\n");

        foreach (var block in Blocks)
        {
            if (block.Title != null)
                html.Append("<h2>").Append(Encode(block.Title)).Append("</h2>\n");
            switch (block.Kind)
            {
                case ReportBlockKind.KeyValue:
                    html.Append("<dl>");
                    foreach (var (label, value) in block.Pairs)
                        html.Append("<dt>").Append(Encode(label)).Append("</dt><dd>").Append(Encode(value)).Append("</dd>");
                    html.Append("</dl>\n");
                    break;
                case ReportBlockKind.Table:
                    html.Append("<table>\n<tr>");
                    foreach (var header in block.Headers)
                        html.Append("<th>").Append(Encode(header)).Append("</th>");
                    html.Append("</tr>\n");
                    for (var row = 0; row < block.Rows.Count; row++)
                    {
                        html.Append("<tr>");
                        for (var column = 0; column < block.Headers.Count; column++)
                            html.Append("<td>").Append(Encode(block.FormatCell(row, column, culture))).Append("</td>");
                        html.Append("</tr>\n");
                    }
                    if (block.Rows.Count == 0)
                        html.Append("<tr><td colspan=\"").Append(Math.Max(1, block.Headers.Count).ToString(CultureInfo.InvariantCulture))
                            .Append("\">").Append(Encode(emptyText)).Append("</td></tr>\n");
                    html.Append("</table>\n");
                    break;
                case ReportBlockKind.PieChart:
                    AppendPie(html, block.Slices, emptyText);
                    break;
            }
        }
        html.Append("</body>\n</html>\n");
        return html.ToString();
    }

    /// <summary>Writes every table block as CSV, each preceded by its title and separated by a blank line
    /// (P2-016 §5 Export ▸ CSV (tables only)...).</summary>
    public string ToCsv(CultureInfo culture)
    {
        var separator = GridResultExport.CsvSeparator(culture);
        var csv = new StringBuilder();
        foreach (var block in Blocks.Where(block => block.Kind == ReportBlockKind.Table))
        {
            if (csv.Length > 0)
                csv.Append("\r\n");
            if (block.Title != null)
                csv.Append(Quote(block.Title, separator)).Append("\r\n");
            csv.AppendJoin(separator, block.Headers.Select(header => Quote(header, separator))).Append("\r\n");
            for (var row = 0; row < block.Rows.Count; row++)
            {
                csv.AppendJoin(separator, Enumerable.Range(0, block.Headers.Count)
                    .Select(column => Quote(block.FormatCell(row, column, culture), separator)));
                csv.Append("\r\n");
            }
        }
        return csv.ToString();
    }

    /// <summary>Plain-text layout used by Print and PDF export.</summary>
    public string ToText(CultureInfo culture, string emptyText)
    {
        var text = new StringBuilder();
        text.Append(Title);
        if (Database is { Length: > 0 })
            text.Append("  [").Append(Database).Append(']');
        text.Append('\n').Append(Subtitle).Append('\n');
        if (Message != null)
            text.Append('\n').Append(Message).Append('\n');
        foreach (var block in Blocks)
        {
            text.Append('\n');
            if (block.Title != null)
                text.Append(block.Title).Append('\n');
            switch (block.Kind)
            {
                case ReportBlockKind.KeyValue:
                    foreach (var (label, value) in block.Pairs)
                        text.Append(label).Append(": ").Append(value).Append('\n');
                    break;
                case ReportBlockKind.Table:
                    var cells = Enumerable.Range(0, block.Rows.Count)
                        .Select(row => Enumerable.Range(0, block.Headers.Count).Select(column => block.FormatCell(row, column, culture)).ToArray())
                        .ToArray();
                    var widths = block.Headers.Select((header, column) =>
                        cells.Select(row => row[column].Length).Append(header.Length).Max()).ToArray();
                    text.AppendJoin("  ", block.Headers.Select((header, column) => header.PadRight(widths[column])).ToArray()).Append('\n');
                    text.AppendJoin("  ", widths.Select(width => new string('-', width))).Append('\n');
                    foreach (var row in cells)
                        text.AppendJoin("  ", row.Select((cell, column) => cell.PadRight(widths[column]))).Append('\n');
                    if (cells.Length == 0)
                        text.Append(emptyText).Append('\n');
                    break;
                case ReportBlockKind.PieChart:
                    var total = block.Slices.Sum(slice => slice.Value);
                    foreach (var slice in block.Slices)
                        text.Append(slice.Label).Append(": ").Append(slice.FormattedValue).Append(" (")
                            .Append((slice.Value / total).ToString("P1", culture)).Append(")\n");
                    if (block.Slices.Count == 0)
                        text.Append(emptyText).Append('\n');
                    break;
            }
        }
        return text.ToString();
    }

    private static void AppendPie(StringBuilder html, IReadOnlyList<ReportSlice> slices, string emptyText)
    {
        if (slices.Count == 0)
        {
            html.Append("<p>").Append(Encode(emptyText)).Append("</p>\n");
            return;
        }

        var total = slices.Sum(slice => slice.Value);
        html.Append("<div class=\"chart\"><svg xmlns=\"http://www.w3.org/2000/svg\" width=\"160\" height=\"160\" viewBox=\"-1 -1 2 2\">");
        double start = 0;
        for (var i = 0; i < slices.Count; i++)
        {
            var color = SliceColors[i % SliceColors.Count];
            var fraction = slices[i].Value / total;
            if (fraction >= 0.999999)
            {
                html.Append("<circle r=\"1\" fill=\"").Append(color).Append("\"/>");
                break;
            }
            var end = start + fraction;
            html.Append(CultureInfo.InvariantCulture, $"<path d=\"M0 0 L{Math.Sin(start * 2 * Math.PI):0.#####} {-Math.Cos(start * 2 * Math.PI):0.#####} A1 1 0 {(fraction > 0.5 ? 1 : 0)} 1 {Math.Sin(end * 2 * Math.PI):0.#####} {-Math.Cos(end * 2 * Math.PI):0.#####} Z\" fill=\"{color}\"/>");
            start = end;
        }
        html.Append("</svg><ul class=\"legend\">");
        for (var i = 0; i < slices.Count; i++)
            html.Append("<li><span class=\"swatch\" style=\"background:").Append(SliceColors[i % SliceColors.Count]).Append("\"></span>")
                .Append(Encode(slices[i].Label)).Append(": ").Append(Encode(slices[i].FormattedValue)).Append("</li>");
        html.Append("</ul></div>\n");
    }

    private static string Encode(string value) => WebUtility.HtmlEncode(value);

    private static string Quote(string value, char separator) =>
        value.IndexOfAny([separator, '"', '\n', '\r']) >= 0
            ? $"\"{value.Replace("\"", "\"\"", StringComparison.Ordinal)}\""
            : value;
}
