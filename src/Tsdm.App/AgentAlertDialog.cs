using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Markup.Xaml.MarkupExtensions;
using Tsdm.Core;

namespace Tsdm.App;

/// <summary>New Alert / Alert Properties (P2-013 Alert Properties): General, Response and Options pages on
/// <see cref="TaskDialogWindow{TSession}"/>. OK runs <c>sp_add_alert</c> or <c>sp_update_alert</c> plus the
/// notification procedures in one transaction; Script writes the same T-SQL.</summary>
internal static class AgentAlertDialog
{
    private static readonly Uri GeneralHelpUri = new("https://learn.microsoft.com/ssms/agent/alert-properties-new-alert-general-page");
    private static readonly Uri ResponseHelpUri = new("https://learn.microsoft.com/ssms/agent/alert-properties-new-alert-response-page");
    private static readonly Uri OptionsHelpUri = new("https://learn.microsoft.com/ssms/agent/alert-properties-new-alert-options-page");

    /// <summary>Creates the dialog; <paramref name="alertName"/> null opens <c>New Alert</c>.</summary>
    public static TaskDialogWindow<IAgentAlertSession> Create(
        Localizer language,
        string server,
        string login,
        string? alertName,
        Func<CancellationToken, Task<TaskDialogSession<IAgentAlertSession>>> openSession,
        Action<string>? onApplied = null)
    {
        var general = new AgentAlertGeneralPage(language);
        var response = new AgentAlertResponsePage(language);
        var options = new AgentAlertOptionsPage(language);
        AgentAlertDefinition? original = null;
        var baseline = new AgentAlertDefinition();
        var loaded = false;

        AgentAlertDefinition Current() => options.Apply(response.Apply(general.Apply(baseline)));

        async Task EnsureLoadedAsync(IAgentAlertSession session, CancellationToken token)
        {
            if (loaded)
                return;
            var catalog = await session.LoadCatalogAsync(token);
            if (alertName is not null)
            {
                original = await session.LoadAlertAsync(alertName, token)
                    ?? throw new InvalidOperationException(language.Format("AgentAlertNotFound", alertName));
                baseline = original;
            }
            general.Load(catalog, baseline);
            response.Load(catalog, baseline);
            options.Load(baseline);
            loaded = true;
        }

        string? Validate() => loaded && AgentAlerts.Validate(Current()) is { } key ? language[key] : null;

        var workflow = new TaskDialogWorkflow<IAgentAlertSession>(
            open: openSession,
            apply: async (session, progress, cancellationToken) =>
            {
                progress.Report(10);
                var edited = Current();
                await session.ExecuteAsync(AgentAlerts.BuildScript(original, edited), cancellationToken);
                original = baseline = edited;
                onApplied?.Invoke(edited.Name);
                progress.Report(100);
            },
            hasChanges: () => loaded && (original is null || !Current().Equals(original)),
            script: (_, cancellationToken) =>
            {
                cancellationToken.ThrowIfCancellationRequested();
                return Task.FromResult<string?>(AgentAlerts.BuildScript(original, Current()));
            });

        var pages = new TaskDialogPage<IAgentAlertSession>[]
        {
            new(language["AgentAlertPageGeneral"], general,
                Load: async (session, token) =>
                {
                    await EnsureLoadedAsync(session, token);
                    general.FocusFirst();
                },
                Validate: Validate, FocusInvalid: general.FocusFirst, HelpUri: GeneralHelpUri),
            new(language["AgentAlertPageResponse"], response, Load: EnsureLoadedAsync, HelpUri: ResponseHelpUri),
            new(language["AgentAlertPageOptions"], options, Load: EnsureLoadedAsync, Validate: Validate, HelpUri: OptionsHelpUri)
        };

        var window = new TaskDialogWindow<IAgentAlertSession>(
            title: alertName is null ? language["AgentAlertNewTitle"] : language.Format("AgentAlertPropertiesTitle", alertName),
            server: server,
            login: login,
            pages: pages,
            workflow: workflow,
            helpUri: GeneralHelpUri);
        general.Changed += window.RefreshActionState;
        response.Changed += window.RefreshActionState;
        options.Changed += window.RefreshActionState;
        return window;
    }

