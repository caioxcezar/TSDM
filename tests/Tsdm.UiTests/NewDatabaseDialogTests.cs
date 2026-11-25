using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using Avalonia.Media.Imaging;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Dock.Model.Avalonia.Controls;
using Tsdm.App;
using Tsdm.Core;
using Xunit;

namespace Tsdm.UiTests;

public class NewDatabaseDialogTests
{
    private static readonly NewDatabaseDefaults ServerDefaults = new(
        PrimaryData: new NewDatabaseFileDefaults(
            InitialSizeMb: 16,
            Autogrowth: new DatabaseFileAutogrowth(Enabled: true, IsPercent: false, GrowthValue: 64, MaxSizeMb: null),
            DefaultPath: "/var/opt/mssql/data"),
        Log: new NewDatabaseFileDefaults(
            InitialSizeMb: 8,
            Autogrowth: new DatabaseFileAutogrowth(Enabled: true, IsPercent: false, GrowthValue: 32, MaxSizeMb: 2048),
            DefaultPath: "/var/opt/mssql/log"),
        DefaultDataPath: "/var/opt/mssql/data",
        DefaultLogPath: "/var/opt/mssql/log",
        ModelRecoveryModel: "FULL",
        ModelCompatibilityLevel: 160,
        ModelCollation: "SQL_Latin1_General_CP1_CI_AS");

    [AvaloniaFact]
    public async Task DLG005_1_DatabasesContextMenuOpensNewDatabaseWithFourPages()
    {
        using var harness = new MainWindowHarness();
        await harness.SelectDatabasesFolderAsync();

        var explorerView = harness.Window.GetVisualDescendants().OfType<ObjectExplorerView>().Single();
        var items = explorerView.BuildNodeContextMenuItems(harness.DatabasesFolder);
        var newDbItem = items.OfType<MenuItem>().First(item => item.Name == "ObjectExplorerNewDatabase");
        Assert.True(newDbItem.Command!.CanExecute(null));

        newDbItem.Command.Execute(null);
        await IdleAsync();

        var dialog = Assert.Single(harness.Window.OwnedWindows);
        Assert.Equal("New Database", dialog.Title);

        var pageList = Find<ListBox>(dialog, "TaskPages");
        var pageTitles = pageList.Items.Cast<TaskDialogPage<INewDatabaseSession>>().Select(p => p.Title).ToArray();
        Assert.Equal(new[] { "General", "Options", "Filegroups", "Extended Properties" }, pageTitles);
        dialog.Close();
    }

    [AvaloniaFact]
    public async Task DLG005_2_FilesGridStartsWithPrimaryDataAndLogRowsFromServerDefaults()
    {
        using var harness = new MainWindowHarness();
        var dialog = await harness.OpenDialogAsync();

        var page = Find<NewDatabaseGeneralPage>(dialog, "NewDatabaseGeneralPage");
        Assert.Equal(2, page.Model.Files.Count);

        var dataRow = page.Model.Files[0];
        Assert.Equal(DatabaseFileType.Data, dataRow.FileType);
        Assert.Equal("PRIMARY", dataRow.Filegroup);
        Assert.Equal(16, dataRow.InitialSizeMb);
        Assert.Equal("By 64 MB, Unlimited", dataRow.AutogrowthDisplay);
        Assert.Equal("/var/opt/mssql/data", dataRow.Path);

        var logRow = page.Model.Files[1];
        Assert.Equal(DatabaseFileType.Log, logRow.FileType);
        Assert.Null(logRow.Filegroup);
        Assert.Equal(8, logRow.InitialSizeMb);
        Assert.Equal("By 32 MB, Limited to 2048 MB", logRow.AutogrowthDisplay);
        Assert.Equal("/var/opt/mssql/log", logRow.Path);

        var fullText = Find<CheckBox>(dialog, "NewDatabaseFullText");
        Assert.True(fullText.IsChecked);
        Assert.False(fullText.IsEnabled);

        var remove = Find<Button>(dialog, "NewDatabaseRemoveFile");
        Assert.False(remove.IsEnabled);

        dialog.Close();
    }

