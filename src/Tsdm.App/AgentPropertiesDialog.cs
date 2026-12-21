using System.Globalization;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Tsdm.Core;

namespace Tsdm.App;

/// <summary>SQL Server Agent Properties (6 pages: General, Advanced, Alert System, Job System, Connection, History)
/// and Configure SQL Server Agent Error Logs on <see cref="TaskDialogWindow{TSession}"/> (P2-013 §4, §6).</summary>
internal static class AgentPropertiesDialog
{
    private static readonly Uri GeneralHelpUri = new("https://learn.microsoft.com/ssms/agent/sql-server-agent-properties-general-page");
    private static readonly Uri AdvancedHelpUri = new("https://learn.microsoft.com/ssms/agent/sql-server-agent-properties-advanced-page");
    private static readonly Uri AlertSystemHelpUri = new("https://learn.microsoft.com/ssms/agent/sql-server-agent-properties-alert-system-page");
    private static readonly Uri JobSystemHelpUri = new("https://learn.microsoft.com/ssms/agent/sql-server-agent-properties-job-system-page");
    private static readonly Uri ConnectionHelpUri = new("https://learn.microsoft.com/ssms/agent/sql-server-agent-properties-connection-page");
    private static readonly Uri HistoryHelpUri = new("https://learn.microsoft.com/ssms/agent/sql-server-agent-properties-history-page");
    private static readonly Uri ConfigureErrorLogHelpUri = new("https://learn.microsoft.com/ssms/agent/configure-sql-server-agent-error-logs-general-page");

    public static TaskDialogWindow<IAgentPropertiesSession> Create(
        Localizer language,
        string server,
        string login,
        Func<CancellationToken, Task<TaskDialogSession<IAgentPropertiesSession>>> openSession,
        Action? onApplied = null)
    {
        var general = new AgentPropertiesGeneralPage(language);
        var advanced = new AgentPropertiesAdvancedPage(language);
        var alertSystem = new AgentPropertiesAlertSystemPage(language);
        var jobSystem = new AgentPropertiesJobSystemPage(language);
        var connection = new AgentPropertiesConnectionPage(language);
        var history = new AgentPropertiesHistoryPage(language);

        var original = new AgentPropertiesDefinition();
        var loaded = false;

        AgentPropertiesDefinition Current() =>
            history.Apply(connection.Apply(jobSystem.Apply(alertSystem.Apply(advanced.Apply(general.Apply(original))))));

        async Task EnsureLoadedAsync(IAgentPropertiesSession session, CancellationToken token)
        {
            if (loaded)
                return;
            var catalog = await session.LoadCatalogAsync(token);
            original = await session.LoadPropertiesAsync(token);
            general.Load(catalog, original);
            advanced.Load(original);
            alertSystem.Load(catalog, original);
            jobSystem.Load(original);
            connection.Load(original);
            history.Load(original);
            loaded = true;
        }

        string? Validate() => loaded && AgentProperties.Validate(Current()) is { } key ? language[key] : null;

        var workflow = new TaskDialogWorkflow<IAgentPropertiesSession>(
            open: openSession,
            apply: async (session, progress, cancellationToken) =>
            {
                progress.Report(10);
                var edited = Current();
                var script = AgentProperties.BuildScript(original, edited);
                await session.ExecuteAsync(script, cancellationToken);
                original = edited with { RemoveAgentHistory = false, SqlPassword = string.Empty };
                onApplied?.Invoke();
                progress.Report(100);
            },
            hasChanges: () => loaded && AgentProperties.HasChanges(original, Current()),
            script: (_, cancellationToken) =>
            {
                cancellationToken.ThrowIfCancellationRequested();
                return Task.FromResult<string?>(AgentProperties.BuildScript(original, Current()));
            });

        var pages = new TaskDialogPage<IAgentPropertiesSession>[]
        {
            new(language["AgentPropertiesPageGeneral"], general,
                Load: async (session, token) =>
                {
                    await EnsureLoadedAsync(session, token);
                    general.FocusFirst();
                },
                Validate: Validate, FocusInvalid: general.FocusFirst, HelpUri: GeneralHelpUri),
            new(language["AgentPropertiesPageAdvanced"], advanced, Load: EnsureLoadedAsync, Validate: Validate, HelpUri: AdvancedHelpUri),
            new(language["AgentPropertiesPageAlertSystem"], alertSystem, Load: EnsureLoadedAsync, Validate: Validate, HelpUri: AlertSystemHelpUri),
            new(language["AgentPropertiesPageJobSystem"], jobSystem, Load: EnsureLoadedAsync, Validate: Validate, HelpUri: JobSystemHelpUri),
            new(language["AgentPropertiesPageConnection"], connection, Load: EnsureLoadedAsync, Validate: Validate, HelpUri: ConnectionHelpUri),
            new(language["AgentPropertiesPageHistory"], history, Load: EnsureLoadedAsync, Validate: Validate, HelpUri: HistoryHelpUri)
        };

        var window = new TaskDialogWindow<IAgentPropertiesSession>(
            title: language.Format("AgentPropertiesTitle", server),
            server: server,
            login: login,
            pages: pages,
            workflow: workflow,
            helpUri: GeneralHelpUri);

        general.Changed += window.RefreshActionState;
        advanced.Changed += window.RefreshActionState;
        alertSystem.Changed += window.RefreshActionState;
        jobSystem.Changed += window.RefreshActionState;
        connection.Changed += window.RefreshActionState;
        history.Changed += window.RefreshActionState;
        return window;
    }

