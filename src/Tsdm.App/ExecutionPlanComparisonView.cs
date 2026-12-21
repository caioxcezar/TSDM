using System.ComponentModel;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Markup.Xaml.MarkupExtensions;
using Avalonia.Media;
using Tsdm.Core;

namespace Tsdm.App;

/// <summary>Content of a Compare Showplan tab (P2-001 §7.8): the two plans split top/bottom (or side by side after
/// Toggle Splitter Orientation), with matching regions in shared colours and numbers, and a Showplan Analysis pane
/// listing the properties that differ for the selected operator and its match.</summary>
internal sealed class ExecutionPlanComparisonView : Grid
{
    private readonly Localizer _language;
    private readonly Grid _plans;
    private readonly GridSplitter _planSplitter;
    private readonly DockPanel _topPane;
    private readonly DockPanel _bottomPane;
    private readonly StackPanel _analysis;
    private bool _syncing;

    public ExecutionPlanComparisonView(Localizer language, ExecutionPlanComparison comparison, string topName, string bottomName)
    {
        _language = language;
        Comparison = comparison;
        TopName = topName;
        BottomName = bottomName;
        Name = "ExecutionPlanComparisonView";
        RowDefinitions = new RowDefinitions("*,4,Auto");

        Top = new ExecutionPlanView(language) { Name = "ExecutionPlanCompareTop" };
        Bottom = new ExecutionPlanView(language) { Name = "ExecutionPlanCompareBottom" };
        ActiveView = Top;
        Top.ShowComparison(comparison.Top, comparison.RegionOf, ToggleItem());
        Bottom.ShowComparison(comparison.Bottom, comparison.RegionOf, ToggleItem());
        AutomationProperties.SetName(Top, language.Format("ExecutionPlanCompareFirstName", topName));
        AutomationProperties.SetName(Bottom, language.Format("ExecutionPlanCompareSecondName", bottomName));

        _topPane = PlanPane(topName, Top);
        _bottomPane = PlanPane(bottomName, Bottom);
        _planSplitter = new GridSplitter { Name = "ExecutionPlanCompareSplitter" };
        _plans = new Grid();
        _plans.Children.Add(_topPane);
        _plans.Children.Add(_planSplitter);
        _plans.Children.Add(_bottomPane);
        ApplyOrientation();
        Children.Add(_plans);

        var analysisSplitter = new GridSplitter { ResizeDirection = GridResizeDirection.Rows };
        SetRow(analysisSplitter, 1);
        Children.Add(analysisSplitter);

        _analysis = new StackPanel { Spacing = 2, Margin = new Thickness(8, 4) };
        var heading = new TextBlock { FontWeight = FontWeight.SemiBold, Margin = new Thickness(8, 4, 8, 0) };
        heading.Bind(TextBlock.TextProperty, LocExtension.Bind(language, "ExecutionPlanCompareAnalysis"));
        var analysisPane = new DockPanel { Name = "ShowplanAnalysisPane", Height = 160 };
        analysisPane.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "ExecutionPlanCompareAnalysis"));
        DockPanel.SetDock(heading, Avalonia.Controls.Dock.Top);
        analysisPane.Children.Add(heading);
        analysisPane.Children.Add(new ScrollViewer
        {
            HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Auto,
            Content = _analysis
        });
        SetRow(analysisPane, 2);
        Children.Add(analysisPane);

        Top.SelectedOperatorChanged += (_, _) => SelectionChanged(Top, Bottom);
        Bottom.SelectedOperatorChanged += (_, _) => SelectionChanged(Bottom, Top);
        // Focusing a plan (for example clicking the counterpart already selected there) makes it drive the Properties window.
        Top.GotFocus += (_, _) => Activate(Top);
        Bottom.GotFocus += (_, _) => Activate(Bottom);
        language.PropertyChanged += LanguageChanged;
        UpdateAnalysis();
    }

    public ExecutionPlanComparison Comparison { get; }

    public string TopName { get; }

    public string BottomName { get; }

    public ExecutionPlanView Top { get; }

    public ExecutionPlanView Bottom { get; }

    /// <summary>False while the plans are stacked top/bottom (the default), true when side by side.</summary>
    public bool SideBySide { get; private set; }

    /// <summary>The plan view whose operator the user selected last; it drives the Properties window.</summary>
    public ExecutionPlanView ActiveView { get; private set; }

    /// <summary>The operator selected in <see cref="ActiveView"/>, or null.</summary>
    public ExecutionPlanOperator? SelectedOperator => ActiveView.SelectedOperator;

    /// <summary>Raised when <see cref="SelectedOperator"/> changes.</summary>
    public event EventHandler? SelectedOperatorChanged;

    /// <summary>The rows the Showplan Analysis pane shows for the current selection.</summary>
    internal IReadOnlyList<ExecutionPlanPropertyDifference> Differences { get; private set; } = [];

    /// <summary>The Showplan Analysis pane's message when it shows no difference rows, or null.</summary>
    internal string? AnalysisMessage { get; private set; }

    /// <summary>Switches between top/bottom and side-by-side plans (P2-001 §7.8).</summary>
    internal void ToggleSplitterOrientation()
    {
        SideBySide = !SideBySide;
        ApplyOrientation();
    }

    protected override void OnDetachedFromLogicalTree(Avalonia.LogicalTree.LogicalTreeAttachmentEventArgs e)
    {
        _language.PropertyChanged -= LanguageChanged;
        base.OnDetachedFromLogicalTree(e);
    }

    protected override void OnAttachedToLogicalTree(Avalonia.LogicalTree.LogicalTreeAttachmentEventArgs e)
    {
        base.OnAttachedToLogicalTree(e);
        _language.PropertyChanged -= LanguageChanged;
        _language.PropertyChanged += LanguageChanged;
    }

    private void LanguageChanged(object? sender, PropertyChangedEventArgs e) => UpdateAnalysis();

    private MenuItem ToggleItem()
    {
        var item = new MenuItem { Name = "ExecutionPlanToggleSplitterOrientation" };
        item.Bind(MenuItem.HeaderProperty, LocExtension.Bind(_language, "ExecutionPlanToggleSplitterOrientation"));
        item.Click += (_, _) => ToggleSplitterOrientation();
        return item;
    }

    private static DockPanel PlanPane(string name, ExecutionPlanView view)
    {
        var pane = new DockPanel();
        var header = new TextBlock
        {
            Text = name,
            FontWeight = FontWeight.SemiBold,
            Margin = new Thickness(8, 4),
            TextTrimming = TextTrimming.CharacterEllipsis
        };
        DockPanel.SetDock(header, Avalonia.Controls.Dock.Top);
        pane.Children.Add(header);
        pane.Children.Add(view);
        return pane;
    }

    private void ApplyOrientation()
    {
        _plans.RowDefinitions.Clear();
        _plans.ColumnDefinitions.Clear();
        if (SideBySide)
            _plans.ColumnDefinitions = new ColumnDefinitions("*,4,*");
        else
            _plans.RowDefinitions = new RowDefinitions("*,4,*");
        _planSplitter.ResizeDirection = SideBySide ? GridResizeDirection.Columns : GridResizeDirection.Rows;
        foreach (var (control, index) in new Control[] { _topPane, _planSplitter, _bottomPane }.Select((c, i) => (c, i)))
        {
            SetRow(control, SideBySide ? 0 : index);
            SetColumn(control, SideBySide ? index : 0);
        }
    }

    // P2-001 §7.8: selecting an operator in a region selects and centres its match in the other plan.
    private void SelectionChanged(ExecutionPlanView source, ExecutionPlanView other)
    {
        if (_syncing)
            return;
        ActiveView = source;
        // The other plan shows the selection's match, or nothing when it has none †.
        var counterpart = source.SelectedOperator is { } op ? Comparison.CounterpartOf(op) : null;
        _syncing = true;
        try
        {
            if (counterpart is not null)
                other.CenterOn(counterpart);
            else
                other.SelectOperator(null);
        }
        finally
        {
            _syncing = false;
        }
        UpdateAnalysis();
        SelectedOperatorChanged?.Invoke(this, EventArgs.Empty);
    }

    private void Activate(ExecutionPlanView view)
    {
        if (ReferenceEquals(ActiveView, view))
            return;
        ActiveView = view;
        UpdateAnalysis();
        SelectedOperatorChanged?.Invoke(this, EventArgs.Empty);
    }

    private void UpdateAnalysis()
    {
        _analysis.Children.Clear();
        Differences = [];
        AnalysisMessage = null;
        if (ActiveView.SelectedOperator is not { } op)
        {
            ShowMessage(_language["ExecutionPlanCompareSelectOperator"]);
            return;
        }
        if (Comparison.CounterpartOf(op) is not { } counterpart)
        {
            ShowMessage(_language["ExecutionPlanCompareNoMatch"]);
            return;
        }
        var (top, bottom) = ReferenceEquals(ActiveView, Top) ? (op, counterpart) : (counterpart, op);
        Differences = ExecutionPlanComparison.Differences(top, bottom, key => _language[key], _language.Culture);
        if (Differences.Count == 0)
        {
            ShowMessage(_language["ExecutionPlanCompareNoDifferences"]);
            return;
        }

        var grid = new Grid
        {
            Name = "ShowplanAnalysisGrid",
            ColumnDefinitions = new ColumnDefinitions("Auto,16,Auto,16,Auto"),
            HorizontalAlignment = HorizontalAlignment.Left
        };
        AddRow(grid, 0, _language["ExecutionPlanCompareProperty"], TopName, BottomName, header: true);
        for (var i = 0; i < Differences.Count; i++)
        {
            var difference = Differences[i];
            AddRow(grid, i + 1, difference.Name,
                difference.Top ?? _language["ExecutionPlanCompareMissingValue"],
                difference.Bottom ?? _language["ExecutionPlanCompareMissingValue"], header: false);
        }
        _analysis.Children.Add(grid);
    }

    private void ShowMessage(string message)
    {
        AnalysisMessage = message;
        var text = new TextBlock { Name = "ShowplanAnalysisMessage", Text = message, TextWrapping = TextWrapping.Wrap };
        text[!TextBlock.ForegroundProperty] = new DynamicResourceExtension("PropertyGridReadOnlyBrush");
        _analysis.Children.Add(text);
    }

    private static void AddRow(Grid grid, int row, string name, string top, string bottom, bool header)
    {
        grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
        var weight = header ? FontWeight.SemiBold : FontWeight.Normal;
        foreach (var (text, column) in new[] { (name, 0), (top, 2), (bottom, 4) })
        {
            var cell = new TextBlock
            {
                Text = text,
                FontWeight = weight,
                MaxWidth = 480,
                TextTrimming = TextTrimming.CharacterEllipsis,
                Margin = new Thickness(0, 1)
            };
            if (!header)
                ToolTip.SetTip(cell, text);
            SetRow(cell, row);
            SetColumn(cell, column);
            grid.Children.Add(cell);
        }
    }
}

/// <summary>Controller for a Compare Showplan document tab (P2-001 §7.8): exposes the selected operator to the
/// Properties window.</summary>
internal sealed class ExecutionPlanComparisonDocument(ExecutionPlanComparisonView view)
{
    internal static readonly AttachedProperty<ExecutionPlanComparisonDocument?> StateProperty =
        AvaloniaProperty.RegisterAttached<ExecutionPlanComparisonDocument, Dock.Model.Avalonia.Controls.Document,
            ExecutionPlanComparisonDocument?>("State");

    public ExecutionPlanComparisonView View { get; } = view;

    public IReadOnlyList<PropertyGridEntry> GetProperties(Func<string, string> localize, System.Globalization.CultureInfo culture) =>
        View.SelectedOperator is { } selected
            ? ExecutionPlanOperatorProperties.Build(selected, localize, culture)
            : [];
}
