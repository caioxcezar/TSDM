using Tsdm.Core;
using Xunit;

namespace Tsdm.Core.Tests;

/// <summary>P2-001 plan diagram layout and zoom (issue #236).</summary>
public sealed class ExecutionPlanLayoutTests
{
    private static ExecutionPlanOperator Op(int id, double rows, long? actual = null, params ExecutionPlanOperator[] children) =>
        new(id, "Op" + id, "Op" + id, null, rows, 1, 0.1, actual, actual is null ? null : 1, children);

    [Fact]
    public void P2001_LayoutRunsRightToLeftWithParentsOnTheirFirstChildRow()
    {
        // 0 ← 1 ← (3, 4) and 0 ← 2
        var root = Op(0, 10, null, Op(1, 100, null, Op(3, 1000), Op(4, 1)), Op(2, 0));
        var layout = ExecutionPlanLayout.Compute(root);

        var at = layout.Nodes.ToDictionary(node => node.Operator.NodeId, node => (node.Column, node.Row));
        Assert.Equal((0, 0), at[0]);
        Assert.Equal((1, 0), at[1]);
        Assert.Equal((2, 0), at[3]);
        Assert.Equal((2, 1), at[4]);
        Assert.Equal((1, 2), at[2]);
        Assert.Equal(3 * ExecutionPlanLayout.NodeWidth + 2 * ExecutionPlanLayout.ColumnGap, layout.Width);
        Assert.Equal(3 * ExecutionPlanLayout.NodeHeight + 2 * ExecutionPlanLayout.RowGap, layout.Height);
        Assert.Equal(layout.Nodes.Count, layout.Nodes.Select(node => (node.X, node.Y)).Distinct().Count());

        // Every edge flows from a child at column c + 1 into its parent at column c; thickness grows with rows.
        Assert.Equal(4, layout.Edges.Count);
        Assert.All(layout.Edges, edge => Assert.Equal(edge.Parent.Column + 1, edge.Child.Column));
        var thickness = layout.Edges.ToDictionary(edge => edge.Child.Operator.NodeId, edge => edge.Thickness);
        Assert.Equal(ExecutionPlanLayout.MaxThickness, thickness[3]);
        Assert.Equal(ExecutionPlanLayout.MinThickness, thickness[2]);
        Assert.True(thickness[1] > thickness[4]);
    }

    [Fact]
    public void P2001_ActualRowsDriveArrowsWhenPresent()
    {
        var layout = ExecutionPlanLayout.Compute(Op(0, 1, 5, Op(1, 1, 500)));
        var edge = Assert.Single(layout.Edges);
        Assert.Equal((500d, true), (edge.Rows, edge.IsActualRows));
        Assert.Empty(ExecutionPlanLayout.Compute(null).Nodes);
        Assert.Equal(ExecutionPlanLayout.MinThickness, ExecutionPlanLayout.Thickness(0, 0));
    }

    [Fact]
    public void P2001_4_ZoomStepsAndFit()
    {
        Assert.Equal(1.25, ExecutionPlanZoom.In(1));
        Assert.Equal(1, ExecutionPlanZoom.Out(ExecutionPlanZoom.In(1)));
        Assert.Equal(ExecutionPlanZoom.Max, ExecutionPlanZoom.In(ExecutionPlanZoom.Max));
        Assert.Equal(ExecutionPlanZoom.Min, ExecutionPlanZoom.Out(ExecutionPlanZoom.Min));
        Assert.Equal(0.5, ExecutionPlanZoom.Fit(2000, 400, 1000, 800));
        Assert.Equal(1, ExecutionPlanZoom.Fit(200, 100, 1000, 800));
        Assert.Equal(ExecutionPlanZoom.Min, ExecutionPlanZoom.Fit(100000, 100, 1000, 800));
    }

    [Fact]
    public void P2001_8_ArrowKeyNavigationMovesAcrossTreeAndStatements()
    {
        var leafA = Op(3, 100);
        var leafB = Op(4, 50);
        var mid = Op(1, 200, null, leafA, leafB);
        var secondChild = Op(2, 10);
        var root1 = Op(0, 10, null, mid, secondChild);
        var root2 = Op(0, 5, null, Op(1, 5));

        var layouts = new[] { ExecutionPlanLayout.Compute(root1), ExecutionPlanLayout.Compute(root2) };

        Assert.Same(root1, ExecutionPlanLayout.Navigate(layouts, null, ExecutionPlanNavigationDirection.Right));
        Assert.Same(mid, ExecutionPlanLayout.Navigate(layouts, root1, ExecutionPlanNavigationDirection.Right));
        Assert.Same(leafA, ExecutionPlanLayout.Navigate(layouts, mid, ExecutionPlanNavigationDirection.Right));
        Assert.Same(leafA, ExecutionPlanLayout.Navigate(layouts, leafA, ExecutionPlanNavigationDirection.Right));
        Assert.Same(leafB, ExecutionPlanLayout.Navigate(layouts, leafA, ExecutionPlanNavigationDirection.Down));
        Assert.Same(leafA, ExecutionPlanLayout.Navigate(layouts, leafB, ExecutionPlanNavigationDirection.Up));
        Assert.Same(mid, ExecutionPlanLayout.Navigate(layouts, leafB, ExecutionPlanNavigationDirection.Left));
        Assert.Same(secondChild, ExecutionPlanLayout.Navigate(layouts, mid, ExecutionPlanNavigationDirection.Down));
        Assert.Same(mid, ExecutionPlanLayout.Navigate(layouts, secondChild, ExecutionPlanNavigationDirection.Up));
        Assert.Same(root1, ExecutionPlanLayout.Navigate(layouts, secondChild, ExecutionPlanNavigationDirection.Left));
        Assert.Same(root2, ExecutionPlanLayout.Navigate(layouts, secondChild, ExecutionPlanNavigationDirection.Down));
        Assert.Same(secondChild, ExecutionPlanLayout.Navigate(layouts, root2, ExecutionPlanNavigationDirection.Up));
        Assert.Null(ExecutionPlanLayout.Navigate([], null, ExecutionPlanNavigationDirection.Right));
    }
}