    internal static CheckBox Check(Localizer language, string name, string resourceKey)
    {
        var check = new CheckBox { Name = name };
        check.Bind(ContentControl.ContentProperty, LocExtension.Bind(language, resourceKey));
        LoginDialog.Named(language, check, resourceKey);
        return check;
    }

    internal static Button DisabledButton(Localizer language, string name, string resourceKey)
    {
        // The Job and Operator dialogs these buttons open belong to other backlog items.
        var button = new Button { Name = name, IsEnabled = false, MinWidth = 100 };
        button.Bind(ContentControl.ContentProperty, LocExtension.Bind(language, resourceKey));
        return button;
    }

    internal static Grid Form(string rows) => new()
    {
        ColumnDefinitions = new ColumnDefinitions("Auto,*"),
        RowDefinitions = new RowDefinitions(rows),
        ColumnSpacing = 8,
        RowSpacing = 8,
        Margin = new Thickness(4)
    };
}

/// <summary>General page: Name, Enable, Type and the event or performance condition definition.</summary>
internal sealed class AgentAlertGeneralPage : ScrollViewer
{
    private readonly Localizer _language;
    private readonly TextBox _name = new() { Name = "AgentAlertName", MaxLength = 128 };
    private readonly CheckBox _enabled;
    private readonly ComboBox _type = new() { Name = "AgentAlertType", HorizontalAlignment = HorizontalAlignment.Stretch };
    private readonly ComboBox _database = new() { Name = "AgentAlertDatabase", HorizontalAlignment = HorizontalAlignment.Stretch };
    private readonly RadioButton _errorNumber = new() { Name = "AgentAlertUseErrorNumber", GroupName = "AgentAlertEventKind" };
    private readonly RadioButton _severity = new() { Name = "AgentAlertUseSeverity", GroupName = "AgentAlertEventKind" };
    private readonly NumericUpDown _messageId = new()
    {
        Name = "AgentAlertErrorNumber",
        Minimum = 0,
        Maximum = int.MaxValue,
        Increment = 1,
        FormatString = "0",
        HorizontalAlignment = HorizontalAlignment.Stretch
    };
    private readonly ComboBox _severityLevel = new() { Name = "AgentAlertSeverity", HorizontalAlignment = HorizontalAlignment.Stretch };
    private readonly CheckBox _raiseWhenContains;
    private readonly TextBox _messageText = new() { Name = "AgentAlertMessageText", MaxLength = 100 };
    private readonly ComboBox _object = new() { Name = "AgentAlertObject", HorizontalAlignment = HorizontalAlignment.Stretch };
    private readonly ComboBox _counter = new() { Name = "AgentAlertCounter", HorizontalAlignment = HorizontalAlignment.Stretch };
    private readonly ComboBox _instance = new() { Name = "AgentAlertInstance", HorizontalAlignment = HorizontalAlignment.Stretch };
    private readonly ComboBox _comparison = new() { Name = "AgentAlertComparison", HorizontalAlignment = HorizontalAlignment.Stretch };
    private readonly NumericUpDown _value = new()
    {
        Name = "AgentAlertValue",
        Minimum = decimal.MinValue,
        Maximum = decimal.MaxValue,
        Increment = 1,
        HorizontalAlignment = HorizontalAlignment.Stretch
    };
    private readonly Control _eventPanel;
    private readonly Control _performancePanel;
    private AgentAlertCatalog _catalog = AgentAlertCatalog.Empty;
    private bool _syncing;

