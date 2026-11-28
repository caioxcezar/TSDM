using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Tsdm.App;
using Tsdm.Core;
using Xunit;

namespace Tsdm.UiTests;

public class TablePropertiesDialogTests
{
    private static readonly TableGeneralProperties SampleGeneral = new(
        Database: "Sales",
        Server: "sql-prod-01",
        User: "sa",
        CreatedDate: new DateTime(2026, 11, 16, 13, 50, 22),
        Name: "Customers",
        Schema: "dbo",
        IsSystemObject: false,
        AnsiNulls: true,
        QuotedIdentifier: true,
        LockEscalation: "TABLE",
        IsReplicated: false);

    private static readonly TableStorageProperties SampleNonPartitionedStorage = new(
        IsPartitioned: false,
        CompressionType: "ROW",
        PageCompressedPartitions: [],
        UncompressedPartitions: [],
        RowCompressedPartitions: [],
        TextFilegroup: "PRIMARY",
        Filegroup: "PRIMARY",
        FilestreamFilegroup: null,
        IsVardecimalEnabled: false,
        RowCount: 1250,
        DataSpaceKb: 64,
        IndexSpaceKb: 24);

    private static readonly TableStorageProperties SamplePartitionedStorage = new(
        IsPartitioned: true,
        CompressionType: null,
        PageCompressedPartitions: [1, 2],
        UncompressedPartitions: [4],
        RowCompressedPartitions: [3],
        TextFilegroup: null,
        Filegroup: null,
        FilestreamFilegroup: null,
        IsVardecimalEnabled: false,
        RowCount: 50000,
        DataSpaceKb: 1024,
        IndexSpaceKb: 256,
        PartitionColumn: "OrderDate",
        PartitionScheme: "ps_OrderDate",
        NumberOfPartitions: 4,
        FilestreamPartitionScheme: null);

    [AvaloniaFact]
    public async Task DLG006_1_And_2_TablePropertiesOpensWithDocumentedPagesAndGeneralRows()
    {
        var session = new FakeTablePropertiesSession(SampleGeneral, SampleNonPartitionedStorage);
        var dialog = CreateDialog(session);
        dialog.Show();
        try
        {
            await IdleAsync();

            Assert.Equal("Table Properties - Customers", dialog.Title);

            var pageList = Find<ListBox>(dialog, "TaskPages");
            var titles = pageList.Items.Cast<TaskDialogPage<ITablePropertiesSession>>()
                .Select(p => p.Title)
                .ToArray();
            Assert.Equal(
                ["General", "Permissions", "Change Tracking", "Storage", "Extended Properties"],
                titles);

            // Storage is lazy-loaded: not queried until Storage page is selected.
            Assert.Equal(1, session.LoadGeneralCount);
            Assert.Equal(0, session.LoadStorageCount);

            var generalPage = Assert.IsType<TablePropertiesGeneralPage>(Find<ContentControl>(dialog, "TaskPageContent").Content);
            var byLabel = generalPage.Entries.ToDictionary(e => e.Label, e => e.Value, StringComparer.Ordinal);
            Assert.Equal("Sales", byLabel["Database"]);
            Assert.Equal("sql-prod-01", byLabel["Server"]);
            Assert.Equal("sa", byLabel["User"]);
            Assert.False(string.IsNullOrWhiteSpace(byLabel["Created date"]));
            Assert.Equal("Customers", byLabel["Name"]);
            Assert.Equal("dbo", byLabel["Schema"]);
            Assert.Equal("False", byLabel["System object"]);
            Assert.Equal("True", byLabel["ANSI NULLs"]);
            Assert.Equal("True", byLabel["Quoted identifier"]);
            Assert.Equal("TABLE", byLabel["Lock Escalation"]);
            Assert.Equal("False", byLabel["Table is replicated"]);
        }
        finally
        {
            dialog.Close();
        }
    }

    [AvaloniaFact]
    public async Task DLG006_3_4_And_5_StorageShowsSpaceCompressionFilegroupAndHidesPartitioningForNonPartitionedTable()
    {
        var session = new FakeTablePropertiesSession(SampleGeneral, SampleNonPartitionedStorage);
        var dialog = CreateDialog(session);
        dialog.Show();
        try
        {
            await IdleAsync();

            var pageList = Find<ListBox>(dialog, "TaskPages");
            pageList.SelectedIndex = 3; // Storage
            await IdleAsync();

            Assert.Equal(1, session.LoadStorageCount);

            var storagePage = Assert.IsType<TablePropertiesStoragePage>(Find<ContentControl>(dialog, "TaskPageContent").Content);
            var byLabel = storagePage.Entries.ToDictionary(e => e.Label, e => e.Value, StringComparer.Ordinal);
            Assert.Equal("Row", byLabel["Compression type"]);
            Assert.Equal("PRIMARY", byLabel["Filegroup"]);
            Assert.Equal("False", byLabel["Table is partitioned"]);
            Assert.Equal("1250", byLabel["Row count"]);
            Assert.Equal("0.063 MB", byLabel["Data space"]);
            Assert.Equal("0.023 MB", byLabel["Index space"]);

            Assert.DoesNotContain("Partition column", byLabel.Keys);
            Assert.DoesNotContain("Partition scheme", byLabel.Keys);
            Assert.DoesNotContain("Number of partitions", byLabel.Keys);
            Assert.DoesNotContain("FILESTREAM partition scheme", byLabel.Keys);
        }
        finally
        {
            dialog.Close();
        }
    }

