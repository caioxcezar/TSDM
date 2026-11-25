using System.Globalization;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Markup.Xaml.MarkupExtensions;
using Avalonia.Media;
using Tsdm.Core;

namespace Tsdm.App;

/// <summary>Per-editor Query Options modal dialog (QE-008).</summary>
internal sealed class QueryOptionsDialog : Window
{
    internal static readonly Uri HelpUri = new("https://learn.microsoft.com/ssms/menu-help/options-query-execution");

    private readonly Localizer _language;
    private readonly QueryExecutionOptions _defaults;
    private readonly TreeView _tree;
    private readonly TreeViewItem _executionGeneralNode;
    private readonly ContentControl _pageHost;
    private readonly NumericUpDown _rowCount;
    private readonly NumericUpDown _textSize;
    private readonly NumericUpDown _executionTimeout;
    private readonly TextBox _batchSeparator;
    private readonly TextBlock _batchSeparatorError;
    private readonly CheckBox _checkOpenTransactions;
    private readonly Dictionary<string, Control> _pages = new(StringComparer.Ordinal);
    private string _activePageId = PageIdExecutionGeneral;

    internal const string PageIdExecutionGeneral = "execution.general";
    internal const string PageIdExecutionAdvanced = "execution.advanced";
    internal const string PageIdExecutionAnsi = "execution.ansi";
    internal const string PageIdResultsGrid = "results.grid";
    internal const string PageIdResultsText = "results.text";

