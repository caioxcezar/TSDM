using Tsdm.Core;
using Xunit;

namespace Tsdm.Core.Tests;

public class SqlTextTransformsTests
{
    [Fact]
    public void QE002_TouchedLineRangeExcludesTrailingLineAtColumnZero()
    {
        Assert.Equal((1, 3), SqlTextTransforms.TouchedLineRange(1, 4, selectionLength: 18, endLineOffset: 18, selectionEndOffset: 18));
        Assert.Equal((1, 4), SqlTextTransforms.TouchedLineRange(1, 4, selectionLength: 19, endLineOffset: 18, selectionEndOffset: 19));
        Assert.Equal((2, 2), SqlTextTransforms.TouchedLineRange(2, 2, selectionLength: 0, endLineOffset: 6, selectionEndOffset: 6));
        Assert.Equal((1, 1), SqlTextTransforms.TouchedLineRange(1, 2, selectionLength: 6, endLineOffset: 6, selectionEndOffset: 6));
        Assert.Equal((1, 3), SqlTextTransforms.TouchedLineRange(3, 1, selectionLength: 12, endLineOffset: 12, selectionEndOffset: 15));
    }

    [Fact]
    public void SH002_SetIndentationSpaces_ReplacesLeadingTabsKeepingColumns()
    {
        const string source = "SELECT 1\n\tFROM t\n  \tWHERE x = '\t'\n\t\n";
        var converted = Apply(source, lines => SqlTextTransforms.ConvertIndentation(lines, useSpaces: true, tabSize: 4));
        Assert.Equal("SELECT 1\n    FROM t\n    WHERE x = '\t'\n    \n", converted);
    }

    [Fact]
    public void SH002_SetIndentationTabs_FillsTabStopsAndKeepsRemainderSpaces()
    {
        const string source = "SELECT 1\n    FROM t\n      WHERE x = 1\n  AND y = 2";
        var converted = Apply(source, lines => SqlTextTransforms.ConvertIndentation(lines, useSpaces: false, tabSize: 4));
        Assert.Equal("SELECT 1\n\tFROM t\n\t  WHERE x = 1\n  AND y = 2", converted);
        Assert.Empty(SqlTextTransforms.ConvertIndentation(
            [new TextLineSpan(0, "\tFROM t"), new TextLineSpan(8, "SELECT 1")], useSpaces: false, tabSize: 4));
    }

    [Fact]
    public void QE002_5_CommentAndUncommentPreserveCommonIndentAndRoundTrip()
    {
        const string source = "    SELECT 1\n        FROM dbo.Orders\n    WHERE id = 1";
        var commented = Apply(source, lines => SqlTextTransforms.CommentLines(lines, tabSize: 4));
        Assert.Equal("    --SELECT 1\n    --    FROM dbo.Orders\n    --WHERE id = 1", commented);

        var uncommented = Apply(commented, lines => SqlTextTransforms.UncommentLines(lines));
        Assert.Equal(source, uncommented);
    }

    [Fact]
    public void QE002_5_CommentHandlesBlankLinesAndMixedTabsAndSpaces()
    {
        const string withBlank = "    SELECT 1\n\n    FROM dbo.T";
        var commentedBlank = Apply(withBlank, lines => SqlTextTransforms.CommentLines(lines, tabSize: 4));
        Assert.Equal("    --SELECT 1\n--\n    --FROM dbo.T", commentedBlank);
        Assert.Equal(withBlank, Apply(commentedBlank, lines => SqlTextTransforms.UncommentLines(lines)));

        // Line 1 indents 2 spaces (col 2), line 2 indents a tab (col 4): tab is not split.
        const string mixed = "  SELECT 1\n\tFROM dbo.T";
        var commentedMixed = Apply(mixed, lines => SqlTextTransforms.CommentLines(lines, tabSize: 4));
        Assert.Equal("  --SELECT 1\n--\tFROM dbo.T", commentedMixed);
        Assert.Equal(mixed, Apply(commentedMixed, lines => SqlTextTransforms.UncommentLines(lines)));

        // Equal visual indent (4 spaces vs 1 tab at tabSize 4) both receive -- at col 4.
        const string aligned = "    SELECT 1\n\tFROM dbo.T";
        var commentedAligned = Apply(aligned, lines => SqlTextTransforms.CommentLines(lines, tabSize: 4));
        Assert.Equal("    --SELECT 1\n\t--FROM dbo.T", commentedAligned);
        Assert.Equal(aligned, Apply(commentedAligned, lines => SqlTextTransforms.UncommentLines(lines)));
    }