    public AgentAlertGeneralPage(Localizer language)
    {
        _language = language;
        Name = "AgentAlertGeneralPage";
        HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled;
        _enabled = AgentAlertDialog.Check(language, "AgentAlertEnabled", "AgentAlertEnable");
        _raiseWhenContains = AgentAlertDialog.Check(language, "AgentAlertRaiseWhenContains", "AgentAlertRaiseWhenContains");
        _errorNumber.Bind(ContentControl.ContentProperty, LocExtension.Bind(language, "AgentAlertErrorNumber"));
        _severity.Bind(ContentControl.ContentProperty, LocExtension.Bind(language, "AgentAlertSeverity"));
        LoginDialog.Named(language, _name, "AgentAlertNameLabel");
        LoginDialog.Named(language, _type, "AgentAlertTypeLabel");
        LoginDialog.Named(language, _database, "AgentAlertDatabaseLabel");
        LoginDialog.Named(language, _messageId, "AgentAlertErrorNumber");
        LoginDialog.Named(language, _severityLevel, "AgentAlertSeverity");
        LoginDialog.Named(language, _messageText, "AgentAlertMessageTextLabel");
        LoginDialog.Named(language, _object, "AgentAlertObjectLabel");
        LoginDialog.Named(language, _counter, "AgentAlertCounterLabel");
        LoginDialog.Named(language, _instance, "AgentAlertInstanceLabel");
        LoginDialog.Named(language, _comparison, "AgentAlertComparisonLabel");
        LoginDialog.Named(language, _value, "AgentAlertValueLabel");

        _type.ItemsSource = new[] { language["AgentAlertTypeEvent"], language["AgentAlertTypePerformance"] };
        _comparison.ItemsSource = new[] { language["AgentAlertFallsBelow"], language["AgentAlertBecomesEqual"], language["AgentAlertRisesAbove"] };
        _severityLevel.ItemsSource = Enumerable.Range(AgentAlerts.MinimumSeverity, AgentAlerts.MaximumSeverity)
            .Select(level => level.ToString("000", System.Globalization.CultureInfo.CurrentCulture)).ToArray();

        var top = AgentAlertDialog.Form("Auto,Auto,Auto");
        LoginDialog.Place(top, LoginDialog.Label(language, "AgentAlertNameLabel"), 0, 0);
        LoginDialog.Place(top, _name, 0, 1);
        LoginDialog.Place(top, _enabled, 1, 1);
        LoginDialog.Place(top, LoginDialog.Label(language, "AgentAlertTypeLabel"), 2, 0);
        LoginDialog.Place(top, _type, 2, 1);

        var eventGrid = AgentAlertDialog.Form("Auto,Auto,Auto,Auto,Auto");
        LoginDialog.Place(eventGrid, LoginDialog.Label(language, "AgentAlertDatabaseLabel"), 0, 0);
        LoginDialog.Place(eventGrid, _database, 0, 1);
        LoginDialog.Place(eventGrid, _errorNumber, 1, 0);
        LoginDialog.Place(eventGrid, _messageId, 1, 1);
        LoginDialog.Place(eventGrid, _severity, 2, 0);
        LoginDialog.Place(eventGrid, _severityLevel, 2, 1);
        LoginDialog.Place(eventGrid, _raiseWhenContains, 3, 0, 2);
        var messageLabel = LoginDialog.Label(language, "AgentAlertMessageTextLabel");
        messageLabel.Margin = new Thickness(24, 0, 0, 0);
        LoginDialog.Place(eventGrid, messageLabel, 4, 0);
        LoginDialog.Place(eventGrid, _messageText, 4, 1);
        _eventPanel = Section(language, "AgentAlertEventDefinition", eventGrid, "AgentAlertEventSection");

        var performanceGrid = AgentAlertDialog.Form("Auto,Auto,Auto,Auto,Auto");
        LoginDialog.Place(performanceGrid, LoginDialog.Label(language, "AgentAlertObjectLabel"), 0, 0);
        LoginDialog.Place(performanceGrid, _object, 0, 1);
        LoginDialog.Place(performanceGrid, LoginDialog.Label(language, "AgentAlertCounterLabel"), 1, 0);
        LoginDialog.Place(performanceGrid, _counter, 1, 1);
        LoginDialog.Place(performanceGrid, LoginDialog.Label(language, "AgentAlertInstanceLabel"), 2, 0);
        LoginDialog.Place(performanceGrid, _instance, 2, 1);
        LoginDialog.Place(performanceGrid, LoginDialog.Label(language, "AgentAlertComparisonLabel"), 3, 0);
        LoginDialog.Place(performanceGrid, _comparison, 3, 1);
        LoginDialog.Place(performanceGrid, LoginDialog.Label(language, "AgentAlertValueLabel"), 4, 0);
        LoginDialog.Place(performanceGrid, _value, 4, 1);
        _performancePanel = Section(language, "AgentAlertPerformanceDefinition", performanceGrid, "AgentAlertPerformanceSection");

        Content = new StackPanel { Spacing = 8, Children = { top, _eventPanel, _performancePanel } };

        _name.TextChanged += (_, _) => OnChanged();
        _enabled.IsCheckedChanged += (_, _) => OnChanged();
        _type.SelectionChanged += (_, _) => OnChanged();
        _database.SelectionChanged += (_, _) => OnChanged();
        _errorNumber.IsCheckedChanged += (_, _) => OnChanged();
        _severity.IsCheckedChanged += (_, _) => OnChanged();
        _messageId.ValueChanged += (_, _) => OnChanged();
        _severityLevel.SelectionChanged += (_, _) => OnChanged();
        _raiseWhenContains.IsCheckedChanged += (_, _) => OnChanged();
        _messageText.TextChanged += (_, _) => OnChanged();
        _object.SelectionChanged += (_, _) =>
        {
            if (!_syncing)
                FillCounters(null, null);
            OnChanged();
        };
        _counter.SelectionChanged += (_, _) =>
        {
            if (!_syncing)
                FillInstances(null);
            OnChanged();
        };
        _instance.SelectionChanged += (_, _) => OnChanged();
        _comparison.SelectionChanged += (_, _) => OnChanged();
        _value.ValueChanged += (_, _) => OnChanged();
        UpdateState();
    }

