using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Dock.Avalonia.Controls;
using Dock.Model.Controls;
using Dock.Model.Core;
using Tsdm.App;
using Tsdm.Core;
using Tsdm.Data;
using Xunit;

namespace Tsdm.UiTests;

/// <summary>P2-004 Registered Servers window, groups and registration dialog (issue #100).</summary>
public sealed partial class RegisteredServersTests : IDisposable
{
    private readonly DirectoryInfo _root = Directory.CreateTempSubdirectory("tsdm-registered-ui-");

    public void Dispose() => _root.Delete(recursive: true);

    private RegisteredServerStore NewStore() => new(new AppPaths(_root.FullName, "", "", ""), _ => { });

    [AvaloniaFact]
    public async Task P2004_01_CtrlAltG_ShowsRegisteredServersWithLocalServerGroups()
    {
        var window = CreateWindow(NewStore(), [], "pw");
        window.Show();
        try
        {
            Assert.True(window.Commands["RegisteredServers"].CanExecute(null));
            window.KeyPress(Key.G, RawInputModifiers.Control | RawInputModifiers.Alt, PhysicalKey.G, "g");
            await WaitUntilAsync(window, () => Factory(window).RegisteredServersView is { IsVisible: true });

            var view = View(window);
            var local = Assert.IsType<TreeViewItem>(view.LocalServerGroupsItem);
            Assert.Equal("Local Server Groups", Avalonia.Automation.AutomationProperties.GetName(local));
            Assert.True(view.FindItem(RegisteredServerNodeKind.DatabaseEngine)!.IsExpanded);
            Assert.True(view.IsAttachedToVisualTree());

            // Tabbed with Object Explorer (P2-004 §4).
            var host = window.GetVisualDescendants().OfType<DockControl>().Single();
            var tools = Descendants((IDock)host.Layout!).OfType<ITool>().ToArray();
            var registered = Assert.Single(tools, tool => tool.Id == ShellDockFactory.RegisteredServersId);
            var explorer = Assert.Single(tools, tool => tool.Id == "Object Explorer");
            Assert.Same(explorer.Owner, registered.Owner);
            Assert.Equal("Registered Servers", registered.Title);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task P2004_02_NewServerRegistration_SavesServerUnderFriendlyName()
    {
        var store = NewStore();
        var window = CreateWindow(store, [], "pw");
        window.Show();
        try
        {
            _ = window.RegisteredServerActions!.NewRegistrationAsync(store.Root);
            var dialog = await WaitForDialogAsync<ConnectDialog>(window);
            Assert.Equal("New Server Registration", dialog.Title);
            Assert.Equal("General", Find<TabItem>(dialog, "LoginTab").Header);
            Assert.True(Find<TabControl>(dialog, "ConnectionOptionsTabs").IsVisible);
            Assert.True(Find<Button>(dialog, "TestRegistration").IsVisible);
            Assert.True(Find<Button>(dialog, "SaveRegistration").IsVisible);
            Assert.DoesNotContain(dialog.GetVisualDescendants().OfType<Button>(),
                button => button.Name is "Connect" or "Options" && button.IsEffectivelyVisible);

            Find<TextBox>(dialog, "ServerName").Text = "srv02,1444";
            Find<TextBox>(dialog, "Login").Text = "sa";
            Flush(window);
            var name = Find<TextBox>(dialog, "RegisteredServerName");
            Assert.Equal("srv02,1444", name.Text);
            name.Text = "Accounts Payable";
            Find<TextBox>(dialog, "RegisteredServerDescription").Text = "AP ledger";
            Click(Find<Button>(dialog, "SaveRegistration"));
            await WaitUntilAsync(window, () => !dialog.IsVisible);

            var server = Assert.Single(store.Root.Servers);
            Assert.Equal(("Accounts Payable", "AP ledger", "srv02,1444", "sa"),
                (server.Name, server.Description, server.Profile.Server, server.Profile.Login));
            Assert.Single(NewStore().Root.Servers);
            Assert.True(window.Commands["RegisteredServers"].CanExecute(null));
            window.Commands["RegisteredServers"].Execute(null);
            await WaitUntilAsync(window, () => View(window).FindItem(RegisteredServerNodeKind.Server, "Accounts Payable") != null);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task P2004_Properties_EditsRegistrationKeepingFriendlyName()
    {
        var store = NewStore();
        var server = store.AddServer(store.Root, "Accounts Payable", "AP", new ConnectionProfile("srv01", "sa"));
        var window = CreateWindow(store, [], "pw");
        window.Show();
        try
        {
            _ = window.RegisteredServerActions!.PropertiesAsync(server.Id);
            var dialog = await WaitForDialogAsync<ConnectDialog>(window);
            Assert.Equal("Edit Server Registration Properties", dialog.Title);
            Assert.Equal("srv01", Find<TextBox>(dialog, "ServerName").Text);
            Assert.Equal("Accounts Payable", Find<TextBox>(dialog, "RegisteredServerName").Text);
            Assert.Equal("AP", Find<TextBox>(dialog, "RegisteredServerDescription").Text);
            Find<TextBox>(dialog, "ServerName").Text = "srv01,1444";
            Flush(window);
            Assert.Equal("Accounts Payable", Find<TextBox>(dialog, "RegisteredServerName").Text);
            Click(Find<Button>(dialog, "SaveRegistration"));
            await WaitUntilAsync(window, () => !dialog.IsVisible);

            var saved = Assert.Single(store.Root.Servers);
            Assert.Equal((server.Id, "Accounts Payable", "srv01,1444"), (saved.Id, saved.Name, saved.Profile.Server));
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task P2004_02_Test_ReportsSuccess()
    {
        var opened = new List<ConnectionProfile>();
        var store = NewStore();
        var window = CreateWindow(store, opened, "pw");
        window.Show();
        try
        {
            _ = window.RegisteredServerActions!.NewRegistrationAsync(store.Root);
            var dialog = await WaitForDialogAsync<ConnectDialog>(window);
            Find<TextBox>(dialog, "ServerName").Text = "srv01";
            Find<TextBox>(dialog, "Login").Text = "sa";
            Find<TextBox>(dialog, "Password").Text = "pw";
            Flush(window);
            Click(Find<Button>(dialog, "TestRegistration"));
            await WaitUntilAsync(window, () => dialog.OwnedWindows.Any(owned => owned.Name == "RegisteredServerTestResult"));

            var result = dialog.OwnedWindows.Single(owned => owned.Name == "RegisteredServerTestResult");
            Assert.Equal("Connection test was successful.", Find<TextBlock>(result, "TestSucceededMessage").Text);
            Assert.Equal("srv01", Assert.Single(opened).Server);
            Assert.True(dialog.IsVisible);
            Assert.Empty(store.Root.Servers);
            result.Close();
            dialog.Close();
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task P2004_02_Test_ReportsTheError()
    {
        var store = NewStore();
        var window = CreateWindow(store, [], "pw");
        window.OpenQuerySession = (_, _, _, _) => throw new ArgumentException("Login failed for user 'sa'.");
        window.Show();
        try
        {
            _ = window.RegisteredServerActions!.NewRegistrationAsync(store.Root);
            var dialog = await WaitForDialogAsync<ConnectDialog>(window);
            Find<TextBox>(dialog, "ServerName").Text = "srv01";
            Find<TextBox>(dialog, "Login").Text = "sa";
            Flush(window);
            Click(Find<Button>(dialog, "TestRegistration"));
            await WaitUntilAsync(window, () => dialog.OwnedWindows.OfType<ErrorDialog>().Any());

            var error = Assert.Single(dialog.OwnedWindows.OfType<ErrorDialog>());
            Assert.Contains(error.GetVisualDescendants().OfType<TextBlock>(),
                block => block.Text?.Contains("Login failed", StringComparison.Ordinal) == true);
            error.Close();
            dialog.Close();
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task P2004_03_NewQuery_WithRememberedPassword_OpensConnectedEditorWithoutConnectDialog()
    {
        var store = NewStore();
        var server = store.AddServer(store.Root, "Accounts Payable", "",
            new ConnectionProfile("srv02", "sa") { Database = "ap", CustomColor = "#1B5E20" });
        var opened = new List<ConnectionProfile>();
        var window = CreateWindow(store, opened, "pw");
        window.Show();
        try
        {
            window.Commands["RegisteredServers"].Execute(null);
            Flush(window);
            var item = Assert.IsType<TreeViewItem>(View(window).FindItem(RegisteredServerNodeKind.Server, "Accounts Payable"));
            item.RaiseEvent(new TappedEventArgs(InputElement.DoubleTappedEvent, null!) { Source = item });
            await WaitUntilAsync(window, () => OpenDocuments(window).Count == 1);

            Assert.Empty(window.OwnedWindows.OfType<ConnectDialog>());
            Assert.Equal("srv02", Assert.Single(opened).Server);
            var document = OpenDocuments(window)[0];
            var state = Assert.IsType<QueryDocument>(document.GetValue(QueryDocument.StateProperty));
            Assert.Equal("srv02", state.Session?.Server);

            // P2-004 AC 7: the registered custom color reaches the editor status bar.
            var view = Assert.IsType<QueryDocumentView>(document.Content);
            Assert.Equal("#1B5E20", view.ActiveCustomColor);
            Assert.Equal(Color.Parse("#1B5E20"), Assert.IsType<SolidColorBrush>(view.StatusBar.Background).Color);
            Assert.Equal(server.Id, store.Root.Servers[0].Id);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task P2004_7_7_NewQueryOnAGroupRunsOnEveryServerAndMergesResultsWithServerName()
    {
        var store = NewStore();
        var group = store.AddGroup(store.Root, "Production", "");
        store.AddServer(group, "Accounts", "", new ConnectionProfile("srv01", "sa"));
        var nested = store.AddGroup(group, "Reporting", "");
        store.AddServer(nested, "Reports", "", new ConnectionProfile("srv02", "sa"));
        var opened = new List<ConnectionProfile>();
        var window = CreateWindow(store, opened, "pw");
        window.Show();
        try
        {
            window.Commands["RegisteredServers"].Execute(null);
            Flush(window);
            var view = View(window);
            var menu = view.BuildContextMenu((RegisteredServerNode)view.FindItem(RegisteredServerNodeKind.Group, "Production")!.Tag!);
            var newQuery = menu.Items.OfType<MenuItem>().Single(item => item.Name == "RegisteredServerNewQuery");
            Assert.True(newQuery.IsEnabled);
            newQuery.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(MenuItem.ClickEvent));
            await WaitUntilAsync(window, () => OpenDocuments(window).Count == 1);

            Assert.Equal(["srv01", "srv02"], opened.Select(profile => profile.Server));
            var document = OpenDocuments(window)[0];
            var state = Assert.IsType<QueryDocument>(document.GetValue(QueryDocument.StateProperty));
            var multi = Assert.IsType<MultiServerQuerySession>(state.Session);
            Assert.Equal("Production", multi.Server);
            Assert.Equal(["Accounts", "Reports"], multi.Members.Select(member => member.Name));
            var editor = Assert.IsType<QueryDocumentView>(document.Content);
            Assert.Equal(MultiServerQuerySession.StatusColor, editor.ActiveCustomColor);

            editor.Editor.Text = "SELECT @@SERVERNAME AS name;";
            await state.ExecuteAsync();
            Flush(window);
            var grid = Assert.Single(editor.ResultsPane.Grids);
            Assert.Equal(["Accounts|srv01", "Reports|srv02"],
                Enumerable.Range(0, grid.RowCount).Select(row => string.Join('|', grid.Store.Read(row).Select(cell => cell ?? "NULL"))));
            if (Environment.GetEnvironmentVariable("TSDM_CAPTURE_P15_DIR") is { Length: > 0 } directory)
            {
                Directory.CreateDirectory(directory);
                window.Width = 1100;
                window.Height = 640;
                foreach (var (variant, suffix) in new[] { (ThemeVariant.Light, "light"), (ThemeVariant.Dark, "dark") })
                {
                    window.RequestedThemeVariant = variant;
                    Flush(window);
                    using var bitmap = new RenderTargetBitmap(new PixelSize(1100, 640), new Vector(96, 96));
                    bitmap.Render(window);
                    bitmap.Save(Path.Combine(directory, $"P-15-group-query-{suffix}.png"), new PngBitmapEncoderOptions());
                }
            }
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task P2004_03_NewQuery_WithoutRememberedPassword_PromptsPrefilledConnectDialog()
    {
        var store = NewStore();
        store.AddServer(store.Root, "Accounts Payable", "", new ConnectionProfile("srv02", "sa"));
        var opened = new List<ConnectionProfile>();
        var window = CreateWindow(store, opened, null);
        window.Show();
        try
        {
            _ = window.RegisteredServerActions!.NewQueryAsync(store.Root.Servers[0]);
            var dialog = await WaitForDialogAsync<ConnectDialog>(window);
            Assert.Equal("Connect to Server", dialog.Title);
            Assert.Equal("srv02", Find<TextBox>(dialog, "ServerName").Text);
            Assert.Equal("sa", Find<TextBox>(dialog, "Login").Text);
            Assert.Empty(opened);
            dialog.Close(false);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task P2004_08_EnterOnServer_ConnectsObjectExplorerWithRememberedPassword()
    {
        var store = NewStore();
        store.AddServer(store.Root, "Accounts Payable", "", new ConnectionProfile("srv02", "sa"));
        var connected = new List<(ConnectionProfile Profile, string Password)>();
        var window = CreateWindow(store, [], "pw");
        window.OpenExplorerSession = (profile, password, _, _) =>
        {
            connected.Add((profile, password));
            return Task.FromResult<IServerSession>(new StubServerSession(profile));
        };
        window.Show();
        try
        {
            window.Commands["RegisteredServers"].Execute(null);
            Flush(window);
            var view = View(window);
            Assert.True(view.Select(RegisteredServerNodeKind.Server, "Accounts Payable"));
            Press(view, Key.Enter);
            await WaitUntilAsync(window, () => window.Explorer.Roots.Count == 1);

            Assert.Empty(window.OwnedWindows.OfType<ConnectDialog>());
            var (profile, password) = Assert.Single(connected);
            Assert.Equal(("srv02", "pw"), (profile.Server, password));
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task P2004_04_GroupsAreCreatedNestedRenamedDeletedAndServersMove()
    {
        var store = NewStore();
        var server = store.AddServer(store.Root, "dev-local", "", new ConnectionProfile("localhost", "sa"));
        var window = CreateWindow(store, [], "pw");
        window.Show();
        try
        {
            window.Commands["RegisteredServers"].Execute(null);
            Flush(window);
            var view = View(window);
            var actions = window.RegisteredServerActions!;

            // Create, then nest.
            await CreateGroupAsync(window, actions.NewGroupAsync(store.Root), "Production", "prod servers");
            var production = Assert.Single(store.Root.Groups);
            Assert.Equal("prod servers", production.Description);
            await CreateGroupAsync(window, actions.NewGroupAsync(production), "Finance", "");
            Assert.Equal("Finance", Assert.Single(production.Groups).Name);
            Assert.NotNull(view.FindItem(RegisteredServerNodeKind.Group, "Finance"));

            // Rename with F2.
            Assert.True(view.Select(RegisteredServerNodeKind.Group, "Finance"));
            Press(view, Key.F2);
            var rename = await WaitForDialogAsync<ChooseNameDialog>(window);
            rename.NameInput.Text = "Money";
            Click(rename.OkButton);
            await WaitUntilAsync(window, () => production.Groups[0].Name == "Money");
            Assert.NotNull(view.FindItem(RegisteredServerNodeKind.Group, "Money"));

            // Move a server between groups with Move To...
            _ = actions.MoveToAsync(server.Id);
            var move = await WaitForDialogAsync<MoveServerRegistrationDialog>(window);
            Assert.True(move.Select(production.Groups[0].Id));
            Flush(move);
            Click(move.OkButton);
            await WaitUntilAsync(window, () => store.Root.Servers.Count == 0);
            Assert.Same(production.Groups[0], store.ParentOf(server.Id));

            // And back with the tree's drag-and-drop path.
            await actions.MoveAsync(server.Id, store.Root);
            Assert.Same(store.Root, store.ParentOf(server.Id));

            // Delete with Del asks first and removes the group with its content.
            store.AddServer(production, "ledger", "", new ConnectionProfile("ledger01", "sa"));
            string? asked = null;
            actions.ConfirmDelete = message =>
            {
                asked = message;
                return Task.FromResult(true);
            };
            Assert.True(view.Select(RegisteredServerNodeKind.Group, "Production"));
            Press(view, Key.Delete);
            await WaitUntilAsync(window, () => store.Root.Groups.Count == 0);
            Assert.Contains("Production", asked, StringComparison.Ordinal);
            Assert.Null(view.FindItem(RegisteredServerNodeKind.Server, "ledger"));
            Assert.NotNull(view.FindItem(RegisteredServerNodeKind.Server, "dev-local"));

            var reloaded = NewStore();
            Assert.Empty(reloaded.Root.Groups);
            Assert.Equal("dev-local", Assert.Single(reloaded.Root.Servers).Name);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void P2004_06_ContextMenusFollowTheSpec()
    {
        var store = NewStore();
        var group = store.AddGroup(store.Root, "Production");
        store.AddServer(group, "srv", "", new ConnectionProfile("srv", "sa"));
        var view = new RegisteredServersView(((DesktopApp)Application.Current!).Language, store);

        var server = view.BuildContextMenu((RegisteredServerNode)view.FindItem(RegisteredServerNodeKind.Server, "srv")!.Tag!);
        Assert.Equal(["RegisteredServerNewQuery", "RegisteredServerObjectExplorer", "-", "RegisteredServerTasks", "-",
            "RegisteredServerDelete", "RegisteredServerRename", "RegisteredServerProperties"], Names(server));
        var tasks = server.Items.OfType<MenuItem>().Single(item => item.Name == "RegisteredServerTasks");
        Assert.Equal(["Move To...", "Import...", "Export..."], tasks.Items.OfType<MenuItem>().Select(item => (string)item.Header!));
        Assert.Equal([true, true, true], tasks.Items.OfType<MenuItem>().Select(item => item.IsEnabled));

        var groupMenu = view.BuildContextMenu((RegisteredServerNode)view.FindItem(RegisteredServerNodeKind.Group, "Production")!.Tag!);
        Assert.Equal(["RegisteredServerNewRegistration", "RegisteredServerNewGroup", "-", "RegisteredServerNewQuery",
            "RegisteredServerObjectExplorer", "-", "RegisteredServerTasks", "-", "RegisteredServerDelete", "RegisteredServerRename",
            "RegisteredServerProperties"], Names(groupMenu));
        Assert.Equal("New Server Registration...", ((MenuItem)groupMenu.Items[0]!).Header);

        static string[] Names(ContextMenu menu) => menu.Items.Select(item => (item as MenuItem)?.Name ?? "-").ToArray();
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task CaptureRegisteredServersScreenshots(bool dark)
    {
        var directory = Environment.GetEnvironmentVariable("TSDM_CAPTURE_P13_SCREENSHOTS");
        if (string.IsNullOrWhiteSpace(directory))
            return;

        var store = NewStore();
        var production = store.AddGroup(store.Root, "Production");
        store.AddServer(production, "Accounts Payable", "AP ledger", new ConnectionProfile("srv01", "sa"));
        store.AddServer(production, "srv02,1444", "", new ConnectionProfile("srv02,1444", "sa"));
        store.AddServer(store.Root, "dev-local", "", new ConnectionProfile("localhost", "sa"));
        var app = Application.Current!;
        var previous = app.RequestedThemeVariant;
        app.RequestedThemeVariant = dark ? ThemeVariant.Dark : ThemeVariant.Light;
        var window = CreateWindow(store, [], null);
        window.Width = 1280;
        window.Height = 800;
        window.Show();
        try
        {
            window.Commands["RegisteredServers"].Execute(null);
            Flush(window);
            var view = View(window);
            view.Tree.SelectedItem = view.FindItem(RegisteredServerNodeKind.Server, "Accounts Payable")!;
            Flush(window);
            Directory.CreateDirectory(directory);
            Save(window, Path.Combine(directory, dark ? "P-13-dark.png" : "P-13-light.png"));

            _ = window.RegisteredServerActions!.PropertiesAsync(store.Root.Groups[0].Servers[0].Id);
            var dialog = await WaitForDialogAsync<ConnectDialog>(window);
            dialog.RequestedThemeVariant = window.ActualThemeVariant;
            Flush(dialog);
            Save(dialog, Path.Combine(directory, dark ? "P-13-dialog-dark.png" : "P-13-dialog-light.png"));
            dialog.Close();
        }
        finally
        {
            window.Close();
            app.RequestedThemeVariant = previous;
        }
    }

    private static async Task CreateGroupAsync(MainWindow window, Task pending, string name, string description)
    {
        var dialog = await WaitForDialogAsync<ServerGroupPropertiesDialog>(window);
        Assert.Equal("New Server Group Properties", dialog.Title);
        dialog.NameInput.Text = name;
        dialog.DescriptionInput.Text = description;
        Click(dialog.OkButton);
        await pending;
    }

    private static MainWindow CreateWindow(RegisteredServerStore store, List<ConnectionProfile> opened, string? rememberedPassword) =>
        new()
        {
            RegisteredServers = store,
            PasswordStore = new FixedPasswordStore(rememberedPassword),
            ConnectionExperienceOverride = ConnectionExperienceOption.Classic,
            OpenQuerySession = (profile, _, _, _) =>
            {
                opened.Add(profile);
                return Task.FromResult<IQuerySession>(new StubSession(profile));
            }
        };

    private static ShellDockFactory Factory(MainWindow window) =>
        (ShellDockFactory)window.GetVisualDescendants().OfType<DockControl>().Single().Factory!;

    private static RegisteredServersView View(MainWindow window) => Assert.IsType<RegisteredServersView>(Factory(window).RegisteredServersView);

    private static IReadOnlyList<Dock.Model.Avalonia.Controls.Document> OpenDocuments(MainWindow window)
    {
        var host = window.GetVisualDescendants().OfType<DockControl>().Single();
        return ((ShellDockFactory)host.Factory!).GetOpenDocuments((IRootDock)host.Layout!);
    }

    private static IEnumerable<IDockable> Descendants(IDock dock)
    {
        foreach (var child in dock.VisibleDockables ?? [])
        {
            yield return child;
            if (child is IDock nested)
            {
                foreach (var inner in Descendants(nested))
                    yield return inner;
            }
        }
    }

    private static void Press(RegisteredServersView view, Key key) =>
        view.Tree.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = key, Source = view.Tree });

    private static T Find<T>(Window window, string name) where T : Control =>
        Assert.Single(window.GetVisualDescendants().OfType<T>(), control => control.Name == name);

    private static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

    private static async Task<T> WaitForDialogAsync<T>(MainWindow window) where T : Window
    {
        await WaitUntilAsync(window, () => window.OwnedWindows.OfType<T>().Any(dialog => dialog.IsVisible));
        var dialog = window.OwnedWindows.OfType<T>().First(candidate => candidate.IsVisible);
        Flush(dialog);
        return dialog;
    }

    private static void Save(TopLevel target, string path)
    {
        Dispatcher.UIThread.RunJobs();
        target.UpdateLayout();
        using var bitmap = new RenderTargetBitmap(PixelSize.FromSize(target.ClientSize, 1), new Vector(96, 96));
        bitmap.Render(target);
        bitmap.Save(path, new PngBitmapEncoderOptions());
    }

    private static void Flush(Window window)
    {
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        Dispatcher.UIThread.RunJobs();
    }

    private static async Task WaitUntilAsync(Window window, Func<bool> condition)
    {
        for (var i = 0; i < 80 && !condition(); i++)
        {
            Flush(window);
            await Task.Delay(25);
        }
        Flush(window);
        Assert.True(condition());
    }

    private sealed class FixedPasswordStore(string? password) : IConnectionPasswordStore
    {
        public Task<bool> IsAvailableAsync() => Task.FromResult(password != null);

        public Task<string?> ReadAsync(ConnectionPasswordKey key, CancellationToken cancellationToken) =>
            Task.FromResult(password);

        public Task<bool> SaveAsync(ConnectionPasswordKey key, string? value, string label, CancellationToken cancellationToken = default) =>
            Task.FromResult(true);
    }

    private sealed class StubServerSession(ConnectionProfile profile) : IServerSession
    {
        public ConnectionProfile Profile { get; } = profile;
        public ServerFacts Facts { get; } = new(profile.Server, "16.0.4135", profile.Login, Database: "master");

        public Task<ServerFacts> RefreshFactsAsync(CancellationToken cancellationToken = default) => Task.FromResult(Facts);

        public Task<IQuerySession> OpenQuerySessionAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult<IQuerySession>(new StubSession(Profile));

        public Task<IQuerySession> OpenQuerySessionAsync(string database, CancellationToken cancellationToken = default) =>
            OpenQuerySessionAsync(cancellationToken);

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }

    private sealed class StubSession(ConnectionProfile profile) : IQuerySession
    {
        public string Server => profile.Server;
        public string Login => profile.Login;
        public int Spid => 60;
        public string Database => string.IsNullOrEmpty(profile.Database) ? "master" : profile.Database;
        public ConnectionProfile? Profile => profile;

        public Task<IQuerySession> OpenSiblingAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult<IQuerySession>(new StubSession(profile));

        // One result set naming the server, so multi-server merging can be seen (P-15).
        public Task<BatchResult> ExecuteAsync(string sql, Action<BatchEvent> receive, CancellationToken cancellationToken = default)
        {
            receive(new BatchEvent.Columns(0, [new ResultColumn("name", "nvarchar", false)]));
            receive(new BatchEvent.Row(0, [profile.Server]));
            receive(new BatchEvent.SetEnd(0));
            receive(new BatchEvent.BatchEnd(true));
            return Task.FromResult(new BatchResult(BatchOutcome.Succeeded, true));
        }

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
