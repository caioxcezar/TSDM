using System.Text;

namespace Tsdm.Core;

/// <summary>Atomic replacement in a text document, using 0-based character offsets.</summary>
public readonly record struct TextEdit(int Offset, int Length, string Replacement);

/// <summary>One document line slice with its 0-based start offset and content (excluding line ending).</summary>
public readonly record struct TextLineSpan(int Offset, string Text);

/// <summary>One document line slice with its 0-based start offset, content (excluding line ending),
/// and line-ending delimiter (empty for the last line when there is no trailing newline).</summary>
public readonly record struct TextLineEntry(int Offset, string Text, string Delimiter);

/// <summary>One selected text fragment with its 0-based start offset and content.</summary>
public readonly record struct TextSegmentSpan(int Offset, string Text);

/// <summary>A 0-based inclusive-start, exclusive-end span in a document.</summary>
public readonly record struct TextSelectionSpan(int Start, int End)
{
    public int Length => End - Start;
}

/// <summary>Result of a single-step text transform with explicit post-edit selection or caret position.</summary>
public readonly record struct TextTransformResult(
    IReadOnlyList<TextEdit> Edits,
    TextSelectionSpan? Selection,
    int? CaretOffset);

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

    /// <summary>SH-002 §6 Edit ▸ Advanced ▸ Set Indentation: rewrites the leading whitespace of every line
    /// as spaces, or as tabs followed by the spaces that do not fill a tab stop, keeping each
    /// line's visual indent column.</summary>
    public static IReadOnlyList<TextEdit> ConvertIndentation(
        IReadOnlyList<TextLineSpan> lines, bool useSpaces, int tabSize)
    {
        ArgumentNullException.ThrowIfNull(lines);
        tabSize = Math.Max(1, tabSize);
        var edits = new List<TextEdit>();
        foreach (var line in lines)
        {
            var (wsLen, wsCols) = MeasureLeadingWhitespace(line.Text, tabSize);
            if (wsLen == 0)
                continue;
            var replacement = BuildIndent(wsCols, tabSize, useSpaces);
            if (!string.Equals(replacement, line.Text[..wsLen], StringComparison.Ordinal))
                edits.Add(new TextEdit(line.Offset, wsLen, replacement));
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

    /// <summary>QE-002 §7 Indenting: computes the leading indentation for a newly inserted line
    /// following <paramref name="previousLineText"/> based on <see cref="EditorOptions.Indenting"/>.</summary>
    public static string ComputeAutoIndent(string previousLineText, EditorOptions options)
    {
        ArgumentNullException.ThrowIfNull(previousLineText);
        ArgumentNullException.ThrowIfNull(options);

        if (options.Indenting == EditorIndentingOption.None)
            return string.Empty;

        var wsLen = LeadingWhitespaceLength(previousLineText);
        var baseIndent = previousLineText[..wsLen];
        if (options.Indenting != EditorIndentingOption.Smart)
            return baseIndent;

        if (!EndsWithBeginKeyword(previousLineText.AsSpan(wsLen)))
            return baseIndent;

        var tabSize = Math.Max(1, options.TabSize);
        var indentSize = Math.Max(1, options.IndentSize);
        if (options.InsertSpaces)
            return baseIndent + new string(' ', indentSize);
        if (indentSize == tabSize)
            return baseIndent + "\t";

        var (_, wsCols) = MeasureLeadingWhitespace(baseIndent, tabSize);
        return BuildIndent(wsCols + indentSize, tabSize, insertSpaces: false);
    }

    private static bool EndsWithBeginKeyword(ReadOnlySpan<char> span)
    {
        var commentIndex = FindUnquotedLineComment(span);
        if (commentIndex >= 0)
            span = span[..commentIndex];
        span = span.TrimEnd();
        if (span.Length < 5 || !span[^5..].Equals("BEGIN", StringComparison.OrdinalIgnoreCase))
            return false;
        if (span.Length == 5)
            return true;
        var before = span[^6];
        return !(char.IsLetterOrDigit(before) || before is '_' or '@' or '#' or '$');
    }

    private static int FindUnquotedLineComment(ReadOnlySpan<char> span)
    {
        var inString = false;
        for (var i = 0; i < span.Length; i++)
        {
            var ch = span[i];
            if (inString)
            {
                if (ch == '\'')
                {
                    if (i + 1 < span.Length && span[i + 1] == '\'')
                        i++;
                    else
                        inString = false;
                }
                continue;
            }
            if (ch == '\'')
                inString = true;
            else if (ch == '-' && i + 1 < span.Length && span[i + 1] == '-')
                return i;
        }
        return -1;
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

    /// <summary>QE-002 / SH-002 §6 Toggle Line Comment: uncomments the touched lines when every
    /// non-blank touched line (or every line if all are blank) already starts with the line comment
    /// prefix; otherwise comments all touched lines.</summary>
    public static IReadOnlyList<TextEdit> ToggleLineComment(
        IReadOnlyList<TextLineSpan> lines, int tabSize = 4, LineCommentOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(lines);
        if (lines.Count == 0)
            return [];

        var settings = options ?? LineCommentOptions.Default;
        if (settings.Prefix.Length == 0)
            return [];

        var hasNonBlank = false;
        var allNonBlankCommented = true;
        var allBlankCommented = true;
        foreach (var line in lines)
        {
            var ws = LeadingWhitespaceLength(line.Text);
            var isBlank = ws == line.Text.Length;
            var commented = line.Text.AsSpan(ws).StartsWith(settings.Prefix, StringComparison.Ordinal);
            if (isBlank)
            {
                if (!commented)
                    allBlankCommented = false;
            }
            else
            {
                hasNonBlank = true;
                if (!commented)
                    allNonBlankCommented = false;
            }
        }

        var shouldUncomment = hasNonBlank ? allNonBlankCommented : allBlankCommented;
        return shouldUncomment
            ? UncommentLines(lines, settings)
            : CommentLines(lines, tabSize, settings);
    }

    /// <summary>QE-002 / SH-002 §6 Toggle Block Comment: wraps or unwraps a T-SQL <c>/* ... */</c>
    /// block comment (respecting nested block comments) around the selection or at the caret.</summary>
    public static TextTransformResult ToggleBlockComment(string documentText, int selectionStart, int selectionEnd)
    {
        ArgumentNullException.ThrowIfNull(documentText);
        var start = Math.Clamp(Math.Min(selectionStart, selectionEnd), 0, documentText.Length);
        var end = Math.Clamp(Math.Max(selectionStart, selectionEnd), 0, documentText.Length);

        if (end > start)
        {
            var innerStart = start;
            while (innerStart < end && char.IsWhiteSpace(documentText[innerStart]))
                innerStart++;
            var innerEnd = end;
            while (innerEnd > innerStart && char.IsWhiteSpace(documentText[innerEnd - 1]))
                innerEnd--;

            if (IsSingleBlockComment(documentText, innerStart, innerEnd))
            {
                var edits = new TextEdit[]
                {
                    new(innerStart, 2, string.Empty),
                    new(innerEnd - 2, 2, string.Empty)
                };
                var nextEnd = end - 4;
                return new TextTransformResult(edits, new TextSelectionSpan(start, nextEnd), nextEnd);
            }

            if (start >= 2 &&
                end + 2 <= documentText.Length &&
                documentText.AsSpan(start - 2, 2).SequenceEqual("/*") &&
                documentText.AsSpan(end, 2).SequenceEqual("*/") &&
                IsSingleBlockComment(documentText, start - 2, end + 2))
            {
                var edits = new TextEdit[]
                {
                    new(start - 2, 2, string.Empty),
                    new(end, 2, string.Empty)
                };
                var nextStart = start - 2;
                var nextEnd = end - 2;
                return new TextTransformResult(edits, new TextSelectionSpan(nextStart, nextEnd), nextEnd);
            }

            var wrapEdits = new TextEdit[]
            {
                new(start, 0, "/*"),
                new(end, 0, "*/")
            };
            var wrappedEnd = end + 4;
            return new TextTransformResult(wrapEdits, new TextSelectionSpan(start, wrappedEnd), wrappedEnd);
        }

        if (TryFindEnclosingBlockComment(documentText, start, out var openOffset, out var closeOffset))
        {
            var edits = new TextEdit[]
            {
                new(openOffset, 2, string.Empty),
                new(closeOffset, 2, string.Empty)
            };
            int nextCaret;
            if (start <= openOffset + 2)
                nextCaret = openOffset;
            else if (start >= closeOffset)
                nextCaret = closeOffset - 2;
            else
                nextCaret = start - 2;
            return new TextTransformResult(edits, null, nextCaret);
        }

        return new TextTransformResult([new TextEdit(start, 0, "/**/")], null, start + 2);
    }

    /// <summary>QE-002 / SH-002 §6 Move Selected Lines Up: moves <paramref name="block"/> above
    /// <paramref name="above"/> as a single replacement, preserving line endings and selection offsets.</summary>
    public static TextTransformResult MoveLinesUp(
        TextLineEntry above,
        IReadOnlyList<TextLineEntry> block,
        int selectionStart,
        int selectionEnd,
        bool hasSelection,
        bool selectionReversed)
    {
        ArgumentNullException.ThrowIfNull(block);
        if (block.Count == 0)
            throw new ArgumentException("Block must contain at least one line.", nameof(block));

        var first = block[0];
        var last = block[^1];
        var spanStart = above.Offset;
        var spanLength = (last.Offset + last.Text.Length) - spanStart;
        var blockSpanLength = (last.Offset + last.Text.Length) - first.Offset;

        var builder = new StringBuilder(spanLength);
        for (var i = 0; i < block.Count; i++)
        {
            builder.Append(block[i].Text);
            if (i < block.Count - 1)
                builder.Append(block[i].Delimiter);
        }

        builder.Append(above.Delimiter);
        builder.Append(above.Text);

        var shift = first.Offset - above.Offset;
        var blockEndWithDelim = last.Offset + last.Text.Length + last.Delimiter.Length;
        var edit = new TextEdit(spanStart, spanLength, builder.ToString());

        if (!hasSelection)
            return new TextTransformResult([edit], null, selectionStart - shift);

        var normStart = Math.Min(selectionStart, selectionEnd);
        var normEnd = Math.Max(selectionStart, selectionEnd);
        var nextStart = normStart - shift;
        var nextEnd = last.Delimiter.Length > 0 && normEnd == blockEndWithDelim
            ? above.Offset + blockSpanLength + above.Delimiter.Length
            : normEnd - shift;
        var nextCaret = selectionReversed ? nextStart : nextEnd;
        return new TextTransformResult([edit], new TextSelectionSpan(nextStart, nextEnd), nextCaret);
    }

    /// <summary>QE-002 / SH-002 §6 Move Selected Lines Down: moves <paramref name="block"/> below
    /// <paramref name="below"/> as a single replacement, preserving line endings and selection offsets.</summary>
    public static TextTransformResult MoveLinesDown(
        IReadOnlyList<TextLineEntry> block,
        TextLineEntry below,
        int selectionStart,
        int selectionEnd,
        bool hasSelection,
        bool selectionReversed)
    {
        ArgumentNullException.ThrowIfNull(block);
        if (block.Count == 0)
            throw new ArgumentException("Block must contain at least one line.", nameof(block));

        var first = block[0];
        var last = block[^1];
        var spanStart = first.Offset;
        var spanLength = (below.Offset + below.Text.Length) - spanStart;
        var blockSpanLength = (last.Offset + last.Text.Length) - first.Offset;

        var builder = new StringBuilder(spanLength);
        builder.Append(below.Text);
        builder.Append(last.Delimiter);
        for (var i = 0; i < block.Count; i++)
        {
            builder.Append(block[i].Text);
            if (i < block.Count - 1)
                builder.Append(block[i].Delimiter);
        }

        var shift = below.Text.Length + last.Delimiter.Length;
        var blockEndWithDelim = last.Offset + last.Text.Length + last.Delimiter.Length;
        var edit = new TextEdit(spanStart, spanLength, builder.ToString());

        if (!hasSelection)
            return new TextTransformResult([edit], null, selectionStart + shift);

        var normStart = Math.Min(selectionStart, selectionEnd);
        var normEnd = Math.Max(selectionStart, selectionEnd);
        var nextStart = normStart + shift;
        int nextEnd;
        if (last.Delimiter.Length > 0 && normEnd == blockEndWithDelim)
        {
            nextEnd = below.Delimiter.Length > 0
                ? first.Offset + shift + blockSpanLength + below.Delimiter.Length
                : first.Offset + shift + blockSpanLength;
        }
        else
        {
            nextEnd = normEnd + shift;
        }

        var nextCaret = selectionReversed ? nextStart : nextEnd;
        return new TextTransformResult([edit], new TextSelectionSpan(nextStart, nextEnd), nextCaret);
    }

    /// <summary>QE-002 / SH-002 §6 Sort Lines: sorts <paramref name="lines"/> ascending
    /// (case-insensitive with ordinal tie-breaking), returning null when fewer than two lines are
    /// provided or the lines are already sorted.</summary>
    public static TextTransformResult? SortLines(IReadOnlyList<TextLineEntry> lines)
    {
        ArgumentNullException.ThrowIfNull(lines);
        if (lines.Count < 2)
            return null;

        var sorted = lines
            .OrderBy(line => line.Text, StringComparer.OrdinalIgnoreCase)
            .ThenBy(line => line.Text, StringComparer.Ordinal)
            .ToArray();

        var changed = false;
        for (var i = 0; i < lines.Count; i++)
        {
            if (!string.Equals(lines[i].Text, sorted[i].Text, StringComparison.Ordinal))
            {
                changed = true;
                break;
            }
        }

        if (!changed)
            return null;

        var startOffset = lines[0].Offset;
        var spanLength = (lines[^1].Offset + lines[^1].Text.Length) - startOffset;
        var builder = new StringBuilder(spanLength);
        for (var i = 0; i < sorted.Length; i++)
        {
            builder.Append(sorted[i].Text);
            if (i < sorted.Length - 1)
                builder.Append(lines[i].Delimiter);
        }

        var replacement = builder.ToString();
        var endOffset = startOffset + replacement.Length;
        return new TextTransformResult(
            [new TextEdit(startOffset, spanLength, replacement)],
            new TextSelectionSpan(startOffset, endOffset),
            endOffset);
    }

    /// <summary>QE-002 / SH-002 §6 Join Lines: joins <paramref name="lines"/> into a single line,
    /// trimming interior boundary horizontal whitespace and separating non-empty segments with a
    /// single space.</summary>
    public static TextTransformResult? JoinLines(IReadOnlyList<TextLineEntry> lines)
    {
        ArgumentNullException.ThrowIfNull(lines);
        if (lines.Count < 2)
            return null;

        var builder = new StringBuilder();
        builder.Append(lines[0].Text.TrimEnd(' ', '\t'));

        for (var i = 1; i < lines.Count; i++)
        {
            var part = lines[i].Text.TrimStart(' ', '\t');
            if (i < lines.Count - 1)
                part = part.TrimEnd(' ', '\t');
            if (part.Length == 0)
                continue;

            if (builder.Length > 0)
                builder.Append(' ');
            builder.Append(part);
        }

        var startOffset = lines[0].Offset;
        var spanLength = (lines[^1].Offset + lines[^1].Text.Length) - startOffset;
        var replacement = builder.ToString();
        var caretOffset = startOffset + replacement.Length;
        return new TextTransformResult([new TextEdit(startOffset, spanLength, replacement)], null, caretOffset);
    }

    /// <summary>QE-002 / SH-002 §6 Expand Selection to Line: selects the full touched line(s)
    /// including trailing line delimiter; when already covering full line(s), expands to include
    /// the following line.</summary>
    public static TextSelectionSpan ExpandSelectionToLine(
        IReadOnlyList<TextLineEntry> allLines, int selectionStart, int selectionEnd)
    {
        ArgumentNullException.ThrowIfNull(allLines);
        if (allLines.Count == 0)
            return new TextSelectionSpan(0, 0);

        var docLength = allLines[^1].Offset + allLines[^1].Text.Length + allLines[^1].Delimiter.Length;
        var start = Math.Clamp(Math.Min(selectionStart, selectionEnd), 0, docLength);
        var end = Math.Clamp(Math.Max(selectionStart, selectionEnd), 0, docLength);

        var firstIndex = FindLineIndex(allLines, start);
        var lastIndex = FindLineIndex(allLines, end);
        if (end > start && lastIndex > firstIndex && end == allLines[lastIndex].Offset)
            lastIndex--;

        var lineStart = allLines[firstIndex].Offset;
        var lineEnd = allLines[lastIndex].Offset + allLines[lastIndex].Text.Length + allLines[lastIndex].Delimiter.Length;

        if (start == lineStart && end == lineEnd && lastIndex + 1 < allLines.Count)
        {
            var next = allLines[lastIndex + 1];
            lineEnd = next.Offset + next.Text.Length + next.Delimiter.Length;
        }

        return new TextSelectionSpan(lineStart, lineEnd);
    }

    /// <summary>QE-002 / SH-002 §6 Expand Selection: expands the current selection to the smallest
    /// enclosing structural scope (word, delimited/quoted/block scope, line, paragraph, document).</summary>
    public static TextSelectionSpan ExpandSelection(string documentText, int selectionStart, int selectionEnd)
    {
        ArgumentNullException.ThrowIfNull(documentText);
        var length = documentText.Length;
        var start = Math.Clamp(Math.Min(selectionStart, selectionEnd), 0, length);
        var end = Math.Clamp(Math.Max(selectionStart, selectionEnd), 0, length);

        if (length == 0 || (start == 0 && end == length))
            return new TextSelectionSpan(start, end);

        var best = new TextSelectionSpan(0, length);
        void Consider(int candStart, int candEnd)
        {
            if (candStart < 0 || candEnd > length || candStart > candEnd)
                return;
            if (candStart > start || candEnd < end)
                return;
            if (candStart == start && candEnd == end)
                return;

            var candLen = candEnd - candStart;
            if (candLen < best.Length || (candLen == best.Length && candStart > best.Start))
                best = new TextSelectionSpan(candStart, candEnd);
        }

        // 1. Word at caret / enclosing word.
        if (TryFindWordSpan(documentText, start, end, out var wordStart, out var wordEnd))
            Consider(wordStart, wordEnd);

        // 2. Delimited scopes: strings, quoted/bracketed identifiers, parentheses, block comments, BEGIN..END.
        ConsiderDelimitedScopes(documentText, Consider);

        // 3. Current line(s): trimmed content, untrimmed content, full line with delimiter.
        var lineStart = FindLineStart(documentText, start);
        var effectiveEnd = end > start && end > lineStart && IsLineStart(documentText, end) ? end - 1 : end;
        var (lineContentEnd, lineFullEnd) = FindLineEnds(documentText, effectiveEnd);
        var trimmedStart = lineStart;
        while (trimmedStart < lineContentEnd && documentText[trimmedStart] is ' ' or '\t')
            trimmedStart++;
        var trimmedEnd = lineContentEnd;
        while (trimmedEnd > trimmedStart && documentText[trimmedEnd - 1] is ' ' or '\t')
            trimmedEnd--;
        if (trimmedEnd > trimmedStart)
            Consider(trimmedStart, trimmedEnd);
        Consider(lineStart, lineContentEnd);
        Consider(lineStart, lineFullEnd);

        // 4. Contiguous non-blank paragraph / batch.
        var (paraStart, paraEnd) = FindParagraphSpan(documentText, start, end);
        Consider(paraStart, paraEnd);

        // 5. Whole document (initial best).
        return best;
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

    private static bool IsSingleBlockComment(string text, int start, int end)
    {
        if (end - start < 4 ||
            !text.AsSpan(start, 2).SequenceEqual("/*") ||
            !text.AsSpan(end - 2, 2).SequenceEqual("*/"))
        {
            return false;
        }

        var depth = 0;
        var i = start;
        while (i < end)
        {
            if (i + 1 < end && text[i] == '/' && text[i + 1] == '*')
            {
                depth++;
                i += 2;
                continue;
            }

            if (i + 1 < end && text[i] == '*' && text[i + 1] == '/')
            {
                depth--;
                i += 2;
                if (depth == 0)
                    return i == end;
                continue;
            }

            i++;
        }

        return false;
    }

    private static bool TryFindEnclosingBlockComment(
        string text, int caretOffset, out int openOffset, out int closeOffset)
    {
        openOffset = -1;
        closeOffset = -1;
        var stack = new Stack<int>();
        var i = 0;
        var bestLength = int.MaxValue;

        while (i < text.Length)
        {
            if (stack.Count > 0)
            {
                if (i + 1 < text.Length && text[i] == '/' && text[i + 1] == '*')
                {
                    stack.Push(i);
                    i += 2;
                    continue;
                }

                if (i + 1 < text.Length && text[i] == '*' && text[i + 1] == '/')
                {
                    var open = stack.Pop();
                    var close = i;
                    if (open <= caretOffset && caretOffset <= close + 2)
                    {
                        var spanLen = (close + 2) - open;
                        if (spanLen < bestLength)
                        {
                            bestLength = spanLen;
                            openOffset = open;
                            closeOffset = close;
                        }
                    }

                    i += 2;
                    continue;
                }

                i++;
                continue;
            }

            if (i + 1 < text.Length && text[i] == '/' && text[i + 1] == '*')
            {
                stack.Push(i);
                i += 2;
                continue;
            }

            if (i + 1 < text.Length && text[i] == '-' && text[i + 1] == '-')
            {
                i += 2;
                while (i < text.Length && text[i] is not ('\r' or '\n'))
                    i++;
                continue;
            }

            if (text[i] is '\'' or '"' or '[')
            {
                var closeChar = text[i] == '[' ? ']' : text[i];
                i++;
                while (i < text.Length)
                {
                    if (text[i] == closeChar)
                    {
                        i++;
                        if (i < text.Length && text[i] == closeChar)
                        {
                            i++;
                            continue;
                        }
                        break;
                    }
                    i++;
                }
                continue;
            }

            i++;
        }

        return openOffset >= 0 && closeOffset >= 0;
    }

    private static int FindLineIndex(IReadOnlyList<TextLineEntry> allLines, int offset)
    {
        var lo = 0;
        var hi = allLines.Count - 1;
        while (lo <= hi)
        {
            var mid = lo + ((hi - lo) / 2);
            var line = allLines[mid];
            var lineEnd = line.Offset + line.Text.Length + line.Delimiter.Length;
            if (offset < line.Offset)
                hi = mid - 1;
            else if (offset >= lineEnd && mid < allLines.Count - 1)
                lo = mid + 1;
            else
                return mid;
        }
        return allLines.Count - 1;
    }

    private static bool IsSqlWordChar(char ch) => char.IsLetterOrDigit(ch) || ch is '_' or '@' or '#' or '$';

    private static bool TryFindWordSpan(string text, int start, int end, out int wordStart, out int wordEnd)
    {
        wordStart = 0;
        wordEnd = 0;
        if (text.Length == 0)
            return false;

        int anchor;
        if (start == end)
        {
            if (start < text.Length && IsSqlWordChar(text[start]))
                anchor = start;
            else if (start > 0 && IsSqlWordChar(text[start - 1]))
                anchor = start - 1;
            else
                return false;
        }
        else
        {
            for (var i = start; i < end; i++)
            {
                if (!IsSqlWordChar(text[i]))
                    return false;
            }
            anchor = start;
        }

        wordStart = anchor;
        while (wordStart > 0 && IsSqlWordChar(text[wordStart - 1]))
            wordStart--;
        wordEnd = Math.Max(anchor + 1, end);
        while (wordEnd < text.Length && IsSqlWordChar(text[wordEnd]))
            wordEnd++;
        return wordEnd > wordStart;
    }

    private static void ConsiderDelimitedScopes(
        string text, Action<int, int> consider)
    {
        var parens = new Stack<int>();
        var blockComments = new Stack<int>();
        var beginBlocks = new Stack<int>();
        var i = 0;

        while (i < text.Length)
        {
            if (blockComments.Count > 0)
            {
                if (i + 1 < text.Length && text[i] == '/' && text[i + 1] == '*')
                {
                    blockComments.Push(i);
                    i += 2;
                    continue;
                }

                if (i + 1 < text.Length && text[i] == '*' && text[i + 1] == '/')
                {
                    var open = blockComments.Pop();
                    consider(open + 2, i);
                    consider(open, i + 2);
                    i += 2;
                    continue;
                }

                i++;
                continue;
            }

            if (i + 1 < text.Length && text[i] == '/' && text[i + 1] == '*')
            {
                blockComments.Push(i);
                i += 2;
                continue;
            }

            if (i + 1 < text.Length && text[i] == '-' && text[i + 1] == '-')
            {
                var lineCommentStart = i;
                i += 2;
                while (i < text.Length && text[i] is not ('\r' or '\n'))
                    i++;
                consider(lineCommentStart, i);
                continue;
            }

            if (text[i] is '\'' or '"' or '[')
            {
                var open = i;
                var closeChar = text[i] == '[' ? ']' : text[i];
                i++;
                while (i < text.Length)
                {
                    if (text[i] == closeChar)
                    {
                        var close = i;
                        i++;
                        if (i < text.Length && text[i] == closeChar)
                        {
                            i++;
                            continue;
                        }
                        consider(open + 1, close);
                        consider(open, i);
                        break;
                    }
                    i++;
                }
                continue;
            }

            if (text[i] == '(')
            {
                parens.Push(i);
                i++;
                continue;
            }

            if (text[i] == ')')
            {
                if (parens.Count > 0)
                {
                    var open = parens.Pop();
                    consider(open + 1, i);
                    consider(open, i + 1);
                }
                i++;
                continue;
            }

            if (IsSqlWordChar(text[i]))
            {
                var wordStart = i;
                while (i < text.Length && IsSqlWordChar(text[i]))
                    i++;
                var word = text.AsSpan(wordStart, i - wordStart);
                if (word.Equals("BEGIN", StringComparison.OrdinalIgnoreCase))
                    beginBlocks.Push(wordStart);
                else if (word.Equals("END", StringComparison.OrdinalIgnoreCase) && beginBlocks.Count > 0)
                    consider(beginBlocks.Pop(), i);
                continue;
            }

            i++;
        }
    }

    private static bool IsLineStart(string text, int offset) =>
        offset == 0 || (offset > 0 && text[offset - 1] is '\n' or '\r');

    private static int FindLineStart(string text, int offset)
    {
        var i = Math.Clamp(offset, 0, text.Length);
        while (i > 0 && text[i - 1] is not ('\n' or '\r'))
            i--;
        return i;
    }

    private static (int ContentEnd, int FullEnd) FindLineEnds(string text, int offset)
    {
        var i = Math.Clamp(offset, 0, text.Length);
        while (i < text.Length && text[i] is not ('\r' or '\n'))
            i++;
        var contentEnd = i;
        if (i < text.Length && text[i] == '\r')
        {
            i++;
            if (i < text.Length && text[i] == '\n')
                i++;
        }
        else if (i < text.Length && text[i] == '\n')
        {
            i++;
        }
        return (contentEnd, i);
    }

    private static (int Start, int End) FindParagraphSpan(string text, int start, int end)
    {
        var lineStart = FindLineStart(text, start);
        var effectiveEnd = end > start && end > lineStart && IsLineStart(text, end) ? end - 1 : end;
        var (lineContentEnd, _) = FindLineEnds(text, effectiveEnd);

        // Expand upward across contiguous non-blank lines.
        var paraStart = lineStart;
        while (paraStart > 0)
        {
            var prevLineEnd = paraStart - 1;
            if (prevLineEnd > 0 && text[prevLineEnd] == '\n' && text[prevLineEnd - 1] == '\r')
                prevLineEnd--;
            var prevLineStart = FindLineStart(text, prevLineEnd);
            if (IsRangeBlank(text, prevLineStart, prevLineEnd))
                break;
            paraStart = prevLineStart;
        }

        // Expand downward across contiguous non-blank lines.
        var paraEnd = lineContentEnd;
        var (_, nextOffset) = FindLineEnds(text, lineContentEnd);
        while (nextOffset < text.Length)
        {
            var (nextContentEnd, nextFullEnd) = FindLineEnds(text, nextOffset);
            if (IsRangeBlank(text, nextOffset, nextContentEnd))
                break;
            paraEnd = nextContentEnd;
            if (nextFullEnd == nextOffset)
                break;
            nextOffset = nextFullEnd;
        }

        return (paraStart, paraEnd);
    }

    private static bool IsRangeBlank(string text, int start, int end)
    {
        for (var i = start; i < end; i++)
        {
            if (text[i] is not (' ' or '\t'))
                return false;
        }
        return true;
    }
}
