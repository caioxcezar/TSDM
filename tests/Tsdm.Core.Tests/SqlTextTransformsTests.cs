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
