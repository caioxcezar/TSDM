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

public partial class RestoreDatabaseDialogTests
{
    private const string Device = "/var/opt/mssql/backup/Sales.bak";

    private static RestoreBackupSet Set(int position, RestoreBackupType type, decimal first, decimal last,
        decimal checkpoint, decimal databaseBackupLsn, int hour) =>
        new(Device, position, $"Sales-{type}", type, "srv01", "Sales", first, last, checkpoint, databaseBackupLsn,
            new DateTime(2026, 11, 15, hour, 0, 0), new DateTime(2026, 11, 15, hour, 0, 4), 3_145_728, "sa", null);

    private static readonly RestoreBackupSet[] Sets =
    [
        Set(1, RestoreBackupType.Full, 90, 110, 100, 0, 1),
        Set(2, RestoreBackupType.Differential, 150, 160, 150, 100, 2),
        Set(3, RestoreBackupType.TransactionLog, 90, 170, 150, 100, 3)
    ];

    [AvaloniaFact]
    public async Task P2012_1_RestoreDatabaseOpensDialogWithGeneralFilesOptionsPages()
    {
        using var harness = new Harness();
        var dialog = await harness.OpenAsync(harness.DatabasesFolder);

        Assert.Equal("Restore Database", dialog.Title);
        var pages = Find<ListBox>(dialog, "TaskPages");
        Assert.Equal(["General", "Files", "Options"],
            pages.ItemsSource!.Cast<TaskDialogPage<IRestoreDatabaseSession>>().Select(page => page.Title));
        Assert.Equal(["ExistingDb"], Find<ComboBox>(dialog, "RestoreDestinationDatabase").ItemsSource!.Cast<string>());
        Assert.False(Find<Button>(dialog, "RestoreVerifyMedia").IsEnabled);
        dialog.Close();

        var database = harness.DatabasesFolder.Children.Single(child => child.DatabaseName == "ExistingDb");
        dialog = await harness.OpenAsync(database);
        Assert.Equal("Restore Database - ExistingDb", dialog.Title);
        Assert.Equal("ExistingDb", Find<ComboBox>(dialog, "RestoreDestinationDatabase").Text);
        dialog.Close();
    }

    [AvaloniaFact]
    public async Task P2012_2_DeviceListsBackupSetsWithDocumentedColumnsAndProposesPlan()
    {
        using var harness = new Harness();
        var dialog = await harness.OpenAsync(harness.DatabasesFolder);
        await harness.SelectDeviceAsync(dialog);

        Assert.Contains("/var/opt/mssql/backup", harness.Session.Listed); // picker starts in the backup folder
        Assert.Equal([Device], harness.Session.HeadersRead);
        Assert.Equal(Device, Find<TextBox>(dialog, "RestoreDevicePath").Text);
        Assert.Equal("Sales", Find<ComboBox>(dialog, "RestoreSourceDatabase").SelectedItem);
        Assert.Equal("Sales", Find<ComboBox>(dialog, "RestoreDestinationDatabase").Text);

        var grid = Find<Grid>(dialog, "RestoreBackupSets");
        var headers = grid.Children.OfType<TextBlock>().Where(text => Grid.GetRow(text) == 0)
            .OrderBy(Grid.GetColumn).Select(text => text.Text ?? "").ToArray();
        Assert.Equal(
            ["Restore", "Name", "Component", "Type", "Server", "Database", "Position", "First LSN", "Last LSN",
                "Checkpoint LSN", "Full LSN", "Start Date", "Finish Date", "Size", "User Name", "Expiration"],
            headers);
        var checks = grid.Children.OfType<CheckBox>().OrderBy(Grid.GetRow).ToArray();
        Assert.Equal(3, checks.Length);
        Assert.All(checks, check => Assert.True(check.IsChecked)); // full + differential + log chain
        Assert.Equal(["Database", "Differential", "srv01", "Sales", "2", "150", "160", "150", "100"],
            grid.Children.OfType<TextBlock>().Where(text => Grid.GetRow(text) == 2 && Grid.GetColumn(text) is >= 2 and <= 10)
                .OrderBy(Grid.GetColumn).Select(text => text.Text ?? ""));
        Assert.False(Find<TextBlock>(dialog, "RestorePlanBanner").IsVisible);
        Assert.Contains("15", Find<TextBlock>(dialog, "RestoreToValue").Text, StringComparison.Ordinal);

        // Files page lists the full backup's files.
        Assert.Equal((Device, 1), harness.Session.FileListRead);
        Find<ListBox>(dialog, "TaskPages").SelectedIndex = 1;
        await IdleAsync();
        var row = Find<Grid>(dialog, "RestoreFiles").Children.Where(cell => Grid.GetRow(cell) == 1).OrderBy(Grid.GetColumn).ToList();
        var files = row.OfType<TextBlock>().Select(text => text.Text ?? "").Concat(row.OfType<TextBox>().Select(box => box.Text ?? ""));
        Assert.Equal(["Sales", "Rows Data", "/var/opt/mssql/data/Sales.mdf", "/var/opt/mssql/data/Sales.mdf"], files);
        Find<ListBox>(dialog, "TaskPages").SelectedIndex = 0;
        await IdleAsync();

        // Unchecking the full backup shows the banner and blocks OK with the same message.
        checks[0].IsChecked = false;
        await IdleAsync();
        var banner = Find<TextBlock>(dialog, "RestorePlanBanner");
        Assert.True(banner.IsVisible);
        Assert.Equal("Select a full database backup to start the restore plan.", banner.Text);
        Click(Find<Button>(dialog, "TaskOK"));
        await IdleAsync();
        Assert.Empty(harness.Session.Executed);
        Assert.Equal(banner.Text, Find<TextBlock>(dialog, "TaskValidation").Text);

        checks[0].IsChecked = true;
        await IdleAsync();
        Assert.False(banner.IsVisible);
        dialog.Close();
    }