    [AvaloniaFact]
    public async Task DLG006_5_StorageShowsPartitioningRowsForPartitionedTable()
    {
        var session = new FakeTablePropertiesSession(SampleGeneral, SamplePartitionedStorage);
        var dialog = CreateDialog(session);
        dialog.Show();
        try
        {
            await IdleAsync();

            var pageList = Find<ListBox>(dialog, "TaskPages");
            pageList.SelectedIndex = 3; // Storage
            await IdleAsync();

            var storagePage = Assert.IsType<TablePropertiesStoragePage>(Find<ContentControl>(dialog, "TaskPageContent").Content);
            var byLabel = storagePage.Entries.ToDictionary(e => e.Label, e => e.Value, StringComparer.Ordinal);
            Assert.Equal("True", byLabel["Table is partitioned"]);
            Assert.Equal("OrderDate", byLabel["Partition column"]);
            Assert.Equal("ps_OrderDate", byLabel["Partition scheme"]);
            Assert.Equal("4", byLabel["Number of partitions"]);
            Assert.Equal("1, 2", byLabel["Partitions using page compression"]);
            Assert.Equal("4", byLabel["Partitions not compressed"]);
            Assert.Equal("3", byLabel["Partitions using row compression"]);
            Assert.DoesNotContain("Compression type", byLabel.Keys);
        }
        finally
        {
            dialog.Close();
        }
    }

    [AvaloniaFact]
    public async Task DLG006_7_AllNonEditableRowsAreGrayAndCannotBeChanged()
    {
        var session = new FakeTablePropertiesSession(SampleGeneral, SampleNonPartitionedStorage);
        var dialog = CreateDialog(session);
        dialog.Show();
        try
        {
            await IdleAsync();

            var generalGrid = Find<PropertyGrid>(dialog, "TablePropertiesGeneralGrid");
            var nameBox = generalGrid.GetVisualDescendants()
                .OfType<TextBox>()
                .Single(tb => AutomationProperties.GetName(tb) == "Name");
            Assert.True(nameBox.IsReadOnly);
            var gray = Assert.IsAssignableFrom<ISolidColorBrush>(nameBox.Foreground).Color;
            Assert.Equal(gray.R, gray.G);
            Assert.Equal(gray.G, gray.B);

            nameBox.Focus();
            dialog.KeyTextInput("Modified");
            Assert.Equal("Customers", nameBox.Text);

            var pageList = Find<ListBox>(dialog, "TaskPages");
            pageList.SelectedIndex = 3; // Storage
            await IdleAsync();

            var storageGrid = Find<PropertyGrid>(dialog, "TablePropertiesStorageGrid");
            var storageBoxes = storageGrid.GetVisualDescendants().OfType<TextBox>().ToArray();
            Assert.NotEmpty(storageBoxes);
            foreach (var box in storageBoxes)
            {
                Assert.True(box.IsReadOnly);
                var color = Assert.IsAssignableFrom<ISolidColorBrush>(box.Foreground).Color;
                Assert.Equal(color.R, color.G);
                Assert.Equal(color.G, color.B);
            }
        }
        finally
        {
            dialog.Close();
        }
    }

    [AvaloniaFact]
    public async Task DLG006_StorageLoadIsCancelableBySwitchingAway()
    {
        var storageStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var storageCanceled = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var session = new FakeTablePropertiesSession(SampleGeneral, SampleNonPartitionedStorage)
        {
            OnLoadStorage = async token =>
            {
                storageStarted.TrySetResult();
                try
                {
                    await Task.Delay(Timeout.InfiniteTimeSpan, token);
                }
                catch (OperationCanceledException)
                {
                    storageCanceled.TrySetResult();
                    throw;
                }
            }
        };

        var dialog = CreateDialog(session);
        dialog.Show();
        try
        {
            await IdleAsync();

            var pageList = Find<ListBox>(dialog, "TaskPages");
            pageList.SelectedIndex = 3; // Storage
            await storageStarted.Task.WaitAsync(TimeSpan.FromSeconds(5));
            await IdleAsync();

            // Page list stays enabled during page load so user can switch away to cancel.
            Assert.True(pageList.IsEnabled);
            var progress = Find<ProgressBar>(dialog, "TaskProgressBar");
            Assert.True(progress.IsVisible);

            pageList.SelectedIndex = 0; // Switch back to General
            await storageCanceled.Task.WaitAsync(TimeSpan.FromSeconds(5));
            await IdleAsync();

            Assert.IsType<TablePropertiesGeneralPage>(Find<ContentControl>(dialog, "TaskPageContent").Content);
        }
        finally
        {
            dialog.Close();
        }
    }

