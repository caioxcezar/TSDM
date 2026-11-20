using System.Text.Json;
using IToolDock = Dock.Model.Controls.IToolDock;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Dock.Avalonia.Controls;
using Dock.Model.Avalonia.Controls;
using Dock.Model.Controls;
using Dock.Model.Core;
using Dock.Settings;
using Tsdm.App;
using Tsdm.Core;
using Xunit;

namespace Tsdm.UiTests;

public class DockLayoutTests : IDisposable
{
    private readonly string _directory = Directory.CreateTempSubdirectory().FullName;
    private string LayoutFile => Path.Combine(_directory, "window-layout.json");

    private MainWindow OpenWindow()
    {
        var paths = new AppPaths(_directory, _directory, _directory, _directory);
        var window = new MainWindow(new WindowLayoutStore(paths, _ => { }));
        window.Show();
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        return window;
    }

    [AvaloniaFact]
    public void F17_FloatingExplorerAppearsInManagedWindowLayer()
    {
        var previous = DockSettings.UseManagedWindows;
        DockSettings.UseManagedWindows = true;
        try
        {
            var window = OpenWindow();
            try
            {
                var host = Assert.Single(window.GetVisualDescendants().OfType<DockControl>());
                var root = Assert.IsType<RootDock>(host.Layout);
                var explorer = Assert.IsType<Tool>(host.Factory!.FindDockable(root, d => d.Id == "Object Explorer"));

                host.Factory.SplitToWindow((ToolDock)explorer.Owner!, explorer, 100, 100, 300, 400);
                Dispatcher.UIThread.RunJobs();
                window.UpdateLayout();

                Assert.IsType<ManagedHostWindow>(Assert.Single(root.Windows!).Host);
                var tree = Assert.Single(window.GetVisualDescendants().OfType<TreeView>());
                Assert.NotNull(tree.FindAncestorOfType<ManagedWindowLayer>());
            }
            finally { window.Close(); }
        }
        finally { DockSettings.UseManagedWindows = previous; }
    }

