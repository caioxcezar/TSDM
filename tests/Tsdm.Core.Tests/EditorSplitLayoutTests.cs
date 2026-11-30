using Tsdm.Core;
using Xunit;

namespace Tsdm.Core.Tests;

public sealed class EditorSplitLayoutTests
{
    [Fact]
    public void ComputeSplitRatio_ReturnsNullWhenContainerTooSmall()
    {
        Assert.Null(EditorSplitLayout.ComputeSplitRatio(40, 80));
        Assert.Null(EditorSplitLayout.ComputeSplitRatio(20, 0));
        Assert.Null(EditorSplitLayout.ComputeSplitRatio(double.NaN, 400));
    }

    [Fact]
    public void ComputeSplitRatio_ReturnsNullInTopOrBottomCollapseZone()
    {
        Assert.Null(EditorSplitLayout.ComputeSplitRatio(0, 400));
        Assert.Null(EditorSplitLayout.ComputeSplitRatio(EditorSplitLayout.CollapseThreshold - 1, 400));
        Assert.Null(EditorSplitLayout.ComputeSplitRatio(400 - EditorSplitLayout.CollapseThreshold + 1, 400));
        Assert.Null(EditorSplitLayout.ComputeSplitRatio(400, 400));
    }

    [Fact]
    public void ComputeSplitRatio_ClampsToMinimumPaneHeights()
    {
        const double height = 400;
        const double usable = height - EditorSplitLayout.DividerHeight;

        var nearTop = EditorSplitLayout.ComputeSplitRatio(EditorSplitLayout.CollapseThreshold, height);
        Assert.NotNull(nearTop);
        Assert.Equal(EditorSplitLayout.MinPaneHeight / usable, nearTop.Value, precision: 6);

        var nearBottom = EditorSplitLayout.ComputeSplitRatio(height - EditorSplitLayout.CollapseThreshold, height);
        Assert.NotNull(nearBottom);
        Assert.Equal((usable - EditorSplitLayout.MinPaneHeight) / usable, nearBottom.Value, precision: 6);
    }

    [Fact]
    public void ComputeSplitRatio_ComputesProportionalRatioInInterior()
    {
        const double height = 404; // usable = 400
        var ratio = EditorSplitLayout.ComputeSplitRatio(150, height);
        Assert.NotNull(ratio);
        Assert.Equal(150.0 / 400.0, ratio.Value, precision: 6);
    }

    [Fact]
    public void ShouldKeepBottomPaneOnCollapse_TrueOnlyWhenDraggedToTop()
    {
        Assert.True(EditorSplitLayout.ShouldKeepBottomPaneOnCollapse(5, 400));
        Assert.True(EditorSplitLayout.ShouldKeepBottomPaneOnCollapse(-10, 400));
        Assert.False(EditorSplitLayout.ShouldKeepBottomPaneOnCollapse(395, 400));
        Assert.False(EditorSplitLayout.ShouldKeepBottomPaneOnCollapse(200, 400));
    }

    [Fact]
    public void AdjustRatio_StepsAndClampsWithinBounds()
    {
        var up = EditorSplitLayout.AdjustRatio(0.5, -EditorSplitLayout.KeyboardResizeStep, 404);
        Assert.Equal(0.45, up, precision: 6);

        var clampedLow = EditorSplitLayout.AdjustRatio(0.1, -0.5, 404);
        Assert.Equal(EditorSplitLayout.MinPaneHeight / 400.0, clampedLow, precision: 6);

        var clampedHigh = EditorSplitLayout.AdjustRatio(0.9, 0.5, 404);
        Assert.Equal((400.0 - EditorSplitLayout.MinPaneHeight) / 400.0, clampedHigh, precision: 6);
    }

    [Theory]
    [InlineData(0, 2, 1, 1)]
    [InlineData(1, 2, 1, 0)]
    [InlineData(0, 2, -1, 1)]
    [InlineData(0, 3, 1, 1)]
    [InlineData(1, 3, 1, 2)]
    [InlineData(2, 3, 1, 0)]
    [InlineData(0, 3, -1, 2)]
    [InlineData(2, 3, -1, 1)]
    [InlineData(1, 3, -1, 0)]
    public void CyclePaneIndex_CyclesForwardAndBackwardAcrossTwoAndThreePanes(
        int current, int count, int delta, int expected)
    {
        Assert.Equal(expected, EditorSplitLayout.CyclePaneIndex(current, count, delta));
    }
}
