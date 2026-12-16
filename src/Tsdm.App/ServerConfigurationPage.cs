using System.Globalization;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Markup.Xaml.MarkupExtensions;
using Avalonia.Media;
using Tsdm.Core;

namespace Tsdm.App;

/// <summary>
/// Editable Server Properties page backed by <c>sys.configurations</c> (DLG-003 §4, §7): Memory,
/// Security, Connections, Database Settings or Advanced. All but Security end with the
/// Configured values / Running values radios.
/// </summary>
internal sealed partial class ServerConfigurationPage : Grid
{
    /// <summary>Resource keys for the default connection options, by <c>user options</c> bit (DLG-003 §5).</summary>
    private static readonly IReadOnlyDictionary<int, string> UserOptionKeys = new Dictionary<int, string>
    {
        [1] = "ServerPropertiesUserOptionDisableDeferredConstraintChecking",
        [2] = "ServerPropertiesUserOptionImplicitTransactions",
        [4] = "ServerPropertiesUserOptionCursorCloseOnCommit",
        [8] = "ServerPropertiesUserOptionAnsiWarnings",
        [16] = "ServerPropertiesUserOptionAnsiPadding",
        [32] = "ServerPropertiesUserOptionAnsiNulls",
        [64] = "ServerPropertiesUserOptionArithmeticAbort",
        [128] = "ServerPropertiesUserOptionArithmeticIgnore",
        [256] = "ServerPropertiesUserOptionQuotedIdentifier",
        [512] = "ServerPropertiesUserOptionNoCount",
        [1024] = "ServerPropertiesUserOptionAnsiNullDefaultOn",
        [2048] = "ServerPropertiesUserOptionAnsiNullDefaultOff",
        [4096] = "ServerPropertiesUserOptionConcatNullYieldsNull",
        [8192] = "ServerPropertiesUserOptionNumericRoundAbort",
        [16384] = "ServerPropertiesUserOptionXactAbort"
    };

    private readonly Localizer _language;
    private readonly ServerConfigurationModel _model;
    private readonly IReadOnlyList<string> _optionNames;
    private readonly bool _validatesLocations;
    private readonly ScrollViewer _scroller;
    private Func<string?>? _validate;
    private readonly StackPanel _body = new() { Spacing = 6 };
    private readonly List<Action> _sync = [];
    private readonly RadioButton _configured;
    private readonly RadioButton _running;
    private Control? _firstEditor;
    private bool _syncing;

    private ServerConfigurationPage(Localizer language, ServerConfigurationModel model, string name,
        IReadOnlyList<string> optionNames, bool validatesLocations = false, bool showsValueMode = true)
    {
        _language = language;
        _model = model;
        _optionNames = optionNames;
        _validatesLocations = validatesLocations;
        Name = name;
        RowDefinitions = new RowDefinitions("*,Auto");
        RowSpacing = 8;

        _scroller = new ScrollViewer
        {
            HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled,
            Content = _body
        };
        Children.Add(_scroller);

        _configured = Radio("ServerConfigurationConfigured", "ServerPropertiesConfiguredValues");
        _configured.IsChecked = true;
        _running = Radio("ServerConfigurationRunning", "ServerPropertiesRunningValues");
        _configured.IsCheckedChanged += (_, _) => Refresh();
        var radios = new StackPanel
        {
            Name = "ServerConfigurationValueMode",
            Orientation = Orientation.Horizontal,
            Spacing = 16,
            Children = { _configured, _running },
            IsVisible = showsValueMode
        };
        SetRow(radios, 1);
        Children.Add(radios);

        RadioButton Radio(string controlName, string key)
        {
            var radio = new RadioButton { Name = controlName, GroupName = name + "ValueMode" };
            radio.Bind(ContentControl.ContentProperty, LocExtension.Bind(language, key));
            return radio;
        }
    }

    /// <summary>Runs an interactive page command (the server folder picker) on the dialog's session.</summary>
    public Func<Func<IServerPropertiesSession, CancellationToken, Task>, Task>? RunPageAction { get; set; }

    public string Server { get; set; } = string.Empty;