    [AvaloniaFact]
    public void F19_NativeToolHostRedocksAndRestoresEditorFocus()
    {
        var window = OpenWindow();
        try
        {
            var host = Assert.Single(window.GetVisualDescendants().OfType<DockControl>());
            var factory = Assert.IsType<ShellDockFactory>(host.Factory);
            var root = Assert.IsType<RootDock>(host.Layout);
            var explorer = Assert.IsType<Tool>(factory.FindDockable(root, d => d.Id == "Object Explorer"));
            window.Commands["NewQuery"].Execute(null);
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
            var editor = Assert.Single(host.GetVisualDescendants().OfType<SqlEditor>());
            Assert.True(editor.TextArea.Focus());

            for (var trip = 0; trip < 2; trip++)
            {
                factory.FloatDockable(explorer);
                Dispatcher.UIThread.RunJobs();
                var floating = Assert.IsType<FloatingToolWindow>(Assert.Single(root.Windows!).Host);
                Assert.Equal("TSDM Tool - Object Explorer", floating.Title);
                Assert.True(floating.IsVisible);
                floating.UpdateLayout();
                var tree = Assert.Single(floating.GetVisualDescendants().OfType<TreeView>());
                tree.Focusable = true;
                Assert.True(tree.Focus());
                var chrome = Assert.Single(floating.GetVisualDescendants().OfType<ToolChromeControl>());
                var menu = Assert.IsType<MenuFlyout>(chrome.ToolFlyout);
                menu.ShowAt(chrome);
                Dispatcher.UIThread.RunJobs();
                var dock = Assert.IsType<MenuItem>(menu.Items[0]);
                Assert.Equal("_Dock", dock.Header);
                Assert.True(dock.Command!.CanExecute(dock.CommandParameter));
                dock.Command.Execute(dock.CommandParameter);
                Dispatcher.UIThread.RunJobs();
                window.UpdateLayout();

                Assert.False(floating.IsVisible);
                Assert.Empty(root.Windows!);
                var pane = Assert.IsAssignableFrom<IToolDock>(explorer.Owner);
                Assert.Equal(Alignment.Left, pane.Alignment);
                Assert.Equal(300d / 1280, pane.Proportion, precision: 4);
                Assert.Same(explorer.Content, Assert.Single(host.GetVisualDescendants().OfType<TreeView>()));
                Assert.True(editor.TextArea.IsFocused);
                window.KeyTextInput(trip.ToString(System.Globalization.CultureInfo.InvariantCulture));
                Assert.Equal(trip == 0 ? "0" : "01", editor.Text);
            }
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void F19_ClosingShellSavesAndRestoresFloatingToolHost()
    {
        var window = OpenWindow();
        var host = Assert.Single(window.GetVisualDescendants().OfType<DockControl>());
        var root = Assert.IsType<RootDock>(host.Layout);
        var explorer = Assert.IsType<Tool>(host.Factory!.FindDockable(root, d => d.Id == "Object Explorer"));
        host.Factory.FloatDockable(explorer);
        var original = Assert.IsType<FloatingToolWindow>(Assert.Single(root.Windows!).Host);
        original.Width = 350;
        original.Height = 420;
        window.Close();
        Assert.False(original.IsVisible);

        window = OpenWindow();
        try
        {
            host = Assert.Single(window.GetVisualDescendants().OfType<DockControl>());
            root = Assert.IsType<RootDock>(host.Layout);
            var restored = Assert.IsType<FloatingToolWindow>(Assert.Single(root.Windows!).Host);
            Assert.True(restored.IsVisible);
            Assert.Equal("TSDM Tool - Object Explorer", restored.Title);
            Assert.Equal(350, restored.Width);
            Assert.Equal(420, restored.Height);
            Assert.Single(restored.GetVisualDescendants().OfType<TreeView>());
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void F17_HoveringEdgeTabPreviewsExplorerUntilPointerLeaves()
    {
        var window = OpenWindow();
        try
        {
            var host = Assert.Single(window.GetVisualDescendants().OfType<DockControl>());
            var root = Assert.IsType<RootDock>(host.Layout);
            var explorer = Assert.IsType<Tool>(host.Factory!.FindDockable(root, d => d.Id == "Object Explorer"));
            host.Factory.PinDockable(explorer);
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();

            var tab = Assert.Single(host.GetVisualDescendants().OfType<ToolPinItemControl>());
            var center = tab.TranslatePoint(new Point(tab.Bounds.Width / 2, tab.Bounds.Height / 2), window)!.Value;
            window.MouseMove(center);
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
            Assert.Same(explorer, root.PinnedDock?.ActiveDockable);
            var tree = Assert.Single(host.GetVisualDescendants().OfType<TreeView>());
            tree.Focusable = true;
            Assert.True(tree.Focus());

            window.MouseMove(new Point(window.Bounds.Width - 50, window.Bounds.Height / 2));
            Assert.Same(explorer, root.PinnedDock?.ActiveDockable);
            Assert.True(host.Focus());
            Assert.Null(root.PinnedDock);
            Assert.Same(explorer, Assert.Single(root.LeftPinnedDockables!));
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void F17_RightEdgeDropSurvivesRestart()
    {
        var window = OpenWindow();
        try
        {
            var host = Assert.Single(window.GetVisualDescendants().OfType<DockControl>());
            var chrome = Assert.Single(host.GetVisualDescendants().OfType<ToolChromeControl>());
            var start = chrome.TranslatePoint(new Point(50, 10), window)!.Value;
            var workspace = host.TranslatePoint(new Point(host.Bounds.Width * 0.65, host.Bounds.Height * 0.25), window)!.Value;
            window.MouseMove(start);
            window.MouseDown(start, MouseButton.Left);
            window.MouseMove(workspace, RawInputModifiers.LeftMouseButton);
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();

            Assert.True(host.IsDraggingDock);
            var selector = Assert.Single(window.GetVisualDescendants().OfType<DockTargetBase>()
                .Select(target => target.GetSelector(DockOperation.Right))
                .OfType<Control>(), control => control.IsEffectivelyVisible &&
                    control.TranslatePoint(new Point(), host)?.X > host.Bounds.Width * 0.9);
            var drop = selector.TranslatePoint(new Point(selector.Bounds.Width / 2, selector.Bounds.Height / 2), window)!.Value;
            window.MouseMove(drop, RawInputModifiers.LeftMouseButton);
            window.MouseUp(drop, MouseButton.Left);
            AssertExplorerOnRight(host);
        }
        finally { window.Close(); }

        window = OpenWindow();
        try { AssertExplorerOnRight(Assert.Single(window.GetVisualDescendants().OfType<DockControl>())); }
        finally { window.Close(); }

        static void AssertExplorerOnRight(DockControl host)
        {
            var explorer = Assert.IsType<Tool>(host.Factory!.FindDockable(host.Layout!, d => d.Id == "Object Explorer"));
            Assert.Equal(Alignment.Right, Assert.IsType<ToolDock>(explorer.Owner).Alignment);
            Assert.Single(host.GetVisualDescendants().OfType<TreeView>());
        }
    }

    [AvaloniaFact]
    public void F18_AutoHideAndRepinRefreshImmediatelyAfterLayoutRestore()
    {
        OpenWindow().Close();
        var window = OpenWindow();
        var host = Assert.Single(window.GetVisualDescendants().OfType<DockControl>());
        var root = Assert.IsType<RootDock>(host.Layout);
        var explorer = Assert.IsType<Tool>(host.Factory!.FindDockable(root, d => d.Id == "Object Explorer"));
        var pin = Assert.Single(host.GetVisualDescendants().OfType<Button>(), b => b.Name == "PART_PinButton" && b.IsVisible);
        var center = pin.TranslatePoint(new Point(pin.Bounds.Width / 2, pin.Bounds.Height / 2), window)!.Value;
        window.MouseMove(center);
        window.MouseDown(center, MouseButton.Left);
        window.MouseUp(center, MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
        Assert.True(host.IsFocused);
        Assert.Same(explorer, Assert.Single(root.LeftPinnedDockables!));
        AssertVisibleEdgeTab(window, host);
        window.Close();

        window = OpenWindow();
        try
        {
            host = Assert.Single(window.GetVisualDescendants().OfType<DockControl>());
            root = Assert.IsType<RootDock>(host.Layout);
            explorer = Assert.IsType<Tool>(Assert.Single(root.LeftPinnedDockables!));
            Assert.IsType<TreeView>(explorer.Content);
            host.Factory!.PreviewPinnedDockable(explorer);
            Assert.Same(explorer, root.PinnedDock!.ActiveDockable);
            host.Factory.UnpinDockable(explorer);
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
            var restoredTree = Assert.Single(host.GetVisualDescendants().OfType<TreeView>());
            Assert.InRange(restoredTree.Bounds.Width, 250, 350);
            Assert.Empty(root.LeftPinnedDockables!);
            Assert.DoesNotContain(host.GetVisualDescendants().OfType<ToolPinnedControl>(), strip => strip.IsEffectivelyVisible);
            Assert.Contains(explorer, Assert.IsType<ToolDock>(explorer.Owner).VisibleDockables!);

            host.Factory.PinDockable(explorer);
            Assert.Same(explorer, Assert.Single(root.LeftPinnedDockables!));
            AssertVisibleEdgeTab(window, host);
        }
        finally { window.Close(); }

        static void AssertVisibleEdgeTab(MainWindow window, DockControl host)
        {
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
            var tab = Assert.Single(host.GetVisualDescendants().OfType<ToolPinItemControl>(),
                tab => tab.IsEffectivelyVisible);
            Assert.True(tab.Bounds.Width > 0 && tab.Bounds.Height > 0);
        }
    }

    [AvaloniaFact]
    public void F13_EscapeInExplorerReturnsKeyboardFocusToDocument()
    {
        var window = OpenWindow();
        try
        {
            var host = Assert.Single(window.GetVisualDescendants().OfType<DockControl>());
            var root = Assert.IsType<RootDock>(host.Layout);
            var dock = Assert.IsType<DocumentDock>(host.Factory!.FindDockable(root, d => d.Id == "documents"));
            var editor = new TextBox();
            var document = new Document { Id = "test", Content = editor };
            host.Factory.AddDockable(dock, document);
            host.Factory.SetActiveDockable(document);
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
            Assert.True(editor.Focus());
            var explorer = Assert.Single(host.GetVisualDescendants().OfType<TreeView>());
            explorer.Focusable = true;
            Assert.True(explorer.Focus());
            window.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);
            Dispatcher.UIThread.RunJobs();
            Assert.True(editor.IsFocused);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void F13_UnversionedDockTreeMigratesWithSavedPaneSize()
    {
        var first = OpenWindow();
        var host = Assert.Single(first.GetVisualDescendants().OfType<DockControl>());
        var pane = Assert.IsType<ToolDock>(host.Factory!.FindDockable(host.Layout!, d => d.Id == "explorer-dock"));
        var documents = Assert.IsType<DocumentDock>(host.Factory.FindDockable(host.Layout!, d => d.Id == "documents"));
        documents.Proportion = 0.6;
        pane.Proportion = 0.4;
        host.Factory.AddDockable(documents, new Document { Id = "previous-query" });
        first.Close();
        using var json = JsonDocument.Parse(File.ReadAllText(LayoutFile));
        File.WriteAllText(LayoutFile, json.RootElement.GetProperty("dock").GetRawText());
        var next = OpenWindow();
        host = Assert.Single(next.GetVisualDescendants().OfType<DockControl>());
        pane = Assert.IsType<ToolDock>(host.Factory!.FindDockable(host.Layout!, d => d.Id == "explorer-dock"));
        Assert.Equal(0.4, pane.Proportion, precision: 2);
        Assert.Null(host.Factory.FindDockable(host.Layout!, d => d.Id == "previous-query"));
        next.Close();
        using var migrated = JsonDocument.Parse(File.ReadAllText(LayoutFile));
        Assert.Equal(1, migrated.RootElement.GetProperty("version").GetInt32());
    }

    [AvaloniaTheory]
    [InlineData("{")]
    [InlineData("{}")]
    public void F13_CorruptLayoutIsArchivedAndDefaultExplorerRestored(string damaged)
    {
        File.WriteAllText(LayoutFile, damaged);
        var window = OpenWindow();
        Assert.Equal(damaged, File.ReadAllText(LayoutFile + ".bad"));
        Assert.Single(window.GetVisualDescendants().OfType<TreeView>());
        window.Close();
    }

    [AvaloniaFact]
    public void F13_FutureLayoutVersionSurvivesOpenAndClose()
    {
        const string newer = """{"version":2,"dock":{}}""";
        File.WriteAllText(LayoutFile, newer);
        OpenWindow().Close();
        Assert.Equal(newer, File.ReadAllText(LayoutFile));
    }

    public void Dispose() => Directory.Delete(_directory, recursive: true);
}