    [AvaloniaFact]
    public async Task DLG006_OkWithNoChangesExecutesNothingAndLockEscalationEditAppliesAlterTable()
    {
        var unchangedSession = new FakeTablePropertiesSession(SampleGeneral, SampleNonPartitionedStorage);
        var unchangedDialog = CreateDialog(unchangedSession);
        unchangedDialog.Show();
        try
        {
            await IdleAsync();
            Click(Find<Button>(unchangedDialog, "TaskOK"));
            await IdleAsync();
            Assert.Empty(unchangedSession.AppliedBatches);
        }
        finally
        {
            unchangedDialog.Close();
        }

        var editedSession = new FakeTablePropertiesSession(SampleGeneral, SampleNonPartitionedStorage);
        var editedDialog = CreateDialog(editedSession);
        editedDialog.Show();
        try
        {
            await IdleAsync();
            var generalPage = Assert.IsType<TablePropertiesGeneralPage>(Find<ContentControl>(editedDialog, "TaskPageContent").Content);
            var lockEscalation = generalPage.Entries.Single(e => e.Id == "LockEscalation");
            lockEscalation.Value = "AUTO";

            Click(Find<Button>(editedDialog, "TaskOK"));
            await IdleAsync();

            Assert.Contains(
                editedSession.AppliedBatches,
                b => b.Contains("ALTER TABLE [dbo].[Customers] SET (LOCK_ESCALATION = AUTO);", StringComparison.Ordinal));
        }
        finally
        {
            editedDialog.Close();
        }
    }

