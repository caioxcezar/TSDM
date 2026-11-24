using System.Text.Json;
using IToolDock = Dock.Model.Controls.IToolDock;
using Avalonia;
using Avalonia.Automation;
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

    private MainWindow OpenWindow(SettingsStore? settings = null)
    {
        var paths = new AppPaths(_directory, _directory, _directory, _directory);
        var window = new MainWindow(new WindowLayoutStore(paths, _ => { }), settings);
        window.Show();
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        return window;
    }

    [AvaloniaTheory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void SH006_2_ToolPositionMenuShowsOrderedActionsAndDisablesCurrentState(int state)
    {
        var window = OpenWindow();
        try
        {
            var host = Assert.Single(window.GetVisualDescendants().OfType<DockControl>());
            var factory = Assert.IsType<ShellDockFactory>(host.Factory);
            var explorer = Assert.IsType<Tool>(factory.FindDockable(host.Layout!, d => d.Id == "Object Explorer"));
            switch (state)
            {
                case 1:
                    factory.TabTool(explorer);
                    break;
                case 2:
                    factory.AutoHideTool(explorer);
                    Dispatcher.UIThread.RunJobs();
                    factory.PreviewPinnedDockable(explorer);
                    break;
                case 3:
                    factory.FloatDockable(explorer);
                    break;
            }

            var topLevel = factory.FindRoot(explorer)?.Window?.Host as Window ?? window;
            Dispatcher.UIThread.RunJobs();
            topLevel.UpdateLayout();
            var chrome = topLevel.GetVisualDescendants().OfType<ToolChromeControl>().FirstOrDefault(control => control.IsEffectivelyVisible);
            MenuItem[] items;
            if (chrome?.ToolFlyout is ToolPositionMenu menu)
            {
                var button = Assert.Single(chrome.GetVisualDescendants().OfType<Button>(),
                    button => button.Name == "PART_MenuButton");
                var center = button.TranslatePoint(new Point(button.Bounds.Width / 2, button.Bounds.Height / 2), topLevel)!.Value;
                topLevel.MouseMove(center);
                topLevel.MouseDown(center, MouseButton.Left);
                topLevel.MouseUp(center, MouseButton.Left);
                Dispatcher.UIThread.RunJobs();
                Assert.True(menu.IsOpen);
                var presenter = Assert.IsType<MenuFlyoutPresenter>(menu.Popup.Child);
                presenter.UpdateLayout();
                items = presenter.GetVisualDescendants().OfType<MenuItem>().ToArray();
            }
            else
            {
                Assert.Equal(1, state);
                var tab = Assert.Single(host.GetVisualDescendants().OfType<DocumentTabStripItem>());
                var context = Assert.IsType<ContextMenu>(tab.DocumentContextMenu);
                context.Open();
                Dispatcher.UIThread.RunJobs();
                items = Assert.IsType<MenuItem[]>(context.ItemsSource);
            }

            Assert.Equal(["Doc_k", "Dock in _Tab Group", "_Auto Hide", "Move To _New Window", "-", "_Close"],
                items.Select(item => item.Header));
            Assert.Equal(new KeyGesture(Key.Escape, KeyModifiers.Shift), items[5].InputGesture);
            for (var index = 0; index < 4; index++)
                Assert.Equal(index != state, items[index].Command!.CanExecute(null));
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void SH006_6_ViewReopensTheSameExplorerAtItsPreviousDock()
    {
        var window = OpenWindow();
        try
        {
            var host = Assert.Single(window.GetVisualDescendants().OfType<DockControl>());
            var factory = Assert.IsType<ShellDockFactory>(host.Factory);
            var explorer = Assert.IsType<Tool>(factory.FindDockable(host.Layout!, d => d.Id == "Object Explorer"));
            var original = Assert.IsType<ToolDock>(explorer.Owner);
            var documents = Assert.IsType<DocumentDock>(factory.FindDockable(host.Layout!, d => d.Id == "documents"));
            var right = new ToolDock { Id = "test-right", Alignment = Alignment.Right };
            factory.SplitToDock(documents, right, DockOperation.Right);
            factory.MoveDockable(original, right, explorer, null);
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();

            var explorerView = Assert.IsType<ObjectExplorerView>(explorer.Content);
            var tree = explorerView.Tree;
            Assert.True(tree.Focus());
            window.KeyPress(Key.Escape, RawInputModifiers.Shift, PhysicalKey.Escape, null);
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
            Assert.DoesNotContain(tree, host.GetVisualDescendants());

            var menu = Assert.Single(window.GetVisualDescendants().OfType<Menu>());
            var view = Assert.Single(menu.Items.OfType<MenuItem>(), item => item.Name == "ViewMenu");
            var show = Assert.Single(view.Items.OfType<MenuItem>(), item => item.Name == "ObjectExplorer");
            Assert.True(show.Command!.CanExecute(null));
            show.Command.Execute(null);
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
            Assert.Same(right, explorer.Owner);
            Assert.Same(tree, Assert.Single(host.GetVisualDescendants().OfType<TreeView>()));
            Dispatcher.UIThread.RunJobs();
            Assert.True(tree.IsFocused);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void SH006_6_HiddenExplorerRestoresItsSavedDockAfterRestart()
    {
        var window = OpenWindow();
        var host = Assert.Single(window.GetVisualDescendants().OfType<DockControl>());
        var factory = Assert.IsType<ShellDockFactory>(host.Factory);
        var explorer = Assert.IsType<Tool>(factory.FindDockable(host.Layout!, d => d.Id == "Object Explorer"));
        factory.CloseDockable(explorer);
        window.Close();

        window = OpenWindow();
        try
        {
            host = Assert.Single(window.GetVisualDescendants().OfType<DockControl>());
            Assert.Empty(host.GetVisualDescendants().OfType<TreeView>());
            window.KeyPress(Key.F8, RawInputModifiers.None, PhysicalKey.F8, null);
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
            Assert.Single(host.GetVisualDescendants().OfType<TreeView>());
            explorer = Assert.IsType<Tool>(host.Factory!.FindDockable(host.Layout!, d => d.Id == "Object Explorer"));
            Assert.Equal("explorer-dock", explorer.Owner!.Id);
        }
        finally { window.Close(); }
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void SH006_6_ViewReopensAClosedFloatingExplorer(bool managed)
    {
        var prior = DockSettings.UseManagedWindows;
        DockSettings.UseManagedWindows = managed;
        try
        {
            var window = OpenWindow();
            try
            {
                var host = Assert.Single(window.GetVisualDescendants().OfType<DockControl>());
                var factory = Assert.IsType<ShellDockFactory>(host.Factory);
                var root = Assert.IsType<RootDock>(host.Layout);
                var explorer = Assert.IsType<Tool>(factory.FindDockable(root, d => d.Id == "Object Explorer"));
                if (managed)
                    factory.SplitToWindow((ToolDock)explorer.Owner!, explorer, 100, 100, 300, 400);
                else
                    factory.FloatDockable(explorer);

                var floating = Assert.Single(root.Windows!);
                var originalHost = Assert.IsAssignableFrom<IHostWindow>(floating.Host);
                factory.CloseDockable(explorer);
                Dispatcher.UIThread.RunJobs();
                Assert.Null(floating.Host);
                Assert.Contains(explorer, floating.Layout!.HiddenDockables!);

                window.Commands["ObjectExplorer"].Execute(null);
                Dispatcher.UIThread.RunJobs();
                Assert.NotNull(floating.Host);
                Assert.NotSame(originalHost, floating.Host);
                Assert.Same(floating, factory.FindRoot(explorer)!.Window);
                Assert.Empty(floating.Layout.HiddenDockables!);
            }
            finally { window.Close(); }
        }
        finally { DockSettings.UseManagedWindows = prior; }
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
                var menu = Assert.IsType<ToolPositionMenu>(chrome.ToolFlyout);
                menu.ShowAt(chrome);
                Dispatcher.UIThread.RunJobs();
                var dock = Assert.IsType<MenuItem>(Assert.IsType<MenuFlyoutPresenter>(menu.Popup.Child).Items[0]);
                Assert.Equal("Doc_k", dock.Header);
                Assert.True(dock.Command!.CanExecute(dock.CommandParameter));
                dock.Command.Execute(dock.CommandParameter);
                Dispatcher.UIThread.RunJobs();
                window.UpdateLayout();

                Assert.False(floating.IsVisible);
                Assert.Empty(root.Windows!);
                var pane = Assert.IsAssignableFrom<IToolDock>(explorer.Owner);
                Assert.Equal(Alignment.Left, pane.Alignment);
                Assert.Equal(300d / 1280, pane.Proportion, precision: 4);
                Assert.Same(explorer.Content, Assert.Single(host.GetVisualDescendants().OfType<ObjectExplorerView>()));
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
            Assert.IsType<ObjectExplorerView>(explorer.Content);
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

    [AvaloniaFact]
    public void SH006_5_PushpinCollapsesToolToEdgeTabAndHoverSlidesOverDocumentWell()
    {
        var window = OpenWindow();
        try
        {
            var host = Assert.Single(window.GetVisualDescendants().OfType<DockControl>());
            var root = Assert.IsType<RootDock>(host.Layout);
            var explorer = Assert.IsType<Tool>(host.Factory!.FindDockable(root, d => d.Id == "Object Explorer"));

            var pin = Assert.Single(host.GetVisualDescendants().OfType<Button>(),
                b => b.Name == "PART_PinButton" && b.IsEffectivelyVisible);
            Assert.Equal("Auto Hide", AutomationProperties.GetName(pin));
            Assert.Equal("Auto Hide", ToolTip.GetTip(pin));

            var pinCenter = pin.TranslatePoint(new Point(pin.Bounds.Width / 2, pin.Bounds.Height / 2), window)!.Value;
            window.MouseMove(pinCenter);
            window.MouseDown(pinCenter, MouseButton.Left);
            window.MouseUp(pinCenter, MouseButton.Left);
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();

            Assert.Same(explorer, Assert.Single(root.LeftPinnedDockables!));
            var docControl = Assert.Single(host.GetVisualDescendants().OfType<DocumentDockControl>());
            var collapsedDocWidth = docControl.Bounds.Width;

            var edgeTab = Assert.Single(host.GetVisualDescendants().OfType<ToolPinItemControl>(),
                tab => tab.IsEffectivelyVisible);
            var tabCenter = edgeTab.TranslatePoint(new Point(edgeTab.Bounds.Width / 2, edgeTab.Bounds.Height / 2), window)!.Value;
            window.MouseMove(tabCenter);
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();

            Assert.Same(explorer, root.PinnedDock?.ActiveDockable);
            var overlay = Assert.Single(host.GetVisualDescendants().OfType<PinnedDockControl>(),
                c => c.IsEffectivelyVisible);
            Assert.True(overlay.Bounds.Width > 0);
            Assert.Equal(collapsedDocWidth, docControl.Bounds.Width, precision: 1);

            window.MouseMove(new Point(window.Bounds.Width - 40, window.Bounds.Height / 2));
            Dispatcher.UIThread.RunJobs();
            Assert.Null(root.PinnedDock);

            window.MouseMove(tabCenter);
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
            Assert.Same(explorer, root.PinnedDock?.ActiveDockable);

            var flyoutPin = Assert.Single(overlay.GetVisualDescendants().OfType<Button>(),
                b => b.Name == "PART_PinButton" && b.IsEffectivelyVisible);
            var flyoutPinCenter = flyoutPin.TranslatePoint(new Point(flyoutPin.Bounds.Width / 2, flyoutPin.Bounds.Height / 2), window)!.Value;
            window.MouseMove(flyoutPinCenter);
            window.MouseDown(flyoutPinCenter, MouseButton.Left);
            window.MouseUp(flyoutPinCenter, MouseButton.Left);
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();

            Assert.Empty(root.LeftPinnedDockables!);
            Assert.Contains(explorer, Assert.IsType<ToolDock>(explorer.Owner).VisibleDockables!);
            Assert.True(docControl.Bounds.Width < collapsedDocWidth);
        }
        finally { window.Close(); }
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void SH006_7_AutoHideGroupBehaviorRespectsActiveToolOnlyOption(bool activeOnly)
    {
        var paths = new AppPaths(_directory, _directory, _directory, _directory);
        var settings = new SettingsStore(paths, _ => { });
        settings.Set(SettingsStore.AutoHideAffectsActiveToolOnly, activeOnly);

        var window = OpenWindow(settings);
        try
        {
            var host = Assert.Single(window.GetVisualDescendants().OfType<DockControl>());
            var factory = Assert.IsType<ShellDockFactory>(host.Factory);
            var root = Assert.IsType<RootDock>(host.Layout);
            var explorer = Assert.IsType<Tool>(factory.FindDockable(root, d => d.Id == "Object Explorer"));
            var pane = Assert.IsType<ToolDock>(explorer.Owner);
            var sibling = new Tool { Id = "Properties", Title = "Properties", Content = new TextBlock { Text = "Props" } };
            factory.AddDockable(pane, sibling);
            factory.SetActiveDockable(explorer);
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();

            var pin = Assert.Single(host.GetVisualDescendants().OfType<Button>(),
                b => b.Name == "PART_PinButton" && b.IsEffectivelyVisible);
            var center = pin.TranslatePoint(new Point(pin.Bounds.Width / 2, pin.Bounds.Height / 2), window)!.Value;
            window.MouseMove(center);
            window.MouseDown(center, MouseButton.Left);
            window.MouseUp(center, MouseButton.Left);
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();

            if (activeOnly)
            {
                Assert.Same(explorer, Assert.Single(root.LeftPinnedDockables!));
                Assert.Same(sibling, Assert.Single(pane.VisibleDockables!));
            }
            else
            {
                Assert.Equal(2, root.LeftPinnedDockables!.Count);
                Assert.Contains(explorer, root.LeftPinnedDockables);
                Assert.Contains(sibling, root.LeftPinnedDockables);
                Assert.Empty(pane.VisibleDockables!);

                factory.PreviewPinnedDockable(sibling);
                Dispatcher.UIThread.RunJobs();
                window.UpdateLayout();
                factory.PinDockable(sibling);
                Dispatcher.UIThread.RunJobs();
                window.UpdateLayout();

                Assert.Empty(root.LeftPinnedDockables);
                Assert.Equal(2, pane.VisibleDockables!.Count);
                Assert.Same(sibling, pane.ActiveDockable);
            }
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void SH006_7_AutoHideAllCollapsesAllDockedToolsAndSkipsFloatingAndDocumentTools()
    {
        var window = OpenWindow();
        try
        {
            var host = Assert.Single(window.GetVisualDescendants().OfType<DockControl>());
            var factory = Assert.IsType<ShellDockFactory>(host.Factory);
            var root = Assert.IsType<RootDock>(host.Layout);
            var explorer = Assert.IsType<Tool>(factory.FindDockable(root, d => d.Id == "Object Explorer"));
            var documents = Assert.IsType<DocumentDock>(factory.FindDockable(root, d => d.Id == "documents"));

            var rightTool = new Tool { Id = "RightTool", Title = "Right Tool", Content = new TextBlock { Text = "Right" } };
            var rightPane = new ToolDock
            {
                Id = "right-dock",
                Alignment = Alignment.Right,
                Proportion = 0.2,
                ActiveDockable = rightTool,
                VisibleDockables = factory.CreateList<IDockable>(rightTool)
            };
            factory.SplitToDock(documents, rightPane, DockOperation.Right);

            var floatingTool = new Tool { Id = "FloatingTool", Title = "Floating Tool", Content = new TextBlock { Text = "Float" } };
            var tempPane = new ToolDock
            {
                Id = "temp-dock",
                Alignment = Alignment.Bottom,
                ActiveDockable = floatingTool,
                VisibleDockables = factory.CreateList<IDockable>(floatingTool)
            };
            factory.SplitToDock(documents, tempPane, DockOperation.Bottom);
            factory.FloatDockable(floatingTool);

            var tabbedTool = new Tool { Id = "TabbedTool", Title = "Tabbed Tool", Content = new TextBlock { Text = "Tab" } };
            factory.AddDockable(documents, tabbedTool);

            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();

            var menu = Assert.Single(window.GetVisualDescendants().OfType<Menu>());
            var windowMenu = Assert.Single(menu.Items.OfType<MenuItem>(), item => item.Name == "WindowMenu");
            var autoHideAll = Assert.Single(windowMenu.Items.OfType<MenuItem>(), item => item.Name == "AutoHideAll");
            Assert.True(autoHideAll.Command!.CanExecute(null));

            autoHideAll.Command.Execute(null);
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();

            Assert.Same(explorer, Assert.Single(root.LeftPinnedDockables!));
            Assert.Same(rightTool, Assert.Single(root.RightPinnedDockables!));
            Assert.Single(root.Windows!);
            Assert.False(factory.IsDockablePinned(floatingTool));
            Assert.Contains(tabbedTool, documents.VisibleDockables!);
            Assert.False(factory.IsDockablePinned(tabbedTool));
            Assert.False(autoHideAll.Command.CanExecute(null));

            factory.UnpinDockable(explorer);
            Dispatcher.UIThread.RunJobs();
            Assert.True(autoHideAll.Command.CanExecute(null));
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void SH002_WindowAutoHideTracksFocusedDockedTool()
    {
        var window = OpenWindow();
        try
        {
            var host = Assert.Single(window.GetVisualDescendants().OfType<DockControl>());
            var factory = Assert.IsType<ShellDockFactory>(host.Factory);
            var root = Assert.IsType<RootDock>(host.Layout);
            var explorer = Assert.IsType<Tool>(factory.FindDockable(root, d => d.Id == "Object Explorer"));
            var tree = Assert.IsType<ObjectExplorerView>(explorer.Content).Tree;

            var menu = Assert.Single(window.GetVisualDescendants().OfType<Menu>());
            var windowMenu = Assert.Single(menu.Items.OfType<MenuItem>(), item => item.Name == "WindowMenu");
            var autoHide = Assert.Single(windowMenu.Items.OfType<MenuItem>(), item => item.Name == "AutoHide");

            Assert.True(tree.Focus());
            Dispatcher.UIThread.RunJobs();
            Assert.True(autoHide.Command!.CanExecute(null));

            autoHide.Command.Execute(null);
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();

            Assert.Same(explorer, Assert.Single(root.LeftPinnedDockables!));
            Assert.False(autoHide.Command.CanExecute(null));
        }
        finally { window.Close(); }
    }

    public void Dispose() => Directory.Delete(_directory, recursive: true);
}