    [AvaloniaFact]
    public async Task P2012_7_3_OkRunsRestoreStatementsInOrderAndReportsSuccess()
    {
        using var harness = new Harness();
        var dialog = await harness.OpenAsync(harness.DatabasesFolder);
        await harness.SelectDeviceAsync(dialog);
        Find<ComboBox>(dialog, "RestoreDestinationDatabase").Text = "Sales_copy";
        await IdleAsync();

        Click(Find<Button>(dialog, "TaskOK"));
        await IdleAsync();

        Assert.Equal(
            [
                // P2012 §7.2: a new name restores the files under new names in the default folders.
                $"RESTORE DATABASE [Sales_copy] FROM DISK = N'{Device}' WITH FILE = 1,{Environment.NewLine}" +
                $"    MOVE N'Sales' TO N'/var/opt/mssql/data/Sales_copy.mdf',{Environment.NewLine}" +
                $"    MOVE N'Sales_log' TO N'/var/opt/mssql/log/Sales_copy_log.ldf', NORECOVERY, STATS = 5;",
                $"RESTORE DATABASE [Sales_copy] FROM DISK = N'{Device}' WITH FILE = 2, NORECOVERY, STATS = 5;",
                $"RESTORE LOG [Sales_copy] FROM DISK = N'{Device}' WITH FILE = 3, RECOVERY, STATS = 5;"
            ],
            harness.Session.Executed);
        var notice = Assert.Single(dialog.OwnedWindows, window => window.Name == "RestoreDatabaseSucceededNotice");
        Assert.Equal("Database 'Sales_copy' restored successfully.", Find<SelectableTextBlock>(notice, "RestoreDatabaseSucceededNoticeText").Text);
        Click(Find<Button>(notice, "RestoreDatabaseSucceededNoticeOK"));
        await IdleAsync();
        Assert.False(dialog.IsVisible);
    }

    [AvaloniaFact]
    public async Task P2012_8_VerifyBackupMediaReportsValidAndInvalidSets()
    {
        using var harness = new Harness();
        harness.Session.InvalidPositions.Add(2);
        var dialog = await harness.OpenAsync(harness.DatabasesFolder);
        await harness.SelectDeviceAsync(dialog);

        var checks = Find<Grid>(dialog, "RestoreBackupSets").Children.OfType<CheckBox>().OrderBy(Grid.GetRow).ToArray();
        checks[2].IsChecked = false; // verify only the checked sets
        await IdleAsync();
        Click(Find<Button>(dialog, "RestoreVerifyMedia"));
        await IdleAsync();

        Assert.Equal([1, 2], harness.Session.Verified);
        var report = Assert.Single(dialog.OwnedWindows, window => window.Name == "RestoreVerifyReport");
        var text = Find<SelectableTextBlock>(report, "RestoreVerifyReportText").Text!.Split(Environment.NewLine);
        Assert.Equal(
            [
                $"Sales-Full (position 1) on {Device}: valid.",
                $"Sales-Differential (position 2) on {Device}: not valid. The media family on device is incorrectly formed."
            ],
            text);
        Click(Find<Button>(report, "RestoreVerifyReportOK"));
        await IdleAsync();
        dialog.Close();
    }

