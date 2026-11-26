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

    // Execution ▸ General
    private readonly NumericUpDown _rowCount;
    private readonly NumericUpDown _textSize;
    private readonly NumericUpDown _executionTimeout;
    private readonly TextBox _batchSeparator;
    private readonly TextBlock _batchSeparatorError;
    private readonly CheckBox _checkOpenTransactions;

    // Execution ▸ Advanced
    private readonly CheckBox _setNoCount;
    private readonly CheckBox _setNoExec;
    private readonly CheckBox _setParseOnly;
    private readonly CheckBox _setConcatNullYieldsNull;
    private readonly CheckBox _setXactAbort;
    private readonly CheckBox _setArithAbort;
    private readonly CheckBox _setShowplanText;
    private readonly CheckBox _setStatisticsTime;
    private readonly CheckBox _setStatisticsIo;
    private readonly ComboBox _isolationLevel;
    private readonly ComboBox _deadlockPriority;
    private readonly NumericUpDown _lockTimeout;
    private readonly NumericUpDown _queryGovernorCostLimit;
    private readonly CheckBox _suppressProviderHeaders;
    private readonly CheckBox _disconnectAfterExecution;
    private readonly CheckBox _showCompletionTime;
    private readonly CheckBox _suppressUnsupportedSettingErrors;
    private readonly CheckBox _enableAlwaysEncryptedParameterization;

    // Execution ▸ ANSI
    private readonly CheckBox _setAnsiDefaults;
    private readonly CheckBox _setQuotedIdentifier;
    private readonly CheckBox _setAnsiNullDfltOn;
    private readonly CheckBox _setImplicitTransactions;
    private readonly CheckBox _setCursorCloseOnCommit;
    private readonly CheckBox _setAnsiPadding;
    private readonly CheckBox _setAnsiWarnings;
    private readonly CheckBox _setAnsiNulls;
    private bool _syncingAnsiDefaults;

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

        // Execution ▸ General controls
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

        _checkOpenTransactions = CreateCheckBox("CheckOpenTransactions", "QueryOptionsCheckOpenTransactions",
            initial.CheckOpenTransactionsOnClose);
        _checkOpenTransactions.Margin = new Thickness(0, 8, 0, 0);

        // Execution ▸ Advanced controls
        _setNoCount = CreateCheckBox("SetNoCount", "QueryOptionsSetNoCount", initial.SetNoCount);
        _setNoExec = CreateCheckBox("SetNoExec", "QueryOptionsSetNoExec", initial.SetNoExec);
        _setParseOnly = CreateCheckBox("SetParseOnly", "QueryOptionsSetParseOnly", initial.SetParseOnly);
        _setConcatNullYieldsNull = CreateCheckBox("SetConcatNullYieldsNull", "QueryOptionsSetConcatNullYieldsNull",
            initial.SetConcatNullYieldsNull);
        _setXactAbort = CreateCheckBox("SetXactAbort", "QueryOptionsSetXactAbort", initial.SetXactAbort);
        _setArithAbort = CreateCheckBox("SetArithAbort", "QueryOptionsSetArithAbort", initial.SetArithAbort);
        _setShowplanText = CreateCheckBox("SetShowplanText", "QueryOptionsSetShowplanText", initial.SetShowplanText);
        _setStatisticsTime = CreateCheckBox("SetStatisticsTime", "QueryOptionsSetStatisticsTime", initial.SetStatisticsTime);
        _setStatisticsIo = CreateCheckBox("SetStatisticsIo", "QueryOptionsSetStatisticsIo", initial.SetStatisticsIo);

        _isolationLevel = new ComboBox
        {
            Name = "TransactionIsolationLevel",
            Width = 190,
            HorizontalAlignment = HorizontalAlignment.Left,
            ItemsSource = QueryExecutionOptions.TransactionIsolationLevels
                .Select(level => new IsolationLevelItem(level, QueryExecutionOptions.FormatIsolationLevel(level)))
                .ToArray()
        };
        SelectIsolationLevel(initial.TransactionIsolationLevel);

        _deadlockPriority = new ComboBox
        {
            Name = "DeadlockPriority",
            Width = 190,
            HorizontalAlignment = HorizontalAlignment.Left,
            ItemsSource = QueryExecutionOptions.DeadlockPriorities
                .Select(priority => new DeadlockPriorityItem(priority, QueryExecutionOptions.FormatDeadlockPriority(priority)))
                .ToArray()
        };
        SelectDeadlockPriority(initial.DeadlockPriority);

        _lockTimeout = CreateIntegerSpinBox("LockTimeout", QueryExecutionOptions.MinimumLockTimeoutMilliseconds,
            QueryExecutionOptions.MaximumLockTimeoutMilliseconds, initial.LockTimeoutMilliseconds);
        _queryGovernorCostLimit = CreateIntegerSpinBox("QueryGovernorCostLimit",
            QueryExecutionOptions.MinimumQueryGovernorCostLimit,
            QueryExecutionOptions.MaximumQueryGovernorCostLimit, initial.QueryGovernorCostLimit);

        _suppressProviderHeaders = CreateCheckBox("SuppressProviderMessageHeaders",
            "QueryOptionsSuppressProviderMessageHeaders", initial.SuppressProviderMessageHeaders);
        _disconnectAfterExecution = CreateCheckBox("DisconnectAfterExecution",
            "QueryOptionsDisconnectAfterExecution", initial.DisconnectAfterExecution);
        _showCompletionTime = CreateCheckBox("ShowCompletionTime",
            "QueryOptionsShowCompletionTime", initial.ShowCompletionTime);
        _suppressUnsupportedSettingErrors = CreateCheckBox("SuppressUnsupportedSettingErrors",
            "QueryOptionsSuppressUnsupportedSettingErrors", initial.SuppressUnsupportedSettingErrors);
        _enableAlwaysEncryptedParameterization = CreateCheckBox("EnableAlwaysEncryptedParameterization",
            "QueryOptionsEnableAlwaysEncryptedParameterization", isChecked: false);
        _enableAlwaysEncryptedParameterization.IsEnabled = false;

        // Execution ▸ ANSI controls
        _setAnsiDefaults = CreateCheckBox("SetAnsiDefaults", "QueryOptionsSetAnsiDefaults", isChecked: false);
        _setQuotedIdentifier = CreateCheckBox("SetQuotedIdentifier", "QueryOptionsSetQuotedIdentifier", initial.SetQuotedIdentifier);
        _setAnsiNullDfltOn = CreateCheckBox("SetAnsiNullDfltOn", "QueryOptionsSetAnsiNullDfltOn", initial.SetAnsiNullDfltOn);
        _setImplicitTransactions = CreateCheckBox("SetImplicitTransactions", "QueryOptionsSetImplicitTransactions",
            initial.SetImplicitTransactions);
        _setCursorCloseOnCommit = CreateCheckBox("SetCursorCloseOnCommit", "QueryOptionsSetCursorCloseOnCommit",
            initial.SetCursorCloseOnCommit);
        _setAnsiPadding = CreateCheckBox("SetAnsiPadding", "QueryOptionsSetAnsiPadding", initial.SetAnsiPadding);
        _setAnsiWarnings = CreateCheckBox("SetAnsiWarnings", "QueryOptionsSetAnsiWarnings", initial.SetAnsiWarnings);
        _setAnsiNulls = CreateCheckBox("SetAnsiNulls", "QueryOptionsSetAnsiNulls", initial.SetAnsiNulls);

        WireAnsiMasterCheckBox();
        SyncAnsiDefaultsCheckBox();

        _pages[PageIdExecutionGeneral] = BuildGeneralPage();
        _pages[PageIdExecutionAdvanced] = BuildAdvancedPage();
        _pages[PageIdExecutionAnsi] = BuildAnsiPage();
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

    private Control BuildAdvancedPage()
    {
        var stack = new StackPanel
        {
            Name = "ExecutionAdvancedPage",
            Spacing = 6,
            Margin = new Thickness(2, 0, 12, 8)
        };

        stack.Children.Add(CreateCaption("QueryOptionsAdvancedCaption"));

        var checksGrid = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("*,*"),
            RowDefinitions = new RowDefinitions("Auto,Auto,Auto,Auto,Auto"),
            ColumnSpacing = 16,
            RowSpacing = 2,
            Margin = new Thickness(0, 4, 0, 6)
        };
        AddToGrid(checksGrid, _setNoCount, 0, 0);
        AddToGrid(checksGrid, _setNoExec, 1, 0);
        AddToGrid(checksGrid, _setParseOnly, 2, 0);
        AddToGrid(checksGrid, _setConcatNullYieldsNull, 3, 0);
        AddToGrid(checksGrid, _setXactAbort, 4, 0);

        AddToGrid(checksGrid, _setArithAbort, 0, 1);
        AddToGrid(checksGrid, _setShowplanText, 1, 1);
        AddToGrid(checksGrid, _setStatisticsTime, 2, 1);
        AddToGrid(checksGrid, _setStatisticsIo, 3, 1);
        stack.Children.Add(checksGrid);

        stack.Children.Add(CreateSettingRow("QueryOptionsIsolationLevelLabel", _isolationLevel, null, labelWidth: 245, leftIndent: 0));
        stack.Children.Add(CreateSettingRow("QueryOptionsDeadlockPriorityLabel", _deadlockPriority, null, labelWidth: 245, leftIndent: 0));
        stack.Children.Add(CreateSettingRow("QueryOptionsLockTimeoutLabel", _lockTimeout, "QueryOptionsUnitMilliseconds", labelWidth: 245, leftIndent: 0));
        stack.Children.Add(CreateSettingRow("QueryOptionsQueryGovernorCostLimitLabel", _queryGovernorCostLimit, null, labelWidth: 245, leftIndent: 0));

        var footerChecks = new StackPanel
        {
            Spacing = 2,
            Margin = new Thickness(0, 6, 0, 0),
            Children =
            {
                _suppressProviderHeaders,
                _disconnectAfterExecution,
                _showCompletionTime,
                _suppressUnsupportedSettingErrors,
                _enableAlwaysEncryptedParameterization
            }
        };
        stack.Children.Add(footerChecks);
        return stack;
    }

    private Control BuildAnsiPage()
    {
        var stack = new StackPanel
        {
            Name = "ExecutionAnsiPage",
            Spacing = 6,
            Margin = new Thickness(2, 0, 12, 8)
        };

        stack.Children.Add(CreateCaption("QueryOptionsAnsiCaption"));
        _setAnsiDefaults.Margin = new Thickness(0, 4, 0, 0);
        stack.Children.Add(_setAnsiDefaults);

        var childrenGrid = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("*,*"),
            RowDefinitions = new RowDefinitions("Auto,Auto,Auto,Auto"),
            ColumnSpacing = 16,
            RowSpacing = 2,
            Margin = new Thickness(20, 2, 0, 0)
        };
        AddToGrid(childrenGrid, _setQuotedIdentifier, 0, 0);
        AddToGrid(childrenGrid, _setAnsiNullDfltOn, 1, 0);
        AddToGrid(childrenGrid, _setImplicitTransactions, 2, 0);
        AddToGrid(childrenGrid, _setCursorCloseOnCommit, 3, 0);

        AddToGrid(childrenGrid, _setAnsiPadding, 0, 1);
        AddToGrid(childrenGrid, _setAnsiWarnings, 1, 1);
        AddToGrid(childrenGrid, _setAnsiNulls, 2, 1);
        stack.Children.Add(childrenGrid);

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

    private CheckBox CreateCheckBox(string name, string labelKey, bool isChecked)
    {
        var label = new TextBlock();
        label.Bind(TextBlock.TextProperty, LocExtension.Bind(_language, labelKey));
        var box = new CheckBox
        {
            Name = name,
            IsChecked = isChecked,
            Content = label
        };
        box.Bind(AutomationProperties.NameProperty, LocExtension.Bind(_language, labelKey));
        return box;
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

    private Grid CreateSettingRow(string labelKey, Control input, string? unitKey,
        double labelWidth = 190, double leftIndent = 16)
    {
        var label = new TextBlock
        {
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(leftIndent, 0, 12, 0)
        };
        label.Bind(TextBlock.TextProperty, LocExtension.Bind(_language, labelKey));
        input.Bind(AutomationProperties.NameProperty, LocExtension.Bind(_language, labelKey));

        var row = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions($"{labelWidth.ToString(CultureInfo.InvariantCulture)},Auto,Auto")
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

    private static void AddToGrid(Grid grid, Control control, int row, int column)
    {
        Grid.SetRow(control, row);
        Grid.SetColumn(control, column);
        grid.Children.Add(control);
    }

    private void WireAnsiMasterCheckBox()
    {
        _setAnsiDefaults.IsCheckedChanged += (_, _) =>
        {
            if (_syncingAnsiDefaults || _setAnsiDefaults.IsChecked is not bool enabled)
                return;
            _syncingAnsiDefaults = true;
            try
            {
                foreach (var child in AnsiChildCheckBoxes())
                    child.IsChecked = enabled;
            }
            finally
            {
                _syncingAnsiDefaults = false;
            }
        };

        foreach (var child in AnsiChildCheckBoxes())
        {
            child.IsCheckedChanged += (_, _) =>
            {
                if (!_syncingAnsiDefaults)
                    SyncAnsiDefaultsCheckBox();
            };
        }
    }

    private void SyncAnsiDefaultsCheckBox()
    {
        _syncingAnsiDefaults = true;
        try
        {
            var children = AnsiChildCheckBoxes();
            var checkedCount = children.Count(box => box.IsChecked == true);
            _setAnsiDefaults.IsChecked = checkedCount == children.Length
                ? true
                : checkedCount == 0
                    ? false
                    : null;
        }
        finally
        {
            _syncingAnsiDefaults = false;
        }
    }

    private CheckBox[] AnsiChildCheckBoxes() =>
    [
        _setQuotedIdentifier,
        _setAnsiNullDfltOn,
        _setImplicitTransactions,
        _setCursorCloseOnCommit,
        _setAnsiPadding,
        _setAnsiWarnings,
        _setAnsiNulls
    ];

    private void SelectIsolationLevel(TransactionIsolationLevelOption level)
    {
        if (_isolationLevel.ItemsSource is IsolationLevelItem[] items)
            _isolationLevel.SelectedItem = items.FirstOrDefault(item => item.Value == level) ?? items[0];
    }

    private TransactionIsolationLevelOption SelectedIsolationLevel() =>
        _isolationLevel.SelectedItem is IsolationLevelItem item ? item.Value : _defaults.TransactionIsolationLevel;

    private void SelectDeadlockPriority(DeadlockPriorityOption priority)
    {
        if (_deadlockPriority.ItemsSource is DeadlockPriorityItem[] items)
            _deadlockPriority.SelectedItem = items.FirstOrDefault(item => item.Value == priority) ?? items[0];
    }

    private DeadlockPriorityOption SelectedDeadlockPriority() =>
        _deadlockPriority.SelectedItem is DeadlockPriorityItem item ? item.Value : _defaults.DeadlockPriority;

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
        switch (_activePageId)
        {
            case PageIdExecutionGeneral:
                var general = QueryExecutionOptions.Default.ResetGeneralPage(_defaults);
                SetInteger(_rowCount, general.RowCount);
                SetInteger(_textSize, general.TextSize);
                SetInteger(_executionTimeout, general.ExecutionTimeoutSeconds);
                _batchSeparator.Text = general.BatchSeparator;
                _checkOpenTransactions.IsChecked = general.CheckOpenTransactionsOnClose;
                ClearValidationError();
                break;

            case PageIdExecutionAdvanced:
                var advanced = QueryExecutionOptions.Default.ResetAdvancedPage(_defaults);
                _setNoCount.IsChecked = advanced.SetNoCount;
                _setNoExec.IsChecked = advanced.SetNoExec;
                _setParseOnly.IsChecked = advanced.SetParseOnly;
                _setConcatNullYieldsNull.IsChecked = advanced.SetConcatNullYieldsNull;
                _setXactAbort.IsChecked = advanced.SetXactAbort;
                _setArithAbort.IsChecked = advanced.SetArithAbort;
                _setShowplanText.IsChecked = advanced.SetShowplanText;
                _setStatisticsTime.IsChecked = advanced.SetStatisticsTime;
                _setStatisticsIo.IsChecked = advanced.SetStatisticsIo;
                SelectIsolationLevel(advanced.TransactionIsolationLevel);
                SelectDeadlockPriority(advanced.DeadlockPriority);
                SetInteger(_lockTimeout, advanced.LockTimeoutMilliseconds);
                SetInteger(_queryGovernorCostLimit, advanced.QueryGovernorCostLimit);
                _suppressProviderHeaders.IsChecked = advanced.SuppressProviderMessageHeaders;
                _disconnectAfterExecution.IsChecked = advanced.DisconnectAfterExecution;
                _showCompletionTime.IsChecked = advanced.ShowCompletionTime;
                _suppressUnsupportedSettingErrors.IsChecked = advanced.SuppressUnsupportedSettingErrors;
                break;

            case PageIdExecutionAnsi:
                var ansi = QueryExecutionOptions.Default.ResetAnsiPage(_defaults);
                _syncingAnsiDefaults = true;
                try
                {
                    _setQuotedIdentifier.IsChecked = ansi.SetQuotedIdentifier;
                    _setAnsiNullDfltOn.IsChecked = ansi.SetAnsiNullDfltOn;
                    _setImplicitTransactions.IsChecked = ansi.SetImplicitTransactions;
                    _setCursorCloseOnCommit.IsChecked = ansi.SetCursorCloseOnCommit;
                    _setAnsiPadding.IsChecked = ansi.SetAnsiPadding;
                    _setAnsiWarnings.IsChecked = ansi.SetAnsiWarnings;
                    _setAnsiNulls.IsChecked = ansi.SetAnsiNulls;
                }
                finally
                {
                    _syncingAnsiDefaults = false;
                }
                SyncAnsiDefaultsCheckBox();
                break;
        }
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
            CheckOpenTransactionsOnClose = _checkOpenTransactions.IsChecked ?? _defaults.CheckOpenTransactionsOnClose,

            SetNoCount = _setNoCount.IsChecked ?? _defaults.SetNoCount,
            SetNoExec = _setNoExec.IsChecked ?? _defaults.SetNoExec,
            SetParseOnly = _setParseOnly.IsChecked ?? _defaults.SetParseOnly,
            SetConcatNullYieldsNull = _setConcatNullYieldsNull.IsChecked ?? _defaults.SetConcatNullYieldsNull,
            SetXactAbort = _setXactAbort.IsChecked ?? _defaults.SetXactAbort,
            SetArithAbort = _setArithAbort.IsChecked ?? _defaults.SetArithAbort,
            SetShowplanText = _setShowplanText.IsChecked ?? _defaults.SetShowplanText,
            SetStatisticsTime = _setStatisticsTime.IsChecked ?? _defaults.SetStatisticsTime,
            SetStatisticsIo = _setStatisticsIo.IsChecked ?? _defaults.SetStatisticsIo,
            TransactionIsolationLevel = SelectedIsolationLevel(),
            DeadlockPriority = SelectedDeadlockPriority(),
            LockTimeoutMilliseconds = ReadInteger(_lockTimeout, _defaults.LockTimeoutMilliseconds,
                QueryExecutionOptions.MinimumLockTimeoutMilliseconds, QueryExecutionOptions.MaximumLockTimeoutMilliseconds),
            QueryGovernorCostLimit = ReadInteger(_queryGovernorCostLimit, _defaults.QueryGovernorCostLimit,
                QueryExecutionOptions.MinimumQueryGovernorCostLimit, QueryExecutionOptions.MaximumQueryGovernorCostLimit),
            SuppressProviderMessageHeaders = _suppressProviderHeaders.IsChecked ?? _defaults.SuppressProviderMessageHeaders,
            DisconnectAfterExecution = _disconnectAfterExecution.IsChecked ?? _defaults.DisconnectAfterExecution,
            ShowCompletionTime = _showCompletionTime.IsChecked ?? _defaults.ShowCompletionTime,
            SuppressUnsupportedSettingErrors = _suppressUnsupportedSettingErrors.IsChecked ?? _defaults.SuppressUnsupportedSettingErrors,

            SetQuotedIdentifier = _setQuotedIdentifier.IsChecked ?? _defaults.SetQuotedIdentifier,
            SetAnsiNullDfltOn = _setAnsiNullDfltOn.IsChecked ?? _defaults.SetAnsiNullDfltOn,
            SetImplicitTransactions = _setImplicitTransactions.IsChecked ?? _defaults.SetImplicitTransactions,
            SetCursorCloseOnCommit = _setCursorCloseOnCommit.IsChecked ?? _defaults.SetCursorCloseOnCommit,
            SetAnsiPadding = _setAnsiPadding.IsChecked ?? _defaults.SetAnsiPadding,
            SetAnsiWarnings = _setAnsiWarnings.IsChecked ?? _defaults.SetAnsiWarnings,
            SetAnsiNulls = _setAnsiNulls.IsChecked ?? _defaults.SetAnsiNulls
        });
        Close(result);
    }

    private void ClearValidationError()
    {
        _batchSeparatorError.IsVisible = false;
        _batchSeparatorError.Text = string.Empty;
    }

    private sealed record IsolationLevelItem(TransactionIsolationLevelOption Value, string Label)
    {
        public override string ToString() => Label;
    }

    private sealed record DeadlockPriorityItem(DeadlockPriorityOption Value, string Label)
    {
        public override string ToString() => Label;
    }
}
