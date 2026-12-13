using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Markup.Xaml.MarkupExtensions;
using Avalonia.Media;
using Avalonia.Threading;
using Tsdm.Core;

namespace Tsdm.App;

internal sealed class LoginSecurablesPage : Grid
{
    private readonly Localizer _language;
    private readonly LoginModel _model;
    private readonly ListBox _objects = new() { Name = "LoginSecurableObjects" };
    private readonly ListBox _explicit = new() { Name = "LoginExplicitPermissions" };
    private readonly ListBox _effective = new() { Name = "LoginEffectivePermissions" };
    private readonly TabControl _tabs = new() { Name = "LoginPermissionTabs" };
    private readonly TextBlock _caption = new();
    private readonly TextBlock _effectiveSnapshot;
    private readonly Button _search = new() { Name = "LoginSecurablesSearch", IsEnabled = false };
    private readonly List<LoginSecurable> _shown = [];
    private readonly Dictionary<LoginSecurable, IReadOnlyList<string>> _effectivePermissions = [];
    private IReadOnlyList<LoginSecurablePermissions>? _catalog;

    public LoginSecurablesPage(Localizer language, LoginModel model)
    {
        _language = language;
        _model = model;
        Margin = new Thickness(4);
        RowDefinitions = new RowDefinitions("Auto,Auto,*,Auto,2*");
        RowSpacing = 6;

        var name = new TextBlock();
        name.Text = language.Format("LoginSecurableLoginName", model.LoginName);
        model.PropertyChanged += (_, _) => name.Text = language.Format("LoginSecurableLoginName", model.LoginName);
        LoginDialog.Place(this, name, 0, 0);

        var header = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
        LoginDialog.Place(header, LoginDialog.Label(language, "LoginSecurablesLabel"), 0, 0);
        _search.Bind(ContentControl.ContentProperty, LocExtension.Bind(language, "LoginSecurablesSearch"));
        _search.Click += async (_, _) => await SearchAsync();
        LoginDialog.Place(header, _search, 0, 1);
        LoginDialog.Place(this, header, 1, 0);
        LoginDialog.Named(language, _objects, "LoginSecurablesLabel");
        LoginDialog.Place(this, Table(_objects, "2*,*", ["LoginSecurableName", "LoginSecurableType"]), 2, 0);
        LoginDialog.Place(this, _caption, 3, 0);

        LoginDialog.Named(language, _explicit, "LoginSecurablesExplicit");
        LoginDialog.Named(language, _effective, "LoginSecurablesEffective");
        _tabs.Items.Add(Tab("LoginSecurablesExplicit", Table(_explicit, "2*,1.2*,Auto,Auto,Auto",
            ["LoginSecurablePermission", "LoginSecurableGrantor", "LoginStatusGrant", "LoginSecurableWithGrant", "LoginStatusDeny"])));
        var effectiveContent = new DockPanel();
        _effectiveSnapshot = new TextBlock { TextWrapping = TextWrapping.Wrap };
        DockPanel.SetDock(_effectiveSnapshot, Avalonia.Controls.Dock.Top);
        effectiveContent.Children.Add(_effectiveSnapshot);
        effectiveContent.Children.Add(Table(_effective, "*", ["LoginSecurablePermission"]));
        _tabs.Items.Add(Tab("LoginSecurablesEffective", effectiveContent));
        _tabs.SelectedIndex = 0;
        LoginDialog.Place(this, _tabs, 4, 0);

        _objects.SelectionChanged += async (_, args) =>
        {
            if (!ReferenceEquals(args.Source, _objects))
                return;
            ShowExplicit();
            await RefreshEffectiveAsync();
        };
        _tabs.SelectionChanged += async (_, args) =>
        {
            if (ReferenceEquals(args.Source, _tabs))
                await RefreshEffectiveAsync();
        };
        AttachedToVisualTree += (_, _) => Dispatcher.UIThread.Post(async () =>
        {
            if (TopLevel.GetTopLevel(this) is null || RunPageAction is not { } run)
                return;
            if (_catalog is null)
                await run(LoadAsync);
            ShowExplicit();
            await RefreshEffectiveAsync();
        });
    }

