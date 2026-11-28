using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Markup.Xaml.MarkupExtensions;
using Avalonia.Media;
using Avalonia.Threading;
using Tsdm.Core;

namespace Tsdm.App;

/// <summary>Builds the Login - New / Login Properties task dialog (DLG-007) on top of <see cref="TaskDialogWindow{TSession}"/>.</summary>
internal static class LoginDialog
{
    private static readonly Uri CreateLoginHelpUri =
        new("https://learn.microsoft.com/sql/relational-databases/security/authentication-access/create-a-login");

    private static readonly Uri SecurablesHelpUri =
        new("https://learn.microsoft.com/sql/relational-databases/security/permissions-or-securables-page");

    /// <summary>Creates the dialog; <paramref name="loginName"/> null opens <c>Login - New</c>.</summary>
    public static TaskDialogWindow<ILoginSession> Create(
        Localizer language,
        string server,
        string login,
        string? loginName,
        Func<CancellationToken, Task<TaskDialogSession<ILoginSession>>> openSession,
        Action<string>? onApplied = null)
    {
        var model = new LoginModel();
        var generalPage = new LoginGeneralPage(language, model);
        var rolesPage = new LoginServerRolesPage(language, model);
        var mappingPage = new LoginUserMappingPage(language, model);
        var statusPage = new LoginStatusPage(language, model);
        var catalogLoaded = false;

        async Task EnsureLoadedAsync(ILoginSession session, CancellationToken token)
        {
            if (catalogLoaded)
                return;
            var catalog = await session.LoadCatalogAsync(token);
            model.ApplyCatalog(catalog);
            if (loginName is not null)
            {
                var snapshot = await session.LoadLoginAsync(loginName, token)
                    ?? throw new InvalidOperationException(language.Format("LoginNotFound", loginName));
                model.LoadExisting(snapshot);
            }
            catalogLoaded = true;
            generalPage.SyncFromModel();
            rolesPage.Rebuild();
            mappingPage.Rebuild();
            statusPage.SyncFromModel();
        }

        TaskDialogWindow<ILoginSession>? window = null;
        var workflow = new TaskDialogWorkflow<ILoginSession>(
            open: openSession,
            apply: async (session, progress, cancellationToken) =>
            {
                var statements = model.BuildStatements();
                progress.Report(10);
                await session.ApplyAsync(statements, cancellationToken);
                progress.Report(100);
            },
            hasChanges: () => catalogLoaded && model.HasChanges,
            refresh: () => onApplied?.Invoke(model.LoginName.Trim()),
            script: (_, cancellationToken) =>
            {
                cancellationToken.ThrowIfCancellationRequested();
                return Task.FromResult<string?>(model.BuildScript(language["LoginScriptPasswordWarning"]));
            });

        var pages = new TaskDialogPage<ILoginSession>[]
        {
            new(
                Title: language["LoginPageGeneral"],
                Content: generalPage,
                Load: async (session, token) =>
                {
                    await EnsureLoadedAsync(session, token);
                    generalPage.FocusFirst();
                },
                Validate: () => generalPage.Validate(),
                FocusInvalid: () => generalPage.FocusInvalidControl(),
                HelpUri: CreateLoginHelpUri),
            new(
                Title: language["LoginPageServerRoles"],
                Content: rolesPage,
                Load: EnsureLoadedAsync,
                HelpUri: CreateLoginHelpUri),
            new(
                Title: language["LoginPageUserMapping"],
                Content: mappingPage,
                Load: EnsureLoadedAsync,
                HelpUri: CreateLoginHelpUri),
            new(
                Title: language["LoginPageSecurables"],
                Content: Placeholder(language, "LoginSecurablesPlaceholder"),
                HelpUri: SecurablesHelpUri),
            new(
                Title: language["LoginPageStatus"],
                Content: statusPage,
                Load: EnsureLoadedAsync,
                HelpUri: CreateLoginHelpUri)
        };

        window = new TaskDialogWindow<ILoginSession>(
            title: loginName is null ? language["LoginNewTitle"] : language.Format("LoginPropertiesTitle", loginName),
            server: server,
            login: login,
            pages: pages,
            workflow: workflow,
            helpUri: CreateLoginHelpUri);
        model.PropertyChanged += (_, _) => window.RefreshActionState();
        return window;
    }

