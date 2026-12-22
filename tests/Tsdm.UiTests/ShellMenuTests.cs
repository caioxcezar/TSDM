using System.Reflection;
using System.Runtime.InteropServices;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Dock.Avalonia.Controls;
using Dock.Model.Avalonia.Controls;
using Tsdm.App;
using Tsdm.Core;
using Tsdm.Data;
using Xunit;

namespace Tsdm.UiTests;

public class ShellMenuTests
{
    [AvaloniaFact]
    public void SH002_ActiveDocumentSelectsTheContextMenu()
    {
        WithWindow((window, menu) =>
        {
            Assert.Equal(["File", "Edit", "View", "Tools", "Window", "Help"], VisibleMenuNames(menu));
            var query = new Document { Id = "query", Title = "SQLQuery1.sql" };
            query.SetValue(MainWindow.QueryTitleProperty, new QueryWindowTitle("server", "database", false));
            Activate(window, query);
            Assert.Equal(["File", "Edit", "View", "Query", "Tools", "Window", "Help"], VisibleMenuNames(menu));

            var designer = new Document { Id = "designer", Title = "Customers" };
            designer.SetValue(MainWindow.IsTableDesignerProperty, true);
            Activate(window, designer);
            Assert.Equal(["File", "Edit", "View", "Table Designer", "Tools", "Window", "Help"], VisibleMenuNames(menu));
        });
    }

    [AvaloniaFact]
    public void SH002_FileMenuOrderAndRecentFilesFollowTheCurrentList()
    {
        WithWindow((window, menu) =>
        {
            var file = Find(menu, "FileMenu");
            string[] expected = ["Connect Object Explorer...", "Disconnect Object Explorer", "---",
                "New", "Open", "---", "Close", "Close Solution", "---", "Save", "Save As...", "Save All",
                "---", "Page Setup...", "Print...", "---", "Exit"];
            Assert.Equal(expected, VisibleMenuNames(file));

            const string path = "/tmp/my_query.sql";
            var shellMenu = Assert.Single(window.GetVisualDescendants().OfType<ShellMenu>());
            shellMenu.SetRecentFiles([path]);
            Assert.Equal([.. expected[..^1], "Recent Files", "---", "Exit"], VisibleMenuNames(file));
            var recent = Assert.IsType<MenuItem>(Assert.Single(Find(file, "RecentFiles").Items));
            Assert.True(recent.Command!.CanExecute(recent.CommandParameter));
            Assert.Equal(path, recent.CommandParameter);

            shellMenu.SetRecentFiles([]);
            Assert.Equal(expected, VisibleMenuNames(file));
        });
    }

    [AvaloniaFact]
    public void SH002_RefreshIsHiddenWhileTextEditorHasFocus()
    {
        WithWindow((window, menu) =>
        {
            var refresh = Find(Find(menu, "ViewMenu"), "Refresh");
            Assert.True(refresh.IsVisible);
            Assert.Equal(Key.F5, refresh.InputGesture?.Key);
            var editor = new TextBox();
            var button = new Button();
            Assert.IsType<DockPanel>(window.Content).Children.Insert(1,
                new StackPanel { Children = { editor, button } });
            window.UpdateLayout();
            Assert.True(editor.Focus());
            Assert.False(refresh.IsVisible);
            Assert.True(button.Focus());
            Assert.True(refresh.IsVisible);
        });
    }

    [AvaloniaFact]
    public void SH002_SaveTracksTheActiveDocumentAndUsesItsCommandScope()
    {
        WithWindow((window, menu) =>
        {
            var save = Find(Find(menu, "FileMenu"), "SaveDocument");
            Assert.Equal("Save", save.Header);
            Assert.False(save.Command!.CanExecute(null));

            var scope = new CommandScope();
            var saved = false;
            scope.Register("SaveDocument", () => saved = true);
            var query = new Document { Id = "query", Title = "SQLQuery1.sql" };
            query.SetValue(MainWindow.CommandScopeProperty, scope);
            Activate(window, query);
            Assert.Equal("Save SQLQuery1.sql", save.Header);
            Assert.True(save.Command.CanExecute(null));
            save.Command.Execute(null);
            Assert.True(saved);

            query.Title = "Renamed.sql";
            Assert.Equal("Save Renamed.sql", save.Header);
            var host = Assert.Single(window.GetVisualDescendants().OfType<DockControl>());
            host.Factory!.RemoveDockable(query, collapse: true);
            Assert.Equal("Save", save.Header);
            Assert.False(save.Command.CanExecute(null));
        });
    }

