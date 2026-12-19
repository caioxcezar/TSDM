using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Interactivity;
using Avalonia.Media.Imaging;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Tsdm.App;
using Tsdm.Core;
using Xunit;

namespace Tsdm.UiTests;

public partial class BackupDatabaseDialogTests
{
    [AvaloniaFact]
    public async Task P2011_1_TasksBackUpOpensDialogWithThreePagesAndDefaultDiskDestination()
    {
        using var harness = await Harness.CreateAsync();

        var backUp = harness.TasksItem(harness.Sales, "ObjectExplorerBackUp");
        Assert.True(backUp.IsEnabled);
        Assert.True(backUp.Command!.CanExecute(null));
        backUp.Command.Execute(null);
        await IdleAsync();

        var dialog = Assert.IsType<TaskDialogWindow<IBackupDatabaseSession>>(Assert.Single(harness.Window.OwnedWindows));
        Assert.Equal("Back Up Database - Sales", dialog.Title);
        var pages = Find<ListBox>(dialog, "TaskPages").Items.Cast<TaskDialogPage<IBackupDatabaseSession>>().Select(p => p.Title);
        Assert.Equal(["General", "Media Options", "Backup Options"], pages);

        Assert.Equal("Sales", Find<ComboBox>(dialog, "BackupDatabase").SelectedItem);
        Assert.Equal("FULL", Find<TextBox>(dialog, "BackupRecoveryModel").Text);
        var backUpTo = Find<ComboBox>(dialog, "BackupTo");
        Assert.Equal(["Disk"], backUpTo.Items.Cast<string>());
        var destination = Assert.Single(Find<ListBox>(dialog, "BackupDestinations").Items.Cast<BackupDestination>());
        Assert.Equal(new BackupDestination(BackupDestinationKind.File, "/var/opt/mssql/backup/Sales.bak"), destination);
        dialog.Close();
    }

    [AvaloniaFact]
    public async Task P2011_1_BackUpIsUnavailableForOfflineDatabases()
    {
        using var harness = await Harness.CreateAsync();
        var archive = Assert.Single(harness.DatabasesFolder.Children, c => c.DatabaseName == "Archive");

        Assert.False(harness.TasksItem(archive, "ObjectExplorerBackUp").IsEnabled);
        harness.Window.Explorer.SelectedNode = archive;
        await IdleAsync();
        Assert.False(harness.Window.Commands["BackUpDatabase"].CanExecute(null));
    }

    [AvaloniaFact]
    public async Task P2011_2_BackupTypeOffersTransactionLogUnlessRecoveryModelIsSimple()
    {
        using var harness = await Harness.CreateAsync();
        var dialog = await harness.OpenDialogAsync();

        var type = Find<ComboBox>(dialog, "BackupType");
        Assert.Equal(["Full", "Differential", "Transaction Log"], TypeLabels(type));

        Find<ComboBox>(dialog, "BackupDatabase").SelectedItem = "Staging";
        await IdleAsync();

        Assert.Equal("SIMPLE", Find<TextBox>(dialog, "BackupRecoveryModel").Text);
        Assert.Equal(["Full", "Differential"], TypeLabels(type));
        Assert.Equal("/var/opt/mssql/backup/Staging.bak",
            Assert.Single(Find<ListBox>(dialog, "BackupDestinations").Items.Cast<BackupDestination>()).Value);
        dialog.Close();
    }

    [AvaloniaFact]
    public async Task P2011_3_OkRunsBackupShowsProgressPercentAndReportsSuccess()
    {
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var harness = await Harness.CreateAsync(async (statement, progress, token) =>
        {
            progress.Report(10);
            progress.Report(40);
            await release.Task.WaitAsync(token);
        });
        var dialog = await harness.OpenDialogAsync();

        Click(Find<Button>(dialog, "TaskOK"));
        await IdleAsync();

        Assert.Equal("Executing (40%)", Find<TextBlock>(dialog, "TaskStatus").Text);
        var bar = Find<ProgressBar>(dialog, "TaskProgressBar");
        Assert.True(bar.IsVisible);
        Assert.False(bar.IsIndeterminate);
        Assert.Equal(40, bar.Value);
        Assert.True(Find<HyperlinkButton>(dialog, "TaskStop").IsVisible);

        release.SetResult();
        await WaitUntilAsync(() => dialog.OwnedWindows.Any(w => w.Name == "BackupCompletedNotice"));

        var statementRun = Assert.Single(harness.Session.Statements);
        Assert.StartsWith("BACKUP DATABASE [Sales] TO DISK = N'/var/opt/mssql/backup/Sales.bak'", statementRun, StringComparison.Ordinal);
        Assert.Contains("STATS = 10", statementRun, StringComparison.Ordinal);
        var notice = Assert.Single(dialog.OwnedWindows, w => w.Name == "BackupCompletedNotice");
        Assert.Equal("The backup of database 'Sales' completed successfully.", Find<TextBlock>(notice, "BackupCompletedText").Text);

        Click(Find<Button>(notice, "BackupCompletedOK"));
        await IdleAsync();
        Assert.False(dialog.IsVisible);
    }

