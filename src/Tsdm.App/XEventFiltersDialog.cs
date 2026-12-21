using System.Globalization;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Markup.Xaml.MarkupExtensions;
using Avalonia.Media;
using Tsdm.Core;

namespace Tsdm.App;

/// <summary>Modal Filters dialog for the XEvent Profiler viewer: time range and
/// <c>Field | Operator | Value</c> clauses joined by And/Or (P2-014 §5 †).</summary>
internal sealed class XEventFiltersDialog : Window
{
    // Comparison symbols stay literal; word operators and combinators come from ResX (ADR-0002).
    private static readonly (XEventFilterOperator Op, string? LabelKey, string Symbol)[] Operators =
    [
        (XEventFilterOperator.Equals, null, "="),
        (XEventFilterOperator.NotEquals, null, "<>"),
        (XEventFilterOperator.LessThan, null, "<"),
        (XEventFilterOperator.GreaterThan, null, ">"),
        (XEventFilterOperator.Contains, "FilterOperatorContains", ""),
        (XEventFilterOperator.DoesNotContain, "FilterOperatorDoesNotContain", ""),
        (XEventFilterOperator.IsNull, "XEventFiltersOperatorIsNull", ""),
        (XEventFilterOperator.IsNotNull, "XEventFiltersOperatorIsNotNull", "")
    ];

    private static readonly string[] CombinatorKeys = ["XEventFiltersCombinatorAnd", "XEventFiltersCombinatorOr"];

    private readonly Localizer _language;
    private readonly IReadOnlyList<string> _availableFields;
    private readonly ComboBox _timeModeBox;
    private readonly NumericUpDown _lastAmountInput;
    private readonly TextBox _fromInput;
    private readonly TextBox _toInput;
    private readonly StackPanel _betweenPanel;
    private readonly StackPanel _clausesPanel;
    private readonly TextBlock _validationText;
    private readonly List<ClauseRow> _rows = [];

    public XEventFiltersDialog(Localizer language, IReadOnlyList<string> availableFields, XEventFilter currentFilter)
    {
        ArgumentNullException.ThrowIfNull(language);
        ArgumentNullException.ThrowIfNull(availableFields);
        ArgumentNullException.ThrowIfNull(currentFilter);

        _language = language;
        _availableFields = availableFields;

        Name = "XEventFiltersDialog";
        Width = 700;
        Height = 460;
        MinWidth = 560;
        MinHeight = 360;
        CanResize = true;
        ShowInTaskbar = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Title = language["XEventFiltersDialogTitle"];

        _timeModeBox = new ComboBox
        {
            Name = "XEventFilterTimeMode",
            MinWidth = 150,
            ItemsSource = new[]
            {
                language["XEventFiltersTimeRangeNone"],
                language["XEventFiltersTimeRangeLastMinutes"],
                language["XEventFiltersTimeRangeLastHours"],
                language["XEventFiltersTimeRangeBetween"]
            },
            SelectedIndex = (int)currentFilter.TimeRange.Mode
        };
        AutomationProperties.SetName(_timeModeBox, language["XEventFiltersTimeRangeHeading"]);

        _lastAmountInput = new NumericUpDown
        {
            Name = "XEventFilterTimeAmount",
            Minimum = 1,
            Maximum = 10000,
            Increment = 1,
            FormatString = "0",
            Width = 90,
            Value = Math.Max(1, currentFilter.TimeRange.LastAmount)
        };
        AutomationProperties.SetName(_lastAmountInput, language["XEventFiltersTimeRangeHeading"]);

        _fromInput = new TextBox
        {
            Name = "XEventFilterTimeFrom",
            Width = 175,
            PlaceholderText = "yyyy-MM-dd HH:mm:ss",
            Text = currentFilter.TimeRange.From?.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture) ?? string.Empty
        };
        AutomationProperties.SetName(_fromInput, language["XEventFiltersTimeRangeFrom"]);

