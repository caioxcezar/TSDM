namespace Tsdm.Core;

/// <summary>Where one operator sits in a statement's plan diagram (P2-001 §4). Column 0 is the root, at the left;
/// data flows right to left.</summary>
public sealed record ExecutionPlanNodeLayout(ExecutionPlanOperator Operator, int Column, int Row, double X, double Y);

/// <summary>A data-flow arrow from <paramref name="Child"/> (right) into <paramref name="Parent"/> (left). Its
/// thickness grows with the rows it carries (P2-001 §4).</summary>
public sealed record ExecutionPlanEdgeLayout(
    ExecutionPlanNodeLayout Child,
    ExecutionPlanNodeLayout Parent,
    double Rows,
    bool IsActualRows,
    double Thickness);

/// <summary>The diagram of one statement's operator tree: node boxes, arrows and the overall size.</summary>
public sealed record ExecutionPlanLayout(
    IReadOnlyList<ExecutionPlanNodeLayout> Nodes,
    IReadOnlyList<ExecutionPlanEdgeLayout> Edges,
    double Width,
    double Height)
{
    public const double NodeWidth = 150;
    public const double NodeHeight = 96;
    public const double ColumnGap = 56;
    public const double RowGap = 18;
    public const double MinThickness = 1;
    public const double MaxThickness = 12;

    /// <summary>Lays out <paramref name="root"/> right to left. A parent shares the row of its first child; every
    /// leaf takes a new row, so boxes never overlap and each subtree stays in a band of rows †.</summary>
    public static ExecutionPlanLayout Compute(ExecutionPlanOperator? root)
    {
        if (root is null)
            return new ExecutionPlanLayout([], [], 0, 0);

        var nodes = new List<ExecutionPlanNodeLayout>();
        var links = new List<(ExecutionPlanNodeLayout Child, ExecutionPlanNodeLayout Parent)>();
        var nextRow = 0;

        ExecutionPlanNodeLayout Place(ExecutionPlanOperator node, int column)
        {
            var children = new List<ExecutionPlanNodeLayout>();
            foreach (var child in node.Children)
                children.Add(Place(child, column + 1));
            var row = children.Count > 0 ? children[0].Row : nextRow++;
            var placed = new ExecutionPlanNodeLayout(node, column, row, column * (NodeWidth + ColumnGap), row * (NodeHeight + RowGap));
            nodes.Add(placed);
            links.AddRange(children.Select(child => (child, placed)));
            return placed;
        }

        Place(root, 0);
        var maxRows = links.Count == 0 ? 0 : links.Max(link => Rows(link.Child.Operator).Rows);
        var edges = links.Select(link =>
        {
            var (rows, actual) = Rows(link.Child.Operator);
            return new ExecutionPlanEdgeLayout(link.Child, link.Parent, rows, actual, Thickness(rows, maxRows));
        }).ToList();
        var columns = nodes.Max(node => node.Column) + 1;
        return new ExecutionPlanLayout(
            [.. nodes.OrderBy(node => node.Column).ThenBy(node => node.Row)],
            edges,
            columns * NodeWidth + (columns - 1) * ColumnGap,
            nextRow * NodeHeight + (nextRow - 1) * RowGap);
    }

    /// <summary>Rows an arrow carries: the actual count when the plan has one, otherwise the estimate.</summary>
    public static (double Rows, bool IsActual) Rows(ExecutionPlanOperator node)
    {
        ArgumentNullException.ThrowIfNull(node);
        return node.ActualRows is { } actual ? (actual, true) : (node.EstimatedRows, false);
    }

    /// <summary>Arrow thickness on a log scale of the statement's largest flow, from 1 to 12 px †.</summary>
    public static double Thickness(double rows, double maxRows)
    {
        if (maxRows <= 0 || rows <= 0)
            return MinThickness;
        var share = Math.Log(1 + rows) / Math.Log(1 + maxRows);
        return MinThickness + (MaxThickness - MinThickness) * Math.Clamp(share, 0, 1);
    }

    /// <summary>Moves operator selection across one or more statement layouts using arrow keys (P2-001 §8).
    /// Because flow is right to left, <see cref="ExecutionPlanNavigationDirection.Right"/> moves from a parent to
    /// its first child and <see cref="ExecutionPlanNavigationDirection.Left"/> moves from a child to its parent.</summary>
    public static ExecutionPlanOperator? Navigate(
        IReadOnlyList<ExecutionPlanLayout> layouts,
        ExecutionPlanOperator? current,
        ExecutionPlanNavigationDirection direction)
    {
        ArgumentNullException.ThrowIfNull(layouts);
        var nonEmpty = layouts.Where(layout => layout.Nodes.Count > 0).ToArray();
        if (nonEmpty.Length == 0)
            return null;

        if (current is null)
            return nonEmpty[0].Nodes[0].Operator;

        var layoutIndex = -1;
        ExecutionPlanNodeLayout? currentNode = null;
        for (var i = 0; i < nonEmpty.Length; i++)
        {
            currentNode = nonEmpty[i].Nodes.FirstOrDefault(n => ReferenceEquals(n.Operator, current));
            if (currentNode is not null)
            {
                layoutIndex = i;
                break;
            }
        }
        if (currentNode is null)
            return nonEmpty[0].Nodes[0].Operator;

        var layout = nonEmpty[layoutIndex];
        switch (direction)
        {
            case ExecutionPlanNavigationDirection.Right:
                return current.Children.Count > 0 ? current.Children[0] : current;

            case ExecutionPlanNavigationDirection.Left:
                var edgeToParent = layout.Edges.FirstOrDefault(e => ReferenceEquals(e.Child.Operator, current));
                return edgeToParent?.Parent.Operator ?? current;

            case ExecutionPlanNavigationDirection.Down:
                var belowSameColumn = layout.Nodes
                    .Where(n => n.Column == currentNode.Column && n.Row > currentNode.Row)
                    .OrderBy(n => n.Row)
                    .FirstOrDefault();
                if (belowSameColumn is not null)
                    return belowSameColumn.Operator;
                var belowAny = layout.Nodes
                    .Where(n => n.Row > currentNode.Row)
                    .OrderBy(n => n.Row)
                    .ThenBy(n => Math.Abs(n.Column - currentNode.Column))
                    .FirstOrDefault();
                if (belowAny is not null)
                    return belowAny.Operator;
                return layoutIndex + 1 < nonEmpty.Length ? nonEmpty[layoutIndex + 1].Nodes[0].Operator : current;

            case ExecutionPlanNavigationDirection.Up:
                var aboveSameColumn = layout.Nodes
                    .Where(n => n.Column == currentNode.Column && n.Row < currentNode.Row)
                    .OrderByDescending(n => n.Row)
                    .FirstOrDefault();
                if (aboveSameColumn is not null)
                    return aboveSameColumn.Operator;
                var aboveAny = layout.Nodes
                    .Where(n => n.Row < currentNode.Row)
                    .OrderByDescending(n => n.Row)
                    .ThenBy(n => Math.Abs(n.Column - currentNode.Column))
                    .FirstOrDefault();
                if (aboveAny is not null)
                    return aboveAny.Operator;
                if (layoutIndex > 0)
                {
                    return nonEmpty[layoutIndex - 1].Nodes
                        .OrderByDescending(n => n.Row)
                        .ThenBy(n => n.Column)
                        .First().Operator;
                }
                return current;

            default:
                return current;
        }
    }
}

public enum ExecutionPlanNavigationDirection
{
    Left,
    Right,
    Up,
    Down
}

/// <summary>Zoom steps for the plan viewer (P2-001 §5, §6): Zoom In / Zoom Out step by 25 % between 10 % and
/// 400 %, and Zoom to Fit shows the whole diagram, never larger than 100 % †.</summary>
public static class ExecutionPlanZoom
{
    public const double Min = 0.1;
    public const double Max = 4;
    public const double Step = 1.25;

    public static double In(double zoom) => Math.Clamp(Snap(zoom * Step), Min, Max);

    public static double Out(double zoom) => Math.Clamp(Snap(zoom / Step), Min, Max);

    public static double Fit(double contentWidth, double contentHeight, double viewportWidth, double viewportHeight)
    {
        if (contentWidth <= 0 || contentHeight <= 0 || viewportWidth <= 0 || viewportHeight <= 0)
            return 1;
        return Math.Clamp(Math.Min(viewportWidth / contentWidth, viewportHeight / contentHeight), Min, 1);
    }

    /// <summary>Rounds to whole percent so repeated steps land back on 100 %.</summary>
    private static double Snap(double zoom) => Math.Round(zoom * 100) / 100;
}
