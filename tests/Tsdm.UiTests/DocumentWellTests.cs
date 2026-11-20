using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Dock.Avalonia.Controls;
using Dock.Model.Avalonia.Controls;
using Tsdm.App;
using Tsdm.Core;
using Xunit;

namespace Tsdm.UiTests;

public class DocumentWellTests
{
    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void SH006_NewQueryUsesInsertionPreferenceAndIsActivated(bool insertRight)
    {
        var directory = Directory.CreateTempSubdirectory();
        var paths = new AppPaths(directory.FullName, directory.FullName, directory.FullName, directory.FullName);
        var settings = new SettingsStore(paths, _ => { });
        var window = new MainWindow(settings: settings);
        window.Show();
        try
        {
            var dock = FindDock(window);
            if (insertRight)
            {
                var options = FindAction(window, "Tab Layout Settings");
                options.Flyout!.ShowAt(options);
                Click(Assert.Single(Assert.IsType<MenuFlyout>(options.Flyout).Items.OfType<MenuItem>()));
                options.Flyout.Hide();
                var reloaded = new SettingsStore(paths, _ => { });
                reloaded.Reload();
                Assert.True(reloaded.Get(SettingsStore.InsertNewTabsToRight));
            }
            var first = OpenQuery(window, dock);
            var second = OpenQuery(window, dock);
            Assert.Equal(insertRight ? [first, second] : new[] { second, first }, dock.VisibleDockables);
            Assert.Same(second, dock.ActiveDockable);

            var files = FindAction(window, "Active Files");
            Assert.True(files.IsEnabled);
            files.Flyout!.ShowAt(files);
            var items = Assert.IsType<MenuFlyout>(files.Flyout).Items.OfType<MenuItem>().ToArray();
            Assert.Equal(["SQLQuery1.sql - not connected", "SQLQuery2.sql - not connected"], items.Select(item => Assert.IsType<TextBlock>(item.Header).Text));
            Click(items[0]);
            Assert.Same(first, dock.ActiveDockable);
        }
        finally
        {
            window.Close();
            directory.Delete(recursive: true);
        }
    }

    [AvaloniaFact]
    public async Task SH006_ModifiedTabShowsAsteriskAndSuccessfulSaveClearsIt()
    {
        var filePath = Path.GetTempFileName();
        var window = new MainWindow();
        window.Show();
        try
        {
            var tab = OpenQuery(window, FindDock(window));
            var editor = Assert.IsType<QueryDocumentView>(tab.Content).Editor;
            editor.Text = "SELECT 1;";
            Update(window);
            Assert.True(tab.IsModified);
            Assert.Contains(FindTab(window, tab).GetVisualDescendants().OfType<TextBlock>(), text => text.Text == "*" && text.IsEffectivelyVisible);

            var query = tab.GetValue(QueryDocument.StateProperty)!;
            query.PickFile = async options =>
            {
                Assert.Equal("SQLQuery1.sql", options.SuggestedFileName);
                return Assert.IsAssignableFrom<IStorageFile>(await window.StorageProvider.TryGetFileFromPathAsync(filePath));
            };
            Assert.True(await query.SaveAsync());
            Update(window);
            Assert.False(tab.IsModified);
            Assert.Equal($"{Path.GetFileName(filePath)} - not connected", tab.Title);
            Assert.DoesNotContain(FindTab(window, tab).GetVisualDescendants().OfType<TextBlock>(), text => text.Text == "*" && text.IsEffectivelyVisible);
            Assert.Equal("SELECT 1;", await File.ReadAllTextAsync(filePath));
        }
        finally
        {
            window.Close();
            File.Delete(filePath);
        }
    }

    [AvaloniaFact]
    public void SH006_MiddleClickClosesCleanTabAndPromptsBeforeClosingModifiedTab()
    {
        var window = new MainWindow();
        window.Show();
        try
        {
            var dock = FindDock(window);
            MiddleClick(OpenQuery(window, dock));
            Assert.Empty(dock.VisibleDockables!);
            Assert.Empty(window.OwnedWindows);

            var modified = OpenQuery(window, dock);
            Assert.IsType<QueryDocumentView>(modified.Content).Editor.Text = "SELECT 1;";
            MiddleClick(modified);
            var prompt = Assert.Single(window.OwnedWindows);
            Assert.Contains(prompt.GetVisualDescendants().OfType<TextBlock>(),
                text => text.Text == "Save changes to the following items?");
            Click(FindButton(prompt, "Cancel"));
            Update(window);
            Assert.Same(modified, Assert.Single(dock.VisibleDockables!));

            MiddleClick(modified);
            Click(FindButton(Assert.Single(window.OwnedWindows), "Don’t Save"));
            Update(window);
            Assert.Empty(dock.VisibleDockables!);
        }
        finally { window.Close(); }

        void MiddleClick(Document tab)
        {
            Update(window);
            var control = FindTab(window, tab);
            var center = control.TranslatePoint(control.Bounds.Center - control.Bounds.Position, window)!.Value;
            window.MouseDown(center, MouseButton.Middle);
            window.MouseUp(center, MouseButton.Middle);
            Update(window);
        }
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

    private static DocumentTabStripItem FindTab(Window window, Document tab) =>
        Assert.Single(window.GetVisualDescendants().OfType<DocumentTabStripItem>(), item => item.DataContext == tab);

    private static Button FindAction(Window window, string name)
    {
        Update(window);
        return Assert.Single(window.GetVisualDescendants().OfType<Button>(), button => AutomationProperties.GetName(button) == name);
    }

    private static Button FindButton(Window window, string caption) =>
        Assert.Single(window.GetVisualDescendants().OfType<Button>(), button => Equals(button.Content, caption));

    private static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
    private static void Click(MenuItem item) => item.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));

    private static void Update(Window window)
    {
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
    }
}
