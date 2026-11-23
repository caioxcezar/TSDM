using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Dock.Avalonia.Controls;
using Dock.Model.Avalonia.Controls;
using Avalonia.LogicalTree;
using Tsdm.Data;
using Tsdm.App;
using Tsdm.Core;
using Xunit;

namespace Tsdm.UiTests;

public class ShellToolbarTests
{
    [AvaloniaFact]
    public void SH003_09_NarrowingWindowMovesTrailingActionsIntoOverflowAndWideningRestoresThem()
    {
        var window = new MainWindow { MinWidth = 0, Width = 1200 };
        window.Show();
        try
        {
            var toolbar = Toolbar(window);
            var buttons = ToolbarControls(window);
            var query = buttons["NewQuery"];
            var redo = buttons["Redo"];
            var overflow = Assert.Single(toolbar.GetVisualDescendants().OfType<Button>(), button => button.Name == "ToolbarOverflow");
            var flyout = Assert.IsType<MenuFlyout>(overflow.Flyout);
            Assert.True(redo.IsVisible);
            // SH-003 §4: version 22 shows the overflow button permanently.
            Assert.True(overflow.IsEnabled);
            Assert.Equal(["ToolbarAddRemoveButtons"], flyout.Items.OfType<MenuItem>().Select(item => item.Name));

            window.Width = Math.Ceiling(toolbar.DesiredSize.Width - redo.Bounds.Width / 2);
            window.UpdateLayout();
            Assert.True(query.IsVisible);
            Assert.False(redo.IsVisible);
            flyout.ShowAt(overflow);
            Dispatcher.UIThread.RunJobs();
            var item = Assert.IsType<MenuItem>(flyout.Items[0]);
            Assert.True(item.IsAttachedToVisualTree());
            Assert.True(item.Bounds.Width > 0);
            Assert.Equal("Redo", item.Header);
            Assert.Same(window.Commands["Redo"], item.Command);
            Assert.IsType<Separator>(flyout.Items[1]);
            Assert.Equal("ToolbarAddRemoveButtons", Assert.IsType<MenuItem>(flyout.Items[2]).Name);
            flyout.Hide();

            window.Width = 70;
            window.UpdateLayout();
            Assert.False(buttons["NavigateBackward"].IsVisible);
            flyout.ShowAt(overflow);
            Assert.Equal(StandardToolbarLayout.Buttons.Select(button => button.Command).Append("ToolbarAddRemoveButtons"),
                flyout.Items.OfType<MenuItem>().Select(i => i.Name));
            flyout.Hide();

            window.Width = 1200;
            window.UpdateLayout();
            Assert.All(buttons.Values, button => Assert.True(button.IsVisible));
            Assert.True(overflow.IsEnabled);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void SH003_01_ToolbarShowsControlsInTableOrderWithGroupSeparators()
    {
        var window = new MainWindow { Width = 1200 };
        window.Show();
        try
        {
            var strip = Assert.IsAssignableFrom<Panel>(Toolbar(window).Child);
            var sequence = strip.Children.Where(child => child.IsVisible).Select(child =>
                child.Classes.Contains("toolbarSeparator") ? "|" : child.Name ?? "grip").ToArray();
            Assert.Equal(
            [
                "grip", "NavigateBackward", "NavigateForward", "|", "OpenFile", "SaveDocument", "SaveAll", "|",
                "NewQuery", "DatabaseEngineQuery", "|", "Undo", "Redo", "ToolbarOverflow"
            ], sequence);
            var controls = ToolbarControls(window);
            Assert.IsType<SplitButton>(controls["NavigateBackward"]);
            Assert.IsType<SplitButton>(controls["OpenFile"]);
            Assert.IsType<SplitButton>(controls["Undo"]);
            Assert.IsType<SplitButton>(controls["Redo"]);

            // SH-003 §5 tooltips (M-TB-STANDARD) and §7 Behavior 2 delay.
            Assert.Equal("Navigate Backward (Ctrl+-)", ToolTip.GetTip(controls["NavigateBackward"]));
            Assert.Equal("Navigate Forward (Ctrl+Shift+-)", ToolTip.GetTip(controls["NavigateForward"]));
            Assert.Equal("Open File (Ctrl+O)", ToolTip.GetTip(controls["OpenFile"]));
            Assert.Equal("Save (Ctrl+S)", ToolTip.GetTip(controls["SaveDocument"]));
            Assert.Equal("Save All (Ctrl+Shift+S)", ToolTip.GetTip(controls["SaveAll"]));
            Assert.Equal("New Query (Ctrl+N)", ToolTip.GetTip(controls["NewQuery"]));
            Assert.Equal("Database Engine Query", ToolTip.GetTip(controls["DatabaseEngineQuery"]));
            Assert.Equal("Undo (Ctrl+Z)", ToolTip.GetTip(controls["Undo"]));
            Assert.Equal("Redo (Ctrl+Y)", ToolTip.GetTip(controls["Redo"]));
            Assert.All(controls.Values, control => Assert.Equal(500, ToolTip.GetShowDelay(control)));
            Assert.All(controls.Values, control => Assert.False(string.IsNullOrEmpty(AutomationProperties.GetName(control))));

            // Open File's arrow lists the File ▸ Open submenu.
            var open = Assert.IsType<MenuFlyout>(Assert.IsType<SplitButton>(controls["OpenFile"]).Flyout);
            Assert.Equal(["OpenProject", "MergeExtendedEvents", "OpenFile", "OpenFileNewConnection", "OpenFileDisconnected"],
                open.Items.OfType<MenuItem>().Select(item => item.Name));

            window.Commands["NewQuery"].Execute(null);
            window.UpdateLayout();
            Assert.Equal("Save SQLQuery1.sql (Ctrl+S)", ToolTip.GetTip(controls["SaveDocument"]));
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void SH003_02_NewQueryIsTheOnlyButtonWithATextLabel()
    {
        var window = new MainWindow { Width = 1200 };
        window.Show();
        try
        {
            var labelled = ToolbarControls(window)
                .Where(pair => pair.Value.GetVisualDescendants().OfType<TextBlock>().Any(text => !string.IsNullOrEmpty(text.Text)))
                .Select(pair => pair.Key);
            Assert.Equal(["NewQuery"], labelled);
            Assert.Contains(ToolbarControls(window)["NewQuery"].GetVisualDescendants().OfType<TextBlock>(),
                text => text.Text == "New Query");
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void SH003_03_NoCutCopyPasteOrFindControls()
    {
        var window = new MainWindow { Width = 1200 };
        window.Show();
        try
        {
            var toolbar = Toolbar(window);
            var names = ToolbarControls(window).Keys.ToArray();
            Assert.DoesNotContain(names, name => name is "Cut" or "Copy" or "Paste" or "QuickFind" or "FindInFiles");
            Assert.Empty(toolbar.GetVisualDescendants().OfType<TextBox>());
            Assert.Empty(toolbar.GetVisualDescendants().OfType<ComboBox>());
            var addRemove = AddRemoveMenu(window);
            Assert.DoesNotContain(addRemove.Items.OfType<MenuItem>(), item => item.Name is "Cut" or "Copy" or "Paste" or "QuickFind");
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void SH003_04_WithNoDocumentOpenSaveSaveAllUndoAndRedoAreDisabled()
    {
        var window = new MainWindow { Width = 1200 };
        window.Show();
        try
        {
            var controls = ToolbarControls(window);
            foreach (var name in new[] { "SaveDocument", "SaveAll", "Undo", "Redo" })
                Assert.False(controls[name].IsEffectivelyEnabled, name);
            Assert.True(controls["NewQuery"].IsEffectivelyEnabled);
            Assert.True(controls["DatabaseEngineQuery"].IsEffectivelyEnabled);

            window.Commands["NewQuery"].Execute(null);
            Update(window);
            Assert.True(controls["SaveDocument"].IsEffectivelyEnabled);
            Assert.True(controls["SaveAll"].IsEffectivelyEnabled);
            Assert.False(controls["Undo"].IsEffectivelyEnabled);

            // Undo drop-down: entry n undoes n steps (SH-003 §5 control 8).
            var dock = FindDock(window);
            var editor = Assert.IsType<QueryDocumentView>(Assert.IsType<Document>(dock.ActiveDockable).Content).Editor;
            editor.Document.Insert(0, "a");
            editor.Document.Insert(1, "b");
            editor.Document.Insert(2, "c");
            window.Commands.Refresh();
            Assert.True(controls["Undo"].IsEffectivelyEnabled);
            var undo = Assert.IsType<MenuFlyout>(Assert.IsType<SplitButton>(controls["Undo"]).Flyout);
            undo.ShowAt(controls["Undo"]);
            var steps = undo.Items.Cast<MenuItem>().ToArray();
            Assert.Equal(["Undo 1 action", "Undo 2 actions", "Undo 3 actions"], steps.Select(step => step.Header));
            undo.Hide();
            steps[1].Command!.Execute(steps[1].CommandParameter);
            Assert.Equal("a", editor.Text);
            window.Commands.Refresh();
            var redo = Assert.IsType<MenuFlyout>(Assert.IsType<SplitButton>(controls["Redo"]).Flyout);
            redo.ShowAt(controls["Redo"]);
            Assert.Equal(["Redo 1 action", "Redo 2 actions"], redo.Items.Cast<MenuItem>().Select(step => step.Header));
            redo.Hide();

            window.Commands["Undo"].Execute(null);
            Assert.Equal("", editor.Text);
            window.Commands["CloseDocument"].Execute(null);
            Update(window);
            foreach (var name in new[] { "SaveDocument", "SaveAll", "Undo", "Redo" })
                Assert.False(controls[name].IsEffectivelyEnabled, name);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void SH003_05_NewQueryWithServerSelectedOpensConnectedEditorInDefaultDatabaseWithoutDialog()
    {
        var window = new MainWindow { Width = 1200, OpenDisconnectedNewQuery = false };
        window.Show();
        try
        {
            var server = new ToolbarServerSession("srv01", "sa");
            window.Explorer.ConnectServer(server);
            Update(window);
            Assert.Same(server, window.Explorer.SelectedServer);

            Click(ToolbarControls(window)["NewQuery"]);
            Update(window);

            Assert.Empty(window.OwnedWindows);
            var state = Assert.IsType<Document>(FindDock(window).ActiveDockable).GetValue(QueryDocument.StateProperty)!;
            var session = Assert.IsType<ToolbarQuerySession>(state.Session);
            Assert.Equal("master", session.Database);
            Assert.Equal([null], server.Requests);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void SH003_06_NewQueryWithDatabaseNodeSelectedOpensEditorInThatDatabase()
    {
        var window = new MainWindow { Width = 1200, OpenDisconnectedNewQuery = false };
        window.Show();
        try
        {
            var server = new ToolbarServerSession("srv01", "sa");
            var (root, _) = window.Explorer.ConnectServer(server);
            Update(window);
            var databases = root.Children[0];
            databases.IsExpanded = true;
            Update(window);
            var sales = Assert.Single(databases.Children, child => child.Text == "Sales");
            window.Explorer.SelectedNode = sales;
            Update(window);

            Click(ToolbarControls(window)["NewQuery"]);
            Update(window);

            Assert.Empty(window.OwnedWindows);
            var document = Assert.IsType<Document>(FindDock(window).ActiveDockable);
            var session = Assert.IsType<ToolbarQuerySession>(document.GetValue(QueryDocument.StateProperty)!.Session);
            Assert.Equal("Sales", session.Database);
            Assert.Equal(["Sales"], server.Requests);
            Assert.Equal("Sales", document.GetValue(MainWindow.QueryTitleProperty)!.Database);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task SH003_07_NewQueryWithNothingConnectedOpensConnectDialogAndCancelOpensNoEditor()
    {
        var window = new MainWindow { Width = 1200, OpenDisconnectedNewQuery = false };
        window.Show();
        try
        {
            Click(ToolbarControls(window)["NewQuery"]);
            Update(window);
            var dialog = Assert.IsType<ConnectDialog>(Assert.Single(window.OwnedWindows));
            Click(Find<Button>(dialog, "Cancel"));
            await WaitForDialogClose(window, dialog);
            Update(window);

            Assert.Empty(FindDock(window).VisibleDockables?.OfType<Document>() ?? []);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task SH003_08_DatabaseEngineQueryAlwaysShowsConnectDialog()
    {
        var window = new MainWindow { Width = 1200, OpenDisconnectedNewQuery = false };
        window.Show();
        try
        {
            // Even with a server selected in Object Explorer and an editor open.
            window.Explorer.ConnectServer(new ToolbarServerSession("srv01", "sa"));
            Click(ToolbarControls(window)["NewQuery"]);
            Update(window);
            Assert.Empty(window.OwnedWindows);
            var before = FindDock(window).VisibleDockables!.OfType<Document>().Count();

            Click(ToolbarControls(window)["DatabaseEngineQuery"]);
            Update(window);
            var dialog = Assert.IsType<ConnectDialog>(Assert.Single(window.OwnedWindows));
            Click(Find<Button>(dialog, "Cancel"));
            await WaitForDialogClose(window, dialog);
            Update(window);
            Assert.Equal(before, FindDock(window).VisibleDockables!.OfType<Document>().Count());
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void SH003_12_AddOrRemoveButtonsHidesButtonsPersistsAndResetToolbarRestores()
    {
        var directory = Directory.CreateTempSubdirectory();
        try
        {
            var paths = new AppPaths(directory.FullName, directory.FullName, directory.FullName, directory.FullName);
            var settings = new SettingsStore(paths, _ => { });
            var window = new MainWindow(settings: settings) { Width = 1200 };
            window.Show();
            try
            {
                var addRemove = AddRemoveMenu(window);
                var checks = addRemove.Items.OfType<MenuItem>().Where(item => item.ToggleType == MenuItemToggleType.CheckBox).ToArray();
                Assert.Equal(StandardToolbarLayout.Buttons.Select(button => button.Command), checks.Select(item => item.Name));
                Assert.All(checks, item => Assert.True(item.IsChecked));
                Assert.Equal("Save All (Ctrl+Shift+S)", checks.Single(item => item.Name == "SaveAll").Header);

                var saveAll = checks.Single(item => item.Name == "SaveAll");
                saveAll.Command!.Execute(null);
                window.UpdateLayout();
                Assert.False(saveAll.IsChecked);
                Assert.DoesNotContain("SaveAll", ToolbarControls(window).Keys);
                settings.Reload();
                Assert.Equal(["SaveAll"], settings.Get(SettingsStore.StandardToolbarRemovedButtons));

                var restored = new MainWindow(settings: settings) { Width = 1200 };
                restored.Show();
                try { Assert.DoesNotContain("SaveAll", ToolbarControls(restored).Keys); }
                finally { restored.Close(); }

                var reset = addRemove.Items.OfType<MenuItem>().Single(item => item.Name == "ToolbarReset");
                Assert.Equal("Reset Toolbar", reset.Header);
                reset.Command!.Execute(null);
                window.UpdateLayout();
                Assert.Contains("SaveAll", ToolbarControls(window).Keys);
                Assert.True(saveAll.IsChecked);
                settings.Reload();
                Assert.Empty(settings.Get(SettingsStore.StandardToolbarRemovedButtons));
            }
            finally { window.Close(); }
        }
        finally { directory.Delete(recursive: true); }
    }

    [AvaloniaFact]
    public void SH001_ToolbarVisibilityMenusStayInSyncAndRestoreFromSettings()
    {
        var directory = Directory.CreateTempSubdirectory();
        try
        {
            var paths = new AppPaths(directory.FullName, directory.FullName, directory.FullName, directory.FullName);
            var settings = new SettingsStore(paths, _ => { });
            var window = new MainWindow(settings: settings);
            window.Show();
            try
            {
                var toolbar = Toolbar(window);
                var context = Assert.IsType<ContextMenu>(toolbar.ContextMenu);
                var items = context.Items.Cast<MenuItem>().ToArray();
                Assert.Equal(new[] { "SQL Editor", "Standard", "Table Designer", "Text Editor" }, items.Select(i => i.Header));
                var standard = items[1];
                var menu = Assert.Single(window.GetVisualDescendants().OfType<Menu>());
                var view = Assert.Single(menu.Items.Cast<MenuItem>(), item => item.Name == "ViewMenu");
                var toolbars = Assert.Single(view.Items.OfType<MenuItem>(), item => item.Name == "ToolbarsMenu");
                var viewStandard = Assert.Single(toolbars.Items.Cast<MenuItem>(), item => item.Name == standard.Name);
                Assert.True(standard.IsChecked);
                Assert.True(viewStandard.IsChecked);
                standard.Command!.Execute(null);
                Assert.False(standard.IsChecked);
                Assert.False(viewStandard.IsChecked);
                Assert.False(toolbar.Child!.IsVisible);

                settings.Reload();
                var restored = new MainWindow(settings: settings);
                var restoredMenu = Assert.IsType<ContextMenu>(Toolbar(restored).ContextMenu);
                Assert.False(restoredMenu.Items.Cast<MenuItem>().ElementAt(1).IsChecked);
                viewStandard.Command!.Execute(null);
                Assert.True(toolbar.Child.IsVisible);
                Assert.True(standard.IsChecked);
            }
            finally { window.Close(); }
        }
        finally { directory.Delete(recursive: true); }
    }

    [AvaloniaFact]
    public void SH003_DragGripMovesToolbarToSecondRowAndSavesPosition()
    {
        var directory = Directory.CreateTempSubdirectory();
        try
        {
            var paths = new AppPaths(directory.FullName, directory.FullName, directory.FullName, directory.FullName);
            var settings = new SettingsStore(paths, _ => { });
            var window = new MainWindow(settings: settings);
            window.Show();
            try
            {
                var toolbar = Toolbar(window);
                var grip = Assert.Single(toolbar.GetVisualDescendants().OfType<Border>(),
                    control => AutomationProperties.GetName(control) == "Move Standard toolbar");
                var start = grip.TranslatePoint(new Point(8, 10), window)!.Value;
                var end = start + new Point(100, 28);
                window.MouseDown(start, MouseButton.Left);
                window.MouseMove(end);
                window.MouseUp(end, MouseButton.Left);
                window.UpdateLayout();

                settings.Reload();
                var placement = Assert.IsType<ToolbarPlacement>(settings.Get(SettingsStore.StandardToolbarPlacement));
                Assert.True(placement.SecondRow);
                Assert.InRange(placement.Offset, 95, 110);
                Assert.Equal(28, toolbar.Child!.Margin.Top);

                var restored = new MainWindow(settings: settings);
                Assert.Equal(28, Toolbar(restored).Child!.Margin.Top);
            }
            finally { window.Close(); }
        }
        finally { directory.Delete(recursive: true); }
    }

    private static Border Toolbar(MainWindow window) =>
        Assert.Single(Assert.IsType<DockPanel>(window.Content).Children.OfType<Border>(),
            control => control.Classes.Contains("toolbar"));

    private static Dictionary<string, Control> ToolbarControls(MainWindow window) =>
        Assert.IsAssignableFrom<Panel>(Toolbar(window).Child).Children
            .Where(child => child.Classes.Contains("standardToolButton") && child.Name != "ToolbarOverflow")
            .ToDictionary(child => child.Name!);

    private static MenuItem AddRemoveMenu(MainWindow window)
    {
        var overflow = Assert.Single(Toolbar(window).GetVisualDescendants().OfType<Button>(), button => button.Name == "ToolbarOverflow");
        return Assert.Single(Assert.IsType<MenuFlyout>(overflow.Flyout).Items.OfType<MenuItem>(),
            item => item.Name == "ToolbarAddRemoveButtons");
    }

    private static void Click(Control control)
    {
        if (control is Button { Command: { } command } commandButton)
            command.Execute(commandButton.CommandParameter);
        else if (control is Button button)
            button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        else
            Assert.IsType<SplitButton>(control).Command!.Execute(null);
    }

    private static void Update(MainWindow window)
    {
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        Dispatcher.UIThread.RunJobs();
    }

    private static async Task WaitForDialogClose(MainWindow window, Window dialog)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        while (dialog.IsVisible || window.OwnedWindows.Contains(dialog))
        {
            Dispatcher.UIThread.RunJobs();
            await Task.Delay(10, timeout.Token);
        }
    }

    private static T Find<T>(Window window, string name) where T : Control =>
        Assert.Single(window.GetLogicalDescendants().OfType<T>(), control => control.Name == name);

    private static DocumentDock FindDock(MainWindow window)
    {
        var host = Assert.Single(window.GetVisualDescendants().OfType<DockControl>());
        return Assert.IsType<DocumentDock>(host.Factory!.FindDockable(host.Layout!, item => item.Id == "documents"));
    }

    private sealed class ToolbarServerSession(string server, string login) : IServerSession
    {
        private int _nextSpid = 71;

        public ConnectionProfile Profile { get; } = new(server, login);
        public ServerFacts Facts { get; } = new(server, "16.0.4135", login, Database: "master");
        public List<string?> Requests { get; } = [];

        public Task<ServerFacts> RefreshFactsAsync(CancellationToken cancellationToken = default) => Task.FromResult(Facts);

        public Task LoadChildrenAsync(ObjectExplorerNode node, Action<ObjectExplorerNodeDescriptor> onChild,
            CancellationToken cancellationToken = default)
        {
            if (node.FolderKind == ObjectExplorerFolderKind.Databases)
            {
                onChild(new ObjectExplorerNodeDescriptor(Key: "Database:Sales", Text: "Sales",
                    Kind: ObjectExplorerNodeKind.Database, FolderKind: ObjectExplorerFolderKind.Database, DatabaseName: "Sales"));
            }
            return Task.CompletedTask;
        }

        public Task<IQuerySession> OpenQuerySessionAsync(CancellationToken cancellationToken = default)
        {
            Requests.Add(null);
            return Task.FromResult<IQuerySession>(new ToolbarQuerySession(server, login, _nextSpid++, "master"));
        }

        public Task<IQuerySession> OpenQuerySessionAsync(string database, CancellationToken cancellationToken = default)
        {
            Requests.Add(database);
            return Task.FromResult<IQuerySession>(new ToolbarQuerySession(server, login, _nextSpid++, database));
        }

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }

    private sealed class ToolbarQuerySession(string server, string login, int spid, string database) : IQuerySession
    {
        public string Server => server;
        public string Login => login;
        public int Spid => spid;
        public string Database => database;

        public Task<IQuerySession> OpenSiblingAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult<IQuerySession>(new ToolbarQuerySession(server, login, spid + 1, database));

        public Task<BatchResult> ExecuteAsync(string sql, Action<BatchEvent> receive, CancellationToken cancellationToken = default)
        {
            receive(new BatchEvent.BatchEnd(true));
            return Task.FromResult(new BatchResult(BatchOutcome.Succeeded, true));
        }

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