    public static TaskDialogWindow<IAgentPropertiesSession> CreateConfigureErrorLogs(
        Localizer language,
        string server,
        string login,
        Func<CancellationToken, Task<TaskDialogSession<IAgentPropertiesSession>>> openSession,
        Action? onApplied = null)
    {
        var page = new AgentErrorLogConfigPage(language);
        var original = new AgentPropertiesDefinition();
        var loaded = false;

        AgentPropertiesDefinition Current() => page.Apply(original);

        async Task EnsureLoadedAsync(IAgentPropertiesSession session, CancellationToken token)
        {
            if (loaded)
                return;
            original = await session.LoadPropertiesAsync(token);
            page.Load(original);
            loaded = true;
            page.FocusFirst();
        }

        string? Validate()
        {
            if (!loaded)
                return null;
            var edited = Current();
            return AgentProperties.ValidateErrorLogConfig(edited.ErrorLogFile, edited.ErrorLoggingLevel) is { } key
                ? language[key]
                : null;
        }

        var workflow = new TaskDialogWorkflow<IAgentPropertiesSession>(
            open: openSession,
            apply: async (session, progress, cancellationToken) =>
            {
                progress.Report(10);
                var edited = Current();
                var script = AgentProperties.BuildErrorLogConfigScript(original, edited);
                await session.ExecuteAsync(script, cancellationToken);
                original = edited;
                onApplied?.Invoke();
                progress.Report(100);
            },
            hasChanges: () => loaded && !string.IsNullOrEmpty(AgentProperties.BuildErrorLogConfigScript(original, Current())),
            script: (_, cancellationToken) =>
            {
                cancellationToken.ThrowIfCancellationRequested();
                return Task.FromResult<string?>(AgentProperties.BuildErrorLogConfigScript(original, Current()));
            });

        var window = new TaskDialogWindow<IAgentPropertiesSession>(
            title: language.Format("AgentErrorLogConfigTitle", server),
            server: server,
            login: login,
            pages:
            [
                new(language["AgentPropertiesPageGeneral"], page,
                    Load: EnsureLoadedAsync,
                    Validate: Validate,
                    FocusInvalid: page.FocusFirst,
                    HelpUri: ConfigureErrorLogHelpUri)
            ],
            workflow: workflow,
            helpUri: ConfigureErrorLogHelpUri);

        page.Changed += window.RefreshActionState;
        return window;
    }

    internal static TextBlock SectionHeading(Localizer language, string key)
    {
        var heading = new TextBlock
        {
            FontWeight = Avalonia.Media.FontWeight.SemiBold,
            Margin = new Thickness(0, 8, 0, 2)
        };
        heading.Bind(TextBlock.TextProperty, LocExtension.Bind(language, key));
        return heading;
    }

    internal static Grid FieldRow(Localizer language, string labelKey, Control control, double labelWidth = 220)
    {
        var row = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions($"{labelWidth.ToString(CultureInfo.InvariantCulture)},*"),
            ColumnSpacing = 8
        };
        var label = LoginDialog.Label(language, labelKey);
        row.Children.Add(label);
        Grid.SetColumn(control, 1);
        row.Children.Add(control);
        control.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, labelKey));
        return row;
    }

    internal static CheckBox BoundCheckBox(Localizer language, string name, string key)
    {
        var box = new CheckBox { Name = name };
        box.Bind(ContentControl.ContentProperty, LocExtension.Bind(language, key));
        return box;
    }

    internal static RadioButton BoundRadio(Localizer language, string name, string key, string group)
    {
        var radio = new RadioButton { Name = name, GroupName = group };
        radio.Bind(ContentControl.ContentProperty, LocExtension.Bind(language, key));
        return radio;
    }

    internal static NumericUpDown IntBox(string name, int min, int max, int value) => new()
    {
        Name = name,
        Minimum = min,
        Maximum = max,
        Increment = 1,
        FormatString = "0",
        Value = value,
        HorizontalAlignment = HorizontalAlignment.Left,
        Width = 120
    };
}

/// <summary>General page: Service state (read-only), auto-restart flags and Error log settings (P2-013 §4).</summary>
internal sealed class AgentPropertiesGeneralPage : ScrollViewer
{
    private readonly Localizer _language;
    private readonly TextBox _serviceState = new() { Name = "AgentPropertiesServiceState", IsReadOnly = true };
    private readonly CheckBox _autoRestartSql;
    private readonly CheckBox _autoRestartAgent;
    private readonly TextBox _errorLogFile = new() { Name = "AgentPropertiesErrorLogFile", MaxLength = 255 };
    private readonly CheckBox _includeTrace;
    private readonly CheckBox _writeOem;
    private int _baseLevel = AgentProperties.DefaultErrorLoggingLevel;
    private bool _syncing;

    internal AgentPropertiesGeneralPage(Localizer language)
    {
        _language = language;
        Name = "AgentPropertiesGeneralPage";
        _autoRestartSql = AgentPropertiesDialog.BoundCheckBox(language, "AgentPropertiesAutoRestartSql", "AgentPropertiesAutoRestartSqlServer");
        _autoRestartAgent = AgentPropertiesDialog.BoundCheckBox(language, "AgentPropertiesAutoRestartAgent", "AgentPropertiesAutoRestartAgent");
        _includeTrace = AgentPropertiesDialog.BoundCheckBox(language, "AgentPropertiesIncludeTrace", "AgentPropertiesIncludeExecutionTrace");
        _writeOem = AgentPropertiesDialog.BoundCheckBox(language, "AgentPropertiesWriteOem", "AgentPropertiesWriteOemFile");

        var panel = new StackPanel
        {
            Margin = new Thickness(12),
            Spacing = 6,
            Children =
            {
                AgentPropertiesDialog.FieldRow(language, "AgentPropertiesServiceState", _serviceState, 160),
                _autoRestartSql,
                _autoRestartAgent,
                AgentPropertiesDialog.SectionHeading(language, "AgentPropertiesErrorLogSection"),
                AgentPropertiesDialog.FieldRow(language, "AgentPropertiesErrorLogFile", _errorLogFile, 160),
                _includeTrace,
                _writeOem
            }
        };
        Content = panel;

        _autoRestartSql.IsCheckedChanged += (_, _) => Notify();
        _autoRestartAgent.IsCheckedChanged += (_, _) => Notify();
        _errorLogFile.TextChanged += (_, _) => Notify();
        _includeTrace.IsCheckedChanged += (_, _) => Notify();
        _writeOem.IsCheckedChanged += (_, _) => Notify();
    }

