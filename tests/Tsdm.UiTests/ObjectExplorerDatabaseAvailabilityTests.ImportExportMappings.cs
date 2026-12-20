using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.LogicalTree;
using Avalonia.Media.Imaging;
using Avalonia.Styling;
using Tsdm.App;
using Tsdm.Core;
using Xunit;

namespace Tsdm.UiTests;

public partial class ObjectExplorerDatabaseAvailabilityTests
{
    [AvaloniaTheory]
    [InlineData("Light")]
    [InlineData("Dark")]
    public async Task P2010_6_ColumnMappingsCanIgnoreAColumn_TheColumnIsNotCopied(string theme)
    {
        using var settings = new ImportExportSettingsScope();
        var catalogs = MappingCatalogs();
        var window = new MainWindow
        {
            RequestedThemeVariant = theme == "Light" ? ThemeVariant.Light : ThemeVariant.Dark,
            ListImportExportDatabases = (_, _, _) => Task.FromResult<IReadOnlyList<string>>(["Archive", "Sales"]),
            OpenImportExportCatalog = (options, _) => catalogs[options.Database]
        };
        window.Show();
        try
        {
            var wizard = await OpenTablesPageAsync(window);
            var rows = Rows(wizard);
            var edit = Find<Button>(wizard, "ImportExportEditMappings");
            // Edit Mappings... needs a checked source with a [schema].[table] destination.
            Assert.False(edit.IsEnabled);
            rows[0].Selected.IsChecked = true;
            Update(wizard);
            Assert.True(edit.IsEnabled);

            Click(edit);
            var dialog = await WaitForAsync(wizard, () => wizard.OwnedWindows.OfType<Window>().SingleOrDefault());
            Assert.Equal("Column Mappings", dialog.Title);
            Assert.Equal("[Sales].[Customer]", FindIn<TextBlock>(dialog, "ImportExportMappingSourceName").Text);
            Assert.Equal("[Sales].[Customer]", FindIn<TextBlock>(dialog, "ImportExportMappingDestinationName").Text);
            // A new destination table: Create destination table is selected and Edit SQL... is enabled.
            Assert.True(FindIn<RadioButton>(dialog, "ImportExportMappingCreate").IsChecked);
            Assert.False(FindIn<RadioButton>(dialog, "ImportExportMappingDeleteRows").IsEnabled);
            Assert.False(FindIn<RadioButton>(dialog, "ImportExportMappingAppendRows").IsEnabled);
            Assert.False(FindIn<CheckBox>(dialog, "ImportExportMappingDropRecreate").IsEnabled);
            Assert.True(FindIn<Button>(dialog, "ImportExportEditSql").IsEnabled);
            Assert.Equal(["CustomerID", "AccountNumber", "Name"], MappingSources(dialog));
            Assert.Equal(["CustomerID", "AccountNumber", "Name"], MappingDestinations(dialog).Select(box => box.Text));
            Assert.Equal(["int", "varchar", "nvarchar"], MappingCells<ComboBox>(dialog, "ImportExportMapType")
                .Select(box => box.SelectedItem as string));
            Assert.Equal(["", "10", "50"], MappingCells<TextBox>(dialog, "ImportExportMapSize").Select(box => box.Text));

            // P2-010 #6: set AccountNumber to <ignore>; it leaves the generated CREATE TABLE.
            MappingDestinations(dialog)[1].Text = "<ignore>";
            Update(dialog);
            Assert.False(MappingCells<ComboBox>(dialog, "ImportExportMapType")[1].IsEnabled);
            Assert.Equal("", MappingCells<TextBox>(dialog, "ImportExportMapSize")[1].Text);
            Assert.True(FindIn<Button>(dialog, "ImportExportMappingOk").IsEnabled);
            CaptureWindow(dialog, theme, "mappings");

            Click(FindIn<Button>(dialog, "ImportExportEditSql"));
            var sqlDialog = await WaitForAsync(dialog, () => dialog.OwnedWindows.SingleOrDefault());
            Assert.Equal("Create Table SQL Statement", sqlDialog.Title);
            var statement = FindIn<TextBox>(sqlDialog, "ImportExportCreateTableSql");
            Assert.Equal("CREATE TABLE [Sales].[Customer] (\n    [CustomerID] int NOT NULL,\n    [Name] nvarchar(50) NULL\n)",
                statement.Text);
            CaptureWindow(sqlDialog, theme, "create-table");
            // An edited statement is kept; Auto Generate restores the generated one.
            statement.Text = "CREATE TABLE [Sales].[Customer] ([CustomerID] int NOT NULL PRIMARY KEY, [Name] nvarchar(50) NULL)";
            Click(FindIn<Button>(sqlDialog, "ImportExportAutoGenerate"));
            Assert.DoesNotContain("PRIMARY KEY", statement.Text, StringComparison.Ordinal);
            Click(FindIn<Button>(sqlDialog, "ImportExportCreateTableCancel"));
            await WaitUntilAsync(dialog, () => dialog.OwnedWindows.Count == 0);

            Click(FindIn<Button>(dialog, "ImportExportMappingOk"));
            await WaitUntilAsync(wizard, () => wizard.OwnedWindows.Count == 0);

            // The accepted mapping is kept for the row: reopening shows the column still ignored, without reading
            // the columns again.
            Click(edit);
            dialog = await WaitForAsync(wizard, () => wizard.OwnedWindows.OfType<Window>().SingleOrDefault());
            Assert.Equal(["CustomerID", "<ignore>", "Name"], MappingDestinations(dialog).Select(box => box.Text));
            Assert.Single(catalogs["Sales"].Described);
            Click(FindIn<Button>(dialog, "ImportExportMappingCancel"));
            await WaitUntilAsync(wizard, () => wizard.OwnedWindows.Count == 0);

            // Another destination starts from that table's defaults.
            rows[0].Destination.Text = "[dbo].[CustomerCopy]";
            Update(wizard);
            Click(edit);
            dialog = await WaitForAsync(wizard, () => wizard.OwnedWindows.OfType<Window>().SingleOrDefault());
            Assert.Equal(["CustomerID", "AccountNumber", "Name"], MappingDestinations(dialog).Select(box => box.Text));
            Click(FindIn<Button>(dialog, "ImportExportMappingCancel"));
            await WaitUntilAsync(wizard, () => wizard.OwnedWindows.Count == 0);
            wizard.Close();
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task P2010_ColumnMappingsForAnExistingTableMapByNameAndAppend()
    {
        using var settings = new ImportExportSettingsScope();
        var catalogs = MappingCatalogs();
        var window = new MainWindow
        {
            ListImportExportDatabases = (_, _, _) => Task.FromResult<IReadOnlyList<string>>(["Archive", "Sales"]),
            OpenImportExportCatalog = (options, _) => catalogs[options.Database]
        };
        window.Show();
        try
        {
            var wizard = await OpenTablesPageAsync(window);
            var rows = Rows(wizard);
            rows[1].Selected.IsChecked = true;
            Update(wizard);
            Click(Find<Button>(wizard, "ImportExportEditMappings"));
            var dialog = await WaitForAsync(wizard, () => wizard.OwnedWindows.OfType<Window>().SingleOrDefault());

            Assert.Equal("[dbo].[orders]", FindIn<TextBlock>(dialog, "ImportExportMappingDestinationName").Text);
            Assert.False(FindIn<RadioButton>(dialog, "ImportExportMappingCreate").IsEnabled);
            Assert.True(FindIn<RadioButton>(dialog, "ImportExportMappingAppendRows").IsChecked);
            Assert.True(FindIn<RadioButton>(dialog, "ImportExportMappingDeleteRows").IsEnabled);
            Assert.False(FindIn<Button>(dialog, "ImportExportEditSql").IsEnabled);
            // Columns map by name without case; a source column the table lacks is ignored. The computed column is
            // not offered as a destination.
            var destinations = MappingDestinations(dialog);
            Assert.Equal(["orderid", "<ignore>"], destinations.Select(box => box.SelectedItem as string));
            Assert.Equal(["<ignore>", "orderid", "Placed"], Assert.IsType<string[]>(destinations[0].ItemsSource));
            Assert.All(MappingCells<ComboBox>(dialog, "ImportExportMapType"), box => Assert.False(box.IsEnabled));

            destinations[1].SelectedItem = "Placed";
            Update(dialog);
            Assert.Equal("datetime2", MappingCells<ComboBox>(dialog, "ImportExportMapType")[1].SelectedItem);
            destinations[0].SelectedItem = "<ignore>";
            destinations[1].SelectedItem = "<ignore>";
            Update(dialog);
            Assert.False(FindIn<Button>(dialog, "ImportExportMappingOk").IsEnabled);
            Assert.Equal("Map at least one column. To skip this source, clear it on Select Source Tables and Views.",
                FindIn<TextBlock>(dialog, "ImportExportMappingStatus").Text);
            Click(FindIn<Button>(dialog, "ImportExportMappingCancel"));
            await WaitUntilAsync(wizard, () => wizard.OwnedWindows.Count == 0);
            Assert.Equal("SELECT * FROM [dbo].[orders];", Assert.Single(catalogs["Archive"].Described).SelectStatement);
            wizard.Close();
        }
        finally
        {
            window.Close();
        }
    }

    private static Dictionary<string, FakeImportExportCatalog> MappingCatalogs() => new()
    {
        ["Sales"] = new([new("Sales", "Customer"), new("dbo", "Orders")], new Dictionary<string, IReadOnlyList<ImportExportColumn>>
        {
            ["SELECT * FROM [Sales].[Customer];"] =
                [new("CustomerID", "int", false, IsIdentity: true), new("AccountNumber", "varchar(10)", true), new("Name", "nvarchar(50)", true)],
            ["SELECT * FROM [dbo].[Orders];"] = [new("OrderID", "int", false), new("Comment", "nvarchar(200)", true)]
        }),
        ["Archive"] = new([new("dbo", "orders")], new Dictionary<string, IReadOnlyList<ImportExportColumn>>
        {
            ["SELECT * FROM [dbo].[orders];"] =
                [new("orderid", "int", false), new("Placed", "datetime2(7)", true), new("Total", "money", true, IsComputed: true)]
        })
    };

    private async Task<WizardWindow> OpenTablesPageAsync(MainWindow window)
    {
        var wizard = await OpenExportWizardAsync(window, new AvailabilityFakeSession());
        var next = Find<Button>(wizard, "WizardNext");
        Click(next);
        await WaitUntilAsync(wizard, () => Find<ComboBox>(wizard, "ImportExportSourceDatabase").SelectedItem is "Sales");
        Click(next);
        Find<ComboBox>(wizard, "ImportExportDestinationProvider").SelectedIndex = 1;
        var destinationDatabase = Find<ComboBox>(wizard, "ImportExportDestinationDatabase");
        await WaitUntilAsync(wizard, () => destinationDatabase.SelectedItem is "Sales");
        destinationDatabase.SelectedItem = "Archive";
        Update(wizard);
        Click(next);
        Click(next);
        await WaitUntilAsync(wizard, () => Rows(wizard).Count == 2);
        return wizard;
    }

    private static T FindIn<T>(Window window, string name) where T : Control =>
        Assert.Single(window.GetLogicalDescendants().OfType<T>(), control => control.Name == name);

    private static T[] MappingCells<T>(Window dialog, string name) where T : Control =>
        dialog.GetLogicalDescendants().OfType<T>().Where(control => control.Name == name).ToArray();

    private static string[] MappingSources(Window dialog) =>
        MappingCells<TextBlock>(dialog, "ImportExportMapSource").Select(text => text.Text ?? string.Empty).ToArray();

    private static ComboBox[] MappingDestinations(Window dialog) => MappingCells<ComboBox>(dialog, "ImportExportMapDestination");

    private static void CaptureWindow(Window dialog, string theme, string page)
    {
        if (Environment.GetEnvironmentVariable("TSDM_CAPTURE_P52_DIR") is not { Length: > 0 } outputDir)
            return;

        Directory.CreateDirectory(outputDir);
        Update(dialog);
        using var bitmap = new RenderTargetBitmap(new PixelSize((int)dialog.Width, (int)dialog.Height), new Vector(96, 96));
        bitmap.Render(dialog);
        bitmap.Save(Path.Combine(outputDir, $"P-52-{page}-{theme.ToLowerInvariant()}.png"), new PngBitmapEncoderOptions());
    }
}
