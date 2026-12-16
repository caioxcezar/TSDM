using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Tsdm.Core;

namespace Tsdm.App;

internal sealed class ObjectPermissionsPage<TSession> : Grid where TSession : IObjectPermissionsSession, IAsyncDisposable
{
    private readonly Localizer _language;
    private readonly ObjectPermissionsModel _model;
    private readonly ListBox _principals = new() { Name = "ObjectPermissionPrincipals" };
    private readonly ListBox _explicit = new() { Name = "ObjectExplicitPermissions" };
    private readonly ListBox _effective = new() { Name = "ObjectEffectivePermissions" };
    private readonly TabControl _tabs = new() { Name = "ObjectPermissionTabs" };
    private readonly TextBlock _caption = new();
    private readonly TextBlock _effectiveStatus = new() { TextWrapping = TextWrapping.Wrap };
    private readonly TextBox _filter = new() { Name = "ObjectPermissionPrincipalSearch", IsVisible = false };
    private readonly ComboBox _columns = new() { Name = "ObjectPermissionColumns", IsVisible = false };
    private bool _loadingEffective;
    private bool _canAlter;
    private int _effectiveVersion;

    internal ObjectPermissionsPage(Localizer language, ObjectPermissionsModel model, ObjectPermissionKind kind, string objectName, Action? showServerPermissions = null)
    {
        _language = language;
        _model = model;
        Name = "ObjectPermissionsPage";
        RowDefinitions = new RowDefinitions("Auto,Auto,Auto,*,Auto,2*");
        RowSpacing = 6;

        var scope = new TextBlock { Text = objectName, FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap };
        var context = new DockPanel { LastChildFill = true };
        if (showServerPermissions != null)
        {
            var link = new HyperlinkButton { Name = "ViewServerPermissions" };
            link.Bind(ContentControl.ContentProperty, LocExtension.Bind(language, "ObjectPermissionViewServer"));
            link.Click += (_, _) => showServerPermissions();
            DockPanel.SetDock(link, Avalonia.Controls.Dock.Right);
            context.Children.Add(link);
        }
        context.Children.Add(scope);
        Place(context, 0);
        var principalKey = kind == ObjectPermissionKind.Server ? "ObjectPermissionLogins" : "ObjectPermissionUsers";
        var title = LoginDialog.Label(language, principalKey);
        var search = new Button { Name = "ObjectPermissionSearch", HorizontalAlignment = HorizontalAlignment.Right };
        search.Bind(ContentControl.ContentProperty, LocExtension.Bind(language, "LoginSecurablesSearch"));
        search.Click += (_, _) =>
        {
            _filter.IsVisible = true;
            _filter.Focus();
        };
        var header = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
        SetColumn(search, 1);
        header.Children.AddRange([title, search]);
        Place(header, 1);

        _filter.Bind(TextBox.PlaceholderTextProperty, LocExtension.Bind(language, "ObjectPermissionSearchLabel"));
        LoginDialog.Named(language, _filter, "ObjectPermissionSearchLabel");
        _filter.TextChanged += (_, _) => RefreshPrincipals();
        Place(_filter, 2);
        LoginDialog.Named(language, _principals, principalKey);
        Place(Table(_principals, "2*,*", "LoginSecurableName", "LoginSecurableType"), 3);

        var caption = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
        _caption.VerticalAlignment = VerticalAlignment.Center;
        LoginDialog.Named(language, _columns, "ObjectPermissionColumn");
        SetColumn(_columns, 1);
        caption.Children.AddRange([_caption, _columns]);
        Place(caption, 4);

        LoginDialog.Named(language, _explicit, "LoginSecurablesExplicit");
        LoginDialog.Named(language, _effective, "LoginSecurablesEffective");
        AddTab("LoginSecurablesExplicit", Table(_explicit, "2*,*,Auto,Auto,Auto", "LoginSecurablePermission",
            "LoginSecurableGrantor", "LoginStatusGrant", "LoginSecurableWithGrant", "LoginStatusDeny"));
        var effectivePanel = new Grid { RowDefinitions = new RowDefinitions("Auto,*") };
        var effectiveGrid = Table(_effective, "2*,*", "LoginSecurablePermission", "ObjectPermissionColumn");
        SetRow(effectiveGrid, 1);
        effectivePanel.Children.AddRange([_effectiveStatus, effectiveGrid]);
        AddTab("LoginSecurablesEffective", effectivePanel);
        Place(_tabs, 5);

        _principals.SelectionChanged += async (_, args) =>
        {
            if (!ReferenceEquals(args.Source, _principals))
                return;
            RefreshExplicit();
            await RefreshEffectiveAsync();
        };
        _columns.SelectionChanged += (_, args) =>
        {
            if (ReferenceEquals(args.Source, _columns))
                RefreshExplicit();
        };
        _tabs.SelectionChanged += async (_, args) =>
        {
            if (ReferenceEquals(args.Source, _tabs))
                await RefreshEffectiveAsync();
        };
        _tabs.SelectedIndex = 0;
        return;

        void Place(Control control, int row)
        {
            SetRow(control, row);
            Children.Add(control);
        }

        void AddTab(string resourceKey, Control content)
        {
            var item = new TabItem { Content = content };
            item.Bind(HeaderedContentControl.HeaderProperty, LocExtension.Bind(language, resourceKey));
            _tabs.Items.Add(item);
        }
    }