    internal event Action? Changed;
    internal TextBox ServiceStateBox => _serviceState;
    internal CheckBox AutoRestartSqlCheckBox => _autoRestartSql;
    internal CheckBox AutoRestartAgentCheckBox => _autoRestartAgent;
    internal TextBox ErrorLogFileBox => _errorLogFile;
    internal CheckBox IncludeTraceCheckBox => _includeTrace;
    internal CheckBox WriteOemCheckBox => _writeOem;

    internal void Load(AgentPropertiesCatalog catalog, AgentPropertiesDefinition props)
    {
        _syncing = true;
        _serviceState.Text = string.IsNullOrWhiteSpace(catalog.ServiceState)
            ? _language["AgentPropertiesServiceStateUnknown"]
            : catalog.ServiceState;
        _autoRestartSql.IsChecked = props.AutoRestartSqlServer;
        _autoRestartAgent.IsChecked = props.AutoRestartAgent;
        _errorLogFile.Text = props.ErrorLogFile;
        _baseLevel = props.ErrorLoggingLevel;
        _includeTrace.IsChecked = props.IncludeExecutionTraceMessages;
        _writeOem.IsChecked = props.WriteOemErrorLog;
        _syncing = false;
    }

    internal AgentPropertiesDefinition Apply(AgentPropertiesDefinition props) => props with
    {
        AutoRestartSqlServer = _autoRestartSql.IsChecked == true,
        AutoRestartAgent = _autoRestartAgent.IsChecked == true,
        ErrorLogFile = _errorLogFile.Text ?? string.Empty,
        ErrorLoggingLevel = AgentProperties.WithExecutionTraceMessages(_baseLevel, _includeTrace.IsChecked == true),
        WriteOemErrorLog = _writeOem.IsChecked == true
    };

    internal void FocusFirst() => _autoRestartSql.Focus();

    private void Notify()
    {
        if (!_syncing)
            Changed?.Invoke();
    }
}

/// <summary>Advanced page: SQL Server event forwarding and Idle CPU condition (P2-013 §4).</summary>
internal sealed class AgentPropertiesAdvancedPage : ScrollViewer
{
    private readonly CheckBox _forwardEvents;
    private readonly TextBox _forwardingServer = new() { Name = "AgentPropertiesForwardingServer", MaxLength = 128 };
    private readonly RadioButton _unhandledEvents;
    private readonly RadioButton _allEvents;
    private readonly ComboBox _severity = new() { Name = "AgentPropertiesForwardingSeverity", Width = 120, HorizontalAlignment = HorizontalAlignment.Left };
    private readonly CheckBox _defineIdleCpu;
    private readonly NumericUpDown _cpuPercent = AgentPropertiesDialog.IntBox("AgentPropertiesIdleCpuPercent", 10, 100, AgentProperties.DefaultIdleCpuPercent);
    private readonly NumericUpDown _cpuDuration = AgentPropertiesDialog.IntBox("AgentPropertiesIdleCpuDuration", 20, 86400, AgentProperties.DefaultIdleCpuDuration);
    private bool _syncing;

    internal AgentPropertiesAdvancedPage(Localizer language)
    {
        Name = "AgentPropertiesAdvancedPage";
        _forwardEvents = AgentPropertiesDialog.BoundCheckBox(language, "AgentPropertiesForwardEvents", "AgentPropertiesForwardEvents");
        _unhandledEvents = AgentPropertiesDialog.BoundRadio(language, "AgentPropertiesForwardUnhandled", "AgentPropertiesForwardUnhandledEvents", "AgentEventForwardScope");
        _allEvents = AgentPropertiesDialog.BoundRadio(language, "AgentPropertiesForwardAll", "AgentPropertiesForwardAllEvents", "AgentEventForwardScope");
        _defineIdleCpu = AgentPropertiesDialog.BoundCheckBox(language, "AgentPropertiesDefineIdleCpu", "AgentPropertiesDefineIdleCpu");

        foreach (var level in AgentProperties.ForwardingSeverities)
            _severity.Items.Add(new ComboBoxItem { Content = level.ToString("000", CultureInfo.InvariantCulture), Tag = level });
        _severity.SelectedIndex = AgentProperties.DefaultForwardingSeverity - 1;

        var panel = new StackPanel
        {
            Margin = new Thickness(12),
            Spacing = 6,
            Children =
            {
                AgentPropertiesDialog.SectionHeading(language, "AgentPropertiesEventForwardingSection"),
                _forwardEvents,
                AgentPropertiesDialog.FieldRow(language, "AgentPropertiesForwardingServer", _forwardingServer, 240),
                new StackPanel { Orientation = Orientation.Horizontal, Spacing = 16, Margin = new Thickness(24, 0, 0, 0), Children = { _unhandledEvents, _allEvents } },
                AgentPropertiesDialog.FieldRow(language, "AgentPropertiesForwardingSeverity", _severity, 240),
                AgentPropertiesDialog.SectionHeading(language, "AgentPropertiesIdleCpuSection"),
                _defineIdleCpu,
                AgentPropertiesDialog.FieldRow(language, "AgentPropertiesIdleCpuPercent", _cpuPercent, 240),
                AgentPropertiesDialog.FieldRow(language, "AgentPropertiesIdleCpuDuration", _cpuDuration, 240)
            }
        };
        Content = panel;

        _forwardEvents.IsCheckedChanged += (_, _) => { SyncEnabled(); Notify(); };
        _forwardingServer.TextChanged += (_, _) => Notify();
        _unhandledEvents.IsCheckedChanged += (_, _) => Notify();
        _allEvents.IsCheckedChanged += (_, _) => Notify();
        _severity.SelectionChanged += (_, _) => Notify();
        _defineIdleCpu.IsCheckedChanged += (_, _) => { SyncEnabled(); Notify(); };
        _cpuPercent.ValueChanged += (_, _) => Notify();
        _cpuDuration.ValueChanged += (_, _) => Notify();
        SyncEnabled();
    }

