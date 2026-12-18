using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media.Imaging;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Dock.Avalonia.Controls;
using Dock.Model.Avalonia.Controls;
using Tsdm.App;
using Tsdm.Core;
using Xunit;

namespace Tsdm.UiTests;

public class WindowMenuAndDialogTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), $"tsdm-winmenu-{Guid.NewGuid():N}");

    public WindowMenuAndDialogTests() => Directory.CreateDirectory(_directory);

    public void Dispose()
    {
        if (Directory.Exists(_directory))
            Directory.Delete(_directory, recursive: true);
        GC.SuppressFinalize(this);
    }

    [AvaloniaFact]
    public void SH002_WindowMenu_ListsPaneCommandsForQueriesAndMarksActiveDocument()
    {
        var window = OpenWindow();
        try
        {
            var menu = Assert.Single(window.GetVisualDescendants().OfType<Menu>());
            var windowMenu = Find(menu, "WindowMenu");
            string[] paneCommands = ["NextPane", "PreviousPane", "ShowResultsPane"];
            Assert.All(paneCommands, name => Assert.False(Find(windowMenu, name).IsVisible));
            Assert.False(Assert.IsType<Separator>(windowMenu.Items[3]).IsVisible);
            var windowsItem = Find(windowMenu, "Windows");
            Assert.True(windowsItem.Command!.CanExecute(null));
            Assert.DoesNotContain(windowMenu.Items.OfType<MenuItem>(),
                i => i.Name?.StartsWith("WindowDocument_", StringComparison.Ordinal) == true);

            var host = Assert.Single(window.GetVisualDescendants().OfType<DockControl>());
            var dock = Assert.IsType<DocumentDock>(host.Factory!.FindDockable(host.Layout!, d => d.Id == "documents"));

            window.Commands["NewQuery"].Execute(null);
            Dispatcher.UIThread.RunJobs();
            var first = Assert.IsType<Document>(dock.ActiveDockable);

            window.Commands["NewQuery"].Execute(null);
            Dispatcher.UIThread.RunJobs();
            var second = Assert.IsType<Document>(dock.ActiveDockable);

            Assert.Equal(paneCommands, windowMenu.Items.OfType<MenuItem>().Where(item => item.IsVisible)
                .Take(3).Select(item => item.Name));
            Assert.True(Assert.IsType<Separator>(windowMenu.Items[3]).IsVisible);
            Assert.False(Find(windowMenu, "NextPane").Command!.CanExecute(null));
            Assert.False(Find(windowMenu, "PreviousPane").Command!.CanExecute(null));
            Assert.True(Find(windowMenu, "ShowResultsPane").Command!.CanExecute(null));

            var docItems = windowMenu.Items.OfType<MenuItem>()
                .Where(i => i.Name?.StartsWith("WindowDocument_", StringComparison.Ordinal) == true)
                .ToArray();
            Assert.Equal(2, docItems.Length);

            // Positioned immediately above Windows... with no extra separator between them.
            var secondIndex = windowMenu.Items.IndexOf(docItems[1]);
            var windowsIndex = windowMenu.Items.IndexOf(windowsItem);
            Assert.Equal(windowsIndex - 1, secondIndex);

            // New tabs are inserted at index 0 by default, so tab order is [second, first].
            Assert.Equal($"_1 {second.Title}", docItems[0].Header);
            Assert.Equal($"_2 {first.Title}", docItems[1].Header);
            Assert.All(docItems, item => Assert.Equal(MenuItemToggleType.Radio, item.ToggleType));
            Assert.True(docItems[0].IsChecked);
            Assert.False(docItems[1].IsChecked);

            // Clicking document 2 (first) activates it and moves the radio bullet to item 2.
            Assert.True(docItems[1].Command!.CanExecute(docItems[1].CommandParameter));
            docItems[1].Command!.Execute(docItems[1].CommandParameter);
            Dispatcher.UIThread.RunJobs();

            Assert.Same(first, dock.ActiveDockable);
            var refreshed = windowMenu.Items.OfType<MenuItem>()
                .Where(i => i.Name?.StartsWith("WindowDocument_", StringComparison.Ordinal) == true)
                .ToArray();
            Assert.False(refreshed[0].IsChecked);
            Assert.True(refreshed[1].IsChecked);

            window.Commands["Options"].Execute(null);
            Dispatcher.UIThread.RunJobs();
            Assert.IsType<OptionsDocumentView>(Assert.IsType<Document>(dock.ActiveDockable).Content);
            Assert.All(paneCommands, name => Assert.False(Find(windowMenu, name).IsVisible));
            Assert.False(Assert.IsType<Separator>(windowMenu.Items[3]).IsVisible);

            window.Commands["CloseDocument"].Execute(null);
            window.Commands["RestoreClosedTab"].Execute(null);
            Dispatcher.UIThread.RunJobs();
            Assert.IsType<OptionsDocumentView>(Assert.IsType<Document>(dock.ActiveDockable).Content);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void SH002_WindowMenu_ElidesLongTitlesInMiddleAndRespectsMaxWindowMenuItems()
    {
        var paths = new AppPaths(_directory, _directory, _directory, _directory);
        var settings = new SettingsStore(paths, _ => { });
        settings.Set(SettingsStore.WindowMenuItemsCount, 3);

        var window = new MainWindow(settings: settings) { OpenDisconnectedNewQuery = true };
        window.Show();
        try
        {
            var menu = Assert.Single(window.GetVisualDescendants().OfType<Menu>());
            var windowMenu = Find(menu, "WindowMenu");
            var host = Assert.Single(window.GetVisualDescendants().OfType<DockControl>());
            var factory = host.Factory!;
            var dock = Assert.IsType<DocumentDock>(factory.FindDockable(host.Layout!, d => d.Id == "documents"));

            const string longTitle = @"SQLQuery1.sql - DESKTOP-9OIGKR1.master (DESKTOP-9OIGKR1\VMUser (56))";
            var longDoc = new Document { Id = "long-doc", Title = longTitle };
            factory.AddDockable(dock, longDoc);
            factory.SetActiveDockable(longDoc);

            for (var i = 2; i <= 5; i++)
            {
                var doc = new Document { Id = $"doc-{i}", Title = $"SQLQuery{i}.sql" };
                factory.AddDockable(dock, doc);
            }
            Dispatcher.UIThread.RunJobs();

            var docItems = windowMenu.Items.OfType<MenuItem>()
                .Where(i => i.Name?.StartsWith("WindowDocument_", StringComparison.Ordinal) == true)
                .ToArray();
            Assert.Equal(3, docItems.Length);

            var header = Assert.IsType<string>(docItems[0].Header);
            Assert.StartsWith("_1 ", header, StringComparison.Ordinal);
            Assert.Contains("...", header, StringComparison.Ordinal);
            Assert.Equal(longTitle, ToolTip.GetTip(docItems[0]));
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task SH002_WindowsDialog_OpensWhenEmptyAndDisablesDocumentActions()
    {
        var window = OpenWindow();
        try
        {
            var windowsCommand = window.Commands["Windows"];
            Assert.True(windowsCommand.CanExecute(null));
            windowsCommand.Execute(null);
            Dispatcher.UIThread.RunJobs();

            var dialog = Assert.Single(window.OwnedWindows.OfType<WindowsDialog>());
            try
            {
                Assert.Equal("Windows", dialog.Title);
                var list = Assert.Single(dialog.GetVisualDescendants().OfType<ListBox>(), l => l.Name == "WindowsDocumentList");
                Assert.Equal(0, list.ItemCount);

                var activate = FindButton(dialog, "Activate");
                var save = FindButton(dialog, "Save");
                var closeWindows = FindButton(dialog, "CloseWindows");
                var ok = FindButton(dialog, "Ok");

                Assert.False(activate.IsEnabled);
                Assert.False(save.IsEnabled);
                Assert.False(closeWindows.IsEnabled);
                Assert.True(ok.IsEnabled);

                ok.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                await WaitForDialogCloseAsync(window, dialog);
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
    public async Task SH002_WindowsDialog_ListsAllDocumentsAndActivatesSelectedDocument()
    {
        var paths = new AppPaths(_directory, _directory, _directory, _directory);
        var settings = new SettingsStore(paths, _ => { });
        settings.Set(SettingsStore.WindowMenuItemsCount, 2);

        var window = new MainWindow(settings: settings) { OpenDisconnectedNewQuery = true };
        window.Show();
        try
        {
            var host = Assert.Single(window.GetVisualDescendants().OfType<DockControl>());
            var dock = Assert.IsType<DocumentDock>(host.Factory!.FindDockable(host.Layout!, d => d.Id == "documents"));

            window.Commands["NewQuery"].Execute(null);
            Dispatcher.UIThread.RunJobs();
            var doc1 = Assert.IsType<Document>(dock.ActiveDockable);

            window.Commands["NewQuery"].Execute(null);
            Dispatcher.UIThread.RunJobs();

            window.Commands["NewQuery"].Execute(null);
            Dispatcher.UIThread.RunJobs();
            var doc3 = Assert.IsType<Document>(dock.ActiveDockable);
            Assert.Same(doc3, dock.ActiveDockable);

            window.Commands["Windows"].Execute(null);
            Dispatcher.UIThread.RunJobs();
            var dialog = Assert.Single(window.OwnedWindows.OfType<WindowsDialog>());
            try
            {
                var list = Assert.Single(dialog.GetVisualDescendants().OfType<ListBox>(), l => l.Name == "WindowsDocumentList");
                // Dialog shows all 3 documents even though Window menu is capped at 2; doc3 is active at index 0.
                Assert.Equal(3, list.ItemCount);
                Assert.Single(list.SelectedItems!);
                Assert.Equal(0, list.SelectedIndex);

                // Select doc1 (at index 2 in tab order) and click Activate.
                list.SelectedItems!.Clear();
                list.SelectedItems.Add(list.Items[2]!);
                Dispatcher.UIThread.RunJobs();

                var activate = FindButton(dialog, "Activate");
                Assert.True(activate.IsEnabled);
                activate.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                await WaitForDialogCloseAsync(window, dialog);

                Assert.Same(doc1, dock.ActiveDockable);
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
    public async Task SH002_WindowsDialog_SavesSelectedModifiedDocumentsAndClearsModifiedMarker()
    {
        var window = OpenWindow();
        try
        {
            var host = Assert.Single(window.GetVisualDescendants().OfType<DockControl>());
            var factory = host.Factory!;
            var dock = Assert.IsType<DocumentDock>(factory.FindDockable(host.Layout!, d => d.Id == "documents"));

            var savedFirst = false;
            var savedSecond = false;
            var doc1 = CreateSavableDoc("doc-1", "First.sql", Path.Combine(_directory, "First.sql"), () =>
            {
                savedFirst = true;
            });
            var doc2 = CreateSavableDoc("doc-2", "Second.sql", Path.Combine(_directory, "Second.sql"), () =>
            {
                savedSecond = true;
            });
            var optionsDoc = new Document { Id = "doc-opt", Title = "Options" };

            factory.AddDockable(dock, doc1);
            factory.AddDockable(dock, doc2);
            factory.AddDockable(dock, optionsDoc);
            factory.SetActiveDockable(optionsDoc);
            Dispatcher.UIThread.RunJobs();

            window.Commands["Windows"].Execute(null);
            Dispatcher.UIThread.RunJobs();
            var dialog = Assert.Single(window.OwnedWindows.OfType<WindowsDialog>());
            try
            {
                var list = Assert.Single(dialog.GetVisualDescendants().OfType<ListBox>(), l => l.Name == "WindowsDocumentList");
                var activate = FindButton(dialog, "Activate");
                var save = FindButton(dialog, "Save");
                var closeWindows = FindButton(dialog, "CloseWindows");

                // Active document is Options (not savable): Activate & Close enabled, Save disabled.
                Assert.True(activate.IsEnabled);
                Assert.False(save.IsEnabled);
                Assert.True(closeWindows.IsEnabled);

                // Select both modified savable documents: Activate disabled, Save & Close enabled.
                list.SelectedItems!.Clear();
                list.SelectedItems.Add(list.Items[0]!);
                list.SelectedItems.Add(list.Items[1]!);
                Dispatcher.UIThread.RunJobs();

                Assert.False(activate.IsEnabled);
                Assert.True(save.IsEnabled);
                Assert.True(closeWindows.IsEnabled);

                save.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Dispatcher.UIThread.RunJobs();

                Assert.True(savedFirst);
                Assert.True(savedSecond);
                Assert.False(doc1.IsModified);
                Assert.False(doc2.IsModified);
                Assert.True(dialog.IsVisible);

                FindButton(dialog, "Ok").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                await WaitForDialogCloseAsync(window, dialog);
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

        static Document CreateSavableDoc(string id, string title, string path, Action onSave)
        {
            var doc = new Document { Id = id, Title = title, IsModified = true };
            MainWindow.SetDocumentTooltip(doc, path);
            var scope = new CommandScope();
            scope.Register("SaveDocument", () =>
            {
                onSave();
                doc.IsModified = false;
            });
            doc.SetValue(MainWindow.CommandScopeProperty, scope);
            return doc;
        }
    }

    [AvaloniaFact]
    public async Task SH002_WindowsDialog_ClosesMultipleSelectedDocumentsAndHandlesSavePrompt()
    {
        var window = OpenWindow();
        try
        {
            var host = Assert.Single(window.GetVisualDescendants().OfType<DockControl>());
            var dock = Assert.IsType<DocumentDock>(host.Factory!.FindDockable(host.Layout!, d => d.Id == "documents"));

            // Open 3 query documents: doc1 unmodified, doc2 modified, doc3 unmodified.
            window.Commands["NewQuery"].Execute(null);
            Dispatcher.UIThread.RunJobs();
            var doc1 = Assert.IsType<Document>(dock.ActiveDockable);

            window.Commands["NewQuery"].Execute(null);
            Dispatcher.UIThread.RunJobs();
            var doc2 = Assert.IsType<Document>(dock.ActiveDockable);
            Assert.IsType<QueryDocumentView>(doc2.Content).Editor.Text = "SELECT 42;";
            Dispatcher.UIThread.RunJobs();
            Assert.True(doc2.IsModified);

            window.Commands["NewQuery"].Execute(null);
            Dispatcher.UIThread.RunJobs();
            var doc3 = Assert.IsType<Document>(dock.ActiveDockable);

            window.Commands["Windows"].Execute(null);
            Dispatcher.UIThread.RunJobs();
            var dialog = Assert.Single(window.OwnedWindows.OfType<WindowsDialog>());
            try
            {
                var list = Assert.Single(dialog.GetVisualDescendants().OfType<ListBox>(), l => l.Name == "WindowsDocumentList");
                Assert.Equal(3, list.ItemCount);

                // Tab order is [doc3, doc2, doc1]. Select doc3 (unmodified) and doc2 (modified) and click Close Window(s).
                list.SelectedItems!.Clear();
                list.SelectedItems.Add(list.Items[0]!);
                list.SelectedItems.Add(list.Items[1]!);
                Dispatcher.UIThread.RunJobs();

                FindButton(dialog, "CloseWindows").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Dispatcher.UIThread.RunJobs();

                // doc2 triggers SaveChangesDialog: click Don't Save to discard and close.
                var prompt = Assert.Single(window.OwnedWindows.OfType<SaveChangesDialog>());
                FindButton(prompt, "DontSave").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                await WaitForDialogCloseAsync(window, prompt);
                Dispatcher.UIThread.RunJobs();

                // Only doc1 remains open in both the document well and the dialog list.
                Assert.Equal([doc1], dock.VisibleDockables!.OfType<Document>().ToArray());
                Assert.Equal(1, list.ItemCount);
                Assert.True(dialog.IsVisible);

                FindButton(dialog, "Ok").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                await WaitForDialogCloseAsync(window, dialog);
            }
            finally
            {
                if (dialog.IsVisible)
                    dialog.Close();
            }

            // Window menu reflects only the 1 remaining document.
            var menu = Assert.Single(window.GetVisualDescendants().OfType<Menu>());
            var windowMenu = Find(menu, "WindowMenu");
            var remainingMenuItems = windowMenu.Items.OfType<MenuItem>()
                .Where(i => i.Name?.StartsWith("WindowDocument_", StringComparison.Ordinal) == true)
                .ToArray();
            Assert.Single(remainingMenuItems);
            Assert.Equal($"_1 {doc1.Title}", remainingMenuItems[0].Header);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task SH002_WindowsDialog_SortsByNameAndPathColumns()
    {
        var window = OpenWindow();
        try
        {
            var host = Assert.Single(window.GetVisualDescendants().OfType<DockControl>());
            var factory = host.Factory!;
            var dock = Assert.IsType<DocumentDock>(factory.FindDockable(host.Layout!, d => d.Id == "documents"));

            var b = new Document { Id = "b", Title = "Beta.sql" };
            MainWindow.SetDocumentTooltip(b, "/z/Beta.sql");
            var a = new Document { Id = "a", Title = "Alpha.sql" };
            MainWindow.SetDocumentTooltip(a, "/a/Alpha.sql");
            factory.AddDockable(dock, b);
            factory.AddDockable(dock, a);
            factory.SetActiveDockable(a);
            Dispatcher.UIThread.RunJobs();

            window.Commands["Windows"].Execute(null);
            Dispatcher.UIThread.RunJobs();
            var dialog = Assert.Single(window.OwnedWindows.OfType<WindowsDialog>());
            try
            {
                var list = Assert.Single(dialog.GetVisualDescendants().OfType<ListBox>(), l => l.Name == "WindowsDocumentList");
                var sortName = FindButton(dialog, "SortByName");
                var sortPath = FindButton(dialog, "SortByPath");

                // Click Name header -> ascending (Alpha, Beta), click again -> descending (Beta, Alpha).
                sortName.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Dispatcher.UIThread.RunJobs();
                dialog.UpdateLayout();
                Assert.Equal(["Alpha.sql", "Beta.sql"], RowNames(list));

                sortName.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Dispatcher.UIThread.RunJobs();
                dialog.UpdateLayout();
                Assert.Equal(["Beta.sql", "Alpha.sql"], RowNames(list));

                // Click Path header -> ascending (/a/Alpha.sql, /z/Beta.sql).
                sortPath.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Dispatcher.UIThread.RunJobs();
                dialog.UpdateLayout();
                Assert.Equal(["Alpha.sql", "Beta.sql"], RowNames(list));

                FindButton(dialog, "Ok").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                await WaitForDialogCloseAsync(window, dialog);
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

        // Item order, not visual order: Avalonia 12.2 can reorder realized containers in the panel.
        static string[] RowNames(ListBox list) => list.GetRealizedContainers()
            .Select(item => (Index: list.IndexFromContainer(item), Item: item))
            .Where(row => row.Index >= 0)
            .OrderBy(row => row.Index)
            .Select(row => row.Item.GetVisualDescendants().OfType<TextBlock>().First().Text!)
            .ToArray();
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void CaptureWindowsDialogScreenshots(bool dark)
    {
        var directory = Environment.GetEnvironmentVariable("TSDM_CAPTURE_S05_SCREENSHOTS");
        if (string.IsNullOrWhiteSpace(directory))
            return;

        var app = Assert.IsType<DesktopApp>(Application.Current);
        var original = app.SelectedTheme;
        app.SelectTheme(dark ? ThemeVariant.Dark : ThemeVariant.Default);
        var window = OpenWindow();
        try
        {
            var host = Assert.Single(window.GetVisualDescendants().OfType<DockControl>());
            var factory = host.Factory!;
            var dock = Assert.IsType<DocumentDock>(factory.FindDockable(host.Layout!, d => d.Id == "documents"));

            var query1 = new Document
            {
                Id = "cap-1",
                Title = "MonthlySales.sql - prod-sql01.Reporting (sa (56))",
                IsModified = true
            };
            var scope1 = new CommandScope();
            scope1.Register("SaveDocument", () => { });
            query1.SetValue(MainWindow.CommandScopeProperty, scope1);
            MainWindow.SetDocumentTooltip(query1, "/home/user/queries/MonthlySales.sql");
            var query2 = new Document
            {
                Id = "cap-2",
                Title = "SQLQuery1.sql - prod-sql01.master (sa (58))"
            };
            var query3 = new Document
            {
                Id = "cap-3",
                Title = "IndexMaintenance.sql - dev-sql02.AppDb (dev (61))"
            };
            MainWindow.SetDocumentTooltip(query3, "/home/user/queries/IndexMaintenance.sql");

            factory.AddDockable(dock, query3);
            factory.AddDockable(dock, query2);
            factory.AddDockable(dock, query1);
            factory.SetActiveDockable(query1);
            Dispatcher.UIThread.RunJobs();

            window.Commands["Windows"].Execute(null);
            Dispatcher.UIThread.RunJobs();
            var dialog = Assert.Single(window.OwnedWindows.OfType<WindowsDialog>());
            try
            {
                dialog.UpdateLayout();
                Dispatcher.UIThread.RunJobs();
                Directory.CreateDirectory(directory);
                var size = dialog.ClientSize;
                using var bitmap = new RenderTargetBitmap(PixelSize.FromSize(size, 1), new Vector(96, 96));
                bitmap.Render(dialog);
                bitmap.Save(Path.Combine(directory, $"S-05-{(dark ? "dark" : "light")}.png"), new PngBitmapEncoderOptions());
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
            app.SelectTheme(original);
        }
    }

    private MainWindow OpenWindow()
    {
        var paths = new AppPaths(_directory, _directory, _directory, _directory);
        var settings = new SettingsStore(paths, _ => { });
        var window = new MainWindow(settings: settings) { OpenDisconnectedNewQuery = true };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        return window;
    }

    private static Button FindButton(Window dialog, string name) =>
        Assert.Single(dialog.GetVisualDescendants().OfType<Button>(), b => b.Name == name);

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

    private static async Task WaitForDialogCloseAsync(Window owner, Window dialog)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        while (dialog.IsVisible || owner.OwnedWindows.Contains(dialog))
        {
            Dispatcher.UIThread.RunJobs();
            await Task.Delay(10, timeout.Token);
        }
    }
}
