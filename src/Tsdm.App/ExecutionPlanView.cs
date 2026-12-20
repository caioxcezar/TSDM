using System.Globalization;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Markup.Xaml.MarkupExtensions;
using Avalonia.Media;
using Tsdm.Core;

namespace Tsdm.App;

/// <summary>Content of the results pane's Execution plan tab (P2-001 §4): one section per statement, headed by its
/// relative batch cost and statement text, then its operators drawn right to left and joined by data-flow arrows.
/// Zoom In / Zoom Out / Zoom to Fit, Ctrl+wheel, Ctrl+plus/minus and dragging an empty area to pan (P2-001 §5–§8).</summary>
internal sealed class ExecutionPlanView : ScrollViewer
{
    /// <summary>Statement text longer than this is elided in the section header (P2-001 §4).</summary>
    internal const int StatementTextLimit = 200;

    private readonly Localizer _language;
    private readonly LayoutTransformControl _zoomHost;
    private ExecutionPlan? _plan;
    private double _zoom = 1;
    private Point? _dragStart;
    private Vector _dragOffset;

    public ExecutionPlanView(Localizer language)
    {
        _language = language;
        Name = "ExecutionPlanView";
        Focusable = true;
        HorizontalScrollBarVisibility = ScrollBarVisibility.Auto;
        VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
        this.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "ExecutionPlanTab"));
        _zoomHost = new LayoutTransformControl { Name = "ExecutionPlanZoomHost", LayoutTransform = new ScaleTransform(1, 1) };
        // A transparent background lets an empty area take the press that starts a pan.
        this[!BackgroundProperty] = new DynamicResourceExtension("HitTestTransparentBrush");

        ContextMenu = new ContextMenu
        {
            Name = "ExecutionPlanMenu",
            Items =
            {
                MenuItem("ExecutionPlanZoomIn", ZoomIn, "Ctrl++"),
                MenuItem("ExecutionPlanZoomOut", ZoomOut, "Ctrl+-"),
                MenuItem("ExecutionPlanZoomToFit", ZoomToFit, null)
            }
        };
    }

    protected override Type StyleKeyOverride => typeof(ScrollViewer);

    public ExecutionPlan? Plan => _plan;

    /// <summary>The current scale, 1 = 100 %.</summary>
    internal double Zoom => _zoom;

    /// <summary>The unscaled size of all sections.</summary>
    internal Size ContentSize => _zoomHost.Child?.DesiredSize ?? default;

    internal bool IsPanning => _dragStart is not null;

    public void ShowPlan(ExecutionPlan? plan)
    {
        _plan = plan;
        Refresh();
        SetZoom(1);
        Offset = default;
    }

    public void Refresh()
    {
        if (_plan is not { } plan)
        {
            _zoomHost.Child = null;
            Content = null;
            return;
        }
        var sections = new StackPanel { Name = "ExecutionPlanSections", Spacing = 16, Margin = new Thickness(8) };
        sections.Classes.Add("resultsGrid");
        for (int i = 0; i < plan.Statements.Count; i++)
            sections.Children.Add(Section(i + 1, plan.Statements[i]));
        _zoomHost.Child = sections;
        Content = _zoomHost;
    }

    internal void ZoomIn() => SetZoom(ExecutionPlanZoom.In(_zoom));

    internal void ZoomOut() => SetZoom(ExecutionPlanZoom.Out(_zoom));

    /// <summary>Scales the whole plan to the visible area (never above 100 %) and scrolls to its start.</summary>
    internal void ZoomToFit()
    {
        if (_zoomHost.Child is not { } child)
            return;
        child.Measure(Size.Infinity);
        var size = child.DesiredSize;
        SetZoom(ExecutionPlanZoom.Fit(size.Width, size.Height, Viewport.Width, Viewport.Height));
        Offset = default;
    }

    internal void SetZoom(double zoom)
    {
        _zoom = Math.Clamp(zoom, ExecutionPlanZoom.Min, ExecutionPlanZoom.Max);
        _zoomHost.LayoutTransform = new ScaleTransform(_zoom, _zoom);
    }

    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        if (e.KeyModifiers.HasFlag(KeyModifiers.Control) && _plan is not null)
        {
            if (e.Delta.Y > 0)
                ZoomIn();
            else if (e.Delta.Y < 0)
                ZoomOut();
            e.Handled = true;
            return;
        }
        base.OnPointerWheelChanged(e);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.KeyModifiers == KeyModifiers.Control && _plan is not null)
        {
            if (e.Key is Key.OemPlus or Key.Add)
            {
                ZoomIn();
                e.Handled = true;
                return;
            }
            if (e.Key is Key.OemMinus or Key.Subtract)
            {
                ZoomOut();
                e.Handled = true;
                return;
            }
        }
        base.OnKeyDown(e);
    }

    // P2-001 §7.4: dragging an empty area of the plan pans it.
    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (_plan is null || !e.GetCurrentPoint(this).Properties.IsLeftButtonPressed || IsOnNode(e.Source))
            return;
        StartPan(e.GetPosition(this));
        e.Pointer.Capture(this);
        e.Handled = true;
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (_dragStart is not null)
            PanTo(e.GetPosition(this));
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (_dragStart is null)
            return;
        EndPan();
        e.Pointer.Capture(null);
    }

    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        base.OnPointerCaptureLost(e);
        EndPan();
    }

    internal void StartPan(Point at)
    {
        _dragStart = at;
        _dragOffset = Offset;
        Cursor = new Cursor(StandardCursorType.SizeAll);
    }

    internal void PanTo(Point at)
    {
        if (_dragStart is not { } start)
            return;
        var moved = _dragOffset - (at - start);
        Offset = new Vector(
            Math.Clamp(moved.X, 0, Math.Max(0, Extent.Width - Viewport.Width)),
            Math.Clamp(moved.Y, 0, Math.Max(0, Extent.Height - Viewport.Height)));
    }

    internal void EndPan()
    {
        _dragStart = null;
        Cursor = null;
    }

    private static bool IsOnNode(object? source)
    {
        for (var element = source as StyledElement; element != null; element = element.Parent)
        {
            if (element is Border { Tag: ExecutionPlanOperator })
                return true;
        }
        return false;
    }

    private MenuItem MenuItem(string key, Action run, string? gesture)
    {
        var item = new MenuItem { Name = key, InputGesture = gesture is null ? null : KeyGesture.Parse(gesture) };
        item.Bind(Avalonia.Controls.MenuItem.HeaderProperty, LocExtension.Bind(_language, key));
        item.Click += (_, _) => run();
        return item;
    }

    private StackPanel Section(int number, ExecutionPlanStatement statement)
    {
        var section = new StackPanel { Spacing = 2, Classes = { "executionPlanSection" }, HorizontalAlignment = HorizontalAlignment.Left };
        var heading = _language.Format("ExecutionPlanQueryCost", number, Percent(statement.RelativeCost));
        section.Children.Add(new TextBlock { Text = heading, FontWeight = FontWeight.SemiBold });
        section.Children.Add(new TextBlock
        {
            Text = Elide(statement.Text),
            TextWrapping = TextWrapping.NoWrap,
            Classes = { "executionPlanStatement" }
        });
        var layout = ExecutionPlanLayout.Compute(statement.Root);
        if (layout.Nodes.Count > 0)
            section.Children.Add(Diagram(layout));
        AutomationProperties.SetName(section, heading);
        return section;
    }

    private Canvas Diagram(ExecutionPlanLayout layout)
    {
        var canvas = new Canvas
        {
            Name = "ExecutionPlanDiagram",
            Width = layout.Width,
            Height = layout.Height,
            Margin = new Thickness(0, 8, 0, 0),
            Tag = layout
        };
        canvas.Children.Add(new ExecutionPlanArrows(layout) { Width = layout.Width, Height = layout.Height });
        foreach (var node in layout.Nodes)
        {
            var box = Node(node.Operator);
            Canvas.SetLeft(box, node.X);
            Canvas.SetTop(box, node.Y);
            canvas.Children.Add(box);
        }
        return canvas;
    }

    private Border Node(ExecutionPlanOperator node)
    {
        var lines = new StackPanel { Spacing = 1, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        lines.Children.Add(Icon(node.PhysicalOperation));
        lines.Children.Add(NodeText(node.PhysicalOperation, FontWeight.SemiBold));
        if (node.ShowsLogicalOperation)
            lines.Children.Add(NodeText(_language.Format("ExecutionPlanNodeLogical", node.LogicalOperation), FontWeight.Normal));
        if (!string.IsNullOrEmpty(node.ObjectName))
            lines.Children.Add(NodeText(node.ObjectName, FontWeight.Normal));
        lines.Children.Add(NodeText(_language.Format("ExecutionPlanOperatorCost", Percent(node.CostFraction)), FontWeight.Normal));
        if (node.ActualRows is { } actual)
        {
            lines.Children.Add(NodeText(_language.Format("ExecutionPlanNodeActualOfEstimated",
                actual.ToString("N0", CultureInfo.CurrentCulture), Rows(node.EstimatedRows)), FontWeight.Normal));
        }

        var description = Description(node);
        var box = new Border
        {
            Name = "ExecutionPlanNode",
            Width = ExecutionPlanLayout.NodeWidth,
            Height = ExecutionPlanLayout.NodeHeight,
            Padding = new Thickness(4),
            CornerRadius = new CornerRadius(3),
            BorderThickness = new Thickness(1),
            Classes = { "executionPlanOperator" },
            Tag = node,
            Child = lines
        };
        box.Bind(Border.BackgroundProperty, box.GetResourceObservable("QuickInfoBackgroundBrush"));
        box.Bind(Border.BorderBrushProperty, box.GetResourceObservable("QuickInfoBorderBrush"));
        AutomationProperties.SetName(box, description);
        ToolTip.SetTip(box, description);
        return box;
    }

    /// <summary>The operator as one line: name (logical), object, cost and row counts.</summary>
    internal string Description(ExecutionPlanOperator node)
    {
        var parts = new List<string>
        {
            node.ShowsLogicalOperation
                ? _language.Format("ExecutionPlanOperatorWithLogical", node.PhysicalOperation, node.LogicalOperation)
                : node.PhysicalOperation
        };
        if (!string.IsNullOrEmpty(node.ObjectName))
            parts.Add(node.ObjectName);
        parts.Add(_language.Format("ExecutionPlanOperatorCost", Percent(node.CostFraction)));
        parts.Add(_language.Format("ExecutionPlanEstimatedRows", Rows(node.EstimatedRows)));
        if (node.ActualRows is { } actual)
            parts.Add(_language.Format("ExecutionPlanActualRows", actual.ToString("N0", CultureInfo.CurrentCulture)));
        return string.Join(_language["ExecutionPlanPartSeparator"], parts);
    }

    /// <summary>TSDM's operator glyph †: a rounded tile with the initials of the first two words.</summary>
    private static Border Icon(string operation)
    {
        var words = operation.Split([' ', '(', ')'], StringSplitOptions.RemoveEmptyEntries);
        var initials = string.Concat(words.Take(2).Select(word => char.ToUpperInvariant(word[0])));
        var tile = new Border
        {
            Width = 30,
            Height = 30,
            CornerRadius = new CornerRadius(6),
            HorizontalAlignment = HorizontalAlignment.Center,
            Margin = new Thickness(0, 0, 0, 2),
            Child = new TextBlock
            {
                Text = initials,
                [!TextBlock.ForegroundProperty] = new DynamicResourceExtension("PlanOperatorTileForegroundBrush"),
                FontWeight = FontWeight.Bold,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            }
        };
        tile.Bind(Border.BackgroundProperty, tile.GetResourceObservable("LinkCellBrush"));
        return tile;
    }

    private static TextBlock NodeText(string text, FontWeight weight) => new()
    {
        Text = text,
        FontWeight = weight,
        [!TextBlock.FontSizeProperty] = new DynamicResourceExtension("PlanNodeFontSize"),
        TextAlignment = TextAlignment.Center,
        HorizontalAlignment = HorizontalAlignment.Center,
        TextTrimming = TextTrimming.CharacterEllipsis,
        MaxWidth = ExecutionPlanLayout.NodeWidth - 8
    };

    internal static string Elide(string text)
    {
        var single = string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        return single.Length <= StatementTextLimit ? single : string.Concat(single.AsSpan(0, StatementTextLimit), "…");
    }

    private static string Percent(double fraction) =>
        Math.Round(fraction * 100, MidpointRounding.AwayFromZero).ToString("0", CultureInfo.CurrentCulture);

    private static string Rows(double rows) =>
        rows.ToString(rows == Math.Floor(rows) ? "N0" : "N1", CultureInfo.CurrentCulture);
}