    internal event Action? Changed;

    internal void Load(AgentPropertiesDefinition props)
    {
        _syncing = true;
        _forwardEvents.IsChecked = props.ForwardEvents;
        _forwardingServer.Text = props.ForwardingServer;
        _allEvents.IsChecked = props.ForwardAllEvents;
        _unhandledEvents.IsChecked = !props.ForwardAllEvents;
        _severity.SelectedItem = _severity.Items.OfType<ComboBoxItem>().FirstOrDefault(item => Equals(item.Tag, props.ForwardingSeverity)) ?? _severity.Items[0];
        _defineIdleCpu.IsChecked = props.DefineIdleCpuCondition;
        _cpuPercent.Value = props.IdleCpuPercent;
        _cpuDuration.Value = props.IdleCpuDuration;
        SyncEnabled();
        _syncing = false;
    }

    internal AgentPropertiesDefinition Apply(AgentPropertiesDefinition props) => props with
    {
        ForwardEvents = _forwardEvents.IsChecked == true,
        ForwardingServer = _forwardingServer.Text ?? string.Empty,
        ForwardAllEvents = _allEvents.IsChecked == true,
        ForwardingSeverity = (_severity.SelectedItem as ComboBoxItem)?.Tag as int? ?? AgentProperties.DefaultForwardingSeverity,
        DefineIdleCpuCondition = _defineIdleCpu.IsChecked == true,
        IdleCpuPercent = (int)(_cpuPercent.Value ?? AgentProperties.DefaultIdleCpuPercent),
        IdleCpuDuration = (int)(_cpuDuration.Value ?? AgentProperties.DefaultIdleCpuDuration)
    };

    private void SyncEnabled()
    {
        var forward = _forwardEvents.IsChecked == true;
        _forwardingServer.IsEnabled = forward;
        _unhandledEvents.IsEnabled = forward;
        _allEvents.IsEnabled = forward;
        _severity.IsEnabled = forward;
        var idle = _defineIdleCpu.IsChecked == true;
        _cpuPercent.IsEnabled = idle;
        _cpuDuration.IsEnabled = idle;
    }

    private void Notify()
    {
        if (!_syncing)
            Changed?.Invoke();
    }
}

/// <summary>Alert System page: Mail session, Pager e-mails, Fail-safe operator and Token replacement (P2-013 §4).</summary>
internal sealed class AgentPropertiesAlertSystemPage : ScrollViewer
{
    private readonly CheckBox _enableMail;
    private readonly TextBox _mailSystem = new() { Name = "AgentPropertiesMailSystem", IsReadOnly = true };
    private readonly ComboBox _mailProfile = new() { Name = "AgentPropertiesMailProfile", HorizontalAlignment = HorizontalAlignment.Stretch };
    private readonly TextBox _toPrefix = new() { Name = "AgentPropertiesPagerToPrefix" };
    private readonly TextBox _toSuffix = new() { Name = "AgentPropertiesPagerToSuffix" };
    private readonly TextBox _ccPrefix = new() { Name = "AgentPropertiesPagerCcPrefix" };
    private readonly TextBox _ccSuffix = new() { Name = "AgentPropertiesPagerCcSuffix" };
    private readonly TextBox _subjectPrefix = new() { Name = "AgentPropertiesPagerSubjectPrefix" };
    private readonly TextBox _subjectSuffix = new() { Name = "AgentPropertiesPagerSubjectSuffix" };
    private readonly CheckBox _includeBody;
    private readonly CheckBox _enableFailSafe;
    private readonly ComboBox _failSafeOperator = new() { Name = "AgentPropertiesFailSafeOperator", HorizontalAlignment = HorizontalAlignment.Stretch };
    private readonly CheckBox _notifyEmail;
    private readonly CheckBox _notifyPager;
    private readonly CheckBox _replaceTokens;
    private bool _syncing;