    public Func<Func<ILoginSession, CancellationToken, Task>, Task>? RunPageAction { get; set; }

    public async Task EnsureLoadedAsync(ILoginSession session, CancellationToken token)
    {
        if (_catalog is null)
            await LoadAsync(session, token);
    }

    public async Task RefreshAfterApplyAsync()
    {
        // Even an interrupted apply can change effective permissions on multiple securables.
        _effectivePermissions.Clear();
        if (_catalog is not null && _model.Original is not null && RunPageAction is { } run)
        {
            await run(LoadAsync);
            ShowExplicit();
        }
        if (TopLevel.GetTopLevel(this) is not null)
            await RefreshEffectiveAsync();
    }

    public string? Validate()
    {
        if (_model.SecurableConflicts.Count == 0)
            return null;

        var conflict = _model.SecurableConflicts[0];
        AddObjects([conflict.Securable]);
        _tabs.SelectedIndex = 0;
        ShowExplicit();
        return _language.Format("LoginSecurableGrantorConflict", conflict.PermissionName, conflict.Securable.Name);
    }

    public void FocusPermissions() => _explicit.Focus();

    private LoginSecurable? Selected => (_objects.SelectedItem as ListBoxItem)?.Tag as LoginSecurable;

    private async Task LoadAsync(ILoginSession session, CancellationToken token)
    {
        var catalog = await session.LoadSecurablesAsync(_model.Original?.Name, token);
        token.ThrowIfCancellationRequested();
        var isInitialLoad = _catalog is null;
        if (isInitialLoad)
            _model.LoadSecurables(catalog);
        else
            _model.RefreshSecurables(catalog);
        _catalog = catalog;
        if (isInitialLoad)
            AddObjects(catalog.Where(entry => entry.Object.Kind == LoginSecurableKind.Server ||
                entry.Permissions.Any(permission => permission.State != LoginPermissionState.None)).Select(entry => entry.Object));
        _search.IsEnabled = catalog.Count != 0;
    }

    private void AddObjects(IEnumerable<LoginSecurable> objects)
    {
        var requested = objects.ToArray();
        var added = requested.Except(_shown).ToArray();
        if (added.Length > 0)
        {
            _shown.AddRange(added);
            _objects.ItemsSource = _shown.Select(obj => Item(obj, "2*,*", [Text(obj.Name), Text(KindLabel(obj.Kind))])).ToArray();
        }
        if ((added.FirstOrDefault() ?? requested.FirstOrDefault()) is { } selected)
            _objects.SelectedIndex = _shown.IndexOf(selected);
    }

    private void ShowExplicit()
    {
        var selected = Selected;
        _caption.Text = selected is null ? string.Empty : _language.Format("LoginSecurablePermissionsFor", selected.Name);
        _explicit.ItemsSource = _model.SecurablePermissions.Where(edit => edit.Securable == selected)
            .Select(BuildPermissionRow).ToArray();
    }

    private ListBoxItem BuildPermissionRow(LoginPermissionEdit edit)
    {
        var permission = edit.Original;
        var grant = PermissionCheck("LoginSecurableGrant", "LoginStatusGrant", permission.Name);
        var withGrant = PermissionCheck("LoginSecurableWithGrant", "LoginSecurableWithGrant", permission.Name);
        var deny = PermissionCheck("LoginSecurableDeny", "LoginStatusDeny", permission.Name);
        withGrant.IsEnabled = false;

        void Sync()
        {
            grant.IsChecked = edit.State is LoginPermissionState.Grant or LoginPermissionState.GrantWithOption;
            withGrant.IsChecked = edit.Original.State == LoginPermissionState.GrantWithOption;
            deny.IsChecked = edit.State == LoginPermissionState.Deny;
        }

        grant.Click += (_, _) =>
        {
            _model.SetSecurablePermission(edit, grant.IsChecked == true ? LoginPermissionState.Grant : LoginPermissionState.None);
            Sync();
        };
        deny.Click += (_, _) =>
        {
            _model.SetSecurablePermission(edit, deny.IsChecked == true ? LoginPermissionState.Deny : LoginPermissionState.None);
            Sync();
        };
        Sync();
        return Item(edit, "2*,1.2*,Auto,Auto,Auto", [Text(permission.Name), Text(permission.Grantor), grant, withGrant, deny]);
    }