/// <summary>Draws a statement's data-flow arrows: from each child's left edge into its parent's right edge, with an
/// elbow halfway between the columns and the head at the parent (P2-001 §4).</summary>
internal sealed class ExecutionPlanArrows : Control
{
    private const double HeadLength = 7;

    internal ExecutionPlanArrows(ExecutionPlanLayout layout)
    {
        Layout = layout;
        IsHitTestVisible = false;
    }

    internal ExecutionPlanLayout Layout { get; }

    /// <summary>The polyline of <paramref name="edge"/>, from the child to the tip of the head.</summary>
    internal static IReadOnlyList<Point> Path(ExecutionPlanEdgeLayout edge)
    {
        var start = new Point(edge.Child.X, edge.Child.Y + ExecutionPlanLayout.NodeHeight / 2);
        var end = new Point(edge.Parent.X + ExecutionPlanLayout.NodeWidth, edge.Parent.Y + ExecutionPlanLayout.NodeHeight / 2);
        if (Math.Abs(start.Y - end.Y) < 0.5)
            return [start, end];
        var elbow = end.X + ExecutionPlanLayout.ColumnGap / 2;
        return [start, new Point(elbow, start.Y), new Point(elbow, end.Y), end];
    }

    public override void Render(DrawingContext context)
    {
        if (this.FindResource("SqlLineNumberBrush") is not IBrush brush)
            return;
        foreach (var edge in Layout.Edges)
        {
            var points = Path(edge);
            var tip = points[^1];
            var shaft = new List<Point>(points) { [^1] = new Point(tip.X + HeadLength, tip.Y) };
            var pen = new Pen(brush, edge.Thickness, lineJoin: PenLineJoin.Miter);
            for (var i = 0; i < shaft.Count - 1; i++)
                context.DrawLine(pen, shaft[i], shaft[i + 1]);
            var half = Math.Max(4, edge.Thickness / 2 + 3);
            var head = new StreamGeometry();
            using (var draw = head.Open())
            {
                draw.BeginFigure(tip, true);
                draw.LineTo(new Point(tip.X + HeadLength + 1, tip.Y - half));
                draw.LineTo(new Point(tip.X + HeadLength + 1, tip.Y + half));
                draw.EndFigure(true);
            }
            context.DrawGeometry(brush, null, head);
        }
    }
}
