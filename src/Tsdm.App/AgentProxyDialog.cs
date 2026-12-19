using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Markup.Xaml.MarkupExtensions;
using Tsdm.Core;

namespace Tsdm.App;

/// <summary>New Proxy / Proxy Account Properties (P2-013 Proxy Account Properties): General, Principals and
/// References pages on <see cref="TaskDialogWindow{TSession}"/>. OK runs <c>sp_add_proxy</c> or
/// <c>sp_update_proxy</c> plus the subsystem and principal grants in one transaction.</summary>
internal static class AgentProxyDialog
{
    private static readonly Uri GeneralHelpUri = new("https://learn.microsoft.com/ssms/agent/create-a-sql-server-agent-proxy");

    /// <summary>Creates the dialog; <paramref name="proxyName"/> null opens <c>New Proxy Account</c>.</summary>
    public static TaskDialogWindow<IAgentProxySession> Create(
        Localizer language,
        string server,
        string login,
        string? proxyName,
        Func<CancellationToken, Task<TaskDialogSession<IAgentProxySession>>> openSession,
        Action<string>? onApplied = null)
    {
        var general = new AgentProxyGeneralPage(language);
        var principals = new AgentProxyPrincipalsPage(language);
        var references = new AgentProxyReferencesPage(language);
        AgentProxyDefinition? original = null;
        var baseline = new AgentProxyDefinition();
        var loaded = false;

        AgentProxyDefinition Current() => principals.Apply(general.Apply(baseline));

        async Task EnsureLoadedAsync(IAgentProxySession session, CancellationToken token)
        {
            if (loaded)
                return;
            var catalog = await session.LoadCatalogAsync(token);
            if (proxyName is not null)
            {
                original = await session.LoadProxyAsync(proxyName, token)
                    ?? throw new InvalidOperationException(language.Format("AgentProxyNotFound", proxyName));
                baseline = original;
            }
            general.Load(catalog, baseline);
            principals.Load(catalog, baseline);
            references.Load(baseline);
            loaded = true;
        }

        string? Validate() => loaded && AgentProxies.Validate(original, Current()) is { } key ? language[key] : null;

        var workflow = new TaskDialogWorkflow<IAgentProxySession>(
            open: openSession,
            apply: async (session, progress, cancellationToken) =>
            {
                progress.Report(10);
                var edited = Current();
                await session.ExecuteAsync(AgentProxies.BuildScript(original, edited), cancellationToken);
                original = baseline = edited;
                onApplied?.Invoke(edited.Name);
                progress.Report(100);
            },
            hasChanges: () => loaded && (original is null || !Current().Equals(original)),
            script: (_, cancellationToken) =>
            {
                cancellationToken.ThrowIfCancellationRequested();
                return Task.FromResult<string?>(AgentProxies.BuildScript(original, Current()));
            });

        var pages = new TaskDialogPage<IAgentProxySession>[]
        {
            new(language["AgentProxyPageGeneral"], general,
                Load: async (session, token) =>
                {
                    await EnsureLoadedAsync(session, token);
                    general.FocusFirst();
                },
                Validate: Validate, FocusInvalid: general.FocusFirst, HelpUri: GeneralHelpUri),
            new(language["AgentProxyPagePrincipals"], principals, Load: EnsureLoadedAsync, HelpUri: GeneralHelpUri),
            new(language["AgentProxyPageReferences"], references, Load: EnsureLoadedAsync, HelpUri: GeneralHelpUri)
        };

        var window = new TaskDialogWindow<IAgentProxySession>(
            title: proxyName is null ? language["AgentProxyNewTitle"] : language.Format("AgentProxyPropertiesTitle", proxyName),
            server: server,
            login: login,
            pages: pages,
            workflow: workflow,
            helpUri: GeneralHelpUri);
        general.Changed += window.RefreshActionState;
        principals.Changed += window.RefreshActionState;
        return window;
    }

    internal static Grid CheckList(string name) => new()
    {
        Name = name,
        ColumnDefinitions = new ColumnDefinitions("*"),
        RowSpacing = 4
    };
}

