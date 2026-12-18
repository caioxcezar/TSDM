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

    [AvaloniaFact]
    public async Task DLG005_8_AutogrowthButtonOpensChangeAutogrowthAndUpdatesCellText()
    {
        using var harness = new MainWindowHarness();
        var dialog = await harness.OpenDialogAsync();

        Find<TextBox>(dialog, "NewDatabaseName").Text = "Shop";
        await IdleAsync();

        var browseButtons = dialog.GetVisualDescendants()
            .OfType<Button>()
            .Where(button => button.Name == "FileAutogrowthBrowse")
            .ToArray();
        Assert.Equal(2, browseButtons.Length);

        // Click [...] on primary data file and configure percent + limited maxsize.
        Click(browseButtons[0]);
        await IdleAsync();

        var autogrowthDialog = Assert.IsType<ChangeAutogrowthDialog>(Assert.Single(dialog.OwnedWindows));
        Assert.Equal("Change Autogrowth for Shop", autogrowthDialog.Title);

        Find<RadioButton>(autogrowthDialog, "AutogrowthInPercent").IsChecked = true;
        Find<NumericUpDown>(autogrowthDialog, "AutogrowthPercentValue").Value = 15;
        Find<RadioButton>(autogrowthDialog, "AutogrowthLimited").IsChecked = true;
        Find<NumericUpDown>(autogrowthDialog, "AutogrowthLimitedValue").Value = 512;
        await IdleAsync();

        Click(Find<Button>(autogrowthDialog, "AutogrowthOk"));
        await IdleAsync();

        var autogrowthTexts = dialog.GetVisualDescendants()
            .OfType<TextBlock>()
            .Where(text => text.Name == "FileAutogrowth")
            .ToArray();
        Assert.Equal("By 15 percent, Limited to 512 MB", autogrowthTexts[0].Text);

        // Disable autogrowth on the log file.
        Click(browseButtons[1]);
        await IdleAsync();

        var logDialog = Assert.IsType<ChangeAutogrowthDialog>(Assert.Single(dialog.OwnedWindows));
        Find<CheckBox>(logDialog, "AutogrowthEnable").IsChecked = false;
        await IdleAsync();
        Click(Find<Button>(logDialog, "AutogrowthOk"));
        await IdleAsync();

        Assert.Equal("None", autogrowthTexts[1].Text);

        // Script carries both autogrowth choices into CREATE DATABASE.
        Click(Find<SplitButton>(dialog, "TaskScript"));
        await IdleAsync();

        var queryView = harness.Window.GetVisualDescendants().OfType<QueryDocumentView>().Single();
        Assert.Contains("MAXSIZE = 512MB, FILEGROWTH = 15%", queryView.Editor.Text, StringComparison.Ordinal);
        Assert.Contains("MAXSIZE = 2GB, FILEGROWTH = 0", queryView.Editor.Text, StringComparison.Ordinal);

        dialog.Close();
    }

    [AvaloniaFact]
    public async Task DLG005_9_OptionsCollationAndRecoveryModelReflectInScript()
    {
        using var harness = new MainWindowHarness();
        var dialog = await harness.OpenDialogAsync();

        Find<TextBox>(dialog, "NewDatabaseName").Text = "Sales";
        await IdleAsync();

        // Switch to Options page (index 1).
        var pageList = Find<ListBox>(dialog, "TaskPages");
        pageList.SelectedIndex = 1;
        await IdleAsync();

        var optionsPage = Find<DatabasePropertiesOptionsPage>(dialog, "DatabasePropertiesOptionsPage");
        Assert.True(optionsPage.Model.IsLoaded);
        Assert.Equal(NewDatabaseModel.DefaultCollationToken, optionsPage.Model.Collation);
        Assert.Equal(DatabasePropertiesOptionsModel.RecoveryFull, optionsPage.Model.RecoveryModel);
        Assert.Equal(160, optionsPage.Model.CompatibilityLevel);
        Assert.Equal(DatabasePropertiesOptionsModel.ContainmentNone, optionsPage.Model.ContainmentType);

        var collationCombo = Find<ComboBox>(dialog, "DatabaseOptionsCollation");
        var recoveryCombo = Find<ComboBox>(dialog, "DatabaseOptionsRecoveryModel");
        collationCombo.SelectedItem = "Latin1_General_100_CI_AS";
        recoveryCombo.SelectedValue = DatabasePropertiesOptionsModel.RecoverySimple;
        await IdleAsync();

        // New Database should not show the existing-database exclusive-access collation warning.
        Assert.False(Find<Border>(dialog, "DatabaseOptionsCollationWarning").IsVisible);

        Click(Find<SplitButton>(dialog, "TaskScript"));
        await IdleAsync();

        var queryView = harness.Window.GetVisualDescendants().OfType<QueryDocumentView>().Single();
        var sql = queryView.Editor.Text;
        Assert.Contains("CREATE DATABASE [Sales]", sql, StringComparison.Ordinal);
        Assert.Contains("COLLATE Latin1_General_100_CI_AS;", sql, StringComparison.Ordinal);
        Assert.Contains("ALTER DATABASE [Sales] SET RECOVERY SIMPLE", sql, StringComparison.Ordinal);
        Assert.DoesNotContain("ALTER DATABASE [Sales] COLLATE", sql, StringComparison.Ordinal);

        dialog.Close();
    }

    [AvaloniaFact]
    public async Task DLG005_FilegroupsPageAndNewFilegroupDropdownSyncAndScript()
    {
        using var harness = new MainWindowHarness();
        var dialog = await harness.OpenDialogAsync();

        Find<TextBox>(dialog, "NewDatabaseName").Text = "Sales";
        await IdleAsync();

        // Switch to Filegroups page (index 2) and add ARCHIVE.
        var pageList = Find<ListBox>(dialog, "TaskPages");
        pageList.SelectedIndex = 2;
        await IdleAsync();

        var fgPage = Find<DatabasePropertiesFilegroupsPage>(dialog, "DatabasePropertiesFilegroupsPage");
        Assert.Single(fgPage.Model.RowsFilegroups);
        Assert.Equal("PRIMARY", fgPage.Model.RowsFilegroups[0].Name);
        Assert.Equal(1, fgPage.Model.RowsFilegroups[0].FileCount);

        Click(Find<Button>(dialog, "DatabasePropertiesAddFilegroup"));
        await IdleAsync();
        fgPage.Model.RowsFilegroups[1].Name = "ARCHIVE";
        await IdleAsync();

        // Switch back to General (index 0), add a file, and assign it to ARCHIVE.
        pageList.SelectedIndex = 0;
        await IdleAsync();

        var generalPage = Find<NewDatabaseGeneralPage>(dialog, "NewDatabaseGeneralPage");
        Click(Find<Button>(dialog, "NewDatabaseAddFile"));
        await IdleAsync();
        generalPage.Model.Files[2].LogicalName = "Sales_Archive";
        generalPage.Model.Files[2].Filegroup = "ARCHIVE";
        await IdleAsync();

        Assert.Equal(1, fgPage.Model.RowsFilegroups[0].FileCount);
        Assert.Equal(1, fgPage.Model.RowsFilegroups[1].FileCount);

        // Trigger <new filegroup> from the Filegroup dropdown on row 2.
        // The initial primary data row (index 0) must remain locked to PRIMARY.
        var filegroupCombos = FileRowControls<ComboBox>(dialog, "Filegroup");
        Assert.False(filegroupCombos[0].IsEnabled);
        var primaryChoice = Assert.IsType<NewDatabaseGeneralPage.FilegroupDropdownItem>(filegroupCombos[0].SelectedItem);
        Assert.Equal("PRIMARY", primaryChoice.FilegroupName);
        Assert.True(filegroupCombos[2].IsEnabled);

        var createChoice = Assert.IsAssignableFrom<IEnumerable<NewDatabaseGeneralPage.FilegroupDropdownItem>>(filegroupCombos[2].ItemsSource)
            .Single(item => item.IsCreateAction);
        filegroupCombos[2].SelectedItem = createChoice;
        await IdleAsync();

        var newFgDialog = Assert.IsType<NewFilegroupDialog>(Assert.Single(dialog.OwnedWindows));
        Find<TextBox>(newFgDialog, "NewFilegroupName").Text = "REPORTS";
        await IdleAsync();
        Click(Find<Button>(newFgDialog, "NewFilegroupOk"));
        await IdleAsync();

        Assert.Equal("REPORTS", generalPage.Model.Files[2].Filegroup);
        Assert.Contains(fgPage.Model.RowsFilegroups, fg => fg.Name == "REPORTS" && fg.FileCount == 1);

        // Renaming REPORTS -> HISTORY on Filegroups preserves the file assignment and count.
        pageList.SelectedIndex = 2;
        await IdleAsync();
        var reportsRow = fgPage.Model.RowsFilegroups.Single(fg => fg.Name == "REPORTS");
        reportsRow.Name = "HISTORY";
        await IdleAsync();

        Assert.Equal("HISTORY", generalPage.Model.Files[2].Filegroup);
        Assert.Equal(1, reportsRow.FileCount);
        Assert.Equal(1, fgPage.Model.RowsFilegroups[0].FileCount);

        Click(Find<SplitButton>(dialog, "TaskScript"));
        await IdleAsync();

        var queryView = harness.Window.GetVisualDescendants().OfType<QueryDocumentView>().Single();
        var sql = queryView.Editor.Text;
        Assert.Contains(" ON  PRIMARY", sql, StringComparison.Ordinal);
        Assert.Contains(", FILEGROUP [HISTORY]", sql, StringComparison.Ordinal);
        Assert.DoesNotContain("ADD FILEGROUP [HISTORY]", sql, StringComparison.Ordinal);
        Assert.Contains("ALTER DATABASE [Sales] ADD FILEGROUP [ARCHIVE];", sql, StringComparison.Ordinal);

        dialog.Close();
    }

    [AvaloniaFact]
    public async Task DLG005_FilegroupsBlankRenameThenAddPreservesAssignedFileInScript()
    {
        using var harness = new MainWindowHarness();
        var dialog = await harness.OpenDialogAsync();

        Find<TextBox>(dialog, "NewDatabaseName").Text = "Sales";
        await IdleAsync();

        // Create ARCHIVE on Filegroups.
        var pageList = Find<ListBox>(dialog, "TaskPages");
        pageList.SelectedIndex = 2;
        await IdleAsync();

        var fgPage = Find<DatabasePropertiesFilegroupsPage>(dialog, "DatabasePropertiesFilegroupsPage");
        Click(Find<Button>(dialog, "DatabasePropertiesAddFilegroup"));
        await IdleAsync();
        var archiveRow = fgPage.Model.RowsFilegroups.Last();
        archiveRow.Name = "ARCHIVE";
        await IdleAsync();

        // Switch to General and assign an extra data file to ARCHIVE.
        pageList.SelectedIndex = 0;
        await IdleAsync();
        var generalPage = Find<NewDatabaseGeneralPage>(dialog, "NewDatabaseGeneralPage");
        Click(Find<Button>(dialog, "NewDatabaseAddFile"));
        await IdleAsync();
        generalPage.Model.Files[2].LogicalName = "Sales_Archive";
        generalPage.Model.Files[2].Filegroup = "ARCHIVE";
        await IdleAsync();

        // Back on Filegroups: clear ARCHIVE's name, add another filegroup, then rename original to HISTORY.
        pageList.SelectedIndex = 2;
        await IdleAsync();
        archiveRow.Name = string.Empty;
        await IdleAsync();

        Click(Find<Button>(dialog, "DatabasePropertiesAddFilegroup"));
        await IdleAsync();
        var extraRow = fgPage.Model.RowsFilegroups.Last();
        extraRow.Name = "EXTRA";
        await IdleAsync();

        Assert.Equal("ARCHIVE", generalPage.Model.Files[2].Filegroup);

        archiveRow.Name = "HISTORY";
        await IdleAsync();

        Assert.Equal("HISTORY", generalPage.Model.Files[2].Filegroup);
        Assert.Equal(1, archiveRow.FileCount);

        Click(Find<SplitButton>(dialog, "TaskScript"));
        await IdleAsync();

        var queryView = harness.Window.GetVisualDescendants().OfType<QueryDocumentView>().Single();
        var sql = queryView.Editor.Text;
        Assert.Contains(", FILEGROUP [HISTORY]", sql, StringComparison.Ordinal);
        Assert.Contains("NAME = N'Sales_Archive'", sql, StringComparison.Ordinal);
        Assert.DoesNotContain("ADD FILEGROUP [HISTORY]", sql, StringComparison.Ordinal);
        Assert.Contains("ALTER DATABASE [Sales] ADD FILEGROUP [EXTRA];", sql, StringComparison.Ordinal);

        dialog.Close();
    }

    [AvaloniaFact]
    public async Task DLG005_FilegroupConflictBlocksScriptAndCreateAfterCollationChange()
    {
        using var harness = new MainWindowHarness();
        var dialog = await harness.OpenDialogAsync();
        Find<TextBox>(dialog, "NewDatabaseName").Text = "Sales";
        var pages = Find<ListBox>(dialog, "TaskPages");
        pages.SelectedIndex = 1;
        await IdleAsync();
        var options = Find<DatabasePropertiesOptionsPage>(dialog, "DatabasePropertiesOptionsPage").Model;
        options.Collation = "Latin1_General_100_CI_AI";
        pages.SelectedIndex = 2;
        await IdleAsync();

        var filegroups = Find<DatabasePropertiesFilegroupsPage>(dialog, "DatabasePropertiesFilegroupsPage").Model;
        filegroups.AddFilegroup("Data");
        filegroups.AddFilegroup("Dáta");
        await IdleAsync();

        Click(Find<SplitButton>(dialog, "TaskScript"));
        await IdleAsync();
        Assert.Empty(harness.Window.GetVisualDescendants().OfType<QueryDocumentView>());
        Assert.Equal("Dáta", filegroups.SelectedRow?.Name);
        Click(Find<Button>(dialog, "TaskOK"));
        await IdleAsync();
        Assert.Empty(harness.Session.ExecutedBatches);
        Assert.True(dialog.IsVisible);

        options.Collation = "Latin1_General_100_CS_AS";
        Click(Find<Button>(dialog, "TaskOK"));
        await IdleAsync();
        Assert.Contains(harness.Session.ExecutedBatches, batch => batch.Contains("ADD FILEGROUP [Dáta]", StringComparison.Ordinal));
        Assert.False(dialog.IsVisible);
    }

    [AvaloniaFact]
    public async Task DLG005_ReadOnlyOwnerValidationBlocksScriptAndCreateForLimitedLogin()
    {
        using var harness = new MainWindowHarness();
        harness.Session.CanSetReadOnlyAfterOwnerChange = false;
        var dialog = await harness.OpenDialogAsync();
        Find<TextBox>(dialog, "NewDatabaseName").Text = "Sales";
        Find<TextBox>(dialog, "NewDatabaseOwner").Text = "app_owner";
        var pages = Find<ListBox>(dialog, "TaskPages");
        pages.SelectedIndex = 1;
        await IdleAsync();
        var options = Find<DatabasePropertiesOptionsPage>(dialog, "DatabasePropertiesOptionsPage").Model;
        options.SetValue(DatabaseOptionIds.DatabaseReadOnly, "True");

        Click(Find<SplitButton>(dialog, "TaskScript"));
        await IdleAsync();
        Assert.Empty(harness.Window.GetVisualDescendants().OfType<QueryDocumentView>());
        Assert.Equal(0, pages.SelectedIndex);
        Click(Find<Button>(dialog, "TaskOK"));
        await IdleAsync();
        Assert.Empty(harness.Session.ExecutedBatches);
        Assert.True(dialog.IsVisible);

        options.SetValue(DatabaseOptionIds.DatabaseReadOnly, "False");
        Click(Find<Button>(dialog, "TaskOK"));
        await IdleAsync();
        Assert.Contains("ALTER AUTHORIZATION ON DATABASE::[Sales] TO [app_owner];", harness.Session.ExecutedBatches);
        Assert.False(dialog.IsVisible);
    }

    [AvaloniaFact]
    public async Task DLG005_FilegroupsDuplicateRenameThenRemoveConflictingRowSyncsScript()
    {
        using var harness = new MainWindowHarness();
        var dialog = await harness.OpenDialogAsync();

        Find<TextBox>(dialog, "NewDatabaseName").Text = "Sales";
        await IdleAsync();

        // Add ARCHIVE and HISTORY on Filegroups page.
        var pageList = Find<ListBox>(dialog, "TaskPages");
        pageList.SelectedIndex = 2;
        await IdleAsync();

        var fgPage = Find<DatabasePropertiesFilegroupsPage>(dialog, "DatabasePropertiesFilegroupsPage");
        Click(Find<Button>(dialog, "DatabasePropertiesAddFilegroup"));
        await IdleAsync();
        var archiveRow = fgPage.Model.RowsFilegroups.Last();
        archiveRow.Name = "ARCHIVE";
        await IdleAsync();

        Click(Find<Button>(dialog, "DatabasePropertiesAddFilegroup"));
        await IdleAsync();
        var historyRow = fgPage.Model.RowsFilegroups.Last();
        historyRow.Name = "HISTORY";
        await IdleAsync();

        // Switch to General and assign an added data file to ARCHIVE.
        pageList.SelectedIndex = 0;
        await IdleAsync();
        var generalPage = Find<NewDatabaseGeneralPage>(dialog, "NewDatabaseGeneralPage");
        Click(Find<Button>(dialog, "NewDatabaseAddFile"));
        await IdleAsync();
        generalPage.Model.Files[2].LogicalName = "Sales_Archive";
        generalPage.Model.Files[2].Filegroup = "ARCHIVE";
        await IdleAsync();

        // Back on Filegroups: rename ARCHIVE to HISTORY, then remove the original HISTORY row.
        pageList.SelectedIndex = 2;
        await IdleAsync();
        archiveRow.Name = "HISTORY";
        await IdleAsync();

        fgPage.Model.SelectedRow = historyRow;
        await IdleAsync();
        Click(Find<Button>(dialog, "DatabasePropertiesRemoveFilegroup"));
        await IdleAsync();

        Assert.Null(fgPage.Model.Validate());
        Assert.Equal("HISTORY", generalPage.Model.Files[2].Filegroup);
        Assert.Equal(1, archiveRow.FileCount);

        Click(Find<SplitButton>(dialog, "TaskScript"));
        await IdleAsync();

        var queryView = harness.Window.GetVisualDescendants().OfType<QueryDocumentView>().Single();
        var sql = queryView.Editor.Text;
        Assert.Contains(", FILEGROUP [HISTORY]", sql, StringComparison.Ordinal);
        Assert.Contains("NAME = N'Sales_Archive'", sql, StringComparison.Ordinal);
        Assert.DoesNotContain("ARCHIVE", sql, StringComparison.Ordinal);
        Assert.DoesNotContain("ADD FILEGROUP [HISTORY]", sql, StringComparison.Ordinal);

        dialog.Close();
    }

    [AvaloniaFact]
    public async Task DLG005_FilegroupsSwapNamesViaBlankPreservesBothFileAssignmentsInScript()
    {
        using var harness = new MainWindowHarness();
        var dialog = await harness.OpenDialogAsync();

        Find<TextBox>(dialog, "NewDatabaseName").Text = "Sales";
        await IdleAsync();

        // Add ARCHIVE and HISTORY on Filegroups page.
        var pageList = Find<ListBox>(dialog, "TaskPages");
        pageList.SelectedIndex = 2;
        await IdleAsync();

        var fgPage = Find<DatabasePropertiesFilegroupsPage>(dialog, "DatabasePropertiesFilegroupsPage");
        Click(Find<Button>(dialog, "DatabasePropertiesAddFilegroup"));
        await IdleAsync();
        var archiveRow = fgPage.Model.RowsFilegroups.Last();
        archiveRow.Name = "ARCHIVE";
        await IdleAsync();

        Click(Find<Button>(dialog, "DatabasePropertiesAddFilegroup"));
        await IdleAsync();
        var historyRow = fgPage.Model.RowsFilegroups.Last();
        historyRow.Name = "HISTORY";
        await IdleAsync();

        // Switch to General and assign one secondary data file to each filegroup.
        pageList.SelectedIndex = 0;
        await IdleAsync();
        var generalPage = Find<NewDatabaseGeneralPage>(dialog, "NewDatabaseGeneralPage");
        Click(Find<Button>(dialog, "NewDatabaseAddFile"));
        await IdleAsync();
        generalPage.Model.Files[2].LogicalName = "Sales_Archive";
        generalPage.Model.Files[2].Filegroup = "ARCHIVE";
        await IdleAsync();

        Click(Find<Button>(dialog, "NewDatabaseAddFile"));
        await IdleAsync();
        generalPage.Model.Files[3].LogicalName = "Sales_History";
        generalPage.Model.Files[3].Filegroup = "HISTORY";
        await IdleAsync();

        // Swap names through an empty intermediate state: ARCHIVE -> "", HISTORY -> ARCHIVE, "" -> HISTORY.
        pageList.SelectedIndex = 2;
        await IdleAsync();
        archiveRow.Name = string.Empty;
        await IdleAsync();
        historyRow.Name = "ARCHIVE";
        await IdleAsync();
        archiveRow.Name = "HISTORY";
        await IdleAsync();

        Assert.Null(fgPage.Model.Validate());
        Assert.Equal("HISTORY", generalPage.Model.Files[2].Filegroup);
        Assert.Equal("ARCHIVE", generalPage.Model.Files[3].Filegroup);
        Assert.Equal(1, archiveRow.FileCount);
        Assert.Equal(1, historyRow.FileCount);

        Click(Find<SplitButton>(dialog, "TaskScript"));
        await IdleAsync();

        var queryView = harness.Window.GetVisualDescendants().OfType<QueryDocumentView>().Single();
        var sql = queryView.Editor.Text;
        var historySectionIndex = sql.IndexOf(", FILEGROUP [HISTORY]", StringComparison.Ordinal);
        var archiveSectionIndex = sql.IndexOf(", FILEGROUP [ARCHIVE]", StringComparison.Ordinal);
        var logSectionIndex = sql.IndexOf(" LOG ON", StringComparison.Ordinal);
        Assert.True(historySectionIndex >= 0);
        Assert.True(archiveSectionIndex >= 0);
        Assert.True(logSectionIndex > historySectionIndex && logSectionIndex > archiveSectionIndex);

        var archiveFileIndex = sql.IndexOf("NAME = N'Sales_Archive'", StringComparison.Ordinal);
        var historyFileIndex = sql.IndexOf("NAME = N'Sales_History'", StringComparison.Ordinal);
        Assert.True(archiveFileIndex > historySectionIndex && archiveFileIndex < archiveSectionIndex);
        Assert.True(historyFileIndex > archiveSectionIndex && historyFileIndex < logSectionIndex);

        Assert.DoesNotContain("ADD FILEGROUP [ARCHIVE]", sql, StringComparison.Ordinal);
        Assert.DoesNotContain("ADD FILEGROUP [HISTORY]", sql, StringComparison.Ordinal);

        dialog.Close();
    }

    [AvaloniaFact]
    public async Task DLG005_FilegroupNamedSameAsNewFilegroupActionAssignsFileWithoutOpeningDialog()
    {
        using var harness = new MainWindowHarness();
        var dialog = await harness.OpenDialogAsync();

        Find<TextBox>(dialog, "NewDatabaseName").Text = "Sales";
        var pageList = Find<ListBox>(dialog, "TaskPages");

        // Create a real filegroup named "<new filegroup>" on the Filegroups page.
        pageList.SelectedIndex = 2;
        await IdleAsync();
        var fgPage = Find<DatabasePropertiesFilegroupsPage>(dialog, "DatabasePropertiesFilegroupsPage");
        Click(Find<Button>(dialog, "DatabasePropertiesAddFilegroup"));
        await IdleAsync();
        var literalRow = fgPage.Model.RowsFilegroups.Last();
        literalRow.Name = "<new filegroup>";
        await IdleAsync();

        // Back on General: add a data file and select the real "<new filegroup>" item from the drop-down.
        pageList.SelectedIndex = 0;
        await IdleAsync();
        Click(Find<Button>(dialog, "NewDatabaseAddFile"));
        await IdleAsync();
        var generalPage = Find<NewDatabaseGeneralPage>(dialog, "NewDatabaseGeneralPage");
        generalPage.Model.Files[2].LogicalName = "Sales_LiteralFg";
        await IdleAsync();

        var filegroupCombos = FileRowControls<ComboBox>(dialog, "Filegroup");
        var items = Assert.IsAssignableFrom<IEnumerable<NewDatabaseGeneralPage.FilegroupDropdownItem>>(filegroupCombos[2].ItemsSource).ToList();

        var realGroupItem = Assert.Single(items, item => !item.IsCreateAction && item.FilegroupName == "<new filegroup>");
        var createActionItem = Assert.Single(items, item => item.IsCreateAction && item.DisplayText == "<new filegroup>");
        Assert.NotEqual(realGroupItem, createActionItem);

        filegroupCombos[2].SelectedItem = realGroupItem;
        await IdleAsync();

        // Selecting the real filegroup must NOT open NewFilegroupDialog and must assign the file to it.
        Assert.Empty(dialog.OwnedWindows);
        Assert.Equal("<new filegroup>", generalPage.Model.Files[2].Filegroup);
        Assert.Equal(1, literalRow.FileCount);

        Click(Find<SplitButton>(dialog, "TaskScript"));
        await IdleAsync();

        var queryView = harness.Window.GetVisualDescendants().OfType<QueryDocumentView>().Single();
        Assert.Contains(", FILEGROUP [<new filegroup>]", queryView.Editor.Text, StringComparison.Ordinal);
        Assert.Contains("NAME = N'Sales_LiteralFg'", queryView.Editor.Text, StringComparison.Ordinal);
        Assert.DoesNotContain("ADD FILEGROUP [<new filegroup>]", queryView.Editor.Text, StringComparison.Ordinal);

        dialog.Close();
    }

    [AvaloniaFact]
    public async Task DLG005_ChangeAutogrowthAndGeneralValidationRejectMaxSizeSmallerThanInitialSize()
    {
        using var harness = new MainWindowHarness();
        var dialog = await harness.OpenDialogAsync();

        Find<TextBox>(dialog, "NewDatabaseName").Text = "Sales";
        var generalPage = Find<NewDatabaseGeneralPage>(dialog, "NewDatabaseGeneralPage");
        Assert.Equal(16, generalPage.Model.Files[0].InitialSizeMb);

        // Open Change Autogrowth on the 16 MB primary file and try Limited to 1 MB.
        var browseButtons = dialog.GetVisualDescendants()
            .OfType<Button>()
            .Where(button => button.Name == "FileAutogrowthBrowse")
            .ToArray();
        Click(browseButtons[0]);
        await IdleAsync();

        var autogrowthDialog = Assert.IsType<ChangeAutogrowthDialog>(Assert.Single(dialog.OwnedWindows));
        Find<RadioButton>(autogrowthDialog, "AutogrowthInPercent").IsChecked = true;
        Find<NumericUpDown>(autogrowthDialog, "AutogrowthPercentValue").Value = 10;
        Find<RadioButton>(autogrowthDialog, "AutogrowthLimited").IsChecked = true;
        Find<NumericUpDown>(autogrowthDialog, "AutogrowthLimitedValue").Value = 1;
        await IdleAsync();

        // OK must reject Limited 1 MB < Initial 16 MB and keep Change Autogrowth open with validation text.
        Click(Find<Button>(autogrowthDialog, "AutogrowthOk"));
        await IdleAsync();
        Assert.Single(dialog.OwnedWindows);
        var validationText = Find<TextBlock>(autogrowthDialog, "AutogrowthValidation");
        Assert.True(validationText.IsVisible);
        Assert.Contains("16", validationText.Text, StringComparison.Ordinal);

        // Raising Limited to 16 MB allows Change Autogrowth to accept.
        Find<NumericUpDown>(autogrowthDialog, "AutogrowthLimitedValue").Value = 16;
        await IdleAsync();
        Click(Find<Button>(autogrowthDialog, "AutogrowthOk"));
        await IdleAsync();
        Assert.Empty(dialog.OwnedWindows);
        Assert.Equal(16, generalPage.Model.Files[0].Autogrowth.MaxSizeMb);

        // Increasing Initial Size to 32 MB after setting MaxSize = 16 MB must block both Script and OK.
        generalPage.Model.Files[0].InitialSizeMb = 32;
        await IdleAsync();

        Click(Find<SplitButton>(dialog, "TaskScript"));
        await IdleAsync();
        Assert.Empty(harness.Window.GetVisualDescendants().OfType<QueryDocumentView>());
        Assert.False(string.IsNullOrWhiteSpace(Find<TextBlock>(dialog, "TaskValidation").Text));

        Click(Find<Button>(dialog, "TaskOK"));
        await IdleAsync();
        Assert.Empty(harness.Session.ExecutedBatches);
        Assert.True(dialog.IsVisible);

        // Lowering Initial Size back to 16 MB allows Script to succeed with valid SIZE <= MAXSIZE.
        generalPage.Model.Files[0].InitialSizeMb = 16;
        await IdleAsync();
        Click(Find<SplitButton>(dialog, "TaskScript"));
        await IdleAsync();

        var queryView = harness.Window.GetVisualDescendants().OfType<QueryDocumentView>().Single();
        Assert.Contains("SIZE = 16384KB , MAXSIZE = 16MB, FILEGROWTH = 10%", queryView.Editor.Text, StringComparison.Ordinal);

        dialog.Close();
    }

    [AvaloniaFact]
    public async Task DLG005_ChangeAutogrowthAndGeneralValidationRejectFixedGrowthExceedingMaxSizeAndAllowEquality()
    {
        var defaults8Mb = ServerDefaults with
        {
            PrimaryData = ServerDefaults.PrimaryData with { InitialSizeMb = 8 }
        };
        using var harness = new MainWindowHarness(defaults: defaults8Mb);
        var dialog = await harness.OpenDialogAsync();

        Find<TextBox>(dialog, "NewDatabaseName").Text = "Sales";
        var generalPage = Find<NewDatabaseGeneralPage>(dialog, "NewDatabaseGeneralPage");
        Assert.Equal(8, generalPage.Model.Files[0].InitialSizeMb);

        var browseButtons = dialog.GetVisualDescendants()
            .OfType<Button>()
            .Where(button => button.Name == "FileAutogrowthBrowse")
            .ToArray();
        Click(browseButtons[0]);
        await IdleAsync();

        var autogrowthDialog = Assert.IsType<ChangeAutogrowthDialog>(Assert.Single(dialog.OwnedWindows));
        Find<RadioButton>(autogrowthDialog, "AutogrowthInMegabytes").IsChecked = true;
        Find<NumericUpDown>(autogrowthDialog, "AutogrowthMegabytesValue").Value = 64;
        Find<RadioButton>(autogrowthDialog, "AutogrowthLimited").IsChecked = true;
        Find<NumericUpDown>(autogrowthDialog, "AutogrowthLimitedValue").Value = 16;
        await IdleAsync();

        // OK must reject fixed 64 MB growth > 16 MB maximum (SQL Server error 5169).
        Click(Find<Button>(autogrowthDialog, "AutogrowthOk"));
        await IdleAsync();
        Assert.Single(dialog.OwnedWindows);
        var validationText = Find<TextBlock>(autogrowthDialog, "AutogrowthValidation");
        Assert.True(validationText.IsVisible);
        Assert.Contains("16", validationText.Text, StringComparison.Ordinal);

        // Equality boundary (16 MB growth == 16 MB maximum) must be accepted.
        Find<NumericUpDown>(autogrowthDialog, "AutogrowthMegabytesValue").Value = 16;
        await IdleAsync();
        Click(Find<Button>(autogrowthDialog, "AutogrowthOk"));
        await IdleAsync();
        Assert.Empty(dialog.OwnedWindows);
        Assert.Equal(16, generalPage.Model.Files[0].Autogrowth.GrowthValue);
        Assert.Equal(16, generalPage.Model.Files[0].Autogrowth.MaxSizeMb);

        Click(Find<SplitButton>(dialog, "TaskScript"));
        await IdleAsync();
        var queryView = harness.Window.GetVisualDescendants().OfType<QueryDocumentView>().Single();
        Assert.Contains("SIZE = 8192KB , MAXSIZE = 16MB, FILEGROWTH = 16384KB", queryView.Editor.Text, StringComparison.Ordinal);

        // Model/General validation must also block Script and OK if a row carries fixed growth > finite maxsize.
        generalPage.Model.Files[0].Autogrowth = new DatabaseFileAutogrowth(Enabled: true, IsPercent: false, GrowthValue: 64, MaxSizeMb: 16);
        await IdleAsync();

        Click(Find<SplitButton>(dialog, "TaskScript"));
        await IdleAsync();
        Assert.Single(harness.Window.GetVisualDescendants().OfType<QueryDocumentView>());
        Assert.False(string.IsNullOrWhiteSpace(Find<TextBlock>(dialog, "TaskValidation").Text));

        Click(Find<Button>(dialog, "TaskOK"));
        await IdleAsync();
        Assert.Empty(harness.Session.ExecutedBatches);
        Assert.True(dialog.IsVisible);

        dialog.Close();
    }

    [AvaloniaFact]
    public async Task DLG005_DisableAutogrowthPreservesConfiguredAndInheritedFiniteMaxSize()
    {
        var inheritedDisabledDefaults = ServerDefaults with
        {
            Log = ServerDefaults.Log with
            {
                Autogrowth = new DatabaseFileAutogrowth(Enabled: false, IsPercent: false, GrowthValue: 0, MaxSizeMb: 256)
            }
        };
        using var harness = new MainWindowHarness(defaults: inheritedDisabledDefaults);
        var dialog = await harness.OpenDialogAsync();

        Find<TextBox>(dialog, "NewDatabaseName").Text = "Sales";
        var generalPage = Find<NewDatabaseGeneralPage>(dialog, "NewDatabaseGeneralPage");

        var browseButtons = dialog.GetVisualDescendants()
            .OfType<Button>()
            .Where(button => button.Name == "FileAutogrowthBrowse")
            .ToArray();

        // 1. Set primary data file's maximum to 512 MB and confirm.
        Click(browseButtons[0]);
        await IdleAsync();
        var firstDialog = Assert.IsType<ChangeAutogrowthDialog>(Assert.Single(dialog.OwnedWindows));
        Find<RadioButton>(firstDialog, "AutogrowthLimited").IsChecked = true;
        Find<NumericUpDown>(firstDialog, "AutogrowthLimitedValue").Value = 512;
        await IdleAsync();
        Click(Find<Button>(firstDialog, "AutogrowthOk"));
        await IdleAsync();
        Assert.Equal(512, generalPage.Model.Files[0].Autogrowth.MaxSizeMb);

        // Reopen Change Autogrowth, clear Enable Autogrowth, and confirm again -> 512 MB limit must be preserved.
        Click(browseButtons[0]);
        await IdleAsync();
        var disableDialog = Assert.IsType<ChangeAutogrowthDialog>(Assert.Single(dialog.OwnedWindows));
        Assert.True(Find<RadioButton>(disableDialog, "AutogrowthLimited").IsChecked);
        Assert.Equal(512m, Find<NumericUpDown>(disableDialog, "AutogrowthLimitedValue").Value);
        Find<CheckBox>(disableDialog, "AutogrowthEnable").IsChecked = false;
        await IdleAsync();
        Click(Find<Button>(disableDialog, "AutogrowthOk"));
        await IdleAsync();

        Assert.False(generalPage.Model.Files[0].Autogrowth.Enabled);
        Assert.Equal(512, generalPage.Model.Files[0].Autogrowth.MaxSizeMb);

        // 2. Open and confirm the log file that inherited growth disabled with a finite 256 MB maximum.
        Click(browseButtons[1]);
        await IdleAsync();
        var inheritedDialog = Assert.IsType<ChangeAutogrowthDialog>(Assert.Single(dialog.OwnedWindows));
        Assert.False(Find<CheckBox>(inheritedDialog, "AutogrowthEnable").IsChecked);
        Assert.True(Find<RadioButton>(inheritedDialog, "AutogrowthLimited").IsChecked);
        Assert.Equal(256m, Find<NumericUpDown>(inheritedDialog, "AutogrowthLimitedValue").Value);
        Click(Find<Button>(inheritedDialog, "AutogrowthOk"));
        await IdleAsync();

        Assert.False(generalPage.Model.Files[1].Autogrowth.Enabled);
        Assert.Equal(256, generalPage.Model.Files[1].Autogrowth.MaxSizeMb);

        var autogrowthTexts = dialog.GetVisualDescendants()
            .OfType<TextBlock>()
            .Where(text => text.Name == "FileAutogrowth")
            .ToArray();
        Assert.Equal("None", autogrowthTexts[0].Text);
        Assert.Equal("None", autogrowthTexts[1].Text);

        // Script must preserve both finite MAXSIZE clauses alongside FILEGROWTH = 0.
        Click(Find<SplitButton>(dialog, "TaskScript"));
        await IdleAsync();
        var queryView = harness.Window.GetVisualDescendants().OfType<QueryDocumentView>().Single();
        var sql = queryView.Editor.Text;
        Assert.Contains("MAXSIZE = 512MB, FILEGROWTH = 0", sql, StringComparison.Ordinal);
        Assert.Contains("MAXSIZE = 256MB, FILEGROWTH = 0", sql, StringComparison.Ordinal);

        dialog.Close();
    }

    [AvaloniaFact]
    public async Task DLG005_EmptyFilegroupPropertyChangesBlockedUntilFileAssigned()
    {
        using var harness = new MainWindowHarness();
        var dialog = await harness.OpenDialogAsync();

        Find<TextBox>(dialog, "NewDatabaseName").Text = "Sales";
        var pageList = Find<ListBox>(dialog, "TaskPages");

        // Add EMPTY_ARCHIVE on Filegroups with ordinary defaults -> Script succeeds.
        pageList.SelectedIndex = 2;
        await IdleAsync();
        var fgPage = Find<DatabasePropertiesFilegroupsPage>(dialog, "DatabasePropertiesFilegroupsPage");
        Click(Find<Button>(dialog, "DatabasePropertiesAddFilegroup"));
        await IdleAsync();
        var emptyArchive = fgPage.Model.RowsFilegroups.Last();
        emptyArchive.Name = "EMPTY_ARCHIVE";
        await IdleAsync();

        Click(Find<SplitButton>(dialog, "TaskScript"));
        await IdleAsync();
        var initialQuery = harness.Window.GetVisualDescendants().OfType<QueryDocumentView>().Single();
        Assert.Contains("ALTER DATABASE [Sales] ADD FILEGROUP [EMPTY_ARCHIVE];", initialQuery.Editor.Text, StringComparison.Ordinal);

        // Mark EMPTY_ARCHIVE Read-Only with zero files -> both Script and OK are blocked by validation.
        emptyArchive.IsReadOnly = true;
        await IdleAsync();

        Click(Find<SplitButton>(dialog, "TaskScript"));
        await IdleAsync();
        Assert.Single(harness.Window.GetVisualDescendants().OfType<QueryDocumentView>());
        Assert.False(string.IsNullOrWhiteSpace(Find<TextBlock>(dialog, "TaskValidation").Text));

        Click(Find<Button>(dialog, "TaskOK"));
        await IdleAsync();
        Assert.Empty(harness.Session.ExecutedBatches);
        Assert.True(dialog.IsVisible);

        // Assign a data file to EMPTY_ARCHIVE -> Script succeeds and emits inline FILEGROUP + READ_ONLY.
        pageList.SelectedIndex = 0;
        await IdleAsync();
        Click(Find<Button>(dialog, "NewDatabaseAddFile"));
        await IdleAsync();
        var generalPage = Find<NewDatabaseGeneralPage>(dialog, "NewDatabaseGeneralPage");
        generalPage.Model.Files[2].LogicalName = "Sales_Archive";
        generalPage.Model.Files[2].Filegroup = "EMPTY_ARCHIVE";
        await IdleAsync();

        Click(Find<SplitButton>(dialog, "TaskScript"));
        await IdleAsync();
        var updatedSql = harness.Window.GetVisualDescendants().OfType<QueryDocumentView>().Single().Editor.Text;
        Assert.Contains(", FILEGROUP [EMPTY_ARCHIVE]", updatedSql, StringComparison.Ordinal);
        Assert.Contains("ALTER DATABASE [Sales] MODIFY FILEGROUP [EMPTY_ARCHIVE] READ_ONLY;", updatedSql, StringComparison.Ordinal);

        dialog.Close();
    }

    [AvaloniaFact]
    public async Task DLG005_7_4_PartialCreateShowsWarningRefreshesExplorerAndClosesDialog()
    {
        using var harness = new MainWindowHarness(
            afterCreate: _ => throw new NewDatabasePartialCreateException(
                new InvalidOperationException("ALTER DATABASE failed for test option.")));
        var dialog = await harness.OpenDialogAsync();

        Find<TextBox>(dialog, "NewDatabaseName").Text = "ShopPartial";
        await IdleAsync();

        // Trigger a post-create ALTER DATABASE batch by changing Recovery model on Options.
        var pageList = Find<ListBox>(dialog, "TaskPages");
        pageList.SelectedIndex = 1;
        await IdleAsync();
        Find<ComboBox>(dialog, "DatabaseOptionsRecoveryModel").SelectedValue = DatabasePropertiesOptionsModel.RecoverySimple;
        await IdleAsync();

        Click(Find<Button>(dialog, "TaskOK"));
        await IdleAsync();

        // Error dialog reports that the database was created but some options failed.
        var errorBox = Assert.IsType<ErrorDialog>(Assert.Single(dialog.OwnedWindows));
        var errorTexts = errorBox.GetLogicalDescendants()
            .OfType<TextBlock>()
            .Select(tb => tb.Text ?? string.Empty)
            .ToArray();
        Assert.Contains(errorTexts, text => text.Contains("database was created", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(errorTexts, text => text.Contains("ALTER DATABASE failed", StringComparison.OrdinalIgnoreCase));

        // Dismissing the error dialog closes New Database; Object Explorer refreshed and selected ShopPartial.
        errorBox.Close();
        await IdleAsync();

        Assert.False(dialog.IsVisible);
        Assert.NotNull(harness.Window.Explorer.SelectedNode);
        Assert.Equal(ObjectExplorerFolderKind.Database, harness.Window.Explorer.SelectedNode!.FolderKind);
        Assert.Equal("ShopPartial", harness.Window.Explorer.SelectedNode.DatabaseName);
    }

    [AvaloniaFact]
    public async Task DLG005_7_4_PostCreateCancellationShowsWarningRefreshesExplorerAndClosesDialog()
    {
        var enteredPostCreate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var threwPartialCreate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var harness = new MainWindowHarness(
            afterCreateAsync: async (_, token) =>
            {
                enteredPostCreate.TrySetResult();
                try
                {
                    await Task.Delay(Timeout.Infinite, token);
                }
                catch (OperationCanceledException ex)
                {
                    threwPartialCreate.TrySetResult();
                    throw new NewDatabasePartialCreateException(ex);
                }
            });
        var dialog = await harness.OpenDialogAsync();

        Find<TextBox>(dialog, "NewDatabaseName").Text = "ShopStoppedPostCreate";
        await IdleAsync();

        Click(Find<Button>(dialog, "TaskOK"));
        await enteredPostCreate.Task.WaitAsync(TimeSpan.FromSeconds(5));
        await IdleAsync();

        // Stop action now while post-create batch is running after CREATE DATABASE already committed.
        Click(Find<Button>(dialog, "TaskStop"));
        await threwPartialCreate.Task.WaitAsync(TimeSpan.FromSeconds(5));
        await IdleAsync();

        // Partial-create error dialog appears, then closing it closes New Database and refreshes Object Explorer.
        var errorBox = Assert.IsType<ErrorDialog>(Assert.Single(dialog.OwnedWindows));
        var errorTexts = errorBox.GetLogicalDescendants()
            .OfType<TextBlock>()
            .Select(tb => tb.Text ?? string.Empty)
            .ToArray();
        Assert.Contains(errorTexts, text => text.Contains("database was created", StringComparison.OrdinalIgnoreCase));

        errorBox.Close();
        await IdleAsync();

        Assert.False(dialog.IsVisible);
        Assert.NotNull(harness.Window.Explorer.SelectedNode);
        Assert.Equal(ObjectExplorerFolderKind.Database, harness.Window.Explorer.SelectedNode!.FolderKind);
        Assert.Equal("ShopStoppedPostCreate", harness.Window.Explorer.SelectedNode.DatabaseName);
    }

    [AvaloniaFact]
    public async Task DLG005_7_8_PreCreateCancellationKeepsDialogOpenWithoutRefresh()
    {
        var enteredCreate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var cancelledCreate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var harness = new MainWindowHarness(
            beforeCreateAsync: async (_, token) =>
            {
                enteredCreate.TrySetResult();
                try
                {
                    await Task.Delay(Timeout.Infinite, token);
                }
                catch (OperationCanceledException)
                {
                    cancelledCreate.TrySetResult();
                    throw;
                }
            });
        var dialog = await harness.OpenDialogAsync();

        Find<TextBox>(dialog, "NewDatabaseName").Text = "ShopStoppedPreCreate";
        await IdleAsync();

        Click(Find<Button>(dialog, "TaskOK"));
        await enteredCreate.Task.WaitAsync(TimeSpan.FromSeconds(5));
        await IdleAsync();

        // Stop action now before CREATE DATABASE finishes keeps existing cancellation behavior.
        Click(Find<Button>(dialog, "TaskStop"));
        await cancelledCreate.Task.WaitAsync(TimeSpan.FromSeconds(5));
        await IdleAsync();

        Assert.Empty(dialog.OwnedWindows);
        Assert.True(dialog.IsVisible);
        Assert.True(Find<Button>(dialog, "TaskOK").IsEnabled);
        Assert.NotEqual("ShopStoppedPreCreate", harness.Window.Explorer.SelectedNode?.DatabaseName);
        dialog.Close();
    }

    [AvaloniaFact]
    public async Task DLG005_11_PathBrowseListsServerFoldersAndReturnsChosenFolderToRow()
    {
        using var harness = new MainWindowHarness();
        var dialog = await harness.OpenDialogAsync();
        var page = Find<NewDatabaseGeneralPage>(dialog, "NewDatabaseGeneralPage");
        var logRow = page.Model.Files[1];

        var picker = await OpenPickerAsync(dialog, rowIndex: 1);
        Assert.Equal("Locate Folder - srv01", picker.Title);
        // Every listing came from the dialog's SQL session, walking down to the row's current path.
        Assert.Equal(["/", "/var", "/var/opt", "/var/opt/mssql", "/var/opt/mssql/log"], harness.Session.ListedPaths);

        var tree = Find<TreeView>(picker, "ServerPathFolders");
        var selected = Assert.IsAssignableFrom<TreeViewItem>(tree.SelectedItem);
        Assert.Equal("log", selected.Header);
        Assert.True(selected.Bounds.Height > 0); // folder rows are themed and visible
        Assert.Equal("/var/opt/mssql/log", Find<TextBox>(picker, "ServerPathSelectedPath").Text);
        var mssql = Assert.IsAssignableFrom<TreeViewItem>(selected.Parent);
        Assert.Equal(["data", "log"], FolderNames(mssql)); // directories only, sorted

        tree.SelectedItem = mssql.Items.OfType<TreeViewItem>().Single(item => Equals(item.Header, "data"));
        await IdleAsync();
        Assert.Equal("/var/opt/mssql/data", Find<TextBox>(picker, "ServerPathSelectedPath").Text);
        var ok = Find<Button>(picker, "ServerPathOk");
        Assert.True(ok.IsEnabled);
        Click(ok);
        await IdleAsync();

        Assert.False(picker.IsVisible);
        Assert.Equal("/var/opt/mssql/data", logRow.Path);
        Assert.Equal("/var/opt/mssql/data", Find<TextBox>(RowControl(dialog, 1), "FilePath").Text);
        Assert.Equal("/var/opt/mssql/data", page.Model.Files[0].Path);
        page.Model.DatabaseName = "Shop";
        Assert.Contains("FILENAME = N'/var/opt/mssql/data/Shop_log.ldf'", page.Model.BuildScript(), StringComparison.Ordinal);
        dialog.Close();
    }

    [AvaloniaFact]
    public async Task DLG005_11_CancelKeepsTypedPathAndPathStaysEditable()
    {
        using var harness = new MainWindowHarness();
        var dialog = await harness.OpenDialogAsync();
        var page = Find<NewDatabaseGeneralPage>(dialog, "NewDatabaseGeneralPage");
        var pathBox = Find<TextBox>(RowControl(dialog, 0), "FilePath");
        Assert.False(pathBox.IsReadOnly);
        pathBox.Text = "/var/opt/mssql/data/";
        await IdleAsync();

        var picker = await OpenPickerAsync(dialog, rowIndex: 0);
        var tree = Find<TreeView>(picker, "ServerPathFolders");
        var data = Assert.IsAssignableFrom<TreeViewItem>(tree.SelectedItem);
        Assert.Equal("data", data.Header);
        Assert.Equal(["archive"], FolderNames(data));
        tree.SelectedItem = data.Items.OfType<TreeViewItem>().Single();
        await IdleAsync();
        Click(Find<Button>(picker, "ServerPathCancel"));
        await IdleAsync();

        Assert.False(picker.IsVisible);
        Assert.Equal("/var/opt/mssql/data/", page.Model.Files[0].Path);
        Assert.Equal("/var/opt/mssql/data/", pathBox.Text);
        dialog.Close();
    }

    [AvaloniaFact]
    public async Task DLG005_7_PickerWithoutBrowsePermissionSaysPathMustBeTyped()
    {
        using var harness = new MainWindowHarness();
        harness.Session.CanBrowse = false;
        var dialog = await harness.OpenDialogAsync();

        var picker = await OpenPickerAsync(dialog, rowIndex: 0);
        Assert.Equal("Cannot browse server folders", Find<TextBlock>(picker, "ServerPathStatus").Text);
        Assert.False(Find<Button>(picker, "ServerPathOk").IsEnabled);
        Click(Find<Button>(picker, "ServerPathCancel"));
        await IdleAsync();

        Assert.Equal("/var/opt/mssql/data", Find<NewDatabaseGeneralPage>(dialog, "NewDatabaseGeneralPage").Model.Files[0].Path);
        dialog.Close();
    }

    [AvaloniaFact]
    public async Task DLG005_4_FilePickerFiltersFilesAndReturnsWindowsPath()
    {
        var listed = new List<string>();
        var folders = new Dictionary<string, IReadOnlyList<ServerFileSystemEntry>>(StringComparer.Ordinal)
        {
            [@"D:\"] = [new("Backup", true)],
            [@"D:\Backup"] = [new("shop.BAK", false), new("notes.txt", false), new("old", true)]
        };
        var owner = new Window { Width = 800, Height = 600 };
        owner.Show();
        var picker = new ServerPathPicker(((DesktopApp)Application.Current!).Language, "win01", ServerPath.Parse(@"d:\backup")!,
            (path, _) =>
            {
                listed.Add(path);
                return Task.FromResult<IReadOnlyList<ServerFileSystemEntry>?>(folders.GetValueOrDefault(path, []));
            },
            [new ServerFileFilter("Backup Files (*.bak)", "*.bak")]);
        var result = picker.PickAsync(owner, CancellationToken.None);
        await IdleAsync();

        Assert.Equal("Locate File - win01", picker.Title);
        Assert.Equal([@"D:\", @"D:\Backup"], listed); // server names win over the typed case
        var files = Find<ListBox>(picker, "ServerPathFiles");
        Assert.Equal(["shop.BAK"], files.ItemsSource!.Cast<string>());
        Assert.False(Find<Button>(picker, "ServerPathOk").IsEnabled);

        Find<ComboBox>(picker, "ServerPathFileFilter").SelectedIndex = 1; // All Files
        await IdleAsync();
        Assert.Equal(["notes.txt", "shop.BAK"], files.ItemsSource!.Cast<string>());

        files.SelectedItem = "shop.BAK";
        await IdleAsync();
        Assert.Equal("shop.BAK", Find<TextBox>(picker, "ServerPathFileName").Text);
        Click(Find<Button>(picker, "ServerPathOk"));
        await IdleAsync();

        Assert.Equal(@"D:\Backup\shop.BAK", await result);
        owner.Close();
    }

    [AvaloniaFact]
    public async Task DLG005_FileTypeChoicesOmitDeferredFilestreamAndAcceptedSettingsMatchScript()
    {
        using var harness = new MainWindowHarness();
        var dialog = await harness.OpenDialogAsync();

        Find<TextBox>(dialog, "NewDatabaseName").Text = "Sales";
        await IdleAsync();

        var generalPage = Find<NewDatabaseGeneralPage>(dialog, "NewDatabaseGeneralPage");
        Click(Find<Button>(dialog, "NewDatabaseAddFile"));
        await IdleAsync();

        var addedRow = generalPage.Model.Files[2];
        addedRow.LogicalName = "Sales_Extra";
        await IdleAsync();

        var addedRowControl = RowControl(dialog, 2);
        var fileTypeCombo = Find<ComboBox>(addedRowControl, "FileType");
        var availableTypes = fileTypeCombo.ItemsSource!.Cast<DatabaseFileType>().ToArray();
        Assert.Equal([DatabaseFileType.Data, DatabaseFileType.Log], availableTypes);
        Assert.DoesNotContain(DatabaseFileType.FilestreamData, availableTypes);

        // Switching to Log disables Filegroup (Not Applicable) while preserving Autogrowth editing and scripting MAXSIZE + FILEGROWTH.
        fileTypeCombo.SelectedItem = DatabaseFileType.Log;
        await IdleAsync();
        var filegroupCombo = Find<ComboBox>(addedRowControl, "Filegroup");
        Assert.False(filegroupCombo.IsEnabled);
        var autogrowthBrowse = Find<Button>(addedRowControl, "FileAutogrowthBrowse");
        Assert.True(autogrowthBrowse.IsEnabled);

        Click(autogrowthBrowse);
        await IdleAsync();
        var autogrowthDialog = Assert.IsType<ChangeAutogrowthDialog>(Assert.Single(dialog.OwnedWindows));
        Find<RadioButton>(autogrowthDialog, "AutogrowthInPercent").IsChecked = true;
        Find<NumericUpDown>(autogrowthDialog, "AutogrowthPercentValue").Value = 15;
        Find<RadioButton>(autogrowthDialog, "AutogrowthLimited").IsChecked = true;
        Find<NumericUpDown>(autogrowthDialog, "AutogrowthLimitedValue").Value = 256;
        await IdleAsync();
        Click(Find<Button>(autogrowthDialog, "AutogrowthOk"));
        await IdleAsync();

        Assert.Equal("By 15 percent, Limited to 256 MB", Find<TextBlock>(addedRowControl, "FileAutogrowth").Text);

        Click(Find<SplitButton>(dialog, "TaskScript"));
        await IdleAsync();

        var queryView = harness.Window.GetVisualDescendants().OfType<QueryDocumentView>().Single();
        var sql = queryView.Editor.Text;
        Assert.Contains("LOG ON", sql, StringComparison.Ordinal);
        Assert.Contains(
            "NAME = N'Sales_Extra', FILENAME = N'/var/opt/mssql/log/Sales_Extra.ldf' , SIZE = 16384KB , MAXSIZE = 256MB, FILEGROWTH = 15%",
            sql,
            StringComparison.Ordinal);

        // Even if FilestreamData is forced on the model directly, row editors disable and validation blocks Script/OK.
        addedRow.FileType = DatabaseFileType.FilestreamData;
        await IdleAsync();
        Assert.False(filegroupCombo.IsEnabled);
        Assert.False(Find<NumericUpDown>(addedRowControl, "FileInitialSize").IsEnabled);
        Assert.False(autogrowthBrowse.IsEnabled);
        Assert.Contains("FILESTREAM", generalPage.Validate() ?? string.Empty, StringComparison.OrdinalIgnoreCase);

        dialog.Close();
    }

    [AvaloniaFact]
    public async Task DLG005_ChangeAutogrowthAndGeneralValidationEnforceLogFileSizeLimitAtAndAbove2Tb()
    {
        using var harness = new MainWindowHarness();
        var dialog = await harness.OpenDialogAsync();

        Find<TextBox>(dialog, "NewDatabaseName").Text = "Sales";
        await IdleAsync();

        var generalPage = Find<NewDatabaseGeneralPage>(dialog, "NewDatabaseGeneralPage");
        var browseButtons = dialog.GetVisualDescendants()
            .OfType<Button>()
            .Where(button => button.Name == "FileAutogrowthBrowse")
            .ToArray();

        // Open Change Autogrowth on the log row (index 1) and verify the 2 TB spinner cap.
        Click(browseButtons[1]);
        await IdleAsync();

        var logDialog = Assert.IsType<ChangeAutogrowthDialog>(Assert.Single(dialog.OwnedWindows));
        var limitedSpinner = Find<NumericUpDown>(logDialog, "AutogrowthLimitedValue");
        Assert.Equal(DatabaseFileAutogrowth.MaxLogFileSizeMb, limitedSpinner.Maximum);

        Find<RadioButton>(logDialog, "AutogrowthLimited").IsChecked = true;
        limitedSpinner.Text = "3145728";
        await IdleAsync();

        // Typing 3 TB (3,145,728 MB) above the 2 TB log limit must be rejected and keep Change Autogrowth open.
        Click(Find<Button>(logDialog, "AutogrowthOk"));
        await IdleAsync();
        Assert.Single(dialog.OwnedWindows);
        var validationText = Find<TextBlock>(logDialog, "AutogrowthValidation");
        Assert.True(validationText.IsVisible);
        Assert.Contains("2097152", validationText.Text, StringComparison.Ordinal);

        // Programmatically setting Value to 3 TB must also be rejected (or capped) and never emit 3072GB.
        limitedSpinner.Text = "2048";
        limitedSpinner.Value = 3_145_728;
        await IdleAsync();
        Click(Find<Button>(logDialog, "AutogrowthOk"));
        await IdleAsync();
        Assert.Single(dialog.OwnedWindows);
        Assert.True(validationText.IsVisible);
        Assert.Contains("2097152", validationText.Text, StringComparison.Ordinal);

        // Entering the exact 2 TB limit (2,097,152 MB) for both MAXSIZE and initial SIZE is accepted
        // and scripts SIZE = 2048GB , MAXSIZE = 2048GB (within SQL Server's 2,147,483,647 unit limit).
        limitedSpinner.Value = DatabaseFileAutogrowth.MaxLogFileSizeMb;
        await IdleAsync();
        Click(Find<Button>(logDialog, "AutogrowthOk"));
        await IdleAsync();
        Assert.Empty(dialog.OwnedWindows);
        Assert.Equal(DatabaseFileAutogrowth.MaxLogFileSizeMb, generalPage.Model.Files[1].Autogrowth.MaxSizeMb);

        var logRowControl = RowControl(dialog, 1);
        Find<NumericUpDown>(logRowControl, "FileInitialSize").Value = DatabaseFileAutogrowth.MaxLogFileSizeMb;
        await IdleAsync();
        Assert.Equal(DatabaseFileAutogrowth.MaxLogFileSizeMb, generalPage.Model.Files[1].InitialSizeMb);

        Click(Find<SplitButton>(dialog, "TaskScript"));
        await IdleAsync();
        var queryView = harness.Window.GetVisualDescendants().OfType<QueryDocumentView>().Single();
        Assert.Contains("SIZE = 2048GB , MAXSIZE = 2048GB", queryView.Editor.Text, StringComparison.Ordinal);
        Assert.DoesNotContain("2147483648KB", queryView.Editor.Text, StringComparison.Ordinal);
        Assert.DoesNotContain("MAXSIZE = 3072GB", queryView.Editor.Text, StringComparison.Ordinal);

        // A 3 TB limit is accepted for a Data file, then switching that file to Log blocks both Script and OK.
        Click(Find<Button>(dialog, "NewDatabaseAddFile"));
        await IdleAsync();
        var addedRow = generalPage.Model.Files[2];
        addedRow.LogicalName = "Sales_Extra";
        await IdleAsync();

        var addedRowControl = RowControl(dialog, 2);
        Click(Find<Button>(addedRowControl, "FileAutogrowthBrowse"));
        await IdleAsync();
        var dataDialog = Assert.IsType<ChangeAutogrowthDialog>(Assert.Single(dialog.OwnedWindows));
        var dataLimitedSpinner = Find<NumericUpDown>(dataDialog, "AutogrowthLimitedValue");
        Assert.Equal(DatabaseFileAutogrowth.MaxDataFileSizeMb, dataLimitedSpinner.Maximum);
        Find<RadioButton>(dataDialog, "AutogrowthLimited").IsChecked = true;
        dataLimitedSpinner.Value = 3_145_728;
        await IdleAsync();
        Click(Find<Button>(dataDialog, "AutogrowthOk"));
        await IdleAsync();
        Assert.Empty(dialog.OwnedWindows);
        Assert.Equal(3_145_728, addedRow.Autogrowth.MaxSizeMb);

        Find<ComboBox>(addedRowControl, "FileType").SelectedItem = DatabaseFileType.Log;
        await IdleAsync();
        Assert.Equal(DatabaseFileAutogrowth.MaxLogFileSizeMb, Find<NumericUpDown>(addedRowControl, "FileInitialSize").Maximum);

        Click(Find<SplitButton>(dialog, "TaskScript"));
        await IdleAsync();
        Assert.Single(harness.Window.GetVisualDescendants().OfType<QueryDocumentView>());
        Assert.Contains("2097152", Find<TextBlock>(dialog, "TaskValidation").Text ?? string.Empty, StringComparison.Ordinal);

        Click(Find<Button>(dialog, "TaskOK"));
        await IdleAsync();
        Assert.Empty(harness.Session.ExecutedBatches);
        Assert.True(dialog.IsVisible);

        dialog.Close();
    }

    [AvaloniaFact]
    public async Task DLG005_OptionsReadOnlyDefersUntilAfterScopedConfigurationInScript()
    {
        using var harness = new MainWindowHarness();
        var dialog = await harness.OpenDialogAsync();

        Find<TextBox>(dialog, "NewDatabaseName").Text = "SalesReadOnly";
        await IdleAsync();

        var pageList = Find<ListBox>(dialog, "TaskPages");
        pageList.SelectedIndex = 1;
        await IdleAsync();

        var optionsPage = Find<DatabasePropertiesOptionsPage>(dialog, "DatabasePropertiesOptionsPage");
        optionsPage.Model.SetValue(DatabaseOptionIds.DatabaseReadOnly, "True");
        optionsPage.Model.SetValue(DatabaseOptionIds.MaxDop, "2");
        await IdleAsync();

        Click(Find<SplitButton>(dialog, "TaskScript"));
        await IdleAsync();

        var queryView = harness.Window.GetVisualDescendants().OfType<QueryDocumentView>().Single();
        var sql = queryView.Editor.Text;
        var scopedIndex = sql.IndexOf("ALTER DATABASE SCOPED CONFIGURATION SET MAXDOP = 2;", StringComparison.Ordinal);
        var readOnlyIndex = sql.IndexOf("ALTER DATABASE [SalesReadOnly] SET READ_ONLY WITH NO_WAIT;", StringComparison.Ordinal);
        Assert.True(scopedIndex >= 0, $"Expected MAXDOP scoped configuration in script:{Environment.NewLine}{sql}");
        Assert.True(readOnlyIndex > scopedIndex, $"Expected SET READ_ONLY after scoped configuration:{Environment.NewLine}{sql}");

        dialog.Close();
    }

    [AvaloniaFact]
    public async Task DLG005_FilegroupsPageValidatesTrimmedIdentifierLengthFor128And129Chars()
    {
        using var harness = new MainWindowHarness();
        var dialog = await harness.OpenDialogAsync();

        Find<TextBox>(dialog, "NewDatabaseName").Text = "Sales";
        await IdleAsync();

        var pageList = Find<ListBox>(dialog, "TaskPages");
        pageList.SelectedIndex = 2;
        await IdleAsync();

        var fgPage = Find<DatabasePropertiesFilegroupsPage>(dialog, "DatabasePropertiesFilegroupsPage");
        Click(Find<Button>(dialog, "DatabasePropertiesAddFilegroup"));
        await IdleAsync();

        TextBox FilegroupNameBox(int rowIndex)
        {
            var rowsList = Find<ListBox>(fgPage, "DatabasePropertiesFilegroupsRowsList");
            var container = Assert.IsType<ListBoxItem>(rowsList.ContainerFromIndex(rowIndex));
            return Find<TextBox>(container, "FilegroupName");
        }

        var emptyFg129 = new string('A', DatabasePropertiesFilegroupsModel.MaxFilegroupNameLength + 1);
        var emptyFg128 = new string('A', DatabasePropertiesFilegroupsModel.MaxFilegroupNameLength);
        var assignedFg129 = new string('B', DatabasePropertiesFilegroupsModel.MaxFilegroupNameLength + 1);
        var assignedFg128 = new string('B', DatabasePropertiesFilegroupsModel.MaxFilegroupNameLength);

        // 129 characters on an empty filegroup blocks both Script and OK without executing CREATE DATABASE.
        FilegroupNameBox(1).Text = emptyFg129;
        await IdleAsync();
        Assert.Equal(emptyFg129, fgPage.Model.RowsFilegroups[1].Name);

        Click(Find<SplitButton>(dialog, "TaskScript"));
        await IdleAsync();
        Assert.Empty(harness.Window.GetVisualDescendants().OfType<QueryDocumentView>());
        var validation = Find<TextBlock>(dialog, "TaskValidation");
        Assert.True(validation.IsVisible);
        Assert.Contains("128", validation.Text ?? string.Empty, StringComparison.Ordinal);

        Click(Find<Button>(dialog, "TaskOK"));
        await IdleAsync();
        Assert.Empty(harness.Session.ExecutedBatches);
        Assert.True(dialog.IsVisible);

        // Assigning a file and renaming the filegroup to 129 trimmed characters also blocks Script and OK.
        FilegroupNameBox(1).Text = "ARCHIVE";
        await IdleAsync();

        pageList.SelectedIndex = 0;
        await IdleAsync();
        Click(Find<Button>(dialog, "NewDatabaseAddFile"));
        await IdleAsync();
        var generalPage = Find<NewDatabaseGeneralPage>(dialog, "NewDatabaseGeneralPage");
        generalPage.Model.Files[2].LogicalName = "Sales_Archive";
        generalPage.Model.Files[2].Filegroup = "ARCHIVE";
        await IdleAsync();

        pageList.SelectedIndex = 2;
        await IdleAsync();
        FilegroupNameBox(1).Text = $"  {assignedFg129}  ";
        await IdleAsync();

        pageList.SelectedIndex = 0;
        await IdleAsync();
        Click(Find<SplitButton>(dialog, "TaskScript"));
        await IdleAsync();
        Assert.Equal(2, pageList.SelectedIndex);
        Assert.Empty(harness.Window.GetVisualDescendants().OfType<QueryDocumentView>());
        Assert.True(validation.IsVisible);
        Assert.Contains("128", validation.Text ?? string.Empty, StringComparison.Ordinal);

        Click(Find<Button>(dialog, "TaskOK"));
        await IdleAsync();
        Assert.Empty(harness.Session.ExecutedBatches);
        Assert.True(dialog.IsVisible);

        // Exactly 128 trimmed characters (with surrounding whitespace) and another empty 128-char filegroup succeed for Script and OK.
        FilegroupNameBox(1).Text = $"  {assignedFg128}  ";
        await IdleAsync();
        Click(Find<Button>(dialog, "DatabasePropertiesAddFilegroup"));
        await IdleAsync();
        FilegroupNameBox(2).Text = emptyFg128;
        await IdleAsync();

        Click(Find<SplitButton>(dialog, "TaskScript"));
        await IdleAsync();
        Assert.False(validation.IsVisible);
        var queryView = harness.Window.GetVisualDescendants().OfType<QueryDocumentView>().Single();
        var sql = queryView.Editor.Text;
        Assert.Contains($", FILEGROUP [{assignedFg128}]", sql, StringComparison.Ordinal);
        Assert.Contains("NAME = N'Sales_Archive'", sql, StringComparison.Ordinal);
        Assert.DoesNotContain($"ADD FILEGROUP [{assignedFg128}]", sql, StringComparison.Ordinal);
        Assert.Contains($"ALTER DATABASE [Sales] ADD FILEGROUP [{emptyFg128}];", sql, StringComparison.Ordinal);

        Click(Find<Button>(dialog, "TaskOK"));
        await IdleAsync();
        Assert.False(dialog.IsVisible);
        Assert.Contains(harness.Session.ExecutedBatches, batch =>
            batch.Contains($"CREATE DATABASE [Sales]", StringComparison.Ordinal) &&
            batch.Contains($", FILEGROUP [{assignedFg128}]", StringComparison.Ordinal));
        Assert.Contains($"ALTER DATABASE [Sales] ADD FILEGROUP [{emptyFg128}];", harness.Session.ExecutedBatches);
    }

    [AvaloniaFact]
    public async Task DLG005_FilegroupValidationRejectsReservedDefaultNameInBothEntryPoints()
    {
        using var harness = new MainWindowHarness();
        var dialog = await harness.OpenDialogAsync();

        Find<TextBox>(dialog, "NewDatabaseName").Text = "Sales";
        await IdleAsync();

        // Entry point 1: Filegroups page rejects reserved DEFAULT (case-insensitive) before Script or OK.
        var pageList = Find<ListBox>(dialog, "TaskPages");
        pageList.SelectedIndex = 2;
        await IdleAsync();

        var fgPage = Find<DatabasePropertiesFilegroupsPage>(dialog, "DatabasePropertiesFilegroupsPage");
        Click(Find<Button>(dialog, "DatabasePropertiesAddFilegroup"));
        await IdleAsync();

        var rowsList = Find<ListBox>(fgPage, "DatabasePropertiesFilegroupsRowsList");
        var addedContainer = Assert.IsType<ListBoxItem>(rowsList.ContainerFromIndex(1));
        var addedNameBox = Find<TextBox>(addedContainer, "FilegroupName");
        addedNameBox.Text = "DEFAULT";
        await IdleAsync();

        var validation = Find<TextBlock>(dialog, "TaskValidation");

        Click(Find<SplitButton>(dialog, "TaskScript"));
        await IdleAsync();
        Assert.Empty(harness.Window.GetVisualDescendants().OfType<QueryDocumentView>());
        Assert.True(validation.IsVisible);
        Assert.Contains("DEFAULT", validation.Text ?? string.Empty, StringComparison.OrdinalIgnoreCase);

        Click(Find<Button>(dialog, "TaskOK"));
        await IdleAsync();
        Assert.Empty(harness.Session.ExecutedBatches);
        Assert.True(dialog.IsVisible);

        addedNameBox.Text = "  default  ";
        await IdleAsync();
        Click(Find<SplitButton>(dialog, "TaskScript"));
        await IdleAsync();
        Assert.Empty(harness.Window.GetVisualDescendants().OfType<QueryDocumentView>());
        Assert.True(validation.IsVisible);

        addedNameBox.Text = "PRIMARY_LOG";
        await IdleAsync();
        Click(Find<SplitButton>(dialog, "TaskScript"));
        await IdleAsync();
        Assert.Empty(harness.Window.GetVisualDescendants().OfType<QueryDocumentView>());
        Assert.True(validation.IsVisible);
        Assert.Contains("PRIMARY_LOG", validation.Text ?? string.Empty, StringComparison.OrdinalIgnoreCase);

        Click(Find<Button>(dialog, "TaskOK"));
        await IdleAsync();
        Assert.Empty(harness.Session.ExecutedBatches);
        Assert.True(dialog.IsVisible);

        // Rename to a valid name before testing entry point 2.
        addedNameBox.Text = "ARCHIVE";
        await IdleAsync();

        // Entry point 2: New Filegroup sub-dialog opened from General page Filegroup dropdown rejects DEFAULT and PRIMARY_LOG.
        pageList.SelectedIndex = 0;
        await IdleAsync();
        Click(Find<Button>(dialog, "NewDatabaseAddFile"));
        await IdleAsync();

        var generalPage = Find<NewDatabaseGeneralPage>(dialog, "NewDatabaseGeneralPage");
        generalPage.Model.Files[2].LogicalName = "Sales_Extra";
        await IdleAsync();

        var filegroupCombos = FileRowControls<ComboBox>(dialog, "Filegroup");
        var createChoice = Assert.IsAssignableFrom<IEnumerable<NewDatabaseGeneralPage.FilegroupDropdownItem>>(filegroupCombos[2].ItemsSource)
            .Single(item => item.IsCreateAction);
        filegroupCombos[2].SelectedItem = createChoice;
        await IdleAsync();

        var newFgDialog = Assert.IsType<NewFilegroupDialog>(Assert.Single(dialog.OwnedWindows));
        var newFgNameBox = Find<TextBox>(newFgDialog, "NewFilegroupName");
        var newFgValidation = Find<TextBlock>(newFgDialog, "NewFilegroupValidation");

        newFgNameBox.Text = "DEFAULT";
        await IdleAsync();
        Click(Find<Button>(newFgDialog, "NewFilegroupOk"));
        await IdleAsync();
        Assert.Single(dialog.OwnedWindows);
        Assert.True(newFgValidation.IsVisible);
        Assert.Contains("DEFAULT", newFgValidation.Text ?? string.Empty, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(fgPage.Model.RowsFilegroups, fg => string.Equals(fg.Name.Trim(), "DEFAULT", StringComparison.OrdinalIgnoreCase));

        newFgNameBox.Text = "  default  ";
        await IdleAsync();
        Click(Find<Button>(newFgDialog, "NewFilegroupOk"));
        await IdleAsync();
        Assert.Single(dialog.OwnedWindows);
        Assert.True(newFgValidation.IsVisible);

        newFgNameBox.Text = "PRIMARY_LOG";
        await IdleAsync();
        Click(Find<Button>(newFgDialog, "NewFilegroupOk"));
        await IdleAsync();
        Assert.Single(dialog.OwnedWindows);
        Assert.True(newFgValidation.IsVisible);
        Assert.Contains("PRIMARY_LOG", newFgValidation.Text ?? string.Empty, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(fgPage.Model.RowsFilegroups, fg => string.Equals(fg.Name.Trim(), "PRIMARY_LOG", StringComparison.OrdinalIgnoreCase));

        newFgNameBox.Text = "  primary_log  ";
        await IdleAsync();
        Click(Find<Button>(newFgDialog, "NewFilegroupOk"));
        await IdleAsync();
        Assert.Single(dialog.OwnedWindows);
        Assert.True(newFgValidation.IsVisible);

        // Entering a non-reserved name succeeds and closes New Filegroup.
        newFgNameBox.Text = "DATA_2";
        await IdleAsync();
        Click(Find<Button>(newFgDialog, "NewFilegroupOk"));
        await IdleAsync();
        Assert.Empty(dialog.OwnedWindows);
        Assert.Equal("DATA_2", generalPage.Model.Files[2].Filegroup);

        // Assigned-file case: renaming a filegroup that owns a data file to PRIMARY_LOG blocks Script and OK.
        pageList.SelectedIndex = 2;
        await IdleAsync();
        var data2Container = Assert.IsType<ListBoxItem>(rowsList.ContainerFromIndex(2));
        var data2NameBox = Find<TextBox>(data2Container, "FilegroupName");
        data2NameBox.Text = "PRIMARY_LOG";
        await IdleAsync();

        pageList.SelectedIndex = 0;
        await IdleAsync();
        Click(Find<SplitButton>(dialog, "TaskScript"));
        await IdleAsync();
        Assert.Equal(2, pageList.SelectedIndex);
        Assert.Empty(harness.Window.GetVisualDescendants().OfType<QueryDocumentView>());
        Assert.True(validation.IsVisible);
        Assert.Contains("PRIMARY_LOG", validation.Text ?? string.Empty, StringComparison.OrdinalIgnoreCase);

        Click(Find<Button>(dialog, "TaskOK"));
        await IdleAsync();
        Assert.Empty(harness.Session.ExecutedBatches);
        Assert.True(dialog.IsVisible);

        data2NameBox.Text = "DATA_2";
        await IdleAsync();

        Click(Find<SplitButton>(dialog, "TaskScript"));
        await IdleAsync();
        Assert.False(validation.IsVisible);
        var sql = harness.Window.GetVisualDescendants().OfType<QueryDocumentView>().Single().Editor.Text;
        Assert.Contains(", FILEGROUP [DATA_2]", sql, StringComparison.Ordinal);
        Assert.DoesNotContain("FILEGROUP [DEFAULT]", sql, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("FILEGROUP [PRIMARY_LOG]", sql, StringComparison.OrdinalIgnoreCase);

        dialog.Close();
    }

    [AvaloniaFact]
    public async Task DLG005_ChangeAutogrowthValidatesTypedPercentageAtAndAboveBoundary()
    {
        using var harness = new MainWindowHarness();
        var dialog = await harness.OpenDialogAsync();

        Find<TextBox>(dialog, "NewDatabaseName").Text = "Sales";
        await IdleAsync();

        var generalPage = Find<NewDatabaseGeneralPage>(dialog, "NewDatabaseGeneralPage");
        Click(Find<Button>(RowControl(dialog, 0), "FileAutogrowthBrowse"));
        await IdleAsync();

        var autogrowthDialog = Assert.IsType<ChangeAutogrowthDialog>(Assert.Single(dialog.OwnedWindows));
        Find<RadioButton>(autogrowthDialog, "AutogrowthInPercent").IsChecked = true;
        await IdleAsync();

        var percentSpinner = Find<NumericUpDown>(autogrowthDialog, "AutogrowthPercentValue");
        var validationText = Find<TextBlock>(autogrowthDialog, "AutogrowthValidation");
        Assert.Equal(DatabaseFileAutogrowth.MaxGrowthPercent, percentSpinner.Maximum);

        // Typed percentage above 1000 must be rejected and keep Change Autogrowth open.
        percentSpinner.Text = "1001";
        await IdleAsync();
        Click(Find<Button>(autogrowthDialog, "AutogrowthOk"));
        await IdleAsync();
        Assert.Single(dialog.OwnedWindows);
        Assert.True(validationText.IsVisible);
        Assert.Contains("1000", validationText.Text ?? string.Empty, StringComparison.Ordinal);

        // Typed percentage below 1 must also be rejected.
        percentSpinner.Text = "0";
        await IdleAsync();
        Click(Find<Button>(autogrowthDialog, "AutogrowthOk"));
        await IdleAsync();
        Assert.Single(dialog.OwnedWindows);
        Assert.True(validationText.IsVisible);
        Assert.Contains("1000", validationText.Text ?? string.Empty, StringComparison.Ordinal);

        // Typed percentage at the exact 1000 boundary is accepted and scripts as FILEGROWTH = 1000%.
        percentSpinner.Text = "1000";
        await IdleAsync();
        Click(Find<Button>(autogrowthDialog, "AutogrowthOk"));
        await IdleAsync();
        Assert.Empty(dialog.OwnedWindows);
        Assert.True(generalPage.Model.Files[0].Autogrowth.IsPercent);
        Assert.Equal(1000, generalPage.Model.Files[0].Autogrowth.GrowthValue);

        Click(Find<SplitButton>(dialog, "TaskScript"));
        await IdleAsync();
        var queryView = harness.Window.GetVisualDescendants().OfType<QueryDocumentView>().Single();
        Assert.Contains("FILEGROWTH = 1000%", queryView.Editor.Text, StringComparison.Ordinal);
        Assert.DoesNotContain("FILEGROWTH = 1001%", queryView.Editor.Text, StringComparison.Ordinal);

        // Out-of-range percentage on the model also blocks Script and OK on the General page.
        generalPage.Model.Files[0].Autogrowth = new DatabaseFileAutogrowth(
            Enabled: true,
            IsPercent: true,
            GrowthValue: 1001,
            MaxSizeMb: null);
        await IdleAsync();

        Click(Find<SplitButton>(dialog, "TaskScript"));
        await IdleAsync();
        Assert.Single(harness.Window.GetVisualDescendants().OfType<QueryDocumentView>());
        var taskValidation = Find<TextBlock>(dialog, "TaskValidation");
        Assert.True(taskValidation.IsVisible);
        Assert.Contains("1000", taskValidation.Text ?? string.Empty, StringComparison.Ordinal);

        Click(Find<Button>(dialog, "TaskOK"));
        await IdleAsync();
        Assert.Empty(harness.Session.ExecutedBatches);
        Assert.True(dialog.IsVisible);

        dialog.Close();
    }

    [AvaloniaFact]
    public async Task DLG005_9_OptionsBrokerEnabledDefaultsTrueAndDisableBrokerScriptsWhenFalse()
    {
        using var harness = new MainWindowHarness();
        var dialog = await harness.OpenDialogAsync();

        Find<TextBox>(dialog, "NewDatabaseName").Text = "SalesNoBroker";
        await IdleAsync();

        var pageList = Find<ListBox>(dialog, "TaskPages");
        pageList.SelectedIndex = 1;
        await IdleAsync();

        var optionsPage = Find<DatabasePropertiesOptionsPage>(dialog, "DatabasePropertiesOptionsPage");
        Assert.Equal("True", optionsPage.Model.Value(DatabaseOptionIds.BrokerEnabled));
        var brokerEntry = optionsPage.Model.Entries.Single(entry => entry.Id == DatabaseOptionIds.BrokerEnabled);
        Assert.Equal("True", brokerEntry.Value);

        brokerEntry.Value = "False";
        await IdleAsync();
        Assert.Equal("False", optionsPage.Model.Value(DatabaseOptionIds.BrokerEnabled));

        Click(Find<SplitButton>(dialog, "TaskScript"));
        await IdleAsync();

        var queryView = harness.Window.GetVisualDescendants().OfType<QueryDocumentView>().Single();
        var sql = queryView.Editor.Text;
        Assert.Contains("CREATE DATABASE [SalesNoBroker]", sql, StringComparison.Ordinal);
        Assert.Contains("ALTER DATABASE [SalesNoBroker] SET DISABLE_BROKER WITH NO_WAIT;", sql, StringComparison.Ordinal);

        dialog.Close();
    }

    [AvaloniaFact]
    public async Task DLG005_5_OptionsEncryptionEnabledIsReadOnlyInNewDatabase()
    {
        using var harness = new MainWindowHarness();
        var dialog = await harness.OpenDialogAsync();

        Find<TextBox>(dialog, "NewDatabaseName").Text = "SalesUnencrypted";
        await IdleAsync();

        var pageList = Find<ListBox>(dialog, "TaskPages");
        pageList.SelectedIndex = 1;
        await IdleAsync();

        var optionsPage = Find<DatabasePropertiesOptionsPage>(dialog, "DatabasePropertiesOptionsPage");
        var encryptionEntry = optionsPage.Model.Entries.Single(entry => entry.Id == DatabaseOptionIds.EncryptionEnabled);
        Assert.Equal(PropertyEditorKind.ReadOnly, encryptionEntry.Editor);
        Assert.Equal("False", optionsPage.Model.Value(DatabaseOptionIds.EncryptionEnabled));

        Click(Find<SplitButton>(dialog, "TaskScript"));
        await IdleAsync();

        var queryView = harness.Window.GetVisualDescendants().OfType<QueryDocumentView>().Single();
        Assert.DoesNotContain("ENCRYPTION", queryView.Editor.Text, StringComparison.OrdinalIgnoreCase);

        dialog.Close();
    }

    private static async Task<ServerPathPicker> OpenPickerAsync(Window dialog, int rowIndex)
    {
        Click(Find<Button>(RowControl(dialog, rowIndex), "FilePathBrowse"));
        await IdleAsync();
        await IdleAsync();
        return Assert.Single(dialog.OwnedWindows.OfType<ServerPathPicker>());
    }

    private static Control RowControl(Window dialog, int rowIndex) =>
        Assert.IsType<ListBoxItem>(Find<ListBox>(dialog, "NewDatabaseFilesList").ContainerFromIndex(rowIndex));

    private static string[] FolderNames(TreeViewItem folder) =>
        folder.Items.OfType<TreeViewItem>().Where(item => item.IsVisible).Select(item => (string)item.Header!).ToArray();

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

                var pickerDirectory = Environment.GetEnvironmentVariable("TSDM_D05_CAPTURE_DIR");
                if (!string.IsNullOrWhiteSpace(pickerDirectory))
                {
                    // The files grid scrolled to the Path column, showing each row's browse button.
                    Directory.CreateDirectory(pickerDirectory);
                    var grid = Find<Grid>(dialog, "NewDatabaseFilesGrid").FindAncestorOfType<ScrollViewer>()!;
                    grid.Offset = new Vector(grid.Extent.Width, 0);
                    await IdleAsync();
                    dialog.UpdateLayout();
                    using var bitmap = new RenderTargetBitmap(PixelSize.FromSize(dialog.ClientSize, 1), new Vector(96, 96));
                    bitmap.Render(dialog);
                    bitmap.Save(Path.Combine(pickerDirectory, $"D-05-grid-{(dark ? "dark" : "light")}.png"),
                        new PngBitmapEncoderOptions());
                }

                var picker = await OpenPickerAsync(dialog, rowIndex: 0);
                if (!string.IsNullOrWhiteSpace(pickerDirectory))
                {
                    picker.UpdateLayout();
                    using var bitmap = new RenderTargetBitmap(PixelSize.FromSize(picker.ClientSize, 1), new Vector(96, 96));
                    bitmap.Render(picker);
                    bitmap.Save(Path.Combine(pickerDirectory, $"D-05-{(dark ? "dark" : "light")}.png"),
                        new PngBitmapEncoderOptions());
                }

                picker.Close();

                var d13Directory = Environment.GetEnvironmentVariable("TSDM_D13_CAPTURE_DIR");
                if (!string.IsNullOrWhiteSpace(d13Directory))
                {
                    Directory.CreateDirectory(d13Directory);
                    var suffix = dark ? "dark" : "light";

                    // Change Autogrowth sub-dialog
                    Click(Find<Button>(RowControl(dialog, 0), "FileAutogrowthBrowse"));
                    await IdleAsync();
                    var autogrowthDialog = Assert.IsType<ChangeAutogrowthDialog>(Assert.Single(dialog.OwnedWindows));
                    autogrowthDialog.UpdateLayout();
                    using (var agBitmap = new RenderTargetBitmap(PixelSize.FromSize(autogrowthDialog.ClientSize, 1), new Vector(96, 96)))
                    {
                        agBitmap.Render(autogrowthDialog);
                        agBitmap.Save(Path.Combine(d13Directory, $"D-13-autogrowth-{suffix}.png"),
                            new PngBitmapEncoderOptions());
                    }
                    autogrowthDialog.Close();
                    await IdleAsync();

                    // Options page
                    var pageList = Find<ListBox>(dialog, "TaskPages");
                    pageList.SelectedIndex = 1;
                    await IdleAsync();
                    dialog.UpdateLayout();
                    using (var optBitmap = new RenderTargetBitmap(PixelSize.FromSize(dialog.ClientSize, 1), new Vector(96, 96)))
                    {
                        optBitmap.Render(dialog);
                        optBitmap.Save(Path.Combine(d13Directory, $"D-13-options-{suffix}.png"),
                            new PngBitmapEncoderOptions());
                    }

                    // Filegroups page
                    pageList.SelectedIndex = 2;
                    await IdleAsync();
                    dialog.UpdateLayout();
                    using (var fgBitmap = new RenderTargetBitmap(PixelSize.FromSize(dialog.ClientSize, 1), new Vector(96, 96)))
                    {
                        fgBitmap.Render(dialog);
                        fgBitmap.Save(Path.Combine(d13Directory, $"D-13-filegroups-{suffix}.png"),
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

    private sealed class MainWindowHarness : IDisposable
    {
        private readonly List<string> _databases = ["ExistingDb"];

        public MainWindowHarness(
            Action<IReadOnlyList<string>>? onCreate = null,
            Action<IReadOnlyList<string>>? afterCreate = null,
            Func<IReadOnlyList<string>, CancellationToken, Task>? beforeCreateAsync = null,
            Func<IReadOnlyList<string>, CancellationToken, Task>? afterCreateAsync = null,
            NewDatabaseDefaults? defaults = null)
        {
            Session = new FakeNewDatabaseSession(defaults ?? ServerDefaults, async (batches, token) =>
            {
                if (beforeCreateAsync is not null)
                    await beforeCreateAsync(batches, token);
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
                afterCreate?.Invoke(batches);
                if (afterCreateAsync is not null)
                    await afterCreateAsync(batches, token);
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
        Func<IReadOnlyList<string>, CancellationToken, Task>? onCreate = null) : INewDatabaseSession
    {
        public List<string> ExecutedBatches { get; } = [];

        public Task<NewDatabaseDefaults> LoadDefaultsAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(defaults);

        public Task<DatabaseOptionsSnapshot> LoadOptionsAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(new DatabaseOptionsSnapshot(
                DatabaseName: "model",
                Collation: defaults.ModelCollation,
                RecoveryModel: defaults.ModelRecoveryModel,
                CompatibilityLevel: defaults.ModelCompatibilityLevel,
                ContainmentType: DatabasePropertiesOptionsModel.ContainmentNone,
                Collations:
                [
                    "Latin1_General_100_CI_AS",
                    "Latin1_General_100_CI_AI",
                    "Latin1_General_100_CS_AS",
                    "SQL_Latin1_General_CP1_CI_AS"
                ],
                CompatibilityLevels: [140, 150, 160],
                ContainmentSupported: true,
                Options: new Dictionary<string, string>(StringComparer.Ordinal)
                {
                    [DatabaseOptionIds.AutoClose] = "False",
                    [DatabaseOptionIds.AutoShrink] = "False",
                    [DatabaseOptionIds.AutoCreateStatistics] = "True",
                    [DatabaseOptionIds.AutoCreateIncrementalStatistics] = "False",
                    [DatabaseOptionIds.AutoUpdateStatistics] = "True",
                    [DatabaseOptionIds.MaxDop] = "0",
                    [DatabaseOptionIds.PageVerify] = "CHECKSUM",
                    [DatabaseOptionIds.BrokerEnabled] = "False",
                    [DatabaseOptionIds.DatabaseReadOnly] = "False",
                    [DatabaseOptionIds.RestrictAccess] = "MULTI_USER"
                },
                Languages: [new PropertyChoice("0", "us_english")],
                FilestreamEnabled: false));

        public bool CanSetReadOnlyAfterOwnerChange { get; set; } = true;

        public Task<bool> CanSetReadOnlyAfterOwnerChangeAsync(string owner, CancellationToken cancellationToken = default) =>
            Task.FromResult(CanSetReadOnlyAfterOwnerChange);

        public Task<DatabaseFilegroupsValidationError?> ValidateFilegroupNamesAsync(
            string? collation, bool isContained, IReadOnlyList<string> names, int firstIndexToValidate,
            CancellationToken cancellationToken = default)
        {
            var comparer = collation switch
            {
                "Latin1_General_100_CS_AS" when !isContained => StringComparer.Ordinal,
                "Latin1_General_100_CI_AI" when !isContained => StringComparer.Create(
                    System.Globalization.CultureInfo.GetCultureInfo("en-US"),
                    System.Globalization.CompareOptions.IgnoreCase | System.Globalization.CompareOptions.IgnoreNonSpace),
                _ => StringComparer.OrdinalIgnoreCase
            };
            for (var index = firstIndexToValidate; index < names.Count; index++)
            {
                var name = names[index];
                var kind = comparer.Equals(name, "DEFAULT") || comparer.Equals(name, "PRIMARY_LOG")
                    ? DatabaseFilegroupsValidationErrorKind.ReservedName
                    : names.Take(index).Contains(name, comparer) ? DatabaseFilegroupsValidationErrorKind.DuplicateName
                    : (DatabaseFilegroupsValidationErrorKind?)null;
                if (kind is { } error)
                    return Task.FromResult<DatabaseFilegroupsValidationError?>(new(error, index, name));
            }

            return Task.FromResult<DatabaseFilegroupsValidationError?>(null);
        }

        public async Task CreateDatabaseAsync(IReadOnlyList<string> batches, CancellationToken cancellationToken = default)
        {
            if (onCreate is not null)
                await onCreate(batches, cancellationToken);
            ExecutedBatches.AddRange(batches);
        }

        public bool CanBrowse { get; set; } = true;

        public List<string> ListedPaths { get; } = [];

        public Task<IReadOnlyList<ServerFileSystemEntry>?> ListDirectoryAsync(string path, CancellationToken cancellationToken = default)
        {
            ListedPaths.Add(path);
            return Task.FromResult(CanBrowse
                ? ServerFolders.GetValueOrDefault(path, [])
                : null);
        }

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }

    private static readonly Dictionary<string, IReadOnlyList<ServerFileSystemEntry>?> ServerFolders = new(StringComparer.Ordinal)
    {
        ["/"] = [new("var", true), new("etc", true), new(".dockerenv", false)],
        ["/var"] = [new("opt", true)],
        ["/var/opt"] = [new("mssql", true)],
        ["/var/opt/mssql"] = [new("log", true), new("data", true), new("mssql.conf", false)],
        ["/var/opt/mssql/data"] = [new("master.mdf", false), new("archive", true)],
        ["/var/opt/mssql/log"] = [new("errorlog", false)]
    };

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

    // Row controls in item order. Avalonia 12.2 can reorder realized containers in the panel when it
    // re-realizes rows, so visual-tree order no longer matches the row index.
    private static T[] FileRowControls<T>(Control dialog, string name) where T : Control
    {
        var list = Find<ListBox>(dialog, "NewDatabaseFilesList");
        return list.GetRealizedContainers()
            .Select(container => (Index: list.IndexFromContainer(container), Container: container))
            .Where(row => row.Index >= 0)
            .OrderBy(row => row.Index)
            .Select(row => row.Container.GetVisualDescendants().OfType<T>().Single(control => control.Name == name))
            .ToArray();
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