    [AvaloniaFact]
    public async Task P2011_3_StopActionNowCancelsTheBackupAndKeepsTheDialogOpen()
    {
        var cancelled = false;
        using var harness = await Harness.CreateAsync(async (_, progress, token) =>
        {
            progress.Report(10);
            try
            {
                await Task.Delay(Timeout.Infinite, token);
            }
            catch (OperationCanceledException)
            {
                cancelled = true;
                throw;
            }
        });
        var dialog = await harness.OpenDialogAsync();

        Click(Find<Button>(dialog, "TaskOK"));
        await IdleAsync();
        Click(Find<HyperlinkButton>(dialog, "TaskStop"));
        await WaitUntilAsync(() => cancelled && Find<Button>(dialog, "TaskOK").IsEnabled);

        Assert.True(dialog.IsVisible);
        Assert.Empty(dialog.OwnedWindows);
        Assert.True(Find<Button>(dialog, "TaskOK").IsEnabled);
        dialog.Close();
    }

    [AvaloniaFact]
    public async Task P2011_4_ScriptProducesBackupStatementReflectingChosenOptions()
    {
        using var harness = await Harness.CreateAsync();
        var dialog = (TaskDialogWindow<IBackupDatabaseSession>)await harness.OpenDialogAsync();
        string? script = null;
        dialog.CopyScriptToClipboard = sql =>
        {
            script = sql;
            return Task.CompletedTask;
        };

        var type = Find<ComboBox>(dialog, "BackupType");
        type.SelectedIndex = 1;
        await IdleAsync();
        Assert.False(Find<CheckBox>(dialog, "BackupCopyOnly").IsEnabled);
        type.SelectedIndex = 0;
        await IdleAsync();
        Find<CheckBox>(dialog, "BackupCopyOnly").IsChecked = true;
        var page = Find<BackupDatabaseGeneralPage>(dialog, "BackupGeneralPage");
        page.PickDestination = (_, _) => Task.FromResult<BackupDestination?>(
            new BackupDestination(BackupDestinationKind.File, "/backups/Sales-2.bak"));
        Click(Find<Button>(dialog, "BackupAddDestination"));
        await IdleAsync();

        var scriptMenu = (MenuFlyout)Find<SplitButton>(dialog, "TaskScript").Flyout!;
        Click(scriptMenu.Items.OfType<MenuItem>().Single(item => item.Name == "TaskScriptClipboard"));
        await IdleAsync();

        Assert.Equal(
            "BACKUP DATABASE [Sales] TO DISK = N'/var/opt/mssql/backup/Sales.bak', DISK = N'/backups/Sales-2.bak'\n" +
            "WITH COPY_ONLY, NOFORMAT, NOINIT, NAME = N'Sales-Full Database Backup', SKIP, STATS = 10;",
            script?.ReplaceLineEndings("\n"));
        Assert.Empty(harness.Session.Statements);
        Assert.True(dialog.IsVisible);
        dialog.Close();
    }

    [AvaloniaFact]
    public async Task P2011_RemoveEmptiesDestinationsAndOkShowsValidation()
    {
        using var harness = await Harness.CreateAsync();
        var dialog = await harness.OpenDialogAsync();

        var list = Find<ListBox>(dialog, "BackupDestinations");
        list.SelectedIndex = 0;
        Click(Find<Button>(dialog, "BackupRemoveDestination"));
        await IdleAsync();
        Assert.Empty(list.Items);
        Assert.False(Find<Button>(dialog, "BackupContents").IsEnabled);

        Click(Find<Button>(dialog, "TaskOK"));
        await IdleAsync();

        var validation = Find<TextBlock>(dialog, "TaskValidation");
        Assert.True(validation.IsVisible);
        Assert.Equal("Add at least one backup destination.", validation.Text);
        Assert.Empty(harness.Session.Statements);
        dialog.Close();
    }