    [Fact]
    public void QE002_5_CommentCanInsertAtColumnZeroWhenCommonIndentDisabled()
    {
        const string source = "    SELECT 1\n    FROM dbo.T";
        var options = new LineCommentOptions { PreserveCommonIndent = false };
        var commented = Apply(source, lines => SqlTextTransforms.CommentLines(lines, tabSize: 4, options));
        Assert.Equal("--    SELECT 1\n--    FROM dbo.T", commented);
    }

    [Fact]
    public void QE002_5_UncommentRemovesOnlyOneLeadingPrefixAndIgnoresBlockAndTrailingComments()
    {
        const string source = "----double\n  --single\n/* block */ SELECT 1\nSELECT 2 -- trailing\nplain";
        var uncommented = Apply(source, lines => SqlTextTransforms.UncommentLines(lines));
        Assert.Equal("--double\n  single\n/* block */ SELECT 1\nSELECT 2 -- trailing\nplain", uncommented);

        Assert.Empty(SqlTextTransforms.UncommentLines(ToLines("/* block */\nSELECT 1 -- end")));
    }

    [Fact]
    public void QE002_6_IncreaseAndDecreaseIndentUseTabsByDefaultAndSkipBlankLinesInMultiLineSelection()
    {
        const string source = "SELECT 1\n\nFROM dbo.T";
        var indented = Apply(source, lines => SqlTextTransforms.IncreaseIndent(lines, EditorOptions.Default));
        Assert.Equal("\tSELECT 1\n\n\tFROM dbo.T", indented);

        var outdented = Apply(indented, lines => SqlTextTransforms.DecreaseIndent(lines, EditorOptions.Default));
        Assert.Equal(source, outdented);

        // Single empty line is still indented when invoked directly.
        Assert.Equal("\t", Apply(string.Empty, lines => SqlTextTransforms.IncreaseIndent(lines, EditorOptions.Default)));
    }

    [Fact]
    public void QE002_6_IncreaseAndDecreaseIndentRespectSpacesAndCustomIndentSize()
    {
        var spaces = EditorOptions.Default with { InsertSpaces = true, IndentSize = 4, TabSize = 4 };
        const string source = "SELECT 1\n  FROM dbo.T\n      WHERE 1 = 1";
        var indented = Apply(source, lines => SqlTextTransforms.IncreaseIndent(lines, spaces));
        Assert.Equal("    SELECT 1\n      FROM dbo.T\n          WHERE 1 = 1", indented);

        var outdented = Apply(indented, lines => SqlTextTransforms.DecreaseIndent(lines, spaces));
        Assert.Equal(source, outdented);

        // Removing up to one unit clamps partial indentation to 0.
        var clamped = Apply("  a\n  \tb\nc", lines => SqlTextTransforms.DecreaseIndent(lines, EditorOptions.Default));
        Assert.Equal("a\nb\nc", clamped);

        // Custom IndentSize != TabSize in Keep Tabs mode promotes spaces to tabs at tab stops.
        var compactTabs = EditorOptions.Default with { InsertSpaces = false, TabSize = 4, IndentSize = 2 };
        var step1 = Apply("SELECT 1", lines => SqlTextTransforms.IncreaseIndent(lines, compactTabs));
        Assert.Equal("  SELECT 1", step1);
        var step2 = Apply(step1, lines => SqlTextTransforms.IncreaseIndent(lines, compactTabs));
        Assert.Equal("\tSELECT 1", step2);
        var back1 = Apply(step2, lines => SqlTextTransforms.DecreaseIndent(lines, compactTabs));
        Assert.Equal("  SELECT 1", back1);
        var back0 = Apply(back1, lines => SqlTextTransforms.DecreaseIndent(lines, compactTabs));
        Assert.Equal("SELECT 1", back0);
    }

    [Fact]
    public void QE002_TransformCaseConvertsSegmentsAndOmitsNoOpEdits()
    {
        var upper = SqlTextTransforms.TransformCase(
            [new TextSegmentSpan(0, "select"), new TextSegmentSpan(10, "FROM")], toUpper: true);
        var edit = Assert.Single(upper);
        Assert.Equal(new TextEdit(0, 6, "SELECT"), edit);

        var lower = SqlTextTransforms.TransformCase([new TextSegmentSpan(0, "SELECT id")], toUpper: false);
        Assert.Equal([new TextEdit(0, 9, "select id")], lower);

        Assert.Empty(SqlTextTransforms.TransformCase([new TextSegmentSpan(0, "select")], toUpper: false));
    }