        _toInput = new TextBox
        {
            Name = "XEventFilterTimeTo",
            Width = 175,
            PlaceholderText = "yyyy-MM-dd HH:mm:ss",
            Text = currentFilter.TimeRange.To?.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture) ?? string.Empty
        };
        AutomationProperties.SetName(_toInput, language["XEventFiltersTimeRangeTo"]);

        _betweenPanel = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 6,
            Children =
            {
                new TextBlock { Text = language["XEventFiltersTimeRangeFrom"], VerticalAlignment = VerticalAlignment.Center },
                _fromInput,
                new TextBlock { Text = language["XEventFiltersTimeRangeTo"], VerticalAlignment = VerticalAlignment.Center },
                _toInput
            }
        };

        _timeModeBox.SelectionChanged += (_, _) => UpdateTimeControls();

        var timeSection = new StackPanel
        {
            Spacing = 6,
            Children =
            {
                new TextBlock { Text = language["XEventFiltersTimeRangeHeading"], FontWeight = FontWeight.SemiBold },
                new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    Spacing = 8,
                    Children = { _timeModeBox, _lastAmountInput, _betweenPanel }
                }
            }
        };

        var headerGrid = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("76,170,150,*,76"),
            ColumnSpacing = 6,
            Margin = new Thickness(4, 4)
        };
        headerGrid.Children.Add(HeaderText(language["XEventFiltersColumnAndOr"], 0));
        headerGrid.Children.Add(HeaderText(language["XEventFiltersColumnField"], 1));
        headerGrid.Children.Add(HeaderText(language["XEventFiltersColumnOperator"], 2));
        headerGrid.Children.Add(HeaderText(language["XEventFiltersColumnValue"], 3));

        var headerBorder = new Border
        {
            BorderThickness = new Thickness(0, 0, 0, 1),
            [!Border.BackgroundProperty] = new DynamicResourceExtension("PanelBrush"),
            [!Border.BorderBrushProperty] = new DynamicResourceExtension("BorderBrush"),
            Child = headerGrid
        };

        _clausesPanel = new StackPanel
        {
            Name = "XEventFilterClausesPanel",
            Spacing = 4,
            Margin = new Thickness(4)
        };

        var clausesContainer = new Border
        {
            BorderThickness = new Thickness(1),
            [!Border.BorderBrushProperty] = new DynamicResourceExtension("BorderBrush"),
            Child = new DockPanel
            {
                Children =
                {
                    headerBorder,
                    new ScrollViewer { Content = _clausesPanel }
                }
            }
        };
        DockPanel.SetDock(headerBorder, Avalonia.Controls.Dock.Top);

        var addButton = new Button
        {
            Name = "XEventFiltersAddButton",
            Content = language["XEventFiltersAddClause"]
        };
        addButton.Click += (_, _) => AddRow(new XEventFilterClause(DefaultField(), XEventFilterOperator.Equals, string.Empty));

        var clearButton = new Button
        {
            Name = "XEventFiltersClearButton",
            Content = language["XEventFiltersClearAll"]
        };
        clearButton.Click += (_, _) => ClearAll();

        _validationText = new TextBlock
        {
            Name = "XEventFiltersValidationText",
            [!TextBlock.ForegroundProperty] = new DynamicResourceExtension("ErrorIconBrush"),
            IsVisible = false,
            TextWrapping = TextWrapping.Wrap
        };

        var okButton = new Button
        {
            Name = "XEventFiltersOkButton",
            Content = language["DialogOk"],
            IsDefault = true,
            MinWidth = 76
        };
        okButton.Click += (_, _) => Commit();

        var cancelButton = new Button
        {
            Name = "XEventFiltersCancelButton",
            Content = language["DialogCancel"],
            IsCancel = true,
            MinWidth = 76
        };
        cancelButton.Click += (_, _) => Close(null);

        var buttonBar = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("Auto,Auto,*,Auto,Auto"),
            ColumnSpacing = 8,
            Margin = new Thickness(0, 8, 0, 0)
        };
        Grid.SetColumn(addButton, 0);
        Grid.SetColumn(clearButton, 1);
        Grid.SetColumn(okButton, 3);
        Grid.SetColumn(cancelButton, 4);
        buttonBar.Children.Add(addButton);
        buttonBar.Children.Add(clearButton);
        buttonBar.Children.Add(okButton);
        buttonBar.Children.Add(cancelButton);

        var root = new DockPanel { Margin = new Thickness(12), LastChildFill = true };
        DockPanel.SetDock(timeSection, Avalonia.Controls.Dock.Top);
        var clausesLabel = new TextBlock
        {
            Text = language["XEventFiltersClausesHeading"],
            FontWeight = FontWeight.SemiBold,
            Margin = new Thickness(0, 10, 0, 4)
        };
        DockPanel.SetDock(clausesLabel, Avalonia.Controls.Dock.Top);
        DockPanel.SetDock(buttonBar, Avalonia.Controls.Dock.Bottom);
        DockPanel.SetDock(_validationText, Avalonia.Controls.Dock.Bottom);

        root.Children.Add(timeSection);
        root.Children.Add(clausesLabel);
        root.Children.Add(buttonBar);
        root.Children.Add(_validationText);
        root.Children.Add(clausesContainer);
        Content = root;

        foreach (var clause in currentFilter.Clauses)
            AddRow(clause);
        UpdateTimeControls();
    }

    public XEventFilter? ResultFilter { get; private set; }

    internal int ClauseRowCount => _rows.Count;

    internal void AddClause(XEventFilterClause clause) => AddRow(clause);

    private string DefaultField() =>
        _availableFields.Contains("database_name", StringComparer.Ordinal)
            ? "database_name"
            : _availableFields.FirstOrDefault() ?? XEventProfiler.NameColumn;

    private void AddRow(XEventFilterClause clause)
    {
        var combinatorBox = new ComboBox
        {
            ItemsSource = CombinatorKeys.Select(key => _language[key]).ToArray(),
            SelectedIndex = clause.Combinator == XEventFilterCombinator.Or ? 1 : 0,
            HorizontalAlignment = HorizontalAlignment.Stretch
        };
        AutomationProperties.SetName(combinatorBox, _language["XEventFiltersColumnAndOr"]);

        var fieldItems = _availableFields.Contains(clause.Field, StringComparer.Ordinal) || string.IsNullOrWhiteSpace(clause.Field)
            ? _availableFields
            : [clause.Field, .. _availableFields];
        var fieldBox = new ComboBox
        {
            ItemsSource = fieldItems,
            SelectedItem = string.IsNullOrWhiteSpace(clause.Field) ? fieldItems.FirstOrDefault() : clause.Field,
            HorizontalAlignment = HorizontalAlignment.Stretch
        };
        AutomationProperties.SetName(fieldBox, _language["XEventFiltersColumnField"]);

        var opIndex = Array.FindIndex(Operators, item => item.Op == clause.Operator);
        var operatorBox = new ComboBox
        {
            ItemsSource = Operators.Select(o => o.LabelKey is null ? o.Symbol : _language[o.LabelKey]).ToArray(),
            SelectedIndex = opIndex >= 0 ? opIndex : 0,
            HorizontalAlignment = HorizontalAlignment.Stretch
        };
        AutomationProperties.SetName(operatorBox, _language["XEventFiltersColumnOperator"]);

        var valueBox = new TextBox
        {
            Text = clause.Value,
            HorizontalAlignment = HorizontalAlignment.Stretch
        };
        AutomationProperties.SetName(valueBox, _language["XEventFiltersColumnValue"]);

        var removeButton = new Button
        {
            Content = _language["XEventFiltersRemoveClause"],
            HorizontalAlignment = HorizontalAlignment.Stretch
        };

        var grid = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("76,170,150,*,76"),
            ColumnSpacing = 6
        };
        Grid.SetColumn(combinatorBox, 0);
        Grid.SetColumn(fieldBox, 1);
        Grid.SetColumn(operatorBox, 2);
        Grid.SetColumn(valueBox, 3);
        Grid.SetColumn(removeButton, 4);
        grid.Children.Add(combinatorBox);
        grid.Children.Add(fieldBox);
        grid.Children.Add(operatorBox);
        grid.Children.Add(valueBox);
        grid.Children.Add(removeButton);

        var row = new ClauseRow(grid, combinatorBox, fieldBox, operatorBox, valueBox);
        void SyncValueEnabled()
        {
            var op = SelectedOperator(operatorBox);
            valueBox.IsEnabled = op is not (XEventFilterOperator.IsNull or XEventFilterOperator.IsNotNull);
        }
        operatorBox.SelectionChanged += (_, _) => SyncValueEnabled();
        SyncValueEnabled();

        removeButton.Click += (_, _) =>
        {
            _rows.Remove(row);
            _clausesPanel.Children.Remove(grid);
            UpdateCombinatorVisibility();
        };

        _rows.Add(row);
        _clausesPanel.Children.Add(grid);
        UpdateCombinatorVisibility();
    }

    private void ClearAll()
    {
        _timeModeBox.SelectedIndex = 0;
        _fromInput.Text = string.Empty;
        _toInput.Text = string.Empty;
        _rows.Clear();
        _clausesPanel.Children.Clear();
        _validationText.IsVisible = false;
        UpdateTimeControls();
    }

    private void UpdateTimeControls()
    {
        var mode = (XEventTimeRangeMode)Math.Clamp(_timeModeBox.SelectedIndex, 0, 3);
        _lastAmountInput.IsVisible = mode is XEventTimeRangeMode.LastMinutes or XEventTimeRangeMode.LastHours;
        _betweenPanel.IsVisible = mode == XEventTimeRangeMode.Between;
    }

    private void UpdateCombinatorVisibility()
    {
        for (var i = 0; i < _rows.Count; i++)
            _rows[i].CombinatorBox.IsVisible = i > 0;
    }

    private void Commit()
    {
        _validationText.IsVisible = false;
        var mode = (XEventTimeRangeMode)Math.Clamp(_timeModeBox.SelectedIndex, 0, 3);
        DateTime? from = null;
        DateTime? to = null;
        if (mode == XEventTimeRangeMode.Between)
        {
            var hasFrom = !string.IsNullOrWhiteSpace(_fromInput.Text);
            var hasTo = !string.IsNullOrWhiteSpace(_toInput.Text);
            if ((hasFrom && !XEventFilter.TryParseTimestamp(_fromInput.Text, out var parsedFrom)) ||
                (hasTo && !XEventFilter.TryParseTimestamp(_toInput.Text, out var parsedTo)))
            {
                _validationText.Text = _language["XEventFiltersInvalidTimeRange"];
                _validationText.IsVisible = true;
                return;
            }
            if (hasFrom && XEventFilter.TryParseTimestamp(_fromInput.Text, out var f))
                from = f;
            if (hasTo && XEventFilter.TryParseTimestamp(_toInput.Text, out var t))
                to = t;
        }

        var timeRange = new XEventTimeRange(
            mode,
            (int)Math.Max(1, _lastAmountInput.Value ?? 5),
            from,
            to);

        var clauses = new List<XEventFilterClause>(_rows.Count);
        for (var i = 0; i < _rows.Count; i++)
        {
            var row = _rows[i];
            var field = row.FieldBox.SelectedItem as string;
            if (string.IsNullOrWhiteSpace(field))
                continue;
            var op = SelectedOperator(row.OperatorBox);
            var combinator = i > 0 && row.CombinatorBox.SelectedIndex == 1
                ? XEventFilterCombinator.Or
                : XEventFilterCombinator.And;
            clauses.Add(new XEventFilterClause(field, op, row.ValueBox.Text ?? string.Empty, combinator));
        }

        ResultFilter = new XEventFilter(timeRange, clauses);
        Close(ResultFilter);
    }

    private static XEventFilterOperator SelectedOperator(ComboBox box)
    {
        var index = Math.Clamp(box.SelectedIndex, 0, Operators.Length - 1);
        return Operators[index].Op;
    }

    private static TextBlock HeaderText(string text, int column)
    {
        var block = new TextBlock { Text = text, FontWeight = FontWeight.SemiBold };
        Grid.SetColumn(block, column);
        return block;
    }

    private sealed record ClauseRow(
        Grid Container,
        ComboBox CombinatorBox,
        ComboBox FieldBox,
        ComboBox OperatorBox,
        TextBox ValueBox);
}
