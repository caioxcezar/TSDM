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

public class DatabasePropertiesDialogTests
{
    private static readonly DatabaseGeneralProperties SampleOnlineGeneral = new(
        Name: "Sales",
        Status: "Normal",
        Owner: "sa",
        DateCreated: new DateTime(2026, 11, 16, 13, 50, 22),
        SizeMb: 512m,
        SpaceAvailableMb: 120.5m,
        NumberOfUsers: 5,
        CollationName: "SQL_Latin1_General_CP1_CI_AS",
        LastDatabaseBackup: null,
        LastDatabaseLogBackup: null,
        IsOffline: false);

    private static readonly DatabaseGeneralProperties SampleOfflineGeneral = new(
        Name: "ArchiveDb",
        Status: "Offline",
        Owner: "sa",
        DateCreated: new DateTime(2026, 11, 10, 9, 0, 0),
        SizeMb: 64m,
        SpaceAvailableMb: null,
        NumberOfUsers: 0,
        CollationName: "SQL_Latin1_General_CP1_CI_AS",
        LastDatabaseBackup: null,
        LastDatabaseLogBackup: null,
        IsOffline: true);

    private static DatabaseFilesSnapshot CreateSampleFiles() => new(
        DatabaseName: "Sales",
        Owner: "sa",
        Files:
        [
            new DatabaseFileSnapshot(
                FileId: 1,
                LogicalName: "Sales",
                FileType: DatabaseFileType.Data,
                Filegroup: "PRIMARY",
                SizeMb: 512,
                Autogrowth: DatabaseFileAutogrowth.DefaultData,
                Path: "/var/opt/mssql/data",
                FileName: "Sales.mdf",
                IsPrimaryData: true,
                IsPrimaryLog: false),
            new DatabaseFileSnapshot(
                FileId: 2,
                LogicalName: "Sales_log",
                FileType: DatabaseFileType.Log,
                Filegroup: null,
                SizeMb: 64,
                Autogrowth: DatabaseFileAutogrowth.DefaultLog,
                Path: "/var/opt/mssql/data",
                FileName: "Sales_log.ldf",
                IsPrimaryData: false,
                IsPrimaryLog: true)
        ],
        Filegroups: ["PRIMARY"],
        DefaultDataPath: "/var/opt/mssql/data",
        DefaultLogPath: "/var/opt/mssql/data",
        DefaultNewDataSizeMb: 8,
        DefaultNewDataAutogrowth: DatabaseFileAutogrowth.DefaultData,
        DefaultNewLogSizeMb: 8,
        DefaultNewLogAutogrowth: DatabaseFileAutogrowth.DefaultLog);