    public event Action? Changed;

    public void Load(AgentAlertCatalog catalog, AgentAlertDefinition alert)
    {
        _syncing = true;
        try
        {
            _catalog = catalog;
            _name.Text = alert.Name;
            _enabled.IsChecked = alert.Enabled;
            _type.SelectedIndex = alert.Type == AgentAlertType.Event ? 0 : 1;
            var databases = catalog.Databases.Prepend(_language["AgentAlertAllDatabases"]).ToArray();
            _database.ItemsSource = databases;
            _database.SelectedIndex = alert.DatabaseName is { } database
                ? Math.Max(0, Array.FindIndex(databases, 1, databases.Length - 1, name => string.Equals(name, database, StringComparison.OrdinalIgnoreCase)))
                : 0;
            _errorNumber.IsChecked = alert.UseErrorNumber;
            _severity.IsChecked = !alert.UseErrorNumber;
            _messageId.Value = alert.MessageId;
            _severityLevel.SelectedIndex = Math.Clamp(alert.Severity, AgentAlerts.MinimumSeverity, AgentAlerts.MaximumSeverity) - 1;
            _raiseWhenContains.IsChecked = alert.MessageText.Length > 0;
            _messageText.Text = alert.MessageText;
            _object.ItemsSource = WithCurrent(catalog.Objects, alert.PerformanceObject);
            _object.SelectedItem = alert.PerformanceObject.Length > 0 ? alert.PerformanceObject : null;
            FillCounters(alert.PerformanceCounter, alert.PerformanceInstance);
            _comparison.SelectedIndex = (int)alert.Comparison;
            _value.Value = alert.Value;
        }
        finally
        {
            _syncing = false;
        }
        UpdateState();
    }

    public AgentAlertDefinition Apply(AgentAlertDefinition alert) => alert with
    {
        Name = (_name.Text ?? string.Empty).Trim(),
        Enabled = _enabled.IsChecked == true,
        Type = _type.SelectedIndex == 1 ? AgentAlertType.PerformanceCondition : AgentAlertType.Event,
        DatabaseName = _database.SelectedIndex > 0 ? _database.SelectedItem as string : null,
        UseErrorNumber = _severity.IsChecked != true,
        MessageId = (int)(_messageId.Value ?? 0),
        Severity = _severityLevel.SelectedIndex + 1,
        MessageText = _raiseWhenContains.IsChecked == true ? _messageText.Text ?? string.Empty : string.Empty,
        PerformanceObject = _object.SelectedItem as string ?? string.Empty,
        PerformanceCounter = _counter.SelectedItem as string ?? string.Empty,
        PerformanceInstance = _instance.SelectedItem as string ?? string.Empty,
        Comparison = _comparison.SelectedIndex < 0 ? AgentAlertComparison.RisesAbove : (AgentAlertComparison)_comparison.SelectedIndex,
        Value = _value.Value ?? 0
    };

    public void FocusFirst() => _name.Focus();

