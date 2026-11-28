using System.Collections.ObjectModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Media.Imaging;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Tsdm.App;
using Tsdm.Core;
using Tsdm.Data;
using Xunit;

namespace Tsdm.UiTests;

public partial class QueryDocumentTests
{
    [AvaloniaFact]
    public async Task QE004_07_TableCreatedAfterConnect_AppearsInListsOnlyAfterCtrlShiftR()
    {
        var tables = new List<string> { "Customers" };
        var metadataSource = new FakeIntelliSenseMetadataSource
        {
            OnLoadDatabaseAsync = (db, _, _) => Task.FromResult(BuildTablesMetadata(db, [.. tables]))
        };
        var session = new FakeQuerySession { Database = "Sales", MetadataSource = metadataSource };
        var window = new MainWindow { ServerConnection = _ => Task.FromResult<IQuerySession>(session) };
        window.Show();
        try
        {
            var tab = OpenQuery(window, FindDock(window));
            var doc = State(tab);
            var view = Assert.IsType<QueryDocumentView>(tab.Content);
            var cache = Assert.IsType<IntelliSenseMetadataCache>(doc.MetadataCache);
            await cache.WaitForIdleAsync(TestContext.Current.CancellationToken);
            view.Editor.TextArea.Focus();
            Update(window);

            // The table is created on the server after the editor connected; the cache is not refreshed.
            tables.Add("Invoices");
            TypeText(window, "SELECT * FROM dbo.");
            Assert.Equal(["Customers"], view.Editor.CompletionPopup.Items.Select(i => i.Label).ToArray());

            window.KeyPress(Key.R, RawInputModifiers.Control | RawInputModifiers.Shift, PhysicalKey.R, null);
            Dispatcher.UIThread.RunJobs();
            Assert.False(view.Editor.CompletionPopup.IsOpen);
            await cache.WaitForIdleAsync(TestContext.Current.CancellationToken);
            Dispatcher.UIThread.RunJobs();

            window.KeyPress(Key.J, RawInputModifiers.Control, PhysicalKey.J, null);
            Dispatcher.UIThread.RunJobs();
            Assert.True(view.Editor.CompletionPopup.IsOpen);
            Assert.Equal(["Customers", "Invoices"], view.Editor.CompletionPopup.Items.Select(i => i.Label).ToArray());
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task QE004_07_RefreshLocalCacheIsInEditMenuAndDisabledWhileDisconnected()
    {
        var (window, _, doc) = await OpenConnectedCompletionEditorAsync();
        try
        {
            var menu = Assert.Single(window.GetVisualDescendants().OfType<Menu>());
            var item = MenuItems(menu).Single(i => i.Name == "RefreshCache");
            Assert.Equal("Refresh Local Cache", item.Header);
            Assert.Equal(new KeyGesture(Key.R, KeyModifiers.Control | KeyModifiers.Shift), item.InputGesture);
            Assert.True(window.Commands["RefreshCache"].CanExecute(null));

            window.Commands["DisconnectQuery"].Execute(null);
            Update(window);
            Assert.Null(doc.Session);
            Assert.False(window.Commands["RefreshCache"].CanExecute(null));
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task QE004_08_TogglingIntelliSenseOff_StopsListsInThatEditorOnly()
    {
        var metadataSource = new FakeIntelliSenseMetadataSource
        {
            OnLoadDatabaseAsync = (db, _, _) => Task.FromResult(BuildRichCompletionDatabaseMetadata(db))
        };
        var session = new FakeQuerySession
        {
            Database = "Sales",
            MetadataSource = metadataSource,
            Sibling = new FakeQuerySession { Spid = 2, Database = "Sales", MetadataSource = metadataSource }
        };
        var window = new MainWindow { ServerConnection = _ => Task.FromResult<IQuerySession>(session) };
        window.Show();
        try
        {
            var dock = FindDock(window);
            var firstTab = OpenQuery(window, dock);
            var secondTab = OpenQuery(window, dock);
            var first = State(firstTab);
            var second = State(secondTab);
            await first.MetadataCache!.WaitForIdleAsync(TestContext.Current.CancellationToken);
            await second.MetadataCache!.WaitForIdleAsync(TestContext.Current.CancellationToken);

            dock.ActiveDockable = firstTab;
            Update(window);
            var firstView = Assert.IsType<QueryDocumentView>(firstTab.Content);
            firstView.Editor.TextArea.Focus();
            Update(window);
            TypeText(window, "SELECT * FROM dbo.");
            Assert.True(firstView.Editor.CompletionPopup.IsOpen);

            // Ctrl+B, Ctrl+I turns the toggle off; the open list closes and no new list opens.
            window.KeyPress(Key.B, RawInputModifiers.Control, PhysicalKey.B, null);
            Dispatcher.UIThread.RunJobs();
            window.KeyPress(Key.I, RawInputModifiers.Control, PhysicalKey.I, null);
            Dispatcher.UIThread.RunJobs();
            Update(window);

            Assert.False(first.IsIntelliSenseEnabled);
            Assert.False(first.IsIntelliSenseActive);
            Assert.False(firstView.Editor.CompletionPopup.IsOpen);
            Assert.False(IntelliSenseToolbarToggle(window).IsChecked);
            var menu = Assert.Single(window.GetVisualDescendants().OfType<Menu>());
            var queryItem = MenuItems(menu).Single(i => i.Name == "IntelliSenseEnabled");
            Assert.False(queryItem.IsChecked);
            Assert.False(window.Commands["ListMembers"].CanExecute(null));
            Assert.False(window.Commands["CompleteWord"].CanExecute(null));
            Assert.False(window.Commands["RefreshCache"].CanExecute(null));

            TypeText(window, "C");
            Assert.False(firstView.Editor.CompletionPopup.IsOpen);
            window.KeyPress(Key.J, RawInputModifiers.Control, PhysicalKey.J, null);
            Dispatcher.UIThread.RunJobs();
            Assert.False(firstView.Editor.CompletionPopup.IsOpen);

            // The other editor keeps IntelliSense.
            dock.ActiveDockable = secondTab;
            Update(window);
            var secondView = Assert.IsType<QueryDocumentView>(secondTab.Content);
            secondView.Editor.TextArea.Focus();
            Update(window);
            Assert.True(second.IsIntelliSenseEnabled);
            Assert.True(IntelliSenseToolbarToggle(window).IsChecked);
            menu.Items.OfType<MenuItem>().Single(i => i.Name == "QueryMenu").Open();
            Update(window);
            Assert.True(queryItem.IsChecked);
            menu.Close();
            secondView.Editor.TextArea.Focus();
            Update(window);
            TypeText(window, "SELECT * FROM dbo.");
            Assert.True(secondView.Editor.CompletionPopup.IsOpen);

            // Turning it back on in the first editor restores lists there.
            dock.ActiveDockable = firstTab;
            Update(window);
            firstView.Editor.TextArea.Focus();
            window.Commands["IntelliSenseEnabled"].Execute(null);
            Update(window);
            Assert.True(first.IsIntelliSenseEnabled);
            window.KeyPress(Key.J, RawInputModifiers.Control, PhysicalKey.J, null);
            Dispatcher.UIThread.RunJobs();
            Assert.True(firstView.Editor.CompletionPopup.IsOpen);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void QE004_08_EnableIntelliSenseOptionSetsTheDefaultForNewEditors()
    {
        using var paths = new TemporaryMessageSettings();
        paths.Store.Set(SettingsStore.IntelliSenseEnabled, false);
        var window = new MainWindow(settings: paths.Store) { OpenDisconnectedNewQuery = true };
        window.Show();
        try
        {
            var doc = State(OpenQuery(window, FindDock(window)));
            Assert.False(doc.IsIntelliSenseEnabled);
            Assert.False(IntelliSenseToolbarToggle(window).IsChecked);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task QE004_10_SqlCmdMode_MakesIntelliSenseInactive()
    {
        var (window, view, doc) = await OpenConnectedCompletionEditorAsync();
        try
        {
            window.Commands["SqlCmdMode"].Execute(null);
            Update(window);
            Assert.True(doc.IsSqlCmdMode);
            Assert.True(doc.IsIntelliSenseEnabled);
            Assert.False(doc.IsIntelliSenseActive);

            TypeText(window, "SELECT * FROM dbo.");
            Assert.False(view.Editor.CompletionPopup.IsOpen);
            Assert.False(window.Commands["ListMembers"].CanExecute(null));
            Assert.False(window.Commands["RefreshCache"].CanExecute(null));

            window.Commands["SqlCmdMode"].Execute(null);
            Update(window);
            Assert.True(doc.IsIntelliSenseActive);
            window.KeyPress(Key.J, RawInputModifiers.Control, PhysicalKey.J, null);
            Dispatcher.UIThread.RunJobs();
            Assert.True(view.Editor.CompletionPopup.IsOpen);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void QE004_10_OpenNewQueriesInSqlCmdMode_StartsEditorInSqlCmdMode()
    {
        using var paths = new TemporaryMessageSettings();
        paths.Store.Set(SettingsStore.QueryOpenSqlCmdMode, true);
        var window = new MainWindow(settings: paths.Store) { OpenDisconnectedNewQuery = true };
        window.Show();
        try
        {
            var doc = State(OpenQuery(window, FindDock(window)));
            Assert.True(doc.IsSqlCmdMode);
            Assert.False(doc.IsIntelliSenseActive);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task QE004_10_ScriptAboveMaximumSize_MakesIntelliSenseInactive()
    {
        using var paths = new TemporaryMessageSettings();
        paths.Store.Set(SettingsStore.IntelliSenseMaxScriptSize, IntelliSenseMaximumScriptSize.Size100KB);
        var session = new FakeQuerySession
        {
            Database = "Sales",
            MetadataSource = new FakeIntelliSenseMetadataSource
            {
                OnLoadDatabaseAsync = (db, _, _) => Task.FromResult(BuildRichCompletionDatabaseMetadata(db))
            }
        };
        var window = new MainWindow(settings: paths.Store)
        {
            ServerConnection = _ => Task.FromResult<IQuerySession>(session)
        };
        window.Show();
        try
        {
            var tab = OpenQuery(window, FindDock(window));
            var doc = State(tab);
            var view = Assert.IsType<QueryDocumentView>(tab.Content);
            await doc.MetadataCache!.WaitForIdleAsync(TestContext.Current.CancellationToken);
            view.Editor.TextArea.Focus();

            var filler = "-- " + new string('x', 100 * 1024) + "\n";
            view.Editor.Text = filler;
            view.Editor.CaretOffset = filler.Length;
            Update(window);
            Assert.False(doc.IsIntelliSenseActive);
            TypeText(window, "SELECT * FROM dbo.");
            Assert.False(view.Editor.CompletionPopup.IsOpen);
            Assert.False(window.Commands["ListMembers"].CanExecute(null));

            // Back under the limit, IntelliSense is active again.
            view.Editor.Text = "SELECT * FROM dbo.";
            view.Editor.CaretOffset = view.Editor.Text.Length;
            Update(window);
            Assert.True(doc.IsIntelliSenseActive);
            window.KeyPress(Key.J, RawInputModifiers.Control, PhysicalKey.J, null);
            Dispatcher.UIThread.RunJobs();
            Assert.True(view.Editor.CompletionPopup.IsOpen);
        }
        finally { window.Close(); }
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void QE004_IntelliSenseOptionsPage_MaximumScriptSizeFollowsEnableIntelliSense(bool dark)
    {
        using var paths = new TemporaryMessageSettings();
        var window = new MainWindow(settings: paths.Store) { Width = 1100, Height = 700 };
        window.RequestedThemeVariant = dark ? ThemeVariant.Dark : ThemeVariant.Light;
        window.Show();
        try
        {
            var options = OpenQueryDefaultsPage(window, "textEditor.transactSql.intelliSense");
            var enable = QueryDefault<CheckBox, bool>(options, SettingsStore.IntelliSenseEnabled);
            var size = QueryDefault<ComboBox, IntelliSenseMaximumScriptSize>(options, SettingsStore.IntelliSenseMaxScriptSize);
            Assert.Equal("Enable IntelliSense", enable.Content);
            Assert.True(enable.IsChecked);
            Assert.True(size.IsEnabled);
            Assert.Equal(
                ["100 KB", "500 KB", "1 MB", "2 MB", "5 MB", "Unlimited"],
                size.Items.Select(item => item is ComboBoxItem { Content: var content } ? content?.ToString() ?? string.Empty : item?.ToString() ?? string.Empty).ToArray());

            if (Environment.GetEnvironmentVariable("TSDM_Q32_CAPTURE_DIR") is { Length: > 0 } directory)
            {
                Directory.CreateDirectory(directory);
                using var bitmap = new RenderTargetBitmap(PixelSize.FromSize(window.ClientSize, 1), new Vector(96, 96));
                bitmap.Render(window);
                bitmap.Save(Path.Combine(directory, $"Q-32-{(dark ? "dark" : "light")}.png"), new PngBitmapEncoderOptions());
            }

            enable.IsChecked = false;
            Update(window);
            Assert.False(paths.Store.Get(SettingsStore.IntelliSenseEnabled));
            size = QueryDefault<ComboBox, IntelliSenseMaximumScriptSize>(options, SettingsStore.IntelliSenseMaxScriptSize);
            Assert.False(size.IsEnabled);
        }
        finally { window.Close(); }
    }

    private static ToggleButton IntelliSenseToolbarToggle(MainWindow window) =>
        window.GetVisualDescendants().OfType<ToggleButton>().First(b => b.Name == "IntelliSenseEnabled");

    private static IEnumerable<MenuItem> MenuItems(ItemsControl menu)
    {
        foreach (var item in menu.Items.OfType<MenuItem>())
        {
            yield return item;
            foreach (var child in MenuItems(item))
                yield return child;
        }
    }

    private static IntelliSenseDatabaseMetadata BuildTablesMetadata(string db, string[] tables) =>
        new(
            db,
            [new IntelliSenseSchema(1, "dbo")],
            [.. tables.Select((name, index) => new IntelliSenseObject(10 + index, 1, "dbo", name, IntelliSenseObjectKind.UserTable))],
            new ReadOnlyDictionary<int, IReadOnlyList<IntelliSenseColumn>>(
                new Dictionary<int, IReadOnlyList<IntelliSenseColumn>>()),
            new ReadOnlyDictionary<int, IReadOnlyList<IntelliSenseParameter>>(
                new Dictionary<int, IReadOnlyList<IntelliSenseParameter>>()),
            []);
}