    private static DatabaseOptionsSnapshot CreateSampleOptions(string databaseName = "Sales") => new(
        DatabaseName: databaseName,
        Collation: "SQL_Latin1_General_CP1_CI_AS",
        RecoveryModel: DatabasePropertiesOptionsModel.RecoveryFull,
        CompatibilityLevel: 160,
        ContainmentType: DatabasePropertiesOptionsModel.ContainmentNone,
        Collations: ["Latin1_General_100_CI_AS", "SQL_Latin1_General_CP1_CI_AS"],
        CompatibilityLevels: [100, 110, 120, 130, 140, 150, 160],
        ContainmentSupported: false,
        Options: new Dictionary<string, string>(StringComparer.Ordinal)
        {
            [DatabaseOptionIds.AutoClose] = "False",
            [DatabaseOptionIds.AutoCreateIncrementalStatistics] = "False",
            [DatabaseOptionIds.AutoCreateStatistics] = "True",
            [DatabaseOptionIds.AutoShrink] = "False",
            [DatabaseOptionIds.AutoUpdateStatistics] = "True",
            [DatabaseOptionIds.AutoUpdateStatisticsAsync] = "False",
            [DatabaseOptionIds.DefaultFulltextLanguageLcid] = "1033",
            [DatabaseOptionIds.DefaultLanguage] = "1033",
            [DatabaseOptionIds.NestedTriggersEnabled] = "True",
            [DatabaseOptionIds.TransformNoiseWords] = "False",
            [DatabaseOptionIds.TwoDigitYearCutoff] = "2049",
            [DatabaseOptionIds.CloseCursorOnCommit] = "False",
            [DatabaseOptionIds.DefaultCursor] = "False",
            [DatabaseOptionIds.LegacyCardinalityEstimation] = "OFF",
            [DatabaseOptionIds.LegacyCardinalityEstimationForSecondary] = "PRIMARY",
            [DatabaseOptionIds.MaxDop] = "0",
            [DatabaseOptionIds.MaxDopForSecondary] = "PRIMARY",
            [DatabaseOptionIds.ParameterSniffing] = "ON",
            [DatabaseOptionIds.ParameterSniffingForSecondary] = "PRIMARY",
            [DatabaseOptionIds.QueryOptimizerFixes] = "OFF",
            [DatabaseOptionIds.QueryOptimizerFixesForSecondary] = "PRIMARY",
            [DatabaseOptionIds.AllowSnapshotIsolation] = "False",
            [DatabaseOptionIds.AnsiNullDefault] = "False",
            [DatabaseOptionIds.AnsiNullsEnabled] = "False",
            [DatabaseOptionIds.AnsiPaddingEnabled] = "False",
            [DatabaseOptionIds.AnsiWarningsEnabled] = "False",
            [DatabaseOptionIds.ArithmeticAbortEnabled] = "False",
            [DatabaseOptionIds.ConcatenateNullYieldsNull] = "False",
            [DatabaseOptionIds.CrossDatabaseOwnershipChaining] = "False",
            [DatabaseOptionIds.DateCorrelationOptimization] = "False",
            [DatabaseOptionIds.DelayedDurability] = "DISABLED",
            [DatabaseOptionIds.ReadCommittedSnapshot] = "False",
            [DatabaseOptionIds.NumericRoundAbort] = "False",
            [DatabaseOptionIds.Parameterization] = "SIMPLE",
            [DatabaseOptionIds.QuotedIdentifiers] = "False",
            [DatabaseOptionIds.RecursiveTriggers] = "False",
            [DatabaseOptionIds.Trustworthy] = "False",
            [DatabaseOptionIds.VarDecimalStorageFormat] = "True",
            [DatabaseOptionIds.PageVerify] = "CHECKSUM",
            [DatabaseOptionIds.TargetRecoveryTime] = "60",
            [DatabaseOptionIds.BrokerEnabled] = "False",
            [DatabaseOptionIds.HonorBrokerPriority] = "False",
            [DatabaseOptionIds.ServiceBrokerIdentifier] = "00000000-0000-0000-0000-000000000000",
            [DatabaseOptionIds.DatabaseReadOnly] = "False",
            [DatabaseOptionIds.DatabaseState] = "ONLINE",
            [DatabaseOptionIds.EncryptionEnabled] = "False",
            [DatabaseOptionIds.RestrictAccess] = "MULTI_USER"
        },
        Languages: [new PropertyChoice("1033", "us_english")],
        FilestreamEnabled: false);

    [AvaloniaFact]
    public async Task DLG004_1_DatabasePropertiesContextMenuOpensOnGeneralWithReadOnlyRows()
    {
        using var harness = new MainWindowHarness(SampleOnlineGeneral, CreateSampleFiles(), canAlter: true);
        await harness.SelectDatabaseNodeAsync();

        var explorerView = harness.Window.GetVisualDescendants().OfType<ObjectExplorerView>().Single();
        var items = explorerView.BuildNodeContextMenuItems(harness.DatabaseNode);
        var propertiesItem = items.OfType<MenuItem>().First(item => item.Name == "ObjectExplorerProperties");
        Assert.True(propertiesItem.Command!.CanExecute(null));

        propertiesItem.Command.Execute(null);
        await IdleAsync();

        var dialog = Assert.Single(harness.Window.OwnedWindows);
        Assert.Equal("Database Properties - Sales", dialog.Title);

        var pageList = Find<ListBox>(dialog, "TaskPages");
        Assert.Equal(0, pageList.SelectedIndex);

        var generalPage = Assert.IsType<DatabasePropertiesGeneralPage>(Find<ContentControl>(dialog, "TaskPageContent").Content);
        Assert.Equal(10, generalPage.Entries.Count);
        Assert.All(generalPage.Entries, entry => Assert.Equal(PropertyEditorKind.ReadOnly, entry.Editor));
        Assert.Equal(
        [
            "Last Database Backup",
            "Last Database Log Backup",
            "Name",
            "Status",
            "Owner",
            "Date Created",
            "Size",
            "Space Available",
            "Number of Users",
            "Collation Name"
        ], generalPage.Entries.Select(e => e.Label).ToArray());

        var grid = Find<PropertyGrid>(dialog, "DatabasePropertiesGeneralGrid");
        var textBoxes = grid.GetVisualDescendants().OfType<TextBox>().ToArray();
        Assert.NotEmpty(textBoxes);
        Assert.All(textBoxes, box => Assert.True(box.IsReadOnly));

        dialog.Close();
    }