    private CheckBox PermissionCheck(string name, string key, string permission)
    {
        var check = new CheckBox { Name = name, MinWidth = 0, HorizontalAlignment = HorizontalAlignment.Center };
        AutomationProperties.SetName(check, _language.Format("LoginSecurablePermissionAction", _language[key], permission));
        return check;
    }

    private async Task RefreshEffectiveAsync()
    {
        ShowEffective();
        if (_tabs.SelectedIndex != 1 || _model.Original is not { } login || RunPageAction is not { } run ||
            Selected is not { } selected || _effectivePermissions.ContainsKey(selected))
            return;

        await run(async (session, token) =>
        {
            while (_tabs.SelectedIndex == 1 && Selected is { } current && !_effectivePermissions.ContainsKey(current))
            {
                var permissions = await session.LoadEffectivePermissionsAsync(login.Name, current, token);
                token.ThrowIfCancellationRequested();
                _effectivePermissions.Add(current, permissions);
            }
        });
        ShowEffective();
    }

    private void ShowEffective()
    {
        _effectiveSnapshot.Text = _language[_model.IsNew ? "LoginSecurablesEffectiveNew" : "LoginSecurablesEffectiveSnapshot"];
        _effective.ItemsSource = Selected is { } selected && _effectivePermissions.TryGetValue(selected, out var permissions)
            ? permissions : [];
    }

    private async Task SearchAsync()
    {
        if (TopLevel.GetTopLevel(this) is not Window owner || _catalog is not { } catalog)
            return;

        var specific = Mode("LoginSecurableSpecific", "LoginSecurableSpecific");
        specific.IsChecked = true;
        var types = Mode("LoginSecurableTypes", "LoginSecurableAllTypes");
        var serverName = catalog.FirstOrDefault(entry => entry.Object.Kind == LoginSecurableKind.Server)?.Object.Name;
        var server = new RadioButton
        {
            Name = "LoginSecurableServer",
            GroupName = "LoginSecurableSearchMode",
            Content = _language.Format("LoginSecurableEntireServer", serverName),
            IsEnabled = serverName is not null
        };
        var modes = new StackPanel { Spacing = 4, Children = { specific, types, server } };
        var dialog = Picker("LoginSecurableAddTitle", modes, out var ok);
        ok.Click += (_, _) => dialog.Close(true);
        if (!await dialog.ShowDialog<bool>(owner))
            return;

        if (server.IsChecked == true)
        {
            AddObjects(catalog.Select(entry => entry.Object));
            return;
        }

        if (types.IsChecked == true)
        {
            var kinds = await SelectKindsAsync(owner, []);
            AddObjects(catalog.Select(entry => entry.Object).Where(obj => kinds.Contains(obj.Kind)));
            return;
        }

        var selected = await SelectObjectsAsync(owner, catalog.Select(entry => entry.Object).ToArray());
        AddObjects(selected);
    }

    private RadioButton Mode(string name, string key)
    {
        var radio = new RadioButton { Name = name, GroupName = "LoginSecurableSearchMode" };
        radio.Bind(ContentControl.ContentProperty, LocExtension.Bind(_language, key));
        return radio;
    }

    private async Task<LoginSecurableKind[]> SelectKindsAsync(Window owner, LoginSecurableKind[] previous)
    {
        var checks = Enum.GetValues<LoginSecurableKind>().Select(kind =>
            new CheckBox { Content = KindLabel(kind), Tag = kind, IsChecked = previous.Contains(kind) }).ToArray();
        var panel = new StackPanel { Spacing = 4, Children = { LoginDialog.Label(_language, "LoginSecurableObjectTypesLabel") } };
        panel.Children.AddRange(checks);
        var dialog = Picker("LoginSecurableTypeTitle", panel, out var ok);
        ok.Click += (_, _) => dialog.Close(true);
        return await dialog.ShowDialog<bool>(owner)
            ? checks.Where(check => check.IsChecked == true).Select(check => (LoginSecurableKind)check.Tag!).ToArray()
            : previous;
    }