    internal Func<Func<TSession, CancellationToken, Task>, Task>? RunPageAction { get; set; }

    internal async Task LoadAsync(TSession session, CancellationToken token)
    {
        _model.Load(await session.LoadObjectPermissionsAsync(token));
        token.ThrowIfCancellationRequested();
        _columns.ItemsSource = new[] { _language["ObjectPermissionAllColumns"] }.Concat(_model.Snapshot.Columns).ToArray();
        _columns.SelectedIndex = 0;
        _columns.IsVisible = _model.Snapshot.Columns.Count > 0;
        RefreshPrincipals();
    }

    internal void ShowOffline()
    {
        _caption.Name = "ObjectPermissionOfflineMessage";
        _caption.Text = _language["ObjectPermissionOffline"];
        _tabs.IsVisible = false;
    }

    internal void SetCanAlter(bool canAlter)
    {
        _canAlter = canAlter;
        RefreshExplicit();
    }

    internal void RefreshExplicit()
    {
        var principal = Selected;
        if (_tabs.IsVisible)
            _caption.Text = principal == null ? "" : _language.Format("LoginSecurablePermissionsFor", principal.Name);
        var column = _columns.SelectedIndex > 0 ? (string?)_columns.SelectedItem : null;
        _explicit.ItemsSource = principal == null ? [] : _model.ForPrincipal(principal, column).Select(PermissionRow).ToArray();
    }

    internal async Task<bool> ConfirmApplyAsync(Window owner)
    {
        if (!_model.RequiresCascade)
            return true;

        var dialog = LoginDialog.CreatePicker(_language, "LoginPermissionCascadeTitle",
            LoginDialog.Label(_language, "LoginPermissionCascadeWarning"), "ErrorOk", "WizardCancel",
            "ObjectPermissionConfirmCascade", out var accept);
        accept.IsDefault = false;
        accept.Click += (_, _) => dialog.Close(true);
        return await dialog.ShowDialog<bool>(owner);
    }

    private ObjectPermissionPrincipal? Selected => (_principals.SelectedItem as ListBoxItem)?.Tag as ObjectPermissionPrincipal;

    private void RefreshPrincipals()
    {
        var previous = Selected;
        var search = _filter.Text?.Trim() ?? "";
        var items = _model.Snapshot.Principals.Where(item =>
                search.Length == 0 || item.Name.Contains(search, StringComparison.OrdinalIgnoreCase))
            .Select(item => new ListBoxItem
            {
                Tag = item,
                HorizontalContentAlignment = HorizontalAlignment.Stretch,
                Content = Cells("2*,*", Text(item.Name), Text(PrincipalType(item.Type)))
            }).ToArray();
        _principals.ItemsSource = items;
        _principals.SelectedItem = items.FirstOrDefault(item => Equals(item.Tag, previous)) ?? items.FirstOrDefault();
        RefreshExplicit();
    }

    private string PrincipalType(string type) => type switch
    {
        "SQL_LOGIN" or "WINDOWS_LOGIN" or "WINDOWS_GROUP" or "SERVER_ROLE" or "EXTERNAL_LOGIN" or "EXTERNAL_GROUP" or
        "SQL_USER" or "WINDOWS_USER" or "DATABASE_ROLE" or "APPLICATION_ROLE" or "EXTERNAL_USER" =>
            _language["ObjectPermissionPrincipal_" + type],
        _ => type
    };

