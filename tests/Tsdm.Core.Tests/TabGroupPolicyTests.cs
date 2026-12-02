using Tsdm.Core;
using Xunit;

namespace Tsdm.Core.Tests;

public class TabGroupPolicyTests
{
    [Fact]
    public void SH006_SingleTabHidesTabGroupMenuAndDisablesAllActions()
    {
        var capabilities = TabGroupPolicy.Evaluate(groupCount: 1, groupIndex: 0, groupTabCount: 1, totalTabCount: 1);

        Assert.False(capabilities.ShowTabGroupMenuItems);
        Assert.False(capabilities.CanNewHorizontalTabGroup);
        Assert.False(capabilities.CanNewVerticalTabGroup);
        Assert.False(capabilities.CanMoveToNextTabGroup);
        Assert.False(capabilities.CanMoveToPreviousTabGroup);
        Assert.False(capabilities.HasAnyAction);
        Assert.Equal(-1, capabilities.NextGroupIndex);
        Assert.Equal(-1, capabilities.PreviousGroupIndex);
    }

    [Fact]
    public void SH006_TwoTabsInSingleGroupAllowsSplitOnly()
    {
        var capabilities = TabGroupPolicy.Evaluate(groupCount: 1, groupIndex: 0, groupTabCount: 2, totalTabCount: 2);

        Assert.True(capabilities.ShowTabGroupMenuItems);
        Assert.True(capabilities.CanNewHorizontalTabGroup);
        Assert.True(capabilities.CanNewVerticalTabGroup);
        Assert.False(capabilities.CanMoveToNextTabGroup);
        Assert.False(capabilities.CanMoveToPreviousTabGroup);
        Assert.True(capabilities.HasAnyAction);
        Assert.Equal(-1, capabilities.NextGroupIndex);
        Assert.Equal(-1, capabilities.PreviousGroupIndex);
    }

    [Fact]
    public void SH006_TwoGroupsSingleTabEachAllowsOnlyDirectionalMove()
    {
        var first = TabGroupPolicy.Evaluate(groupCount: 2, groupIndex: 0, groupTabCount: 1, totalTabCount: 2);
        Assert.True(first.ShowTabGroupMenuItems);
        Assert.False(first.CanNewHorizontalTabGroup);
        Assert.False(first.CanNewVerticalTabGroup);
        Assert.True(first.CanMoveToNextTabGroup);
        Assert.False(first.CanMoveToPreviousTabGroup);
        Assert.Equal(1, first.NextGroupIndex);
        Assert.Equal(-1, first.PreviousGroupIndex);

        var second = TabGroupPolicy.Evaluate(groupCount: 2, groupIndex: 1, groupTabCount: 1, totalTabCount: 2);
        Assert.True(second.ShowTabGroupMenuItems);
        Assert.False(second.CanNewHorizontalTabGroup);
        Assert.False(second.CanNewVerticalTabGroup);
        Assert.False(second.CanMoveToNextTabGroup);
        Assert.True(second.CanMoveToPreviousTabGroup);
        Assert.Equal(-1, second.NextGroupIndex);
        Assert.Equal(0, second.PreviousGroupIndex);
    }

    [Fact]
    public void SH006_MiddleGroupWithMultipleTabsEnablesAllFourActions()
    {
        var capabilities = TabGroupPolicy.Evaluate(groupCount: 3, groupIndex: 1, groupTabCount: 2, totalTabCount: 4);

        Assert.True(capabilities.ShowTabGroupMenuItems);
        Assert.True(capabilities.CanNewHorizontalTabGroup);
        Assert.True(capabilities.CanNewVerticalTabGroup);
        Assert.True(capabilities.CanMoveToNextTabGroup);
        Assert.True(capabilities.CanMoveToPreviousTabGroup);
        Assert.Equal(2, capabilities.NextGroupIndex);
        Assert.Equal(0, capabilities.PreviousGroupIndex);
    }

    [Theory]
    [InlineData(0, 0, 1, 1)]
    [InlineData(1, -1, 2, 2)]
    [InlineData(1, 1, 2, 2)]
    [InlineData(2, 0, 0, 2)]
    [InlineData(2, 0, 1, 0)]
    public void SH006_InvalidInputsReturnAllDisabled(int groupCount, int groupIndex, int groupTabCount, int totalTabCount)
    {
        var capabilities = TabGroupPolicy.Evaluate(groupCount, groupIndex, groupTabCount, totalTabCount);

        Assert.False(capabilities.ShowTabGroupMenuItems);
        Assert.False(capabilities.HasAnyAction);
        Assert.Equal(-1, capabilities.NextGroupIndex);
        Assert.Equal(-1, capabilities.PreviousGroupIndex);
    }

    [Fact]
    public void SplitSiblingProportions_SplitsTargetHalfAndHandlesNaN()
    {
        var finite = TabGroupPolicy.SplitSiblingProportions([0.4, 0.6], splitIndex: 1);
        Assert.Equal(3, finite.Length);
        Assert.Equal(0.4, finite[0], precision: 6);
        Assert.Equal(0.3, finite[1], precision: 6);
        Assert.Equal(0.3, finite[2], precision: 6);

        var unset = TabGroupPolicy.SplitSiblingProportions([double.NaN, double.NaN], splitIndex: 0);
        Assert.Equal(3, unset.Length);
        Assert.All(unset, value => Assert.Equal(1.0 / 3.0, value, precision: 6));
    }

    [Fact]
    public void NormalizeRemainingProportions_ScalesSurvivingPanesToOne()
    {
        Assert.Empty(TabGroupPolicy.NormalizeRemainingProportions([]));
        Assert.Equal([1.0], TabGroupPolicy.NormalizeRemainingProportions([0.5]));

        var scaled = TabGroupPolicy.NormalizeRemainingProportions([0.2, 0.6]);
        Assert.Equal(0.25, scaled[0], precision: 6);
        Assert.Equal(0.75, scaled[1], precision: 6);

        var fallback = TabGroupPolicy.NormalizeRemainingProportions([double.NaN, 0.5]);
        Assert.Equal(0.5, fallback[0], precision: 6);
        Assert.Equal(0.5, fallback[1], precision: 6);
    }

    [Theory]
    [InlineData(3, false, 0)]
    [InlineData(3, true, 3)]
    [InlineData(0, true, 0)]
    [InlineData(0, false, 0)]
    public void GetInsertionIndex_RespectsInsertNewTabsToRight(int existingCount, bool insertRight, int expected)
    {
        Assert.Equal(expected, TabGroupPolicy.GetInsertionIndex(existingCount, insertRight));
    }
}
