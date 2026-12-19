using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Dock.Avalonia.Controls;
using Dock.Model.Controls;
using Tsdm.App;
using Tsdm.Core;
using Xunit;
using Document = Dock.Model.Avalonia.Controls.Document;

namespace Tsdm.UiTests;

/// <summary>P2-003 Template Browser window and shipped templates (issue #140).</summary>
public sealed class TemplateBrowserTests : IDisposable
{
    private const string CreateDatabase = "Database/Create Database.sql";
    private readonly string _root = Directory.CreateTempSubdirectory("tsdm-template-ui-").FullName;

    public void Dispose() => Directory.Delete(_root, recursive: true);

    private SettingsStore NewSettings() => new(new AppPaths(_root, _root, _root, _root), _ => { });

    private string UserRoot => TemplateLibrary.UserRootFor(_root);

    [AvaloniaFact]
    public async Task P2003_01_CtrlAltT_ShowsTreeAndRecentlyUsedList()
    {
        var window = new MainWindow(settings: NewSettings());
        window.Show();
        try
        {
            Flush(window);
            window.KeyPress(Key.T, RawInputModifiers.Control | RawInputModifiers.Alt, PhysicalKey.T, "t");
            await WaitUntilAsync(window, () => GetFactory(window).TemplateBrowserView?.IsAttachedToVisualTree() == true);
            var view = GetFactory(window).TemplateBrowserView!;
            var tool = GetFactory(window).GetOpenTools(GetLayout(window)).Single(t => t.Id == ShellDockFactory.TemplateBrowserId);
            Assert.Equal("Template Browser", tool.Title);
            Assert.Equal(Dock.Model.Core.Alignment.Right, ((IToolDock)tool.Owner!).Alignment);

            var root = Assert.IsType<TreeViewItem>(view.RootItem);
            Assert.Equal("SQL Server Templates", AutomationProperties.GetName(root));
            Assert.True(root.IsExpanded);
            var folders = root.Items.OfType<TreeViewItem>().Select(AutomationProperties.GetName).ToArray();
            Assert.Equal(44, folders.Length);
            Assert.Equal("Aggregate", folders[0]);
            Assert.Contains("Database", folders);
            Assert.Equal("Recently Used Templates",
                view.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Name == "TemplateBrowserRecentHeading").Text);
            Assert.True(view.RecentList.IsVisible);
            Assert.Empty(view.RecentList.Items);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task P2003_02_DoubleClickCreateDatabase_OpensUnsavedCopyAndAddsToRecent()
    {
        var window = new MainWindow(settings: NewSettings());
        window.Show();
        try
        {
            var view = await ShowAsync(window);
            Assert.True(view.Select(CreateDatabase));
            Flush(window);
            var item = view.FindItem(CreateDatabase)!;
            Assert.True(item.IsAttachedToVisualTree());
            var existing = OpenDocuments(window).ToArray();
            var before = existing.Length;
            item.RaiseEvent(new TappedEventArgs(InputElement.DoubleTappedEvent, null!) { Source = item });
            await WaitUntilAsync(window, () => OpenDocuments(window).Count == before + 1);

            var tab = Added(window, ref existing);
            Assert.Matches(@"^SQLQuery\d+\.sql", tab.Title);
            Assert.Null(tab.GetValue(MainWindow.CanonicalPathProperty));
            Assert.Equal(TemplateLibrary.ShippedTemplates[CreateDatabase],
                Assert.IsType<QueryDocumentView>(tab.Content).Editor.Text);

            var recent = Assert.Single(view.RecentList.Items.OfType<ListBoxItem>());
            Assert.Equal("Create Database", AutomationProperties.GetName(recent));
            Assert.False(Directory.Exists(UserRoot));

            // Enter on the recent list opens it again.
            view.RecentList.SelectedItem = recent;
            view.RecentList.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Enter, Source = view.RecentList });
            await WaitUntilAsync(window, () => OpenDocuments(window).Count == before + 2);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task P2003_04_EditThenCtrlS_ChangesTemplateAndReopeningShowsIt()
    {
        var window = new MainWindow(settings: NewSettings());
        window.Show();
        try
        {
            var view = await ShowAsync(window);
            var existing = OpenDocuments(window).ToArray();
            var before = existing.Length;
            var edit = MenuItem(view.BuildContextMenu(view.Library.Find(CreateDatabase)), "TemplateBrowserEdit");
            edit.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Avalonia.Controls.MenuItem.ClickEvent));
            await WaitUntilAsync(window, () => OpenDocuments(window).Count == before + 1);

            var file = Path.Combine(UserRoot, "Database", "Create Database.sql");
            var tab = Added(window, ref existing);
            Assert.Equal(CanonicalFilePath.Resolve(file), tab.GetValue(MainWindow.CanonicalPathProperty));
            var editor = Assert.IsType<QueryDocumentView>(tab.Content).Editor;
            editor.Text = "-- edited template\nSELECT 1;\n";
            editor.TextArea.Focus();
            Flush(window);
            window.KeyPress(Key.S, RawInputModifiers.Control, PhysicalKey.S, "s");
            await WaitUntilAsync(window, () => !tab.IsModified);
            Assert.Contains("-- edited template", File.ReadAllText(file), StringComparison.Ordinal);

            await view.OpenAsync(view.Library.Find(CreateDatabase)!);
            await WaitUntilAsync(window, () => OpenDocuments(window).Count == before + 2);
            Assert.Contains("-- edited template",
                Assert.IsType<QueryDocumentView>(Added(window, ref existing).Content).Editor.Text, StringComparison.Ordinal);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task P2003_05_NewFolderAndNewTemplate_PersistAcrossRestarts()
    {
        var settings = NewSettings();
        var window = new MainWindow(settings: settings);
        window.Show();
        try
        {
            var view = await ShowAsync(window);
            var newMenu = MenuItem(view.BuildContextMenu(null), "TemplateBrowserNew");
            Assert.Equal(["TemplateBrowserNewFolder", "TemplateBrowserNewTemplate"],
                newMenu.Items.OfType<MenuItem>().Select(item => item.Name));

            await view.CreateAsync("", TemplateItemKind.Folder);
            Flush(window);
            Assert.NotNull(view.RenameBox);
            Assert.Equal("New Folder", view.RenameBox!.Text);
            view.RenameBox.Text = "Team";
            await view.CommitRenameAsync();

            await view.CreateAsync("Team", TemplateItemKind.Template);
            Flush(window);
            Assert.Equal("New Template", view.RenameBox!.Text);
            view.RenameBox.Text = "Weekly Report";
            await view.CommitRenameAsync();
            Assert.Equal("Team/Weekly Report.sql", view.SelectedItem?.Path);
        }
        finally { window.Close(); }

        Assert.True(File.Exists(Path.Combine(UserRoot, "Team", "Weekly Report.sql")));
        var restarted = new MainWindow(settings: NewSettings());
        restarted.Show();
        try
        {
            var view = await ShowAsync(restarted);
            Assert.NotNull(view.FindItem("Team"));
            Assert.NotNull(view.FindItem("Team/Weekly Report.sql"));
            Assert.Equal("Weekly Report", AutomationProperties.GetName(view.FindItem("Team/Weekly Report.sql")!));
        }
        finally { restarted.Close(); }
    }

    [AvaloniaFact]
    public async Task P2003_06_OpeningATemplate_NeverModifiesTheTemplateFile()
    {
        var library = new TemplateLibrary(UserRoot);
        var file = library.PrepareForEdit(CreateDatabase);
        File.WriteAllText(file, "-- mine\r\nSELECT <value, int, 1>;\r\n");
        var bytes = File.ReadAllBytes(file);
        var written = new DateTime(2026, 1, 2, 3, 4, 5, DateTimeKind.Utc);
        File.SetLastWriteTimeUtc(file, written);

        var window = new MainWindow(settings: NewSettings());
        window.Show();
        try
        {
            var view = await ShowAsync(window);
            var existing = OpenDocuments(window).ToArray();
            var before = existing.Length;
            Assert.True(view.Select(CreateDatabase));
            view.Tree.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Enter, Source = view.Tree });
            await WaitUntilAsync(window, () => OpenDocuments(window).Count == before + 1);
            var tab = Added(window, ref existing);
            var editor = Assert.IsType<QueryDocumentView>(tab.Content).Editor;
            Assert.Equal("-- mine\r\nSELECT <value, int, 1>;\r\n", editor.Text);
            Assert.Null(tab.GetValue(MainWindow.CanonicalPathProperty));

            editor.Text = "SELECT 2;";
            Flush(window);
            Assert.Equal(bytes, File.ReadAllBytes(file));
            Assert.Equal(written, File.GetLastWriteTimeUtc(file));
        }
        finally { window.Close(); }
        Assert.Equal(bytes, File.ReadAllBytes(file));
    }

    [AvaloniaFact]
    public async Task P2003_ContextMenus_MatchSpecAndShippedItemsAreReadOnly()
    {
        var window = new MainWindow(settings: NewSettings());
        window.Show();
        try
        {
            var view = await ShowAsync(window);
            var shipped = view.Library.Find(CreateDatabase);
            var templateMenu = view.BuildContextMenu(shipped);
            Assert.Equal(["TemplateBrowserOpen", "TemplateBrowserEdit", "---", "TemplateBrowserCut", "TemplateBrowserCopy",
                "TemplateBrowserDelete", "TemplateBrowserRename"], Names(templateMenu));
            Assert.Equal(["Open", "Edit", "Cut", "Copy", "Delete", "Rename"],
                templateMenu.Items.OfType<MenuItem>().Select(item => item.Header));
            Assert.False(MenuItem(templateMenu, "TemplateBrowserDelete").IsEnabled);
            Assert.False(MenuItem(templateMenu, "TemplateBrowserRename").IsEnabled);
            Assert.True(MenuItem(templateMenu, "TemplateBrowserCopy").IsEnabled);

            var folderMenu = view.BuildContextMenu(view.Library.Find("Database"));
            Assert.Equal(["TemplateBrowserNew", "TemplateBrowserPaste", "TemplateBrowserDelete", "TemplateBrowserRename",
                "TemplateBrowserSearch"], Names(folderMenu));
            Assert.False(MenuItem(folderMenu, "TemplateBrowserPaste").IsEnabled);

            // Copy a shipped template into a user folder, then rename it in place with F2 and delete it.
            view.SetClipboard(shipped!, move: false);
            var folder = view.Library.CreateFolder("", "Mine");
            view.Refresh();
            Assert.True(MenuItem(view.BuildContextMenu(view.Library.Find(folder)), "TemplateBrowserPaste").IsEnabled);
            await view.PasteAsync(folder);
            Assert.Equal("Mine/Create Database.sql", view.SelectedItem?.Path);
            view.Tree.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.F2, Source = view.Tree });
            Flush(window);
            view.RenameBox!.Text = "Make Database";
            await view.CommitRenameAsync();
            Assert.True(File.Exists(Path.Combine(UserRoot, "Mine", "Make Database.sql")));

            var host = Assert.IsType<TemplateBrowserCommands>(window.Templates);
            host.ConfirmDelete = _ => Task.FromResult(true);
            await view.DeleteAsync(view.Library.Find("Mine/Make Database.sql")!);
            Assert.Null(view.FindItem("Mine/Make Database.sql"));

            host.PromptSearch = () => Task.FromResult<string?>("attach");
            await view.SearchAsync("");
            Assert.Equal("Database/Attach Database.sql", view.SelectedItem?.Path);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task P2003_DraggingATemplate_CarriesItsTextForTheEditor()
    {
        var window = new MainWindow(settings: NewSettings());
        window.Show();
        try
        {
            var view = await ShowAsync(window);
            var data = view.CreateDragData(view.Library.Find(CreateDatabase)!)!;
            Assert.True(ObjectExplorerDragDrop.TryGetImmediateDropText(data, out var text));
            Assert.Equal(TemplateLibrary.ShippedTemplates[CreateDatabase], text);
        }
        finally { window.Close(); }
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task CaptureTemplateBrowserScreenshots(bool dark)
    {
        var directory = Environment.GetEnvironmentVariable("TSDM_CAPTURE_P11_SCREENSHOTS");
        if (string.IsNullOrWhiteSpace(directory))
            return;
        var app = Avalonia.Application.Current!;
        var previous = app.RequestedThemeVariant;
        app.RequestedThemeVariant = dark ? Avalonia.Styling.ThemeVariant.Dark : Avalonia.Styling.ThemeVariant.Light;
        var window = new MainWindow(settings: NewSettings()) { Width = 1280, Height = 800 };
        window.Show();
        try
        {
            var view = await ShowAsync(window);
            await view.OpenAsync(view.Library.Find(CreateDatabase)!);
            Assert.True(view.Select("Database/Attach Database.sql"));
            Flush(window);
            Directory.CreateDirectory(directory);
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
            using var bitmap = new Avalonia.Media.Imaging.RenderTargetBitmap(
                Avalonia.PixelSize.FromSize(window.ClientSize, 1), new Avalonia.Vector(96, 96));
            bitmap.Render(window);
            bitmap.Save(Path.Combine(directory, dark ? "P-11-dark.png" : "P-11-light.png"),
                new Avalonia.Media.Imaging.PngBitmapEncoderOptions());
        }
        finally
        {
            window.Close();
            app.RequestedThemeVariant = previous;
        }
    }

    private static async Task<TemplateBrowserView> ShowAsync(MainWindow window)
    {
        Flush(window);
        window.Commands["TemplateExplorer"].Execute(null);
        await WaitUntilAsync(window, () => GetFactory(window).TemplateBrowserView?.IsAttachedToVisualTree() == true);
        return GetFactory(window).TemplateBrowserView!;
    }

    private static MenuItem MenuItem(ContextMenu menu, string name) =>
        menu.Items.OfType<MenuItem>().Single(item => item.Name == name);

    private static string[] Names(ContextMenu menu) =>
        menu.Items.Select(item => item is Separator ? "---" : ((MenuItem)item!).Name!).ToArray();

    private static ShellDockFactory GetFactory(MainWindow window) =>
        (ShellDockFactory)window.GetVisualDescendants().OfType<DockControl>().Single().Factory!;

    private static IRootDock GetLayout(MainWindow window) =>
        (IRootDock)window.GetVisualDescendants().OfType<DockControl>().Single().Layout!;

    private static IReadOnlyList<Document> OpenDocuments(MainWindow window) =>
        GetFactory(window).GetOpenDocuments(GetLayout(window));

    /// <summary>The document opened since <paramref name="existing"/>; new tabs may open on the left.</summary>
    private static Document Added(MainWindow window, ref Document[] existing)
    {
        var known = existing;
        var added = Assert.Single(OpenDocuments(window), document => !known.Contains(document));
        existing = [.. existing, added];
        return added;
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
}
