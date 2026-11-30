using System.Text;

namespace Tsdm.Core;

/// <summary>One line segment in an existing rectangular selection, using 0-based document offsets
/// and a 0-based target visual column for virtual-space padding.</summary>
public readonly record struct RectangularSelectionSegment(
    int LineOffset,
    string LineText,
    int StartOffset,
    int Length,
    int TargetVisualColumn);

/// <summary>Computed document edits and final caret location for a rectangular paste operation.</summary>
public readonly record struct RectangularPastePlan(
    IReadOnlyList<TextEdit> Edits,
    int FinalLineOffsetIndex,
    int FinalColumn);

/// <summary>Pure text helpers for QE-002 rectangular (column/box) selection copy and paste.</summary>
public static class RectangularSelectionText
{
    /// <summary>Formats the selected slices of a rectangular selection for clipboard copy,
    /// preserving every row (including leading, middle, and trailing empty slices).</summary>
    public static string FormatCopy(IReadOnlyList<string> lineSlices, string newLine)
    {
        ArgumentNullException.ThrowIfNull(lineSlices);
        ArgumentNullException.ThrowIfNull(newLine);
        if (lineSlices.Count == 0)
            return string.Empty;

        var builder = new StringBuilder();
        for (var i = 0; i < lineSlices.Count; i++)
        {
            if (i > 0)
                builder.Append(newLine);
            builder.Append(lineSlices[i] ?? string.Empty);
        }
        return builder.ToString();
    }

    /// <summary>Splits <paramref name="text"/> into lines across CRLF, LF, and CR boundaries,
    /// preserving leading and trailing empty lines.</summary>
    public static IReadOnlyList<string> SplitLines(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        if (text.Length == 0)
            return [string.Empty];

        var lines = new List<string>();
        var start = 0;
        for (var i = 0; i < text.Length; i++)
        {
            if (text[i] == '\r')
            {
                lines.Add(text[start..i]);
                if (i + 1 < text.Length && text[i + 1] == '\n')
                    i++;
                start = i + 1;
            }
            else if (text[i] == '\n')
            {
                lines.Add(text[start..i]);
                start = i + 1;
            }
        }
        lines.Add(text[start..]);
        return lines;
    }

    /// <summary>Plans a rectangular paste at <paramref name="targetVisualColumn"/> starting on
    /// <paramref name="targetLines"/>[0], padding shorter lines with spaces and appending new lines
    /// at <paramref name="documentLength"/> when the pasted block extends past the end of the document.</summary>
    public static RectangularPastePlan PlanInsertPaste(
        IReadOnlyList<TextLineSpan> targetLines,
        int documentLength,
        int targetVisualColumn,
        IReadOnlyList<string> pasteLines,
        string newLine,
        int tabSize = 4)
    {
        ArgumentNullException.ThrowIfNull(targetLines);
        ArgumentNullException.ThrowIfNull(pasteLines);
        ArgumentNullException.ThrowIfNull(newLine);
        ArgumentOutOfRangeException.ThrowIfNegative(documentLength);
        ArgumentOutOfRangeException.ThrowIfNegative(targetVisualColumn);

        if (pasteLines.Count == 0 || targetLines.Count == 0)
            return new RectangularPastePlan([], 0, targetVisualColumn);

        var effectiveTabSize = Math.Max(1, tabSize);
        var edits = new List<TextEdit>(pasteLines.Count);
        var appended = new StringBuilder();
        var finalColumn = targetVisualColumn;

        for (var i = 0; i < pasteLines.Count; i++)
        {
            var piece = pasteLines[i] ?? string.Empty;
            if (i < targetLines.Count)
            {
                var line = targetLines[i];
                var (index, visualColumn) = FindColumnIndex(line.Text, targetVisualColumn, effectiveTabSize);
                var padding = piece.Length > 0 && visualColumn < targetVisualColumn
                    ? new string(' ', targetVisualColumn - visualColumn)
                    : string.Empty;
                var replacement = padding + piece;
                if (replacement.Length > 0)
                    edits.Add(new TextEdit(line.Offset + index, 0, replacement));
                finalColumn = index + replacement.Length;
            }
            else
            {
                appended.Append(newLine);
                var padding = piece.Length > 0 && targetVisualColumn > 0
                    ? new string(' ', targetVisualColumn)
                    : string.Empty;
                appended.Append(padding);
                appended.Append(piece);
                finalColumn = padding.Length + piece.Length;
            }
        }

        if (appended.Length > 0)
            edits.Add(new TextEdit(documentLength, 0, appended.ToString()));

        return new RectangularPastePlan(edits, pasteLines.Count - 1, finalColumn);
    }

