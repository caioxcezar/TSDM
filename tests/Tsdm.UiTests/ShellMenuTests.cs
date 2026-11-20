using System.Reflection;
using System.Runtime.InteropServices;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using Dock.Avalonia.Controls;
using Dock.Model.Avalonia.Controls;
using Tsdm.App;
using Tsdm.Core;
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
            object? opened = null;
            window.Commands.Global.RegisterParameterized("OpenRecentFile", value => opened = value);
            window.RecentFiles.Add(path);
            Assert.Equal([.. expected[..^1], "Recent Files", "---", "Exit"], VisibleMenuNames(file));
            var recent = Assert.IsType<MenuItem>(Assert.Single(Find(file, "RecentFiles").Items));
            Assert.True(recent.Command!.CanExecute(recent.CommandParameter));
            recent.Command.Execute(recent.CommandParameter);
            Assert.Equal(path, opened);

            window.RecentFiles.Clear();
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
            string[] keys = ["CloseSolution", "NewProject", "OpenProject", "MergeExtendedEvents",
                "FindInFiles", "ReplaceInFiles", "FormatSql", "SurroundWith", "InsertSnippet",
                "RegisteredServers", "TemplateExplorer", "SolutionExplorer", "TemplateParameters",
                "EstimatedPlan", "ActualPlan", "LiveStatistics", "SqlCmdMode", "SnippetsManager"];
            foreach (var key in keys)
            {
                var item = Find(menu, key);
                Assert.True(item.IsVisible, key);
                Assert.False(item.Command!.CanExecute(null), key);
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
                Assert.Equal(["TSDM", "TSDM Core", "TSDM Data", "SQL client driver", ".NET runtime", "Operating System", "Kernel"],
                    rows.Select(row => row.Split('\t')[0]));
                foreach (var row in rows.Take(3))
                    Assert.True(Version.TryParse(row.Split('\t')[1], out _));

                var driver = typeof(Microsoft.Data.SqlClient.SqlConnection).Assembly;
                var driverVersion = driver.GetCustomAttribute<AssemblyInformationalVersionAttribute>()!.InformationalVersion.Split('+')[0];
                Assert.Equal($"SQL client driver\t{driverVersion}", rows[3]);
                Assert.Equal($".NET runtime\t{RuntimeInformation.FrameworkDescription}", rows[4]);
                Assert.Equal($"Operating System\t{RuntimeInformation.OSDescription}", rows[5]);
                var kernel = OperatingSystem.IsLinux() && File.Exists("/proc/sys/kernel/osrelease")
                    ? File.ReadAllText("/proc/sys/kernel/osrelease").Trim()
                    : Environment.OSVersion.Version.ToString();
                Assert.Equal($"Kernel\t{kernel}", rows[6]);
                foreach (var row in rows)
                {
                    var cells = row.Split('\t');
                    Assert.Equal(2, cells.Length);
                    Assert.Contains(cells[0], text);
                    Assert.Contains(cells[1], text);
                }
                Assert.All(text, label => Assert.True(label is null or "Component Name" or "Version"
                    or "To copy component name and version information, click Copy Info." or "Copy Info" or "OK"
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
