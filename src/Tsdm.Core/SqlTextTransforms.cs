namespace Tsdm.Core;

/// <summary>Atomic replacement in a text document, using 0-based character offsets.</summary>
public readonly record struct TextEdit(int Offset, int Length, string Replacement);

/// <summary>One document line slice with its 0-based start offset and content (excluding line ending).</summary>
public readonly record struct TextLineSpan(int Offset, string Text);

/// <summary>One selected text fragment with its 0-based start offset and content.</summary>
public readonly record struct TextSegmentSpan(int Offset, string Text);

/// <summary>Comment formatting rules for QE-002 §7. Preserving common indentation is marked † (OQ-048)
/// and kept here so it can be changed in one place.</summary>
public sealed record LineCommentOptions
{
    public static LineCommentOptions Default { get; } = new();

    public string Prefix { get; init; } = "--";

    /// <summary>QE-002 §7 †: insert the comment prefix at the smallest common indent column of non-blank lines.</summary>
    public bool PreserveCommonIndent { get; init; } = true;
}

/// <summary>Pure text transformations for QE-002 editing commands: comment, uncomment, indent,
/// outdent, and case conversion.</summary>
public static class SqlTextTransforms
{
    /// <summary>Computes the inclusive 1-based line range touched by a selection. When a multi-line
    /// selection ends at column 0 of its final line, that trailing line is excluded.</summary>
    public static (int FirstLine, int LastLine) TouchedLineRange(
        int startLine, int endLine, int selectionLength, int endLineOffset, int selectionEndOffset)
    {
        if (startLine > endLine)
            (startLine, endLine) = (endLine, startLine);
        if (selectionLength <= 0)
            return (startLine, startLine);
        if (endLine > startLine && selectionEndOffset == endLineOffset)
            endLine--;
        return (startLine, endLine);
    }

    /// <summary>QE-002 §7 Comment selection: prefixes every touched line with <see cref="LineCommentOptions.Prefix"/>,
    /// preserving common indentation across non-blank lines when configured.</summary>
    public static IReadOnlyList<TextEdit> CommentLines(
        IReadOnlyList<TextLineSpan> lines, int tabSize = 4, LineCommentOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(lines);
        if (lines.Count == 0)
            return [];

        var settings = options ?? LineCommentOptions.Default;
        var effectiveTabSize = Math.Max(1, tabSize);
        var commonColumn = settings.PreserveCommonIndent
            ? SmallestCommonIndentColumn(lines, effectiveTabSize)
            : 0;

        var edits = new List<TextEdit>(lines.Count);
        foreach (var line in lines)
        {
            var insertAt = commonColumn == 0
                ? 0
                : IndexAtOrBeforeVisualColumn(line.Text, commonColumn, effectiveTabSize);
            edits.Add(new TextEdit(line.Offset + insertAt, 0, settings.Prefix));
        }
        return edits;
    }

    /// <summary>QE-002 §7 Uncomment selection: removes one leading line comment prefix from each
    /// touched line that starts with it after optional whitespace. Block comments are unaffected.</summary>
    public static IReadOnlyList<TextEdit> UncommentLines(
        IReadOnlyList<TextLineSpan> lines, LineCommentOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(lines);
        if (lines.Count == 0)
            return [];

        var prefix = (options ?? LineCommentOptions.Default).Prefix;
        if (prefix.Length == 0)
            return [];

        var edits = new List<TextEdit>();
        foreach (var line in lines)
        {
            var ws = LeadingWhitespaceLength(line.Text);
            if (line.Text.AsSpan(ws).StartsWith(prefix, StringComparison.Ordinal))
                edits.Add(new TextEdit(line.Offset + ws, prefix.Length, string.Empty));
        }
        return edits;
    }

    /// <summary>QE-002 §7 Increase Indent: adds one indent unit (<see cref="EditorOptions.IndentSize"/>)
    /// to each touched line, skipping empty lines when multiple lines are selected.</summary>
    public static IReadOnlyList<TextEdit> IncreaseIndent(
        IReadOnlyList<TextLineSpan> lines, EditorOptions options)
    {
        ArgumentNullException.ThrowIfNull(lines);
        ArgumentNullException.ThrowIfNull(options);
        if (lines.Count == 0)
            return [];

        var tabSize = Math.Max(1, options.TabSize);
        var indentSize = Math.Max(1, options.IndentSize);
        var skipEmpty = lines.Count > 1;
        var unit = options.InsertSpaces ? new string(' ', indentSize) : "\t";

        var edits = new List<TextEdit>(lines.Count);
        foreach (var line in lines)
        {
            if (skipEmpty && line.Text.Length == 0)
                continue;

            if (options.InsertSpaces || indentSize == tabSize)
            {
                edits.Add(new TextEdit(line.Offset, 0, unit));
            }
            else
            {
                var (wsLen, wsCols) = MeasureLeadingWhitespace(line.Text, tabSize);
                var replacement = BuildIndent(wsCols + indentSize, tabSize, insertSpaces: false);
                edits.Add(new TextEdit(line.Offset, wsLen, replacement));
            }
        }
        return edits;
    }