    private async Task<LoginSecurable[]> SelectObjectsAsync(Window owner, LoginSecurable[] catalog)
    {
        LoginSecurableKind[] kinds = Enum.GetValues<LoginSecurableKind>();
        var names = new TextBox { Name = "LoginSecurableObjectNames", AcceptsReturn = true, MinHeight = 64, MaxHeight = 120 };
        LoginDialog.Named(_language, names, "LoginSecurableObjectNamesLabel");
        var checkNames = PickerButton("LoginSecurableCheckNames");
        var browse = PickerButton("LoginSecurableBrowse");
        var objectTypes = PickerButton("LoginSecurableObjectTypes");
        var kindSummary = new TextBlock { TextWrapping = TextWrapping.Wrap };
        var result = new TextBlock { TextWrapping = TextWrapping.Wrap };
        var picked = new HashSet<LoginSecurable>();
        var panel = new StackPanel
        {
            Spacing = 6,
            Children =
            {
                LoginDialog.Label(_language, "LoginSecurableObjectTypesLabel"), kindSummary, objectTypes,
                LoginDialog.Label(_language, "LoginSecurableObjectNamesLabel"), names,
                new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, Children = { checkNames, browse } },
                result
            }
        };
        var dialog = Picker("LoginSecurableSelectTitle", panel, out var ok);
        LoginSecurable[] Candidates() => catalog.Where(obj => kinds.Contains(obj.Kind)).ToArray();
        void ShowKinds() => kindSummary.Text = string.Join(", ", kinds.Select(KindLabel));