    internal AgentPropertiesAlertSystemPage(Localizer language)
    {
        Name = "AgentPropertiesAlertSystemPage";
        _enableMail = AgentPropertiesDialog.BoundCheckBox(language, "AgentPropertiesEnableMailProfile", "AgentPropertiesEnableMailProfile");
        _includeBody = AgentPropertiesDialog.BoundCheckBox(language, "AgentPropertiesIncludeBody", "AgentPropertiesIncludeBodyInEmail");
        _enableFailSafe = AgentPropertiesDialog.BoundCheckBox(language, "AgentPropertiesEnableFailSafe", "AgentPropertiesEnableFailSafe");
        _notifyEmail = AgentPropertiesDialog.BoundCheckBox(language, "AgentPropertiesFailSafeEmail", "AgentPropertiesNotifyEmail");
        _notifyPager = AgentPropertiesDialog.BoundCheckBox(language, "AgentPropertiesFailSafePager", "AgentPropertiesNotifyPager");
        _replaceTokens = AgentPropertiesDialog.BoundCheckBox(language, "AgentPropertiesReplaceTokens", "AgentPropertiesReplaceTokens");

        var pagerGrid = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("110,*,*"),
            RowDefinitions = new RowDefinitions("Auto,Auto,Auto,Auto"),
            ColumnSpacing = 8,
            RowSpacing = 4
        };
        var prefixHeader = new TextBlock { FontWeight = Avalonia.Media.FontWeight.SemiBold };
        prefixHeader.Bind(TextBlock.TextProperty, LocExtension.Bind(language, "AgentPropertiesPagerPrefix"));
        Grid.SetColumn(prefixHeader, 1);
        pagerGrid.Children.Add(prefixHeader);
        var suffixHeader = new TextBlock { FontWeight = Avalonia.Media.FontWeight.SemiBold };
        suffixHeader.Bind(TextBlock.TextProperty, LocExtension.Bind(language, "AgentPropertiesPagerSuffix"));
        Grid.SetColumn(suffixHeader, 2);
        pagerGrid.Children.Add(suffixHeader);

        AddPagerRow(pagerGrid, language, 1, "AgentPropertiesPagerToLine", _toPrefix, _toSuffix);
        AddPagerRow(pagerGrid, language, 2, "AgentPropertiesPagerCcLine", _ccPrefix, _ccSuffix);
        AddPagerRow(pagerGrid, language, 3, "AgentPropertiesPagerSubject", _subjectPrefix, _subjectSuffix);

        var notifyRow = AgentPropertiesDialog.FieldRow(
            language,
            "AgentPropertiesFailSafeNotifyUsing",
            new StackPanel { Orientation = Orientation.Horizontal, Spacing = 16, Children = { _notifyEmail, _notifyPager } },
            160);

        var panel = new StackPanel
        {
            Margin = new Thickness(12),
            Spacing = 6,
            Children =
            {
                AgentPropertiesDialog.SectionHeading(language, "AgentPropertiesMailSessionSection"),
                _enableMail,
                AgentPropertiesDialog.FieldRow(language, "AgentPropertiesMailSystem", _mailSystem, 160),
                AgentPropertiesDialog.FieldRow(language, "AgentPropertiesMailProfile", _mailProfile, 160),
                AgentPropertiesDialog.SectionHeading(language, "AgentPropertiesPagerEmailsSection"),
                pagerGrid,
                _includeBody,
                AgentPropertiesDialog.SectionHeading(language, "AgentPropertiesFailSafeSection"),
                _enableFailSafe,
                AgentPropertiesDialog.FieldRow(language, "AgentPropertiesFailSafeOperator", _failSafeOperator, 160),
                notifyRow,
                AgentPropertiesDialog.SectionHeading(language, "AgentPropertiesTokenReplacementSection"),
                _replaceTokens
            }
        };
        Content = panel;

