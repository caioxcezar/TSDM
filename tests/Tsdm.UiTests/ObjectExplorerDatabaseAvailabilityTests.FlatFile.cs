using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using Avalonia.Media.Imaging;
using Avalonia.Platform.Storage;
using Avalonia.Styling;
using Tsdm.App;
using Tsdm.Core;
using Xunit;

namespace Tsdm.UiTests;

public partial class ObjectExplorerDatabaseAvailabilityTests
{
    [AvaloniaTheory]
    [InlineData("Light", false)]
    [InlineData("Dark", false)]
    [InlineData("Light", true)]
    public async Task P26_TasksWizardEditsColumnsAndReportsImportOutcome(string theme, bool rejectRow)
    {
        var directory = Directory.CreateTempSubdirectory("tsdm-flat-file-");
        var path = Path.Combine(directory.FullName, "SalesImport.csv");
        await File.WriteAllTextAsync(path, "Id,Description\n2,First\n3,\n", TestContext.Current.CancellationToken);
        var catalog = new FlatFileTestCatalog { RejectRow = rejectRow };
        var session = new AvailabilityFakeSession { FlatFileCatalog = _ => catalog };
        var window = new MainWindow { RequestedThemeVariant = theme == "Light" ? ThemeVariant.Light : ThemeVariant.Dark };
        window.Show();
        try
        {
            var (view, databases) = await ConnectAndExpandDatabasesAsync(window, session);
            var sales = Assert.Single(databases.Children, node => node.DatabaseName == "Sales");
            sales.IsExpanded = true;
            await WaitUntilAsync(window, () => sales.HasCompletedLoad);
            var tables = Assert.Single(sales.Children, node => node.FolderKind == ObjectExplorerFolderKind.Tables);
            tables.IsExpanded = true;
            await WaitUntilAsync(window, () => tables.HasCompletedLoad);
            Assert.Equal(1, session.TableLoads);
            window.Explorer.SelectedNode = sales;
            var action = Assert.Single(GetTasksMenuItems(view, sales), item => item.Name == "ObjectExplorerImportFlatFile");
            action.Command!.Execute(null);
            var wizard = Assert.Single(window.OwnedWindows.OfType<WizardWindow>());
            var steps = Find<StackPanel>("WizardSteps");
            Assert.Equal(["Introduction", "Specify Input File", "Preview Data", "Modify Columns", "Summary", "Results"],
                steps.Children.OfType<Border>().Select(row => Assert.IsType<TextBlock>(row.Child).Text));
            var next = Find<Button>("WizardNext");
            var finish = Find<Button>("WizardFinish");
            Click(next);
            Find<TextBox>("FlatFilePath").Text = path;
            await WaitUntilAsync(wizard, () => next.IsEnabled);
            Click(next);
            Click(next);
            Update(wizard);

            var names = All<TextBox>("FlatFileColumnName");
            var types = All<ComboBox>("FlatFileColumnType");
            var keys = All<CheckBox>("FlatFileColumnKey");
            var nullable = All<CheckBox>("FlatFileColumnNullable");
            Assert.Equal(["Id", "Description"], names.Select(name => name.Text));
            Assert.Equal("tinyint", types[0].Text);
            Assert.False(nullable[0].IsChecked);
            Assert.True(nullable[1].IsChecked);
            names[0].Text = "Description";
            Assert.False(next.IsEnabled);
            names[0].Text = "SaleId";
            types[0].Text = "int";
            types[1].Text = "nvarchar(120)";
            var allNullable = Find<CheckBox>("FlatFileAllNullable");
            allNullable.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Assert.All(nullable, box => Assert.True(box.IsChecked));
            keys[0].IsChecked = true;
            Assert.False(nullable[0].IsEnabled);
            allNullable.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Assert.All(nullable, box => Assert.False(box.IsChecked));
            nullable[1].IsChecked = !rejectRow;
            Assert.True(next.IsEnabled);
            Assert.False(finish.IsEnabled);
            Capture("modify-columns");

            Click(next);
            Assert.True(finish.IsEnabled);
            Assert.False(next.IsEnabled);
            var summary = wizard.GetLogicalDescendants().OfType<TextBlock>().Select(text => text.Text).ToArray();
            Assert.Contains("Server: srv01", summary);
            Assert.Contains("Database: Sales", summary);
            Assert.Contains("Table: dbo.SalesImport", summary);
            Assert.Contains($"File: {path}", summary);
            Click(Find<Button>("WizardPrevious"));
            Assert.Equal("SaleId", All<TextBox>("FlatFileColumnName")[0].Text);
            Click(next);
            Click(finish);
            await WaitUntilAsync(wizard, () => finish.IsEnabled);
            var request = Assert.IsType<FlatFileImportRequest>(catalog.ImportRequest);
            Assert.Equal("dbo", request.Schema);
            Assert.Equal("SalesImport", request.Table);
            Assert.Equal(path, request.Path);
            Assert.Equal([new("SaleId", "int", false, true), new("Description", "nvarchar(120)", !rejectRow, false)], request.Columns);
            if (rejectRow)
            {
                var error = Assert.Single(wizard.GetLogicalDescendants().OfType<HyperlinkButton>(), link =>
                    link.Content is string label && label.Contains("Error", StringComparison.Ordinal));
                Click(error);
                var dialog = Assert.Single(wizard.OwnedWindows.OfType<ErrorDialog>());
                Assert.Contains(dialog.GetLogicalDescendants().OfType<TextBlock>(), text =>
                    text.Text?.Contains("Data row 2 could not be loaded", StringComparison.Ordinal) == true);
                dialog.Close();
                Assert.Equal(1, session.TableLoads);
            }
            else
            {
                Assert.Contains(wizard.GetLogicalDescendants().OfType<TextBlock>(), text => text.Text == "✓  Success");
                Assert.Equal("Rows processed: 2", Find<TextBlock>("WizardProgressDetail").Text);
                await WaitUntilAsync(wizard, () => session.TableLoads == 2);
                Capture("results");
            }
            Click(finish);

            T Find<T>(string name) where T : Control => Assert.Single(All<T>(name));
            T[] All<T>(string name) where T : Control =>
                wizard.GetLogicalDescendants().OfType<T>().Where(control => control.Name == name).ToArray();

            void Capture(string page)
            {
                if (rejectRow || Environment.GetEnvironmentVariable("TSDM_CAPTURE_P26_DIR") is not { Length: > 0 } outputDir)
                    return;

                Directory.CreateDirectory(outputDir);
                Update(wizard);
                using var bitmap = new RenderTargetBitmap(new PixelSize((int)wizard.Width, (int)wizard.Height), new Vector(96, 96));
                bitmap.Render(wizard);
                bitmap.Save(Path.Combine(outputDir, $"P-26-{page}-{theme.ToLowerInvariant()}.png"), new PngBitmapEncoderOptions());
            }
        }
        finally
        {
            window.Close();
            directory.Delete(recursive: true);
        }

        static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
    }