        objectTypes.Click += async (_, _) =>
        {
            kinds = await SelectKindsAsync(dialog, kinds);
            picked.RemoveWhere(obj => !kinds.Contains(obj.Kind));
            ShowKinds();
        };
        browse.Click += async (_, _) =>
        {
            const string columns = "26,22,2*,*";
            var choices = Candidates().Select(obj =>
            {
                var choice = new CheckBox { Tag = obj, MinWidth = 0, IsChecked = picked.Contains(obj) };
                AutomationProperties.SetName(choice, _language.Format("LoginSecurableObjectAndType", obj.Name, KindLabel(obj.Kind)));
                return choice;
            }).ToArray();
            var list = new ListBox
            {
                Name = "LoginSecurableBrowseList",
                ItemsSource = choices.Select(choice =>
                {
                    var obj = (LoginSecurable)choice.Tag!;
                    return Item(obj, columns, [choice, ObjectIcon(obj.Kind), Text(obj.Name), Text(KindLabel(obj.Kind))]);
                }).ToArray()
            };
            LoginDialog.Named(_language, list, "LoginSecurableBrowseTitle");
            var table = Table(list, columns, [null, null, "LoginSecurableName", "LoginSecurableType"]);
            table.Height = 260;
            var browser = Picker("LoginSecurableBrowseTitle", table, out var accept);
            accept.Click += (_, _) => browser.Close(true);
            if (!await browser.ShowDialog<bool>(dialog))
                return;
            picked = choices.Where(choice => choice.IsChecked == true).Select(choice => (LoginSecurable)choice.Tag!).ToHashSet();
            result.Text = _language.Format("LoginSecurableCheckedCount", picked.Count);
        };
        bool CheckNames()
        {
            var candidates = Candidates();
            var matched = new List<LoginSecurable>();
            foreach (var name in (names.Text ?? string.Empty).Split([';', '\r', '\n'], StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
            {
                var matches = candidates.Where(obj => string.Equals(obj.Name, name, StringComparison.Ordinal)).ToArray();
                if (matches.Length != 1)
                {
                    result.Text = _language.Format("LoginSecurableUnresolvedName", name);
                    return false;
                }
                matched.Add(matches[0]);
            }

            picked.UnionWith(matched);
            names.Text = string.Empty;
            result.Text = _language.Format("LoginSecurableCheckedCount", picked.Count);
            return true;
        }

        checkNames.Click += (_, _) => CheckNames();
        ok.Click += (_, _) =>
        {
            if (CheckNames() && picked.Count > 0)
                dialog.Close(true);
        };
        ShowKinds();
        return await dialog.ShowDialog<bool>(owner) ? picked.ToArray() : [];
    }

    private Window Picker(string title, Control content, out Button accept) =>
        LoginDialog.CreatePicker(_language, title, content, "ErrorOk", "DialogCancel", "LoginSecurablePickerOk", out accept);

    private Button PickerButton(string key)
    {
        var button = new Button { Name = key };
        button.Bind(ContentControl.ContentProperty, LocExtension.Bind(_language, key));
        return button;
    }

    private string KindLabel(LoginSecurableKind kind) => _language[kind switch
    {
        LoginSecurableKind.Server => "LoginSecurableKindServer",
        LoginSecurableKind.Endpoint => "LoginSecurableKindEndpoint",
        LoginSecurableKind.Login => "LoginSecurableKindLogin",
        LoginSecurableKind.AvailabilityGroup => "LoginSecurableKindAvailabilityGroup",
        LoginSecurableKind.ServerRole => "LoginSecurableKindServerRole",
        _ => throw new ArgumentOutOfRangeException(nameof(kind))
    }];

    private TabItem Tab(string key, Control body)
    {
        var tab = new TabItem { Content = body };
        tab.Bind(TabItem.HeaderProperty, LocExtension.Bind(_language, key));
        return tab;
    }

    private Grid Table(ListBox items, string columns, string?[] keys)
    {
        // Shared groups keep the checkbox columns aligned with the localized headings.
        var table = new Grid { RowDefinitions = new RowDefinitions("Auto,*") };
        Grid.SetIsSharedSizeScope(table, true);
        var labels = keys.Select(key =>
        {
            var label = key is null ? new TextBlock() : LoginDialog.Label(_language, key);
            label.FontWeight = FontWeight.SemiBold;
            return (Control)label;
        }).ToArray();
        var header = Row(columns, labels);
        header.Margin = new Thickness(8, 2, 12, 2);
        LoginDialog.Place(table, header, 0, 0);
        LoginDialog.Place(table, items, 1, 0);
        return table;
    }

    private static ListBoxItem Item(object tag, string columns, Control[] controls) => new()
    {
        Tag = tag,
        Content = Row(columns, controls),
        Padding = new Thickness(8, 0),
        HorizontalContentAlignment = HorizontalAlignment.Stretch
    };

    private static Grid Row(string columns, Control[] controls)
    {
        var row = new Grid { ColumnDefinitions = new ColumnDefinitions(columns), ColumnSpacing = 8 };
        for (var index = 0; index < controls.Length; index++)
        {
            var column = row.ColumnDefinitions[index];
            if (column.Width.IsAuto)
                column.SharedSizeGroup = $"PermissionColumn{index}";
            LoginDialog.Place(row, controls[index], 0, index);
        }
        return row;
    }

    private static ObjectExplorerIconImage ObjectIcon(LoginSecurableKind kind) => new()
    {
        IconKey = ObjectExplorerIcons.KeyFor(kind switch
        {
            LoginSecurableKind.Server => ObjectExplorerNodeKind.Server,
            LoginSecurableKind.Login => ObjectExplorerNodeKind.Login,
            LoginSecurableKind.ServerRole => ObjectExplorerNodeKind.Role,
            _ => ObjectExplorerNodeKind.Unknown
        }),
        Width = 16,
        Height = 16
    };

    private static TextBlock Text(string? value) => new()
    {
        Text = value,
        VerticalAlignment = VerticalAlignment.Center,
        TextTrimming = TextTrimming.CharacterEllipsis
    };
}