    internal static TextBlock Placeholder(Localizer language, string resourceKey)
    {
        var text = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(4) };
        text.Bind(TextBlock.TextProperty, LocExtension.Bind(language, resourceKey));
        return text;
    }

    internal static TextBlock Label(Localizer language, string resourceKey)
    {
        var label = new TextBlock { VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap };
        label.Bind(TextBlock.TextProperty, LocExtension.Bind(language, resourceKey));
        return label;
    }

    internal static void Named(Localizer language, Control control, string resourceKey) =>
        control.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, resourceKey));

    internal static void Place(Grid grid, Control control, int row, int column, int columnSpan = 1)
    {
        Grid.SetRow(control, row);
        Grid.SetColumn(control, column);
        Grid.SetColumnSpan(control, columnSpan);
        grid.Children.Add(control);
    }
}

/// <summary>General page of the Login dialog (DLG-007 §4, §5, §10).</summary>
internal sealed class LoginGeneralPage : ScrollViewer
{
    private const char PasswordChar = '●';

    private readonly Localizer _language;
    private readonly LoginModel _model;
    private readonly TextBox _nameBox;
    private readonly TextBlock _windowsHint;
    private readonly RadioButton _windowsRadio;
    private readonly RadioButton _sqlRadio;
    private readonly TextBox _passwordBox;
    private readonly TextBox _confirmBox;
    private readonly CheckBox _specifyOldCheck;
    private readonly TextBox _oldPasswordBox;
    private readonly CheckBox _policyCheck;
    private readonly CheckBox _expirationCheck;
    private readonly CheckBox _mustChangeCheck;
    private readonly ComboBox _databaseCombo;
    private readonly ComboBox _languageCombo;
    private LoginValidationErrorKind? _lastError;
    private bool _syncing;

    public LoginGeneralPage(Localizer language, LoginModel model)
    {
        _language = language;
        _model = model;
        Name = "LoginGeneralPage";
        HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled;

        var grid = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("24,Auto,*"),
            RowDefinitions = new RowDefinitions("Auto,Auto,Auto,Auto,Auto,Auto,Auto,Auto,Auto,Auto,Auto,Auto,Auto,Auto"),
            ColumnSpacing = 8,
            RowSpacing = 8,
            Margin = new Thickness(4)
        };

        // DLG-007 §10: no Search... button; Windows principals are typed with a hint.
        _nameBox = new TextBox { Name = "LoginName", MaxLength = LoginModel.MaxLoginNameLength };
        LoginDialog.Named(language, _nameBox, "LoginNameLabel");
        _nameBox.TextChanged += (_, _) => Update(() => _model.LoginName = _nameBox.Text ?? string.Empty);
        LoginDialog.Place(grid, LoginDialog.Label(language, "LoginNameLabel"), 0, 0, 2);
        LoginDialog.Place(grid, _nameBox, 0, 2);

        _windowsHint = LoginDialog.Label(language, "LoginWindowsHint");
        _windowsHint.Name = "LoginWindowsHint";
        _windowsHint.Opacity = 0.75;
        LoginDialog.Place(grid, _windowsHint, 1, 2);

        _windowsRadio = new RadioButton { Name = "LoginWindowsAuthentication", GroupName = "LoginAuthentication" };
        _windowsRadio.Bind(ContentControl.ContentProperty, LocExtension.Bind(language, "LoginWindowsAuthentication"));
        LoginDialog.Named(language, _windowsRadio, "LoginWindowsAuthentication");
        _windowsRadio.IsCheckedChanged += (_, _) =>
        {
            if (_windowsRadio.IsChecked == true)
                Update(() => _model.Authentication = LoginAuthentication.Windows);
        };
        LoginDialog.Place(grid, _windowsRadio, 2, 0, 3);