    [Fact]
    public void QE002_AdjustOffsetKeepsInsertedPrefixInsideSelectionAndMovesCaretPastIt()
    {
        TextEdit[] inserts = [new(0, 0, "--"), new(6, 0, "--"), new(12, 0, "--")];
        Assert.Equal(0, SqlTextTransforms.AdjustOffset(0, inserts, shiftAtInsertionStart: false));
        Assert.Equal(2, SqlTextTransforms.AdjustOffset(0, inserts, shiftAtInsertionStart: true));
        Assert.Equal(24, SqlTextTransforms.AdjustOffset(18, inserts, shiftAtInsertionStart: true));

        TextEdit[] deletes = [new(0, 2, string.Empty), new(8, 2, string.Empty)];
        Assert.Equal(0, SqlTextTransforms.AdjustOffset(1, deletes, shiftAtInsertionStart: false));
        Assert.Equal(8, SqlTextTransforms.AdjustOffset(12, deletes, shiftAtInsertionStart: true));
    }

    [Fact]
    public void Q41_ToggleLineComment_CommentsMixedLinesAndUncommentsWhenAllNonBlankCommented()
    {
        // Mixed commented + uncommented -> comments all touched lines.
        const string mixed = "  --SELECT 1\n  FROM dbo.T";
        var commented = Apply(mixed, lines => SqlTextTransforms.ToggleLineComment(lines, tabSize: 4));
        Assert.Equal("  ----SELECT 1\n  --FROM dbo.T", commented);

        // All non-blank lines commented (with a blank line between) -> uncomments non-blank lines.
        const string allCommentedWithBlank = "  --SELECT 1\n\n  --FROM dbo.T";
        var uncommented = Apply(allCommentedWithBlank, lines => SqlTextTransforms.ToggleLineComment(lines, tabSize: 4));
        Assert.Equal("  SELECT 1\n\n  FROM dbo.T", uncommented);

        // Round-trip on plain lines.
        const string plain = "SELECT 1\nFROM dbo.T";
        var toggledOn = Apply(plain, lines => SqlTextTransforms.ToggleLineComment(lines, tabSize: 4));
        Assert.Equal("--SELECT 1\n--FROM dbo.T", toggledOn);
        var toggledOff = Apply(toggledOn, lines => SqlTextTransforms.ToggleLineComment(lines, tabSize: 4));
        Assert.Equal(plain, toggledOff);
    }

    [Fact]
    public void Q41_ToggleBlockComment_WrapsAndUnwrapsSelectionIncludingNestedComments()
    {
        const string sql = "SELECT a, b FROM dbo.T";
        var wrap = SqlTextTransforms.ToggleBlockComment(sql, 7, 11);
        var wrappedText = ApplyEdits(sql, wrap.Edits);
        Assert.Equal("SELECT /*a, b*/ FROM dbo.T", wrappedText);
        Assert.Equal(new TextSelectionSpan(7, 15), wrap.Selection);

        // Toggling again with the wrapped selection unwraps it.
        var unwrap = SqlTextTransforms.ToggleBlockComment(wrappedText, wrap.Selection!.Value.Start, wrap.Selection.Value.End);
        Assert.Equal(sql, ApplyEdits(wrappedText, unwrap.Edits));
        Assert.Equal(new TextSelectionSpan(7, 11), unwrap.Selection);

        // Selecting just the inner text surrounded by /* and */ also unwraps it.
        var unwrapInner = SqlTextTransforms.ToggleBlockComment(wrappedText, 9, 13);
        Assert.Equal(sql, ApplyEdits(wrappedText, unwrapInner.Edits));
        Assert.Equal(new TextSelectionSpan(7, 11), unwrapInner.Selection);

        // Nested T-SQL block comment is recognized as a single outer block comment and unwrapped.
        const string nested = "/* outer /* inner */ tail */";
        var unwrapNested = SqlTextTransforms.ToggleBlockComment(nested, 0, nested.Length);
        Assert.Equal(" outer /* inner */ tail ", ApplyEdits(nested, unwrapNested.Edits));

        // Two separate block comments in one selection are wrapped rather than stripping outer markers.
        const string twoComments = "/* a */ + /* b */";
        var wrapTwo = SqlTextTransforms.ToggleBlockComment(twoComments, 0, twoComments.Length);
        Assert.Equal("/*/* a */ + /* b */*/", ApplyEdits(twoComments, wrapTwo.Edits));
    }

