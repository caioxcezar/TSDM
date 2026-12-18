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
    }
}