/// <summary>General page: Proxy name, Credential name, Description and the subsystems it is active in.</summary>
internal sealed class AgentProxyGeneralPage : ScrollViewer
{
    private readonly TextBox _name = new() { Name = "AgentProxyName", MaxLength = 128 };
    private readonly ComboBox _credential = new() { Name = "AgentProxyCredential", HorizontalAlignment = HorizontalAlignment.Stretch };
    private readonly TextBox _description = new()
    {
        Name = "AgentProxyDescription",
        AcceptsReturn = true,
        TextWrapping = Avalonia.Media.TextWrapping.Wrap,
        MinHeight = 60,
        MaxLength = 512
    };
    private readonly Dictionary<string, CheckBox> _subsystems = new(StringComparer.OrdinalIgnoreCase);
    private bool _syncing;

    public AgentProxyGeneralPage(Localizer language)
    {
        Name = "AgentProxyGeneralPage";
        HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled;
        LoginDialog.Named(language, _name, "AgentProxyNameLabel");
        LoginDialog.Named(language, _credential, "AgentProxyCredentialLabel");
        LoginDialog.Named(language, _description, "AgentProxyDescriptionLabel");

        var form = AgentAlertDialog.Form("Auto,Auto,Auto");
        LoginDialog.Place(form, LoginDialog.Label(language, "AgentProxyNameLabel"), 0, 0);
        LoginDialog.Place(form, _name, 0, 1);
        LoginDialog.Place(form, LoginDialog.Label(language, "AgentProxyCredentialLabel"), 1, 0);
        LoginDialog.Place(form, _credential, 1, 1);
        LoginDialog.Place(form, LoginDialog.Label(language, "AgentProxyDescriptionLabel"), 2, 0);
        LoginDialog.Place(form, _description, 2, 1);

        var subsystems = AgentProxyDialog.CheckList("AgentProxySubsystems");
        foreach (var subsystem in AgentProxies.OfferedSubsystems)
        {
            var check = AgentAlertDialog.Check(language, $"AgentProxySubsystem{subsystem}", $"AgentProxySubsystem{subsystem}");
            check.IsCheckedChanged += (_, _) => OnChanged();
            subsystems.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            LoginDialog.Place(subsystems, check, subsystems.RowDefinitions.Count - 1, 0);
            _subsystems[subsystem] = check;
        }

        Content = new StackPanel
        {
            Spacing = 8,
            Children = { form, AgentAlertGeneralPage.Section(language, "AgentProxyActiveSubsystems", subsystems, "AgentProxySubsystemSection") }
        };
        _name.TextChanged += (_, _) => OnChanged();
        _credential.SelectionChanged += (_, _) => OnChanged();
        _description.TextChanged += (_, _) => OnChanged();
    }

    public event Action? Changed;

    public void Load(AgentProxyCatalog catalog, AgentProxyDefinition proxy)
    {
        _syncing = true;
        try
        {
            _name.Text = proxy.Name;
            _credential.ItemsSource = proxy.CredentialName.Length > 0 && !catalog.Credentials.Contains(proxy.CredentialName, StringComparer.Ordinal)
                ? [proxy.CredentialName, .. catalog.Credentials]
                : catalog.Credentials;
            _credential.SelectedItem = proxy.CredentialName.Length > 0 ? proxy.CredentialName : null;
            _description.Text = proxy.Description;
            foreach (var (subsystem, check) in _subsystems)
                check.IsChecked = proxy.Subsystems.Contains(subsystem, StringComparer.OrdinalIgnoreCase);
        }
        finally
        {
            _syncing = false;
        }
    }

    // Subsystems TSDM does not offer (for example SSIS on a Windows host) are kept as loaded.
    public AgentProxyDefinition Apply(AgentProxyDefinition proxy) => proxy with
    {
        Name = (_name.Text ?? string.Empty).Trim(),
        CredentialName = _credential.SelectedItem as string ?? string.Empty,
        Description = (_description.Text ?? string.Empty).Trim(),
        Subsystems =
        [
            .. proxy.Subsystems.Where(subsystem => !_subsystems.ContainsKey(subsystem)),
            .. _subsystems.Where(pair => pair.Value.IsChecked == true).Select(pair => pair.Key)
        ]
    };

    public void FocusFirst() => _name.Focus();

    private void OnChanged()
    {
        if (!_syncing)
            Changed?.Invoke();
    }
}

/// <summary>Principals page: check boxes for SQL Server logins, server roles and msdb roles that may use the proxy.</summary>
internal sealed class AgentProxyPrincipalsPage : ScrollViewer
{
    private readonly Localizer _language;
    private readonly StackPanel _content = new() { Margin = new Thickness(4), Spacing = 8 };
    private readonly List<(AgentProxyPrincipal Principal, CheckBox Check)> _rows = [];
    private bool _syncing;

