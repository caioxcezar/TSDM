using System.Globalization;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Shapes;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Markup.Xaml.MarkupExtensions;
using Avalonia.Media;
using Avalonia.Threading;
using Tsdm.Core;

namespace Tsdm.App;

/// <summary>Content of the results pane's Execution plan tab (P2-001 §4): one section per statement, headed by its
/// relative batch cost and statement text, then its operators drawn right to left and joined by data-flow arrows.
/// Supports operator/arrow tooltips, warning badges, click and arrow-key selection, Properties window integration,
/// Zoom In / Zoom Out / Zoom to Fit, Ctrl+wheel, Ctrl+plus/minus and dragging an empty area to pan (P2-001 §5–§8).</summary>
internal sealed class ExecutionPlanView : ScrollViewer
{
    /// <summary>Statement text longer than this is elided in the section header (P2-001 §4).</summary>
    internal const int StatementTextLimit = 200;

    private readonly Localizer _language;
    private readonly LayoutTransformControl _zoomHost;
    private readonly MenuItem _saveAsItem;
    private readonly MenuItem _showXmlItem;
    private readonly MenuItem _compareItem;
    private readonly Dictionary<ExecutionPlanOperator, Border> _nodeBoxes = new(ReferenceEqualityComparer.Instance);
    private readonly List<ExecutionPlanLayout> _layouts = [];
    private ExecutionPlan? _plan;
    private ExecutionPlanOperator? _selectedOperator;
    private double _zoom = 1;
    private Point? _dragStart;
    private Vector _dragOffset;
    private bool _panMoved;
    private Func<ExecutionPlanOperator, ExecutionPlanComparisonRegion?>? _regionOf;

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

        _saveAsItem = MenuItem("ExecutionPlanSaveAs", () => SaveAsRequested?.Invoke(this, EventArgs.Empty), null);
        _showXmlItem = MenuItem("ExecutionPlanShowXml", () => ShowXmlRequested?.Invoke(this, EventArgs.Empty), null);
        _compareItem = MenuItem("ExecutionPlanCompareShowplan", () => _compareRequested?.Invoke(this, EventArgs.Empty), null);
        _saveAsItem.IsEnabled = false;
        _showXmlItem.IsEnabled = false;
        _compareItem.IsEnabled = false;
        _compareItem.IsVisible = false;

