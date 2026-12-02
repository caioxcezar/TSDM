namespace Tsdm.Core;

/// <summary>Availability and target group indices for document tab-group actions (SH-006 §6, §7).</summary>
public readonly record struct TabGroupCapabilities(
    bool ShowTabGroupMenuItems,
    bool CanNewHorizontalTabGroup,
    bool CanNewVerticalTabGroup,
    bool CanMoveToNextTabGroup,
    bool CanMoveToPreviousTabGroup,
    int NextGroupIndex,
    int PreviousGroupIndex)
{
    /// <summary>True when at least one tab-group action is available for the target tab.</summary>
    public bool HasAnyAction =>
        CanNewHorizontalTabGroup || CanNewVerticalTabGroup || CanMoveToNextTabGroup || CanMoveToPreviousTabGroup;
}

/// <summary>Pure layout and availability rules for document tab groups (SH-006 §6, §7).</summary>
public static class TabGroupPolicy
{
    public static TabGroupCapabilities Evaluate(int groupCount, int groupIndex, int groupTabCount, int totalTabCount)
    {
        if (groupCount <= 0 || groupIndex < 0 || groupIndex >= groupCount || groupTabCount <= 0 || totalTabCount <= 0)
            return new TabGroupCapabilities(false, false, false, false, false, -1, -1);

        var showMenu = totalTabCount >= 2;
        var canSplit = groupTabCount >= 2;
        var canMoveNext = groupIndex + 1 < groupCount;
        var canMovePrevious = groupIndex > 0;

        return new TabGroupCapabilities(
            ShowTabGroupMenuItems: showMenu,
            CanNewHorizontalTabGroup: canSplit,
            CanNewVerticalTabGroup: canSplit,
            CanMoveToNextTabGroup: canMoveNext,
            CanMoveToPreviousTabGroup: canMovePrevious,
            NextGroupIndex: canMoveNext ? groupIndex + 1 : -1,
            PreviousGroupIndex: canMovePrevious ? groupIndex - 1 : -1);
    }

    public static int GetInsertionIndex(int existingCount, bool insertNewTabsToRight) =>
        insertNewTabsToRight ? Math.Max(0, existingCount) : 0;

    /// <summary>Computes normalized sibling proportions when splitting the pane at <paramref name="splitIndex"/>
    /// into two equal halves.</summary>
    public static double[] SplitSiblingProportions(IReadOnlyList<double> existingProportions, int splitIndex)
    {
        ArgumentNullException.ThrowIfNull(existingProportions);
        if (existingProportions.Count == 0)
            return [0.5, 0.5];
        if ((uint)splitIndex >= (uint)existingProportions.Count)
            throw new ArgumentOutOfRangeException(nameof(splitIndex));

        var result = new double[existingProportions.Count + 1];
        var allFinitePositive = existingProportions.All(p => double.IsFinite(p) && p > 0);
        if (!allFinitePositive)
        {
            var equal = 1.0 / result.Length;
            Array.Fill(result, equal);
            return result;
        }

        var sum = existingProportions.Sum();
        var dst = 0;
        for (var i = 0; i < existingProportions.Count; i++)
        {
            var normalized = existingProportions[i] / sum;
            if (i == splitIndex)
            {
                var half = normalized / 2.0;
                result[dst++] = half;
                result[dst++] = half;
            }
            else
            {
                result[dst++] = normalized;
            }
        }
        return result;
    }

    /// <summary>Computes normalized sibling proportions after removing one pane from a container.</summary>
    public static double[] NormalizeRemainingProportions(IReadOnlyList<double> remainingProportions)
    {
        ArgumentNullException.ThrowIfNull(remainingProportions);
        if (remainingProportions.Count == 0)
            return [];
        if (remainingProportions.Count == 1)
            return [1.0];

        var result = new double[remainingProportions.Count];
        var allFinitePositive = remainingProportions.All(p => double.IsFinite(p) && p > 0);
        if (!allFinitePositive)
        {
            var equal = 1.0 / result.Length;
            Array.Fill(result, equal);
            return result;
        }

        var sum = remainingProportions.Sum();
        for (var i = 0; i < remainingProportions.Count; i++)
            result[i] = remainingProportions[i] / sum;
        return result;
    }
}