    [AvaloniaFact]
    public async Task DLG004_2_FilesPageListsEachFileWithAllDocumentedColumns()
    {
        using var harness = new MainWindowHarness(SampleOnlineGeneral, CreateSampleFiles(), canAlter: true);
        var dialog = await harness.OpenDialogAsync();

        var pageList = Find<ListBox>(dialog, "TaskPages");
        pageList.SelectedIndex = 1; // Files
        await IdleAsync();

        var filesPage = Assert.IsType<DatabasePropertiesFilesPage>(Find<ContentControl>(dialog, "TaskPageContent").Content);
        Assert.Equal(2, filesPage.Model.Files.Count);

        var dataRow = filesPage.Model.Files[0];
        Assert.Equal("Sales", dataRow.LogicalName);
        Assert.Equal(DatabaseFileType.Data, dataRow.FileType);
        Assert.Equal("PRIMARY", dataRow.Filegroup);
        Assert.Equal(512, dataRow.SizeMb);
        Assert.Equal("By 64 MB, Unlimited", dataRow.AutogrowthDisplay);
        Assert.Equal("/var/opt/mssql/data", dataRow.Path);
        Assert.Equal("Sales.mdf", dataRow.FileName);

        var logRow = filesPage.Model.Files[1];
        Assert.Equal("Sales_log", logRow.LogicalName);
        Assert.Equal(DatabaseFileType.Log, logRow.FileType);
        Assert.Null(logRow.Filegroup);
        Assert.Equal(64, logRow.SizeMb);
        Assert.Equal("By 64 MB, Limited to 2097152 MB", logRow.AutogrowthDisplay);
        Assert.Equal("/var/opt/mssql/data", logRow.Path);
        Assert.Equal("Sales_log.ldf", logRow.FileName);

        var nameBox = Find<TextBox>(dialog, "DatabasePropertiesFilesName");
        Assert.Equal("Sales", nameBox.Text);
        Assert.True(nameBox.IsReadOnly);

        var fullTextCheck = Find<CheckBox>(dialog, "DatabasePropertiesFilesFullText");
        Assert.True(fullTextCheck.IsChecked);
        Assert.False(fullTextCheck.IsEnabled);

        dialog.Close();
    }

    [AvaloniaFact]
    public async Task DLG004_3_AddingDataFileScriptsAlterDatabaseAddFileAndOkApplies()
    {
        using var harness = new MainWindowHarness(SampleOnlineGeneral, CreateSampleFiles(), canAlter: true);
        var dialog = Assert.IsType<TaskDialogWindow<IDatabasePropertiesSession>>(await harness.OpenDialogAsync());

        string? capturedScript = null;
        dialog.OpenScriptInQueryWindow = (sql, _) =>
        {
            capturedScript = sql;
            return Task.CompletedTask;
        };

        var pageList = Find<ListBox>(dialog, "TaskPages");
        pageList.SelectedIndex = 1; // Files
        await IdleAsync();

        var addButton = Find<Button>(dialog, "DatabasePropertiesAddFile");
        addButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        await IdleAsync();

        var filesPage = Assert.IsType<DatabasePropertiesFilesPage>(Find<ContentControl>(dialog, "TaskPageContent").Content);
        Assert.Equal(3, filesPage.Model.Files.Count);
        var added = filesPage.Model.Files[2];
        added.LogicalName = "Sales2";
        added.SizeMb = 16;

        // Script yields ALTER DATABASE ... ADD FILE and keeps dialog open
        var scriptButton = Find<SplitButton>(dialog, "TaskScript");
        scriptButton.RaiseEvent(new RoutedEventArgs(SplitButton.ClickEvent));
        await IdleAsync();

        Assert.NotNull(capturedScript);
        Assert.Contains("ALTER DATABASE [Sales] ADD FILE", capturedScript, StringComparison.Ordinal);
        Assert.Contains("NAME = N'Sales2'", capturedScript, StringComparison.Ordinal);
        Assert.Contains("FILENAME = N'/var/opt/mssql/data/Sales2.ndf'", capturedScript, StringComparison.Ordinal);
        Assert.True(dialog.IsVisible);
        Assert.Empty(harness.Session.AppliedBatches);

        // OK applies the batch and closes
        var okButton = Find<Button>(dialog, "TaskOK");
        okButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        await IdleAsync();

        Assert.False(dialog.IsVisible);
        var applied = Assert.Single(harness.Session.AppliedBatches);
        Assert.Contains("ALTER DATABASE [Sales] ADD FILE", applied, StringComparison.Ordinal);
    }