        _sqlRadio = new RadioButton { Name = "LoginSqlAuthentication", GroupName = "LoginAuthentication" };
        _sqlRadio.Bind(ContentControl.ContentProperty, LocExtension.Bind(language, "LoginSqlAuthentication"));
        LoginDialog.Named(language, _sqlRadio, "LoginSqlAuthentication");
        _sqlRadio.IsCheckedChanged += (_, _) =>
        {
            if (_sqlRadio.IsChecked == true)
                Update(() => _model.Authentication = LoginAuthentication.SqlServer);
        };
        LoginDialog.Place(grid, _sqlRadio, 3, 0, 3);

        _passwordBox = PasswordBox("LoginPassword", "LoginPasswordLabel");
        _passwordBox.TextChanged += (_, _) => Update(() => _model.Password = _passwordBox.Text ?? string.Empty);
        LoginDialog.Place(grid, LoginDialog.Label(language, "LoginPasswordLabel"), 4, 1);
        LoginDialog.Place(grid, _passwordBox, 4, 2);

        _confirmBox = PasswordBox("LoginConfirmPassword", "LoginConfirmPasswordLabel");
        _confirmBox.TextChanged += (_, _) => Update(() => _model.ConfirmPassword = _confirmBox.Text ?? string.Empty);
        LoginDialog.Place(grid, LoginDialog.Label(language, "LoginConfirmPasswordLabel"), 5, 1);
        LoginDialog.Place(grid, _confirmBox, 5, 2);

        _specifyOldCheck = Check("LoginSpecifyOldPassword", "LoginSpecifyOldPassword");
        _specifyOldCheck.IsCheckedChanged += (_, _) => Update(() => _model.SpecifyOldPassword = _specifyOldCheck.IsChecked == true);
        LoginDialog.Place(grid, _specifyOldCheck, 6, 1, 2);

        _oldPasswordBox = PasswordBox("LoginOldPassword", "LoginOldPasswordLabel");
        _oldPasswordBox.TextChanged += (_, _) => Update(() => _model.OldPassword = _oldPasswordBox.Text ?? string.Empty);
        var oldLabel = LoginDialog.Label(language, "LoginOldPasswordLabel");
        oldLabel.Margin = new Thickness(24, 0, 0, 0);
        LoginDialog.Place(grid, oldLabel, 7, 1);
        LoginDialog.Place(grid, _oldPasswordBox, 7, 2);

        _policyCheck = Check("LoginEnforcePolicy", "LoginEnforcePolicy");
        _policyCheck.IsCheckedChanged += (_, _) => Update(() => _model.EnforcePolicy = _policyCheck.IsChecked == true);
        LoginDialog.Place(grid, _policyCheck, 8, 1, 2);

        _expirationCheck = Check("LoginEnforceExpiration", "LoginEnforceExpiration");
        _expirationCheck.IsCheckedChanged += (_, _) => Update(() => _model.EnforceExpiration = _expirationCheck.IsChecked == true);
        LoginDialog.Place(grid, _expirationCheck, 9, 1, 2);

        _mustChangeCheck = Check("LoginMustChange", "LoginMustChange");
        _mustChangeCheck.IsCheckedChanged += (_, _) => Update(() => _model.MustChange = _mustChangeCheck.IsChecked == true);
        LoginDialog.Place(grid, _mustChangeCheck, 10, 1, 2);

        _databaseCombo = new ComboBox { Name = "LoginDefaultDatabase", HorizontalAlignment = HorizontalAlignment.Stretch };
        LoginDialog.Named(language, _databaseCombo, "LoginDefaultDatabaseLabel");
        _databaseCombo.SelectionChanged += (_, _) =>
        {
            if (_databaseCombo.SelectedItem is string database)
                Update(() => _model.DefaultDatabase = database);
        };
        LoginDialog.Place(grid, LoginDialog.Label(language, "LoginDefaultDatabaseLabel"), 12, 0, 2);
        LoginDialog.Place(grid, _databaseCombo, 12, 2);