    [AvaloniaTheory]
    [InlineData("Light", ';')]
    [InlineData("Dark", '\t')]
    public async Task P25_BrowseDefaultsTableName_ExistingNameBlocksNext_PreviewShowsFirst50Rows(string theme, char delimiter)
    {
        var catalog = new FlatFileTestCatalog();
        var session = new AvailabilityFakeSession
        {
            FlatFileCatalog = database =>
            {
                Assert.Equal("Sales", database);
                return catalog;
            }
        };
        var directory = Directory.CreateTempSubdirectory("tsdm-flat-file-");
        var path = Path.Combine(directory.FullName, "Orders.csv");
        var rows = Enumerable.Range(1, 54).Select(row => FormattableString.Invariant(
            $"{row}{delimiter}Order {row:D2}{delimiter}{(row % 2 == 0 ? "Open" : "Shipped")}"));
        await File.WriteAllLinesAsync(path, [$"Id{delimiter}Description{delimiter}Status", .. rows],
            TestContext.Current.CancellationToken);

        var window = new MainWindow { RequestedThemeVariant = theme == "Light" ? ThemeVariant.Light : ThemeVariant.Dark };
        window.PickFlatFile = async options =>
        {
            Assert.Equal(["*.csv", "*.txt"], options.FileTypeFilter![0].Patterns);
            return [Assert.IsAssignableFrom<IStorageFile>(await window.StorageProvider.TryGetFileFromPathAsync(path))];
        };
        window.Show();
        try
        {
            var (view, databases) = await ConnectAndExpandDatabasesAsync(window, session);
            var sales = Assert.Single(databases.Children, node => node.DatabaseName == "Sales");
            var archive = Assert.Single(databases.Children, node => node.DatabaseName == "Archive");
            window.Explorer.SelectedNode = archive;
            Assert.False(Assert.Single(GetTasksMenuItems(view, archive), item => item.Name == "ObjectExplorerImportFlatFile").IsEnabled);
            window.Explorer.SelectedNode = sales;
            var action = Assert.Single(GetTasksMenuItems(view, sales), item => item.Name == "ObjectExplorerImportFlatFile");
            Assert.True(action.IsEnabled);
            action.Command!.Execute(null);
            var wizard = Assert.Single(window.OwnedWindows.OfType<WizardWindow>());
            Assert.Equal("Import Flat File 'Sales'", wizard.Title);
            var next = Find<Button>(wizard, "WizardNext");
            Click(next);

            var schema = Find<ComboBox>(wizard, "FlatFileSchema");
            Assert.Equal("dbo", schema.SelectedItem);
            Click(Find<Button>(wizard, "FlatFileBrowse"));
            var table = Find<TextBox>(wizard, "FlatFileTableName");
            await WaitUntilAsync(wizard, () => table.Text == "Orders");
            Assert.False(next.IsEnabled);
            await WaitUntilAsync(wizard, () =>
                Find<TextBlock>(wizard, "FlatFileNameStatus").Text == "This table name is unavailable in the selected schema.");
            Assert.False(next.IsEnabled);

            // A late answer from an abandoned check leaves the latest destination valid.
            schema.SelectedItem = "incoming";
            await WaitUntilAsync(wizard, () => catalog.PendingCheckStarted);
            table.Text = "Orders_Import";
            await WaitUntilAsync(wizard, () => next.IsEnabled);
            catalog.PendingCheck.SetResult(false);
            Update(wizard);
            Assert.True(next.IsEnabled);

            Click(next);
            Update(wizard);
            var grid = Assert.IsType<ResultGrid>(Find<ContentControl>(wizard, "FlatFilePreview").Content);
            Assert.Equal(["Id", "Description", "Status"], grid.Columns);
            Assert.Equal(50, grid.RowCount);
            var data = grid.CreatePrintSource().Grid!;
            Assert.Equal(["1", "Order 01", "Shipped"], data.ReadRow(0));
            Assert.Equal(["50", "Order 50", "Open"], data.ReadRow(49));

            if (Environment.GetEnvironmentVariable("TSDM_CAPTURE_P25_DIR") is { Length: > 0 } outputDir)
            {
                Directory.CreateDirectory(outputDir);
                using var bitmap = new RenderTargetBitmap(new PixelSize((int)wizard.Width, (int)wizard.Height), new Vector(96, 96));
                bitmap.Render(wizard);
                bitmap.Save(Path.Combine(outputDir, $"P-25-{theme.ToLowerInvariant()}.png"), new PngBitmapEncoderOptions());
            }

            Click(Find<Button>(wizard, "WizardPrevious"));
            Find<TextBox>(wizard, "FlatFilePath").Text = Path.Combine(directory.FullName, "Missing.csv");
            Assert.False(next.IsEnabled);
            await WaitUntilAsync(wizard, () => Find<TextBlock>(wizard, "FlatFileFileStatus").Text
                == "The file could not be read. Check the path and access permissions.");
            Assert.False(next.IsEnabled);
            wizard.Close();
        }
        finally
        {
            window.Close();
            directory.Delete(recursive: true);
        }

        static T Find<T>(WizardWindow wizard, string name) where T : Control =>
            Assert.Single(wizard.GetLogicalDescendants().OfType<T>(), control => control.Name == name);

        static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
    }

    private sealed class FlatFileTestCatalog : IFlatFileCatalog
    {
        public FlatFileImportRequest? ImportRequest { get; private set; }
        public bool RejectRow { get; init; }
        public TaskCompletionSource<bool> PendingCheck { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public bool PendingCheckStarted { get; private set; }

        public Task<IReadOnlyList<string>> ReadSchemasAsync(CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<string>>(["dbo", "incoming"]);

        public Task<bool> IsTableNameAvailableAsync(string schema, string table, CancellationToken cancellationToken)
        {
            if (schema == "incoming" && table == "Orders")
            {
                PendingCheckStarted = true;
                return PendingCheck.Task;
            }

            return Task.FromResult(table != "Orders");
        }

        public Task ImportAsync(FlatFileImportRequest request, Action<long> reportRows, CancellationToken cancellationToken)
        {
            ImportRequest = request;
            if (RejectRow)
                throw new FlatFileRowException(2, ["3", ""]);
            reportRows(2);
            return Task.CompletedTask;
        }
    }
}