    private void FillCounters(string? counter, string? instance)
    {
        var objectName = _object.SelectedItem as string;
        var previous = _syncing;
        _syncing = true;
        _counter.ItemsSource = WithCurrent(_catalog.CountersOf(objectName), counter);
        _counter.SelectedItem = string.IsNullOrEmpty(counter) ? null : counter;
        _syncing = previous;
        FillInstances(instance);
    }

    private void FillInstances(string? instance)
    {
        _instance.ItemsSource = WithCurrent(_catalog.InstancesOf(_object.SelectedItem as string, _counter.SelectedItem as string), instance);
        _instance.SelectedItem = string.IsNullOrEmpty(instance) ? null : instance;
    }

    // A stored alert may name a counter this server no longer reports; keep it selectable.
    private static IReadOnlyList<string> WithCurrent(IReadOnlyList<string> items, string? current) =>
        string.IsNullOrEmpty(current) || items.Contains(current, StringComparer.OrdinalIgnoreCase) ? items : [current, .. items];

    private void OnChanged()
    {
        if (_syncing)
            return;
        UpdateState();
        Changed?.Invoke();
    }

    private void UpdateState()
    {
        var isEvent = _type.SelectedIndex != 1;
        _eventPanel.IsVisible = isEvent;
        _performancePanel.IsVisible = !isEvent;
        _messageId.IsEnabled = _severity.IsChecked != true;
        _severityLevel.IsEnabled = _severity.IsChecked == true;
        _messageText.IsEnabled = _raiseWhenContains.IsChecked == true;
    }

    internal static Control Section(Localizer language, string titleKey, Control content, string name)
    {
        var title = LoginDialog.Label(language, titleKey);
        title.FontWeight = Avalonia.Media.FontWeight.SemiBold;
        return new StackPanel { Name = name, Spacing = 4, Children = { title, content } };
    }
}

/// <summary>Response page: Execute job and Notify operators (Operator | E-mail | Pager).</summary>
internal sealed class AgentAlertResponsePage : ScrollViewer
{
    private readonly Localizer _language;
    private readonly CheckBox _executeJob;
    private readonly ComboBox _job = new() { Name = "AgentAlertJob", HorizontalAlignment = HorizontalAlignment.Stretch };
    private readonly CheckBox _notify;
    private readonly Grid _operators = new()
    {
        Name = "AgentAlertOperators",
        ColumnDefinitions = new ColumnDefinitions("*,Auto,Auto"),
        ColumnSpacing = 16,
        RowSpacing = 4
    };
    private readonly List<(string Name, CheckBox Email, CheckBox Pager)> _rows = [];
    private bool _syncing;
    private bool _jobLocked;