        _languageCombo = new ComboBox { Name = "LoginDefaultLanguage", HorizontalAlignment = HorizontalAlignment.Stretch };
        LoginDialog.Named(language, _languageCombo, "LoginDefaultLanguageLabel");
        _languageCombo.SelectionChanged += (_, _) =>
        {
            if (_languageCombo.SelectedItem is string selected)
                Update(() => _model.DefaultLanguage = selected);
        };
        LoginDialog.Place(grid, LoginDialog.Label(language, "LoginDefaultLanguageLabel"), 13, 0, 2);
        LoginDialog.Place(grid, _languageCombo, 13, 2);

        Content = grid;
        _model.PropertyChanged += (_, _) => SyncState(includeText: false);
        SyncFromModel();
    }

    public LoginModel Model => _model;

    public void FocusFirst() =>
        Dispatcher.UIThread.Post(() =>
        {
            if (_model.IsLoginNameEditable)
                _nameBox.Focus();
            else
                _databaseCombo.Focus();
        }, DispatcherPriority.Loaded);

    public string? Validate()
    {
        _lastError = _model.Validate();
        return _lastError switch
        {
            null => null,
            LoginValidationErrorKind.EmptyLoginName => _language["LoginValidationEmptyName"],
            LoginValidationErrorKind.LoginNameTooLong => _language.Format("LoginValidationNameTooLong", LoginModel.MaxLoginNameLength),
            LoginValidationErrorKind.PasswordMismatch => _language["LoginValidationPasswordMismatch"],
            LoginValidationErrorKind.EmptyOldPassword => _language["LoginValidationEmptyOldPassword"],
            _ => _language["LoginValidationEmptyName"]
        };
    }

    public void FocusInvalidControl()
    {
        switch (_lastError)
        {
            case LoginValidationErrorKind.PasswordMismatch:
                _confirmBox.Focus();
                _confirmBox.SelectAll();
                break;
            case LoginValidationErrorKind.EmptyOldPassword:
                _oldPasswordBox.Focus();
                break;
            default:
                _nameBox.Focus();
                break;
        }
    }

    /// <summary>Copies all model state, including typed text, into the controls (after loading).</summary>
    public void SyncFromModel() => SyncState(includeText: true);

    /// <summary>Copies model state into the controls without echoing changes back. Text boxes are only
    /// overwritten on load so pending keystrokes are never replaced by a stale model value.</summary>
    private void SyncState(bool includeText)
    {
        if (_syncing)
            return;
        _syncing = true;
        try
        {
            if (includeText)
            {
                SetText(_nameBox, _model.LoginName);
                SetText(_passwordBox, _model.Password);
                SetText(_confirmBox, _model.ConfirmPassword);
                SetText(_oldPasswordBox, _model.OldPassword);
            }
            _nameBox.IsReadOnly = !_model.IsLoginNameEditable;
            _windowsHint.IsVisible = _model.ShowWindowsHint;

            _windowsRadio.IsChecked = _model.Authentication == LoginAuthentication.Windows;
            _sqlRadio.IsChecked = _model.Authentication == LoginAuthentication.SqlServer;
            _windowsRadio.IsEnabled = _model.IsAuthenticationEditable;
            _sqlRadio.IsEnabled = _model.IsAuthenticationEditable;

            _passwordBox.IsEnabled = _model.IsPasswordEnabled;
            _confirmBox.IsEnabled = _model.IsPasswordEnabled;

            _specifyOldCheck.IsChecked = _model.SpecifyOldPassword;
            _specifyOldCheck.IsEnabled = _model.IsSpecifyOldPasswordEnabled;
            _oldPasswordBox.IsEnabled = _model.IsOldPasswordEnabled;

            _policyCheck.IsChecked = _model.EnforcePolicy;
            _policyCheck.IsEnabled = _model.IsEnforcePolicyEnabled;
            _expirationCheck.IsChecked = _model.EnforceExpiration;
            _expirationCheck.IsEnabled = _model.IsEnforceExpirationEnabled;
            _mustChangeCheck.IsChecked = _model.MustChange;
            _mustChangeCheck.IsEnabled = _model.IsMustChangeEnabled;

            if (!ReferenceEquals(_databaseCombo.ItemsSource, _model.Databases))
                _databaseCombo.ItemsSource = _model.Databases;
            _databaseCombo.SelectedItem = _model.Databases.FirstOrDefault(name =>
                string.Equals(name, _model.DefaultDatabase, StringComparison.OrdinalIgnoreCase));

            if (!ReferenceEquals(_languageCombo.ItemsSource, _model.Languages))
                _languageCombo.ItemsSource = _model.Languages;
            _languageCombo.SelectedItem = _model.Languages.FirstOrDefault(name =>
                string.Equals(name, _model.DefaultLanguage, StringComparison.OrdinalIgnoreCase));
        }
        finally
        {
            _syncing = false;
        }
    }

    private void Update(Action apply)
    {
        if (!_syncing)
            apply();
    }

    private static void SetText(TextBox box, string value)
    {
        if (!string.Equals(box.Text ?? string.Empty, value, StringComparison.Ordinal))
            box.Text = value;
    }

    private TextBox PasswordBox(string name, string labelKey)
    {
        var box = new TextBox { Name = name, PasswordChar = PasswordChar };
        LoginDialog.Named(_language, box, labelKey);
        return box;
    }

    private CheckBox Check(string name, string resourceKey)
    {
        var check = new CheckBox { Name = name };
        check.Bind(ContentControl.ContentProperty, LocExtension.Bind(_language, resourceKey));
        LoginDialog.Named(_language, check, resourceKey);
        return check;
    }
}

