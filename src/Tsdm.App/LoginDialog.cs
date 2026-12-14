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
        var securablesPage = new LoginSecurablesPage(language, model);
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
                progress.Report(10);
                var wasNew = model.IsNew;
                var applied = false;
                try
                {
                    await model.ApplyAsync(session, cancellationToken);
                    applied = true;
                }
                catch (LoginStatementException error)
                {
                    throw new InvalidOperationException(language.Format("LoginStatementFailed", error.Statement), error.InnerException);
                }
                finally
                {
                    generalPage.SyncFromModel();
                    // CREATE LOGIN can succeed even if a later mapping fails or is cancelled.
                    if (applied || (wasNew && !model.IsNew))
                        onApplied?.Invoke(model.LoginName);
                }
                progress.Report(100);
            },
            hasChanges: () => catalogLoaded && model.HasChanges,
            script: (_, cancellationToken) =>
            {
                cancellationToken.ThrowIfCancellationRequested();
                return Task.FromResult<string?>(model.BuildScript(language["LoginScriptPasswordWarning"],
                    language["LoginPermissionCascadeWarning"]));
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
                Content: securablesPage,
                Load: async (session, token) =>
                {
                    await EnsureLoadedAsync(session, token);
                    await securablesPage.EnsureLoadedAsync(session, token);
                },
                Validate: () => securablesPage.Validate(),
                FocusInvalid: () => securablesPage.FocusPermissions(),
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
        mappingPage.RunPageAction = window.RunPageActionAsync;
        securablesPage.RunPageAction = window.RunPageActionAsync;
        window.AfterIncompleteApplyAsync = securablesPage.RefreshAfterApplyAsync;
        window.ConfirmApplyAsync = async () =>
            await ConfirmRemovedMappingsAsync(window, language, model.RemovedMappings) &&
            await ConfirmPermissionCascadeAsync(window, language, model.SecurablePermissions);
        model.PropertyChanged += (_, _) => window.RefreshActionState();
        return window;
    }

    private static Task<bool> ConfirmPermissionCascadeAsync(Window owner, Localizer language, IReadOnlyList<LoginPermissionEdit> permissions)
    {
        if (!permissions.Any(edit => edit.RequiresCascade))
            return Task.FromResult(true);

        var dialog = CreatePicker(language, "LoginPermissionCascadeTitle", Label(language, "LoginPermissionCascadeWarning"),
            "ErrorOk", "WizardCancel", "LoginConfirmPermissionCascade", out var accept);
        accept.IsDefault = false;
        accept.Click += (_, _) => dialog.Close(true);
        return dialog.ShowDialog<bool>(owner);
    }

    private static Task<bool> ConfirmRemovedMappingsAsync(Window owner, Localizer language,
        IReadOnlyList<LoginUserMapping> mappings)
    {
        if (mappings.Count == 0)
            return Task.FromResult(true);

        var users = new ListBox
        {
            ItemsSource = mappings.Select(mapping => language.Format("LoginMappedUserInDatabase", mapping.UserName, mapping.Database)).ToArray(),
            MaxHeight = 220
        };
        Named(language, users, "LoginDropMappedUsersTitle");
        var message = Label(language, "LoginDropMappedUsersMessage");
        var dialog = CreatePicker(language, "LoginDropMappedUsersTitle",
            new StackPanel { Spacing = 8, Children = { message, users } }, "LoginDropMappedUsersYes", "LoginDropMappedUsersNo",
            "LoginConfirmDropUsers", out var yes);
        yes.Click += (_, _) => dialog.Close(true);
        return dialog.ShowDialog<bool>(owner);
    }

    internal static Window CreatePicker(Localizer language, string title, Control content, string acceptKey,
        string cancelKey, string acceptName, out Button accept)
    {
        accept = new Button { Name = acceptName, IsDefault = true, MinWidth = 80 };
        accept.Bind(ContentControl.ContentProperty, LocExtension.Bind(language, acceptKey));
        var cancel = new Button { IsCancel = true, MinWidth = 80 };
        cancel.Bind(ContentControl.ContentProperty, LocExtension.Bind(language, cancelKey));

        var dialog = new Window
        {
            Width = 420,
            SizeToContent = SizeToContent.Height,
            CanResize = false,
            ShowInTaskbar = false,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Content = new StackPanel
            {
                Margin = new Thickness(16),
                Spacing = 12,
                Children =
                {
                    content,
                    new StackPanel
                    {
                        Orientation = Orientation.Horizontal,
                        HorizontalAlignment = HorizontalAlignment.Right,
                        Spacing = 8,
                        Children = { accept, cancel }
                    }
                }
            }
        };
        dialog.Bind(Window.TitleProperty, LocExtension.Bind(language, title));
        cancel.Click += (_, _) => dialog.Close();
        return dialog;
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

/// <summary>User Mapping page (DLG-007 §4, §5, §7).</summary>
internal sealed class LoginUserMappingPage : Grid
{
    private const string MappingColumns = "40,*,*,1.3*";
    private readonly Localizer _language;
    private readonly LoginModel _model;
    private readonly ListBox _rows = new() { Name = "LoginUserMappingGrid" };
    private readonly CheckBox _guest = new() { Name = "LoginDatabaseGuest", IsEnabled = false };
    private readonly TextBlock _rolesCaption;
    private readonly StackPanel _roles = new() { Name = "LoginDatabaseRolesList", Spacing = 2 };
    private readonly Dictionary<string, LoginDatabaseMetadata> _metadata = new(StringComparer.Ordinal);
    private readonly Dictionary<string, Button> _schemaBrowseButtons = new(StringComparer.Ordinal);
    private bool _rebuilding;

    public LoginUserMappingPage(Localizer language, LoginModel model)
    {
        _language = language;
        _model = model;
        Name = "LoginUserMappingPage";
        RowDefinitions = new RowDefinitions("Auto,*,Auto,Auto,*");
        RowSpacing = 6;
        Margin = new Thickness(4);

        LoginDialog.Place(this, LoginDialog.Label(language, "LoginUsersMappedLabel"), 0, 0);
        LoginDialog.Named(language, _rows, "LoginUsersMappedLabel");
        _rows.SelectionChanged += async (_, args) =>
        {
            if (!_rebuilding && ReferenceEquals(args.Source, _rows))
                await RefreshDetailsAsync();
        };
        AttachedToVisualTree += (_, _) => Dispatcher.UIThread.Post(async () =>
        {
            if (TopLevel.GetTopLevel(this) is not null)
                await RefreshDetailsAsync();
        });

        var table = new Grid { RowDefinitions = new RowDefinitions("Auto,*") };
        var header = new Grid { ColumnDefinitions = new ColumnDefinitions(MappingColumns), ColumnSpacing = 8, Margin = new Thickness(8, 2) };
        string[] headers = ["LoginColMap", "LoginColDatabase", "LoginColUser", "LoginColDefaultSchema"];
        for (var column = 0; column < headers.Length; column++)
        {
            var label = LoginDialog.Label(language, headers[column]);
            label.FontWeight = FontWeight.SemiBold;
            LoginDialog.Place(header, label, 0, column);
        }
        LoginDialog.Place(table, header, 0, 0);
        LoginDialog.Place(table, _rows, 1, 0);
        LoginDialog.Place(this, Bordered(table), 1, 0);
        LoginDialog.Place(this, _guest, 2, 0);
        _rolesCaption = new TextBlock { Name = "LoginDatabaseRolesCaption", TextWrapping = TextWrapping.Wrap };
        LoginDialog.Place(this, _rolesCaption, 3, 0);
        LoginDialog.Place(this, Bordered(new ScrollViewer { Content = _roles }), 4, 0);
    }

    public Func<Func<ILoginSession, CancellationToken, Task>, Task>? RunPageAction { get; set; }

    public void Rebuild()
    {
        _rebuilding = true;
        _schemaBrowseButtons.Clear();
        _rows.ItemsSource = _model.Databases.Select(BuildRow).ToArray();
        var items = _rows.Items.Cast<ListBoxItem>();
        _rows.SelectedItem = items.FirstOrDefault(item => item.IsEnabled && _model.FindMapping((string)item.Tag!) is not null)
            ?? items.FirstOrDefault(item => item.IsEnabled);
        _rebuilding = false;
        ShowDatabaseDetails(SelectedDatabase);
    }

    private string? SelectedDatabase => (_rows.SelectedItem as ListBoxItem)?.Tag as string;

    private async Task RefreshDetailsAsync()
    {
        ShowDatabaseDetails(SelectedDatabase);
        if (SelectedDatabase is { } database && !_metadata.ContainsKey(database) && RunPageAction is { } run)
            await run(LoadSelectedAsync);
    }

    private async Task LoadSelectedAsync(ILoginSession session, CancellationToken cancellationToken)
    {
        while (SelectedDatabase is { } database && !_metadata.ContainsKey(database))
        {
            var metadata = await session.LoadDatabaseMetadataAsync(database, cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            _metadata[database] = metadata;
            UpdateSchemaBrowseButton(database);
        }
        ShowDatabaseDetails(SelectedDatabase);
    }

    private ListBoxItem BuildRow(string database)
    {
        var row = new Grid { ColumnDefinitions = new ColumnDefinitions(MappingColumns), ColumnSpacing = 8 };
        var item = new ListBoxItem
        {
            Tag = database,
            Content = row,
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            Padding = new Thickness(8, 1),
            IsEnabled = _model.CanAccessDatabase(database)
        };
        AutomationProperties.SetName(item, database);
        var map = new CheckBox { Name = "LoginMapDatabase", MinWidth = 0 };
        AutomationProperties.SetName(map, _language.Format("LoginMapDatabaseName", database));
        var user = new TextBox { Name = "LoginMappedUser", MaxLength = LoginModel.MaxLoginNameLength };
        AutomationProperties.SetName(user, _language.Format("LoginMappedUserName", database));
        var schema = new TextBox { Name = "LoginMappedSchema", MaxLength = LoginModel.MaxLoginNameLength };
        AutomationProperties.SetName(schema, _language.Format("LoginMappedSchemaName", database));
        var browse = new Button { Name = "LoginBrowseSchema" };
        _schemaBrowseButtons.Add(database, browse);
        browse.Bind(ContentControl.ContentProperty, LocExtension.Bind(_language, "LoginBrowseSchemaButton"));
        LoginDialog.Named(_language, browse, "LoginBrowseSchemaTitle");
        var schemaCell = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), ColumnSpacing = 4 };
        LoginDialog.Place(schemaCell, schema, 0, 0);
        LoginDialog.Place(schemaCell, browse, 0, 1);

        LoginDialog.Place(row, map, 0, 0);
        LoginDialog.Place(row, new TextBlock { Text = database, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis }, 0, 1);
        LoginDialog.Place(row, user, 0, 2);
        LoginDialog.Place(row, schemaCell, 0, 3);

        var syncing = false;
        void Sync()
        {
            syncing = true;
            var mapping = _model.FindMapping(database);
            var editable = _model.CanEditMapping(database);
            map.IsChecked = mapping is not null;
            map.IsEnabled = editable;
            user.IsEnabled = schema.IsEnabled = editable && mapping is not null;
            UpdateSchemaBrowseButton(database);
            user.Text = mapping is { UserName.Length: 0 } ? _model.LoginName.Trim() : mapping?.UserName;
            schema.Text = mapping?.DefaultSchema;
            syncing = false;
        }

        void SelectRow() => _rows.SelectedItem = item;
        // Select on interaction, including keyboard focus on any editable cell.
        foreach (var control in new Control[] { map, user, schema, browse })
            control.GotFocus += (_, _) => SelectRow();

        map.IsCheckedChanged += (_, _) =>
        {
            if (syncing)
                return;
            _model.SetMapped(database, map.IsChecked == true);
            if (ReferenceEquals(_rows.SelectedItem, item))
                ShowDatabaseDetails(database);
            else
                SelectRow();
            Sync();
        };
        user.PropertyChanged += (_, args) =>
        {
            if (!syncing && args.Property == TextBox.TextProperty && _model.FindMapping(database) is { } mapping)
                _model.SetMappingNames(database, user.Text ?? string.Empty, mapping.DefaultSchema);
        };
        schema.PropertyChanged += (_, args) =>
        {
            if (!syncing && args.Property == TextBox.TextProperty && _model.FindMapping(database) is { } mapping)
                _model.SetMappingNames(database, mapping.UserName, schema.Text);
        };
        browse.Click += async (_, _) =>
        {
            if (!browse.IsEffectivelyEnabled || TopLevel.GetTopLevel(this) is not Window owner ||
                !_metadata.TryGetValue(database, out var metadata))
                return;

            SelectRow();
            var selected = await BrowseSchemaAsync(owner, metadata.Schemas, schema.Text);
            if (selected is not null)
                schema.Text = selected;
        };
        _model.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName == nameof(LoginModel.LoginName) && _model.FindMapping(database) is { UserName.Length: 0 })
                Sync();
        };
        Sync();
        return item;
    }

    private void UpdateSchemaBrowseButton(string database) =>
        _schemaBrowseButtons[database].IsEnabled = _metadata.ContainsKey(database) &&
            _model.CanEditMapping(database) && _model.FindMapping(database) is not null;

    private async Task<string?> BrowseSchemaAsync(Window owner, IReadOnlyList<string> schemas, string? current)
    {
        var list = new ListBox { Name = "LoginSchemaChoices", ItemsSource = schemas, SelectedItem = current, Height = 220 };
        LoginDialog.Named(_language, list, "LoginBrowseSchemaTitle");
        var dialog = LoginDialog.CreatePicker(_language, "LoginBrowseSchemaTitle", list, "ErrorOk", "WizardCancel",
            "LoginSelectSchema", out var ok);
        ok.IsEnabled = list.SelectedItem is not null;
        list.SelectionChanged += (_, _) => ok.IsEnabled = list.SelectedItem is not null;
        ok.Click += (_, _) => dialog.Close(list.SelectedItem);
        return await dialog.ShowDialog<string?>(owner);
    }

    private void ShowDatabaseDetails(string? database)
    {
        _roles.Children.Clear();
        _guest.IsVisible = _rolesCaption.IsVisible = database is not null;
        if (database is null)
            return;

        _metadata.TryGetValue(database, out var metadata);
        _guest.Content = _language.Format("LoginDatabaseGuestFor", database);
        _guest.IsChecked = metadata?.IsGuestEnabled == true;
        _rolesCaption.Text = _language.Format("LoginDatabaseRolesFor", database);
        var mapping = _model.FindMapping(database);
        var roles = (metadata?.Roles ?? []).Concat(mapping?.Roles ?? []).Append(LoginModel.PublicRole)
            .Distinct(StringComparer.Ordinal);
        foreach (var role in roles)
        {
            var isPublic = string.Equals(role, LoginModel.PublicRole, StringComparison.Ordinal);
            var check = new CheckBox
            {
                Name = "LoginDatabaseRole",
                Content = role,
                IsEnabled = !isPublic && mapping is not null && _model.CanEditMapping(database),
                IsChecked = mapping is not null && (isPublic || mapping.Roles.Contains(role, StringComparer.Ordinal))
            };
            check.IsCheckedChanged += (_, _) => _model.SetDatabaseRole(database, role, check.IsChecked == true);
            _roles.Children.Add(check);
        }
    }

    private static Border Bordered(Control child)
    {
        var border = new Border { BorderThickness = new Thickness(1), Padding = new Thickness(2), Child = child };
        border.Bind(Border.BorderBrushProperty, new DynamicResourceExtension("BorderBrush"));
        return border;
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