    private ListBoxItem PermissionRow(ObjectPermissionEdit edit)
    {
        var grant = PermissionCheck("ObjectPermissionGrant", "LoginStatusGrant", edit.Original.Name);
        var withGrant = PermissionCheck("ObjectPermissionWithGrant", "LoginSecurableWithGrant", edit.Original.Name);
        var deny = PermissionCheck("ObjectPermissionDeny", "LoginStatusDeny", edit.Original.Name);
        grant.IsEnabled = deny.IsEnabled = _canAlter;
        withGrant.IsEnabled = false;
        grant.Click += (_, _) =>
        {
            edit.Set(grant.IsChecked == true ? LoginPermissionState.Grant : LoginPermissionState.None);
            Sync();
        };
        deny.Click += (_, _) =>
        {
            edit.Set(deny.IsChecked == true ? LoginPermissionState.Deny : LoginPermissionState.None);
            Sync();
        };
        Sync();
        return new ListBoxItem
        {
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            Content = Cells("2*,*,Auto,Auto,Auto", Text(edit.Original.Name), Text(edit.Original.Grantor), grant, withGrant, deny)
        };

        void Sync()
        {
            grant.IsChecked = edit.State is LoginPermissionState.Grant or LoginPermissionState.GrantWithOption;
            withGrant.IsChecked = edit.Original.State == LoginPermissionState.GrantWithOption;
            deny.IsChecked = edit.State == LoginPermissionState.Deny;
        }
    }

    private async Task RefreshEffectiveAsync()
    {
        _effectiveVersion++;
        if (_loadingEffective || RunPageAction is not { } run)
            return;

        _loadingEffective = true;
        try
        {
            int current;
            do
            {
                current = _effectiveVersion;
                if (_tabs.SelectedIndex != 1 || Selected is not { } principal)
                    return;

                _effective.ItemsSource = null;
                if (principal.Type is "SERVER_ROLE" or "DATABASE_ROLE" or "APPLICATION_ROLE" or "WINDOWS_GROUP" or "EXTERNAL_GROUP")
                {
                    _effectiveStatus.Text = _language["ObjectPermissionEffectivePrincipalUnavailable"];
                    return;
                }

                _effectiveStatus.Text = _language["ObjectPermissionEffectiveSnapshot"];
                await run(async (session, token) =>
                {
                    var rows = await session.LoadEffectiveObjectPermissionsAsync(principal, token);
                    if (_effectiveVersion != current)
                        return;
                    _effective.ItemsSource = rows.Select(row => new ListBoxItem
                    {
                        HorizontalContentAlignment = HorizontalAlignment.Stretch,
                        Content = Cells("2*,*", Text(row.Name), Text(row.Column))
                    }).ToArray();
                });
            }
            while (current != _effectiveVersion);
        }
        finally
        {
            _loadingEffective = false;
        }
    }

    private CheckBox PermissionCheck(string name, string action, string permission)
    {
        var check = new CheckBox { Name = name, HorizontalAlignment = HorizontalAlignment.Center };
        AutomationProperties.SetName(check, _language.Format("ObjectPermissionToggle", _language[action], permission));
        return check;
    }

    private Grid Table(ListBox body, string widths, params string[] headings)
    {
        var header = Cells(widths, headings.Select(key =>
        {
            var label = LoginDialog.Label(_language, key);
            label.FontWeight = FontWeight.SemiBold;
            return label;
        }).ToArray());
        var table = new Grid { RowDefinitions = new RowDefinitions("Auto,*") };
        SetRow(body, 1);
        table.Children.AddRange([header, body]);
        return table;
    }

    private static Grid Cells(string widths, params Control[] cells)
    {
        var row = new Grid { ColumnDefinitions = new ColumnDefinitions(widths), ColumnSpacing = 6 };
        for (var index = 0; index < cells.Length; index++)
        {
            SetColumn(cells[index], index);
            row.Children.Add(cells[index]);
        }
        return row;
    }

    internal static string? CombineScript(string? original, string? permissions) => (original, permissions) switch
    {
        (null, _) => permissions,
        (_, null) => original,
        _ => original.TrimEnd() + "\nGO\n" + permissions
    };

    private static TextBlock Text(string? text) => new() { Text = text, TextTrimming = TextTrimming.CharacterEllipsis };
}