/// <summary>Server Roles page: manages the login's fixed and user-defined server role memberships (DLG-007 §4, §5).</summary>
internal sealed class LoginServerRolesPage : StackPanel
{
    private readonly LoginModel _model;
    private readonly StackPanel _roles = new() { Name = "LoginServerRolesList", Spacing = 2 };
    private readonly List<(string Role, CheckBox Check)> _checks = [];
    private bool _syncing;

    public LoginServerRolesPage(Localizer language, LoginModel model)
    {
        _model = model;
        Name = "LoginServerRolesPage";
        Spacing = 8;
        Margin = new Thickness(4);
        Children.Add(LoginDialog.Label(language, "LoginServerRolesCaption"));
        Children.Add(LoginDialog.Label(language, "LoginServerRolesLabel"));
        Children.Add(new ScrollViewer { Content = _roles, MaxHeight = 360 });
        _model.PropertyChanged += (_, _) => SyncFromModel();
        Rebuild();
    }

    public void Rebuild()
    {
        _syncing = true;
        try
        {
            _roles.Children.Clear();
            _checks.Clear();
            var roles = _model.AvailableServerRoles.Count > 0
                ? _model.AvailableServerRoles.Concat(_model.ServerRoles).Distinct(StringComparer.OrdinalIgnoreCase)
                : _model.ServerRoles;
            foreach (var role in roles)
            {
                var roleName = role;
                var check = new CheckBox
                {
                    Name = "LoginServerRole",
                    Content = roleName,
                    IsChecked = _model.ServerRoles.Contains(roleName, StringComparer.OrdinalIgnoreCase),
                    IsEnabled = _model.IsServerRoleEditable(roleName)
                };
                AutomationProperties.SetName(check, roleName);
                check.IsCheckedChanged += (_, _) =>
                {
                    if (!_syncing)
                        _model.SetServerRole(roleName, check.IsChecked == true);
                };
                _checks.Add((roleName, check));
                _roles.Children.Add(check);
            }
        }
        finally
        {
            _syncing = false;
        }
    }

    public void SyncFromModel()
    {
        if (_syncing)
            return;
        _syncing = true;
        try
        {
            foreach (var (role, check) in _checks)
            {
                check.IsChecked = _model.ServerRoles.Contains(role, StringComparer.OrdinalIgnoreCase);
                check.IsEnabled = _model.IsServerRoleEditable(role);
            }
        }
        finally
        {
            _syncing = false;
        }
    }
}