        _enableMail.IsCheckedChanged += (_, _) => { SyncEnabled(); Notify(); };
        _mailProfile.SelectionChanged += (_, _) => Notify();
        _toPrefix.TextChanged += (_, _) => Notify();
        _toSuffix.TextChanged += (_, _) => Notify();
        _ccPrefix.TextChanged += (_, _) => Notify();
        _ccSuffix.TextChanged += (_, _) => Notify();
        _subjectPrefix.TextChanged += (_, _) => Notify();
        _subjectSuffix.TextChanged += (_, _) => Notify();
        _includeBody.IsCheckedChanged += (_, _) => Notify();
        _enableFailSafe.IsCheckedChanged += (_, _) => { SyncEnabled(); Notify(); };
        _failSafeOperator.SelectionChanged += (_, _) => Notify();
        _notifyEmail.IsCheckedChanged += (_, _) => Notify();
        _notifyPager.IsCheckedChanged += (_, _) => Notify();
        _replaceTokens.IsCheckedChanged += (_, _) => Notify();
        SyncEnabled();
    }

    internal event Action? Changed;

    internal void Load(AgentPropertiesCatalog catalog, AgentPropertiesDefinition props)
    {
        _syncing = true;
        _enableMail.IsChecked = props.EnableMailProfile;
        _mailSystem.Text = string.IsNullOrWhiteSpace(props.MailSystem) ? AgentProperties.DatabaseMailSystem : props.MailSystem;

        _mailProfile.Items.Clear();
        var profiles = catalog.MailProfiles.ToList();
        if (!string.IsNullOrWhiteSpace(props.MailProfile) && !profiles.Contains(props.MailProfile, StringComparer.OrdinalIgnoreCase))
            profiles.Insert(0, props.MailProfile);
        foreach (var profile in profiles)
            _mailProfile.Items.Add(profile);
        _mailProfile.SelectedItem = profiles.FirstOrDefault(p => string.Equals(p, props.MailProfile, StringComparison.OrdinalIgnoreCase));

        _toPrefix.Text = props.PagerToPrefix;
        _toSuffix.Text = props.PagerToSuffix;
        _ccPrefix.Text = props.PagerCcPrefix;
        _ccSuffix.Text = props.PagerCcSuffix;
        _subjectPrefix.Text = props.PagerSubjectPrefix;
        _subjectSuffix.Text = props.PagerSubjectSuffix;
        _includeBody.IsChecked = props.IncludeBodyInEmail;

        _enableFailSafe.IsChecked = props.EnableFailSafeOperator;
        _failSafeOperator.Items.Clear();
        var operators = catalog.Operators.ToList();
        if (!string.IsNullOrWhiteSpace(props.FailSafeOperator) && !operators.Contains(props.FailSafeOperator, StringComparer.OrdinalIgnoreCase))
            operators.Insert(0, props.FailSafeOperator);
        foreach (var op in operators)
            _failSafeOperator.Items.Add(op);
        _failSafeOperator.SelectedItem = operators.FirstOrDefault(o => string.Equals(o, props.FailSafeOperator, StringComparison.OrdinalIgnoreCase));

        _notifyEmail.IsChecked = props.FailSafeNotifyEmail;
        _notifyPager.IsChecked = props.FailSafeNotifyPager;
        _replaceTokens.IsChecked = props.ReplaceTokensForAlerts;
        SyncEnabled();
        _syncing = false;
    }

    internal AgentPropertiesDefinition Apply(AgentPropertiesDefinition props) => props with
    {
        EnableMailProfile = _enableMail.IsChecked == true,
        MailSystem = _mailSystem.Text ?? AgentProperties.DatabaseMailSystem,
        MailProfile = _mailProfile.SelectedItem as string ?? string.Empty,
        PagerToPrefix = _toPrefix.Text ?? string.Empty,
        PagerToSuffix = _toSuffix.Text ?? string.Empty,
        PagerCcPrefix = _ccPrefix.Text ?? string.Empty,
        PagerCcSuffix = _ccSuffix.Text ?? string.Empty,
        PagerSubjectPrefix = _subjectPrefix.Text ?? string.Empty,
        PagerSubjectSuffix = _subjectSuffix.Text ?? string.Empty,
        IncludeBodyInEmail = _includeBody.IsChecked == true,
        EnableFailSafeOperator = _enableFailSafe.IsChecked == true,
        FailSafeOperator = _failSafeOperator.SelectedItem as string ?? string.Empty,
        FailSafeNotifyEmail = _notifyEmail.IsChecked == true,
        FailSafeNotifyPager = _notifyPager.IsChecked == true,
        ReplaceTokensForAlerts = _replaceTokens.IsChecked == true
    };

    private static void AddPagerRow(Grid grid, Localizer language, int row, string labelKey, TextBox prefix, TextBox suffix)
    {
        var label = LoginDialog.Label(language, labelKey);
        Grid.SetRow(label, row);
        grid.Children.Add(label);
        Grid.SetRow(prefix, row);
        Grid.SetColumn(prefix, 1);
        AutomationProperties.SetName(prefix, $"{language[labelKey]} {language["AgentPropertiesPagerPrefix"]}");
        grid.Children.Add(prefix);
        Grid.SetRow(suffix, row);
        Grid.SetColumn(suffix, 2);
        AutomationProperties.SetName(suffix, $"{language[labelKey]} {language["AgentPropertiesPagerSuffix"]}");
        grid.Children.Add(suffix);
    }

    private void SyncEnabled()
    {
        var mail = _enableMail.IsChecked == true;
        _mailSystem.IsEnabled = mail;
        _mailProfile.IsEnabled = mail;
        var failSafe = _enableFailSafe.IsChecked == true;
        _failSafeOperator.IsEnabled = failSafe;
        _notifyEmail.IsEnabled = failSafe;
        _notifyPager.IsEnabled = failSafe;
    }

    private void Notify()
    {
        if (!_syncing)
            Changed?.Invoke();
    }
}

/// <summary>Job System page: Shutdown time-out interval (seconds). Non-administrator proxy account is omitted on Linux (P2-013 §4, §10).</summary>
internal sealed class AgentPropertiesJobSystemPage : ScrollViewer
{
    private readonly NumericUpDown _shutdownTimeout = AgentPropertiesDialog.IntBox(
        "AgentPropertiesShutdownTimeout", 5, 600, AgentProperties.DefaultShutdownTimeoutSeconds);
    private bool _syncing;

    internal AgentPropertiesJobSystemPage(Localizer language)
    {
        Name = "AgentPropertiesJobSystemPage";
        Content = new StackPanel
        {
            Margin = new Thickness(12),
            Spacing = 6,
            Children =
            {
                AgentPropertiesDialog.FieldRow(language, "AgentPropertiesShutdownTimeout", _shutdownTimeout, 240)
            }
        };
        _shutdownTimeout.ValueChanged += (_, _) => Notify();
    }

    internal event Action? Changed;

    internal void Load(AgentPropertiesDefinition props)
    {
        _syncing = true;
        _shutdownTimeout.Value = props.ShutdownTimeoutSeconds;
        _syncing = false;
    }

    internal AgentPropertiesDefinition Apply(AgentPropertiesDefinition props) => props with
    {
        ShutdownTimeoutSeconds = (int)(_shutdownTimeout.Value ?? AgentProperties.DefaultShutdownTimeoutSeconds)
    };

    private void Notify()
    {
        if (!_syncing)
            Changed?.Invoke();
    }
}

/// <summary>Connection page: Alias local host server and Windows vs SQL Server Authentication (P2-013 §4).</summary>
internal sealed class AgentPropertiesConnectionPage : ScrollViewer
{
    private readonly TextBox _alias = new() { Name = "AgentPropertiesLocalHostAlias", MaxLength = 128 };
    private readonly RadioButton _windowsAuth;
    private readonly RadioButton _sqlAuth;
    private readonly TextBox _login = new() { Name = "AgentPropertiesSqlLogin", MaxLength = 128 };
    private readonly TextBox _password = new() { Name = "AgentPropertiesSqlPassword", PasswordChar = '•', MaxLength = 128 };
    private bool _syncing;