    [AvaloniaFact]
    public async Task DLG004_4_PrimaryDataFileCannotBeRemoved()
    {
        using var harness = new MainWindowHarness(SampleOnlineGeneral, CreateSampleFiles(), canAlter: true);
        var dialog = await harness.OpenDialogAsync();

        var pageList = Find<ListBox>(dialog, "TaskPages");
        pageList.SelectedIndex = 1; // Files
        await IdleAsync();

        var filesPage = Assert.IsType<DatabasePropertiesFilesPage>(Find<ContentControl>(dialog, "TaskPageContent").Content);
        var removeButton = Find<Button>(dialog, "DatabasePropertiesRemoveFile");

        // Primary data file is selected initially -> Remove disabled
        filesPage.Model.SelectedFile = filesPage.Model.Files[0];
        await IdleAsync();
        Assert.False(removeButton.IsEnabled);

        // Primary log file -> Remove disabled
        filesPage.Model.SelectedFile = filesPage.Model.Files[1];
        await IdleAsync();
        Assert.False(removeButton.IsEnabled);

        // Newly added file -> Remove enabled
        var addButton = Find<Button>(dialog, "DatabasePropertiesAddFile");
        addButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        await IdleAsync();
        Assert.True(removeButton.IsEnabled);

        removeButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        await IdleAsync();
        Assert.Equal(2, filesPage.Model.Files.Count);

        dialog.Close();
    }

    [AvaloniaFact]
    public async Task DLG004_9_OfflineDatabaseShowsOnlyGeneralPageContent()
    {
        using var harness = new MainWindowHarness(SampleOfflineGeneral, CreateSampleFiles(), canAlter: true, databaseName: "ArchiveDb");
        var dialog = await harness.OpenDialogAsync();

        Assert.Equal("Database Properties - ArchiveDb", dialog.Title);

        // General page is loaded with Status = Offline
        var generalPage = Assert.IsType<DatabasePropertiesGeneralPage>(Find<ContentControl>(dialog, "TaskPageContent").Content);
        var byLabel = generalPage.Entries.ToDictionary(e => e.Label, e => e.Value, StringComparer.Ordinal);
        Assert.Equal("Offline", byLabel["Status"]);

        // Switching to Files shows offline message and does NOT call LoadFilesAsync
        var pageList = Find<ListBox>(dialog, "TaskPages");
        pageList.SelectedIndex = 1; // Files
        await IdleAsync();

        Assert.Equal(0, harness.Session.LoadFilesCalls);
        var filesPage = Assert.IsType<DatabasePropertiesFilesPage>(Find<ContentControl>(dialog, "TaskPageContent").Content);
        var editorRoot = Find<Grid>(filesPage, "DatabasePropertiesFilesEditor");
        var offlineText = Find<TextBlock>(filesPage, "DatabasePropertiesOfflineMessage");
        Assert.False(editorRoot.IsVisible);
        Assert.True(offlineText.IsVisible);
        Assert.Equal("Not available while the database is offline.", offlineText.Text);

        // Other pages also show the offline message
        for (var i = 2; i < pageList.ItemCount; i++)
        {
            pageList.SelectedIndex = i;
            await IdleAsync();
            if (i == 3) // Options
            {
                Assert.Equal(0, harness.Session.LoadOptionsCalls);
                var optionsPage = Assert.IsType<DatabasePropertiesOptionsPage>(Find<ContentControl>(dialog, "TaskPageContent").Content);
                var optionsEditor = Find<Grid>(optionsPage, "DatabasePropertiesOptionsEditor");
                var optionsOffline = Find<TextBlock>(optionsPage, "DatabasePropertiesOptionsOfflineMessage");
                Assert.False(optionsEditor.IsVisible);
                Assert.True(optionsOffline.IsVisible);
                Assert.Equal("Not available while the database is offline.", optionsOffline.Text);
            }
            else
            {
                var content = Assert.IsType<TextBlock>(Find<ContentControl>(dialog, "TaskPageContent").Content);
                Assert.Equal("Not available while the database is offline.", content.Text);
            }
        }

        dialog.Close();
    }