    [Fact]
    public void Q41_ToggleBlockComment_AtCaretInsertsEmptyCommentOrUnwrapsEnclosingComment()
    {
        const string sql = "SELECT 1";
        var inserted = SqlTextTransforms.ToggleBlockComment(sql, 7, 7);
        Assert.Equal("SELECT /**/1", ApplyEdits(sql, inserted.Edits));
        Assert.Equal(9, inserted.CaretOffset);

        // Caret inside existing block comment removes its delimiters.
        const string commented = "SELECT /* 1 + 2 */ FROM t";
        var unwrapped = SqlTextTransforms.ToggleBlockComment(commented, 12, 12);
        Assert.Equal("SELECT  1 + 2  FROM t", ApplyEdits(commented, unwrapped.Edits));
        Assert.Equal(10, unwrapped.CaretOffset);

        // '/*' inside a string literal is not treated as an enclosing block comment.
        const string inString = "SELECT '/* not comment */'";
        var insideString = SqlTextTransforms.ToggleBlockComment(inString, 12, 12);
        Assert.Equal("SELECT '/* n/**/ot comment */'", ApplyEdits(inString, insideString.Edits));
    }

    [Fact]
    public void Q41_MoveLinesUpAndDown_PreserveLineEndingsAndSelectionOffsets()
    {
        const string crlf = "A\r\nB\r\nC";
        var entries = ToEntries(crlf);

        // Move lines 2..3 ("B\r\nC") up above "A\r\n".
        var movedUp = SqlTextTransforms.MoveLinesUp(
            entries[0], [entries[1], entries[2]], selectionStart: 3, selectionEnd: 7, hasSelection: true, selectionReversed: false);
        Assert.Equal("B\r\nC\r\nA", ApplyEdits(crlf, movedUp.Edits));
        Assert.Equal(new TextSelectionSpan(0, 4), movedUp.Selection);

        // Move line 1 ("A") down below "B" with caret inside line 1.
        var movedDown = SqlTextTransforms.MoveLinesDown(
            [entries[0]], entries[1], selectionStart: 1, selectionEnd: 1, hasSelection: false, selectionReversed: false);
        Assert.Equal("B\r\nA\r\nC", ApplyEdits(crlf, movedDown.Edits));
        Assert.Equal(4, movedDown.CaretOffset);

        // Move lines 1..2 down below final line "C" (which has no trailing newline).
        var movedToBottom = SqlTextTransforms.MoveLinesDown(
            [entries[0], entries[1]], entries[2], selectionStart: 0, selectionEnd: 6, hasSelection: true, selectionReversed: false);
        Assert.Equal("C\r\nA\r\nB", ApplyEdits(crlf, movedToBottom.Edits));
        Assert.Equal(new TextSelectionSpan(3, 7), movedToBottom.Selection);
    }

    [Fact]
    public void Q41_SortLines_SortsAscendingCaseInsensitiveAndReturnsNullWhenUnchanged()
    {
        const string unsorted = "cherry\nApple\nbanana\napple";
        var result = SqlTextTransforms.SortLines(ToEntries(unsorted));
        Assert.NotNull(result);
        Assert.Equal("Apple\napple\nbanana\ncherry", ApplyEdits(unsorted, result.Value.Edits));

        // Already sorted -> no-op.
        Assert.Null(SqlTextTransforms.SortLines(ToEntries("Apple\napple\nbanana\ncherry")));
        // Single line -> no-op.
        Assert.Null(SqlTextTransforms.SortLines(ToEntries("only one")));
    }

    [Fact]
    public void Q41_JoinLines_TrimsInteriorWhitespaceAndSeparatesWithSingleSpace()
    {
        const string multiline = "    SELECT  \n        a,\n\n        b";
        var result = SqlTextTransforms.JoinLines(ToEntries(multiline));
        Assert.NotNull(result);
        Assert.Equal("    SELECT a, b", ApplyEdits(multiline, result.Value.Edits));
        Assert.Equal("    SELECT a, b".Length, result.Value.CaretOffset);
    }

