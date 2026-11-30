using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Dock.Avalonia.Controls;
using Dock.Model.Avalonia.Controls;
using Tsdm.App;
using Tsdm.Core;
using Tsdm.Data;
using Xunit;

namespace Tsdm.UiTests;

public class QueryConnectionTests
{
    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task C07_DLG001_14_QE007_7_8_CustomColorFollowsExplorerAndIsIsolatedForDirectQuery(bool dark)
    {
        var directory = Directory.CreateTempSubdirectory("tsdm-color-history-");
        var paths = new AppPaths(directory.FullName, "", "", "");
        var history = new ConnectionHistory(paths, _ => { });
        var app = Application.Current!;
        var previousTheme = app.RequestedThemeVariant;
        app.RequestedThemeVariant = dark ? ThemeVariant.Dark : ThemeVariant.Light;
        var window = new MainWindow(history: history)
        {
            Width = 1100,
            Height = 700,
            OpenExplorerSession = (profile, _, _, _) =>
                Task.FromResult<IServerSession>(new FakeExplorerServer(profile, ["Sales"], firstSpid: 60)),
            OpenQuerySession = (profile, _, _, _) => Task.FromResult<IQuerySession>(
                new FakeQuerySession { Profile = profile, Server = profile.Server, Login = profile.Login })
        };
        window.Show();
        try
        {
            var dock = FindDock(window);
            var menu = Assert.Single(window.GetVisualDescendants().OfType<Menu>());
            var file = MenuItemNamed(menu, "FileMenu");
            RunMenuItem(MenuItemNamed(file, "ConnectObjectExplorer"));
            var explorerDialog = await WaitForDialogAsync<ConnectDialog>(window);
            FindControl<TextBox>(explorerDialog, "ServerName").Text = "srv-color";
            FindControl<TextBox>(explorerDialog, "Login").Text = "sql-user";
            ShowConnectionProperties(explorerDialog);
            var select = FindControl<Button>(explorerDialog, "SelectCustomColor");
            Assert.False(select.IsEnabled);
            FindControl<CheckBox>(explorerDialog, "UseCustomColor").IsChecked = true;
            Assert.True(select.IsEnabled);

            var picker = await OpenColorPicker(explorerDialog);
            Capture(picker, "picker");
            ChooseHex(picker, "#FF0000");
            AssertColor(Colors.Red, FindControl<Border>(explorerDialog, "CustomColorPreview").Background);
            Capture(explorerDialog, "preview");
            ClickButton(explorerDialog, "Connect");
            await WaitUntilAsync(() => window.Explorer.Roots.Count == 1);
            var persistedHistory = new ConnectionHistory(paths, _ => { });
            persistedHistory.Reload();
            Assert.Equal("#FF0000", Assert.Single(persistedHistory.Entries).CustomColor);

            var first = await OpenFromExplorer(1);
            var second = await OpenFromExplorer(2);
            AssertStatusBar(first, Colors.Red, Colors.Black);
            AssertStatusBar(second, Colors.Red, Colors.Black);
            Capture(window, "editor");

            var newMenu = MenuItemNamed(file, "NewMenu");
            RunMenuItem(MenuItemNamed(newMenu, "DatabaseEngineQuery"));
            var queryDialog = await WaitForDialogAsync<ConnectDialog>(window);
            ShowConnectionProperties(queryDialog);
            var preview = FindControl<Border>(queryDialog, "CustomColorPreview");
            AssertColor(Colors.Red, preview.Background);

            picker = await OpenColorPicker(queryDialog);
            var palette = picker.GetVisualDescendants().OfType<ListBox>()
                .Single(box => box.Items.OfType<Color>().Any());
            palette.SelectedIndex = 0;
            Assert.Equal(Assert.IsType<Color>(palette.SelectedItem), FindControl<ColorView>(picker, "ConnectionColorView").Color);
            ClickButton(picker, "CancelConnectionColor");
            AssertColor(Colors.Red, preview.Background);

            picker = await OpenColorPicker(queryDialog);
            ChooseHex(picker, "#152A45");
            ClickButton(queryDialog, "Connect");
            await WaitUntilAsync(() => dock.VisibleDockables?.Count == 3);
            Update(window);

            var direct = Assert.IsType<Document>(dock.ActiveDockable);
            AssertStatusBar(direct, Color.Parse("#152A45"), Colors.White);
            AssertStatusBar(first, Colors.Red, Colors.Black);
            AssertStatusBar(second, Colors.Red, Colors.Black);
            AssertStatusBar(await OpenFromExplorer(4), Colors.Red, Colors.Black);

            async Task<Document> OpenFromExplorer(int count)
            {
                window.Commands[ObjectExplorerContextMenuBuilder.NewQueryCommandName].Execute(null);
                await WaitUntilAsync(() => dock.VisibleDockables?.Count == count);
                Update(window);
                return Assert.IsType<Document>(dock.ActiveDockable);
            }
        }
        finally
        {
            window.Close();
            app.RequestedThemeVariant = previousTheme;
            directory.Delete(recursive: true);
        }

        void Capture(Window target, string subject)
        {
            if (Environment.GetEnvironmentVariable("TSDM_CAPTURE_C07_DIR") is not { Length: > 0 } output)
                return;

            Update(target);
            Directory.CreateDirectory(output);
            using var bitmap = new RenderTargetBitmap(PixelSize.FromSize(target.ClientSize, 1), new Vector(96, 96));
            bitmap.Render(target);
            bitmap.Save(Path.Combine(output, $"C-07-{subject}-{(dark ? "dark" : "light")}.png"), new PngBitmapEncoderOptions());
        }

        static void ShowConnectionProperties(ConnectDialog dialog)
        {
            ClickButton(dialog, "Options");
            FindControl<TabControl>(dialog, "ConnectionOptionsTabs").SelectedIndex = 1;
            Update(dialog);
        }

        static async Task<Window> OpenColorPicker(ConnectDialog dialog)
        {
            ClickButton(dialog, "SelectCustomColor");
            var picker = await WaitForDialogAsync<Window>(dialog, child => child.Name == "ConnectionColorPicker");
            Update(picker);
            return picker;
        }

        static void ChooseHex(Window picker, string hex)
        {
            var view = FindControl<ColorView>(picker, "ConnectionColorView");
            Assert.Equal((int)ColorViewTab.Palette, view.SelectedIndex);
            var tabs = FindControl<TabControl>(picker, "PART_TabControl");
            var components = Assert.IsType<TabItem>(tabs.Items[(int)ColorViewTab.Components]);
            Assert.Equal("Color components", AutomationProperties.GetName(components));
            tabs.SelectedItem = components;
            Update(picker);
            var input = FindControl<TextBox>(picker, "PART_HexTextBox");
            Assert.Equal("Hexadecimal color", AutomationProperties.GetName(input));
            Assert.True(input.Focus());
            input.Text = hex;
            Assert.True(FindControl<Button>(picker, "ApplyConnectionColor").Focus());
            Assert.Equal(Color.Parse(hex), view.Color);
            ClickButton(picker, "ApplyConnectionColor");
        }

        static MenuItem MenuItemNamed(ItemsControl parent, string name) =>
            Assert.Single(parent.Items.OfType<MenuItem>(), item => item.Name == name);

        static void RunMenuItem(MenuItem item)
        {
            Assert.True(item.Command!.CanExecute(item.CommandParameter));
            item.Command.Execute(item.CommandParameter);
        }

        static void AssertStatusBar(Document tab, Color background, Color foreground)
        {
            var view = Assert.IsType<QueryDocumentView>(tab.Content);
            AssertColor(background, view.StatusBar.Background);
            AssertColor(foreground, view.Status.Foreground);
            AssertColor(foreground, view.ServerStatus.Foreground);
            AssertColor(foreground, view.LoginStatus.Foreground);
            AssertColor(foreground, view.DatabaseStatus.Foreground);
        }

        static void AssertColor(Color expected, IBrush? brush) =>
            Assert.Equal(expected, Assert.IsAssignableFrom<ISolidColorBrush>(brush).Color);
    }