        ContextMenu = new ContextMenu
        {
            Name = "ExecutionPlanMenu",
            Items =
            {
                _saveAsItem,
                _showXmlItem,
                _compareItem,
                new Separator(),
                MenuItem("ExecutionPlanZoomIn", ZoomIn, "Ctrl++"),
                MenuItem("ExecutionPlanZoomOut", ZoomOut, "Ctrl+-"),
                MenuItem("ExecutionPlanZoomToFit", ZoomToFit, null),
                new Separator(),
                MenuItem("ExecutionPlanProperties", () => PropertiesRequested?.Invoke(this, EventArgs.Empty), "F4")
            }
        };
    }

    protected override Type StyleKeyOverride => typeof(ScrollViewer);

    public ExecutionPlan? Plan => _plan;

    /// <summary>The currently selected plan operator, or null when none is selected (P2-001 §5).</summary>
    public ExecutionPlanOperator? SelectedOperator => _selectedOperator;

    /// <summary>Raised when <see cref="SelectedOperator"/> changes.</summary>
    public event EventHandler? SelectedOperatorChanged;

    /// <summary>Raised when the user invokes the Properties item from the plan context menu (P2-001 §6).</summary>
    public event EventHandler? PropertiesRequested;

    /// <summary>Raised when the user invokes Save Execution Plan As... from the plan context menu (P2-001 §6, §7.5).</summary>
    public event EventHandler? SaveAsRequested;

    /// <summary>Raised when the user invokes Show Execution Plan XML... from the plan context menu (P2-001 §6, §7.6).</summary>
    public event EventHandler? ShowXmlRequested;

    /// <summary>Raised when the user invokes Compare Showplan from the plan context menu (P2-001 §6, §7.8). The
    /// item is offered only while a host handles this event.</summary>
    public event EventHandler? CompareRequested
    {
        add
        {
            _compareRequested += value;
            _compareItem.IsVisible = _compareRequested is not null;
        }
        remove
        {
            _compareRequested -= value;
            _compareItem.IsVisible = _compareRequested is not null;
        }
    }

    private EventHandler? _compareRequested;

    /// <summary>The current scale, 1 = 100 %.</summary>
    internal double Zoom => _zoom;

    /// <summary>The unscaled size of all sections.</summary>
    internal Size ContentSize => _zoomHost.Child?.DesiredSize ?? default;

    internal bool IsPanning => _dragStart is not null;

    public void ShowPlan(ExecutionPlan? plan)
    {
        _plan = plan;
        var hasPlan = plan is not null;
        _saveAsItem.IsEnabled = hasPlan;
        _showXmlItem.IsEnabled = hasPlan;
        _compareItem.IsEnabled = hasPlan;
        var hadSelection = _selectedOperator is not null;
        _selectedOperator = null;
        Refresh();
        SetZoom(1);
        Offset = default;
        if (hadSelection)
            SelectedOperatorChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Replaces the plan with a newer snapshot of the same run (P2-001 §7.3), keeping the zoom, the scroll
    /// position and the selected operator, matched by statement and node id.</summary>
    public void UpdatePlan(ExecutionPlan? plan)
    {
        if (_plan is null || plan is null)
        {
            ShowPlan(plan);
            return;
        }
        var selected = _selectedOperator is { } current ? Locate(_plan, current) : null;
        var offset = Offset;
        _plan = plan;
        _selectedOperator = selected is var (statement, nodeId) ? Find(plan, statement, nodeId) : null;
        Refresh();
        Offset = offset;
        if (selected is not null)
            SelectedOperatorChanged?.Invoke(this, EventArgs.Empty);

        static (int Statement, int NodeId)? Locate(ExecutionPlan plan, ExecutionPlanOperator op)
        {
            for (var i = 0; i < plan.Statements.Count; i++)
            {
                if (plan.Statements[i].Root?.Flatten().Any(item => ReferenceEquals(item.Operator, op)) == true)
                    return (i, op.NodeId);
            }
            return null;
        }

        static ExecutionPlanOperator? Find(ExecutionPlan plan, int statement, int nodeId) =>
            statement < plan.Statements.Count
                ? plan.Statements[statement].Root?.Flatten().Select(item => item.Operator)
                    .FirstOrDefault(item => item.NodeId == nodeId)
                : null;
    }

    public void Refresh()
    {
        _nodeBoxes.Clear();
        _layouts.Clear();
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
        if (_selectedOperator is { } selected && _nodeBoxes.TryGetValue(selected, out var box))
            ApplySelectionStyle(box, selected: true);
    }

    /// <summary>Selects <paramref name="op"/> (or clears selection when null) and updates the visual highlight.</summary>
    internal void SelectOperator(ExecutionPlanOperator? op, bool bringIntoView = false)
    {
        if (ReferenceEquals(_selectedOperator, op))
        {
            if (bringIntoView && op is not null && _nodeBoxes.TryGetValue(op, out var existing))
                existing.BringIntoView();
            return;
        }
        if (_selectedOperator is { } previous && _nodeBoxes.TryGetValue(previous, out var previousBox))
            ApplySelectionStyle(previousBox, selected: false);
        _selectedOperator = op;
        if (op is not null && _nodeBoxes.TryGetValue(op, out var nextBox))
        {
            ApplySelectionStyle(nextBox, selected: true);
            if (bringIntoView)
                nextBox.BringIntoView();
        }
        SelectedOperatorChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Puts this view in a Compare Showplan tab (P2-001 §7.8): operators in a matching region are drawn
    /// in its colour with its number, and <paramref name="extraItems"/> take the place of Compare Showplan in the
    /// context menu.</summary>
    internal void ShowComparison(ExecutionPlan plan, Func<ExecutionPlanOperator, ExecutionPlanComparisonRegion?> regionOf,
        params MenuItem[] extraItems)
    {
        _regionOf = regionOf;
        var index = ContextMenu!.Items.IndexOf(_compareItem);
        ContextMenu.Items.Remove(_compareItem);
        foreach (var item in extraItems)
            ContextMenu.Items.Insert(index++, item);
        ShowPlan(plan);
    }

    /// <summary>The matching region an operator node is drawn in, or null outside a comparison.</summary>
    internal ExecutionPlanComparisonRegion? RegionOf(ExecutionPlanOperator op) => _regionOf?.Invoke(op);

    /// <summary>The node box drawn for <paramref name="op"/>, or null when it is not in this view.</summary>
    internal Border? NodeBox(ExecutionPlanOperator op) => _nodeBoxes.GetValueOrDefault(op);

    /// <summary>Selects <paramref name="op"/> and scrolls so its node is centred in the view, as far as the scroll
    /// range allows (P2-001 §7.8).</summary>
    internal void CenterOn(ExecutionPlanOperator op)
    {
        SelectOperator(op);
        if (!_nodeBoxes.TryGetValue(op, out var box))
            return;
        UpdateLayout();
        if (box.TranslatePoint(new Point(box.Bounds.Width / 2, box.Bounds.Height / 2), _zoomHost) is not { } center)
            return;
        Offset = new Vector(
            Math.Clamp(center.X - Viewport.Width / 2, 0, Math.Max(0, Extent.Width - Viewport.Width)),
            Math.Clamp(center.Y - Viewport.Height / 2, 0, Math.Max(0, Extent.Height - Viewport.Height)));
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
        if (_plan is not null)
        {
            if (e.KeyModifiers == KeyModifiers.Control)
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
            else if (e.KeyModifiers == KeyModifiers.None)
            {
                ExecutionPlanNavigationDirection? direction = e.Key switch
                {
                    Key.Left => ExecutionPlanNavigationDirection.Left,
                    Key.Right => ExecutionPlanNavigationDirection.Right,
                    Key.Up => ExecutionPlanNavigationDirection.Up,
                    Key.Down => ExecutionPlanNavigationDirection.Down,
                    _ => null
                };
                if (direction is { } dir)
                {
                    var next = ExecutionPlanLayout.Navigate(_layouts, _selectedOperator, dir);
                    if (next is not null)
                        SelectOperator(next, bringIntoView: true);
                    e.Handled = true;
                    return;
                }
            }
        }
        base.OnKeyDown(e);
    }

    // P2-001 §5, §7.4: clicking an operator selects it; dragging an empty area pans the plan.
    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (_plan is null)
            return;
        var point = e.GetCurrentPoint(this);
        if (FindOperator(e.Source) is { } op)
        {
            if (point.Properties.IsLeftButtonPressed || point.Properties.IsRightButtonPressed)
            {
                SelectOperator(op);
                Focus();
                if (point.Properties.IsLeftButtonPressed)
                    e.Handled = true;
            }
            return;
        }
        if (!point.Properties.IsLeftButtonPressed)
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
        var moved = _panMoved;
        EndPan();
        e.Pointer.Capture(null);
        if (!moved)
            SelectOperator(null);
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
        _panMoved = false;
        Cursor = new Cursor(StandardCursorType.SizeAll);
    }

    internal void PanTo(Point at)
    {
        if (_dragStart is not { } start)
            return;
        var delta = at - start;
        if (Math.Abs(delta.X) >= 4 || Math.Abs(delta.Y) >= 4)
            _panMoved = true;
        var moved = _dragOffset - delta;
        Offset = new Vector(
            Math.Clamp(moved.X, 0, Math.Max(0, Extent.Width - Viewport.Width)),
            Math.Clamp(moved.Y, 0, Math.Max(0, Extent.Height - Viewport.Height)));
    }

    internal void EndPan()
    {
        _dragStart = null;
        _panMoved = false;
        Cursor = null;
    }

    private static ExecutionPlanOperator? FindOperator(object? source)
    {
        for (var element = source as StyledElement; element != null; element = element.Parent)
        {
            if (element is Border { Tag: ExecutionPlanOperator op })
                return op;
        }
        return null;
    }

    private void ApplySelectionStyle(Border box, bool selected)
    {
        var op = (ExecutionPlanOperator)box.Tag!;
        box.Classes.Set("selected", selected);
        box.BorderThickness = new Thickness(selected ? 3 : RegionOf(op) is null ? 1 : 2);
        box.Bind(Border.BorderBrushProperty, box.GetResourceObservable(BorderBrushKey(op, selected)));
    }

    private string BorderBrushKey(ExecutionPlanOperator op, bool selected) =>
        selected ? "LinkCellBrush"
        : RegionOf(op) is { } region ? RegionBrushKey(region, fill: false)
        : "QuickInfoBorderBrush";

    /// <summary>Regions cycle through the theme's comparison colours; the badge number tells them apart †.</summary>
    internal static string RegionBrushKey(ExecutionPlanComparisonRegion region, bool fill) =>
        FormattableString.Invariant($"PlanCompareRegion{(region.Number - 1) % RegionColorCount + 1}{(fill ? "FillBrush" : "Brush")}");

    internal const int RegionColorCount = 6;

    // P2-001 §7.8 †: the region number in the region colour, top left, so matches do not rely on colour alone.
    private Border RegionBadge(ExecutionPlanComparisonRegion region)
    {
        var badge = new Border
        {
            Name = "ExecutionPlanRegionBadge",
            MinWidth = 16,
            Height = 16,
            Padding = new Thickness(3, 0),
            CornerRadius = new CornerRadius(8),
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Top,
            IsHitTestVisible = false,
            Child = new TextBlock
            {
                Text = region.Number.ToString(_language.Culture),
                [!TextBlock.FontSizeProperty] = new DynamicResourceExtension("PlanRegionBadgeFontSize"),
                FontWeight = FontWeight.Bold,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                [!TextBlock.ForegroundProperty] = new DynamicResourceExtension("PlanOperatorTileForegroundBrush")
            }
        };
        badge.Bind(Border.BackgroundProperty, badge.GetResourceObservable(RegionBrushKey(region, fill: false)));
        return badge;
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
        _layouts.Add(layout);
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
        foreach (var edge in layout.Edges)
        {
            var hitTarget = new Polyline
            {
                Name = "ExecutionPlanArrowHitTarget",
                Points = new Points(ExecutionPlanArrows.Path(edge)),
                [!Shape.StrokeProperty] = new DynamicResourceExtension("HitTestTransparentBrush"),
                StrokeThickness = Math.Max(10, edge.Thickness + 6),
                StrokeJoin = PenLineJoin.Miter,
                Tag = edge
            };
            ToolTip.SetTip(hitTarget, BuildArrowTooltipControl(edge));
            canvas.Children.Add(hitTarget);
        }
        foreach (var node in layout.Nodes)
        {
            var box = Node(node.Operator);
            Canvas.SetLeft(box, node.X);
            Canvas.SetTop(box, node.Y);
            canvas.Children.Add(box);
            _nodeBoxes[node.Operator] = box;
        }
        return canvas;
    }

    private Border Node(ExecutionPlanOperator node)
    {
        var lines = new StackPanel { Spacing = 1, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        lines.Children.Add(Icon(node));
        lines.Children.Add(NodeText(node.PhysicalOperation, FontWeight.SemiBold));
        if (node.ShowsLogicalOperation)
            lines.Children.Add(NodeText(_language.Format("ExecutionPlanNodeLogical", node.LogicalOperation), FontWeight.Normal));
        if (!string.IsNullOrEmpty(node.ObjectName))
            lines.Children.Add(NodeText(node.ObjectName, FontWeight.Normal));
        if (node.Live is { } live)
        {
            // P2-001 §7.3: a live operator shows its elapsed time and its rows so far against the estimate.
            lines.Children.Add(NodeText(_language.Format("ExecutionPlanNodeLiveElapsed", Seconds(live.ElapsedMs)), FontWeight.Normal));
            lines.Children.Add(NodeText(_language.Format("ExecutionPlanNodeLiveProgress",
                live.Rows.ToString("N0", _language.Culture), live.EstimatedRows.ToString("N0", _language.Culture),
                LivePercent(live)), FontWeight.Normal));
        }
        else
            lines.Children.Add(NodeText(_language.Format("ExecutionPlanOperatorCost", Percent(node.CostFraction)), FontWeight.Normal));
        if (node.Live is null && node.ActualRows is { } actual)
        {
            lines.Children.Add(NodeText(_language.Format("ExecutionPlanNodeActualOfEstimated",
                actual.ToString("N0", CultureInfo.CurrentCulture), Rows(node.EstimatedRows)), FontWeight.Normal));
        }

        var region = RegionOf(node);
        Control content = lines;
        if (node.HasWarnings || region is not null)
        {
            var overlay = new Grid();
            overlay.Children.Add(lines);
            if (node.HasWarnings)
                overlay.Children.Add(WarningBadge());
            if (region is not null)
                overlay.Children.Add(RegionBadge(region));
            content = overlay;
        }

        var description = Description(node);
        if (region is not null)
            description += _language["ExecutionPlanPartSeparator"] + _language.Format("ExecutionPlanCompareRegionName", region.Number);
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
            Child = content
        };
        box.Bind(Border.BackgroundProperty, box.GetResourceObservable(
            region is null ? "QuickInfoBackgroundBrush" : RegionBrushKey(region, fill: true)));
        box.Bind(Border.BorderBrushProperty, box.GetResourceObservable(BorderBrushKey(node, selected: false)));
        if (region is not null)
        {
            box.Classes.Add("comparisonRegion");
            box.BorderThickness = new Thickness(2);
        }
        AutomationProperties.SetName(box, description);
        ToolTip.SetTip(box, BuildOperatorTooltipControl(node));
        return box;
    }

    private Control WarningBadge()
    {
        var canvas = new Canvas
        {
            Name = "ExecutionPlanWarningBadge",
            Width = 16,
            Height = 14,
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Top,
            IsHitTestVisible = false
        };
        var triangle = new Avalonia.Controls.Shapes.Path
        {
            Data = Geometry.Parse("M 8,1 L 15,13 L 1,13 Z"),
            StrokeThickness = 1.2,
            StrokeJoin = PenLineJoin.Round
        };
        triangle.Bind(Shape.FillProperty, new DynamicResourceExtension("WarningBannerIconBrush"));
        triangle.Bind(Shape.StrokeProperty, new DynamicResourceExtension("QuickInfoBorderBrush"));
        var mark = new Avalonia.Controls.Shapes.Path
        {
            Data = Geometry.Parse("M 8,5 L 8,9 M 8,10.8 L 8,11.6"),
            StrokeThickness = 1.5,
            StrokeLineCap = PenLineCap.Round
        };
        mark.Bind(Shape.StrokeProperty, new DynamicResourceExtension("PlanOperatorTileForegroundBrush"));
        canvas.Children.Add(triangle);
        canvas.Children.Add(mark);
        canvas.Bind(AutomationProperties.NameProperty, LocExtension.Bind(_language, "ExecutionPlanWarningBadge"));
        return canvas;
    }

    internal Control BuildOperatorTooltipControl(ExecutionPlanOperator node)
    {
        var model = ExecutionPlanOperatorProperties.BuildTooltip(node, key => _language[key], _language.Culture);
        var root = new StackPanel { Name = "ExecutionPlanOperatorTooltip", Spacing = 4, MaxWidth = 440 };

        var header = new StackPanel { Spacing = 1 };
        header.Children.Add(new TextBlock { Text = model.Title, FontWeight = FontWeight.Bold, TextWrapping = TextWrapping.Wrap });
        if (!string.IsNullOrEmpty(model.Subtitle))
            header.Children.Add(new TextBlock { Text = model.Subtitle, FontStyle = FontStyle.Italic, TextWrapping = TextWrapping.Wrap });
        root.Children.Add(header);

        root.Children.Add(TooltipDivider());
        root.Children.Add(MetricsGrid(model.Metrics));

        if (model.Details.Count > 0)
        {
            root.Children.Add(TooltipDivider());
            foreach (var detail in model.Details)
            {
                var block = new StackPanel { Spacing = 1 };
                block.Children.Add(new TextBlock { Text = detail.Label, FontWeight = FontWeight.SemiBold });
                block.Children.Add(new TextBlock { Text = detail.Value, TextWrapping = TextWrapping.Wrap });
                root.Children.Add(block);
            }
        }

        if (model.Warnings.Count > 0)
        {
            root.Children.Add(TooltipDivider());
            var warningHeader = new TextBlock
            {
                Text = _language["ExecutionPlanPropertyWarnings"],
                FontWeight = FontWeight.SemiBold
            };
            warningHeader[!TextBlock.ForegroundProperty] = new DynamicResourceExtension("WarningBannerIconBrush");
            root.Children.Add(warningHeader);
            foreach (var warning in model.Warnings)
                root.Children.Add(new TextBlock { Text = warning, TextWrapping = TextWrapping.Wrap });
        }

        return root;
    }

    internal Control BuildArrowTooltipControl(ExecutionPlanEdgeLayout edge)
    {
        var model = ExecutionPlanOperatorProperties.BuildArrowTooltip(edge, key => _language[key], _language.Culture);
        var root = new StackPanel { Name = "ExecutionPlanArrowTooltip", Spacing = 4, MaxWidth = 360 };
        root.Children.Add(MetricsGrid(model.Metrics));
        return root;
    }

    private static Grid MetricsGrid(IReadOnlyList<ExecutionPlanTooltipRow> rows)
    {
        var grid = new Grid
        {
            ColumnDefinitions =
            {
                new ColumnDefinition(GridLength.Auto),
                new ColumnDefinition(16, GridUnitType.Pixel),
                new ColumnDefinition(GridLength.Star)
            }
        };
        for (var i = 0; i < rows.Count; i++)
        {
            grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            var label = new TextBlock { Text = rows[i].Label, Margin = new Thickness(0, 1) };
            var value = new TextBlock
            {
                Text = rows[i].Value,
                HorizontalAlignment = HorizontalAlignment.Right,
                TextAlignment = TextAlignment.Right,
                Margin = new Thickness(0, 1)
            };
            Grid.SetRow(label, i);
            Grid.SetColumn(label, 0);
            Grid.SetRow(value, i);
            Grid.SetColumn(value, 2);
            grid.Children.Add(label);
            grid.Children.Add(value);
        }
        return grid;
    }

    private static Border TooltipDivider()
    {
        var divider = new Border { Height = 1, Margin = new Thickness(0, 2) };
        divider[!Border.BackgroundProperty] = new DynamicResourceExtension("QuickInfoBorderBrush");
        return divider;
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
        if (node.Live is { } live)
        {
            parts.Add(_language.Format("ExecutionPlanLiveElapsed", Seconds(live.ElapsedMs)));
            parts.Add(_language.Format("ExecutionPlanLiveProgress", LivePercent(live)));
            if (live.IsRunning)
                parts.Add(_language["ExecutionPlanLiveRunning"]);
        }
        return string.Join(_language["ExecutionPlanPartSeparator"], parts);
    }

    /// <summary>TSDM's original operator glyph (P2-001 §4; OQ-029).</summary>
    private static ExecutionPlanOperatorIconImage Icon(ExecutionPlanOperator node) => new()
    {
        Name = "ExecutionPlanOperatorIcon",
        IconKey = ExecutionPlanOperatorIcons.ResolveKey(node),
        Width = 28,
        Height = 28,
        HorizontalAlignment = HorizontalAlignment.Center
    };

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

    private string Seconds(long milliseconds) =>
        (milliseconds / 1000.0).ToString("0.000", _language.Culture);

    private static string LivePercent(ExecutionPlanLiveStatus live) =>
        live.Progress is { } progress ? Percent(progress) : "0";

    private static string Rows(double rows) =>
        rows.ToString(rows == Math.Floor(rows) ? "N0" : "N1", CultureInfo.CurrentCulture);
}

