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
    private readonly TreeViewItem _resultsTextNode;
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

    // Results ▸ Grid
    private readonly CheckBox _gridIncludeQuery;
    private readonly CheckBox _gridIncludeHeadersWhenDragging;
    private readonly CheckBox _gridRetainCrLf;
    private readonly CheckBox _gridDiscardResults;
    private readonly CheckBox _gridSeparateTab;
    private readonly CheckBox _gridSwitchToResultsTab;
    private readonly CheckBox _gridDisplayJsonAsHyperlink;
    private readonly CheckBox _gridQuoteCsv;
    private readonly NumericUpDown _gridMaxNonXmlChars;
    private readonly ComboBox _gridMaxXmlSize;

    // Results ▸ Text
    private readonly ComboBox _textOutputFormat;
    private readonly TextBox _textCustomDelimiter;
    private readonly TextBlock _textCustomDelimiterError;
    private readonly CheckBox _textIncludeHeaders;
    private readonly CheckBox _textIncludeQuery;
    private readonly CheckBox _textScrollAsReceived;
    private readonly CheckBox _textRightAlignNumeric;
    private readonly CheckBox _textDiscardResults;
    private readonly CheckBox _textSeparateMessagesTab;
    private readonly CheckBox _textSeparateTab;
    private readonly CheckBox _textSwitchToResultsTab;
    private readonly NumericUpDown _textMaxCharsPerColumn;

    // Results ▸ Multiserver
    private readonly QueryMultiserverResultOptions _initialMultiserver;
    private readonly IReadOnlyList<PropertyGridEntry> _multiserverEntries;
    private readonly PropertyGrid _multiserverGrid;
    private readonly Button _resetButton;
    private readonly ScrollViewer _pageScroller;

    private readonly Dictionary<string, Control> _pages = new(StringComparer.Ordinal);
    private string _activePageId = PageIdExecutionGeneral;

    internal const string PageIdExecutionGeneral = "execution.general";
    internal const string PageIdExecutionAdvanced = "execution.advanced";
    internal const string PageIdExecutionAnsi = "execution.ansi";
    internal const string PageIdResultsGrid = "results.grid";
    internal const string PageIdResultsText = "results.text";
    internal const string PageIdResultsMultiserver = "results.multiserver";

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

        // Results ▸ Grid controls
        _gridIncludeQuery = CreateCheckBox("GridIncludeQuery", "OptionsQueryResultsIncludeQuery", initial.Grid.IncludeQuery);
        _gridIncludeHeadersWhenDragging = CreateCheckBox("GridIncludeHeadersWhenDragging",
            "OptionsQueryGridIncludeHeadersWhenDragging", initial.Grid.IncludeHeadersWhenDragging);
        _gridRetainCrLf = CreateCheckBox("GridRetainCrLf", "OptionsQueryGridRetainLineBreaks",
            initial.Grid.RetainLineBreaksOnCopyOrSave);
        _gridDiscardResults = CreateCheckBox("GridDiscardResults", "OptionsQueryGridDiscardResults",
            initial.Grid.DiscardResultsAfterExecution);
        _gridSeparateTab = CreateCheckBox("GridSeparateTab", "OptionsQueryResultsSeparateTab",
            initial.Grid.DisplayResultsInSeparateTab);
        _gridSwitchToResultsTab = CreateCheckBox("GridSwitchToResultsTab", "OptionsQueryResultsSwitchToTab",
            initial.Grid.SwitchToResultsTabAfterExecution);
        _gridSwitchToResultsTab.Margin = new Thickness(20, 0, 0, 0);
        _gridSwitchToResultsTab.IsEnabled = _gridSeparateTab.IsChecked == true;
        _gridSeparateTab.IsCheckedChanged += (_, _) =>
            _gridSwitchToResultsTab.IsEnabled = _gridSeparateTab.IsChecked == true;
        _gridDisplayJsonAsHyperlink = CreateCheckBox("GridDisplayJsonAsHyperlink",
            "QueryOptionsGridDisplayJsonAsHyperlink", initial.Grid.DisplayJsonAsHyperlink);
        _gridQuoteCsv = CreateCheckBox("GridQuoteCsv", "QueryOptionsGridQuoteCsv", initial.Grid.QuoteCsvStrings);
        _gridMaxNonXmlChars = CreateIntegerSpinBox("GridMaxNonXmlChars",
            QueryGridResultOptions.MinimumMaxNonXmlCharacters,
            QueryGridResultOptions.MaximumMaxNonXmlCharacters,
            initial.Grid.MaxNonXmlCharacters);
        _gridMaxXmlSize = new ComboBox
        {
            Name = "GridMaxXmlSize",
            Width = 170,
            HorizontalAlignment = HorizontalAlignment.Left,
            ItemsSource = QueryGridResultOptions.XmlSizes
                .Select(size => new XmlSizeItem(size, language[XmlSizeLabelKey(size)]))
                .ToArray()
        };
        SelectXmlSize(initial.Grid.MaxXmlSize);

        // Results ▸ Text controls
        _textOutputFormat = new ComboBox
        {
            Name = "TextOutputFormat",
            Width = 170,
            HorizontalAlignment = HorizontalAlignment.Right,
            ItemsSource = QueryTextResultOptions.OutputFormats
                .Select(format => new TextOutputFormatItem(format, language[OutputFormatLabelKey(format)]))
                .ToArray()
        };
        SelectTextOutputFormat(initial.Text.OutputFormat);
        _textCustomDelimiter = new TextBox
        {
            Name = "TextCustomDelimiter",
            Text = initial.Text.CustomDelimiter,
            MaxLength = 1,
            Width = 170,
            HorizontalAlignment = HorizontalAlignment.Right,
            IsEnabled = initial.Text.OutputFormat == QueryTextOutputFormat.CustomDelimiter
        };
        _textCustomDelimiterError = new TextBlock
        {
            Name = "TextCustomDelimiterError",
            IsVisible = false,
            TextWrapping = TextWrapping.Wrap,
            HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new Thickness(0, 2, 0, 0),
            [!TextBlock.ForegroundProperty] = new DynamicResourceExtension("ErrorIconBrush")
        };
        AutomationProperties.SetLiveSetting(_textCustomDelimiterError, AutomationLiveSetting.Assertive);
        _textOutputFormat.SelectionChanged += (_, _) =>
        {
            var isCustom = SelectedTextOutputFormat() == QueryTextOutputFormat.CustomDelimiter;
            _textCustomDelimiter.IsEnabled = isCustom;
            if (!isCustom)
                ClearCustomDelimiterError();
        };
        _textCustomDelimiter.TextChanged += (_, _) =>
        {
            if (_textCustomDelimiterError.IsVisible &&
                QueryTextResultOptions.ValidateCustomDelimiter(SelectedTextOutputFormat(), _textCustomDelimiter.Text) is null)
                ClearCustomDelimiterError();
        };

        _textIncludeHeaders = CreateCheckBox("TextIncludeHeaders", "OptionsQueryTextIncludeHeaders",
            initial.Text.IncludeHeaders);
        _textIncludeQuery = CreateCheckBox("TextIncludeQuery", "OptionsQueryResultsIncludeQuery",
            initial.Text.IncludeQuery);
        _textScrollAsReceived = CreateCheckBox("TextScrollAsReceived", "OptionsSettingTextScrollAsReceived",
            initial.Text.ScrollAsReceived);
        _textRightAlignNumeric = CreateCheckBox("TextRightAlignNumeric", "OptionsQueryTextRightAlignNumeric",
            initial.Text.RightAlignNumeric);
        _textDiscardResults = CreateCheckBox("TextDiscardResults", "OptionsQueryTextDiscardResults",
            initial.Text.DiscardResultsAfterExecution);
        _textSeparateMessagesTab = CreateCheckBox("TextSeparateMessagesTab", "OptionsQueryTextSeparateMessagesTab",
            initial.Text.DisplayStatusMessagesInSeparateTab);
        _textSeparateTab = CreateCheckBox("TextSeparateTab", "OptionsQueryResultsSeparateTab",
            initial.Text.DisplayResultsInSeparateTab);
        _textSwitchToResultsTab = CreateCheckBox("TextSwitchToResultsTab", "OptionsQueryResultsSwitchToTab",
            initial.Text.SwitchToResultsTabAfterExecution);
        _textSwitchToResultsTab.Margin = new Thickness(20, 0, 0, 0);
        _textSwitchToResultsTab.IsEnabled = _textSeparateTab.IsChecked == true;
        _textSeparateTab.IsCheckedChanged += (_, _) =>
            _textSwitchToResultsTab.IsEnabled = _textSeparateTab.IsChecked == true;
        _textMaxCharsPerColumn = CreateIntegerSpinBox("TextMaxCharsPerColumn",
            QueryTextResultOptions.MinimumMaxCharsPerColumn,
            QueryTextResultOptions.MaximumMaxCharsPerColumn,
            initial.Text.MaxCharsPerColumn);
        _textMaxCharsPerColumn.Width = 110;
        _textMaxCharsPerColumn.HorizontalAlignment = HorizontalAlignment.Right;

        // Results ▸ Multiserver controls: a property grid with no Reset to Default (QE-008 §5).
        _initialMultiserver = initial.Multiserver;
        _multiserverEntries = initial.Multiserver.BuildEntries(key => language[key], _defaults.Multiserver);
        _multiserverGrid = new PropertyGrid(language, settings: null)
        {
            Name = "MultiserverPropertyGrid",
            IsVisible = false
        };
        _multiserverGrid.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "QueryOptionsNodeMultiserver"));
        _multiserverGrid.SetProperties(_multiserverEntries);

        _pages[PageIdExecutionGeneral] = BuildGeneralPage();
        _pages[PageIdExecutionAdvanced] = BuildAdvancedPage();
        _pages[PageIdExecutionAnsi] = BuildAnsiPage();
        _pages[PageIdResultsGrid] = BuildResultsGridPage();
        _pages[PageIdResultsText] = BuildResultsTextPage();

        _executionGeneralNode = CreateNode("QueryOptionsExecutionGeneralNode", "QueryOptionsNodeGeneral", PageIdExecutionGeneral);
        var executionAdvancedNode = CreateNode("QueryOptionsExecutionAdvancedNode", "QueryOptionsNodeAdvanced", PageIdExecutionAdvanced);
        var executionAnsiNode = CreateNode("QueryOptionsExecutionAnsiNode", "QueryOptionsNodeAnsi", PageIdExecutionAnsi);
        var executionNode = CreateBranch("QueryOptionsExecutionNode", "QueryOptionsNodeExecution", PageIdExecutionGeneral,
            _executionGeneralNode, executionAdvancedNode, executionAnsiNode);

        var resultsGridNode = CreateNode("QueryOptionsResultsGridNode", "QueryOptionsNodeGrid", PageIdResultsGrid);
        _resultsTextNode = CreateNode("QueryOptionsResultsTextNode", "QueryOptionsNodeText", PageIdResultsText);
        var resultsMultiserverNode = CreateNode("QueryOptionsResultsMultiserverNode", "QueryOptionsNodeMultiserver",
            PageIdResultsMultiserver);
        var resultsNode = CreateBranch("QueryOptionsResultsNode", "QueryOptionsNodeResults", PageIdResultsGrid,
            resultsGridNode, _resultsTextNode, resultsMultiserverNode);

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
            if (_tree.SelectedItem is not TreeViewItem { Tag: string pageId })
                return;
            if (pageId == PageIdResultsMultiserver)
            {
                // The property grid sizes itself to the page area, so it sits outside the page scroller.
                _activePageId = pageId;
                ShowPropertyGridPage(true);
            }
            else if (_pages.TryGetValue(pageId, out var page))
            {
                _activePageId = pageId;
                _pageHost.Content = page;
                ShowPropertyGridPage(false);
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

        _resetButton = new Button
        {
            Name = "ResetToDefault",
            MinWidth = 120,
            HorizontalAlignment = HorizontalAlignment.Right,
            HorizontalContentAlignment = HorizontalAlignment.Center,
            Margin = new Thickness(0, 8, 0, 0)
        };
        _resetButton.Bind(ContentProperty, LocExtension.Bind(language, "QueryOptionsResetToDefault"));
        _resetButton.Click += (_, _) => ResetActivePage();

        _pageScroller = new ScrollViewer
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
        Grid.SetRow(_pageScroller, 0);
        Grid.SetRow(_multiserverGrid, 0);
        Grid.SetRow(_resetButton, 1);
        rightPane.Children.Add(_pageScroller);
        rightPane.Children.Add(_multiserverGrid);
        rightPane.Children.Add(_resetButton);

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

    internal PropertyGrid MultiserverGrid => _multiserverGrid;

    private void ShowPropertyGridPage(bool visible)
    {
        // Called from the tree's first selection, before the page area exists.
        if (_resetButton is null || _pageScroller is null)
            return;
        _multiserverGrid.IsVisible = visible;
        _pageScroller.IsVisible = !visible;
        _resetButton.IsVisible = !visible;
    }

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

    private Control BuildResultsGridPage()
    {
        var stack = new StackPanel
        {
            Name = "ResultsGridPage",
            Spacing = 4,
            Margin = new Thickness(2, 0, 12, 8)
        };

        stack.Children.Add(CreateCaption("QueryOptionsGridCaption"));

        var checks = new StackPanel
        {
            Spacing = 2,
            Margin = new Thickness(0, 4, 0, 0),
            Children =
            {
                _gridIncludeQuery,
                _gridIncludeHeadersWhenDragging,
                _gridRetainCrLf,
                _gridDiscardResults,
                _gridSeparateTab,
                _gridSwitchToResultsTab,
                _gridDisplayJsonAsHyperlink,
                _gridQuoteCsv
            }
        };
        stack.Children.Add(checks);

        var groupLabel = new TextBlock
        {
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 8, 0)
        };
        groupLabel.Bind(TextBlock.TextProperty, LocExtension.Bind(_language, "QueryOptionsGridMaxCharsGroup"));
        var groupRule = new Border
        {
            Height = 1,
            VerticalAlignment = VerticalAlignment.Center,
            [!Border.BackgroundProperty] = new DynamicResourceExtension("SystemControlForegroundBaseLowBrush")
        };
        var groupHeader = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("Auto,*"),
            Margin = new Thickness(0, 8, 0, 2)
        };
        Grid.SetColumn(groupLabel, 0);
        Grid.SetColumn(groupRule, 1);
        groupHeader.Children.Add(groupLabel);
        groupHeader.Children.Add(groupRule);
        stack.Children.Add(groupHeader);

        stack.Children.Add(CreateSettingRow("QueryOptionsGridNonXmlLabel", _gridMaxNonXmlChars, null, labelWidth: 150, leftIndent: 16));
        stack.Children.Add(CreateSettingRow("QueryOptionsGridXmlLabel", _gridMaxXmlSize, null, labelWidth: 150, leftIndent: 16));

        return stack;
    }

    private Control BuildResultsTextPage()
    {
        var stack = new StackPanel
        {
            Name = "ResultsTextPage",
            Spacing = 4,
            Margin = new Thickness(2, 0, 12, 8)
        };

        stack.Children.Add(CreateRightAlignedRow("QueryOptionsTextOutputFormatLabel", _textOutputFormat));
        stack.Children.Add(CreateRightAlignedRow("QueryOptionsTextCustomDelimiterLabel", _textCustomDelimiter));
        stack.Children.Add(_textCustomDelimiterError);

        var checks = new StackPanel
        {
            Spacing = 2,
            Margin = new Thickness(0, 4, 0, 4),
            Children =
            {
                _textIncludeHeaders,
                _textIncludeQuery,
                _textScrollAsReceived,
                _textRightAlignNumeric,
                _textDiscardResults,
                _textSeparateMessagesTab,
                _textSeparateTab,
                _textSwitchToResultsTab
            }
        };
        stack.Children.Add(checks);

        stack.Children.Add(CreateRightAlignedRow("QueryOptionsTextMaxCharsLabel", _textMaxCharsPerColumn));

        return stack;
    }

    private Grid CreateRightAlignedRow(string labelKey, Control input)
    {
        var label = new TextBlock
        {
            VerticalAlignment = VerticalAlignment.Center,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 0, 12, 0)
        };
        label.Bind(TextBlock.TextProperty, LocExtension.Bind(_language, labelKey));
        input.Bind(AutomationProperties.NameProperty, LocExtension.Bind(_language, labelKey));

        var row = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("*,Auto")
        };
        Grid.SetColumn(label, 0);
        Grid.SetColumn(input, 1);
        row.Children.Add(label);
        row.Children.Add(input);
        return row;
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

    private void SelectXmlSize(GridXmlSize size)
    {
        if (_gridMaxXmlSize.ItemsSource is XmlSizeItem[] items)
            _gridMaxXmlSize.SelectedItem = items.FirstOrDefault(item => item.Value == size) ?? items[0];
    }

    private GridXmlSize SelectedXmlSize() =>
        _gridMaxXmlSize.SelectedItem is XmlSizeItem item ? item.Value : _defaults.Grid.MaxXmlSize;

    private void SelectTextOutputFormat(QueryTextOutputFormat format)
    {
        if (_textOutputFormat.ItemsSource is TextOutputFormatItem[] items)
            _textOutputFormat.SelectedItem = items.FirstOrDefault(item => item.Value == format) ?? items[0];
    }

    private QueryTextOutputFormat SelectedTextOutputFormat() =>
        _textOutputFormat.SelectedItem is TextOutputFormatItem item ? item.Value : _defaults.Text.OutputFormat;

    private static string XmlSizeLabelKey(GridXmlSize size) => size switch
    {
        GridXmlSize.OneMegabyte => "OptionsQueryGridXmlOneMegabyte",
        GridXmlSize.TwoMegabytes => "OptionsQueryGridXmlTwoMegabytes",
        GridXmlSize.FiveMegabytes => "OptionsQueryGridXmlFiveMegabytes",
        GridXmlSize.Unlimited => "OptionsQueryGridXmlUnlimited",
        _ => "OptionsQueryGridXmlTwoMegabytes"
    };

    private static string OutputFormatLabelKey(QueryTextOutputFormat format) => format switch
    {
        QueryTextOutputFormat.ColumnAligned => "OptionsQueryTextColumnAligned",
        QueryTextOutputFormat.CommaDelimited => "OptionsQueryTextCommaDelimited",
        QueryTextOutputFormat.TabDelimited => "OptionsQueryTextTabDelimited",
        QueryTextOutputFormat.SpaceDelimited => "OptionsQueryTextSpaceDelimited",
        QueryTextOutputFormat.CustomDelimiter => "OptionsQueryTextCustomDelimiter",
        _ => "OptionsQueryTextColumnAligned"
    };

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

            case PageIdResultsGrid:
                var grid = QueryExecutionOptions.Default.ResetResultsGridPage(_defaults).Grid;
                _gridIncludeQuery.IsChecked = grid.IncludeQuery;
                _gridIncludeHeadersWhenDragging.IsChecked = grid.IncludeHeadersWhenDragging;
                _gridRetainCrLf.IsChecked = grid.RetainLineBreaksOnCopyOrSave;
                _gridDiscardResults.IsChecked = grid.DiscardResultsAfterExecution;
                _gridSeparateTab.IsChecked = grid.DisplayResultsInSeparateTab;
                _gridSwitchToResultsTab.IsChecked = grid.SwitchToResultsTabAfterExecution;
                _gridSwitchToResultsTab.IsEnabled = grid.DisplayResultsInSeparateTab;
                _gridDisplayJsonAsHyperlink.IsChecked = grid.DisplayJsonAsHyperlink;
                _gridQuoteCsv.IsChecked = grid.QuoteCsvStrings;
                SetInteger(_gridMaxNonXmlChars, grid.MaxNonXmlCharacters);
                SelectXmlSize(grid.MaxXmlSize);
                break;

            case PageIdResultsText:
                var text = QueryExecutionOptions.Default.ResetResultsTextPage(_defaults).Text;
                SelectTextOutputFormat(text.OutputFormat);
                _textCustomDelimiter.Text = text.CustomDelimiter;
                _textCustomDelimiter.IsEnabled = text.OutputFormat == QueryTextOutputFormat.CustomDelimiter;
                ClearCustomDelimiterError();
                _textIncludeHeaders.IsChecked = text.IncludeHeaders;
                _textIncludeQuery.IsChecked = text.IncludeQuery;
                _textScrollAsReceived.IsChecked = text.ScrollAsReceived;
                _textRightAlignNumeric.IsChecked = text.RightAlignNumeric;
                _textDiscardResults.IsChecked = text.DiscardResultsAfterExecution;
                _textSeparateMessagesTab.IsChecked = text.DisplayStatusMessagesInSeparateTab;
                _textSeparateTab.IsChecked = text.DisplayResultsInSeparateTab;
                _textSwitchToResultsTab.IsChecked = text.SwitchToResultsTabAfterExecution;
                _textSwitchToResultsTab.IsEnabled = text.DisplayResultsInSeparateTab;
                SetInteger(_textMaxCharsPerColumn, text.MaxCharsPerColumn);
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

        var textFormat = SelectedTextOutputFormat();
        var customDelimiter = _textCustomDelimiter.Text ?? string.Empty;
        if (QueryTextResultOptions.ValidateCustomDelimiter(textFormat, customDelimiter) is { } delimiterErrorKey)
        {
            _tree.SelectedItem = _resultsTextNode;
            _textCustomDelimiterError.Text = _language[delimiterErrorKey];
            _textCustomDelimiterError.IsVisible = true;
            _textCustomDelimiter.Focus();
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
            SetAnsiNulls = _setAnsiNulls.IsChecked ?? _defaults.SetAnsiNulls,

            Grid = new QueryGridResultOptions
            {
                IncludeQuery = _gridIncludeQuery.IsChecked ?? _defaults.Grid.IncludeQuery,
                IncludeHeadersWhenDragging = _gridIncludeHeadersWhenDragging.IsChecked ?? _defaults.Grid.IncludeHeadersWhenDragging,
                RetainLineBreaksOnCopyOrSave = _gridRetainCrLf.IsChecked ?? _defaults.Grid.RetainLineBreaksOnCopyOrSave,
                DiscardResultsAfterExecution = _gridDiscardResults.IsChecked ?? _defaults.Grid.DiscardResultsAfterExecution,
                DisplayResultsInSeparateTab = _gridSeparateTab.IsChecked ?? _defaults.Grid.DisplayResultsInSeparateTab,
                SwitchToResultsTabAfterExecution = _gridSwitchToResultsTab.IsChecked ?? _defaults.Grid.SwitchToResultsTabAfterExecution,
                DisplayJsonAsHyperlink = _gridDisplayJsonAsHyperlink.IsChecked ?? _defaults.Grid.DisplayJsonAsHyperlink,
                QuoteCsvStrings = _gridQuoteCsv.IsChecked ?? _defaults.Grid.QuoteCsvStrings,
                MaxNonXmlCharacters = ReadInteger(_gridMaxNonXmlChars, _defaults.Grid.MaxNonXmlCharacters,
                    QueryGridResultOptions.MinimumMaxNonXmlCharacters, QueryGridResultOptions.MaximumMaxNonXmlCharacters),
                MaxXmlSize = SelectedXmlSize()
            },
            Text = new QueryTextResultOptions
            {
                OutputFormat = textFormat,
                CustomDelimiter = customDelimiter,
                IncludeHeaders = _textIncludeHeaders.IsChecked ?? _defaults.Text.IncludeHeaders,
                IncludeQuery = _textIncludeQuery.IsChecked ?? _defaults.Text.IncludeQuery,
                ScrollAsReceived = _textScrollAsReceived.IsChecked ?? _defaults.Text.ScrollAsReceived,
                RightAlignNumeric = _textRightAlignNumeric.IsChecked ?? _defaults.Text.RightAlignNumeric,
                DiscardResultsAfterExecution = _textDiscardResults.IsChecked ?? _defaults.Text.DiscardResultsAfterExecution,
                DisplayStatusMessagesInSeparateTab = _textSeparateMessagesTab.IsChecked ?? _defaults.Text.DisplayStatusMessagesInSeparateTab,
                DisplayResultsInSeparateTab = _textSeparateTab.IsChecked ?? _defaults.Text.DisplayResultsInSeparateTab,
                SwitchToResultsTabAfterExecution = _textSwitchToResultsTab.IsChecked ?? _defaults.Text.SwitchToResultsTabAfterExecution,
                MaxCharsPerColumn = ReadInteger(_textMaxCharsPerColumn, _defaults.Text.MaxCharsPerColumn,
                    QueryTextResultOptions.MinimumMaxCharsPerColumn, QueryTextResultOptions.MaximumMaxCharsPerColumn)
            },
            Multiserver = _initialMultiserver.FromEntries(_multiserverEntries)
        });
        Close(result);
    }

    private void ClearValidationError()
    {
        _batchSeparatorError.IsVisible = false;
        _batchSeparatorError.Text = string.Empty;
    }

    private void ClearCustomDelimiterError()
    {
        _textCustomDelimiterError.IsVisible = false;
        _textCustomDelimiterError.Text = string.Empty;
    }

    private sealed record IsolationLevelItem(TransactionIsolationLevelOption Value, string Label)
    {
        public override string ToString() => Label;
    }

    private sealed record DeadlockPriorityItem(DeadlockPriorityOption Value, string Label)
    {
        public override string ToString() => Label;
    }

    private sealed record XmlSizeItem(GridXmlSize Value, string Label)
    {
        public override string ToString() => Label;
    }

    private sealed record TextOutputFormatItem(QueryTextOutputFormat Value, string Label)
    {
        public override string ToString() => Label;
    }
}