    [AvaloniaFact]
    public async Task P2011_ContentsListsTheBackupSetsOfTheSelectedDestination()
    {
        using var harness = await Harness.CreateAsync();
        var dialog = await harness.OpenDialogAsync();
        var page = Find<BackupDatabaseGeneralPage>(dialog, "BackupGeneralPage");
        BackupDestination? shownFor = null;
        IReadOnlyList<BackupSetInfo>? shown = null;
        page.ShowBackupSets = (destination, sets) =>
        {
            shownFor = destination;
            shown = sets;
            return Task.CompletedTask;
        };

        Find<ListBox>(dialog, "BackupDestinations").SelectedIndex = 0;
        Click(Find<Button>(dialog, "BackupContents"));
        await IdleAsync();

        Assert.Equal("/var/opt/mssql/backup/Sales.bak", shownFor?.Value);
        Assert.Equal("Sales-Full Database Backup", Assert.Single(shown!).Name);
        dialog.Close();
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task P2011_CaptureScreenshots(bool dark)
    {
        var directory = Environment.GetEnvironmentVariable("TSDM_P28_CAPTURE_DIR");
        var app = Assert.IsType<DesktopApp>(Application.Current);
        var previousTheme = app.RequestedThemeVariant;
        app.RequestedThemeVariant = dark ? ThemeVariant.Dark : ThemeVariant.Light;
        try
        {
            using var harness = await Harness.CreateAsync();
            var dialog = await harness.OpenDialogAsync();
            Find<ListBox>(dialog, "BackupDestinations").SelectedIndex = 0;
            await IdleAsync();
            if (!string.IsNullOrWhiteSpace(directory))
            {
                Directory.CreateDirectory(directory);
                dialog.UpdateLayout();
                using var bitmap = new RenderTargetBitmap(PixelSize.FromSize(dialog.ClientSize, 1), new Vector(96, 96));
                bitmap.Render(dialog);
                bitmap.Save(Path.Combine(directory, $"P-28-{(dark ? "dark" : "light")}.png"), new PngBitmapEncoderOptions());
            }

            dialog.Close();
        }
        finally
        {
            app.RequestedThemeVariant = previousTheme;
        }
    }

    private static string[] TypeLabels(ComboBox combo) =>
        combo.Items.Cast<object>().Select(item => item.GetType().GetProperty("Label")!.GetValue(item) as string ?? "").ToArray();

    private static T Find<T>(Control root, string name) where T : Control =>
        root.GetVisualDescendants().OfType<T>().First(control => control.Name == name);

    private static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

    private static void Click(MenuItem item) => item.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));

    private static async Task WaitUntilAsync(Func<bool> condition)
    {
        for (var attempt = 0; attempt < 200 && !condition(); attempt++)
        {
            await Task.Delay(10);
            Dispatcher.UIThread.RunJobs();
        }

        Assert.True(condition());
    }

    private static async Task IdleAsync()
    {
        for (var i = 0; i < 8; i++)
        {
            await Task.Yield();
            Dispatcher.UIThread.RunJobs();
        }
    }

    private sealed class Harness : IDisposable
    {
        private Harness(Func<string, IProgress<int>, CancellationToken, Task>? execute)
        {
            Session = new FakeBackupSession(execute);
            Window = new MainWindow { OpenDisconnectedNewQuery = true };
            Window.OpenBackupDatabaseSession = (_, _) => Task.FromResult(new TaskDialogSession<IBackupDatabaseSession>(
                Session,
                new TaskDialogConnection("srv01", "sa", "16.0.1000.6", "Developer", 55, "SQL", "TRUE", "SQL_Latin1_General_CP1_CI_AS"),
                CanAlter: true));
            var (root, _) = Window.Explorer.ConnectServer(new FakeExplorerConnection());
            DatabasesFolder = root.Children.Single(child => child.FolderKind == ObjectExplorerFolderKind.Databases);
            Window.Show();
            Dispatcher.UIThread.RunJobs();
        }

        public MainWindow Window { get; }
        public ObjectExplorerNode DatabasesFolder { get; }
        public FakeBackupSession Session { get; }
        public ObjectExplorerNode Sales => DatabasesFolder.Children.Single(c => c.DatabaseName == "Sales");

        public static async Task<Harness> CreateAsync(Func<string, IProgress<int>, CancellationToken, Task>? execute = null)
        {
            var harness = new Harness(execute);
            await harness.Window.Explorer.ExpandNodeAsync(harness.DatabasesFolder);
            await IdleAsync();
            return harness;
        }

        public MenuItem TasksItem(ObjectExplorerNode node, string name)
        {
            var view = Window.GetVisualDescendants().OfType<ObjectExplorerView>().Single();
            Window.Explorer.SelectedNode = node;
            Dispatcher.UIThread.RunJobs();
            var tasks = view.BuildNodeContextMenuItems(node).OfType<MenuItem>().Single(m => m.Name == "ObjectExplorerTasks");
            return tasks.Items.Cast<Control>().OfType<MenuItem>().Single(m => m.Name == name);
        }

        public async Task<Window> OpenDialogAsync()
        {
            Window.Explorer.SelectedNode = Sales;
            await IdleAsync();
            Window.Commands["BackUpDatabase"].Execute(null);
            await IdleAsync();
            return Assert.Single(Window.OwnedWindows);
        }

        public void Dispose() => Window.Close();
    }

    private sealed class FakeBackupSession(Func<string, IProgress<int>, CancellationToken, Task>? execute) : IBackupDatabaseSession
    {
        public List<string> Statements { get; } = [];

        public Task<BackupDatabaseDefaults> LoadDefaultsAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(new BackupDatabaseDefaults(
            [
                new BackupDatabaseInfo("master", "SIMPLE"),
                new BackupDatabaseInfo("Sales", "FULL"),
                new BackupDatabaseInfo("Staging", "SIMPLE")
            ], "/var/opt/mssql/backup"));

        public Task<IReadOnlyList<string>> LoadBackupDevicesAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<string>>(["NightlyDisk"]);

        public Task<IReadOnlyList<BackupSetInfo>> ReadBackupSetsAsync(BackupDestination destination, CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<BackupSetInfo>>(
                [new BackupSetInfo("Sales-Full Database Backup", 1, "Sales", new DateTime(2026, 12, 1, 10, 0, 0), 4_194_304, 1)]);

        public Task<IReadOnlyList<ServerFileSystemEntry>?> ListDirectoryAsync(string path, CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<ServerFileSystemEntry>?>([]);

        public Task<IReadOnlyList<BackupEncryptor>> LoadEncryptorsAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<BackupEncryptor>>(
                [new BackupEncryptor(BackupEncryptorKind.Certificate, "BackupCert"), new BackupEncryptor(BackupEncryptorKind.AsymmetricKey, "BackupKey")]);

        public async Task ExecuteBackupAsync(string statement, IProgress<int> progress, CancellationToken cancellationToken = default)
        {
            if (execute is not null)
                await execute(statement, progress, cancellationToken);
            Statements.Add(statement);
        }

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }

    private sealed class FakeExplorerConnection : IObjectExplorerConnection
    {
        public ConnectionProfile Profile { get; } = new("srv01", "sa");

        public ServerFacts Facts { get; } = new("srv01", "16.0.1000.6", "sa");

        public Task<ServerFacts> RefreshFactsAsync(CancellationToken cancellationToken = default) => Task.FromResult(Facts);

        public Task LoadChildrenAsync(ObjectExplorerNode node, Action<ObjectExplorerNodeDescriptor> onChild,
            CancellationToken cancellationToken = default)
        {
            if (node.FolderKind == ObjectExplorerFolderKind.Databases)
            {
                foreach (var child in ObjectExplorerDatabases.CreateDatabasesFolderChildren(
                [
                    new DatabaseCatalogEntry("Sales", 5, "ONLINE", false, "MULTI_USER"),
                    new DatabaseCatalogEntry("Staging", 6, "ONLINE", false, "MULTI_USER"),
                    new DatabaseCatalogEntry("Archive", 7, "OFFLINE", false, "MULTI_USER")
                ]))
                    onChild(child);
            }

            return Task.CompletedTask;
        }

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