    [AvaloniaFact]
    public async Task DLG006_1_ObjectExplorerTablePropertiesOpensTablePropertiesDialog()
    {
        var window = new MainWindow()
        {
            OpenTablePropertiesSession = (_, db, schema, table, _) => Task.FromResult(
                new TaskDialogSession<ITablePropertiesSession>(
                    new FakeTablePropertiesSession(
                        SampleGeneral with { Database = db, Schema = schema, Name = table },
                        SampleNonPartitionedStorage),
                    new TaskDialogConnection("sql-prod-01", "sa", "16.0", "Developer", 55, "SqlLogin", "Mandatory", "SQL_Latin1_General_CP1_CI_AS"),
                    CanAlter: true))
        };

        window.Show();
        try
        {
            var (serverRoot, _) = window.Explorer.ConnectServer(new FakeTableExplorerConnection());
            var databasesFolder = serverRoot.Children.Single(c => c.FolderKind == ObjectExplorerFolderKind.Databases);
            await window.Explorer.ExpandNodeAsync(databasesFolder);
            await IdleAsync();

            var dbNode = databasesFolder.Children.Single(c => c.FolderKind == ObjectExplorerFolderKind.Database);
            await window.Explorer.ExpandNodeAsync(dbNode);
            await IdleAsync();

            var tablesFolder = dbNode.Children.Single(c => c.FolderKind == ObjectExplorerFolderKind.Tables);
            await window.Explorer.ExpandNodeAsync(tablesFolder);
            await IdleAsync();

            var tableNode = tablesFolder.Children.Single(c => c.Kind == ObjectExplorerNodeKind.Table);
            window.Explorer.SelectedNode = tableNode;
            await IdleAsync();

            window.Commands["NodeProperties"].Execute(null);
            await IdleAsync();

            var dialog = Assert.Single(window.OwnedWindows.OfType<TaskDialogWindow<ITablePropertiesSession>>());
            Assert.Equal("Table Properties - Customers", dialog.Title);
            dialog.Close();
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task DLG006_RendersTablePropertiesGeneralAndStorageInLightAndDarkThemes(bool dark)
    {
        var previousTheme = Application.Current!.RequestedThemeVariant;
        Application.Current.RequestedThemeVariant = dark ? ThemeVariant.Dark : ThemeVariant.Light;
        try
        {
            var session = new FakeTablePropertiesSession(SampleGeneral, SampleNonPartitionedStorage);
            var dialog = CreateDialog(session);
            dialog.Show();
            try
            {
                await IdleAsync();

                var directory = Environment.GetEnvironmentVariable("TSDM_D14_CAPTURE_DIR");
                if (!string.IsNullOrWhiteSpace(directory))
                {
                    Directory.CreateDirectory(directory);
                    dialog.UpdateLayout();
                    using var generalBmp = new RenderTargetBitmap(PixelSize.FromSize(dialog.ClientSize, 1), new Vector(96, 96));
                    generalBmp.Render(dialog);
                    generalBmp.Save(Path.Combine(directory, $"D-14-general-{(dark ? "dark" : "light")}.png"),
                        new PngBitmapEncoderOptions());

                    var pageList = Find<ListBox>(dialog, "TaskPages");
                    pageList.SelectedIndex = 3; // Storage
                    await IdleAsync();
                    dialog.UpdateLayout();
                    using var storageBmp = new RenderTargetBitmap(PixelSize.FromSize(dialog.ClientSize, 1), new Vector(96, 96));
                    storageBmp.Render(dialog);
                    storageBmp.Save(Path.Combine(directory, $"D-14-storage-{(dark ? "dark" : "light")}.png"),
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
            Application.Current.RequestedThemeVariant = previousTheme;
        }
    }

    private static TaskDialogWindow<ITablePropertiesSession> CreateDialog(
        FakeTablePropertiesSession session,
        bool canAlter = true)
    {
        return TablePropertiesDialog.Create(
            ((DesktopApp)Application.Current!).Language,
            "sql-prod-01",
            "sa",
            session.General.Name,
            openSession: _ => Task.FromResult(new TaskDialogSession<ITablePropertiesSession>(
                session,
                new TaskDialogConnection("sql-prod-01", "sa", "16.0.4150.1", "Developer Edition", 52, "SqlLogin", "Mandatory", "SQL_Latin1_General_CP1_CI_AS"),
                canAlter)));
    }

    private static T Find<T>(Visual root, string name) where T : Control =>
        root.GetVisualDescendants().OfType<T>().Single(c => c.Name == name);

    private static void Click(Button button) =>
        button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

    private static async Task IdleAsync()
    {
        for (var i = 0; i < 6; i++)
        {
            Dispatcher.UIThread.RunJobs();
            await Task.Yield();
        }
    }

    private sealed class FakeTablePropertiesSession(
        TableGeneralProperties general,
        TableStorageProperties storage) : ITablePropertiesSession
    {
        public TableGeneralProperties General { get; } = general;
        public TableStorageProperties Storage { get; } = storage;
        public int LoadGeneralCount { get; private set; }
        public int LoadStorageCount { get; private set; }
        public List<string> AppliedBatches { get; } = [];
        public Func<CancellationToken, Task>? OnLoadStorage { get; init; }

        public Task<TableGeneralProperties> LoadGeneralAsync(CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            LoadGeneralCount++;
            return Task.FromResult(General);
        }

        public async Task<TableStorageProperties> LoadStorageAsync(CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            LoadStorageCount++;
            if (OnLoadStorage is not null)
                await OnLoadStorage(cancellationToken);
            return Storage;
        }

        public Task ApplyBatchesAsync(IReadOnlyList<string> batches, CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            AppliedBatches.AddRange(batches);
            return Task.CompletedTask;
        }

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }

    private sealed class FakeTableExplorerConnection : IObjectExplorerConnection
    {
        public ConnectionProfile Profile { get; } = new("sql-prod-01", "sa");
        public ServerFacts Facts { get; } = new("sql-prod-01", "16.0.4150.1", "sa");

        public Task<ServerFacts> RefreshFactsAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(Facts);

        public Task LoadChildrenAsync(
            ObjectExplorerNode node,
            Action<ObjectExplorerNodeDescriptor> onChild,
            CancellationToken cancellationToken = default)
        {
            if (node.FolderKind == ObjectExplorerFolderKind.Databases)
            {
                var entry = new DatabaseCatalogEntry("Sales", 5, "ONLINE", false, "MULTI_USER");
                foreach (var child in ObjectExplorerDatabases.CreateDatabasesFolderChildren([entry]))
                    onChild(child);
            }
            else if (node.FolderKind == ObjectExplorerFolderKind.Database)
            {
                onChild(new ObjectExplorerNodeDescriptor(
                    Key: "folder:Tables",
                    Text: "Tables",
                    Kind: ObjectExplorerNodeKind.Folder,
                    FolderKind: ObjectExplorerFolderKind.Tables,
                    HasLazyChildren: true,
                    DatabaseName: "Sales"));
            }
            else if (node.FolderKind == ObjectExplorerFolderKind.Tables)
            {
                onChild(new ObjectExplorerNodeDescriptor(
                    Key: "table:dbo.Customers",
                    Text: "dbo.Customers",
                    Kind: ObjectExplorerNodeKind.Table,
                    FolderKind: ObjectExplorerFolderKind.Table,
                    HasLazyChildren: true,
                    DatabaseName: "Sales",
                    SchemaName: "dbo",
                    ObjectName: "Customers"));
            }

            return Task.CompletedTask;
        }

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