    [AvaloniaFact]
    public async Task DLG005_3_TypingShopFillsLogicalNamesShopAndShopLog()
    {
        using var harness = new MainWindowHarness();
        var dialog = await harness.OpenDialogAsync();

        var nameBox = Find<TextBox>(dialog, "NewDatabaseName");
        nameBox.Text = "Shop";
        await IdleAsync();

        var page = Find<NewDatabaseGeneralPage>(dialog, "NewDatabaseGeneralPage");
        Assert.Equal("Shop", page.Model.Files[0].LogicalName);
        Assert.Equal("Shop_log", page.Model.Files[1].LogicalName);

        var logicalBoxes = dialog.GetVisualDescendants()
            .OfType<TextBox>()
            .Where(box => box.Name == "FileLogicalName")
            .ToArray();
        Assert.Equal(2, logicalBoxes.Length);
        Assert.Equal("Shop", logicalBoxes[0].Text);
        Assert.Equal("Shop_log", logicalBoxes[1].Text);

        dialog.Close();
    }

    [AvaloniaFact]
    public async Task DLG005_4_OkWithOnlyNameCreatesDatabaseAndSelectsItUnderDatabases()
    {
        using var harness = new MainWindowHarness();
        var dialog = await harness.OpenDialogAsync();

        Find<TextBox>(dialog, "NewDatabaseName").Text = "Shop";
        await IdleAsync();

        Click(Find<Button>(dialog, "TaskOK"));
        await IdleAsync();

        Assert.False(dialog.IsVisible);
        Assert.Single(harness.Session.ExecutedBatches);
        Assert.Contains("CREATE DATABASE [Shop]", harness.Session.ExecutedBatches[0], StringComparison.Ordinal);

        Assert.NotNull(harness.Window.Explorer.SelectedNode);
        Assert.Equal(ObjectExplorerFolderKind.Database, harness.Window.Explorer.SelectedNode!.FolderKind);
        Assert.Equal("Shop", harness.Window.Explorer.SelectedNode.DatabaseName);
        Assert.True(harness.DatabasesFolder.IsExpanded);
    }

    [AvaloniaFact]
    public async Task DLG005_5_OkWithEmptyNameShowsValidationAndExecutesNothing()
    {
        using var harness = new MainWindowHarness();
        var dialog = await harness.OpenDialogAsync();

        Click(Find<Button>(dialog, "TaskOK"));
        await IdleAsync();

        Assert.True(dialog.IsVisible);
        var validation = Find<TextBlock>(dialog, "TaskValidation");
        Assert.True(validation.IsVisible);
        Assert.False(string.IsNullOrWhiteSpace(validation.Text));
        Assert.Empty(harness.Session.ExecutedBatches);

        dialog.Close();
    }

    [AvaloniaFact]
    public async Task DLG005_6_ExistingNameShowsServerErrorInErrorBoxAndKeepsDialogOpen()
    {
        using var harness = new MainWindowHarness(
            onCreate: _ => throw new InvalidOperationException("Database 'Shop' already exists. Choose a different database name."));
        var dialog = await harness.OpenDialogAsync();

        Find<TextBox>(dialog, "NewDatabaseName").Text = "Shop";
        await IdleAsync();

        Click(Find<Button>(dialog, "TaskOK"));
        await IdleAsync();

        var errorBox = Assert.IsType<ErrorDialog>(Assert.Single(dialog.OwnedWindows));
        var errorTexts = errorBox.GetLogicalDescendants()
            .OfType<TextBlock>()
            .Select(tb => tb.Text ?? string.Empty)
            .ToArray();
        Assert.Contains(errorTexts, text => text.Contains("already exists", StringComparison.OrdinalIgnoreCase));

        errorBox.Close();
        await IdleAsync();

        Assert.True(dialog.IsVisible);
        dialog.Close();
    }