/// <summary>Draws a statement's data-flow arrows: from each child's left edge into its parent's right edge, with an
/// elbow halfway between the columns and the head at the parent (P2-001 §4).</summary>
internal sealed class ExecutionPlanArrows : Control
{
    private const double HeadLength = 7;

    internal static readonly StyledProperty<IBrush?> ArrowBrushProperty =
        AvaloniaProperty.Register<ExecutionPlanArrows, IBrush?>(nameof(ArrowBrush));

    static ExecutionPlanArrows()
    {
        AffectsRender<ExecutionPlanArrows>(ArrowBrushProperty);
    }

    /// <summary>Dash and gap lengths of a running operator's arrow in pixels, whatever its thickness (P2-001 §7.3 †).</summary>
    internal const double DashLength = 6;
    internal const double GapLength = 4;
    /// <summary>How often the dashes of running arrows advance.</summary>
    internal static readonly TimeSpan AnimationInterval = TimeSpan.FromMilliseconds(100);

    private readonly DispatcherTimer? _animation;

    internal ExecutionPlanArrows(ExecutionPlanLayout layout)
    {
        Layout = layout;
        IsHitTestVisible = false;
        this[!ArrowBrushProperty] = new DynamicResourceExtension("SqlLineNumberBrush");
        if (layout.Edges.Any(IsDashed))
        {
            _animation = new DispatcherTimer { Interval = AnimationInterval };
            _animation.Tick += (_, _) =>
            {
                // The dashes move from the producing child toward its parent, the direction rows flow.
                DashOffset = (DashOffset - 2) % (DashLength + GapLength);
                InvalidateVisual();
            };
        }
    }

