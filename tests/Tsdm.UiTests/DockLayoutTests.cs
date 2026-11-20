using System.Text.Json;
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
    public void F13_AutoHiddenExplorerSurvivesRestartAndUnpinsWithLiveContent()
    {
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
            Assert.Contains(explorer, Assert.IsType<ToolDock>(explorer.Owner).VisibleDockables!);
        }
        finally { window.Close(); }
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