    [AvaloniaFact]
    public async Task DLG004_5_OptionsPageShowsHeaderFieldsAndDocumentedCategories()
    {
        using var harness = new MainWindowHarness(SampleOnlineGeneral, CreateSampleFiles(), canAlter: true);
        var dialog = await harness.OpenDialogAsync();

        var pageList = Find<ListBox>(dialog, "TaskPages");
        pageList.SelectedIndex = 3; // Options
        await IdleAsync();

        var optionsPage = Assert.IsType<DatabasePropertiesOptionsPage>(Find<ContentControl>(dialog, "TaskPageContent").Content);
        Assert.Equal(1, harness.Session.LoadOptionsCalls);

        var collation = Find<ComboBox>(optionsPage, "DatabaseOptionsCollation");
        var recovery = Find<ComboBox>(optionsPage, "DatabaseOptionsRecoveryModel");
        var compat = Find<ComboBox>(optionsPage, "DatabaseOptionsCompatibilityLevel");
        var containment = Find<ComboBox>(optionsPage, "DatabaseOptionsContainmentType");

        Assert.Equal("SQL_Latin1_General_CP1_CI_AS", collation.SelectedItem);
        Assert.Equal("FULL", recovery.SelectedValue);
        Assert.Equal("160", compat.SelectedValue);
        Assert.Equal("NONE", containment.SelectedValue);
        Assert.False(containment.IsEnabled);

        var categories = optionsPage.Model.Entries
            .Select(entry => entry.Category.Label)
            .Distinct(StringComparer.Ordinal)
            .ToArray();
        Assert.Equal(
        [
            "Automatic",
            "Containment",
            "Cursor",
            "Database Scoped Configurations",
            "Miscellaneous",
            "Recovery",
            "Service Broker",
            "State"
        ], categories);

        var collationWarning = Find<Border>(optionsPage, "DatabaseOptionsCollationWarning");
        var singleUserWarning = Find<Border>(optionsPage, "DatabaseOptionsSingleUserWarning");
        Assert.False(collationWarning.IsVisible);
        Assert.False(singleUserWarning.IsVisible);

        collation.SelectedItem = "Latin1_General_100_CI_AS";
        optionsPage.Model.SetValue(DatabaseOptionIds.RestrictAccess, "SINGLE_USER");
        await IdleAsync();
        Assert.True(collationWarning.IsVisible);
        Assert.True(singleUserWarning.IsVisible);

        dialog.Close();
    }

    [AvaloniaFact]
    public async Task DLG004_6_And_7_ChangingRecoveryModelToSimpleScriptsAndAppliesOnlyChangedOption()
    {
        using var harness = new MainWindowHarness(SampleOnlineGeneral, CreateSampleFiles(), canAlter: true);
        var dialog = Assert.IsType<TaskDialogWindow<IDatabasePropertiesSession>>(await harness.OpenDialogAsync());

        string? capturedScript = null;
        dialog.OpenScriptInQueryWindow = (sql, _) =>
        {
            capturedScript = sql;
            return Task.CompletedTask;
        };

        var pageList = Find<ListBox>(dialog, "TaskPages");
        pageList.SelectedIndex = 3; // Options
        await IdleAsync();

        var optionsPage = Assert.IsType<DatabasePropertiesOptionsPage>(Find<ContentControl>(dialog, "TaskPageContent").Content);
        var recovery = Find<ComboBox>(optionsPage, "DatabaseOptionsRecoveryModel");
        recovery.SelectedValue = DatabasePropertiesOptionsModel.RecoverySimple;
        await IdleAsync();

        var scriptButton = Find<SplitButton>(dialog, "TaskScript");
        scriptButton.RaiseEvent(new RoutedEventArgs(SplitButton.ClickEvent));
        await IdleAsync();

        Assert.NotNull(capturedScript);
        Assert.Contains("ALTER DATABASE [Sales] SET RECOVERY SIMPLE WITH NO_WAIT;", capturedScript, StringComparison.Ordinal);
        Assert.DoesNotContain("AUTO_SHRINK", capturedScript, StringComparison.Ordinal);
        Assert.DoesNotContain("COMPATIBILITY_LEVEL", capturedScript, StringComparison.Ordinal);
        Assert.DoesNotContain("COLLATE", capturedScript, StringComparison.Ordinal);
        Assert.Empty(harness.Session.AppliedBatches);

        var okButton = Find<Button>(dialog, "TaskOK");
        okButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        await IdleAsync();

        Assert.False(dialog.IsVisible);
        var applied = Assert.Single(harness.Session.AppliedBatches);
        Assert.Equal("ALTER DATABASE [Sales] SET RECOVERY SIMPLE WITH NO_WAIT;", applied);
    }