    [AvaloniaFact]
    public void SH002_PhaseTwoActionsRemainVisibleAndDisabled()
    {
        WithWindow((window, menu) =>
        {
            var query = new Document { Id = "query", Title = "SQLQuery1.sql" };
            query.SetValue(MainWindow.QueryTitleProperty, new QueryWindowTitle("server", "database", false));
            Activate(window, query);
            // Close Solution stays disabled until a solution is open (P2-005).
            string[] keys = ["CloseSolution", "MergeExtendedEvents",
                "SurroundWith", "InsertSnippet",
                "EstimatedPlan", "ActualPlan", "LiveStatistics", "SqlCmdMode"];
            foreach (var key in keys)
            {
                var item = Find(menu, key);
                Assert.True(item.IsVisible, key);
                Assert.False(item.Command!.CanExecute(null), key);
            }
            // P-22 (#94): Tools ▸ Code Snippets Manager... works without an editor.
            Assert.True(Find(menu, "SnippetsManager").Command!.CanExecute(null));

            // P2-005 (#101), P2-003 (#140), P2-004 (#100) and P2-006 (#102) implement these Phase 2 actions.
            foreach (var key in new[] { "NewProject", "OpenProject", "SolutionExplorer", "TemplateExplorer", "RegisteredServers", "FindInFiles", "ReplaceInFiles" })
            {
                var item = Find(menu, key);
                Assert.True(item.IsVisible, key);
                Assert.True(item.Command!.CanExecute(null), key);
            }
        });
    }

    [AvaloniaFact]
    public void SH002_HelpShowsEnabledCommandsInSpecifiedOrder()
    {
        WithWindow((_, menu) =>
        {
            var help = Find(menu, "HelpMenu");
            Assert.Equal(["View Help", "Getting Started", "Tips and Tricks", "---", "Release Notes",
                "---", "Close Idle SQL Connections", "Clear Entra ID Token Cache", "---", "About TSDM..."],
                VisibleMenuNames(help));
            Assert.All(help.Items.OfType<MenuItem>(), item => Assert.True(item.Command!.CanExecute(null)));
            Assert.Equal(new KeyGesture(Key.F1, KeyModifiers.Control), Find(help, "ViewHelp").InputGesture);
        });
    }