    [AvaloniaFact]
    public async Task DLG005_7_AddAppendsDataRowAndRemoveDeletesOnlyUserAddedRows()
    {
        using var harness = new MainWindowHarness();
        var dialog = await harness.OpenDialogAsync();

        var page = Find<NewDatabaseGeneralPage>(dialog, "NewDatabaseGeneralPage");
        var add = Find<Button>(dialog, "NewDatabaseAddFile");
        var remove = Find<Button>(dialog, "NewDatabaseRemoveFile");
        var list = Find<ListBox>(dialog, "NewDatabaseFilesList");

        Assert.Equal(2, page.Model.Files.Count);
        Assert.False(remove.IsEnabled);

        Click(add);
        await IdleAsync();

        Assert.Equal(3, page.Model.Files.Count);
        Assert.Equal(DatabaseFileType.Data, page.Model.Files[2].FileType);
        Assert.True(remove.IsEnabled);

        // Selecting an initial row disables Remove.
        list.SelectedIndex = 0;
        await IdleAsync();
        Assert.False(remove.IsEnabled);

        // Selecting the user-added row enables Remove and deletes it.
        list.SelectedIndex = 2;
        await IdleAsync();
        Assert.True(remove.IsEnabled);

        Click(remove);
        await IdleAsync();
        Assert.Equal(2, page.Model.Files.Count);
        Assert.False(remove.IsEnabled);

        dialog.Close();
    }

