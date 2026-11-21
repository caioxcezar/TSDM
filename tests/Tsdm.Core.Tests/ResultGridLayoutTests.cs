using Tsdm.Core;
using Xunit;

namespace Tsdm.Core.Tests;

public class ResultGridLayoutTests
{
    private const double Row = 19;

    [Theory]
    [InlineData("", "(No column name)")]
    [InlineData(null, "(No column name)")]
    [InlineData("Total", "Total")]
    [InlineData(" ", " ")]
    public void RS001_ExpressionWithoutAlias_ShowsNoColumnName(string? name, string expected) =>
        Assert.Equal(expected, ResultGridLayout.HeaderText(name, "(No column name)"));

    [Theory]
    [InlineData(50, 20, 62)]
    [InlineData(20, 80, 92)]
    [InlineData(100, 300, 260)]
    [InlineData(255, 0, 260)]
    public void RS001_InitialWidth_FitsWiderOfHeaderAndValuesPlusPaddingCappedAt260(double header, double value, double expected) =>
        Assert.Equal(expected, ResultGridLayout.InitialColumnWidth(header, value));

    [Fact]
    public void RS001_RowHeader_FitsLargestRowNumberAndNeverNarrows()
    {
        var layout = new ResultGridLayout([50], Row);
        Assert.Equal(ResultGridLayout.MinRowHeaderWidth, layout.RowHeaderWidth);
        Assert.False(layout.FitRowHeader(999, 6));
        Assert.True(layout.FitRowHeader(1_000_000, 6));
        Assert.Equal(7 * 6 + ResultGridLayout.CellPadding, layout.RowHeaderWidth);
        Assert.False(layout.FitRowHeader(10, 6));
        Assert.Equal(7 * 6 + ResultGridLayout.CellPadding, layout.RowHeaderWidth);
    }

    [Fact]
    public void RS001_VisibleRows_StartAtFirstRowAndStopAtRowCount()
    {
        var layout = new ResultGridLayout([50, 60], Row);
        // Header plus 10 full rows and part of an 11th.
        double height = Row * 11 + 5;
        Assert.Equal(10, layout.FullyVisibleRows(height));
        Assert.Equal((0, 11), layout.VisibleRowRange(0, 1_000_000, height));
        Assert.Equal((999_990, 10), layout.VisibleRowRange(999_990, 1_000_000, height));
        Assert.Equal((0, 0), layout.VisibleRowRange(0, 0, height));
    }

    [Fact]
    public void RS001_MillionRows_LastRowEndsAtBottomWhenScrolledToEnd()
    {
        var layout = new ResultGridLayout([50], Row);
        double height = Row * 21;
        Assert.Equal(1_000_000 - 20, layout.MaxFirstRow(1_000_000, height));
        var (first, count) = layout.VisibleRowRange(layout.MaxFirstRow(1_000_000, height), 1_000_000, height);
        Assert.Equal(1_000_000, first + count);
        Assert.Equal(0, layout.MaxFirstRow(5, height));
    }

    [Fact]
    public void RS001_VisibleColumns_FollowHorizontalOffsetBesideFrozenRowHeader()
    {
        var layout = new ResultGridLayout([100, 100, 100, 100], Row);
        // 30 px row header + 150 px of data.
        Assert.Equal((0, 2), layout.VisibleColumnRange(0, 180));
        Assert.Equal((1, 2), layout.VisibleColumnRange(100, 180));
        Assert.Equal((2, 2), layout.VisibleColumnRange(250, 180));
        Assert.Equal(400 - 150, layout.MaxHorizontalOffset(180));
        Assert.Equal(0, layout.MaxHorizontalOffset(1000));
    }

    [Fact]
    public void RS001_HitTest_FindsHeadersCellsAndBlankArea()
    {
        var layout = new ResultGridLayout([100, 50], Row);
        Assert.Equal(new GridCell(-1, -1), layout.HitTest(5, 5, 0, 0, 3));
        Assert.Equal(new GridCell(-1, 1), layout.HitTest(30 + 120, 5, 0, 0, 3));
        Assert.Equal(new GridCell(-1, 0), layout.HitTest(30 + 10, 5, 7, 0, 100));
        Assert.Equal(new GridCell(7, -1), layout.HitTest(5, Row + 1, 7, 0, 100));
        Assert.Equal(new GridCell(9, 1), layout.HitTest(30 + 10, Row * 3 + 1, 7, 90, 100));
        Assert.Null(layout.HitTest(30 + 151, Row + 1, 0, 0, 3));
        Assert.Null(layout.HitTest(40, Row * 5, 0, 0, 3));
    }

    [Fact]
    public void RS001_ScrollIntoView_MovesOffsetsAsLittleAsPossible()
    {
        var layout = new ResultGridLayout([100, 100, 300], Row);
        double height = Row * 11;
        Assert.Equal(5, layout.ScrollRowIntoView(7, 5, height));
        Assert.Equal(3, layout.ScrollRowIntoView(3, 5, height));
        Assert.Equal(11, layout.ScrollRowIntoView(20, 5, height));

        double width = 30 + 150;
        Assert.Equal(0, layout.ScrollColumnIntoView(0, 0, width));
        Assert.Equal(50, layout.ScrollColumnIntoView(1, 0, width));
        Assert.Equal(200, layout.ScrollColumnIntoView(2, 0, width));
        Assert.Equal(0, layout.ScrollColumnIntoView(0, 120, width));
    }
}