/// <summary>User Mapping page: shows the login's database users (DLG-007 §4). Editing is D-18's scope.</summary>
internal sealed class LoginUserMappingPage : Grid
{
    private readonly Localizer _language;
    private readonly LoginModel _model;
    private readonly Grid _rows = new() { Name = "LoginUserMappingGrid", ColumnDefinitions = new ColumnDefinitions("48,*,*,*"), ColumnSpacing = 8, RowSpacing = 4 };
    private readonly TextBlock _rolesCaption;
    private readonly StackPanel _roles = new() { Name = "LoginDatabaseRolesList", Spacing = 2 };

    public LoginUserMappingPage(Localizer language, LoginModel model)
    {
        _language = language;
        _model = model;
        Name = "LoginUserMappingPage";
        RowDefinitions = new RowDefinitions("Auto,*,Auto,Auto");
        RowSpacing = 8;
        Margin = new Thickness(4);

        LoginDialog.Place(this, LoginDialog.Label(language, "LoginUsersMappedLabel"), 0, 0);
        var border = new Border { BorderThickness = new Thickness(1), Padding = new Thickness(4), Child = new ScrollViewer { Content = _rows } };
        border.Bind(Border.BorderBrushProperty, new DynamicResourceExtension("BorderBrush"));
        LoginDialog.Place(this, border, 1, 0);
        _rolesCaption = new TextBlock { Name = "LoginDatabaseRolesCaption", TextWrapping = TextWrapping.Wrap };
        LoginDialog.Place(this, _rolesCaption, 2, 0);
        LoginDialog.Place(this, _roles, 3, 0);
        Rebuild();
    }

    public void Rebuild()
    {
        _rows.Children.Clear();
        _rows.RowDefinitions.Clear();
        _rows.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
        string[] headers = ["LoginColMap", "LoginColDatabase", "LoginColUser", "LoginColDefaultSchema"];
        for (var column = 0; column < headers.Length; column++)
        {
            var header = LoginDialog.Label(_language, headers[column]);
            header.FontWeight = FontWeight.SemiBold;
            LoginDialog.Place(_rows, header, 0, column);
        }

        var row = 1;
        foreach (var database in _model.Databases)
        {
            var mapping = _model.Mappings.FirstOrDefault(m => string.Equals(m.Database, database, StringComparison.OrdinalIgnoreCase));
            _rows.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            var map = new CheckBox { Name = "LoginMapDatabase", IsChecked = mapping is not null, IsEnabled = false };
            AutomationProperties.SetName(map, database);
            LoginDialog.Place(_rows, map, row, 0);
            LoginDialog.Place(_rows, new TextBlock { Text = database, VerticalAlignment = VerticalAlignment.Center }, row, 1);
            LoginDialog.Place(_rows, new TextBlock { Name = "LoginMappedUser", Text = mapping?.UserName ?? string.Empty, VerticalAlignment = VerticalAlignment.Center }, row, 2);
            LoginDialog.Place(_rows, new TextBlock { Text = mapping?.DefaultSchema ?? string.Empty, VerticalAlignment = VerticalAlignment.Center }, row, 3);
            row++;
        }

        _roles.Children.Clear();
        var first = _model.Mappings.FirstOrDefault();
        _rolesCaption.IsVisible = first is not null;
        if (first is null)
            return;

        _rolesCaption.Text = _language.Format("LoginDatabaseRolesFor", first.Database);
        foreach (var role in first.Roles.Append(LoginModel.PublicRole).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            var check = new CheckBox { Name = "LoginDatabaseRole", Content = role, IsChecked = true, IsEnabled = false };
            AutomationProperties.SetName(check, role);
            _roles.Children.Add(check);
        }
    }
}

/// <summary>Status page: manages connect permission, enabled state and shows lockout (DLG-007 §4, §5).</summary>
internal sealed class LoginStatusPage : Grid
{
    private readonly LoginModel _model;
    private readonly RadioButton _grant;
    private readonly RadioButton _deny;
    private readonly RadioButton _enabled;
    private readonly RadioButton _disabled;
    private readonly CheckBox _lockedOut;
    private bool _syncing;