    public AgentAlertResponsePage(Localizer language)
    {
        _language = language;
        Name = "AgentAlertResponsePage";
        HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled;
        _executeJob = AgentAlertDialog.Check(language, "AgentAlertExecuteJob", "AgentAlertExecuteJob");
        _notify = AgentAlertDialog.Check(language, "AgentAlertNotifyOperators", "AgentAlertNotifyOperators");
        LoginDialog.Named(language, _job, "AgentAlertExecuteJob");
        LoginDialog.Named(language, _operators, "AgentAlertOperatorList");

        var jobButtons = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 8,
            Children =
            {
                AgentAlertDialog.DisabledButton(language, "AgentAlertNewJob", "AgentAlertNewJob"),
                AgentAlertDialog.DisabledButton(language, "AgentAlertViewJob", "AgentAlertViewJob")
            }
        };
        var operatorButtons = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 8,
            Children =
            {
                AgentAlertDialog.DisabledButton(language, "AgentAlertNewOperator", "AgentAlertNewOperator"),
                AgentAlertDialog.DisabledButton(language, "AgentAlertViewOperator", "AgentAlertViewOperator")
            }
        };
        var operatorList = new Border
        {
            BorderThickness = new Thickness(1),
            Padding = new Thickness(6),
            Child = _operators
        };
        operatorList.Classes.Add("Panel");
        operatorList[!Border.BorderBrushProperty] = new DynamicResourceExtension("BorderBrush");

        Content = new StackPanel
        {
            Margin = new Thickness(4),
            Spacing = 8,
            Children =
            {
                _executeJob,
                new StackPanel { Margin = new Thickness(24, 0, 0, 0), Spacing = 8, Children = { _job, jobButtons } },
                _notify,
                new StackPanel
                {
                    Margin = new Thickness(24, 0, 0, 0),
                    Spacing = 8,
                    Children = { LoginDialog.Label(language, "AgentAlertOperatorList"), operatorList, operatorButtons }
                }
            }
        };

        _executeJob.IsCheckedChanged += (_, _) => OnChanged();
        _job.SelectionChanged += (_, _) => OnChanged();
        _notify.IsCheckedChanged += (_, _) => OnChanged();
        UpdateState();
    }

    public event Action? Changed;

    public void Load(AgentAlertCatalog catalog, AgentAlertDefinition alert, string? lockedJobName = null)
    {
        _syncing = true;
        _jobLocked = lockedJobName is not null;
        try
        {
            if (lockedJobName is not null)
            {
                _job.ItemsSource = new[] { lockedJobName };
                _job.SelectedIndex = 0;
                _executeJob.IsChecked = true;
                _executeJob.IsEnabled = false;
            }
            else
            {
                _executeJob.IsEnabled = true;
                _job.ItemsSource = alert.JobName is { } current && !catalog.Jobs.Contains(current, StringComparer.Ordinal)
                    ? [current, .. catalog.Jobs]
                    : catalog.Jobs;
                _job.SelectedItem = alert.JobName;
                _executeJob.IsChecked = alert.JobName is not null;
            }

            var notifications = alert.ActiveNotifications.ToDictionary(item => item.OperatorName, StringComparer.OrdinalIgnoreCase);
            var names = catalog.Operators.Concat(notifications.Keys).Distinct(StringComparer.OrdinalIgnoreCase)
                .Order(StringComparer.OrdinalIgnoreCase).ToArray();
            BuildOperatorRows(names, notifications);
            _notify.IsChecked = notifications.Count > 0;
        }
        finally
        {
            _syncing = false;
        }
        UpdateState();
    }

    public AgentAlertDefinition Apply(AgentAlertDefinition alert) => alert with
    {
        JobName = _executeJob.IsChecked == true ? _job.SelectedItem as string : null,
        Notifications = _notify.IsChecked == true
            ? _rows.Select(row => new AgentAlertNotification(row.Name, row.Email.IsChecked == true, row.Pager.IsChecked == true)).ToArray()
            : []
    };

    private void BuildOperatorRows(IReadOnlyList<string> names, IReadOnlyDictionary<string, AgentAlertNotification> notifications)
    {
        _rows.Clear();
        _operators.Children.Clear();
        _operators.RowDefinitions.Clear();
        _operators.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
        AddHeader("AgentAlertOperatorColumn", 0);
        AddHeader("AgentAlertEmailColumn", 1);
        AddHeader("AgentAlertPagerColumn", 2);
        if (names.Count == 0)
        {
            _operators.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            var empty = LoginDialog.Label(_language, "AgentAlertNoOperators");
            empty.Opacity = 0.75;
            LoginDialog.Place(_operators, empty, 1, 0, 3);
            return;
        }

        for (var i = 0; i < names.Count; i++)
        {
            var name = names[i];
            notifications.TryGetValue(name, out var notification);
            _operators.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            var email = new CheckBox { Name = $"AgentAlertEmail{i}", IsChecked = notification?.Email == true, HorizontalAlignment = HorizontalAlignment.Center };
            var pager = new CheckBox { Name = $"AgentAlertPager{i}", IsChecked = notification?.Pager == true, HorizontalAlignment = HorizontalAlignment.Center };
            Avalonia.Automation.AutomationProperties.SetName(email, _language.Format("AgentAlertEmailFor", name));
            Avalonia.Automation.AutomationProperties.SetName(pager, _language.Format("AgentAlertPagerFor", name));
            email.IsCheckedChanged += (_, _) => OnChanged();
            pager.IsCheckedChanged += (_, _) => OnChanged();
            LoginDialog.Place(_operators, new TextBlock { Text = name, VerticalAlignment = VerticalAlignment.Center }, i + 1, 0);
            LoginDialog.Place(_operators, email, i + 1, 1);
            LoginDialog.Place(_operators, pager, i + 1, 2);
            _rows.Add((name, email, pager));
        }
    }

    private void AddHeader(string key, int column)
    {
        var header = LoginDialog.Label(_language, key);
        header.FontWeight = Avalonia.Media.FontWeight.SemiBold;
        if (column > 0)
            header.HorizontalAlignment = HorizontalAlignment.Center;
        LoginDialog.Place(_operators, header, 0, column);
    }

    private void OnChanged()
    {
        if (_syncing)
            return;
        UpdateState();
        Changed?.Invoke();
    }

    private void UpdateState()
    {
        _job.IsEnabled = !_jobLocked && _executeJob.IsChecked == true;
        _operators.IsEnabled = _notify.IsChecked == true;
    }
}