    [AvaloniaFact]
    public async Task DLG005_10_ScriptToNewQueryWindowProducesRunnableScriptAndCreatesNothing()
    {
        using var harness = new MainWindowHarness();
        var dialog = await harness.OpenDialogAsync();

        Find<TextBox>(dialog, "NewDatabaseName").Text = "Shop";
        await IdleAsync();

        Click(Find<SplitButton>(dialog, "TaskScript"));
        await IdleAsync();

        Assert.True(dialog.IsVisible);
        Assert.Empty(harness.Session.ExecutedBatches);

        var queryView = harness.Window.GetVisualDescendants().OfType<QueryDocumentView>().Single();
        var sql = queryView.Editor.Text;
        Assert.Contains("CREATE DATABASE [Shop]", sql, StringComparison.Ordinal);
        Assert.Contains("NAME = N'Shop'", sql, StringComparison.Ordinal);
        Assert.Contains("NAME = N'Shop_log'", sql, StringComparison.Ordinal);
        Assert.Contains("GO", sql, StringComparison.Ordinal);

        dialog.Close();
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task DLG005_CaptureScreenshots(bool dark)
    {
        var app = Assert.IsType<DesktopApp>(Application.Current);
        var previousTheme = app.RequestedThemeVariant;
        app.RequestedThemeVariant = dark ? ThemeVariant.Dark : ThemeVariant.Light;
        try
        {
            using var harness = new MainWindowHarness();
            var dialog = await harness.OpenDialogAsync();
            try
            {
                Find<TextBox>(dialog, "NewDatabaseName").Text = "Shop";
                await IdleAsync();

                var directory = Environment.GetEnvironmentVariable("TSDM_D12_CAPTURE_DIR");
                if (!string.IsNullOrWhiteSpace(directory))
                {
                    Directory.CreateDirectory(directory);
                    dialog.UpdateLayout();
                    using var bitmap = new RenderTargetBitmap(PixelSize.FromSize(dialog.ClientSize, 1), new Vector(96, 96));
                    bitmap.Render(dialog);
                    bitmap.Save(Path.Combine(directory, $"D-12-{(dark ? "dark" : "light")}.png"),
                        new PngBitmapEncoderOptions());
                }
            }
            finally
            {
                dialog.Close();
            }
        }
        finally
        {
            app.RequestedThemeVariant = previousTheme;
        }
    }

    private sealed class MainWindowHarness : IDisposable
    {
        private readonly List<string> _databases = ["ExistingDb"];

        public MainWindowHarness(Action<IReadOnlyList<string>>? onCreate = null)
        {
            Session = new FakeNewDatabaseSession(ServerDefaults, batches =>
            {
                onCreate?.Invoke(batches);
                if (batches.Count > 0)
                {
                    var marker = "CREATE DATABASE [";
                    var start = batches[0].IndexOf(marker, StringComparison.Ordinal);
                    if (start >= 0)
                    {
                        start += marker.Length;
                        var end = batches[0].IndexOf(']', start);
                        if (end > start)
                            _databases.Add(batches[0][start..end]);
                    }
                }
            });

            Window = new MainWindow { OpenDisconnectedNewQuery = true };
            Window.OpenNewDatabaseSession = (_, _) => Task.FromResult(
                new TaskDialogSession<INewDatabaseSession>(
                    Session,
                    new TaskDialogConnection("srv01", "sa", "16.0.1000.6", "Developer", 55, "SQL", "TRUE", "SQL_Latin1_General_CP1_CI_AS"),
                    CanAlter: true));

            var connection = new FakeExplorerConnection(_databases);
            var (root, _) = Window.Explorer.ConnectServer(connection);
            ServerRoot = root;
            DatabasesFolder = root.Children.Single(child => child.FolderKind == ObjectExplorerFolderKind.Databases);

            Window.Show();
            Dispatcher.UIThread.RunJobs();
        }

        public MainWindow Window { get; }
        public ObjectExplorerNode ServerRoot { get; }
        public ObjectExplorerNode DatabasesFolder { get; }
        public FakeNewDatabaseSession Session { get; }

        public async Task SelectDatabasesFolderAsync()
        {
            Window.Explorer.SelectedNode = DatabasesFolder;
            await IdleAsync();
        }

        public async Task<Window> OpenDialogAsync()
        {
            await SelectDatabasesFolderAsync();
            Window.Commands["NewDatabase"].Execute(null);
            await IdleAsync();
            return Assert.Single(Window.OwnedWindows);
        }

        public void Dispose() => Window.Close();
    }

    private sealed class FakeNewDatabaseSession(
        NewDatabaseDefaults defaults,
        Action<IReadOnlyList<string>>? onCreate = null) : INewDatabaseSession
    {
        public List<string> ExecutedBatches { get; } = [];

        public Task<NewDatabaseDefaults> LoadDefaultsAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(defaults);

        public Task CreateDatabaseAsync(IReadOnlyList<string> batches, CancellationToken cancellationToken = default)
        {
            onCreate?.Invoke(batches);
            ExecutedBatches.AddRange(batches);
            return Task.CompletedTask;
        }

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }

    private sealed class FakeExplorerConnection(List<string> databases) : IObjectExplorerConnection
    {
        public ConnectionProfile Profile { get; } = new("srv01", "sa");

        public ServerFacts Facts { get; } = new("srv01", "16.0.1000.6", "sa");

        public Task<ServerFacts> RefreshFactsAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(Facts);

        public Task LoadChildrenAsync(
            ObjectExplorerNode node,
            Action<ObjectExplorerNodeDescriptor> onChild,
            CancellationToken cancellationToken = default)
        {
            if (node.FolderKind == ObjectExplorerFolderKind.Databases)
            {
                var entries = databases
                    .Select((name, index) => new DatabaseCatalogEntry(name, index + 5, "ONLINE", false, "MULTI_USER"))
                    .ToArray();
                foreach (var child in ObjectExplorerDatabases.CreateDatabasesFolderChildren(entries))
                    onChild(child);
            }

            return Task.CompletedTask;
        }

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }

    private static T Find<T>(Control root, string name) where T : Control =>
        root.GetVisualDescendants().OfType<T>().First(control => control.Name == name);

    private static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

    private static void Click(SplitButton button) => button.RaiseEvent(new RoutedEventArgs(SplitButton.ClickEvent));

    private static async Task IdleAsync()
    {
        for (var i = 0; i < 6; i++)
        {
            await Task.Yield();
            Dispatcher.UIThread.RunJobs();
        }
    }
}