    public AgentProxyPrincipalsPage(Localizer language)
    {
        _language = language;
        Name = "AgentProxyPrincipalsPage";
        HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled;
        Content = _content;
    }

    public event Action? Changed;

    public void Load(AgentProxyCatalog catalog, AgentProxyDefinition proxy)
    {
        _syncing = true;
        try
        {
            _rows.Clear();
            _content.Children.Clear();
            var granted = new HashSet<AgentProxyPrincipal>(proxy.Principals);
            foreach (var (kind, titleKey) in new[]
            {
                (AgentProxyPrincipalKind.Login, "AgentProxyLogins"),
                (AgentProxyPrincipalKind.ServerRole, "AgentProxyServerRoles"),
                (AgentProxyPrincipalKind.MsdbRole, "AgentProxyMsdbRoles")
            })
            {
                var names = catalog.Principals.Where(principal => principal.Kind == kind)
                    .Concat(proxy.Principals.Where(principal => principal.Kind == kind))
                    .Distinct().OrderBy(principal => principal.Name, StringComparer.OrdinalIgnoreCase).ToArray();
                var list = AgentProxyDialog.CheckList($"AgentProxy{kind}List");
                foreach (var principal in names)
                {
                    var check = new CheckBox
                    {
                        Name = $"AgentProxy{kind}{_rows.Count}",
                        Content = principal.Name,
                        IsChecked = granted.Contains(principal)
                    };
                    check.IsCheckedChanged += (_, _) =>
                    {
                        if (!_syncing)
                            Changed?.Invoke();
                    };
                    list.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
                    LoginDialog.Place(list, check, list.RowDefinitions.Count - 1, 0);
                    _rows.Add((principal, check));
                }
                if (names.Length == 0)
                {
                    var empty = LoginDialog.Label(_language, "AgentProxyNoPrincipals");
                    empty.Opacity = 0.75;
                    list.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
                    LoginDialog.Place(list, empty, 0, 0);
                }
                _content.Children.Add(AgentAlertGeneralPage.Section(_language, titleKey, list, $"AgentProxy{kind}Section"));
            }
            var note = LoginDialog.Label(_language, "AgentProxySysadminNote");
            note.Opacity = 0.75;
            _content.Children.Add(note);
        }
        finally
        {
            _syncing = false;
        }
    }

    public AgentProxyDefinition Apply(AgentProxyDefinition proxy) => proxy with
    {
        Principals = _rows.Where(row => row.Check.IsChecked == true).Select(row => row.Principal).ToArray()
    };
}

/// <summary>References page: the job steps that run as the proxy (read-only).</summary>
internal sealed class AgentProxyReferencesPage : ScrollViewer
{
    private readonly Localizer _language;
    private readonly Grid _list = new()
    {
        Name = "AgentProxyReferences",
        ColumnDefinitions = new ColumnDefinitions("*,*"),
        ColumnSpacing = 16,
        RowSpacing = 4,
        Margin = new Thickness(4)
    };

    public AgentProxyReferencesPage(Localizer language)
    {
        _language = language;
        Name = "AgentProxyReferencesPage";
        HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled;
        Content = new StackPanel
        {
            Spacing = 8,
            Children = { LoginDialog.Label(language, "AgentProxyReferencesLabel"), _list }
        };
    }

    public void Load(AgentProxyDefinition proxy)
    {
        _list.Children.Clear();
        _list.RowDefinitions.Clear();
        _list.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
        foreach (var (key, column) in new[] { ("AgentProxyJobColumn", 0), ("AgentProxyStepColumn", 1) })
        {
            var header = LoginDialog.Label(_language, key);
            header.FontWeight = Avalonia.Media.FontWeight.SemiBold;
            LoginDialog.Place(_list, header, 0, column);
        }
        if (proxy.References.Count == 0)
        {
            var empty = LoginDialog.Label(_language, "AgentProxyNoReferences");
            empty.Opacity = 0.75;
            _list.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            LoginDialog.Place(_list, empty, 1, 0, 2);
            return;
        }
        for (var i = 0; i < proxy.References.Count; i++)
        {
            _list.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            LoginDialog.Place(_list, new TextBlock { Text = proxy.References[i].JobName }, i + 1, 0);
            LoginDialog.Place(_list, new TextBlock { Text = proxy.References[i].StepName }, i + 1, 1);
        }
    }
}
