using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.LogicalTree;
using Avalonia.Styling;
using Tsdm.App;
using Tsdm.Core;
using Xunit;

namespace Tsdm.UiTests;

public partial class ObjectExplorerDatabaseAvailabilityTests
{
    private static readonly string[] ExpectedDelimiters =
    [
        "{CR}{LF}", "{CR}", "{LF}", "Semicolon {;}", "Colon {:}", "Comma {,}", "Tab {t}", "Vertical bar {|}"
    ];

    [AvaloniaTheory]
    [InlineData("Light")]
    [InlineData("Dark")]
    public async Task P2010_2_FlatFileDestinationAndCopyTablesLeadsToConfigureFlatFileDestinationWithFixedDelimiters(string theme)
    {
        using var settings = new ImportExportSettingsScope();
        var catalogs = new Dictionary<string, FakeImportExportCatalog>
        {
            ["Sales"] = new(
                [new("Sales", "Customer"), new("dbo", "Orders"), new("Sales", "vCustomer", IsView: true)],
                new Dictionary<string, IReadOnlyList<ImportExportColumn>>
                {
                    ["SELECT * FROM [Sales].[Customer];"] =
                        [new("CustomerID", "int", false), new("Name", "nvarchar(50)", true)]
                })
        };
        var window = new MainWindow
        {
            RequestedThemeVariant = theme == "Light" ? ThemeVariant.Light : ThemeVariant.Dark,
            ListImportExportDatabases = (_, _, _) => Task.FromResult<IReadOnlyList<string>>(["Sales"]),
            OpenImportExportCatalog = (options, _) => catalogs[options.Database]
        };
        window.Show();
        try
        {
            var wizard = await OpenExportWizardAsync(window, new AvailabilityFakeSession());
            var next = Find<Button>(wizard, "WizardNext");
            Click(next); // Welcome -> Choose a Data Source
            await WaitUntilAsync(wizard, () => Find<ComboBox>(wizard, "ImportExportSourceDatabase").SelectedItem is "Sales");
            Click(next); // Choose a Data Source -> Choose a Destination

            Assert.Equal("Flat File Destination",
                Assert.IsType<ComboBoxItem>(Find<ComboBox>(wizard, "ImportExportDestinationProvider").SelectedItem).Content);
            var outPath = Path.Combine(Path.GetTempPath(), "customers-out.csv");
            Find<TextBox>(wizard, "ImportExportDestinationFileName").Text = outPath;
            Update(wizard);
            Assert.True(next.IsEnabled);
            Click(next); // Choose a Destination -> Specify Table Copy or Query

            Assert.Equal("Specify Table Copy or Query", CurrentStep(wizard));
            Assert.True(Find<RadioButton>(wizard, "ImportExportCopyTables").IsChecked);
            Click(next); // Specify Table Copy or Query -> Configure Flat File Destination

            // P2-010 #2: Configure Flat File Destination with documented fixed delimiter lists and no custom delimiter.
            Assert.Equal("Configure Flat File Destination", CurrentStep(wizard));
            var sourceTable = Find<ComboBox>(wizard, "ImportExportDestSourceTable");
            await WaitUntilAsync(wizard, () => sourceTable.SelectedItem is ComboBoxItem);
            Assert.False(sourceTable.IsEditable);
            Assert.Equal(["[Sales].[Customer]", "[dbo].[Orders]", "[Sales].[vCustomer]"],
                ComboLabels(sourceTable));
            Assert.Equal("[Sales].[Customer]", Assert.IsType<ComboBoxItem>(sourceTable.SelectedItem).Content);

            var rowDelimiter = Find<ComboBox>(wizard, "ImportExportDestRowDelimiter");
            var colDelimiter = Find<ComboBox>(wizard, "ImportExportDestColumnDelimiter");
            Assert.False(rowDelimiter.IsEditable);
            Assert.False(colDelimiter.IsEditable);
            Assert.Equal(ExpectedDelimiters, ComboLabels(rowDelimiter));
            Assert.Equal(ExpectedDelimiters, ComboLabels(colDelimiter));
            // Linux default row delimiter is {LF} (P2-010 §10) and column delimiter is Comma {,}.
            Assert.Equal("{LF}", Assert.IsType<ComboBoxItem>(rowDelimiter.SelectedItem).Content);
            Assert.Equal("Comma {,}", Assert.IsType<ComboBoxItem>(colDelimiter.SelectedItem).Content);
            Capture(wizard, theme, "configure-dest", "P-51");

            // Edit Mappings... opens Column Mappings for the flat-file destination.
            var editMappings = Find<Button>(wizard, "ImportExportDestEditMappings");
            Assert.True(editMappings.IsEnabled);
            Click(editMappings);
            var mappingsDialog = await WaitForAsync(wizard, () => wizard.OwnedWindows.OfType<Window>().SingleOrDefault());
            Assert.Equal("Column Mappings", mappingsDialog.Title);
            Assert.Equal(outPath, FindIn<TextBlock>(mappingsDialog, "ImportExportMappingDestinationName").Text);
            Assert.False(FindIn<RadioButton>(mappingsDialog, "ImportExportMappingCreate").IsEnabled);
            Assert.False(FindIn<Button>(mappingsDialog, "ImportExportEditSql").IsEnabled);
            MappingDestinations(mappingsDialog)[1].Text = "<ignore>";
            Update(mappingsDialog);
            Click(FindIn<Button>(mappingsDialog, "ImportExportMappingOk"));
            await WaitUntilAsync(wizard, () => wizard.OwnedWindows.Count == 0);

            // Preview... reads up to 200 rows from the selected table.
            Click(Find<Button>(wizard, "ImportExportDestPreview"));
            var preview = await WaitForAsync(wizard, () => wizard.OwnedWindows.OfType<Window>().SingleOrDefault());
            Assert.Equal("Preview Data", preview.Title);
            Assert.Equal("SELECT * FROM [Sales].[Customer];",
                Assert.Single(catalogs["Sales"].Reads).Source.SelectStatement);
            Click(FindIn<Button>(preview, "ImportExportPreviewClose"));
            await WaitUntilAsync(wizard, () => wizard.OwnedWindows.Count == 0);
            wizard.Close();
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task P2010_2_FlatFileDestinationWithQueryShowsQuerySourceOnConfigureFlatFileDestination()
    {
        using var settings = new ImportExportSettingsScope();
        var catalogs = new Dictionary<string, FakeImportExportCatalog>
        {
            ["Sales"] = new([new("Sales", "Customer")])
        };
        var window = new MainWindow
        {
            ListImportExportDatabases = (_, _, _) => Task.FromResult<IReadOnlyList<string>>(["Sales"]),
            OpenImportExportCatalog = (options, _) => catalogs[options.Database]
        };
        window.Show();
        try
        {
            var wizard = await OpenExportWizardAsync(window, new AvailabilityFakeSession());
            var next = Find<Button>(wizard, "WizardNext");
            Click(next);
            await WaitUntilAsync(wizard, () => Find<ComboBox>(wizard, "ImportExportSourceDatabase").SelectedItem is "Sales");
            Click(next);
            Find<TextBox>(wizard, "ImportExportDestinationFileName").Text = Path.Combine(Path.GetTempPath(), "query-out.csv");
            Update(wizard);
            Click(next);

            Find<RadioButton>(wizard, "ImportExportWriteQuery").IsChecked = true;
            Update(wizard);
            Click(next);

            const string sql = "SELECT Name FROM Sales.Customer";
            Find<TextBox>(wizard, "ImportExportQuery").Text = sql;
            Update(wizard);
            Click(next);
            await WaitUntilAsync(wizard, () => CurrentStep(wizard) == "Configure Flat File Destination");

            var sourceTable = Find<ComboBox>(wizard, "ImportExportDestSourceTable");
            await WaitUntilAsync(wizard, () => sourceTable.SelectedItem is ComboBoxItem);
            Assert.False(sourceTable.IsEnabled);
            Assert.Equal(["[Query]"], ComboLabels(sourceTable));

            Click(Find<Button>(wizard, "ImportExportDestPreview"));
            var preview = await WaitForAsync(wizard, () => wizard.OwnedWindows.OfType<Window>().SingleOrDefault());
            Assert.Equal(sql, Assert.Single(catalogs["Sales"].Reads).Source.SelectStatement);
            preview.Close();
            await WaitUntilAsync(wizard, () => wizard.OwnedWindows.Count == 0);
            wizard.Close();
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaTheory]
    [InlineData("Light")]
    [InlineData("Dark")]
    public async Task P2010_4_FlatFileSourceTabsUpdatePreviewsLiveAndFlowIntoColumnMappings(string theme)
    {
        using var settings = new ImportExportSettingsScope();
        var directory = Directory.CreateTempSubdirectory("tsdm-p51-source-");
        var path = Path.Combine(directory.FullName, "orders.csv");
        await File.WriteAllTextAsync(path,
            "# Banner line\nId;Amount;Customer\n1;12.50;\"Ada; Lovelace\"\n2;99.95;Grace\n3;5.00;Alan\n",
            TestContext.Current.CancellationToken);

        var catalogs = new Dictionary<string, FakeImportExportCatalog>
        {
            ["Sales"] = new([new("dbo", "Existing")])
        };
        var window = new MainWindow
        {
            RequestedThemeVariant = theme == "Light" ? ThemeVariant.Light : ThemeVariant.Dark,
            ListImportExportDatabases = (_, _, _) => Task.FromResult<IReadOnlyList<string>>(["Sales"]),
            OpenImportExportCatalog = (options, _) => catalogs[options.Database]
        };
        window.Show();
        try
        {
            var (view, databases) = await ConnectAndExpandDatabasesAsync(window, new AvailabilityFakeSession());
            var sales = Assert.Single(databases.Children, node => node.DatabaseName == "Sales");
            window.Explorer.SelectedNode = sales;
            Assert.Single(GetTasksMenuItems(view, sales), item => item.Name == "ObjectExplorerImportData").Command!.Execute(null);
            var wizard = Assert.Single(window.OwnedWindows.OfType<WizardWindow>());
            var next = Find<Button>(wizard, "WizardNext");
            Click(next); // Welcome -> Choose a Data Source

            var tabs = Find<TabControl>(wizard, "ImportExportSourceTabs");
            Assert.Equal(["General", "Columns", "Advanced", "Preview"],
                tabs.Items.OfType<TabItem>().Select(tab => tab.Header?.ToString()));

            // General tab: set file, header rows to skip, text qualifier.
            Find<TextBox>(wizard, "ImportExportSourceFileName").Text = path;
            Update(wizard);
            Assert.True(next.IsEnabled);
            Assert.Equal("{LF}",
                Assert.IsType<ComboBoxItem>(Find<ComboBox>(wizard, "ImportExportSourceHeaderRowDelimiter").SelectedItem).Content);
            Assert.Equal(ExpectedDelimiters, ComboLabels(Find<ComboBox>(wizard, "ImportExportSourceHeaderRowDelimiter")));
            Assert.False(Find<ComboBox>(wizard, "ImportExportSourceHeaderRowDelimiter").IsEditable);

            Find<NumericUpDown>(wizard, "ImportExportSourceHeaderRowsToSkip").Value = 1;
            Find<TextBox>(wizard, "ImportExportSourceTextQualifier").Text = "\"";
            Update(wizard);
            Capture(wizard, theme, "source-general", "P-51");

            // Columns tab: switch column delimiter to Semicolon {;} and check live preview updates.
            tabs.SelectedIndex = 1;
            Update(wizard);
            var colDelim = Find<ComboBox>(wizard, "ImportExportSourceColumnDelimiter");
            Assert.False(colDelim.IsEditable);
            Assert.Equal(ExpectedDelimiters, ComboLabels(colDelim));
            colDelim.SelectedIndex = Array.IndexOf(ExpectedDelimiters, "Semicolon {;}");
            Update(wizard);

            var columnsGrid = Find<ResultGrid>(wizard, "ImportExportSourceColumnsPreviewGrid");
            Assert.Equal(["Id", "Amount", "Customer"], columnsGrid.Columns);
            Assert.Equal(3, columnsGrid.RowCount);
            Capture(wizard, theme, "source-columns", "P-51");

            // Advanced tab: default types are varchar(50); Suggest Types proposes tinyint, decimal(4,2), varchar(50).
            tabs.SelectedIndex = 2;
            Update(wizard);
            var advList = Find<ListBox>(wizard, "ImportExportSourceAdvancedColumns");
            Assert.Equal(["Id", "Amount", "Customer"], Assert.IsType<string[]>(advList.ItemsSource));
            Assert.Equal("varchar", Find<ComboBox>(wizard, "ImportExportAdvDataType").SelectedItem);
            Assert.Equal(50, Find<NumericUpDown>(wizard, "ImportExportAdvOutputColumnWidth").Value);

            Click(Find<Button>(wizard, "ImportExportSourceSuggestTypes"));
            Update(wizard);
            Assert.Equal("tinyint", Find<ComboBox>(wizard, "ImportExportAdvDataType").SelectedItem);
            advList.SelectedIndex = 1;
            Update(wizard);
            Assert.Equal("decimal", Find<ComboBox>(wizard, "ImportExportAdvDataType").SelectedItem);
            Assert.Equal(4, Find<NumericUpDown>(wizard, "ImportExportAdvDataPrecision").Value);
            Assert.Equal(2, Find<NumericUpDown>(wizard, "ImportExportAdvDataScale").Value);
            Capture(wizard, theme, "source-advanced", "P-51");

            // Preview tab: Data rows to skip updates the preview grid live.
            tabs.SelectedIndex = 3;
            Update(wizard);
            var previewGrid = Find<ResultGrid>(wizard, "ImportExportSourcePreviewGrid");
            Assert.Equal(3, previewGrid.RowCount);
            Find<NumericUpDown>(wizard, "ImportExportSourceDataRowsToSkip").Value = 1;
            Update(wizard);
            previewGrid = Find<ResultGrid>(wizard, "ImportExportSourcePreviewGrid");
            Assert.Equal(2, previewGrid.RowCount);
            Capture(wizard, theme, "source-preview", "P-51");

            // Suggested types flow through to Select Source Tables and Views -> Edit Mappings...
            Click(next); // -> Choose a Destination (SQL Server Sales)
            await WaitUntilAsync(wizard, () => Find<ComboBox>(wizard, "ImportExportDestinationDatabase").SelectedItem is "Sales");
            Click(next); // -> Select Source Tables and Views
            await WaitUntilAsync(wizard, () => Rows(wizard).Count == 1);
            Click(Find<Button>(wizard, "ImportExportEditMappings"));
            var mappingsDialog = await WaitForAsync(wizard, () => wizard.OwnedWindows.OfType<Window>().SingleOrDefault());
            Assert.Equal(["Id", "Amount", "Customer"], MappingSources(mappingsDialog));
            Assert.Equal(["tinyint", "decimal", "varchar"],
                MappingCells<ComboBox>(mappingsDialog, "ImportExportMapType").Select(b => b.SelectedItem as string));
            Click(FindIn<Button>(mappingsDialog, "ImportExportMappingCancel"));
            await WaitUntilAsync(wizard, () => wizard.OwnedWindows.Count == 0);
            wizard.Close();
        }
        finally
        {
            window.Close();
            directory.Delete(recursive: true);
        }
    }

    private static string[] ComboLabels(ComboBox box) =>
        Assert.IsAssignableFrom<IEnumerable<ComboBoxItem>>(box.ItemsSource)
            .Select(item => item.Content?.ToString() ?? string.Empty)
            .ToArray();
}