    internal AgentPropertiesConnectionPage(Localizer language)
    {
        Name = "AgentPropertiesConnectionPage";
        _windowsAuth = AgentPropertiesDialog.BoundRadio(language, "AgentPropertiesWindowsAuth", "AgentPropertiesUseWindowsAuth", "AgentConnectionAuth");
        _sqlAuth = AgentPropertiesDialog.BoundRadio(language, "AgentPropertiesSqlAuth", "AgentPropertiesUseSqlAuth", "AgentConnectionAuth");

        Content = new StackPanel
        {
            Margin = new Thickness(12),
            Spacing = 6,
            Children =
            {
                AgentPropertiesDialog.FieldRow(language, "AgentPropertiesLocalHostAlias", _alias, 180),
                AgentPropertiesDialog.SectionHeading(language, "AgentPropertiesAuthSection"),
                _windowsAuth,
                _sqlAuth,
                AgentPropertiesDialog.FieldRow(language, "AgentPropertiesSqlLogin", _login, 180),
                AgentPropertiesDialog.FieldRow(language, "AgentPropertiesSqlPassword", _password, 180)
            }
        };

        _alias.TextChanged += (_, _) => Notify();
        _windowsAuth.IsCheckedChanged += (_, _) => { SyncEnabled(); Notify(); };
        _sqlAuth.IsCheckedChanged += (_, _) => { SyncEnabled(); Notify(); };
        _login.TextChanged += (_, _) => Notify();
        _password.TextChanged += (_, _) => Notify();
        SyncEnabled();
    }

    internal event Action? Changed;

    internal void Load(AgentPropertiesDefinition props)
    {
        _syncing = true;
        _alias.Text = props.LocalHostServerAlias;
        _sqlAuth.IsChecked = props.UseSqlServerAuthentication;
        _windowsAuth.IsChecked = !props.UseSqlServerAuthentication;
        _login.Text = props.SqlLogin;
        _password.Text = string.Empty;
        SyncEnabled();
        _syncing = false;
    }

    internal AgentPropertiesDefinition Apply(AgentPropertiesDefinition props) => props with
    {
        LocalHostServerAlias = _alias.Text ?? string.Empty,
        UseSqlServerAuthentication = _sqlAuth.IsChecked == true,
        SqlLogin = _login.Text ?? string.Empty,
        SqlPassword = _password.Text ?? string.Empty
    };

    private void SyncEnabled()
    {
        var sql = _sqlAuth.IsChecked == true;
        _login.IsEnabled = sql;
        _password.IsEnabled = sql;
    }

    private void Notify()
    {
        if (!_syncing)
            Changed?.Invoke();
    }
}

/// <summary>History page: Job history log size limits and one-time purge (P2-013 §4).</summary>
internal sealed class AgentPropertiesHistoryPage : ScrollViewer
{
    private readonly CheckBox _limitSize;
    private readonly NumericUpDown _maxRows = AgentPropertiesDialog.IntBox("AgentPropertiesMaxHistoryRows", 1, 999999, AgentProperties.DefaultMaxJobHistoryLogRows);
    private readonly NumericUpDown _maxPerJob = AgentPropertiesDialog.IntBox("AgentPropertiesMaxHistoryRowsPerJob", 1, 999999, AgentProperties.DefaultMaxJobHistoryRowsPerJob);
    private readonly CheckBox _removeHistory;
    private readonly NumericUpDown _olderThan = AgentPropertiesDialog.IntBox("AgentPropertiesRemoveHistoryCount", 1, 9999, AgentProperties.DefaultRemoveHistoryOlderThan);
    private readonly ComboBox _unit = new() { Name = "AgentPropertiesRemoveHistoryUnit", Width = 120 };
    private bool _syncing;

    internal AgentPropertiesHistoryPage(Localizer language)
    {
        Name = "AgentPropertiesHistoryPage";
        _limitSize = AgentPropertiesDialog.BoundCheckBox(language, "AgentPropertiesLimitHistorySize", "AgentPropertiesLimitHistorySize");
        _removeHistory = AgentPropertiesDialog.BoundCheckBox(language, "AgentPropertiesRemoveHistory", "AgentPropertiesRemoveAgentHistory");

        _unit.Items.Add(new ComboBoxItem { Content = language["AgentPropertiesHistoryUnitDays"], Tag = AgentHistoryRetentionUnit.Days });
        _unit.Items.Add(new ComboBoxItem { Content = language["AgentPropertiesHistoryUnitWeeks"], Tag = AgentHistoryRetentionUnit.Weeks });
        _unit.Items.Add(new ComboBoxItem { Content = language["AgentPropertiesHistoryUnitMonths"], Tag = AgentHistoryRetentionUnit.Months });
        _unit.SelectedIndex = 1;
        AutomationProperties.SetName(_unit, language["AgentPropertiesRemoveHistoryOlderThan"]);

        var purgeControl = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 8,
            Children = { _olderThan, _unit }
        };

        Content = new StackPanel
        {
            Margin = new Thickness(12),
            Spacing = 6,
            Children =
            {
                _limitSize,
                AgentPropertiesDialog.FieldRow(language, "AgentPropertiesMaxHistoryRows", _maxRows, 250),
                AgentPropertiesDialog.FieldRow(language, "AgentPropertiesMaxHistoryRowsPerJob", _maxPerJob, 250),
                _removeHistory,
                AgentPropertiesDialog.FieldRow(language, "AgentPropertiesRemoveHistoryOlderThan", purgeControl, 250)
            }
        };