    [AvaloniaFact]
    public async Task SH002_AboutDisplaysAndCopiesProductAndEnvironmentDetails()
    {
        var window = new MainWindow();
        window.Show();
        try
        {
            var menu = Assert.Single(window.GetVisualDescendants().OfType<Menu>());
            Find(menu, "About").Command!.Execute(null);
            var dialog = Assert.Single(window.OwnedWindows.OfType<AboutDialog>());
            try
            {
                Assert.Equal("About TSDM", dialog.Title);
                string[] text = dialog.GetVisualDescendants().OfType<TextBlock>().Select(block => block.Text!).ToArray();
                Assert.Contains("TSDM", text);
                Assert.Contains("Component Name", text);
                Assert.Contains("Version", text);
                var copy = Assert.Single(dialog.GetVisualDescendants().OfType<Button>(), button => button.Name == "CopyInfo");
                Assert.Equal("Copy Info", copy.Content);
                copy.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

                var copied = await dialog.Clipboard!.TryGetTextAsync();
                Assert.NotNull(copied);
                var rows = copied.Split(Environment.NewLine);
                Assert.Equal(["TSDM", "SQL client driver", ".NET runtime", "Operating System", "Kernel"],
                    rows.Select(row => row.Split('\t')[0]));
                Assert.Equal($"TSDM\t{InformationalVersionOf(typeof(MainWindow).Assembly)}", rows[0]);
                Assert.Contains(InformationalVersionOf(typeof(MainWindow).Assembly), text);

                var driver = typeof(Microsoft.Data.SqlClient.SqlConnection).Assembly;
                Assert.Equal($"SQL client driver\t{InformationalVersionOf(driver)}", rows[1]);
                Assert.Equal($".NET runtime\t{RuntimeInformation.FrameworkDescription}", rows[2]);
                Assert.Equal($"Operating System\t{RuntimeInformation.OSDescription}", rows[3]);
                var kernel = OperatingSystem.IsLinux() && File.Exists("/proc/sys/kernel/osrelease")
                    ? File.ReadAllText("/proc/sys/kernel/osrelease").Trim()
                    : Environment.OSVersion.Version.ToString();
                Assert.Equal($"Kernel\t{kernel}", rows[4]);
                foreach (var row in rows)
                {
                    var cells = row.Split('\t');
                    Assert.Equal(2, cells.Length);
                    Assert.Contains(cells[0], text);
                    Assert.Contains(cells[1], text);
                }
                Assert.All(text, label => Assert.True(label is null or "Component Name" or "Version"
                    or "To copy component name and version information, click Copy Info." or "Copy Info" or "OK"
                    or "TSDM is licensed under the Apache License, Version 2.0." or "View License"
                    || rows.Any(row => row.Split('\t').Contains(label, StringComparer.Ordinal)), label));

                var ok = Assert.Single(dialog.GetVisualDescendants().OfType<Button>(), button => button.Name == "AboutOk");
                ok.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Assert.False(dialog.IsVisible);
            }
            finally
            {
                if (dialog.IsVisible)
                    dialog.Close();
            }
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void SH002_QueryMenuVisibilityTracksDisconnectedConnectedOptionsAndClose()
    {
        var window = new MainWindow { OpenDisconnectedNewQuery = true };
        window.Show();
        try
        {
            var menu = Assert.Single(window.GetVisualDescendants().OfType<Menu>());
            var host = Assert.Single(window.GetVisualDescendants().OfType<DockControl>());
            var dock = Assert.IsType<DocumentDock>(host.Factory!.FindDockable(host.Layout!, item => item.Id == "documents"));

            // No document: Query is hidden.
            Assert.Equal(["File", "Edit", "View", "Tools", "Window", "Help"], VisibleMenuNames(menu));

            // Disconnected query editor: Query is visible between View and Tools.
            window.Commands["NewQuery"].Execute(null);
            Dispatcher.UIThread.RunJobs();
            var queryTab = Assert.IsType<Document>(dock.ActiveDockable);
            Assert.Equal(["File", "Edit", "View", "Query", "Tools", "Window", "Help"], VisibleMenuNames(menu));

            // Options tab active: Query is hidden (SH-002 §4).
            window.Commands["Options"].Execute(null);
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(["File", "Edit", "View", "Tools", "Window", "Help"], VisibleMenuNames(menu));

            // Returning to query editor shows Query again.
            host.Factory.SetActiveDockable(queryTab);
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(["File", "Edit", "View", "Query", "Tools", "Window", "Help"], VisibleMenuNames(menu));

            // Closing the query editor hides Query again.
            window.Commands["CloseDocument"].Execute(null);
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(["File", "Edit", "View", "Tools", "Window", "Help"], VisibleMenuNames(menu));
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void SH002_QueryMenuShowsExactItemsSeparatorsShortcutsAndToggles()
    {
        var window = new MainWindow { OpenDisconnectedNewQuery = true };
        window.Show();
        try
        {
            var menu = Assert.Single(window.GetVisualDescendants().OfType<Menu>());
            window.Commands["NewQuery"].Execute(null);
            Dispatcher.UIThread.RunJobs();

            var query = Find(menu, "QueryMenu");
            Assert.True(query.IsVisible);
            Assert.Equal([
                "Connection", "---",
                "Open Server in Object Explorer", "Specify Values for Template Parameters...", "---",
                "Execute", "Cancel Executing Query", "Parse", "Display Estimated Execution Plan", "IntelliSense Enabled", "---",
                "Include Actual Execution Plan", "Include Live Query Statistics", "Include Client Statistics", "Reset Client Statistics", "---",
                "SQLCMD Mode", "---",
                "Results To", "---",
                "Query Options..."
            ], VisibleMenuNames(query));

            var connection = Find(query, "QueryConnectionMenu");
            Assert.Equal(["Connect...", "Disconnect", "Disconnect All Queries", "Change Connection..."],
                VisibleMenuNames(connection));

            Assert.Equal(new KeyGesture(Key.F8, KeyModifiers.Alt), Find(query, "OpenServerInExplorer").InputGesture);
            Assert.Equal(new KeyGesture(Key.M, KeyModifiers.Control | KeyModifiers.Shift), Find(query, "TemplateParameters").InputGesture);
            Assert.Equal(new KeyGesture(Key.F5), Find(query, "ExecuteQuery").InputGesture);
            Assert.Equal(new KeyGesture(Key.Pause, KeyModifiers.Alt), Find(query, "CancelQuery").InputGesture);
            Assert.Equal(new KeyGesture(Key.F5, KeyModifiers.Control), Find(query, "ParseQuery").InputGesture);
            Assert.Equal(new KeyGesture(Key.L, KeyModifiers.Control), Find(query, "EstimatedPlan").InputGesture);
            Assert.Equal(new KeyGesture(Key.M, KeyModifiers.Control), Find(query, "ActualPlan").InputGesture);
            Assert.Equal(new KeyGesture(Key.S, KeyModifiers.Shift | KeyModifiers.Alt), Find(query, "ClientStatistics").InputGesture);

            string[] toggles = ["IntelliSenseEnabled", "ActualPlan", "LiveStatistics", "ClientStatistics", "SqlCmdMode"];
            foreach (var key in toggles)
            {
                var item = Find(query, key);
                Assert.Equal(MenuItemToggleType.CheckBox, item.ToggleType);
                var frame = Assert.IsType<Border>(item.Icon);
                Assert.Contains("menuIconFrame", frame.Classes);
            }
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void SH002_3_ResultsToListsTextGridFileWithSingleMarkedSelectionMatchingActiveEditor()
    {
        var window = new MainWindow { OpenDisconnectedNewQuery = true };
        window.Show();
        try
        {
            var menu = Assert.Single(window.GetVisualDescendants().OfType<Menu>());
            var host = Assert.Single(window.GetVisualDescendants().OfType<DockControl>());
            var dock = Assert.IsType<DocumentDock>(host.Factory!.FindDockable(host.Layout!, item => item.Id == "documents"));

            window.Commands["NewQuery"].Execute(null);
            Dispatcher.UIThread.RunJobs();
            var first = Assert.IsType<Document>(dock.ActiveDockable);

            window.Commands["NewQuery"].Execute(null);
            Dispatcher.UIThread.RunJobs();
            var second = Assert.IsType<Document>(dock.ActiveDockable);

            var resultsTo = Find(Find(menu, "QueryMenu"), "ResultsToMenu");
            Assert.Equal(["Results to Text", "Results to Grid", "Results to File"], VisibleMenuNames(resultsTo));
            Assert.Equal(new KeyGesture(Key.T, KeyModifiers.Control), Find(resultsTo, "ResultsText").InputGesture);
            Assert.Equal(new KeyGesture(Key.D, KeyModifiers.Control), Find(resultsTo, "ResultsGrid").InputGesture);
            Assert.Equal(new KeyGesture(Key.F, KeyModifiers.Control | KeyModifiers.Shift), Find(resultsTo, "ResultsFile").InputGesture);
            Assert.All(resultsTo.Items.OfType<MenuItem>(), item => Assert.Equal(MenuItemToggleType.Radio, item.ToggleType));

            // Default destination on active editor (second) is Grid; exactly one is marked.
            AssertMarkedDestination(resultsTo, "ResultsGrid");

            // Choosing Results to Text via the menu updates only the active editor (second).
            Find(resultsTo, "ResultsText").Command!.Execute(null);
            Assert.Equal(ResultDestination.Text, second.GetValue(QueryDocument.StateProperty)!.Destination);
            Assert.Equal(ResultDestination.Grid, first.GetValue(QueryDocument.StateProperty)!.Destination);
            AssertMarkedDestination(resultsTo, "ResultsText");

            // Switching to first immediately updates Results To to match first (Grid).
            host.Factory.SetActiveDockable(first);
            Dispatcher.UIThread.RunJobs();
            AssertMarkedDestination(resultsTo, "ResultsGrid");

            // Choosing Results to File via the shared command (as shortcuts and the SQL Editor toolbar do)
            // updates only first and immediately updates Results To.
            window.Commands["ResultsFile"].Execute(null);
            Assert.Equal(ResultDestination.File, first.GetValue(QueryDocument.StateProperty)!.Destination);
            Assert.Equal(ResultDestination.Text, second.GetValue(QueryDocument.StateProperty)!.Destination);
            AssertMarkedDestination(resultsTo, "ResultsFile");

            // Switching back to second restores Text marking.
            host.Factory.SetActiveDockable(second);
            Dispatcher.UIThread.RunJobs();
            AssertMarkedDestination(resultsTo, "ResultsText");
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task SH002_QueryCommandsRouteToActiveQueryEditor()
    {
        var firstStarted = new TaskCompletionSource();
        var firstCanceled = new TaskCompletionSource();
        var firstSession = new StubQuerySession
        {
            OnExecute = async (_, token) =>
            {
                firstStarted.TrySetResult();
                try
                {
                    await Task.Delay(Timeout.Infinite, token);
                }
                catch (OperationCanceledException)
                {
                    firstCanceled.TrySetResult();
                    throw;
                }
            }
        };
        var secondExecuted = false;
        var secondSession = new StubQuerySession
        {
            OnExecute = (_, _) =>
            {
                secondExecuted = true;
                return Task.CompletedTask;
            }
        };
        firstSession.Sibling = secondSession;
        var window = new MainWindow { ServerConnection = _ => Task.FromResult<IQuerySession>(firstSession) };
        window.Show();
        try
        {
            var menu = Assert.Single(window.GetVisualDescendants().OfType<Menu>());
            var host = Assert.Single(window.GetVisualDescendants().OfType<DockControl>());
            var dock = Assert.IsType<DocumentDock>(host.Factory!.FindDockable(host.Layout!, item => item.Id == "documents"));

            window.Commands["NewQuery"].Execute(null);
            Dispatcher.UIThread.RunJobs();
            var first = Assert.IsType<Document>(dock.ActiveDockable);
            Assert.IsType<QueryDocumentView>(first.Content).Editor.Text = "SELECT 1;";

            window.Commands["NewQuery"].Execute(null);
            Dispatcher.UIThread.RunJobs();
            var second = Assert.IsType<Document>(dock.ActiveDockable);
            Assert.IsType<QueryDocumentView>(second.Content).Editor.Text = "SELECT 2;";

            var query = Find(menu, "QueryMenu");
            var execute = Find(query, "ExecuteQuery");
            var cancel = Find(query, "CancelQuery");

            // Activate first and invoke Execute from the Query menu.
            host.Factory.SetActiveDockable(first);
            Dispatcher.UIThread.RunJobs();
            Assert.True(execute.Command!.CanExecute(null));
            Assert.False(cancel.Command!.CanExecute(null));
            execute.Command.Execute(null);
            await firstStarted.Task.WaitAsync(TimeSpan.FromSeconds(5));
            Dispatcher.UIThread.RunJobs();

            // First is executing: Cancel is enabled and Execute is disabled; second was not run.
            Assert.False(secondExecuted);
            Assert.False(execute.Command.CanExecute(null));
            Assert.True(cancel.Command.CanExecute(null));

            // Switching to second reflects second's idle state.
            host.Factory.SetActiveDockable(second);
            Dispatcher.UIThread.RunJobs();
            Assert.True(execute.Command.CanExecute(null));
            Assert.False(cancel.Command.CanExecute(null));

            // Switching back to first and invoking Cancel from the Query menu cancels first.
            host.Factory.SetActiveDockable(first);
            Dispatcher.UIThread.RunJobs();
            Assert.True(cancel.Command.CanExecute(null));
            cancel.Command.Execute(null);
            await firstCanceled.Task.WaitAsync(TimeSpan.FromSeconds(5));
            var firstQuery = first.GetValue(QueryDocument.StateProperty)!;
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            while (firstQuery.IsExecuting)
                await Task.Delay(10, timeout.Token);
            Assert.Equal("Query canceled.", firstQuery.Status);
            Assert.Null(firstQuery.Session);
            Assert.True(execute.Command.CanExecute(null));
        }
        finally
        {
            window.Close();
        }
    }

    private static void AssertMarkedDestination(MenuItem resultsTo, string expectedName)
    {
        var items = resultsTo.Items.OfType<MenuItem>().ToArray();
        Assert.Equal(3, items.Length);
        var checkedItems = items.Where(item => item.IsChecked).ToArray();
        Assert.Equal(expectedName, Assert.Single(checkedItems).Name);
        foreach (var item in items)
        {
            var frame = Assert.IsType<Border>(item.Icon);
            Assert.Contains("menuIconFrame", frame.Classes);
            Assert.Equal(item.Name == expectedName, frame.Classes.Contains("selected"));
        }
    }

    private sealed class StubQuerySession : IQuerySession
    {
        public string Server => "stub-server";
        public string Database => "master";
        public string Login => "sa";
        public int Spid => 52;
        public IQuerySession? Sibling { get; set; }
        public Func<Action<BatchEvent>, CancellationToken, Task>? OnExecute { get; init; }

        public async Task<BatchResult> ExecuteAsync(string sql, Action<BatchEvent> receive,
            CancellationToken cancellationToken = default)
        {
            if (OnExecute != null)
                await OnExecute(receive, cancellationToken);
            receive(new BatchEvent.BatchEnd(true));
            return new BatchResult(BatchOutcome.Succeeded, true);
        }

        public Task<IQuerySession> OpenSiblingAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(Sibling ?? this);

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }

    private static void WithWindow(Action<MainWindow, Menu> test)
    {
        var window = new MainWindow();
        window.Show();
        try
        {
            test(window, Assert.Single(window.GetVisualDescendants().OfType<Menu>()));
        }
        finally
        {
            window.Close();
        }
    }

    private static void Activate(MainWindow window, Document document)
    {
        var host = Assert.Single(window.GetVisualDescendants().OfType<DockControl>());
        var factory = host.Factory!;
        var dock = Assert.IsType<DocumentDock>(factory.FindDockable(host.Layout!, item => item.Id == "documents"));
        factory.AddDockable(dock, document);
        factory.SetActiveDockable(document);
    }

    [Fact]
    public void F31_AboutProductVersionIsTheSharedTsdmReleaseVersion()
    {
        var app = typeof(MainWindow).Assembly;
        Assert.Equal(InformationalVersionOf(app), AboutDialog.ProductVersion);

        Assembly[] tsdm = [app, typeof(ConnectionProfile).Assembly, typeof(SqlConnections).Assembly,
            typeof(Tsdm.Scripting.GenerateScriptsPlanner).Assembly];
        Assert.All(tsdm, assembly => Assert.Equal(InformationalVersionOf(app), InformationalVersionOf(assembly)));
        Assert.All(tsdm, assembly => Assert.Equal(app.GetName().Version, assembly.GetName().Version));

        // AssemblyVersion carries the full X.Y.Z, not the SDK default 1.0.0 or MinVer's X.0.0.
        var release = AboutDialog.ProductVersion.Split('-')[0];
        Assert.Equal(Version.Parse(release).ToString(3), app.GetName().Version!.ToString(3));
    }

    [AvaloniaFact]
    public void S40_AboutStatesTheLicenseAndViewLicenseOpensTheEmbeddedCopy()
    {
        var window = new MainWindow();
        window.Show();
        try
        {
            var menu = Assert.Single(window.GetVisualDescendants().OfType<Menu>());
            Find(menu, "About").Command!.Execute(null);
            var about = Assert.Single(window.OwnedWindows.OfType<AboutDialog>());
            try
            {
                var statement = Assert.Single(about.GetVisualDescendants().OfType<TextBlock>(), block => block.Name == "AboutLicense");
                Assert.Equal("TSDM is licensed under the Apache License, Version 2.0.", statement.Text);
                var buttons = about.GetVisualDescendants().OfType<Button>().Select(button => button.Name!).ToArray();
                Assert.Equal(["ViewLicense", "CopyInfo", "AboutOk"], buttons);
                var view = Assert.Single(about.GetVisualDescendants().OfType<Button>(), button => button.Name == "ViewLicense");
                Assert.Equal("View License", view.Content);

                view.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                var license = Assert.Single(about.OwnedWindows.OfType<LicenseWindow>());
                Assert.Equal("TSDM License", license.Title);
                var text = Assert.Single(license.GetVisualDescendants().OfType<TextBox>(), box => box.Name == "LicenseText");
                Assert.True(text.IsReadOnly);
                Assert.Equal("TSDM License", AutomationProperties.GetName(text));
                // The window shows the repository's LICENSE byte for byte, from the copy inside the app.
                Assert.Equal(File.ReadAllText(RepositoryLicense()), text.Text);
                Assert.StartsWith("Apache License", text.Text!.TrimStart(), StringComparison.Ordinal);

                var close = Assert.Single(license.GetVisualDescendants().OfType<Button>(), button => button.Name == "LicenseClose");
                Assert.Equal("Close", close.Content);
                Assert.True(close.IsCancel);
                close.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Assert.False(license.IsVisible);
                Assert.True(about.IsVisible);
            }
            finally
            {
                foreach (var owned in about.OwnedWindows.ToArray())
                    owned.Close();
                if (about.IsVisible)
                    about.Close();
            }
        }
        finally
        {
            window.Close();
        }
    }

    private static string RepositoryLicense()
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory != null; directory = directory.Parent)
        {
            var candidate = Path.Combine(directory.FullName, "LICENSE");
            if (File.Exists(candidate) && File.Exists(Path.Combine(directory.FullName, "Tsdm.slnx")))
                return candidate;
        }

        throw new FileNotFoundException("The repository LICENSE file was not found.");
    }

    [AvaloniaFact]
    public async Task F31_CaptureAboutScreenshotsWhenRequested()
    {
        var outputDir = Environment.GetEnvironmentVariable("TSDM_SCREENSHOT_DIR");
        if (string.IsNullOrWhiteSpace(outputDir))
            return;

        Directory.CreateDirectory(outputDir);
        var app = Avalonia.Application.Current!;
        var originalTheme = app.RequestedThemeVariant;
        try
        {
            foreach (var (variant, suffix) in new[] { (Avalonia.Styling.ThemeVariant.Light, "light"), (Avalonia.Styling.ThemeVariant.Dark, "dark") })
            {
                app.RequestedThemeVariant = variant;
                var window = new MainWindow();
                window.Show();
                var menu = Assert.Single(window.GetVisualDescendants().OfType<Menu>());
                Find(menu, "About").Command!.Execute(null);
                var dialog = Assert.Single(window.OwnedWindows.OfType<AboutDialog>());
                await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background);
                dialog.Measure(new Avalonia.Size(dialog.Width, double.PositiveInfinity));
                var width = (int)Math.Ceiling(dialog.Width);
                var height = (int)Math.Ceiling(dialog.DesiredSize.Height);
                dialog.Arrange(new Avalonia.Rect(0, 0, width, height));
                using var bitmap = new Avalonia.Media.Imaging.RenderTargetBitmap(new Avalonia.PixelSize(width, height), new Avalonia.Vector(96, 96));
                bitmap.Render(dialog);
                bitmap.Save(Path.Combine(outputDir, $"F-31-about-{suffix}.png"), new Avalonia.Media.Imaging.PngBitmapEncoderOptions());

                // S-40: the license window opened from View License.
                Assert.Single(dialog.GetVisualDescendants().OfType<Button>(), button => button.Name == "ViewLicense")
                    .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                var license = Assert.Single(dialog.OwnedWindows.OfType<LicenseWindow>());
                await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background);
                var licenseSize = new Avalonia.PixelSize((int)license.Width, (int)license.Height);
                license.Measure(new Avalonia.Size(license.Width, license.Height));
                license.Arrange(new Avalonia.Rect(0, 0, license.Width, license.Height));
                using (var licenseBitmap = new Avalonia.Media.Imaging.RenderTargetBitmap(licenseSize, new Avalonia.Vector(96, 96)))
                {
                    licenseBitmap.Render(license);
                    licenseBitmap.Save(Path.Combine(outputDir, $"S-40-license-{suffix}.png"), new Avalonia.Media.Imaging.PngBitmapEncoderOptions());
                }

                license.Close();
                dialog.Close();
                window.Close();
            }
        }
        finally
        {
            app.RequestedThemeVariant = originalTheme;
        }
    }

    private static string InformationalVersionOf(Assembly assembly) =>
        assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()!.InformationalVersion.Split('+')[0];

    private static MenuItem Find(ItemsControl menu, string name) =>
        Assert.Single(Items(menu), item => item.Name == name);

    private static IEnumerable<MenuItem> Items(ItemsControl menu)
    {
        foreach (var item in menu.Items.OfType<MenuItem>())
        {
            yield return item;
            foreach (var child in Items(item))
                yield return child;
        }
    }

    private static string[] VisibleMenuNames(ItemsControl menu) => menu.Items.OfType<Control>()
        .Where(item => item.IsVisible)
        .Select(item => item is MenuItem action
            ? ((string)action.Header!).Replace("_", "", StringComparison.Ordinal)
            : "---")
        .ToArray();
}
