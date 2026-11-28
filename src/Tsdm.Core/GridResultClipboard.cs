using System.Text;

namespace Tsdm.Core;

/// <summary>Formats a <see cref="ResultGridSelection"/> as tab-delimited clipboard text
/// (RS-002 §7 Clipboard format).</summary>
public static class GridResultClipboard
{
    /// <summary>Formats the selected cells of <paramref name="rows"/> as TAB-separated columns
    /// and CR LF-separated rows with no trailing line break.</summary>
    public static string Format(
        ResultGridSelection selection,
        IReadOnlyList<string> headers,
        ResultRowStore rows,
        bool includeHeaders = false,
        bool retainLineBreaks = false,
        CancellationToken cancellationToken = default) =>
        Format(selection, headers, rows.Read, includeHeaders, retainLineBreaks, cancellationToken);

    /// <summary>Formats the selected cells read via <paramref name="readRow"/> as TAB-separated
    /// columns and CR LF-separated rows with no trailing line break. Non-contiguous selections
    /// project onto the sorted set of selected rows × selected columns with unselected cells
    /// left empty (RS-002 §7.5).</summary>
    public static string Format(
        ResultGridSelection selection,
        IReadOnlyList<string> headers,
        Func<int, IReadOnlyList<string?>> readRow,
        bool includeHeaders = false,
        bool retainLineBreaks = false,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(selection);
        ArgumentNullException.ThrowIfNull(headers);
        ArgumentNullException.ThrowIfNull(readRow);

        var ranges = selection.Ranges;
        if (ranges.Count == 0)
            return string.Empty;

        var rowIntervals = MergeRowIntervals(ranges);
        var columns = CollectColumns(ranges);
        bool singleRange = ranges.Count == 1;

        var builder = new StringBuilder();
        bool wroteLine = false;

        if (includeHeaders)
        {
            for (int i = 0; i < columns.Length; i++)
            {
                if (i > 0)
                    builder.Append('\t');
                builder.Append(Sanitize(headers[columns[i]], retainLineBreaks));
            }
            wroteLine = true;
        }

        int processedRows = 0;
        foreach (var (topRow, bottomRow) in rowIntervals)
        {
            for (int row = topRow; row <= bottomRow; row++)
            {
                if ((processedRows++ & 1023) == 0)
                    cancellationToken.ThrowIfCancellationRequested();

                if (wroteLine)
                    builder.Append("\r\n");

                var values = readRow(row);
                for (int i = 0; i < columns.Length; i++)
                {
                    if (i > 0)
                        builder.Append('\t');
                    int column = columns[i];
                    if (!singleRange && !selection.IsSelected(row, column))
                        continue;
                    var value = values[column] ?? ResultGridLayout.NullText;
                    builder.Append(Sanitize(value, retainLineBreaks));
                }

                wroteLine = true;
            }
        }

        return builder.ToString();
    }

    private static string Sanitize(string value, bool retainLineBreaks)
    {
        if (!retainLineBreaks && value.AsSpan().IndexOfAny('\r', '\n', '\t') >= 0)
            return value.Replace('\r', ' ').Replace('\n', ' ').Replace('\t', ' ');
        return value;
    }

    private static List<(int Top, int Bottom)> MergeRowIntervals(IReadOnlyList<GridCellRange> ranges)
    {
        if (ranges.Count == 1)
            return [(ranges[0].TopRow, ranges[0].BottomRow)];

        var intervals = new List<(int Top, int Bottom)>(ranges.Count);
        for (int i = 0; i < ranges.Count; i++)
            intervals.Add((ranges[i].TopRow, ranges[i].BottomRow));
        intervals.Sort(static (a, b) => a.Top != b.Top ? a.Top.CompareTo(b.Top) : a.Bottom.CompareTo(b.Bottom));

        var merged = new List<(int Top, int Bottom)>(intervals.Count) { intervals[0] };
        for (int i = 1; i < intervals.Count; i++)
        {
            var current = intervals[i];
            var last = merged[^1];
            if (current.Top <= last.Bottom + 1)
                merged[^1] = (last.Top, Math.Max(last.Bottom, current.Bottom));
            else
                merged.Add(current);
        }
        return merged;
    }

    private static int[] CollectColumns(IReadOnlyList<GridCellRange> ranges)
    {
        if (ranges.Count == 1)
        {
            var r = ranges[0];
            var single = new int[r.RightColumn - r.LeftColumn + 1];
            for (int i = 0; i < single.Length; i++)
                single[i] = r.LeftColumn + i;
            return single;
        }

        var columnSet = new SortedSet<int>();
        for (int i = 0; i < ranges.Count; i++)
        {
            var r = ranges[i];
            for (int c = r.LeftColumn; c <= r.RightColumn; c++)
                columnSet.Add(c);
        }
        return [.. columnSet];
    }
}