        _limitSize.IsCheckedChanged += (_, _) => { SyncEnabled(); Notify(); };
        _maxRows.ValueChanged += (_, _) => Notify();
        _maxPerJob.ValueChanged += (_, _) => Notify();
        _removeHistory.IsCheckedChanged += (_, _) => { SyncEnabled(); Notify(); };
        _olderThan.ValueChanged += (_, _) => Notify();
        _unit.SelectionChanged += (_, _) => Notify();
        SyncEnabled();
    }

    internal event Action? Changed;

    internal void Load(AgentPropertiesDefinition props)
    {
        _syncing = true;
        _limitSize.IsChecked = props.LimitJobHistoryLogSize;
        _maxRows.Value = props.MaxJobHistoryLogRows;
        _maxPerJob.Value = props.MaxJobHistoryRowsPerJob;
        _removeHistory.IsChecked = props.RemoveAgentHistory;
        _olderThan.Value = props.RemoveHistoryOlderThan;
        _unit.SelectedItem = _unit.Items.OfType<ComboBoxItem>().FirstOrDefault(i => Equals(i.Tag, props.RemoveHistoryUnit)) ?? _unit.Items[1];
        SyncEnabled();
        _syncing = false;
    }

    internal AgentPropertiesDefinition Apply(AgentPropertiesDefinition props) => props with
    {
        LimitJobHistoryLogSize = _limitSize.IsChecked == true,
        MaxJobHistoryLogRows = (int)(_maxRows.Value ?? AgentProperties.DefaultMaxJobHistoryLogRows),
        MaxJobHistoryRowsPerJob = (int)(_maxPerJob.Value ?? AgentProperties.DefaultMaxJobHistoryRowsPerJob),
        RemoveAgentHistory = _removeHistory.IsChecked == true,
        RemoveHistoryOlderThan = (int)(_olderThan.Value ?? AgentProperties.DefaultRemoveHistoryOlderThan),
        RemoveHistoryUnit = (_unit.SelectedItem as ComboBoxItem)?.Tag as AgentHistoryRetentionUnit? ?? AgentHistoryRetentionUnit.Weeks
    };

    private void SyncEnabled()
    {
        var limit = _limitSize.IsChecked == true;
        _maxRows.IsEnabled = limit;
        _maxPerJob.IsEnabled = limit;
        var purge = _removeHistory.IsChecked == true;
        _olderThan.IsEnabled = purge;
        _unit.IsEnabled = purge;
    }

    private void Notify()
    {
        if (!_syncing)
            Changed?.Invoke();
    }
}

/// <summary>Configure SQL Server Agent Error Logs page (P2-013 §6, §13): file path, OEM flag and Errors/Warnings/Information levels.</summary>
internal sealed class AgentErrorLogConfigPage : ScrollViewer
{
    private readonly TextBox _filePath = new() { Name = "AgentErrorLogConfigFile", MaxLength = 255 };
    private readonly CheckBox _writeOem;
    private readonly CheckBox _errors;
    private readonly CheckBox _warnings;
    private readonly CheckBox _information;
    private bool _syncing;

    internal AgentErrorLogConfigPage(Localizer language)
    {
        Name = "AgentErrorLogConfigPage";
        _writeOem = AgentPropertiesDialog.BoundCheckBox(language, "AgentErrorLogConfigWriteOem", "AgentPropertiesWriteOemFile");
        _errors = AgentPropertiesDialog.BoundCheckBox(language, "AgentErrorLogConfigErrors", "AgentErrorLogConfigLevelErrors");
        _warnings = AgentPropertiesDialog.BoundCheckBox(language, "AgentErrorLogConfigWarnings", "AgentErrorLogConfigLevelWarnings");
        _information = AgentPropertiesDialog.BoundCheckBox(language, "AgentErrorLogConfigInformation", "AgentErrorLogConfigLevelInformation");

        Content = new StackPanel
        {
            Margin = new Thickness(12),
            Spacing = 6,
            Children =
            {
                AgentPropertiesDialog.FieldRow(language, "AgentErrorLogConfigFileLocation", _filePath, 180),
                _writeOem,
                AgentPropertiesDialog.SectionHeading(language, "AgentErrorLogConfigLoggingLevel"),
                _errors,
                _warnings,
                _information
            }
        };

        _filePath.TextChanged += (_, _) => Notify();
        _writeOem.IsCheckedChanged += (_, _) => Notify();
        _errors.IsCheckedChanged += (_, _) => Notify();
        _warnings.IsCheckedChanged += (_, _) => Notify();
        _information.IsCheckedChanged += (_, _) => Notify();
    }

    internal event Action? Changed;

    internal void Load(AgentPropertiesDefinition props)
    {
        _syncing = true;
        _filePath.Text = props.ErrorLogFile;
        _writeOem.IsChecked = props.WriteOemErrorLog;
        _errors.IsChecked = (props.ErrorLoggingLevel & AgentProperties.ErrorLogLevelErrors) != 0;
        _warnings.IsChecked = (props.ErrorLoggingLevel & AgentProperties.ErrorLogLevelWarnings) != 0;
        _information.IsChecked = (props.ErrorLoggingLevel & AgentProperties.ErrorLogLevelInformation) != 0;
        _syncing = false;
    }

    internal AgentPropertiesDefinition Apply(AgentPropertiesDefinition props)
    {
        var level = (_errors.IsChecked == true ? AgentProperties.ErrorLogLevelErrors : 0)
            | (_warnings.IsChecked == true ? AgentProperties.ErrorLogLevelWarnings : 0)
            | (_information.IsChecked == true ? AgentProperties.ErrorLogLevelInformation : 0);
        return props with
        {
            ErrorLogFile = _filePath.Text ?? string.Empty,
            WriteOemErrorLog = _writeOem.IsChecked == true,
            ErrorLoggingLevel = level
        };
    }

    internal void FocusFirst() => _filePath.Focus();

    private void Notify()
    {
        if (!_syncing)
            Changed?.Invoke();
    }
}
