using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Media.Imaging;
using Avalonia.Platform.Storage;
using Avalonia.Styling;
using Avalonia.VisualTree;
using Dock.Avalonia.Controls;
using Dock.Model.Avalonia.Controls;
using Tsdm.App;
using Tsdm.Core;
using Tsdm.Data;
using Xunit;

namespace Tsdm.UiTests;

public partial class QueryDocumentTests
{
    [AvaloniaFact]
    public async Task SH002_WindowPaneCommandsMoveFocusAndToggleOnlyTheActiveQuery()
    {
        var window = new MainWindow { ServerConnection = _ => Task.FromResult<IQuerySession>(new FakeQuerySession()) };
        window.Show();
        try
        {
            var dock = FindDock(window);
            var first = OpenQuery(window, dock);
            await State(first).ExecuteAsync();
            var second = OpenQuery(window, dock);
            await State(second).ExecuteAsync();
            Update(window);

            var view = Assert.IsType<QueryDocumentView>(second.Content);
            var next = FindWindowAction(window, "NextPane");
            var previous = FindWindowAction(window, "PreviousPane");
            var showResults = FindWindowAction(window, "ShowResultsPane");
            view.Editor.TextArea.Focus();
            Invoke(next);
            Assert.True(view.ResultsPane.IsKeyboardFocusWithin);
            Invoke(previous);
            Assert.True(view.Editor.TextArea.IsFocused);
            window.KeyPressQwerty(PhysicalKey.F6, RawInputModifiers.None);
            Assert.True(view.ResultsPane.IsKeyboardFocusWithin);
            window.KeyPressQwerty(PhysicalKey.F6, RawInputModifiers.Shift);
            Assert.True(view.Editor.TextArea.IsFocused);

            Invoke(next);
            var height = view.ResultsPane.Bounds.Height;
            Invoke(showResults);
            Update(window);
            Assert.False(view.ResultsVisible);
            Assert.True(view.Editor.TextArea.IsFocused);
            Assert.False(next.Command!.CanExecute(null));
            Assert.True(Pane(first).IsVisible);
            Invoke(showResults);
            Update(window);
            Assert.True(view.ResultsVisible);
            Assert.Equal(height, view.ResultsPane.Bounds.Height);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task SH006_RestoreClosedTabUsesBothMenusAndChordInReverseCloseOrder()
    {
        var window = new MainWindow { OpenDisconnectedNewQuery = true };
        window.Show();
        try
        {
            var dock = FindDock(window);
            var first = OpenQuery(window, dock);
            var second = OpenQuery(window, dock);
            Assert.True(State(second).TrySetCustomName("Report.sql"));
            var editor = Assert.IsType<QueryDocumentView>(second.Content).Editor;
            State(second).LoadScript("SELECT 1;");
            editor.Text = "SELECT 2;";
            var restore = FindWindowAction(window, "RestoreClosedTab");
            var header = Assert.IsType<StackPanel>(restore.Header);
            Assert.Equal(["Restore Closed Tab", "Ctrl+K, Ctrl+Z"],
                header.Children.OfType<TextBlock>().Select(text => text.Text));
            Assert.False(restore.Command!.CanExecute(null));

            var factory = Assert.IsType<ShellDockFactory>(dock.Factory);
            var pending = factory.CloseDocumentAsync(second);
            var prompt = Assert.Single(window.OwnedWindows.OfType<SaveChangesDialog>());
            Click(Find<Button>(prompt, "Cancel"));
            Assert.False(await pending);
            Assert.False(restore.Command.CanExecute(null));

            pending = factory.CloseDocumentAsync(second);
            prompt = Assert.Single(window.OwnedWindows.OfType<SaveChangesDialog>());
            Click(Find<Button>(prompt, "DontSave"));
            Assert.True(await pending);
            Assert.True(await factory.CloseDocumentAsync(first));
            Update(window);
            Assert.Empty(dock.VisibleDockables!);

            Invoke(restore);
            Update(window);
            var firstRestored = Assert.IsType<Document>(dock.ActiveDockable);
            Assert.Equal(first.Title, firstRestored.Title);

            window.KeyPressQwerty(PhysicalKey.K, RawInputModifiers.Control);
            window.KeyPressQwerty(PhysicalKey.Z, RawInputModifiers.Control);
            Update(window);
            var secondRestored = Assert.IsType<Document>(dock.ActiveDockable);
            Assert.Equal("Report.sql", State(secondRestored).FileName);
            Assert.Equal("SELECT 1;", Assert.IsType<QueryDocumentView>(secondRestored.Content).Editor.Text);
            Assert.False(restore.Command.CanExecute(null));

            Assert.True(await factory.CloseDocumentAsync(secondRestored));
            var tabRestore = Assert.Single(DocumentTabMenu.CreateItems(factory, firstRestored).OfType<MenuItem>(),
                item => item.Name == "RestoreClosedTab");
            Invoke(tabRestore);
            Update(window);
            Assert.Equal("Report.sql", State(Assert.IsType<Document>(dock.ActiveDockable)).FileName);
            Assert.False(restore.Command.CanExecute(null));
        }
        finally { window.Close(); }
    }

    [AvaloniaTheory]
    [InlineData("query.sql", "query.txt")]
    [InlineData("notes.txt", "notes.sql")]
    public async Task SH006_RestoreClosedFileReadsCurrentContentsInItsOriginalEditor(string name, string savedAs)
    {
        using var paths = new TemporaryMessageSettings();
        var path = Path.Combine(paths.Paths.Config, name);
        var savedPath = Path.Combine(paths.Paths.Config, savedAs);
        await File.WriteAllTextAsync(path, "old contents");
        await File.WriteAllTextAsync(savedPath, "");
        var window = new MainWindow(settings: paths.Store);
        window.PickOpenFiles = async _ =>
            [Assert.IsAssignableFrom<IStorageFile>(await window.StorageProvider.TryGetFileFromPathAsync(path))];
        window.PickSaveFile = _ => window.StorageProvider.TryGetFileFromPathAsync(savedPath);
        window.Show();
        try
        {
            var dock = FindDock(window);
            window.Commands["OpenFileDisconnected"].Execute(null);
            await WaitUntilAsync(window, () => dock.ActiveDockable is Document);
            var closed = Assert.IsType<Document>(dock.ActiveDockable);
            window.Commands["SaveDocumentAs"].Execute(null);
            await WaitUntilAsync(window, () => MainWindow.GetDocumentTooltip(closed) == savedPath);
            var factory = Assert.IsType<ShellDockFactory>(dock.Factory);
            Assert.True(await factory.CloseDocumentAsync(closed));
            await File.WriteAllTextAsync(savedPath, "current contents");

            Invoke(FindWindowAction(window, "RestoreClosedTab"));
            await WaitUntilAsync(window, () => dock.ActiveDockable is Document);
            var restored = Assert.IsType<Document>(dock.ActiveDockable);
            Assert.Equal(savedPath, MainWindow.GetDocumentTooltip(restored));
            Assert.IsType(closed.Content!.GetType(), restored.Content);
            var editor = restored.Content is QueryDocumentView query ? query.Editor : Assert.IsType<SqlEditor>(restored.Content);
            Assert.Equal("current contents", editor.Text);
            Assert.False(restored.IsModified);
            Assert.Single(dock.VisibleDockables!);
        }
        finally { window.Close(); }
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task SH006_RestoreClosedFileCanRetryAfterReadFailure(bool isQuery)
    {
        using var paths = new TemporaryMessageSettings();
        var path = Path.Combine(paths.Paths.Config, isQuery ? "query.sql" : "notes.txt");
        await File.WriteAllTextAsync(path, "old contents");
        var window = new MainWindow(settings: paths.Store);
        window.PickOpenFiles = async _ =>
            [Assert.IsAssignableFrom<IStorageFile>(await window.StorageProvider.TryGetFileFromPathAsync(path))];
        window.Show();
        try
        {
            var dock = FindDock(window);
            window.Commands["OpenFileDisconnected"].Execute(null);
            await WaitUntilAsync(window, () => dock.ActiveDockable is Document);
            var closed = Assert.IsType<Document>(dock.ActiveDockable);
            var factory = Assert.IsType<ShellDockFactory>(dock.Factory);
            Assert.True(await factory.CloseDocumentAsync(closed));
            File.Delete(path);

            var restore = FindWindowAction(window, "RestoreClosedTab");
            Invoke(restore);
            await WaitUntilAsync(window, () => window.OwnedWindows.OfType<ErrorDialog>().Any());
            var error = Assert.Single(window.OwnedWindows.OfType<ErrorDialog>());
            Assert.Null(dock.ActiveDockable);
            Assert.False(restore.Command!.CanExecute(null));
            Click(Find<Button>(error, "ErrorOk"));
            await WaitUntilAsync(window, () => restore.Command.CanExecute(null));
            Assert.True(restore.Command.CanExecute(null));

            await File.WriteAllTextAsync(path, "current contents");
            Invoke(restore);
            await WaitUntilAsync(window, () => dock.ActiveDockable is Document);
            var restored = Assert.IsType<Document>(dock.ActiveDockable);
            Assert.Equal(path, MainWindow.GetDocumentTooltip(restored));
            var editor = isQuery
                ? Assert.IsType<QueryDocumentView>(restored.Content).Editor
                : Assert.IsType<SqlEditor>(restored.Content);
            Assert.Equal("current contents", editor.Text);
            Assert.False(restore.Command.CanExecute(null));
        }
        finally { window.Close(); }
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task CaptureWindowPaneMenu(bool dark)
    {
        var directory = Environment.GetEnvironmentVariable("TSDM_CAPTURE_S34_SCREENSHOTS");
        if (string.IsNullOrWhiteSpace(directory))
            return;
        using var paths = new TemporaryMessageSettings();
        paths.Store.Set(SettingsStore.CheckOpenTransactionsOnClose, false);
        var app = Assert.IsType<DesktopApp>(Application.Current);
        var original = app.SelectedTheme;
        app.SelectTheme(dark ? ThemeVariant.Dark : ThemeVariant.Light);
        var window = new MainWindow(settings: paths.Store)
        {
            Width = 1280,
            Height = 800,
            ServerConnection = _ => Task.FromResult<IQuerySession>(new FakeQuerySession())
        };
        window.Show();
        try
        {
            var dock = FindDock(window);
            OpenQuery(window, dock);
            var closed = OpenQuery(window, dock);
            Assert.True(await Assert.IsType<ShellDockFactory>(dock.Factory).CloseDocumentAsync(closed));
            var tab = OpenQuery(window, dock);
            State(tab).LoadScript("SELECT 1 AS Example;");
            await State(tab).ExecuteAsync();
            Update(window);
            var menu = Assert.Single(window.GetVisualDescendants().OfType<Menu>());
            Assert.Single(menu.Items.OfType<MenuItem>(), item => item.Name == "WindowMenu").IsSubMenuOpen = true;
            Update(window);
            Directory.CreateDirectory(directory);
            using var bitmap = new RenderTargetBitmap(PixelSize.FromSize(window.ClientSize, 1), new Vector(96, 96));
            bitmap.Render(window);
            bitmap.Save(Path.Combine(directory, dark ? "S-34-dark.png" : "S-34-light.png"), new PngBitmapEncoderOptions());
        }
        finally
        {
            window.Close();
            app.SelectTheme(original);
        }
    }

    private static MenuItem FindWindowAction(MainWindow window, string name)
    {
        var menu = Assert.Single(window.GetVisualDescendants().OfType<Menu>());
        var windowMenu = Assert.Single(menu.Items.OfType<MenuItem>(), item => item.Name == "WindowMenu");
        return Assert.Single(windowMenu.Items.OfType<MenuItem>(), item => item.Name == name);
    }

    private static void Invoke(MenuItem item)
    {
        Assert.True(item.Command!.CanExecute(item.CommandParameter));
        item.Command.Execute(item.CommandParameter);
    }
}