    [AvaloniaFact]
    public async Task DLG004_10_PageListOmitsMirroringLogShippingAndAzure()
    {
        using var harness = new MainWindowHarness(SampleOnlineGeneral, CreateSampleFiles(), canAlter: true);
        var dialog = await harness.OpenDialogAsync();

        var pageList = Find<ListBox>(dialog, "TaskPages");
        var titles = pageList.Items
            .Cast<TaskDialogPage<IDatabasePropertiesSession>>()
            .Select(page => page.Title)
            .ToArray();

        Assert.Equal(
        [
            "General",
            "Files",
            "Filegroups",
            "Options",
            "Change Tracking",
            "Permissions",
            "Extended Properties"
        ], titles);

        Assert.DoesNotContain(titles, t => t.Contains("Mirroring", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(titles, t => t.Contains("Log Shipping", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(titles, t => t.Contains("Azure", StringComparison.OrdinalIgnoreCase));

        dialog.Close();
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task DLG004_CapturesLightAndDarkScreenshots(bool dark)
    {
        var app = Assert.IsType<DesktopApp>(Application.Current);
        var previousTheme = app.RequestedThemeVariant;
        app.RequestedThemeVariant = dark ? ThemeVariant.Dark : ThemeVariant.Light;
        try
        {
            using var harness = new MainWindowHarness(SampleOnlineGeneral, CreateSampleFiles(), canAlter: true);
            var dialog = await harness.OpenDialogAsync();
            try
            {
                var directory = Environment.GetEnvironmentVariable("TSDM_D09_CAPTURE_DIR");
                if (!string.IsNullOrWhiteSpace(directory))
                {
                    Directory.CreateDirectory(directory);
                    dialog.UpdateLayout();
                    using var generalBmp = new RenderTargetBitmap(PixelSize.FromSize(dialog.ClientSize, 1), new Vector(96, 96));
                    generalBmp.Render(dialog);
                    generalBmp.Save(Path.Combine(directory, $"D-09-general-{(dark ? "dark" : "light")}.png"),
                        new PngBitmapEncoderOptions());

                    var pageList = Find<ListBox>(dialog, "TaskPages");
                    pageList.SelectedIndex = 1; // Files
                    await IdleAsync();
                    dialog.UpdateLayout();
                    using var filesBmp = new RenderTargetBitmap(PixelSize.FromSize(dialog.ClientSize, 1), new Vector(96, 96));
                    filesBmp.Render(dialog);
                    filesBmp.Save(Path.Combine(directory, $"D-09-files-{(dark ? "dark" : "light")}.png"),
                        new PngBitmapEncoderOptions());
                }

                var d10Dir = Environment.GetEnvironmentVariable("TSDM_D10_CAPTURE_DIR");
                if (!string.IsNullOrWhiteSpace(d10Dir))
                {
                    Directory.CreateDirectory(d10Dir);
                    var pageList = Find<ListBox>(dialog, "TaskPages");
                    pageList.SelectedIndex = 3; // Options
                    await IdleAsync();
                    dialog.UpdateLayout();
                    using var optionsBmp = new RenderTargetBitmap(PixelSize.FromSize(dialog.ClientSize, 1), new Vector(96, 96));
                    optionsBmp.Render(dialog);
                    optionsBmp.Save(Path.Combine(d10Dir, $"D-10-{(dark ? "dark" : "light")}.png"),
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
        public MainWindowHarness(
            DatabaseGeneralProperties general,
            DatabaseFilesSnapshot files,
            bool canAlter,
            string databaseName = "Sales",
            string login = "sa")
        {
            Session = new FakeDatabasePropertiesSession(general, files, CreateSampleOptions(databaseName));
            Window = new MainWindow();
            Window.OpenDatabasePropertiesSession = (_, _, _) => Task.FromResult(
                new TaskDialogSession<IDatabasePropertiesSession>(
                    Session,
                    new TaskDialogConnection("srv01", login, "16.0.4135.4", "Developer Edition (64-bit)", 55, "SQL", "TRUE", "SQL_Latin1_General_CP1_CI_AS"),
                    CanAlter: canAlter));

            var connection = new FakeExplorerConnection(databaseName, general.IsOffline, login);
            var (root, _) = Window.Explorer.ConnectServer(connection);
            ServerRoot = root;
            DatabasesFolder = root.Children.Single(c => c.FolderKind == ObjectExplorerFolderKind.Databases);

            Window.Show();
            Dispatcher.UIThread.RunJobs();
        }

        public MainWindow Window { get; }
        public ObjectExplorerNode ServerRoot { get; }
        public ObjectExplorerNode DatabasesFolder { get; }
        public ObjectExplorerNode DatabaseNode { get; private set; } = null!;
        public FakeDatabasePropertiesSession Session { get; }

        public async Task SelectDatabaseNodeAsync()
        {
            await Window.Explorer.ExpandNodeAsync(DatabasesFolder);
            await IdleAsync();
            DatabaseNode = DatabasesFolder.Children.First(c => c.FolderKind == ObjectExplorerFolderKind.Database);
            Window.Explorer.SelectedNode = DatabaseNode;
            await IdleAsync();
        }

        public async Task<Window> OpenDialogAsync()
        {
            await SelectDatabaseNodeAsync();
            Window.Commands["NodeProperties"].Execute(null);
            await IdleAsync();
            return Assert.Single(Window.OwnedWindows);
        }

        public void Dispose() => Window.Close();
    }

    private sealed class FakeDatabasePropertiesSession(
        DatabaseGeneralProperties general,
        DatabaseFilesSnapshot files,
        DatabaseOptionsSnapshot options) : IDatabasePropertiesSession
    {
        public int LoadFilesCalls { get; private set; }
        public int LoadOptionsCalls { get; private set; }
        public List<string> AppliedBatches { get; } = [];

        public Task<DatabaseGeneralProperties> LoadGeneralAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(general);

        public Task<DatabaseFilesSnapshot> LoadFilesAsync(CancellationToken cancellationToken = default)
        {
            LoadFilesCalls++;
            return Task.FromResult(files);
        }

        public Task<DatabaseOptionsSnapshot> LoadOptionsAsync(CancellationToken cancellationToken = default)
        {
            LoadOptionsCalls++;
            return Task.FromResult(options);
        }

        public Task ApplyBatchesAsync(IReadOnlyList<string> batches, CancellationToken cancellationToken = default)
        {
            AppliedBatches.AddRange(batches);
            return Task.CompletedTask;
        }

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }

    private sealed class FakeExplorerConnection(string databaseName, bool isOffline, string login) : IObjectExplorerConnection
    {
        public ConnectionProfile Profile { get; } = new("srv01", login);

        public ServerFacts Facts { get; } = new("srv01", "16.0.4135.4", login);

        public Task<ServerFacts> RefreshFactsAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(Facts);

        public Task LoadChildrenAsync(
            ObjectExplorerNode node,
            Action<ObjectExplorerNodeDescriptor> onChild,
            CancellationToken cancellationToken = default)
        {
            if (node.FolderKind == ObjectExplorerFolderKind.Databases)
            {
                var entry = new DatabaseCatalogEntry(
                    databaseName,
                    5,
                    isOffline ? "OFFLINE" : "ONLINE",
                    false,
                    "MULTI_USER");
                foreach (var child in ObjectExplorerDatabases.CreateDatabasesFolderChildren([entry]))
                    onChild(child);
            }

            return Task.CompletedTask;
        }

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }

    private static T Find<T>(Control root, string name) where T : Control =>
        root.GetVisualDescendants().OfType<T>().First(control => control.Name == name);

    private static async Task IdleAsync()
    {
        for (var i = 0; i < 6; i++)
        {
            await Task.Yield();
            Dispatcher.UIThread.RunJobs();
        }
    }
}