    /// <summary>True while a live operator is still producing rows: its arrow is drawn dashed and animated.</summary>
    internal static bool IsDashed(ExecutionPlanEdgeLayout edge) => edge.Child.Operator.Live is { IsRunning: true };

    /// <summary>True while the dashes of running arrows are moving.</summary>
    internal bool IsDashAnimationRunning => _animation?.IsEnabled == true;

    internal double DashOffset { get; private set; }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _animation?.Start();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        _animation?.Stop();
        base.OnDetachedFromVisualTree(e);
    }

    internal ExecutionPlanLayout Layout { get; }

    internal IBrush? ArrowBrush
    {
        get => GetValue(ArrowBrushProperty);
        set => SetValue(ArrowBrushProperty, value);
    }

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
        if (ArrowBrush is not { } brush)
            return;
        foreach (var edge in Layout.Edges)
        {
            var points = Path(edge);
            var tip = points[^1];
            var shaft = new List<Point>(points) { [^1] = new Point(tip.X + HeadLength, tip.Y) };
            var pen = IsDashed(edge)
                // Avalonia measures dashes in multiples of the pen thickness.
                ? new Pen(brush, edge.Thickness, new DashStyle(
                    [DashLength / edge.Thickness, GapLength / edge.Thickness], DashOffset / edge.Thickness),
                    lineJoin: PenLineJoin.Miter)
                : new Pen(brush, edge.Thickness, lineJoin: PenLineJoin.Miter);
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