    internal QueryOptionsDialog(Localizer language, QueryExecutionOptions current, QueryExecutionOptions defaults)
    {
        _language = language;
        _defaults = QueryExecutionOptions.Normalize(defaults);
        var initial = QueryExecutionOptions.Normalize(current);

        Name = "QueryOptionsDialog";
        Width = 760;
        Height = 460;
        MinWidth = 600;
        MinHeight = 380;
        CanResize = true;
        ShowInTaskbar = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        this.Bind(TitleProperty, LocExtension.Bind(language, "QueryOptionsDialogTitle"));

        _rowCount = CreateIntegerSpinBox("SetRowCount", QueryExecutionOptions.MinimumRowCount,
            QueryExecutionOptions.MaximumRowCount, initial.RowCount);
        _textSize = CreateIntegerSpinBox("SetTextSize", QueryExecutionOptions.MinimumTextSize,
            QueryExecutionOptions.MaximumTextSize, initial.TextSize);
        _executionTimeout = CreateIntegerSpinBox("ExecutionTimeout", QueryExecutionOptions.MinimumExecutionTimeoutSeconds,
            QueryExecutionOptions.MaximumExecutionTimeoutSeconds, initial.ExecutionTimeoutSeconds);
        _batchSeparator = new TextBox
        {
            Name = "BatchSeparator",
            Text = initial.BatchSeparator,
            Width = 170,
            HorizontalAlignment = HorizontalAlignment.Left
        };
        _batchSeparator.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "QueryOptionsBatchSeparatorLabel"));

        _batchSeparatorError = new TextBlock
        {
            Name = "BatchSeparatorError",
            IsVisible = false,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 2, 0, 0),
            [!TextBlock.ForegroundProperty] = new DynamicResourceExtension("ErrorIconBrush")
        };
        AutomationProperties.SetLiveSetting(_batchSeparatorError, AutomationLiveSetting.Assertive);
        _batchSeparator.TextChanged += (_, _) =>
        {
            if (_batchSeparatorError.IsVisible && QueryExecutionOptions.ValidateBatchSeparator(_batchSeparator.Text) is null)
                ClearValidationError();
        };

        _checkOpenTransactions = new CheckBox
        {
            Name = "CheckOpenTransactions",
            IsChecked = initial.CheckOpenTransactionsOnClose,
            Margin = new Thickness(0, 8, 0, 0)
        };
        _checkOpenTransactions.Bind(ContentProperty, LocExtension.Bind(language, "QueryOptionsCheckOpenTransactions"));

        _pages[PageIdExecutionGeneral] = BuildGeneralPage();
        _pages[PageIdExecutionAdvanced] = BuildPlaceholderPage("QueryOptionsNodeAdvanced");
        _pages[PageIdExecutionAnsi] = BuildPlaceholderPage("QueryOptionsNodeAnsi");
        _pages[PageIdResultsGrid] = BuildPlaceholderPage("QueryOptionsNodeGrid");
        _pages[PageIdResultsText] = BuildPlaceholderPage("QueryOptionsNodeText");

        _executionGeneralNode = CreateNode("QueryOptionsExecutionGeneralNode", "QueryOptionsNodeGeneral", PageIdExecutionGeneral);
        var executionAdvancedNode = CreateNode("QueryOptionsExecutionAdvancedNode", "QueryOptionsNodeAdvanced", PageIdExecutionAdvanced);
        var executionAnsiNode = CreateNode("QueryOptionsExecutionAnsiNode", "QueryOptionsNodeAnsi", PageIdExecutionAnsi);
        var executionNode = CreateBranch("QueryOptionsExecutionNode", "QueryOptionsNodeExecution", PageIdExecutionGeneral,
            _executionGeneralNode, executionAdvancedNode, executionAnsiNode);

        var resultsGridNode = CreateNode("QueryOptionsResultsGridNode", "QueryOptionsNodeGrid", PageIdResultsGrid);
        var resultsTextNode = CreateNode("QueryOptionsResultsTextNode", "QueryOptionsNodeText", PageIdResultsText);
        var resultsNode = CreateBranch("QueryOptionsResultsNode", "QueryOptionsNodeResults", PageIdResultsGrid,
            resultsGridNode, resultsTextNode);

        _tree = new TreeView
        {
            Name = "QueryOptionsTree",
            SelectionMode = SelectionMode.Single,
            ItemsSource = new[] { executionNode, resultsNode }
        };
        _tree.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "QueryOptionsCategoriesName"));

        _pageHost = new ContentControl
        {
            Name = "QueryOptionsPageHost",
            Content = _pages[PageIdExecutionGeneral]
        };

        _tree.SelectionChanged += (_, _) =>
        {
            if (_tree.SelectedItem is TreeViewItem { Tag: string pageId } && _pages.TryGetValue(pageId, out var page))
            {
                _activePageId = pageId;
                _pageHost.Content = page;
            }
        };
        _tree.SelectedItem = _executionGeneralNode;

        var treeBorder = new Border
        {
            Width = 170,
            BorderThickness = new Thickness(1),
            [!Border.BorderBrushProperty] = new DynamicResourceExtension("SystemControlForegroundBaseLowBrush"),
            Padding = new Thickness(4),
            Child = _tree
        };

        var resetButton = new Button
        {
            Name = "ResetToDefault",
            MinWidth = 120,
            HorizontalAlignment = HorizontalAlignment.Right,
            HorizontalContentAlignment = HorizontalAlignment.Center,
            Margin = new Thickness(0, 8, 0, 0)
        };
        resetButton.Bind(ContentProperty, LocExtension.Bind(language, "QueryOptionsResetToDefault"));
        resetButton.Click += (_, _) => ResetActivePage();

        var pageScroller = new ScrollViewer
        {
            HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Auto,
            VerticalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Auto,
            Content = _pageHost
        };

        var rightPane = new Grid
        {
            RowDefinitions = new RowDefinitions("*,Auto"),
            Margin = new Thickness(14, 0, 0, 0)
        };
        Grid.SetRow(pageScroller, 0);
        Grid.SetRow(resetButton, 1);
        rightPane.Children.Add(pageScroller);
        rightPane.Children.Add(resetButton);

        var body = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("Auto,*"),
            Margin = new Thickness(12, 12, 12, 10)
        };
        Grid.SetColumn(treeBorder, 0);
        Grid.SetColumn(rightPane, 1);
        body.Children.Add(treeBorder);
        body.Children.Add(rightPane);

        var rule = new Border
        {
            Height = 1,
            Margin = new Thickness(12, 0),
            [!Border.BackgroundProperty] = new DynamicResourceExtension("SystemControlForegroundBaseLowBrush")
        };

        var okButton = CreateFooterButton("OkButton", "QueryOptionsOk");
        okButton.IsDefault = true;
        okButton.Classes.Add("accent");
        okButton.Click += (_, _) => Accept();

        var cancelButton = CreateFooterButton("CancelButton", "QueryOptionsCancel");
        cancelButton.IsCancel = true;
        cancelButton.Click += (_, _) => Close(null);

        var helpButton = CreateFooterButton("HelpButton", "QueryOptionsHelp");
        helpButton.Click += async (_, _) => await Launcher.LaunchUriAsync(HelpUri);

        var footer = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Spacing = 8,
            Margin = new Thickness(12, 10, 12, 12),
            Children = { okButton, cancelButton, helpButton }
        };

        var root = new Grid
        {
            RowDefinitions = new RowDefinitions("*,Auto,Auto")
        };
        Grid.SetRow(body, 0);
        Grid.SetRow(rule, 1);
        Grid.SetRow(footer, 2);
        root.Children.Add(body);
        root.Children.Add(rule);
        root.Children.Add(footer);

        Content = root;
    }

    internal string ActivePageId => _activePageId;

    private Control BuildGeneralPage()
    {
        var stack = new StackPanel
        {
            Name = "ExecutionGeneralPage",
            Spacing = 6,
            Margin = new Thickness(2, 0, 12, 8)
        };

        stack.Children.Add(CreateCaption("QueryOptionsRowCountCaption"));
        stack.Children.Add(CreateSettingRow("QueryOptionsRowCountLabel", _rowCount, null));

        stack.Children.Add(CreateCaption("QueryOptionsTextSizeCaption", topMargin: 8));
        stack.Children.Add(CreateSettingRow("QueryOptionsTextSizeLabel", _textSize, "ConnectionUnitBytes"));

        stack.Children.Add(CreateCaption("QueryOptionsExecutionTimeoutCaption", topMargin: 8));
        stack.Children.Add(CreateSettingRow("QueryOptionsExecutionTimeoutLabel", _executionTimeout, "ConnectionUnitSeconds"));

        stack.Children.Add(CreateCaption("QueryOptionsBatchSeparatorCaption", topMargin: 8));
        stack.Children.Add(CreateSettingRow("QueryOptionsBatchSeparatorLabel", _batchSeparator, null));
        stack.Children.Add(_batchSeparatorError);

        stack.Children.Add(_checkOpenTransactions);
        return stack;
    }

    private Control BuildPlaceholderPage(string titleKey)
    {
        var heading = new TextBlock { FontWeight = FontWeight.SemiBold };
        heading.Bind(TextBlock.TextProperty, LocExtension.Bind(_language, titleKey));
        var message = new TextBlock { TextWrapping = TextWrapping.Wrap };
        message.Bind(TextBlock.TextProperty, LocExtension.Bind(_language, "QueryOptionsPageUnavailable"));
        return new StackPanel
        {
            Spacing = 8,
            Margin = new Thickness(2, 0, 12, 8),
            Children = { heading, message }
        };
    }

    private TextBlock CreateCaption(string key, double topMargin = 0)
    {
        var text = new TextBlock
        {
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, topMargin, 0, 0)
        };
        text.Bind(TextBlock.TextProperty, LocExtension.Bind(_language, key));
        return text;
    }

    private Grid CreateSettingRow(string labelKey, Control input, string? unitKey)
    {
        var label = new TextBlock
        {
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(16, 0, 16, 0)
        };
        label.Bind(TextBlock.TextProperty, LocExtension.Bind(_language, labelKey));
        input.Bind(AutomationProperties.NameProperty, LocExtension.Bind(_language, labelKey));

        var row = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("190,Auto,Auto")
        };
        Grid.SetColumn(label, 0);
        Grid.SetColumn(input, 1);
        row.Children.Add(label);
        row.Children.Add(input);

        if (unitKey != null)
        {
            var unit = new TextBlock
            {
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(8, 0, 0, 0)
            };
            unit.Bind(TextBlock.TextProperty, LocExtension.Bind(_language, unitKey));
            Grid.SetColumn(unit, 2);
            row.Children.Add(unit);
        }

        return row;
    }

    private TreeViewItem CreateBranch(string name, string headerKey, string defaultPageId, params TreeViewItem[] children)
    {
        var item = CreateNode(name, headerKey, defaultPageId);
        item.IsExpanded = true;
        item.ItemsSource = children;
        return item;
    }

    private TreeViewItem CreateNode(string name, string headerKey, string pageId)
    {
        var item = new TreeViewItem
        {
            Name = name,
            Tag = pageId
        };
        item.Bind(TreeViewItem.HeaderProperty, LocExtension.Bind(_language, headerKey));
        item.Bind(AutomationProperties.NameProperty, LocExtension.Bind(_language, headerKey));
        return item;
    }

    private Button CreateFooterButton(string name, string key)
    {
        var button = new Button
        {
            Name = name,
            MinWidth = 80,
            HorizontalContentAlignment = HorizontalAlignment.Center
        };
        button.Bind(ContentProperty, LocExtension.Bind(_language, key));
        return button;
    }

    private static NumericUpDown CreateIntegerSpinBox(string name, int minimum, int maximum, int initialValue) => new()
    {
        Name = name,
        Minimum = minimum,
        Maximum = maximum,
        Value = initialValue,
        Increment = 1,
        FormatString = "0",
        ParsingNumberStyle = NumberStyles.Integer,
        ClipValueToMinMax = true,
        Width = 170,
        HorizontalAlignment = HorizontalAlignment.Left
    };

    private static void SetInteger(NumericUpDown input, int value)
    {
        input.Value = value;
        input.Text = value.ToString(CultureInfo.CurrentCulture);
    }

    private static int ReadInteger(NumericUpDown input, int fallback, int minimum, int maximum)
    {
        if (!string.IsNullOrWhiteSpace(input.Text) &&
            int.TryParse(input.Text.Trim(), NumberStyles.Integer, CultureInfo.CurrentCulture, out var parsed))
            return Math.Clamp(parsed, minimum, maximum);
        if (input.Value is { } value)
            return (int)Math.Clamp(Math.Truncate(value), minimum, maximum);
        return fallback;
    }

    private void ResetActivePage()
    {
        if (_activePageId != PageIdExecutionGeneral)
            return;

        var reset = QueryExecutionOptions.Default.ResetGeneralPage(_defaults);
        SetInteger(_rowCount, reset.RowCount);
        SetInteger(_textSize, reset.TextSize);
        SetInteger(_executionTimeout, reset.ExecutionTimeoutSeconds);
        _batchSeparator.Text = reset.BatchSeparator;
        _checkOpenTransactions.IsChecked = reset.CheckOpenTransactionsOnClose;
        ClearValidationError();
    }

    private void Accept()
    {
        var separator = _batchSeparator.Text ?? string.Empty;
        if (QueryExecutionOptions.ValidateBatchSeparator(separator) is { } errorKey)
        {
            _tree.SelectedItem = _executionGeneralNode;
            _batchSeparatorError.Text = _language[errorKey];
            _batchSeparatorError.IsVisible = true;
            _batchSeparator.Focus();
            return;
        }

        var result = QueryExecutionOptions.Normalize(new QueryExecutionOptions
        {
            RowCount = ReadInteger(_rowCount, _defaults.RowCount,
                QueryExecutionOptions.MinimumRowCount, QueryExecutionOptions.MaximumRowCount),
            TextSize = ReadInteger(_textSize, _defaults.TextSize,
                QueryExecutionOptions.MinimumTextSize, QueryExecutionOptions.MaximumTextSize),
            ExecutionTimeoutSeconds = ReadInteger(_executionTimeout, _defaults.ExecutionTimeoutSeconds,
                QueryExecutionOptions.MinimumExecutionTimeoutSeconds, QueryExecutionOptions.MaximumExecutionTimeoutSeconds),
            BatchSeparator = separator,
            CheckOpenTransactionsOnClose = _checkOpenTransactions.IsChecked ?? _defaults.CheckOpenTransactionsOnClose
        });
        Close(result);
    }

    private void ClearValidationError()
    {
        _batchSeparatorError.IsVisible = false;
        _batchSeparatorError.Text = string.Empty;
    }
}