    /// <summary>QE-002 §7 Decrease Indent: removes up to one indent unit (<see cref="EditorOptions.IndentSize"/>)
    /// from the leading whitespace of each touched line.</summary>
    public static IReadOnlyList<TextEdit> DecreaseIndent(
        IReadOnlyList<TextLineSpan> lines, EditorOptions options)
    {
        ArgumentNullException.ThrowIfNull(lines);
        ArgumentNullException.ThrowIfNull(options);
        if (lines.Count == 0)
            return [];

        var tabSize = Math.Max(1, options.TabSize);
        var indentSize = Math.Max(1, options.IndentSize);

        var edits = new List<TextEdit>(lines.Count);
        foreach (var line in lines)
        {
            var (wsLen, wsCols) = MeasureLeadingWhitespace(line.Text, tabSize);
            if (wsLen == 0)
                continue;

            if (indentSize == tabSize)
            {
                var remove = CountLeadingCharsUpToColumns(line.Text, wsLen, indentSize, tabSize);
                if (remove > 0)
                    edits.Add(new TextEdit(line.Offset, remove, string.Empty));
            }
            else
            {
                var targetCols = Math.Max(0, wsCols - indentSize);
                var replacement = BuildIndent(targetCols, tabSize, options.InsertSpaces);
                if (!string.Equals(replacement, line.Text[..wsLen], StringComparison.Ordinal))
                    edits.Add(new TextEdit(line.Offset, wsLen, replacement));
            }
        }
        return edits;
    }

    /// <summary>QE-002 §7 Case: converts each selected text segment to uppercase or lowercase using
    /// invariant SQL casing, omitting segments that do not change.</summary>
    public static IReadOnlyList<TextEdit> TransformCase(
        IReadOnlyList<TextSegmentSpan> segments, bool toUpper)
    {
        ArgumentNullException.ThrowIfNull(segments);
        if (segments.Count == 0)
            return [];

        var edits = new List<TextEdit>(segments.Count);
        foreach (var segment in segments)
        {
            if (segment.Text.Length == 0)
                continue;
            var transformed = toUpper
                ? segment.Text.ToUpperInvariant()
                : segment.Text.ToLowerInvariant();
            if (!string.Equals(transformed, segment.Text, StringComparison.Ordinal))
                edits.Add(new TextEdit(segment.Offset, segment.Text.Length, transformed));
        }
        return edits;
    }

    /// <summary>Adjusts a document offset after applying sorted, non-overlapping edits.</summary>
    /// <param name="shiftAtInsertionStart">True for caret positions and selection ends (insertions
    /// at the offset shift it right); false for selection starts (so text inserted at the start
    /// stays inside the selection).</param>
    public static int AdjustOffset(int offset, IReadOnlyList<TextEdit> edits, bool shiftAtInsertionStart)
    {
        ArgumentNullException.ThrowIfNull(edits);
        var adjusted = offset;
        foreach (var edit in edits)
        {
            var delta = edit.Replacement.Length - edit.Length;
            if (edit.Offset + edit.Length <= offset)
            {
                if (edit.Length == 0 && edit.Offset == offset && !shiftAtInsertionStart)
                    continue;
                adjusted += delta;
            }
            else if (edit.Offset < offset)
            {
                adjusted += edit.Offset + edit.Replacement.Length - offset;
                break;
            }
            else
            {
                if (edit.Length == 0 && edit.Offset == offset && shiftAtInsertionStart)
                    adjusted += delta;
                break;
            }
        }
        return adjusted;
    }

    private static int SmallestCommonIndentColumn(IReadOnlyList<TextLineSpan> lines, int tabSize)
    {
        var min = int.MaxValue;
        foreach (var line in lines)
        {
            var (wsLen, wsCols) = MeasureLeadingWhitespace(line.Text, tabSize);
            if (wsLen == line.Text.Length)
                continue;
            if (wsCols < min)
                min = wsCols;
            if (min == 0)
                return 0;
        }
        return min == int.MaxValue ? 0 : min;
    }

    private static int IndexAtOrBeforeVisualColumn(string text, int targetColumn, int tabSize)
    {
        var col = 0;
        var index = 0;
        while (index < text.Length && col < targetColumn)
        {
            int next;
            if (text[index] == ' ')
                next = col + 1;
            else if (text[index] == '\t')
                next = col + tabSize - (col % tabSize);
            else
                break;

            if (next > targetColumn)
                break;
            col = next;
            index++;
        }
        return index;
    }

    private static int LeadingWhitespaceLength(string text)
    {
        var index = 0;
        while (index < text.Length && text[index] is ' ' or '\t')
            index++;
        return index;
    }

    private static (int Length, int Columns) MeasureLeadingWhitespace(string text, int tabSize)
    {
        var col = 0;
        var index = 0;
        while (index < text.Length)
        {
            if (text[index] == ' ')
                col++;
            else if (text[index] == '\t')
                col += tabSize - (col % tabSize);
            else
                break;
            index++;
        }
        return (index, col);
    }

    private static int CountLeadingCharsUpToColumns(string text, int wsLen, int maxColumns, int tabSize)
    {
        var col = 0;
        var index = 0;
        while (index < wsLen && col < maxColumns)
        {
            if (text[index] == ' ')
                col++;
            else if (text[index] == '\t')
                col += tabSize - (col % tabSize);
            else
                break;
            index++;
        }
        return index;
    }

    private static string BuildIndent(int columns, int tabSize, bool insertSpaces)
    {
        if (columns <= 0)
            return string.Empty;
        if (insertSpaces)
            return new string(' ', columns);
        var tabs = columns / tabSize;
        var spaces = columns % tabSize;
        return spaces == 0
            ? new string('\t', tabs)
            : tabs == 0
                ? new string(' ', spaces)
                : new string('\t', tabs) + new string(' ', spaces);
    }
}