    [AvaloniaFact]
    public async Task P2012_5_SelectBackupDevicesAddsRemovesAndShowsContents()
    {
        using var harness = new Harness();
        var owner = new Window();
        owner.Show();
        var devices = new RestoreSelectDevicesDialog(((DesktopApp)Application.Current!).Language, "srv01", [],
            "/var/opt/mssql/backup", harness.Session);
        var result = devices.ShowDialog<IReadOnlyList<string>?>(owner);
        await IdleAsync();

        Assert.Equal("Select backup devices", devices.Title);
        Assert.Equal(["File"], Find<ComboBox>(devices, "RestoreDevicesMediaType").ItemsSource!.Cast<string>());
        Assert.False(Find<Button>(devices, "RestoreDevicesOK").IsEnabled);
        devices.PickFile = () => Task.FromResult<string?>(Device);
        await devices.AddAsync();
        devices.PickFile = () => Task.FromResult<string?>("/var/opt/mssql/backup/Other.bak");
        await devices.AddAsync();
        Assert.Equal([Device, "/var/opt/mssql/backup/Other.bak"], devices.Paths);

        var list = Find<ListBox>(devices, "RestoreDevicesList");
        list.SelectedItem = Device;
        Click(Find<Button>(devices, "RestoreDevicesContents"));
        await IdleAsync();
        var contents = Assert.Single(devices.OwnedWindows);
        Assert.StartsWith("1. Sales-Full (Full, Sales, ", Find<SelectableTextBlock>(contents, "RestoreDevicesContentsReportText").Text,
            StringComparison.Ordinal);
        Click(Find<Button>(contents, "RestoreDevicesContentsReportOK"));
        await IdleAsync();

        list.SelectedItem = "/var/opt/mssql/backup/Other.bak";
        Click(Find<Button>(devices, "RestoreDevicesRemove"));
        Click(Find<Button>(devices, "RestoreDevicesOK"));
        await IdleAsync();
        Assert.Equal([Device], await result);
        owner.Close();
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task P2012_CaptureScreenshots(bool dark)
    {
        var directory = Environment.GetEnvironmentVariable("TSDM_P30_CAPTURE_DIR");
        if (string.IsNullOrWhiteSpace(directory))
            return;

        var app = Assert.IsType<DesktopApp>(Application.Current);
        var previousTheme = app.RequestedThemeVariant;
        app.RequestedThemeVariant = dark ? ThemeVariant.Dark : ThemeVariant.Light;
        try
        {
            using var harness = new Harness();
            var dialog = await harness.OpenAsync(harness.DatabasesFolder);
            await harness.SelectDeviceAsync(dialog);
            Directory.CreateDirectory(directory);
            dialog.UpdateLayout();
            using var bitmap = new RenderTargetBitmap(PixelSize.FromSize(dialog.ClientSize, 1), new Vector(96, 96));
            bitmap.Render(dialog);
            bitmap.Save(Path.Combine(directory, $"P-30-{(dark ? "dark" : "light")}.png"), new PngBitmapEncoderOptions());
            dialog.Close();
        }
        finally
        {
            app.RequestedThemeVariant = previousTheme;
        }
    }

    private sealed class Harness : IDisposable
    {
        public Harness()
        {
            Window = new MainWindow { OpenDisconnectedNewQuery = true };
            Window.OpenRestoreDatabaseSession = (_, _) => Task.FromResult(new TaskDialogSession<IRestoreDatabaseSession>(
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
        public FakeRestoreSession Session { get; } = new();

        public async Task<Window> OpenAsync(ObjectExplorerNode node)
        {
            if (node.FolderKind == ObjectExplorerFolderKind.Databases && node.Children.Count == 0)
            {
                node.IsExpanded = true;
                await IdleAsync();
            }

            Window.Explorer.SelectedNode = node;
            await IdleAsync();
            Assert.True(Window.Commands["RestoreDatabase"].CanExecute(null));
            Window.Commands["RestoreDatabase"].Execute(null);
            await IdleAsync();
            return Assert.Single(Window.OwnedWindows, window => window.Name == "RestoreDatabaseDialog" && window.IsVisible);
        }

        /// <summary>Device radio → Device [...] → Select backup devices → Add (server file picker) → OK.</summary>
        public async Task SelectDeviceAsync(Window dialog)
        {
            Find<RadioButton>(dialog, "RestoreSourceFromDevice").IsChecked = true;
            await IdleAsync();
            Click(Find<Button>(dialog, "RestoreDeviceBrowse"));
            await IdleAsync();
            var devices = Assert.IsType<RestoreSelectDevicesDialog>(Assert.Single(dialog.OwnedWindows));
            Click(Find<Button>(devices, "RestoreDevicesAdd"));
            await IdleAsync();
            var picker = Assert.Single(devices.OwnedWindows);
            var files = Find<ListBox>(picker, "ServerPathFiles");
            files.SelectedItem = "Sales.bak";
            await IdleAsync();
            Click(Find<Button>(picker, "ServerPathOk"));
            await IdleAsync();
            Click(Find<Button>(devices, "RestoreDevicesOK"));
            await IdleAsync();
        }

        public void Dispose() => Window.Close();
    }

    internal sealed class FakeRestoreSession : IRestoreDatabaseSession
    {
        public List<string> Listed { get; } = [];
        public List<string> HeadersRead { get; } = [];
        public List<string> HistoryRead { get; } = [];
        public Dictionary<string, IReadOnlyList<RestoreBackupSet>> HistorySets { get; } = new(StringComparer.OrdinalIgnoreCase);
        public (string, int)? FileListRead { get; private set; }
        public List<int> Verified { get; } = [];
        public HashSet<int> InvalidPositions { get; } = [];
        public List<string> Executed { get; } = [];

        public Task<string> LoadDefaultBackupDirectoryAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult("/var/opt/mssql/backup");

        public Task<IReadOnlyList<ServerFileSystemEntry>?> ListDirectoryAsync(string path, CancellationToken cancellationToken = default)
        {
            Listed.Add(path);
            IReadOnlyList<ServerFileSystemEntry> entries = path switch
            {
                "/" => [new("var", true)],
                "/var" => [new("opt", true)],
                "/var/opt" => [new("mssql", true)],
                "/var/opt/mssql" => [new("backup", true)],
                "/var/opt/mssql/backup" => [new("Sales.bak", false), new("notes.txt", false)],
                _ => []
            };
            return Task.FromResult<IReadOnlyList<ServerFileSystemEntry>?>(entries);
        }

        public Task<(string DataFolder, string LogFolder)> LoadDefaultFileFoldersAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(("/var/opt/mssql/data", "/var/opt/mssql/log"));

        public Task<IReadOnlyList<string>> ListDatabasesAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<string>>(["ExistingDb"]);

        public Task<IReadOnlyList<string>> ListBackupHistoryDatabasesAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<string>>(HistorySets.Keys.OrderBy(name => name, StringComparer.OrdinalIgnoreCase).ToList());

        public Task<IReadOnlyList<RestoreBackupSet>> ReadBackupHistoryAsync(string databaseName, CancellationToken cancellationToken = default)
        {
            HistoryRead.Add(databaseName);
            return Task.FromResult<IReadOnlyList<RestoreBackupSet>>(
                HistorySets.TryGetValue(databaseName, out var sets) ? sets : []);
        }

        public Task<IReadOnlyList<RestoreBackupSet>> ReadBackupSetsAsync(string devicePath, CancellationToken cancellationToken = default)
        {
            HeadersRead.Add(devicePath);
            return Task.FromResult<IReadOnlyList<RestoreBackupSet>>(devicePath == Device ? Sets : []);
        }

        public Task<IReadOnlyList<RestoreBackupFile>> ReadFileListAsync(RestoreBackupSet set, CancellationToken cancellationToken = default)
        {
            FileListRead = (set.DevicePath, set.Position);
            return Task.FromResult<IReadOnlyList<RestoreBackupFile>>(
            [
                new("Sales", 'D', "/var/opt/mssql/data/Sales.mdf"),
                new("Sales_log", 'L', "/var/opt/mssql/data/Sales_log.ldf")
            ]);
        }

        public Task<RestoreVerifyResult> VerifyAsync(RestoreBackupSet set, CancellationToken cancellationToken = default)
        {
            Verified.Add(set.Position);
            return Task.FromResult(InvalidPositions.Contains(set.Position)
                ? new RestoreVerifyResult(set, false, "The media family on device is incorrectly formed.")
                : new RestoreVerifyResult(set, true, "The backup set on file 1 is valid."));
        }

        public Task RestoreAsync(IReadOnlyList<string> batches, IProgress<int> progress, CancellationToken cancellationToken = default)
        {
            Executed.AddRange(batches);
            progress.Report(100);
            return Task.CompletedTask;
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
                    [new DatabaseCatalogEntry("ExistingDb", 5, "ONLINE", false, "MULTI_USER")]))
                    onChild(child);
            }

            return Task.CompletedTask;
        }

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }

    private static T Find<T>(Control root, string name) where T : Control =>
        root.GetVisualDescendants().OfType<T>().First(control => control.Name == name);

    private static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

    private static async Task IdleAsync()
    {
        for (var i = 0; i < 6; i++)
        {
            await Task.Yield();
            Dispatcher.UIThread.RunJobs();
        }
    }
}