    public LoginStatusPage(Localizer language, LoginModel model)
    {
        _model = model;
        Name = "LoginStatusPage";
        ColumnDefinitions = new ColumnDefinitions("Auto,Auto,Auto");
        RowDefinitions = new RowDefinitions("Auto,Auto,Auto,Auto,Auto,Auto");
        ColumnSpacing = 12;
        RowSpacing = 8;
        Margin = new Thickness(4);

        var settings = LoginDialog.Label(language, "LoginStatusSettings");
        settings.FontWeight = FontWeight.SemiBold;
        LoginDialog.Place(this, settings, 0, 0, 3);

        _grant = Radio(language, "LoginStatusGrant", "LoginConnectPermission", "LoginStatusGrant");
        _deny = Radio(language, "LoginStatusDeny", "LoginConnectPermission", "LoginStatusDeny");
        _grant.IsCheckedChanged += (_, _) =>
        {
            if (!_syncing && _grant.IsChecked == true)
                _model.IsConnectDenied = false;
        };
        _deny.IsCheckedChanged += (_, _) =>
        {
            if (!_syncing && _deny.IsChecked == true)
                _model.IsConnectDenied = true;
        };
        LoginDialog.Place(this, LoginDialog.Label(language, "LoginStatusConnectLabel"), 1, 0);
        LoginDialog.Place(this, _grant, 1, 1);
        LoginDialog.Place(this, _deny, 1, 2);

        _enabled = Radio(language, "LoginStatusEnabled", "LoginEnabledState", "LoginStatusEnabled");
        _disabled = Radio(language, "LoginStatusDisabled", "LoginEnabledState", "LoginStatusDisabled");
        _enabled.IsCheckedChanged += (_, _) =>
        {
            if (!_syncing && _enabled.IsChecked == true)
                _model.IsDisabled = false;
        };
        _disabled.IsCheckedChanged += (_, _) =>
        {
            if (!_syncing && _disabled.IsChecked == true)
                _model.IsDisabled = true;
        };
        LoginDialog.Place(this, LoginDialog.Label(language, "LoginStatusLoginLabel"), 2, 0);
        LoginDialog.Place(this, _enabled, 2, 1);
        LoginDialog.Place(this, _disabled, 2, 2);

        var status = LoginDialog.Label(language, "LoginStatusStatus");
        status.FontWeight = FontWeight.SemiBold;
        LoginDialog.Place(this, status, 3, 0, 3);
        LoginDialog.Place(this, LoginDialog.Label(language, "LoginStatusSqlAuthentication"), 4, 0, 3);
        _lockedOut = new CheckBox { Name = "LoginLockedOut", IsEnabled = false };
        _lockedOut.Bind(ContentControl.ContentProperty, LocExtension.Bind(language, "LoginStatusLockedOut"));
        LoginDialog.Named(language, _lockedOut, "LoginStatusLockedOut");
        LoginDialog.Place(this, _lockedOut, 5, 0, 3);

        _model.PropertyChanged += (_, _) => SyncFromModel();
        SyncFromModel();
    }

    public void SyncFromModel()
    {
        if (_syncing)
            return;
        _syncing = true;
        try
        {
            _grant.IsChecked = !_model.IsConnectDenied;
            _deny.IsChecked = _model.IsConnectDenied;
            _enabled.IsChecked = !_model.IsDisabled;
            _disabled.IsChecked = _model.IsDisabled;
            _lockedOut.IsChecked = _model.IsLockedOut;
        }
        finally
        {
            _syncing = false;
        }
    }

    private static RadioButton Radio(Localizer language, string name, string group, string resourceKey)
    {
        var radio = new RadioButton { Name = name, GroupName = group };
        radio.Bind(ContentControl.ContentProperty, LocExtension.Bind(language, resourceKey));
        LoginDialog.Named(language, radio, resourceKey);
        return radio;
    }
}
