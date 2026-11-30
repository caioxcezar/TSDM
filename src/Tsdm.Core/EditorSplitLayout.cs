namespace Tsdm.Core;

/// <summary>Pure layout and focus-cycling calculations for split editor views (QE-001 §5, §7; QE-002 §7).</summary>
public static class EditorSplitLayout
{
    /// <summary>Default top-pane share when splitting via menu or double-clicking the split handle.</summary>
    public const double DefaultRatio = 0.5;

    /// <summary>Minimum height in DIPs for each pane when split.</summary>
    public const double MinPaneHeight = 40;

    /// <summary>Distance in DIPs from the top or bottom edge within which dragging collapses the split.</summary>
    public const double CollapseThreshold = 24;

    /// <summary>Height in DIPs of the horizontal divider between split panes.</summary>
    public const double DividerHeight = 4;

    /// <summary>Keyboard step fraction when resizing the split divider with Up/Down.</summary>
    public const double KeyboardResizeStep = 0.05;

    /// <summary>Computes the top-pane share in <c>(0, 1)</c> for a drag released at <paramref name="pointerY"/>,
    /// or <c>null</c> when the container is too small or the drag ended in the top/bottom collapse zone.</summary>
    public static double? ComputeSplitRatio(
        double pointerY,
        double containerHeight,
        double minPaneHeight = MinPaneHeight,
        double collapseThreshold = CollapseThreshold,
        double dividerHeight = DividerHeight)
    {
        if (double.IsNaN(pointerY) || double.IsNaN(containerHeight) || double.IsInfinity(containerHeight))
            return null;

        var usableHeight = containerHeight - dividerHeight;
        if (usableHeight < minPaneHeight * 2)
            return null;

        if (pointerY < collapseThreshold || pointerY > containerHeight - collapseThreshold)
            return null;

        var topHeight = Math.Clamp(pointerY, minPaneHeight, usableHeight - minPaneHeight);
        return topHeight / usableHeight;
    }

    /// <summary>Clamps an explicit split ratio so both panes respect <paramref name="minPaneHeight"/>
    /// when <paramref name="containerHeight"/> is known.</summary>
    public static double ClampRatio(
        double ratio,
        double containerHeight = 0,
        double minPaneHeight = MinPaneHeight,
        double dividerHeight = DividerHeight)
    {
        if (double.IsNaN(ratio) || double.IsInfinity(ratio))
            return DefaultRatio;

        var usableHeight = containerHeight - dividerHeight;
        if (usableHeight >= minPaneHeight * 2)
        {
            var minRatio = minPaneHeight / usableHeight;
            return Math.Clamp(ratio, minRatio, 1.0 - minRatio);
        }

        return Math.Clamp(ratio, 0.1, 0.9);
    }

    /// <summary>Adjusts a split ratio by <paramref name="delta"/> while keeping both panes above minimum height.</summary>
    public static double AdjustRatio(
        double currentRatio,
        double delta,
        double containerHeight = 0,
        double minPaneHeight = MinPaneHeight,
        double dividerHeight = DividerHeight) =>
        ClampRatio(currentRatio + delta, containerHeight, minPaneHeight, dividerHeight);

    /// <summary>Returns <c>true</c> when collapsing at <paramref name="pointerY"/> removes the top pane
    /// (dragged to the top edge), so the surviving single pane should keep the bottom pane's view state.</summary>
    public static bool ShouldKeepBottomPaneOnCollapse(
        double pointerY,
        double containerHeight,
        double collapseThreshold = CollapseThreshold) =>
        !double.IsNaN(pointerY) && pointerY < collapseThreshold && containerHeight > 0;

    /// <summary>Returns the next pane index when cycling with <c>F6</c> (<paramref name="delta"/> = +1)
    /// or <c>Shift+F6</c> (<paramref name="delta"/> = -1).</summary>
    public static int CyclePaneIndex(int currentIndex, int paneCount, int delta)
    {
        if (paneCount <= 0)
            return -1;
        if (currentIndex < 0 || currentIndex >= paneCount)
            return delta < 0 ? paneCount - 1 : 0;

        var normalizedDelta = delta % paneCount;
        return (currentIndex + normalizedDelta + paneCount) % paneCount;
    }
}