    public bool ShowsRunningValues
    {
        // Read from the Configured radio: it raises the change event, and the group may not have
        // unchecked the other radio yet when it does.
        get => _configured.IsChecked != true;
        set
        {
            _running.IsChecked = value;
            _configured.IsChecked = !value;
        }
    }

    public static ServerConfigurationPage CreateMemory(Localizer language, ServerConfigurationModel model)
    {
        var page = new ServerConfigurationPage(language, model, "ServerPropertiesMemoryPage",
            ServerConfigurationNames.MemoryPage);
        var server = page.Group("ServerPropertiesMemoryServerGroup");
        page.AddNumber(server, "ServerMemoryMinimum", "ServerPropertiesMemoryMinimum", ServerConfigurationNames.MinServerMemory);
        page.AddNumber(server, "ServerMemoryMaximum", "ServerPropertiesMemoryMaximum", ServerConfigurationNames.MaxServerMemory);
        var other = page.Group("ServerPropertiesMemoryOtherGroup");
        page.AddNumber(other, "ServerMemoryIndexCreation", "ServerPropertiesMemoryIndexCreation",
            ServerConfigurationNames.IndexCreateMemory, ServerConfigurationModel.NormalizeIndexCreateMemory);
        page.AddNumber(other, "ServerMemoryPerQuery", "ServerPropertiesMemoryMinimumPerQuery",
            ServerConfigurationNames.MinMemoryPerQuery);
        return page;
    }

    public static ServerConfigurationPage CreateConnections(Localizer language, ServerConfigurationModel model)
    {
        var page = new ServerConfigurationPage(language, model, "ServerPropertiesConnectionsPage",
            ServerConfigurationNames.ConnectionsPage);
        var connections = page.Group("ServerPropertiesConnectionsGroup");
        page.AddNumber(connections, "ServerMaxConnections", "ServerPropertiesMaxConnections",
            ServerConfigurationNames.UserConnections);
        page.AddQueryGovernor(connections);
        connections.Children.Add(page.Label("ServerPropertiesDefaultConnectionOptions"));
        page.AddUserOptions(connections);
        var remote = page.Group("ServerPropertiesRemoteGroup");
        page.AddCheck(remote, "ServerAllowRemote", "ServerPropertiesAllowRemote", ServerConfigurationNames.RemoteAccess);
        page.AddNumber(remote, "ServerRemoteQueryTimeout", "ServerPropertiesRemoteQueryTimeout",
            ServerConfigurationNames.RemoteQueryTimeout);
        page.AddCheck(remote, "ServerRemoteProcTrans", "ServerPropertiesRemoteProcTrans", ServerConfigurationNames.RemoteProcTrans);
        return page;
    }