    [AvaloniaFact]
    public async Task QE005_1_ConnectionSubmenuListsItemsInOrderAndUpdatesEnabledStates()
    {
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var session = new FakeQuerySession
        {
            OnExecute = async (_, ct) =>
            {
                started.TrySetResult();
                await release.Task.WaitAsync(ct);
            }
        };
        var window = new MainWindow { ServerConnection = _ => Task.FromResult<IQuerySession>(session) };
        window.Show();
        try
        {
            var dock = FindDock(window);
            var tab = OpenQuery(window, dock);
            var queryDoc = State(tab);
            var editor = Assert.IsType<QueryDocumentView>(tab.Content).Editor;
            editor.Text = "SELECT 1;";
            editor.TextArea.Focus();
            Update(window);

            // Both Query ▸ Connection ▸ and editor context menu ▸ Connection ▸ list the 4 items in order.
            var mainMenu = Assert.Single(window.GetVisualDescendants().OfType<Menu>());
            var queryMenu = mainMenu.Items.OfType<MenuItem>().Single(item => item.Name == "QueryMenu");
            var menuConnection = queryMenu.Items.OfType<MenuItem>().Single(item => item.Name == "QueryConnectionMenu");
            var contextConnection = Assert.IsType<QueryEditorContextMenu>(editor.ContextMenu)
                .Items.OfType<MenuItem>().Single(item => item.Name == "QueryConnectionMenu");

            string[] expectedNames = ["ConnectQuery", "DisconnectQuery", "DisconnectAllQueries", "ChangeConnection"];
            string[] expectedLabels = ["Connect...", "Disconnect", "Disconnect All Queries", "Change Connection..."];

            foreach (var submenu in new[] { menuConnection, contextConnection })
            {
                var items = submenu.Items.OfType<MenuItem>().ToArray();
                Assert.Equal(expectedNames, items.Select(item => item.Name).ToArray());
                Assert.Equal(expectedLabels, items.Select(item => item.Header?.ToString()).ToArray());
            }

            // Connected & idle: Connect disabled; Disconnect, Disconnect All Queries, Change Connection enabled.
            Assert.False(window.Commands["ConnectQuery"].CanExecute(null));
            Assert.True(window.Commands["DisconnectQuery"].CanExecute(null));
            Assert.True(window.Commands["DisconnectAllQueries"].CanExecute(null));
            Assert.True(window.Commands["ChangeConnection"].CanExecute(null));

            // While executing: per-editor connection commands disable; Disconnect All Queries stays enabled.
            window.Commands["ExecuteQuery"].Execute(null);
            await started.Task.WaitAsync(TimeSpan.FromSeconds(5));
            Update(window);
            Assert.False(window.Commands["ConnectQuery"].CanExecute(null));
            Assert.False(window.Commands["DisconnectQuery"].CanExecute(null));
            Assert.True(window.Commands["DisconnectAllQueries"].CanExecute(null));
            Assert.False(window.Commands["ChangeConnection"].CanExecute(null));

            release.SetResult();
            await WaitUntilAsync(() => !queryDoc.IsExecuting);
            Update(window);

            // Disconnected: Connect and Change Connection enabled; Disconnect and Disconnect All Queries disabled.
            Assert.True(await queryDoc.DisconnectAsync());
            Update(window);
            Assert.True(window.Commands["ConnectQuery"].CanExecute(null));
            Assert.False(window.Commands["DisconnectQuery"].CanExecute(null));
            Assert.False(window.Commands["DisconnectAllQueries"].CanExecute(null));
            Assert.True(window.Commands["ChangeConnection"].CanExecute(null));
        }
        finally
        {
            release.TrySetResult();
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task QE005_2_NewQueryFromObjectExplorerDatabaseNodeUsesThatDatabaseAndDistinctSpid()
    {
        var explorerServer = new FakeExplorerServer(new ConnectionProfile("srv-oe", "sa"), ["Sales", "Analytics"], firstSpid: 60);
        var existingEditorSession = new FakeQuerySession { Server = "srv-other", Login = "sa", Database = "master", Spid = 51 };
        var window = new MainWindow
        {
            ServerConnection = _ => Task.FromResult<IQuerySession>(existingEditorSession)
        };
        window.Show();
        try
        {
            var dock = FindDock(window);
            // Open an unrelated active query editor first so OE database node must override it when OE is focused.
            var firstTab = OpenQuery(window, dock);
            Assert.Equal("SQLQuery1.sql - srv-other.master (sa (51))", firstTab.Title);

            var (serverNode, added) = window.Explorer.ConnectServer(explorerServer, key => key, "{0} ({1})");
            Assert.True(added);
            var databasesFolder = serverNode.Children.Single(node => node.FolderKind == ObjectExplorerFolderKind.Databases);
            databasesFolder.IsExpanded = true;
            await WaitUntilAsync(() => databasesFolder.Children.Any(node => node.DatabaseName == "Sales"));
            Update(window);

            var salesNode = databasesFolder.Children.Single(node => node.DatabaseName == "Sales");
            var explorerView = Assert.Single(window.GetVisualDescendants().OfType<ObjectExplorerView>());
            window.Explorer.SelectedNode = salesNode;
            explorerView.Tree.Focus();
            Update(window);

            window.Commands["NewQuery"].Execute(null);
            await WaitUntilAsync(() => dock.VisibleDockables?.Count == 2);
            Update(window);

            var salesTab1 = Assert.IsType<Document>(dock.ActiveDockable);
            var salesSession1 = State(salesTab1).Session!;
            Assert.Equal("srv-oe", salesSession1.Server);
            Assert.Equal("Sales", salesSession1.Database);
            Assert.Equal("Sales", State(salesTab1).SelectedDatabase);
            Assert.NotEqual(existingEditorSession.Spid, salesSession1.Spid);
            Assert.Equal($"SQLQuery2.sql - srv-oe.Sales (sa ({salesSession1.Spid}))", salesTab1.Title);

            // Opening a second editor from the same database node yields another distinct SPID.
            explorerView.Tree.Focus();
            Update(window);
            window.Commands["NewQuery"].Execute(null);
            await WaitUntilAsync(() => dock.VisibleDockables?.Count == 3);
            Update(window);

            var salesTab2 = Assert.IsType<Document>(dock.ActiveDockable);
            var salesSession2 = State(salesTab2).Session!;
            Assert.Equal("Sales", salesSession2.Database);
            Assert.NotEqual(salesSession1.Spid, salesSession2.Spid);
            Assert.NotEqual(existingEditorSession.Spid, salesSession2.Spid);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task QE005_6_DisconnectUpdatesTitleEmptiesSelectorAndExecuteOpensConnectDialog()
    {
        var initial = new FakeQuerySession
        {
            Server = "srv01",
            Login = "sa",
            Database = "Sales",
            Spid = 57,
            Profile = new ConnectionProfile("srv01", "sa") { Database = "Sales" }
        };
        var reconnected = new FakeQuerySession
        {
            Server = "srv01",
            Login = "sa",
            Database = "Sales",
            Spid = 72,
            Profile = new ConnectionProfile("srv01", "sa") { Database = "Sales" }
        };
        var window = new MainWindow
        {
            ServerConnection = _ => Task.FromResult<IQuerySession>(initial),
            OpenQuerySession = (_, _, _, _) => Task.FromResult<IQuerySession>(reconnected)
        };
        window.Show();
        try
        {
            var dock = FindDock(window);
            var tab = OpenQuery(window, dock);
            var queryDoc = State(tab);
            var view = Assert.IsType<QueryDocumentView>(tab.Content);
            queryDoc.SetAvailableDatabases(["master", "Sales"]);
            view.Editor.Text = "SELECT 1;";
            Update(window);

            Assert.Equal("SQLQuery1.sql - srv01.Sales (sa (57))", tab.Title);
            Assert.Equal("Sales", queryDoc.SelectedDatabase);
            Assert.Equal(["master", "Sales"], queryDoc.AvailableDatabases);
            Assert.Equal("Connected. (1/1)", view.Status.Text);

            // Disconnect via command.
            window.Commands["DisconnectQuery"].Execute(null);
            await WaitUntilAsync(() => queryDoc.Session == null);
            Update(window);

            Assert.True(initial.Disposed);
            Assert.Equal("SQLQuery1.sql - not connected", tab.Title);
            Assert.Null(queryDoc.SelectedDatabase);
            Assert.Empty(queryDoc.AvailableDatabases);
            Assert.Equal("Disconnected.", view.Status.Text);
            Assert.Equal(string.Empty, view.ServerStatus.Text);
            Assert.Equal(string.Empty, view.LoginStatus.Text);
            Assert.Equal(string.Empty, view.DatabaseStatus.Text);

            // Execute on disconnected editor opens ConnectDialog pre-filled with last parameters and runs on Connect.
            var executeTask = queryDoc.ExecuteAsync();
            var dialog = await WaitForDialogAsync<ConnectDialog>(window);
            Assert.Equal("srv01", FindControl<TextBox>(dialog, "ServerName").Text);
            Assert.Equal("sa", FindControl<TextBox>(dialog, "Login").Text);
            ClickButton(dialog, "Connect");

            await executeTask;
            Update(window);

            Assert.Same(reconnected, queryDoc.Session);
            Assert.Equal("SQLQuery1.sql - srv01.Sales (sa (72))", tab.Title);
            Assert.Equal("SELECT 1;", reconnected.LastSql);
            Assert.Equal("Query executed successfully.", view.Status.Text);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task QE005_7_ChangeConnectionKeepsTextAndUpdatesTitleStatusBarAndColor()
    {
        var original = new FakeQuerySession
        {
            Server = "srv01",
            Login = "sa",
            Database = "Sales",
            Spid = 57,
            Profile = new ConnectionProfile("srv01", "sa") { Database = "Sales", CustomColor = "#1B5E20" }
        };
        var replacement = new FakeQuerySession
        {
            Server = "srv02",
            Login = "admin",
            Database = "Billing",
            Spid = 91,
            Profile = new ConnectionProfile("srv02", "admin") { Database = "Billing", CustomColor = "#FFF176" }
        };
        var window = new MainWindow
        {
            ServerConnection = _ => Task.FromResult<IQuerySession>(original),
            OpenQuerySession = (_, _, _, _) => Task.FromResult<IQuerySession>(replacement)
        };
        window.Show();
        try
        {
            var dock = FindDock(window);
            var tab = OpenQuery(window, dock);
            var queryDoc = State(tab);
            var view = Assert.IsType<QueryDocumentView>(tab.Content);
            view.Editor.Text = "SELECT 42;";
            Update(window);

            // Initial custom dark green color uses white foreground.
            Assert.Equal("#1B5E20", view.ActiveCustomColor);
            Assert.Equal(Color.Parse("#1B5E20"), Assert.IsType<SolidColorBrush>(view.StatusBar.Background).Color);
            Assert.Equal(Colors.White, Assert.IsType<SolidColorBrush>(view.Status.Foreground).Color);

            // Cancel Change Connection leaves everything unchanged.
            var canceledTask = queryDoc.ChangeConnectionAsync();
            var cancelDialog = await WaitForDialogAsync<ConnectDialog>(window);
            Assert.Equal("srv01", FindControl<TextBox>(cancelDialog, "ServerName").Text);
            Assert.Equal("sa", FindControl<TextBox>(cancelDialog, "Login").Text);
            ClickButton(cancelDialog, "Cancel");
            Assert.False(await canceledTask);
            Assert.Same(original, queryDoc.Session);
            Assert.False(original.Disposed);

            // Confirm Change Connection to srv02 with bright yellow color.
            var changeTask = queryDoc.ChangeConnectionAsync();
            var dialog = await WaitForDialogAsync<ConnectDialog>(window);
            FindControl<TextBox>(dialog, "ServerName").Text = "srv02";
            FindControl<TextBox>(dialog, "Login").Text = "admin";
            ClickButton(dialog, "Connect");
            Assert.True(await changeTask);
            Update(window);

            Assert.True(original.Disposed);
            Assert.Same(replacement, queryDoc.Session);
            Assert.Equal("SELECT 42;", view.Editor.Text);
            Assert.Equal("SQLQuery1.sql - srv02.Billing (admin (91))", tab.Title);
            Assert.Equal("SQLQuery1.sql - srv02.Billing* - TSDM", window.Title);
            Assert.Equal("Connected. (1/1)", view.Status.Text);
            Assert.Equal("srv02", view.ServerStatus.Text);
            Assert.Equal("admin (91)", view.LoginStatus.Text);
            Assert.Equal("Billing", view.DatabaseStatus.Text);
            Assert.Equal("#FFF176", view.ActiveCustomColor);
            Assert.Equal(Color.Parse("#FFF176"), Assert.IsType<SolidColorBrush>(view.StatusBar.Background).Color);
            Assert.Equal(Colors.Black, Assert.IsType<SolidColorBrush>(view.Status.Foreground).Color);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task QE005_8_DisconnectAllQueriesDisconnectsIdleEditorsSkipsExecutingAndKeepsObjectExplorerConnected()
    {
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var explorerServer = new FakeExplorerServer(new ConnectionProfile("srv-oe", "sa"), ["Sales"], firstSpid: 60);
        var window = new MainWindow();
        window.Show();
        try
        {
            window.Explorer.ConnectServer(explorerServer, key => key, "{0} ({1})");
            var dock = FindDock(window);

            var tab1 = OpenQuery(window, dock);
            var tab2 = OpenQuery(window, dock);
            var tab3 = OpenQuery(window, dock);
            var doc1 = State(tab1);
            var doc2 = State(tab2);
            var doc3 = State(tab3);

            Assert.Equal(60, doc1.Session!.Spid);
            Assert.IsType<QueryDocumentView>(tab3.Content).Editor.Text = "SELECT 1;";
            var executingSession = Assert.IsType<FakeQuerySession>(doc3.Session);
            executingSession.OnExecute = async (_, ct) =>
            {
                started.TrySetResult();
                await release.Task.WaitAsync(ct);
            };

            window.Commands["ExecuteQuery"].Execute(null);
            await started.Task.WaitAsync(TimeSpan.FromSeconds(5));
            Update(window);

            Assert.True(window.Commands["DisconnectAllQueries"].CanExecute(null));
            window.Commands["DisconnectAllQueries"].Execute(null);
            await WaitUntilAsync(() => doc1.Session == null && doc2.Session == null);
            Update(window);

            // Idle editors disconnected; executing editor still connected; Object Explorer untouched.
            Assert.Null(doc1.Session);
            Assert.Null(doc2.Session);
            Assert.Equal("SQLQuery1.sql - not connected", tab1.Title);
            Assert.Equal("SQLQuery2.sql - not connected", tab2.Title);
            Assert.NotNull(doc3.Session);
            Assert.True(doc3.IsExecuting);
            Assert.Single(window.Explorer.Roots);
            Assert.False(explorerServer.Disposed);

            release.SetResult();
            await WaitUntilAsync(() => !doc3.IsExecuting);
        }
        finally
        {
            release.TrySetResult();
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task QE005_10_DisconnectWithOpenTransactionPromptsAndHandlesCommitRollbackAndCancel()
    {
        var session1 = new FakeQuerySession { Spid = 57, OpenTransactionCount = 1 };
        var session2 = new FakeQuerySession { Spid = 58, OpenTransactionCount = 1 };
        var replacement = new FakeQuerySession { Server = "srv02", Spid = 90 };
        var window = new MainWindow
        {
            ServerConnection = _ => Task.FromResult<IQuerySession>(session1),
            OpenQuerySession = (_, _, _, _) => Task.FromResult<IQuerySession>(replacement)
        };
        window.Show();
        try
        {
            var dock = FindDock(window);
            var tab1 = OpenQuery(window, dock);
            var doc1 = State(tab1);

            // 1. Cancel on uncommitted-transaction prompt keeps the connection open.
            var cancelDisconnect = doc1.DisconnectAsync();
            var dialog1 = await WaitForDialogAsync<Window>(window, w => w.Name == "UncommittedTransactionsDialog");
            ClickButton(dialog1, "Cancel");
            Assert.False(await cancelDisconnect);
            Assert.Same(session1, doc1.Session);
            Assert.Equal(0, session1.CommitCount);
            Assert.False(session1.Disposed);

            // 2. Cancel during Change Connection disposes the replacement and keeps the original session.
            var cancelChange = doc1.ChangeConnectionAsync();
            var connectDlg = await WaitForDialogAsync<ConnectDialog>(window);
            ClickButton(connectDlg, "Connect");
            var txDlg = await WaitForDialogAsync<Window>(window, w => w.Name == "UncommittedTransactionsDialog");
            ClickButton(txDlg, "Cancel");
            Assert.False(await cancelChange);
            Assert.Same(session1, doc1.Session);
            Assert.True(replacement.Disposed);
            Assert.False(session1.Disposed);

            // 3. Yes commits open transactions before disconnecting.
            var commitDisconnect = doc1.DisconnectAsync();
            var dialog2 = await WaitForDialogAsync<Window>(window, w => w.Name == "UncommittedTransactionsDialog");
            ClickButton(dialog2, "Yes");
            Assert.True(await commitDisconnect);
            Assert.Null(doc1.Session);
            Assert.Equal(1, session1.CommitCount);
            Assert.True(session1.Disposed);

            // 4. No disconnects without committing (rolling back on close).
            window.ServerConnection = _ => Task.FromResult<IQuerySession>(session2);
            var tab2 = OpenQuery(window, dock);
            var doc2 = State(tab2);
            var rollbackDisconnect = doc2.DisconnectAsync();
            var dialog3 = await WaitForDialogAsync<Window>(window, w => w.Name == "UncommittedTransactionsDialog");
            ClickButton(dialog3, "No");
            Assert.True(await rollbackDisconnect);
            Assert.Null(doc2.Session);
            Assert.Equal(0, session2.CommitCount);
            Assert.True(session2.Disposed);
        }
        finally { window.Close(); }
    }

    private static DocumentDock FindDock(MainWindow window)
    {
        var host = Assert.Single(window.GetVisualDescendants().OfType<DockControl>());
        return Assert.IsType<DocumentDock>(host.Factory!.FindDockable(host.Layout!, item => item.Id == "documents"));
    }

    private static Document OpenQuery(MainWindow window, DocumentDock dock)
    {
        window.Commands["NewQuery"].Execute(null);
        Update(window);
        return Assert.IsType<Document>(dock.ActiveDockable);
    }

    private static QueryDocument State(Document tab) => tab.GetValue(QueryDocument.StateProperty)!;

    private static void Update(Window window)
    {
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
    }

    private static async Task WaitUntilAsync(Func<bool> condition)
    {
        var deadline = DateTime.UtcNow.AddSeconds(5);
        while (!condition())
        {
            Assert.True(DateTime.UtcNow < deadline, "Timed out waiting for condition.");
            Dispatcher.UIThread.RunJobs();
            await Task.Delay(10);
        }
    }

    private static async Task<TWindow> WaitForDialogAsync<TWindow>(Window owner, Func<TWindow, bool>? predicate = null)
        where TWindow : Window
    {
        TWindow? found = null;
        await WaitUntilAsync(() =>
        {
            found = owner.OwnedWindows.OfType<TWindow>()
                .FirstOrDefault(w => w.IsVisible && (predicate == null || predicate(w)));
            return found != null;
        });
        return found!;
    }

    private static TControl FindControl<TControl>(Window window, string name) where TControl : Control =>
        window.GetVisualDescendants().OfType<TControl>().Single(c => c.Name == name);

    private static void ClickButton(Window window, string name)
    {
        var button = FindControl<Button>(window, name);
        button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Dispatcher.UIThread.RunJobs();
    }

    private sealed class FakeQuerySession : IQuerySession
    {
        public string Server { get; set; } = "srv01";
        public string Login { get; set; } = "sa";
        public int Spid { get; set; } = 57;
        public string Database { get; set; } = "Sales";
        public ConnectionProfile? Profile { get; set; }
        public string? CustomColor => Profile?.CustomColor;
        public int OpenTransactionCount { get; set; }
        public int CommitCount { get; private set; }
        public bool Disposed { get; private set; }
        public string? LastSql { get; private set; }
        public Func<Action<BatchEvent>, CancellationToken, Task>? OnExecute { get; set; }

        public Task<IQuerySession> OpenSiblingAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult<IQuerySession>(new FakeQuerySession
            {
                Server = Server,
                Login = Login,
                Spid = Spid + 1,
                Database = Database,
                Profile = Profile
            });

        public Task<int?> GetOpenTransactionCountAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult<int?>(OpenTransactionCount);

        public Task CommitTransactionsAsync(CancellationToken cancellationToken = default)
        {
            CommitCount++;
            OpenTransactionCount = 0;
            return Task.CompletedTask;
        }

        public async Task<BatchResult> ExecuteAsync(string sql, Action<BatchEvent> receive,
            CancellationToken cancellationToken = default)
        {
            LastSql = sql;
            if (OnExecute != null)
                await OnExecute(receive, cancellationToken);
            return new BatchResult(BatchOutcome.Succeeded, true);
        }

        public ValueTask DisposeAsync()
        {
            Disposed = true;
            return ValueTask.CompletedTask;
        }
    }

    private sealed class FakeExplorerServer(ConnectionProfile profile, string[] databases, int firstSpid) : IServerSession
    {
        private int _nextSpid = firstSpid;
        public ConnectionProfile Profile { get; } = profile;
        public ServerFacts Facts { get; } = new(profile.Server, "16.0.1000.6", profile.Login, "master", profile.Server, "RTM", "Developer", 3, true, 50);
        public bool Disposed { get; private set; }

        public Task<ServerFacts> RefreshFactsAsync(CancellationToken cancellationToken) => Task.FromResult(Facts);

        public Task LoadChildrenAsync(ObjectExplorerNode node, Action<ObjectExplorerNodeDescriptor> onChild, CancellationToken cancellationToken)
        {
            if (node.FolderKind == ObjectExplorerFolderKind.Databases)
            {
                foreach (var db in databases)
                {
                    onChild(new ObjectExplorerNodeDescriptor(
                        $"db:{db}",
                        db,
                        ObjectExplorerNodeKind.Database,
                        ObjectExplorerFolderKind.Database,
                        HasLazyChildren: true,
                        DatabaseName: db));
                }
            }
            return Task.CompletedTask;
        }

        public Task<IQuerySession> OpenQuerySessionAsync(CancellationToken cancellationToken = default) =>
            OpenQuerySessionAsync("master", cancellationToken);

        public Task<IQuerySession> OpenQuerySessionAsync(string database, CancellationToken cancellationToken = default) =>
            Task.FromResult<IQuerySession>(new FakeQuerySession
            {
                Server = Profile.Server,
                Login = Profile.Login,
                Database = database,
                Spid = _nextSpid++,
                Profile = Profile with { Database = database }
            });

        public ValueTask DisposeAsync()
        {
            Disposed = true;
            return ValueTask.CompletedTask;
        }
    }
}