/// <summary>Options page: include the error text, an additional message and the delay between responses.</summary>
internal sealed class AgentAlertOptionsPage : ScrollViewer
{
    private readonly CheckBox _email;
    private readonly CheckBox _pager;
    private readonly TextBox _message = new()
    {
        Name = "AgentAlertNotificationMessage",
        AcceptsReturn = true,
        TextWrapping = Avalonia.Media.TextWrapping.Wrap,
        MinHeight = 80,
        MaxLength = 512
    };
    private readonly NumericUpDown _minutes = new()
    {
        Name = "AgentAlertDelayMinutes",
        Minimum = 0,
        Maximum = 100000,
        Increment = 1,
        FormatString = "0",
        MinWidth = 110
    };
    private readonly NumericUpDown _seconds = new()
    {
        Name = "AgentAlertDelaySeconds",
        Minimum = 0,
        Maximum = 59,
        Increment = 1,
        FormatString = "0",
        MinWidth = 110
    };
    private bool _syncing;

    public AgentAlertOptionsPage(Localizer language)
    {
        Name = "AgentAlertOptionsPage";
        HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled;
        _email = AgentAlertDialog.Check(language, "AgentAlertIncludeEmail", "AgentAlertIncludeEmail");
        _pager = AgentAlertDialog.Check(language, "AgentAlertIncludePager", "AgentAlertIncludePager");
        LoginDialog.Named(language, _message, "AgentAlertNotificationMessageLabel");
        LoginDialog.Named(language, _minutes, "AgentAlertDelayMinutes");
        LoginDialog.Named(language, _seconds, "AgentAlertDelaySeconds");

        Content = new StackPanel
        {
            Margin = new Thickness(4),
            Spacing = 8,
            Children =
            {
                LoginDialog.Label(language, "AgentAlertIncludeTextIn"),
                new StackPanel { Orientation = Orientation.Horizontal, Spacing = 16, Margin = new Thickness(24, 0, 0, 0), Children = { _email, _pager } },
                LoginDialog.Label(language, "AgentAlertNotificationMessageLabel"),
                _message,
                LoginDialog.Label(language, "AgentAlertDelayLabel"),
                new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    Spacing = 8,
                    Margin = new Thickness(24, 0, 0, 0),
                    Children =
                    {
                        _minutes, LoginDialog.Label(language, "AgentAlertDelayMinutes"),
                        _seconds, LoginDialog.Label(language, "AgentAlertDelaySeconds")
                    }
                }
            }
        };

        _email.IsCheckedChanged += (_, _) => OnChanged();
        _pager.IsCheckedChanged += (_, _) => OnChanged();
        _message.TextChanged += (_, _) => OnChanged();
        _minutes.ValueChanged += (_, _) => OnChanged();
        _seconds.ValueChanged += (_, _) => OnChanged();
    }

    public event Action? Changed;

    public void Load(AgentAlertDefinition alert)
    {
        _syncing = true;
        try
        {
            _email.IsChecked = alert.IncludeTextInEmail;
            _pager.IsChecked = alert.IncludeTextInPager;
            _message.Text = alert.NotificationMessage;
            _minutes.Value = alert.DelayMinutes;
            _seconds.Value = alert.DelaySeconds;
        }
        finally
        {
            _syncing = false;
        }
    }

    public AgentAlertDefinition Apply(AgentAlertDefinition alert) => alert with
    {
        IncludeTextInEmail = _email.IsChecked == true,
        IncludeTextInPager = _pager.IsChecked == true,
        NotificationMessage = _message.Text ?? string.Empty,
        DelayMinutes = (int)(_minutes.Value ?? 0),
        DelaySeconds = (int)(_seconds.Value ?? 0)
    };

    private void OnChanged()
    {
        if (!_syncing)
            Changed?.Invoke();
    }
}