    public static ServerConfigurationPage CreateDatabaseSettings(Localizer language, ServerConfigurationModel model)
    {
        var page = new ServerConfigurationPage(language, model, "ServerPropertiesDatabaseSettingsPage",
            ServerConfigurationNames.DatabaseSettingsPage, validatesLocations: true);
        page.AddNumber(page._body, "ServerFillFactor", "ServerPropertiesFillFactor", ServerConfigurationNames.FillFactor);
        var backup = page.Group("ServerPropertiesBackupGroup");
        page.AddNumber(backup, "ServerMediaRetention", "ServerPropertiesMediaRetention", ServerConfigurationNames.MediaRetention);
        var checks = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 24 };
        page.AddCheck(checks, "ServerCompressBackup", "ServerPropertiesCompressBackup", ServerConfigurationNames.BackupCompressionDefault);
        page.AddCheck(checks, "ServerBackupChecksum", "ServerPropertiesBackupChecksum", ServerConfigurationNames.BackupChecksumDefault);
        backup.Children.Add(checks);
        var recovery = page.Group("ServerPropertiesRecoveryGroup");
        page.AddNumber(recovery, "ServerRecoveryInterval", "ServerPropertiesRecoveryInterval", ServerConfigurationNames.RecoveryInterval);
        var locations = page.Group("ServerPropertiesLocationsGroup");
        page.AddLocation(locations, "ServerLocationData", "ServerPropertiesLocationData", "ServerPropertiesBrowseData",
            ServerDefaultLocationKind.Data);
        page.AddLocation(locations, "ServerLocationLog", "ServerPropertiesLocationLog", "ServerPropertiesBrowseLog",
            ServerDefaultLocationKind.Log);
        page.AddLocation(locations, "ServerLocationBackup", "ServerPropertiesLocationBackup", "ServerPropertiesBrowseBackup",
            ServerDefaultLocationKind.Backup);
        return page;
    }

    public static ServerConfigurationPage CreateSecurity(Localizer language, ServerConfigurationModel model)
    {
        // DLG-003 §4 Security: no Configured / Running values radios (D-SRVPROPS).
        var page = new ServerConfigurationPage(language, model, "ServerPropertiesSecurityPage",
            ServerConfigurationNames.SecurityPage, showsValueMode: false);
        page._validate = () => model.ValidateSecurity(key => language[key]) ??
            model.Validate(ServerConfigurationNames.SecurityPage, key => language[key]);

        var authentication = page.Group("ServerPropertiesAuthenticationGroup");
        page.AddChoice(authentication, "ServerAuthenticationMode", "ServerPropertiesAuthenticationGroup",
            [
                ("ServerAuthenticationWindows", "ServerPropertiesAuthenticationWindows", ServerAuthenticationMode.Windows),
                ("ServerAuthenticationMixed", "ServerPropertiesAuthenticationMixed", ServerAuthenticationMode.Mixed)
            ],
            () => model.AuthenticationMode, value => model.AuthenticationMode = value);

        var auditing = page.Group("ServerPropertiesLoginAuditingGroup");
        page.AddChoice(auditing, "ServerLoginAuditing", "ServerPropertiesLoginAuditingGroup",
            [
                ("ServerLoginAuditingNone", "ServerPropertiesLoginAuditingNone", ServerLoginAuditing.None),
                ("ServerLoginAuditingFailed", "ServerPropertiesLoginAuditingFailed", ServerLoginAuditing.FailedOnly),
                ("ServerLoginAuditingSuccessful", "ServerPropertiesLoginAuditingSuccessful", ServerLoginAuditing.SuccessfulOnly),
                ("ServerLoginAuditingBoth", "ServerPropertiesLoginAuditingBoth", ServerLoginAuditing.Both)
            ],
            () => model.LoginAuditing, value => model.LoginAuditing = value);

        var proxy = page.Group("ServerPropertiesProxyGroup");
        page.AddProxy(proxy);

        var options = page.Group("ServerPropertiesSecurityOptionsGroup");
        page.AddCheck(options, "ServerCommonCriteria", "ServerPropertiesCommonCriteria", ServerConfigurationNames.CommonCriteriaCompliance);
        page.AddCheck(options, "ServerC2Audit", "ServerPropertiesC2Audit", ServerConfigurationNames.C2AuditMode);
        page.AddCheck(options, "ServerCrossDbOwnershipChaining", "ServerPropertiesCrossDbOwnershipChaining",
            ServerConfigurationNames.CrossDbOwnershipChaining);
        return page;
    }

    public static ServerConfigurationPage CreateAdvanced(Localizer language, ServerConfigurationModel model, SettingsStore? settings = null)
    {
        var page = new ServerConfigurationPage(language, model, "ServerPropertiesAdvancedPage", ServerConfigurationNames.AdvancedPage);
        var advanced = new ServerAdvancedGridModel(model);
        var grid = new PropertyGrid(language, settings, settingsScope: "serverPropertiesAdvanced")
        {
            Name = "ServerPropertiesAdvancedGrid",
            CommitTextOnLostFocus = true
        };
        grid.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "ServerPropertiesPageAdvanced"));
        page.Children.Remove(page._scroller);
        page.Children.Insert(0, grid);
        page._validate = () => advanced.Validate(key => language[key]);
        page._firstEditor = grid;
        page._sync.Add(() =>
        {
            page.AdvancedEntries = advanced.Build(key => language[key], page.ShowsRunningValues);
            grid.SetProperties(page.AdvancedEntries);
        });
        return page;
    }

    /// <summary>Rows currently shown on the Advanced page; empty for other pages.</summary>
    public IReadOnlyList<PropertyGridEntry> AdvancedEntries { get; private set; } = [];

    public string? Validate() =>
        _validate?.Invoke() ?? _model.Validate(_optionNames, key => _language[key], _validatesLocations);

    public void FocusInvalidControl()
    {
        ShowsRunningValues = false;
        if (_firstEditor is PropertyGrid grid)
            grid.FocusRows();
        else
            _firstEditor?.Focus();
    }

    /// <summary>Shows configured (pending) or running values; running values are read-only (DLG-003 §7.2).</summary>
    public void Refresh()
    {
        _syncing = true;
        try
        {
            foreach (var sync in _sync)
                sync();
        }
        finally
        {
            _syncing = false;
        }
    }

    private StackPanel Group(string headerKey)
    {
        var header = Label(headerKey);
        header.FontWeight = FontWeight.SemiBold;
        header.Margin = new Thickness(0, 6, 0, 0);
        _body.Children.Add(header);
        var group = new StackPanel { Spacing = 6, Margin = new Thickness(12, 0, 0, 0) };
        _body.Children.Add(group);
        return group;
    }

    private TextBlock Label(string key)
    {
        var text = new TextBlock { TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center };
        text.Bind(TextBlock.TextProperty, LocExtension.Bind(_language, key));
        return text;
    }

    private void Register(Control editor, Func<bool>? isAvailable = null)
    {
        _firstEditor ??= editor;
        _sync.Add(() => editor.IsEnabled = !ShowsRunningValues && (isAvailable?.Invoke() ?? true));
    }

    private NumericUpDown Spin(string name, string labelKey) =>
        Spin(name, LocExtension.Bind(_language, labelKey));

    private static NumericUpDown Spin(string name, Avalonia.Data.BindingBase automationName)
    {
        var spin = new NumericUpDown
        {
            Name = name,
            Minimum = 0,
            Increment = 1,
            FormatString = "0",
            ParsingNumberStyle = NumberStyles.Integer,
            Width = 150,
            HorizontalAlignment = HorizontalAlignment.Right
        };
        spin.Bind(AutomationProperties.NameProperty, automationName);
        return spin;
    }

    private void AddNumber(Panel parent, string name, string labelKey, string option, Func<long, long>? normalize = null)
    {
        var spin = Spin(name, labelKey);
        var row = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), ColumnSpacing = 8 };
        row.Children.Add(Label(labelKey));
        SetColumn(spin, 1);
        row.Children.Add(spin);
        parent.Children.Add(row);

        spin.ValueChanged += (_, _) =>
        {
            if (_syncing || ShowsRunningValues || spin.Value is not { } value)
                return;
            _model.SetValue(option, ToInt64(value));
        };
        spin.LostFocus += (_, _) =>
        {
            if (normalize is null || ShowsRunningValues || spin.Value is not { } value)
                return;
            var normalized = normalize(ToInt64(value));
            if (normalized != ToInt64(value))
                spin.Value = normalized;
        };
        _sync.Add(() => spin.Value = ShowsRunningValues ? _model.GetRunningValue(option) : _model.GetValue(option));
        Register(spin, () => _model.GetOption(option) is not null);
    }

    private void AddCheck(Panel parent, string name, string labelKey, string option)
    {
        var check = new CheckBox { Name = name };
        check.Bind(ContentControl.ContentProperty, LocExtension.Bind(_language, labelKey));
        parent.Children.Add(check);
        check.IsCheckedChanged += (_, _) =>
        {
            if (!_syncing && !ShowsRunningValues)
                _model.SetValue(option, check.IsChecked == true ? 1 : 0);
        };
        _sync.Add(() => check.IsChecked = (ShowsRunningValues ? _model.GetRunningValue(option) : _model.GetValue(option)) != 0);
        Register(check, () => _model.GetOption(option) is not null);
    }

    private void AddQueryGovernor(Panel parent)
    {
        const string option = ServerConfigurationNames.QueryGovernorCostLimit;
        var check = new CheckBox { Name = "ServerQueryGovernor", VerticalAlignment = VerticalAlignment.Center };
        check.Bind(ContentControl.ContentProperty, LocExtension.Bind(_language, "ServerPropertiesQueryGovernor"));
        var spin = Spin("ServerQueryGovernorLimit", "ServerPropertiesQueryGovernorLimit");
        var row = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), ColumnSpacing = 8 };
        row.Children.Add(check);
        SetColumn(spin, 1);
        row.Children.Add(spin);
        parent.Children.Add(row);

        check.IsCheckedChanged += (_, _) =>
        {
            if (_syncing || ShowsRunningValues)
                return;
            spin.IsEnabled = check.IsChecked == true;
            _model.SetValue(option, check.IsChecked == true && spin.Value is { } value ? ToInt64(value) : 0);
        };
        spin.ValueChanged += (_, _) =>
        {
            if (_syncing || ShowsRunningValues || check.IsChecked != true || spin.Value is not { } value)
                return;
            _model.SetValue(option, ToInt64(value));
        };
        _sync.Add(() =>
        {
            var value = ShowsRunningValues ? _model.GetRunningValue(option) : _model.GetValue(option);
            check.IsChecked = value > 0;
            spin.Value = value;
        });
        Register(check, () => _model.GetOption(option) is not null);
        _sync.Add(() => spin.IsEnabled = !ShowsRunningValues && check.IsChecked == true && _model.GetOption(option) is not null);
    }

    private void AddUserOptions(Panel parent)
    {
        var list = new StackPanel { Name = "ServerDefaultConnectionOptions", Spacing = 2, Margin = new Thickness(6) };
        list.Bind(AutomationProperties.NameProperty, LocExtension.Bind(_language, "ServerPropertiesDefaultConnectionOptions"));
        var frame = new Border
        {
            BorderThickness = new Thickness(1),
            MaxHeight = 180,
            Child = new ScrollViewer { Content = list }
        };
        frame.Bind(Border.BorderBrushProperty, new DynamicResourceExtension("BorderBrush"));
        parent.Children.Add(frame);

        foreach (var userOption in ServerConfigurationNames.DefaultConnectionOptions)
        {
            var bit = userOption.Bit;
            var check = new CheckBox { Name = "ServerUserOption" + bit.ToString(CultureInfo.InvariantCulture) };
            check.Bind(ContentControl.ContentProperty, LocExtension.Bind(_language, UserOptionKeys[bit]));
            list.Children.Add(check);
            check.IsCheckedChanged += (_, _) =>
            {
                if (!_syncing && !ShowsRunningValues)
                    _model.SetUserOption(bit, check.IsChecked == true);
            };
            _sync.Add(() => check.IsChecked = _model.GetUserOption(bit, ShowsRunningValues));
            Register(check, () => _model.GetOption(ServerConfigurationNames.UserOptions) is not null);
        }
    }

    private void AddLocation(Panel parent, string name, string labelKey, string browseKey, ServerDefaultLocationKind kind)
    {
        var label = Label(labelKey);
        var box = new TextBox { Name = name, FlowDirection = FlowDirection.LeftToRight };
        box.Bind(AutomationProperties.NameProperty, LocExtension.Bind(_language, labelKey));
        var browse = new Button { Name = name + "Browse", Content = "...", MinWidth = 32 };
        browse.Bind(AutomationProperties.NameProperty, LocExtension.Bind(_language, browseKey));
        var row = new Grid { ColumnDefinitions = new ColumnDefinitions("60,*,Auto"), ColumnSpacing = 8 };
        row.Children.Add(label);
        SetColumn(box, 1);
        row.Children.Add(box);
        SetColumn(browse, 2);
        row.Children.Add(browse);
        parent.Children.Add(row);

        box.TextChanged += (_, _) =>
        {
            if (!_syncing && !ShowsRunningValues)
                _model.SetLocation(kind, box.Text);
        };
        browse.Click += async (_, _) => await BrowseAsync(kind, box);
        _sync.Add(() => box.Text = _model.GetLocation(kind));
        Register(box);
        Register(browse);
    }

    private async Task BrowseAsync(ServerDefaultLocationKind kind, TextBox box)
    {
        if (RunPageAction is not { } run || TopLevel.GetTopLevel(this) is not Window owner)
            return;

        var location = ServerPath.Parse(_model.GetLocation(kind).Trim()) ??
            ServerPath.Parse(_model.GetLocation(ServerDefaultLocationKind.Data).Trim()) ??
            ServerPath.Parse(NewDatabaseDefaults.FallbackPath)!;
        await run(async (session, cancellationToken) =>
        {
            var picker = new ServerPathPicker(_language, Server, location, session.ListDirectoryAsync);
            if (await picker.PickAsync(owner, cancellationToken) is { } path)
                box.Text = path;
        });
    }

    private void AddChoice<T>(Panel parent, string name, string groupKey,
        IReadOnlyList<(string Name, string LabelKey, T Value)> choices, Func<T?> get, Action<T> set) where T : struct, Enum
    {
        var panel = new StackPanel { Name = name, Spacing = 4 };
        panel.Bind(AutomationProperties.NameProperty, LocExtension.Bind(_language, groupKey));
        parent.Children.Add(panel);
        foreach (var (controlName, labelKey, value) in choices)
        {
            var radio = new RadioButton { Name = controlName, GroupName = Name + name };
            radio.Bind(ContentControl.ContentProperty, LocExtension.Bind(_language, labelKey));
            panel.Children.Add(radio);
            radio.IsCheckedChanged += (_, _) =>
            {
                if (!_syncing && radio.IsChecked == true)
                    set(value);
            };
            _sync.Add(() => radio.IsChecked = get() is { } current && EqualityComparer<T>.Default.Equals(current, value));
            Register(radio, () => get() is not null);
        }
    }

    private void AddProxy(Panel parent)
    {
        var enable = new CheckBox { Name = "ServerProxyEnabled" };
        enable.Bind(ContentControl.ContentProperty, LocExtension.Bind(_language, "ServerPropertiesProxyEnable"));
        parent.Children.Add(enable);

        var account = new TextBox { Name = "ServerProxyAccount", MinWidth = 140 };
        account.Bind(AutomationProperties.NameProperty, LocExtension.Bind(_language, "ServerPropertiesProxyAccount"));
        var password = new TextBox { Name = "ServerProxyPassword", PasswordChar = '\u25CF', MinWidth = 120 };
        password.Bind(AutomationProperties.NameProperty, LocExtension.Bind(_language, "ServerPropertiesProxyPassword"));
        var accountLabel = Label("ServerPropertiesProxyAccount");
        var passwordLabel = Label("ServerPropertiesProxyPassword");
        var row = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto,*"),
            ColumnSpacing = 8,
            Margin = new Thickness(20, 0, 0, 0)
        };
        row.Children.Add(accountLabel);
        SetColumn(account, 1);
        row.Children.Add(account);
        SetColumn(passwordLabel, 2);
        row.Children.Add(passwordLabel);
        SetColumn(password, 3);
        row.Children.Add(password);
        parent.Children.Add(row);

        enable.IsCheckedChanged += (_, _) =>
        {
            if (_syncing)
                return;
            _model.ProxyEnabled = enable.IsChecked == true;
            Refresh();
        };
        account.TextChanged += (_, _) =>
        {
            if (!_syncing)
                _model.ProxyAccount = account.Text ?? string.Empty;
        };
        password.TextChanged += (_, _) =>
        {
            if (!_syncing)
                _model.ProxyPassword = password.Text ?? string.Empty;
        };
        _sync.Add(() =>
        {
            enable.IsChecked = _model.ProxyEnabled;
            account.Text = _model.ProxyAccount;
            password.Text = _model.ProxyPassword;
        });
        Register(enable);
        Register(account, () => _model.ProxyEnabled);
        Register(password, () => _model.ProxyEnabled);
    }

    private static long ToInt64(decimal value) =>
        value >= long.MaxValue ? long.MaxValue : value <= long.MinValue ? long.MinValue : (long)decimal.Truncate(value);
}
