using Tsdm.Core;
using Xunit;

namespace Tsdm.Core.Tests;

public class RectangularSelectionTextTests
{
    [Fact]
    public void FormatCopy_PreservesAllRowsIncludingLeadingMiddleAndTrailingEmptySlices()
    {
        Assert.Equal("a1\na2\na3", RectangularSelectionText.FormatCopy(["a1", "a2", "a3"], "\n"));
        Assert.Equal("\n3456\ncdef", RectangularSelectionText.FormatCopy(["", "3456", "cdef"], "\n"));
        Assert.Equal("3456\n\ncdef", RectangularSelectionText.FormatCopy(["3456", "", "cdef"], "\n"));
        Assert.Equal("3456\ncdef\n", RectangularSelectionText.FormatCopy(["3456", "cdef", ""], "\n"));
        Assert.Equal("a1\r\na2", RectangularSelectionText.FormatCopy(["a1", "a2"], "\r\n"));
        Assert.Equal(string.Empty, RectangularSelectionText.FormatCopy([], "\n"));
    }

    [Fact]
    public void SplitLines_HandlesLfCrLfCrAndEmptyBoundaries()
    {
        Assert.Equal(["a", "b", "c"], RectangularSelectionText.SplitLines("a\nb\nc"));
        Assert.Equal(["a", "b", "c"], RectangularSelectionText.SplitLines("a\r\nb\r\nc"));
        Assert.Equal(["", "b", ""], RectangularSelectionText.SplitLines("\nb\r"));
        Assert.Equal([""], RectangularSelectionText.SplitLines(string.Empty));
    }

    [Fact]
    public void PlanInsertPaste_AlignsColumnPadsShortLinesAndAppendsPastEnd()
    {
        // Document:
        // "SELECT a1, b1\n" (offset 0, len 13)
        // "SELECT\n"        (offset 14, len 6)
        var text = "SELECT a1, b1\nSELECT";
        TextLineSpan[] targetLines =
        [
            new(0, "SELECT a1, b1"),
            new(14, "SELECT")
        ];

        var plan = RectangularSelectionText.PlanInsertPaste(
            targetLines,
            text.Length,
            targetVisualColumn: 11,
            pasteLines: ["x1", "x2", "x3"],
            newLine: "\n");

        var result = Apply(text, plan.Edits);
        Assert.Equal("SELECT a1, x1b1\nSELECT     x2\n           x3", result);
        Assert.Equal(2, plan.FinalLineOffsetIndex);
        Assert.Equal(13, plan.FinalColumn);
    }

    [Fact]
    public void PlanReplacePaste_ReplacesSelectionAndExtendsIntoFollowingLines()
    {
        var text = "aa11\nbb22\ncc33";
        RectangularSelectionSegment[] segments =
        [
            new(0, "aa11", 2, 2, 2),
            new(5, "bb22", 7, 2, 2)
        ];
        TextLineSpan[] following = [new(10, "cc33")];

        var plan = RectangularSelectionText.PlanReplacePaste(
            segments,
            following,
            text.Length,
            pasteLines: ["XX", "YY", "ZZ"],
            newLine: "\n");

        var result = Apply(text, plan.Edits);
        Assert.Equal("aaXX\nbbYY\nccZZ33", result);
        Assert.Equal(2, plan.FinalLineOffsetIndex);
        Assert.Equal(4, plan.FinalColumn);
    }

    [Fact]
    public void RectangularClipboardTracker_MatchesNormalizedLineEndingsAndClearsOnStreamCopy()
    {
        var tracker = new RectangularClipboardTracker();
        tracker.MarkRectangular("a1\na2\na3");

        Assert.True(tracker.IsRectangularMatch("a1\na2\na3"));
        Assert.True(tracker.IsRectangularMatch("a1\r\na2\r\na3"));
        Assert.False(tracker.IsRectangularMatch("a1\na2"));

        tracker.MarkStream();
        Assert.False(tracker.IsRectangularMatch("a1\na2\na3"));
    }

    [Fact]
    public void TypingUndoGrouping_ContinuesRectangularGroupsConsecutiveWordRuns()
    {
        var grouping = new TypingUndoGrouping();

        Assert.False(grouping.ContinuesRectangular("a", 1, 3, 4, replacesSelection: false));
        Assert.True(grouping.ContinuesRectangular("b", 1, 3, 5, replacesSelection: false));
        Assert.True(grouping.ContinuesRectangular("c", 1, 3, 6, replacesSelection: false));
        // Non-word breaks the burst.
        Assert.False(grouping.ContinuesRectangular(".", 1, 3, 7, replacesSelection: false));
        // New line range breaks the burst.
        Assert.False(grouping.ContinuesRectangular("d", 1, 2, 8, replacesSelection: false));
        // Switching to linear breaks the burst.
        Assert.False(grouping.Continues("e", 10, replacesSelection: false));
        // Replacing a non-empty rectangular selection breaks the burst.
        Assert.False(grouping.ContinuesRectangular("x", 1, 3, 4, replacesSelection: true));
        Assert.False(grouping.ContinuesRectangular("y", 1, 3, 5, replacesSelection: false));
        Assert.True(grouping.ContinuesRectangular("z", 1, 3, 6, replacesSelection: false));
    }

    private static string Apply(string source, IReadOnlyList<TextEdit> edits)
    {
        var current = source;
        for (var i = edits.Count - 1; i >= 0; i--)
        {
            var edit = edits[i];
            current = current[..edit.Offset] + edit.Replacement + current[(edit.Offset + edit.Length)..];
        }
        return current;
    }
}