    [Fact]
    public void Q41_ExpandSelectionToLine_SelectsFullLineAndAdvancesOnRepeat()
    {
        const string text = "SELECT 1\nFROM dbo.T\nWHERE 1 = 1";
        var entries = ToEntries(text);

        var first = SqlTextTransforms.ExpandSelectionToLine(entries, 3, 3);
        Assert.Equal(new TextSelectionSpan(0, 9), first);

        // Repeating expands to include line 2.
        var second = SqlTextTransforms.ExpandSelectionToLine(entries, first.Start, first.End);
        Assert.Equal(new TextSelectionSpan(0, 20), second);

        // Repeating again expands to include final line 3.
        var third = SqlTextTransforms.ExpandSelectionToLine(entries, second.Start, second.End);
        Assert.Equal(new TextSelectionSpan(0, text.Length), third);
    }

    [Fact]
    public void Q41_ExpandSelection_WalksOutwardThroughWordDelimitersLineParagraphAndDocument()
    {
        const string text = "SELECT COUNT(name) FROM sys.objects\nWHERE id = 1\n\nSELECT 2";
        // Caret on 'n' of 'name' (index 13).
        var s1 = SqlTextTransforms.ExpandSelection(text, 13, 13);
        Assert.Equal("name", text[s1.Start..s1.End]);

        var s2 = SqlTextTransforms.ExpandSelection(text, s1.Start, s1.End);
        Assert.Equal("(name)", text[s2.Start..s2.End]);

        var s3 = SqlTextTransforms.ExpandSelection(text, s2.Start, s2.End);
        Assert.Equal("SELECT COUNT(name) FROM sys.objects", text[s3.Start..s3.End]);

        var s4 = SqlTextTransforms.ExpandSelection(text, s3.Start, s3.End);
        Assert.Equal("SELECT COUNT(name) FROM sys.objects\n", text[s4.Start..s4.End]);

        var s5 = SqlTextTransforms.ExpandSelection(text, s4.Start, s4.End);
        Assert.Equal("SELECT COUNT(name) FROM sys.objects\nWHERE id = 1", text[s5.Start..s5.End]);

        var s6 = SqlTextTransforms.ExpandSelection(text, s5.Start, s5.End);
        Assert.Equal("SELECT COUNT(name) FROM sys.objects\nWHERE id = 1\n", text[s6.Start..s6.End]);

        var s7 = SqlTextTransforms.ExpandSelection(text, s6.Start, s6.End);
        Assert.Equal(text, text[s7.Start..s7.End]);
    }

    private static string ApplyEdits(string text, IReadOnlyList<TextEdit> edits)
    {
        var result = text;
        for (var i = edits.Count - 1; i >= 0; i--)
        {
            var edit = edits[i];
            result = result.Remove(edit.Offset, edit.Length).Insert(edit.Offset, edit.Replacement);
        }
        return result;
    }

    private static TextLineEntry[] ToEntries(string text)
    {
        var list = new List<TextLineEntry>();
        var i = 0;
        while (true)
        {
            var start = i;
            while (i < text.Length && text[i] is not ('\r' or '\n'))
                i++;
            var content = text[start..i];
            var delimStart = i;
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

            var delimiter = text[delimStart..i];
            list.Add(new TextLineEntry(start, content, delimiter));
            if (i >= text.Length)
            {
                if (delimiter.Length > 0)
                    list.Add(new TextLineEntry(i, string.Empty, string.Empty));
                break;
            }
        }
        return list.ToArray();
    }

    private static string Apply(string text, Func<IReadOnlyList<TextLineSpan>, IReadOnlyList<TextEdit>> transform)
    {
        var edits = transform(ToLines(text));
        var result = text;
        for (var i = edits.Count - 1; i >= 0; i--)
        {
            var edit = edits[i];
            result = result.Remove(edit.Offset, edit.Length).Insert(edit.Offset, edit.Replacement);
        }
        return result;
    }

    private static TextLineSpan[] ToLines(string text)
    {
        var parts = text.Split('\n');
        var lines = new TextLineSpan[parts.Length];
        var offset = 0;
        for (var i = 0; i < parts.Length; i++)
        {
            lines[i] = new TextLineSpan(offset, parts[i]);
            offset += parts[i].Length + 1;
        }
        return lines;
    }
}