    /// <summary>Plans a rectangular paste over an existing rectangular selection. Existing rows are
    /// replaced in-place; if <paramref name="pasteLines"/> has more rows than the selection, extra
    /// rows insert at the selection's start visual column on subsequent lines (appending lines at
    /// <paramref name="documentLength"/> if needed).</summary>
    public static RectangularPastePlan PlanReplacePaste(
        IReadOnlyList<RectangularSelectionSegment> selectionSegments,
        IReadOnlyList<TextLineSpan> followingLines,
        int documentLength,
        IReadOnlyList<string> pasteLines,
        string newLine,
        int tabSize = 4)
    {
        ArgumentNullException.ThrowIfNull(selectionSegments);
        ArgumentNullException.ThrowIfNull(followingLines);
        ArgumentNullException.ThrowIfNull(pasteLines);
        ArgumentNullException.ThrowIfNull(newLine);
        ArgumentOutOfRangeException.ThrowIfNegative(documentLength);

        if (selectionSegments.Count == 0 || pasteLines.Count == 0)
            return new RectangularPastePlan([], 0, 0);

        var effectiveTabSize = Math.Max(1, tabSize);
        var edits = new List<TextEdit>(Math.Max(selectionSegments.Count, pasteLines.Count));
        var appended = new StringBuilder();
        var targetVisualColumn = Math.Max(0, selectionSegments[0].TargetVisualColumn);
        var rowCount = Math.Max(selectionSegments.Count, pasteLines.Count);
        var finalColumn = 0;

        for (var i = 0; i < rowCount; i++)
        {
            var piece = i < pasteLines.Count ? (pasteLines[i] ?? string.Empty) : string.Empty;
            if (i < selectionSegments.Count)
            {
                var segment = selectionSegments[i];
                var startInLine = Math.Clamp(segment.StartOffset - segment.LineOffset, 0, segment.LineText.Length);
                var currentVisual = MeasureVisualColumn(segment.LineText, startInLine, effectiveTabSize);
                var padding = piece.Length > 0 && segment.Length == 0 && currentVisual < segment.TargetVisualColumn
                    ? new string(' ', segment.TargetVisualColumn - currentVisual)
                    : string.Empty;
                var replacement = padding + piece;
                if (segment.Length > 0 || replacement.Length > 0)
                    edits.Add(new TextEdit(segment.StartOffset, segment.Length, replacement));
                finalColumn = startInLine + replacement.Length;
            }
            else
            {
                var followIndex = i - selectionSegments.Count;
                if (followIndex < followingLines.Count)
                {
                    var line = followingLines[followIndex];
                    var (index, visualColumn) = FindColumnIndex(line.Text, targetVisualColumn, effectiveTabSize);
                    var padding = piece.Length > 0 && visualColumn < targetVisualColumn
                        ? new string(' ', targetVisualColumn - visualColumn)
                        : string.Empty;
                    var replacement = padding + piece;
                    if (replacement.Length > 0)
                        edits.Add(new TextEdit(line.Offset + index, 0, replacement));
                    finalColumn = index + replacement.Length;
                }
                else
                {
                    appended.Append(newLine);
                    var padding = piece.Length > 0 && targetVisualColumn > 0
                        ? new string(' ', targetVisualColumn)
                        : string.Empty;
                    appended.Append(padding);
                    appended.Append(piece);
                    finalColumn = padding.Length + piece.Length;
                }
            }
        }

        if (appended.Length > 0)
            edits.Add(new TextEdit(documentLength, 0, appended.ToString()));

        return new RectangularPastePlan(edits, rowCount - 1, finalColumn);
    }

    /// <summary>Computes the 0-based visual column at character index <paramref name="charIndex"/>
    /// in <paramref name="lineText"/>, expanding tabs to <paramref name="tabSize"/>.</summary>
    public static int MeasureVisualColumn(string lineText, int charIndex, int tabSize = 4)
    {
        ArgumentNullException.ThrowIfNull(lineText);
        var effectiveTabSize = Math.Max(1, tabSize);
        var limit = Math.Clamp(charIndex, 0, lineText.Length);
        var visual = 0;
        for (var i = 0; i < limit; i++)
            visual = AdvanceVisualColumn(visual, lineText[i], effectiveTabSize);
        return visual;
    }

    private static (int Index, int VisualColumn) FindColumnIndex(string lineText, int targetVisualColumn, int tabSize)
    {
        var visual = 0;
        var index = 0;
        while (index < lineText.Length && visual < targetVisualColumn)
        {
            var next = AdvanceVisualColumn(visual, lineText[index], tabSize);
            if (next > targetVisualColumn)
                break;
            visual = next;
            index++;
        }
        return (index, visual);
    }

    private static int AdvanceVisualColumn(int current, char ch, int tabSize) =>
        ch == '\t' ? current + tabSize - (current % tabSize) : current + 1;
}

/// <summary>In-process fallback tracker remembering the last rectangular text copied by TSDM so
/// rectangular paste still works if a Linux clipboard backend strips custom application formats.</summary>
public sealed class RectangularClipboardTracker
{
    private readonly object _gate = new();
    private string? _normalizedRectangularText;

    public void MarkRectangular(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var normalized = Normalize(text);
        lock (_gate)
            _normalizedRectangularText = normalized;
    }

    public void MarkStream()
    {
        lock (_gate)
            _normalizedRectangularText = null;
    }

    public bool IsRectangularMatch(string? clipboardText)
    {
        if (clipboardText == null)
            return false;
        var normalized = Normalize(clipboardText);
        lock (_gate)
            return _normalizedRectangularText != null &&
                   string.Equals(_normalizedRectangularText, normalized, StringComparison.Ordinal);
    }

    private static string Normalize(string text) => text.ReplaceLineEndings("\n");
}
