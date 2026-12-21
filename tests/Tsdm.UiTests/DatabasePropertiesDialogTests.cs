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

    private static DatabaseFilegroupsSnapshot CreateSampleFilegroups(
        string databaseName = "Sales",
        bool includeSpecial = false)
    {
        var list = new List<DatabaseFilegroupSnapshot>
        {
            new(1, "PRIMARY", DatabaseFilegroupKind.Rows, 1, false, true, false, true)
        };
        if (includeSpecial)
        {
            list.Add(new(2, "FS_DATA", DatabaseFilegroupKind.Filestream, 1, false, false, false, false));
            list.Add(new(3, "IMOLTP_FG", DatabaseFilegroupKind.MemoryOptimized, 1, false, false, false, false));
        }
        return new DatabaseFilegroupsSnapshot(databaseName, list);
    }

    private static DatabaseExtendedPropertiesSnapshot CreateSampleExtendedProperties(
        string databaseName = "Sales",
        IReadOnlyList<DatabaseExtendedPropertySnapshot>? properties = null) => new(
        DatabaseName: databaseName,
        CollationName: "SQL_Latin1_General_CP1_CI_AS",
        Properties: properties ?? [new("MS_Description", "Sales OLTP database")]);

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task D40_DatabasePermissionsUsesDatabaseUsersAndShowsServerLink(bool dark)
    {
        using var harness = new MainWindowHarness(SampleOnlineGeneral, CreateSampleFiles(), canAlter: true);
        harness.Session.Permissions = ObjectPermissionsUiChecks.Sample(ObjectPermissionKind.Database);
        var dialog = await harness.OpenDialogAsync();
        await ObjectPermissionsUiChecks.SelectAsync(dialog, 5);
        ObjectPermissionsUiChecks.VerifyExplicit(dialog, "VIEW DEFINITION");
        Assert.NotNull(Find<HyperlinkButton>(dialog, "ViewServerPermissions"));
        ObjectPermissionsUiChecks.Capture(dialog, "database", dark);
        dialog.Close();
    }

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
            if (i == 2) // Filegroups
            {
                Assert.Equal(0, harness.Session.LoadFilegroupsCalls);
                var fgPage = Assert.IsType<DatabasePropertiesFilegroupsPage>(Find<ContentControl>(dialog, "TaskPageContent").Content);
                var fgEditor = Find<ScrollViewer>(fgPage, "DatabasePropertiesFilegroupsEditor");
                var fgOffline = Find<TextBlock>(fgPage, "DatabasePropertiesFilegroupsOfflineMessage");
                Assert.False(fgEditor.IsVisible);
                Assert.True(fgOffline.IsVisible);
                Assert.Equal("Not available while the database is offline.", fgOffline.Text);
            }
            else if (i == 3) // Options
            {
                Assert.Equal(0, harness.Session.LoadOptionsCalls);
                var optionsPage = Assert.IsType<DatabasePropertiesOptionsPage>(Find<ContentControl>(dialog, "TaskPageContent").Content);
                var optionsEditor = Find<Grid>(optionsPage, "DatabasePropertiesOptionsEditor");
                var optionsOffline = Find<TextBlock>(optionsPage, "DatabasePropertiesOptionsOfflineMessage");
                Assert.False(optionsEditor.IsVisible);
                Assert.True(optionsOffline.IsVisible);
                Assert.Equal("Not available while the database is offline.", optionsOffline.Text);
            }
            else if (i == 6) // Extended Properties
            {
                Assert.Equal(0, harness.Session.LoadExtendedPropertiesCalls);
                var extPage = Assert.IsType<DatabasePropertiesExtendedPropertiesPage>(Find<ContentControl>(dialog, "TaskPageContent").Content);
                var extEditor = Find<Grid>(extPage, "DatabasePropertiesExtendedPropertiesEditor");
                var extOffline = Find<TextBlock>(extPage, "DatabasePropertiesExtendedPropertiesOfflineMessage");
                Assert.False(extEditor.IsVisible);
                Assert.True(extOffline.IsVisible);
                Assert.Equal("Not available while the database is offline.", extOffline.Text);
            }
            else if (i == 7) // Query Store
            {
                Assert.Equal(0, harness.Session.LoadQueryStoreCalls);
                var queryStorePage = Assert.IsType<DatabasePropertiesQueryStorePage>(Find<ContentControl>(dialog, "TaskPageContent").Content);
                var queryStoreOffline = Find<TextBlock>(queryStorePage, "DatabasePropertiesQueryStoreOfflineMessage");
                Assert.True(queryStoreOffline.IsVisible);
                Assert.False(Find<PropertyGrid>(queryStorePage, "DatabasePropertiesQueryStoreGrid").IsEffectivelyVisible);
                Assert.Equal("Not available while the database is offline.", queryStoreOffline.Text);
            }
            else
            {
                var content = Assert.IsAssignableFrom<Control>(Find<ContentControl>(dialog, "TaskPageContent").Content);
                var notice = content as TextBlock ?? Find<TextBlock>(content, "ObjectPermissionOfflineMessage");
                Assert.Equal("Not available while the database is offline.", notice.Text);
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
            "Extended Properties",
            "Query Store"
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

                var d11Dir = Environment.GetEnvironmentVariable("TSDM_D11_CAPTURE_DIR");
                if (!string.IsNullOrWhiteSpace(d11Dir))
                {
                    Directory.CreateDirectory(d11Dir);
                    var pageList = Find<ListBox>(dialog, "TaskPages");
                    foreach (var (index, slug) in new[] { (2, "filegroups"), (6, "extended-properties") })
                    {
                        pageList.SelectedIndex = index;
                        await IdleAsync();
                        dialog.UpdateLayout();
                        using var bmp = new RenderTargetBitmap(PixelSize.FromSize(dialog.ClientSize, 1), new Vector(96, 96));
                        bmp.Render(dialog);
                        bmp.Save(Path.Combine(d11Dir, $"D-11-{slug}-{(dark ? "dark" : "light")}.png"),
                            new PngBitmapEncoderOptions());
                    }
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

    [AvaloniaFact]
    public async Task DLG004_4_FilegroupsPageManagesRowsHidesEmptySpecialSectionsAndSyncsFilesDropdown()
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
        pageList.SelectedIndex = 2; // Filegroups
        await IdleAsync();

        var fgPage = Assert.IsType<DatabasePropertiesFilegroupsPage>(Find<ContentControl>(dialog, "TaskPageContent").Content);
        Assert.Single(fgPage.Model.RowsFilegroups);
        Assert.Equal("PRIMARY", fgPage.Model.RowsFilegroups[0].Name);
        Assert.False(Find<Button>(dialog, "DatabasePropertiesRemoveFilegroup").IsEnabled);
        Assert.False(Find<StackPanel>(dialog, "DatabasePropertiesFilestreamSection").IsVisible);
        Assert.False(Find<StackPanel>(dialog, "DatabasePropertiesMemoryOptimizedSection").IsVisible);

        // Add a Rows filegroup and verify it syncs into the Files page dropdown.
        Find<Button>(dialog, "DatabasePropertiesAddFilegroup").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        await IdleAsync();
        Assert.Equal(2, fgPage.Model.RowsFilegroups.Count);
        fgPage.Model.RowsFilegroups[1].Name = "ARCHIVE";
        fgPage.Model.RowsFilegroups[1].AutogrowAllFiles = true;
        Assert.True(Find<Button>(dialog, "DatabasePropertiesRemoveFilegroup").IsEnabled);

        pageList.SelectedIndex = 1; // Files
        await IdleAsync();
        var filesPage = Assert.IsType<DatabasePropertiesFilesPage>(Find<ContentControl>(dialog, "TaskPageContent").Content);
        Assert.Contains("ARCHIVE", filesPage.Model.Filegroups);
        var addedFile = filesPage.Model.AddFile();
        addedFile.LogicalName = "Sales_arch";
        addedFile.Filegroup = "ARCHIVE";
        await IdleAsync();

        Find<SplitButton>(dialog, "TaskScript").RaiseEvent(new RoutedEventArgs(SplitButton.ClickEvent));
        await IdleAsync();
        Assert.NotNull(capturedScript);
        var addFgIdx = capturedScript.IndexOf("ALTER DATABASE [Sales] ADD FILEGROUP [ARCHIVE];", StringComparison.Ordinal);
        var addFileIdx = capturedScript.IndexOf("TO FILEGROUP [ARCHIVE];", StringComparison.Ordinal);
        var modFgIdx = capturedScript.IndexOf("ALTER DATABASE [Sales] MODIFY FILEGROUP [ARCHIVE] AUTOGROW_ALL_FILES;", StringComparison.Ordinal);
        Assert.True(addFgIdx >= 0 && addFileIdx > addFgIdx && modFgIdx > addFileIdx, capturedScript);
        dialog.Close();
    }

    [AvaloniaFact]
    public async Task DLG004_4_FilegroupsPageShowsReadOnlySpecialSectionsWhenPresent()
    {
        using var harness = new MainWindowHarness(
            SampleOnlineGeneral,
            CreateSampleFiles(),
            canAlter: true,
            filegroups: CreateSampleFilegroups(includeSpecial: true));
        var dialog = await harness.OpenDialogAsync();

        Find<ListBox>(dialog, "TaskPages").SelectedIndex = 2; // Filegroups
        await IdleAsync();

        var fgPage = Assert.IsType<DatabasePropertiesFilegroupsPage>(Find<ContentControl>(dialog, "TaskPageContent").Content);
        Assert.True(Find<StackPanel>(dialog, "DatabasePropertiesFilestreamSection").IsVisible);
        Assert.True(Find<StackPanel>(dialog, "DatabasePropertiesMemoryOptimizedSection").IsVisible);
        Assert.Single(fgPage.Model.FilestreamFilegroups);
        Assert.Single(fgPage.Model.MemoryOptimizedFilegroups);
        dialog.Close();
    }

    [AvaloniaFact]
    public async Task DLG004_8_AddingAnExtendedPropertyPersistsItAndItAppearsOnReopen()
    {
        using var harness = new MainWindowHarness(SampleOnlineGeneral, CreateSampleFiles(), canAlter: true);
        harness.Session.OnApply = batches =>
        {
            if (batches.Any(b => b.Contains("sp_addextendedproperty @name = N'OwnerTeam', @value = N'Core Platform'", StringComparison.Ordinal)))
            {
                harness.Session.ExtendedProperties = CreateSampleExtendedProperties(
                    properties:
                    [
                        new("MS_Description", "Sales OLTP database"),
                        new("OwnerTeam", "Core Platform")
                    ]);
            }
        };

        var dialog = Assert.IsType<TaskDialogWindow<IDatabasePropertiesSession>>(await harness.OpenDialogAsync());
        string? capturedScript = null;
        dialog.OpenScriptInQueryWindow = (sql, _) =>
        {
            capturedScript = sql;
            return Task.CompletedTask;
        };

        var pageList = Find<ListBox>(dialog, "TaskPages");
        pageList.SelectedIndex = 6; // Extended Properties
        await IdleAsync();

        var extPage = Assert.IsType<DatabasePropertiesExtendedPropertiesPage>(Find<ContentControl>(dialog, "TaskPageContent").Content);
        Assert.Equal("Sales", Find<TextBlock>(dialog, "DatabaseExtendedPropertiesDatabase").Text);
        Assert.Equal("SQL_Latin1_General_CP1_CI_AS", Find<TextBlock>(dialog, "DatabaseExtendedPropertiesCollation").Text);
        Assert.Equal(2, extPage.Model.Properties.Count); // 1 existing + 1 trailing placeholder

        extPage.Model.AddProperty("OwnerTeam", "Core Platform");
        await IdleAsync();
        Assert.Equal(3, extPage.Model.Properties.Count);

        Find<SplitButton>(dialog, "TaskScript").RaiseEvent(new RoutedEventArgs(SplitButton.ClickEvent));
        await IdleAsync();
        Assert.NotNull(capturedScript);
        Assert.Contains("USE [Sales]; EXEC sys.sp_addextendedproperty @name = N'OwnerTeam', @value = N'Core Platform';",
            capturedScript, StringComparison.Ordinal);

        Find<Button>(dialog, "TaskOK").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        await IdleAsync();
        Assert.False(dialog.IsVisible);
        Assert.Contains(harness.Session.AppliedBatches,
            b => b.Contains("sp_addextendedproperty @name = N'OwnerTeam'", StringComparison.Ordinal));

        // Reopen and confirm the added extended property is listed.
        var reopened = await harness.OpenDialogAsync();
        Find<ListBox>(reopened, "TaskPages").SelectedIndex = 6;
        await IdleAsync();
        var reopenedPage = Assert.IsType<DatabasePropertiesExtendedPropertiesPage>(Find<ContentControl>(reopened, "TaskPageContent").Content);
        Assert.Contains(reopenedPage.Model.Properties, p => p.Name == "OwnerTeam" && p.Value == "Core Platform");
        reopened.Close();
    }

    [AvaloniaFact]
    public async Task DLG004_8_ExtendedPropertiesValueEditorDialogUpdatesRowValueAndValidationRejectsDuplicates()
    {
        using var harness = new MainWindowHarness(SampleOnlineGeneral, CreateSampleFiles(), canAlter: true);
        var dialog = await harness.OpenDialogAsync();

        Find<ListBox>(dialog, "TaskPages").SelectedIndex = 6; // Extended Properties
        await IdleAsync();

        var extPage = Assert.IsType<DatabasePropertiesExtendedPropertiesPage>(Find<ContentControl>(dialog, "TaskPageContent").Content);
        var ellipsis = extPage.GetVisualDescendants().OfType<Button>()
            .First(button => button.Name == "ExtendedPropertyValueEllipsis");
        ellipsis.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        await IdleAsync();

        var valueDialog = Assert.Single(dialog.OwnedWindows);
        Assert.Equal("ExtendedPropertyValueDialog", valueDialog.Name);
        Find<TextBox>(valueDialog, "ExtendedPropertyValueDialogText").Text = "Line 1\nLine 2";
        Find<Button>(valueDialog, "ExtendedPropertyValueDialogOK").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        await IdleAsync();
        Assert.Equal("Line 1\nLine 2", extPage.Model.Properties[0].Value);

        // Duplicate name triggers validation on OK
        extPage.Model.AddProperty("ms_description", "Duplicate");
        await IdleAsync();
        Find<Button>(dialog, "TaskOK").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        await IdleAsync();
        Assert.True(dialog.IsVisible);
        var validation = Find<TextBlock>(dialog, "TaskValidation");
        Assert.True(validation.IsVisible);
        Assert.Equal("An extended property named 'ms_description' already exists.", validation.Text);
        dialog.Close();
    }

    private static readonly DatabaseQueryStoreSnapshot SampleQueryStore = new(
        "Sales", "READ_WRITE", "READ_WRITE", 900, 60, 1000, 100, 200, "AUTO", "AUTO", 30, "ON", 400, CanEdit: true);

    private static async Task<(TaskDialogWindow<IDatabasePropertiesSession> Dialog, DatabasePropertiesQueryStorePage Page)>
        OpenQueryStorePageAsync(MainWindowHarness harness)
    {
        var dialog = Assert.IsType<TaskDialogWindow<IDatabasePropertiesSession>>(await harness.OpenDialogAsync());
        Find<ListBox>(dialog, "TaskPages").SelectedIndex = 7;
        await IdleAsync();
        return (dialog, Assert.IsType<DatabasePropertiesQueryStorePage>(Find<ContentControl>(dialog, "TaskPageContent").Content));
    }

    [AvaloniaFact]
    public async Task P2015_6_QueryStorePageShowsTheOptionsDiskUsageAndAppliesOnlyChangedOptions()
    {
        using var harness = new MainWindowHarness(SampleOnlineGeneral, CreateSampleFiles(), canAlter: true);
        var (dialog, page) = await OpenQueryStorePageAsync(harness);
        string? script = null;
        dialog.OpenScriptInQueryWindow = (sql, _) =>
        {
            script = sql;
            return Task.CompletedTask;
        };

        Assert.Equal(1, harness.Session.LoadQueryStoreCalls);
        var entries = page.Model.Entries;
        Assert.Equal(
        [
            ("General", "Operation Mode (Actual)", "Read write"),
            ("General", "Operation Mode (Requested)", "READ_WRITE"),
            ("Monitoring", "Data Flush Interval (Minutes)", "15"),
            ("Monitoring", "Statistics Collection Interval", "60"),
            ("Query Store Retention", "Max Plans Per Query", "200"),
            ("Query Store Retention", "Max Size (MB)", "1000"),
            ("Query Store Retention", "Query Store Capture Mode", "AUTO"),
            ("Query Store Retention", "Size Based Cleanup Mode", "AUTO"),
            ("Query Store Retention", "Stale Query Threshold (Days)", "30"),
            ("Wait Statistics Capture", "Wait Statistics Capture Mode", "ON")
        ], entries.Select(entry => (entry.Category.Label, entry.Label, entry.Value)));
        Assert.Equal(PropertyEditorKind.ReadOnly, entries[0].Editor);
        Assert.Equal(["Off", "Read only", "Read write"], entries[1].Choices.Select(choice => choice.Label));
        Assert.Equal("1 Hour", entries[3].Choices.Single(choice => choice.Value == "60").Label);
        Assert.Equal("Database Size: 400 MB (Query Store Used 100 MB, Other Data 300 MB)", page.DatabaseUsageText);
        Assert.Equal("Query Store Size: 1,000 MB (Used 100 MB, Available 900 MB)", page.QueryStoreUsageText);
        Assert.Equal(2, page.GetVisualDescendants().OfType<ReportPieChart>().Count());

        // Script and OK send only the changed options in one SET QUERY_STORE statement.
        entries.Single(entry => entry.Id == DatabaseQueryStoreOptionIds.MaxSize).Value = "2048";
        entries.Single(entry => entry.Id == DatabaseQueryStoreOptionIds.CaptureMode).Value = "NONE";
        entries.Single(entry => entry.Id == DatabaseQueryStoreOptionIds.DataFlushInterval).Value = "30";
        await IdleAsync();
        Find<SplitButton>(dialog, "TaskScript").RaiseEvent(new RoutedEventArgs(SplitButton.ClickEvent));
        await IdleAsync();
        const string expected =
            "ALTER DATABASE [Sales] SET QUERY_STORE (DATA_FLUSH_INTERVAL_SECONDS = 1800, MAX_STORAGE_SIZE_MB = 2048, QUERY_CAPTURE_MODE = NONE);";
        Assert.Contains(expected, script, StringComparison.Ordinal);
        Assert.DoesNotContain("OPERATION_MODE", script, StringComparison.Ordinal);
        Find<Button>(dialog, "TaskOK").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        await IdleAsync();
        Assert.False(dialog.IsVisible);
        Assert.Equal([expected], harness.Session.AppliedBatches);
    }

    [AvaloniaFact]
    public async Task P2015_6_QueryStorePageValidatesNumbersAndTurnsQueryStoreOnAndOff()
    {
        using var harness = new MainWindowHarness(SampleOnlineGeneral, CreateSampleFiles(), canAlter: true);
        harness.Session.QueryStore = SampleQueryStore with { ActualState = "OFF", DesiredState = "OFF", CurrentStorageSizeMb = 0 };
        var (dialog, page) = await OpenQueryStorePageAsync(harness);

        // While Query Store is off only the requested mode can change, and there is nothing to purge.
        Assert.All(page.Model.Entries.Where(entry => entry.Id != DatabaseQueryStoreOptionIds.OperationModeRequested),
            entry => Assert.Equal(PropertyEditorKind.ReadOnly, entry.Editor));
        Assert.False(page.PurgeButton.IsEnabled);

        // Turning it on makes the other rows editable; a bad number blocks OK.
        page.Model.Entries.Single(entry => entry.Id == DatabaseQueryStoreOptionIds.OperationModeRequested).Value = "READ_ONLY";
        await IdleAsync();
        var maxPlans = page.Model.Entries.Single(entry => entry.Id == DatabaseQueryStoreOptionIds.MaxPlansPerQuery);
        Assert.Equal(PropertyEditorKind.Text, maxPlans.Editor);
        maxPlans.Value = "0";
        Find<Button>(dialog, "TaskOK").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        await IdleAsync();
        Assert.True(dialog.IsVisible);
        Assert.Equal("Max Plans Per Query must be a whole number from 1 to 2147483647.", Find<TextBlock>(dialog, "TaskValidation").Text);
        Assert.Empty(harness.Session.AppliedBatches);

        maxPlans.Value = "500";
        Find<Button>(dialog, "TaskOK").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        await IdleAsync();
        Assert.False(dialog.IsVisible);
        Assert.Equal(
        [
            "ALTER DATABASE [Sales] SET QUERY_STORE = ON;",
            "ALTER DATABASE [Sales] SET QUERY_STORE (OPERATION_MODE = READ_ONLY, MAX_PLANS_PER_QUERY = 500);"
        ], harness.Session.AppliedBatches);
    }

    [AvaloniaFact]
    public async Task P2015_6_PurgeQueryDataAsksThenClearsTheStoreAndKeepsPageEdits()
    {
        using var harness = new MainWindowHarness(SampleOnlineGeneral, CreateSampleFiles(), canAlter: true);
        var (dialog, page) = await OpenQueryStorePageAsync(harness);
        var previousConfirm = DatabasePropertiesDialog.ConfirmPurgeAsync;
        var answers = new Queue<bool>([false, true]);
        var asked = new List<string>();
        DatabasePropertiesDialog.ConfirmPurgeAsync = (_, _, database) =>
        {
            asked.Add(database);
            return Task.FromResult(answers.Dequeue());
        };
        try
        {
            page.Model.Entries.Single(entry => entry.Id == DatabaseQueryStoreOptionIds.StaleQueryThreshold).Value = "60";
            await IdleAsync();
            Assert.True(page.PurgeButton.IsEnabled);

            // Declining leaves the store alone.
            page.PurgeButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await IdleAsync();
            Assert.Equal(["Sales"], asked);
            Assert.Empty(harness.Session.AppliedBatches);

            // Yes clears the store at once and reloads the disk usage; the pending edit stays for OK.
            harness.Session.QueryStore = SampleQueryStore with { CurrentStorageSizeMb = 0 };
            page.PurgeButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await IdleAsync();
            Assert.Equal(["ALTER DATABASE [Sales] SET QUERY_STORE CLEAR;"], harness.Session.AppliedBatches);
            Assert.Equal("Query Store Size: 1,000 MB (Used 0 MB, Available 1,000 MB)", page.QueryStoreUsageText);
            Assert.Equal("60", page.Model.Value(DatabaseQueryStoreOptionIds.StaleQueryThreshold));
            Assert.True(dialog.IsVisible);

            var directory = Environment.GetEnvironmentVariable("TSDM_CAPTURE_DIR");
            if (!string.IsNullOrWhiteSpace(directory))
            {
                Directory.CreateDirectory(directory);
                var app = Assert.IsType<DesktopApp>(Application.Current);
                var previousTheme = app.RequestedThemeVariant;
                foreach (var (variant, suffix) in new[] { (ThemeVariant.Light, "light"), (ThemeVariant.Dark, "dark") })
                {
                    app.RequestedThemeVariant = variant;
                    await IdleAsync();
                    dialog.UpdateLayout();
                    using var bitmap = new RenderTargetBitmap(PixelSize.FromSize(dialog.ClientSize, 1), new Vector(96, 96));
                    bitmap.Render(dialog);
                    bitmap.Save(Path.Combine(directory, $"P-43-properties-{suffix}.png"), new PngBitmapEncoderOptions());
                }
                app.RequestedThemeVariant = previousTheme;
            }

            Find<Button>(dialog, "TaskOK").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await IdleAsync();
            Assert.Equal("ALTER DATABASE [Sales] SET QUERY_STORE (CLEANUP_POLICY = (STALE_QUERY_THRESHOLD_DAYS = 60));",
                harness.Session.AppliedBatches[^1]);
        }
        finally
        {
            DatabasePropertiesDialog.ConfirmPurgeAsync = previousConfirm;
        }
    }

    private sealed class MainWindowHarness : IDisposable
    {
        public MainWindowHarness(
            DatabaseGeneralProperties general,
            DatabaseFilesSnapshot files,
            bool canAlter,
            string databaseName = "Sales",
            string login = "sa",
            DatabaseFilegroupsSnapshot? filegroups = null,
            DatabaseExtendedPropertiesSnapshot? extendedProperties = null)
        {
            Session = new FakeDatabasePropertiesSession(
                general,
                files,
                filegroups ?? CreateSampleFilegroups(databaseName),
                CreateSampleOptions(databaseName),
                extendedProperties ?? CreateSampleExtendedProperties(databaseName));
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
        DatabaseFilegroupsSnapshot filegroups,
        DatabaseOptionsSnapshot options,
        DatabaseExtendedPropertiesSnapshot extendedProperties) : IDatabasePropertiesSession
    {
        public ObjectPermissionSnapshot Permissions { get; set; } = ObjectPermissionSnapshot.Empty;
        public Task<ObjectPermissionSnapshot> LoadObjectPermissionsAsync(CancellationToken token) => Task.FromResult(Permissions);

        public int LoadFilesCalls { get; private set; }
        public int LoadFilegroupsCalls { get; private set; }
        public int LoadOptionsCalls { get; private set; }
        public int LoadExtendedPropertiesCalls { get; private set; }
        public DatabaseFilegroupsSnapshot Filegroups { get; set; } = filegroups;
        public DatabaseExtendedPropertiesSnapshot ExtendedProperties { get; set; } = extendedProperties;
        public List<string> AppliedBatches { get; } = [];
        public Action<IReadOnlyList<string>>? OnApply { get; set; }

        public Task<DatabaseGeneralProperties> LoadGeneralAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(general);

        public Task<DatabaseFilesSnapshot> LoadFilesAsync(CancellationToken cancellationToken = default)
        {
            LoadFilesCalls++;
            return Task.FromResult(files);
        }

        public Task<DatabaseFilegroupsSnapshot> LoadFilegroupsAsync(CancellationToken cancellationToken = default)
        {
            LoadFilegroupsCalls++;
            return Task.FromResult(Filegroups);
        }

        public Task<DatabaseOptionsSnapshot> LoadOptionsAsync(CancellationToken cancellationToken = default)
        {
            LoadOptionsCalls++;
            return Task.FromResult(options);
        }

        public Task<DatabaseExtendedPropertiesSnapshot> LoadExtendedPropertiesAsync(CancellationToken cancellationToken = default)
        {
            LoadExtendedPropertiesCalls++;
            return Task.FromResult(ExtendedProperties);
        }

        public int LoadQueryStoreCalls { get; private set; }
        public DatabaseQueryStoreSnapshot QueryStore { get; set; } = SampleQueryStore;

        public Task<DatabaseQueryStoreSnapshot> LoadQueryStoreAsync(CancellationToken cancellationToken = default)
        {
            LoadQueryStoreCalls++;
            return Task.FromResult(QueryStore);
        }

        public Task ApplyBatchesAsync(IReadOnlyList<string> batches, CancellationToken cancellationToken = default)
        {
            AppliedBatches.AddRange(batches);
            OnApply?.Invoke(batches);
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
