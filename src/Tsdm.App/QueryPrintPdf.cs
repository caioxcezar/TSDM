using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.TextFormatting;
using Avalonia.Skia.Helpers;
using Avalonia.Threading;
using SkiaSharp;
using Tsdm.Core;

namespace Tsdm.App;

internal sealed record PrintGridData(IReadOnlyList<string> Headers, IReadOnlyList<double> Widths,
    int RowCount, Func<int, IReadOnlyList<string?>> ReadRow);

internal sealed record QueryPrintSource(string? Text, int TabSize = 4, bool SupportsLineNumbers = false,
    PrintGridData? Grid = null);

internal sealed record QueryPageSetup(bool Letter = false, bool Landscape = false, double Margin = 36)
{
    internal string Media => Letter ? "Letter" : "A4";

    internal Size Size
    {
        get
        {
            var portrait = Letter ? new Size(612, 792) : new Size(595.28, 841.89);
            return Landscape ? new Size(portrait.Height, portrait.Width) : portrait;
        }
    }
}

internal static class QueryPrintPdf
{
    internal static async Task WriteAsync(Stream output, QueryPrintSource source, QueryPageSetup setup,
        Typeface typeface, double fontSize, bool lineNumbers, Func<bool> canceled)
    {
        using var pdf = SKDocument.CreatePdf(output) ?? throw new IOException();
        var size = setup.Size;
        var margin = setup.Margin;
        var width = size.Width - 2 * margin;
        var ink = GetPrintBrush("PrintInkBrush");
        var bottom = size.Height - margin;
        if (source.Grid is { } grid)
            await WriteGridAsync(grid);
        else
            await WriteTextAsync(source.Text ?? string.Empty);
        pdf.Close();

        async Task RenderPageAsync(Action<DrawingContext> draw)
        {
            if (canceled())
                throw new OperationCanceledException();

            var page = new PrintablePage(draw);
            page.Measure(size);
            page.Arrange(new Rect(size));
            var canvas = pdf.BeginPage((float)size.Width, (float)size.Height);
            await DrawingContextHelper.RenderAsync(canvas, page, new Rect(size), new Vector(72, 72));
            pdf.EndPage();
            await Dispatcher.Yield(DispatcherPriority.Background);
        }

        TextLayout Format(string value, double maxWidth = double.PositiveInfinity, bool wrap = false, bool bold = false) =>
            new(value, bold ? new Typeface(typeface.FontFamily, typeface.Style, FontWeight.Bold) : typeface,
                fontSize, ink, textWrapping: wrap ? TextWrapping.Wrap : TextWrapping.NoWrap,
                textTrimming: wrap ? TextTrimming.None : TextTrimming.CharacterEllipsis, maxWidth: maxWidth);

        async Task WriteTextAsync(string text)
        {
            using var sample = Format("0");
            int lineCount = 1;
            if (lineNumbers && source.SupportsLineNumbers)
            {
                for (int index = 0; index < text.Length; index++)
                {
                    if (text[index] == '\r' || (text[index] == '\n' && (index == 0 || text[index - 1] != '\r')))
                        lineCount++;
                }
            }

            var numberWidth = lineNumbers && source.SupportsLineNumbers
                ? (lineCount.ToString(CultureInfo.InvariantCulture).Length + 2) * sample.WidthIncludingTrailingWhitespace
                : 0;
            using var lines = LayoutLines().GetEnumerator();
            bool more = lines.MoveNext();
            while (more)
            {
                await RenderPageAsync(context =>
                {
                    double y = margin;
                    while (more)
                    {
                        var (line, number) = lines.Current;
                        if (y > margin && y + line.Height > bottom)
                            break;
                        if (numberWidth > 0 && number != null)
                        {
                            using var label = Format(number.Value.ToString(CultureInfo.InvariantCulture));
                            label.Draw(context, new Point(margin, y));
                        }
                        line.Draw(context, new Point(margin + numberWidth, y));
                        y += line.Height;
                        more = lines.MoveNext();
                    }
                });
            }

            IEnumerable<(TextLine Line, int? Number)> LayoutLines()
            {
                using var reader = new StringReader(text);
                int number = 1;
                do
                {
                    string value = reader.ReadLine() ?? string.Empty;
                    using var paragraph = Format(ExpandTabs(value, source.TabSize), width - numberWidth, wrap: true);
                    for (int i = 0; i < paragraph.TextLines.Count; i++)
                        yield return (paragraph.TextLines[i], i == 0 ? number : null);
                    number++;
                }
                while (reader.Peek() >= 0 || number <= lineCount);
            }
        }

        async Task WriteGridAsync(PrintGridData grid)
        {
            using var sample = Format("0", bold: true);
            const double padding = 4;
            var rowHeight = sample.Height + 2 * padding;
            int rowsPerPage = Math.Max(1, (int)((bottom - margin) / rowHeight) - 1);
            var widths = grid.Widths.Select(value => Math.Clamp(value, 36, width)).ToArray();
            var rule = new Pen(GetPrintBrush("PrintGridRuleBrush"), 0.5);
            var headerFill = GetPrintBrush("PrintGridHeaderBrush");
            for (int first = 0; first < widths.Length;)
            {
                int end = first;
                double bandWidth = 0;
                while (end < widths.Length && bandWidth + widths[end] <= width)
                    bandWidth += widths[end++];

                int rowStart = 0;
                do
                {
                    int rowEnd = (int)Math.Min(grid.RowCount, (long)rowStart + rowsPerPage);
                    await RenderPageAsync(layout =>
                    {
                        DrawRow(layout, grid.Headers, margin, header: true);
                        for (int row = rowStart; row < rowEnd; row++)
                            DrawRow(layout, grid.ReadRow(row), margin + (row - rowStart + 1) * rowHeight, header: false);
                    });
                    rowStart = rowEnd;
                }
                while (rowStart < grid.RowCount);

                void DrawRow(DrawingContext layout, IReadOnlyList<string?> cells, double y, bool header)
                {
                    double x = margin;
                    for (int index = first; index < end; index++)
                    {
                        double cellWidth = widths[index];
                        var rect = new Rect(x, y, cellWidth, rowHeight);
                        layout.DrawRectangle(header ? headerFill : null, rule, rect);
                        using var clip = layout.PushClip(rect);
                        var value = ResultGridSurface.CellText(cells[index] ?? ResultGridLayout.NullText);
                        using var cell = Format(value, cellWidth - 2 * padding, bold: header);
                        cell.Draw(layout, new Point(x + padding, y + padding));
                        x += cellWidth;
                    }
                }

                first = end;
            }
        }
    }

    private static IBrush GetPrintBrush(string key) =>
        (IBrush)Application.Current!.FindResource(key)!;

    private sealed class PrintablePage(Action<DrawingContext> draw) : Control
    {
        public override void Render(DrawingContext context) => draw(context);
    }

    private static string ExpandTabs(string value, int tabSize)
    {
        if (!value.Contains('\t', StringComparison.Ordinal))
            return value;
        var expanded = new System.Text.StringBuilder(value.Length);
        foreach (char character in value)
        {
            if (character == '\t')
                expanded.Append(' ', tabSize - expanded.Length % tabSize);
            else
                expanded.Append(character);
        }
        return expanded.ToString();
    }
}
