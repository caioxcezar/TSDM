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

    private static readonly TableChangeTrackingProperties SampleChangeTrackingAvailable = new(
        IsDatabaseEnabled: true,
        HasPrimaryKey: true,
        IsEnabled: false,
        TrackColumnsUpdated: false);

    private static readonly TableChangeTrackingProperties SampleChangeTrackingUnavailable = new(
        IsDatabaseEnabled: false,
        HasPrimaryKey: true,
        IsEnabled: false,
        TrackColumnsUpdated: false);

    private static readonly TableExtendedPropertiesData SampleExtendedProperties = new(
        Database: "Sales",
        Schema: "dbo",
        TableName: "Customers",
        Properties:
        [
            new TableExtendedProperty("MS_Description", "Customer master table")
        ]);

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task D40_TablePermissionsShowsTheSelectedTablesColumns(bool dark)
    {
        var session = new FakeTablePropertiesSession(SampleGeneral, SampleNonPartitionedStorage)
        {
            Permissions = ObjectPermissionsUiChecks.Sample(ObjectPermissionKind.Table)
        };
        var dialog = TablePropertiesDialog.Create(((DesktopApp)Application.Current!).Language, "srv01", "sa", "dbo.Customers",
            _ => Task.FromResult(new TaskDialogSession<ITablePropertiesSession>(session,
                new TaskDialogConnection("srv01", "sa", "16.0", "Developer", 55, "SQL", "TRUE", ""), CanAlter: true)));
        dialog.Show();
        try
        {
            await ObjectPermissionsUiChecks.SelectAsync(dialog, 1);
            ObjectPermissionsUiChecks.VerifyExplicit(dialog, "SELECT");
            var columns = Find<ComboBox>(dialog, "ObjectPermissionColumns");
            Assert.Equal(["Object permissions", "CustomerId", "Name"], columns.Items.Cast<string>());
            ObjectPermissionsUiChecks.Capture(dialog, "table", dark);
        }
        finally
        {
            dialog.Close();
        }
    }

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

    [AvaloniaFact]
    public async Task DLG006_6_AddingExtendedPropertyAndPressingOkStoresItAndScriptShowsSpAddExtendedProperty()
    {
        var session = new FakeTablePropertiesSession(SampleGeneral, SampleNonPartitionedStorage)
        {
            ExtendedProperties = new TableExtendedPropertiesData("Sales", "dbo", "Customers", [])
        };
        string? scriptedSql = null;
        var dialog = CreateDialog(session);
        dialog.OpenScriptInQueryWindow = (sql, _) =>
        {
            scriptedSql = sql;
            return Task.CompletedTask;
        };
        dialog.Show();
        try
        {
            await IdleAsync();

            var pageList = Find<ListBox>(dialog, "TaskPages");
            pageList.SelectedIndex = 4; // Extended Properties
            await IdleAsync();

            Assert.Equal(1, session.LoadExtendedPropertiesCount);
            var extPage = Assert.IsType<TablePropertiesExtendedPropertiesPage>(Find<ContentControl>(dialog, "TaskPageContent").Content);
            Assert.Equal("Sales", Find<TextBox>(extPage, "TablePropertiesExtendedDatabase").Text);
            Assert.Equal("Customers", Find<TextBox>(extPage, "TablePropertiesExtendedTable").Text);

            // Type into the trailing new-row line
            var newNameBox = extPage.GetVisualDescendants()
                .OfType<TextBox>()
                .Single(tb => tb.Name == "ExtendedPropertyName" && tb.PlaceholderText == "*");
            newNameBox.Text = "MS_Description";
            await IdleAsync();

            // Typing promotes the placeholder row and appends a new placeholder row
            Assert.Equal(2, extPage.Model.Rows.Count);
            Assert.True(extPage.Model.Rows[^1].IsPlaceholder);

            var valueBox = extPage.GetVisualDescendants()
                .OfType<TextBox>()
                .First(tb => tb.Name == "ExtendedPropertyValue");
            valueBox.Text = "Stores customer accounts";
            await IdleAsync();

            // Click Script -> must contain sp_addextendedproperty
            var scriptButton = Find<SplitButton>(dialog, "TaskScript");
            scriptButton.RaiseEvent(new RoutedEventArgs(SplitButton.ClickEvent));
            await IdleAsync();

            Assert.NotNull(scriptedSql);
            Assert.Contains("sp_addextendedproperty", scriptedSql, StringComparison.Ordinal);
            Assert.Contains("@name=N'MS_Description'", scriptedSql, StringComparison.Ordinal);
            Assert.Contains("@value=N'Stores customer accounts'", scriptedSql, StringComparison.Ordinal);

            // Press OK -> applies batch to session
            Click(Find<Button>(dialog, "TaskOK"));
            await IdleAsync();

            Assert.Contains(
                session.AppliedBatches,
                b => b.Contains("EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'Stores customer accounts'", StringComparison.Ordinal));
        }
        finally
        {
            dialog.Close();
        }
    }

    [AvaloniaFact]
    public async Task DLG006_8_OkWithNoChangesExecutesNothingAcrossAllPages()
    {
        var session = new FakeTablePropertiesSession(SampleGeneral, SampleNonPartitionedStorage)
        {
            ChangeTracking = SampleChangeTrackingAvailable,
            ExtendedProperties = SampleExtendedProperties
        };
        var scriptOpened = false;
        var dialog = CreateDialog(session);
        dialog.OpenScriptInQueryWindow = (_, _) =>
        {
            scriptOpened = true;
            return Task.CompletedTask;
        };
        dialog.Show();
        try
        {
            await IdleAsync();

            var pageList = Find<ListBox>(dialog, "TaskPages");
            pageList.SelectedIndex = 2; // Change Tracking
            await IdleAsync();
            pageList.SelectedIndex = 4; // Extended Properties
            await IdleAsync();

            // Script with no changes reports no action and does not open a query window
            var scriptButton = Find<SplitButton>(dialog, "TaskScript");
            scriptButton.RaiseEvent(new RoutedEventArgs(SplitButton.ClickEvent));
            await IdleAsync();
            Assert.False(scriptOpened);

            // OK with no changes executes nothing
            Click(Find<Button>(dialog, "TaskOK"));
            await IdleAsync();
            Assert.Empty(session.AppliedBatches);
        }
        finally
        {
            dialog.Close();
        }
    }

    [AvaloniaFact]
    public async Task DLG006_ExtendedPropertiesUpdateDeleteAndValidation()
    {
        var session = new FakeTablePropertiesSession(SampleGeneral, SampleNonPartitionedStorage)
        {
            ExtendedProperties = new TableExtendedPropertiesData(
                "Sales",
                "dbo",
                "Customers",
                [
                    new TableExtendedProperty("MS_Description", "Old description"),
                    new TableExtendedProperty("Owner", "TeamA")
                ])
        };
        var dialog = CreateDialog(session);
        dialog.Show();
        try
        {
            await IdleAsync();

            var pageList = Find<ListBox>(dialog, "TaskPages");
            pageList.SelectedIndex = 4; // Extended Properties
            await IdleAsync();

            var extPage = Assert.IsType<TablePropertiesExtendedPropertiesPage>(Find<ContentControl>(dialog, "TaskPageContent").Content);
            var deleteButton = Find<Button>(extPage, "TablePropertiesExtendedDelete");

            // Selecting placeholder disables Delete; selecting saved row enables Delete
            extPage.Model.SelectedRow = extPage.Model.Rows[^1];
            await IdleAsync();
            Assert.False(deleteButton.IsEnabled);

            extPage.Model.SelectedRow = extPage.Model.Rows[1]; // Owner
            await IdleAsync();
            Assert.True(deleteButton.IsEnabled);

            Click(deleteButton);
            await IdleAsync();
            Assert.DoesNotContain(extPage.Model.Rows, r => r.Name == "Owner");

            // Update existing property value
            extPage.Model.Rows[0].Value = "Updated description";

            // Add duplicate name -> validation blocks OK
            extPage.Model.Rows[^1].Name = "ms_description";
            await IdleAsync();
            Click(Find<Button>(dialog, "TaskOK"));
            await IdleAsync();
            Assert.Empty(session.AppliedBatches);
            Assert.True(Find<TextBlock>(dialog, "TaskValidation").IsVisible);

            // Fix duplicate by removing the invalid row and press OK
            extPage.Model.SelectedRow = extPage.Model.Rows[1];
            Click(deleteButton);
            await IdleAsync();

            Click(Find<Button>(dialog, "TaskOK"));
            await IdleAsync();

            Assert.Contains(session.AppliedBatches, b => b.Contains("sp_dropextendedproperty @name=N'Owner'", StringComparison.Ordinal));
            Assert.Contains(session.AppliedBatches, b => b.Contains("sp_updateextendedproperty @name=N'MS_Description', @value=N'Updated description'", StringComparison.Ordinal));
        }
        finally
        {
            dialog.Close();
        }
    }

    [AvaloniaFact]
    public async Task DLG006_ExtendedPropertiesCaseSensitiveCatalogAllowsCaseVariantAndZeroEditOk()
    {
        var csSession = new FakeTablePropertiesSession(SampleGeneral, SampleNonPartitionedStorage)
        {
            ExtendedProperties = new TableExtendedPropertiesData(
                "SalesCs",
                "dbo",
                "Customers",
                [new TableExtendedProperty("Status", "Active")],
                IsCaseSensitive: true)
        };
        string? scriptedSql = null;
        var addDialog = CreateDialog(csSession);
        addDialog.OpenScriptInQueryWindow = (sql, _) =>
        {
            scriptedSql = sql;
            return Task.CompletedTask;
        };
        addDialog.Show();
        try
        {
            await IdleAsync();
            Find<ListBox>(addDialog, "TaskPages").SelectedIndex = 4; // Extended Properties
            await IdleAsync();

            var extPage = Assert.IsType<TablePropertiesExtendedPropertiesPage>(Find<ContentControl>(addDialog, "TaskPageContent").Content);
            extPage.Model.Rows[^1].Name = "status";
            extPage.Model.Rows[1].Value = "secondary";
            await IdleAsync();

            var scriptButton = Find<SplitButton>(addDialog, "TaskScript");
            scriptButton.RaiseEvent(new RoutedEventArgs(SplitButton.ClickEvent));
            await IdleAsync();
            Assert.NotNull(scriptedSql);
            Assert.Contains("sp_addextendedproperty @name=N'status', @value=N'secondary'", scriptedSql, StringComparison.Ordinal);

            Click(Find<Button>(addDialog, "TaskOK"));
            await IdleAsync();
            Assert.False(Find<TextBlock>(addDialog, "TaskValidation").IsVisible);
            Assert.Contains(csSession.AppliedBatches, b => b.Contains("sp_addextendedproperty @name=N'status', @value=N'secondary'", StringComparison.Ordinal));
        }
        finally
        {
            addDialog.Close();
        }

        // Reopen with both Status and status present -> zero-edit OK and Script execute nothing (DLG-006 #8)
        var bothSession = new FakeTablePropertiesSession(SampleGeneral, SampleNonPartitionedStorage)
        {
            ExtendedProperties = new TableExtendedPropertiesData(
                "SalesCs",
                "dbo",
                "Customers",
                [
                    new TableExtendedProperty("Status", "Active"),
                    new TableExtendedProperty("status", "secondary")
                ],
                IsCaseSensitive: true)
        };
        var scriptOpened = false;
        var reopenDialog = CreateDialog(bothSession);
        reopenDialog.OpenScriptInQueryWindow = (_, _) =>
        {
            scriptOpened = true;
            return Task.CompletedTask;
        };
        reopenDialog.Show();
        try
        {
            await IdleAsync();
            Find<ListBox>(reopenDialog, "TaskPages").SelectedIndex = 4; // Extended Properties
            await IdleAsync();

            var scriptButton = Find<SplitButton>(reopenDialog, "TaskScript");
            scriptButton.RaiseEvent(new RoutedEventArgs(SplitButton.ClickEvent));
            await IdleAsync();
            Assert.False(scriptOpened);

            Click(Find<Button>(reopenDialog, "TaskOK"));
            await IdleAsync();
            Assert.Empty(bothSession.AppliedBatches);
            Assert.False(Find<TextBlock>(reopenDialog, "TaskValidation").IsVisible);
        }
        finally
        {
            reopenDialog.Close();
        }
    }

    [AvaloniaFact]
    public async Task DLG006_ExtendedPropertiesSavedSingleSpacePropertyAllowsZeroEditOkAndValueUpdate()
    {
        var session = new FakeTablePropertiesSession(SampleGeneral, SampleNonPartitionedStorage)
        {
            ExtendedProperties = new TableExtendedPropertiesData(
                "Sales",
                "dbo",
                "Customers",
                [new TableExtendedProperty(" ", "InitialSpaceValue")])
        };
        var zeroEditDialog = CreateDialog(session);
        zeroEditDialog.Show();
        try
        {
            await IdleAsync();
            Find<ListBox>(zeroEditDialog, "TaskPages").SelectedIndex = 4; // Extended Properties
            await IdleAsync();

            Click(Find<Button>(zeroEditDialog, "TaskOK"));
            await IdleAsync();

            Assert.Empty(session.AppliedBatches);
            Assert.False(Find<TextBlock>(zeroEditDialog, "TaskValidation").IsVisible);
        }
        finally
        {
            zeroEditDialog.Close();
        }

        var editSession = new FakeTablePropertiesSession(SampleGeneral, SampleNonPartitionedStorage)
        {
            ExtendedProperties = new TableExtendedPropertiesData(
                "Sales",
                "dbo",
                "Customers",
                [new TableExtendedProperty(" ", "InitialSpaceValue")])
        };
        var editDialog = CreateDialog(editSession);
        editDialog.Show();
        try
        {
            await IdleAsync();
            Find<ListBox>(editDialog, "TaskPages").SelectedIndex = 4; // Extended Properties
            await IdleAsync();

            var extPage = Assert.IsType<TablePropertiesExtendedPropertiesPage>(Find<ContentControl>(editDialog, "TaskPageContent").Content);
            var nameBox = extPage.GetVisualDescendants()
                .OfType<TextBox>()
                .First(tb => tb.Name == "ExtendedPropertyName");
            Assert.True(nameBox.IsReadOnly);
            Assert.Equal(" ", nameBox.Text);

            var valueBox = extPage.GetVisualDescendants()
                .OfType<TextBox>()
                .First(tb => tb.Name == "ExtendedPropertyValue");
            valueBox.Text = "UpdatedSpaceValue";
            await IdleAsync();

            Click(Find<Button>(editDialog, "TaskOK"));
            await IdleAsync();

            Assert.False(Find<TextBlock>(editDialog, "TaskValidation").IsVisible);
            Assert.Contains(
                editSession.AppliedBatches,
                b => b.Contains("sp_updateextendedproperty @name=N' ', @value=N'UpdatedSpaceValue'", StringComparison.Ordinal));
            Assert.DoesNotContain(
                editSession.AppliedBatches,
                b => b.Contains("sp_dropextendedproperty", StringComparison.Ordinal));
        }
        finally
        {
            editDialog.Close();
        }
    }

    [AvaloniaFact]
    public async Task DLG006_MemoryOptimizedTableMakesChangeTrackingAndExtendedPropertiesReadOnly()
    {
        var session = new FakeTablePropertiesSession(SampleGeneral, SampleNonPartitionedStorage)
        {
            ChangeTracking = new TableChangeTrackingProperties(
                IsDatabaseEnabled: true,
                HasPrimaryKey: true,
                IsEnabled: false,
                TrackColumnsUpdated: false,
                IsMemoryOptimized: true),
            ExtendedProperties = new TableExtendedPropertiesData(
                "Sales",
                "dbo",
                "MemCustomers",
                [],
                IsMemoryOptimized: true)
        };
        var scriptOpened = false;
        var dialog = CreateDialog(session);
        dialog.OpenScriptInQueryWindow = (_, _) =>
        {
            scriptOpened = true;
            return Task.CompletedTask;
        };
        dialog.Show();
        try
        {
            await IdleAsync();

            var pageList = Find<ListBox>(dialog, "TaskPages");
            pageList.SelectedIndex = 2; // Change Tracking
            await IdleAsync();

            var ctPage = Assert.IsType<TablePropertiesChangeTrackingPage>(Find<ContentControl>(dialog, "TaskPageContent").Content);
            Assert.False(ctPage.Model.CanEdit);
            Assert.All(ctPage.Entries, e => Assert.Equal(PropertyEditorKind.ReadOnly, e.Editor));

            pageList.SelectedIndex = 4; // Extended Properties
            await IdleAsync();

            var extPage = Assert.IsType<TablePropertiesExtendedPropertiesPage>(Find<ContentControl>(dialog, "TaskPageContent").Content);
            Assert.True(extPage.Model.IsReadOnly);
            Assert.Empty(extPage.Model.Rows);
            Assert.False(Find<Button>(extPage, "TablePropertiesExtendedDelete").IsEnabled);
            Assert.DoesNotContain(
                extPage.GetVisualDescendants().OfType<TextBox>(),
                tb => tb.Name == "ExtendedPropertyName");

            // Script and OK perform no actions
            Find<SplitButton>(dialog, "TaskScript").RaiseEvent(new RoutedEventArgs(SplitButton.ClickEvent));
            await IdleAsync();
            Assert.False(scriptOpened);

            Click(Find<Button>(dialog, "TaskOK"));
            await IdleAsync();
            Assert.Empty(session.AppliedBatches);
        }
        finally
        {
            dialog.Close();
        }
    }

    [AvaloniaFact]
    public async Task DLG006_ExtendedPropertiesValidationFocusesOffendingNameAndValueEditors()
    {
        var session = new FakeTablePropertiesSession(SampleGeneral, SampleNonPartitionedStorage)
        {
            ExtendedProperties = new TableExtendedPropertiesData("Sales", "dbo", "Customers", [])
        };
        var dialog = CreateDialog(session);
        dialog.Show();
        try
        {
            await IdleAsync();

            var pageList = Find<ListBox>(dialog, "TaskPages");
            pageList.SelectedIndex = 4; // Extended Properties
            await IdleAsync();

            var extPage = Assert.IsType<TablePropertiesExtendedPropertiesPage>(Find<ContentControl>(dialog, "TaskPageContent").Content);

            // 1. Missing name with non-empty value -> OK focuses the Name TextBox (not the ListBox)
            extPage.Model.Rows[^1].Value = "Orphan value";
            await IdleAsync();

            Click(Find<Button>(dialog, "TaskOK"));
            await IdleAsync();
            Assert.Empty(session.AppliedBatches);
            Assert.True(Find<TextBlock>(dialog, "TaskValidation").IsVisible);

            var focusedAfterMissingNameOk = Assert.IsType<TextBox>(TopLevel.GetTopLevel(dialog)?.FocusManager?.GetFocusedElement());
            Assert.Equal("ExtendedPropertyName", focusedAfterMissingNameOk.Name);

            // Same missing-name validation via Script focuses the Name TextBox
            Find<Button>(dialog, "TaskCancel").Focus();
            await IdleAsync();
            Find<SplitButton>(dialog, "TaskScript").RaiseEvent(new RoutedEventArgs(SplitButton.ClickEvent));
            await IdleAsync();

            var focusedAfterMissingNameScript = Assert.IsType<TextBox>(TopLevel.GetTopLevel(dialog)?.FocusManager?.GetFocusedElement());
            Assert.Equal("ExtendedPropertyName", focusedAfterMissingNameScript.Name);

            // 2. Oversized value (>7,500 UTF-16 bytes) -> switching away and pressing OK switches back and focuses Value TextBox
            extPage.Model.Rows[0].Name = "LongProp";
            extPage.Model.Rows[0].Value = new string('X', 3751);
            await IdleAsync();

            pageList.SelectedIndex = 0; // Switch to General before clicking OK
            await IdleAsync();

            Click(Find<Button>(dialog, "TaskOK"));
            await IdleAsync();
            Assert.Empty(session.AppliedBatches);
            Assert.Equal(4, pageList.SelectedIndex);
            Assert.True(Find<TextBlock>(dialog, "TaskValidation").IsVisible);

            var focusedAfterOversizedValue = Assert.IsType<TextBox>(TopLevel.GetTopLevel(dialog)?.FocusManager?.GetFocusedElement());
            Assert.Equal("ExtendedPropertyValue", focusedAfterOversizedValue.Name);
        }
        finally
        {
            dialog.Close();
        }
    }

    [AvaloniaFact]
    public async Task DLG006_PreExistingLongVarcharExtendedPropertyAllowsZeroEditOkAndUnrelatedEdits()
    {
        var longAscii = new string('A', 4000);
        var longExtData = new TableExtendedPropertiesData(
            "Sales",
            "dbo",
            "Customers",
            [new TableExtendedProperty("LongAscii", longAscii)]);

        // Zero-edit OK after visiting Extended Properties closes without validation error
        var zeroEditSession = new FakeTablePropertiesSession(SampleGeneral, SampleNonPartitionedStorage)
        {
            ExtendedProperties = longExtData
        };
        var zeroEditDialog = CreateDialog(zeroEditSession);
        zeroEditDialog.Show();
        try
        {
            await IdleAsync();
            var pageList = Find<ListBox>(zeroEditDialog, "TaskPages");
            pageList.SelectedIndex = 4; // Extended Properties
            await IdleAsync();

            Click(Find<Button>(zeroEditDialog, "TaskOK"));
            await IdleAsync();

            Assert.Empty(zeroEditSession.AppliedBatches);
            Assert.False(Find<TextBlock>(zeroEditDialog, "TaskValidation").IsVisible);
        }
        finally
        {
            zeroEditDialog.Close();
        }

        // Unrelated Lock Escalation edit succeeds even when Extended Properties has a 4,000-char varchar property
        var editSession = new FakeTablePropertiesSession(SampleGeneral, SampleNonPartitionedStorage)
        {
            ExtendedProperties = longExtData
        };
        var editDialog = CreateDialog(editSession);
        editDialog.Show();
        try
        {
            await IdleAsync();
            var generalPage = Assert.IsType<TablePropertiesGeneralPage>(Find<ContentControl>(editDialog, "TaskPageContent").Content);
            generalPage.Entries.Single(e => e.Id == "LockEscalation").Value = "AUTO";

            Click(Find<Button>(editDialog, "TaskOK"));
            await IdleAsync();

            Assert.False(Find<TextBlock>(editDialog, "TaskValidation").IsVisible);
            Assert.Contains(
                editSession.AppliedBatches,
                b => b.Contains("ALTER TABLE [dbo].[Customers] SET (LOCK_ESCALATION = AUTO);", StringComparison.Ordinal));
        }
        finally
        {
            editDialog.Close();
        }
    }

    [AvaloniaFact]
    public async Task DLG006_PartialApplyFailureReconcilesSucceededBatchesSoRetryDoesNotReplay()
    {
        var failSecondAdd = true;
        var session = new FakeTablePropertiesSession(SampleGeneral, SampleNonPartitionedStorage)
        {
            ExtendedProperties = new TableExtendedPropertiesData(
                "Sales",
                "dbo",
                "Customers",
                [new TableExtendedProperty("Owner", "TeamA")]),
            OnApplyBatch = batch =>
            {
                if (failSecondAdd && batch.Contains("FailingProp", StringComparison.Ordinal))
                {
                    failSecondAdd = false;
                    throw new InvalidOperationException("Simulated failure on second add.");
                }
            }
        };

        var dialog = CreateDialog(session);
        dialog.Show();
        try
        {
            await IdleAsync();

            var pageList = Find<ListBox>(dialog, "TaskPages");
            pageList.SelectedIndex = 4; // Extended Properties
            await IdleAsync();

            var extPage = Assert.IsType<TablePropertiesExtendedPropertiesPage>(Find<ContentControl>(dialog, "TaskPageContent").Content);
            extPage.Model.SelectedRow = extPage.Model.Rows[0]; // Owner
            Assert.True(extPage.Model.DeleteSelected());

            var firstNew = extPage.Model.Rows[^1];
            firstNew.Name = "Category";
            firstNew.Value = "Core";

            var secondNew = extPage.Model.Rows[^1];
            secondNew.Name = "FailingProp";
            secondNew.Value = "RetryMe";
            await IdleAsync();

            // First OK: drops Owner, adds Category, fails on FailingProp and shows error dialog
            Click(Find<Button>(dialog, "TaskOK"));
            await IdleAsync();

            var errorDialog = Assert.Single(dialog.OwnedWindows);
            errorDialog.Close();
            await IdleAsync();

            // Category was committed and marked existing (Name TextBox becomes read-only)
            Assert.True(firstNew.IsExisting);
            Assert.False(secondNew.IsExisting);
            var categoryNameBox = extPage.GetVisualDescendants()
                .OfType<TextBox>()
                .Single(tb => tb.Name == "ExtendedPropertyName" && tb.Text == "Category");
            Assert.True(categoryNameBox.IsReadOnly);

            // Second OK: retries ONLY FailingProp without replaying drop Owner or add Category
            Click(Find<Button>(dialog, "TaskOK"));
            await IdleAsync();

            Assert.Equal(1, session.AppliedBatches.Count(b => b.Contains("sp_dropextendedproperty @name=N'Owner'", StringComparison.Ordinal)));
            Assert.Equal(1, session.AppliedBatches.Count(b => b.Contains("sp_addextendedproperty @name=N'Category'", StringComparison.Ordinal)));
            Assert.Equal(1, session.AppliedBatches.Count(b => b.Contains("sp_addextendedproperty @name=N'FailingProp'", StringComparison.Ordinal)));
        }
        finally
        {
            dialog.Close();
        }
    }

    [AvaloniaFact]
    public async Task DLG006_6_ExtendedPropertiesAddingSingleSpaceNameThroughGridScriptsSavesAndReopensCleanly()
    {
        var session = new FakeTablePropertiesSession(SampleGeneral, SampleNonPartitionedStorage)
        {
            ExtendedProperties = new TableExtendedPropertiesData("Sales", "dbo", "Customers", [])
        };

        string? scriptedSql = null;
        var dialog = CreateDialog(session);
        dialog.OpenScriptInQueryWindow = (sql, _) =>
        {
            scriptedSql = sql;
            return Task.CompletedTask;
        };
        dialog.Show();
        try
        {
            await IdleAsync();

            var pageList = Find<ListBox>(dialog, "TaskPages");
            pageList.SelectedIndex = 4; // Extended Properties
            await IdleAsync();

            var extPage = Assert.IsType<TablePropertiesExtendedPropertiesPage>(Find<ContentControl>(dialog, "TaskPageContent").Content);
            var nameBox = extPage.GetVisualDescendants()
                .OfType<TextBox>()
                .Single(tb => tb.Name == "ExtendedPropertyName");
            var valueBox = extPage.GetVisualDescendants()
                .OfType<TextBox>()
                .Single(tb => tb.Name == "ExtendedPropertyValue");

            // Type a single ASCII space in Name and a value in Value through the grid editors.
            nameBox.Text = " ";
            valueBox.Text = "SingleSpaceValue";
            await IdleAsync();

            // Script succeeds and emits sp_addextendedproperty with @name=N' '.
            Find<SplitButton>(dialog, "TaskScript").RaiseEvent(new RoutedEventArgs(SplitButton.ClickEvent));
            await IdleAsync();

            var validation = Find<TextBlock>(dialog, "TaskValidation");
            Assert.False(validation.IsVisible);
            Assert.NotNull(scriptedSql);
            Assert.Contains(
                "EXEC sys.sp_addextendedproperty @name=N' ', @value=N'SingleSpaceValue', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'Customers';",
                scriptedSql,
                StringComparison.Ordinal);

            // OK applies the single-space property and closes cleanly.
            Click(Find<Button>(dialog, "TaskOK"));
            await IdleAsync();

            Assert.Contains(session.AppliedBatches, b => b.Contains("sp_addextendedproperty @name=N' ', @value=N'SingleSpaceValue'", StringComparison.Ordinal));
            Assert.False(dialog.IsVisible);
        }
        finally
        {
            dialog.Close();
        }

        // Reopen with the saved single-space property and press OK without edits -> no batches executed.
        var reopenSession = new FakeTablePropertiesSession(SampleGeneral, SampleNonPartitionedStorage)
        {
            ExtendedProperties = new TableExtendedPropertiesData(
                "Sales",
                "dbo",
                "Customers",
                [new TableExtendedProperty(" ", "SingleSpaceValue")])
        };
        var reopenDialog = CreateDialog(reopenSession);
        reopenDialog.Show();
        try
        {
            await IdleAsync();
            var pageList = Find<ListBox>(reopenDialog, "TaskPages");
            pageList.SelectedIndex = 4; // Extended Properties
            await IdleAsync();

            var extPage = Assert.IsType<TablePropertiesExtendedPropertiesPage>(Find<ContentControl>(reopenDialog, "TaskPageContent").Content);
            Assert.False(extPage.Model.HasChanges);
            Assert.Equal(" ", extPage.Model.Rows[0].Name);
            Assert.Equal("SingleSpaceValue", extPage.Model.Rows[0].Value);

            Click(Find<Button>(reopenDialog, "TaskOK"));
            await IdleAsync();

            Assert.Empty(reopenSession.AppliedBatches);
            Assert.False(reopenDialog.IsVisible);
        }
        finally
        {
            reopenDialog.Close();
        }
    }

    [AvaloniaFact]
    public async Task DLG006_6_ExtendedPropertiesDuplicateValidationDefersToServerForScriptAndOk()
    {
        const int enUsLcid = 1033;
        const int ciAsStyle = 0x00000001;

        // Direction 1: SQL Server treats U+2010 and U+2011 as distinct on SQL_Latin1_General_CP1_CI_AS
        // even though Linux .NET ICU equates them; both Script and OK must succeed.
        var allowSession = new FakeTablePropertiesSession(SampleGeneral, SampleNonPartitionedStorage)
        {
            ExtendedProperties = new TableExtendedPropertiesData(
                "Sales",
                "dbo",
                "Customers",
                [new TableExtendedProperty("X\u2010Y", "Hyphen")],
                IsCaseSensitive: false,
                CollationName: "SQL_Latin1_General_CP1_CI_AS",
                CollationLcid: enUsLcid,
                CollationComparisonStyle: ciAsStyle),
            OnFindDuplicateExtendedPropertyIndex = (_, _, _, _) => Task.FromResult<int?>(null)
        };

        string? allowedScript = null;
        var allowDialog = CreateDialog(allowSession);
        allowDialog.OpenScriptInQueryWindow = (sql, _) =>
        {
            allowedScript = sql;
            return Task.CompletedTask;
        };
        allowDialog.Show();
        try
        {
            await IdleAsync();
            var pageList = Find<ListBox>(allowDialog, "TaskPages");
            pageList.SelectedIndex = 4; // Extended Properties
            await IdleAsync();

            var extPage = Assert.IsType<TablePropertiesExtendedPropertiesPage>(Find<ContentControl>(allowDialog, "TaskPageContent").Content);
            var newRow = extPage.Model.Rows[^1];
            newRow.Name = "X\u2011Y";
            newRow.Value = "NonBreakingHyphen";
            await IdleAsync();

            Find<SplitButton>(allowDialog, "TaskScript").RaiseEvent(new RoutedEventArgs(SplitButton.ClickEvent));
            await IdleAsync();
            Assert.False(Find<TextBlock>(allowDialog, "TaskValidation").IsVisible);
            Assert.NotNull(allowedScript);
            Assert.Contains("sp_addextendedproperty @name=N'X\u2011Y'", allowedScript, StringComparison.Ordinal);

            Click(Find<Button>(allowDialog, "TaskOK"));
            await IdleAsync();
            Assert.Contains(allowSession.AppliedBatches, b => b.Contains("sp_addextendedproperty @name=N'X\u2011Y'", StringComparison.Ordinal));
            Assert.False(allowDialog.IsVisible);
        }
        finally
        {
            allowDialog.Close();
        }

        // Direction 2: SQL Server equates XY and U+1E9E (XẞY) on SQL_Latin1_General_CP1_CI_AS
        // even though Linux .NET ICU treats them as distinct; both Script and OK must block before applying any batches.
        var rejectSession = new FakeTablePropertiesSession(SampleGeneral, SampleNonPartitionedStorage)
        {
            ExtendedProperties = new TableExtendedPropertiesData(
                "Sales",
                "dbo",
                "Customers",
                [new TableExtendedProperty("XY", "Base")],
                IsCaseSensitive: false,
                CollationName: "SQL_Latin1_General_CP1_CI_AS",
                CollationLcid: enUsLcid,
                CollationComparisonStyle: ciAsStyle),
            OnFindDuplicateExtendedPropertyIndex = (names, firstNewIndex, _, _) =>
            {
                for (var i = firstNewIndex; i < names.Count; i++)
                {
                    if (names[i] == "X\u1E9EY")
                        return Task.FromResult<int?>(i);
                }
                return Task.FromResult<int?>(null);
            }
        };

        string? rejectedScript = null;
        var rejectDialog = CreateDialog(rejectSession);
        rejectDialog.OpenScriptInQueryWindow = (sql, _) =>
        {
            rejectedScript = sql;
            return Task.CompletedTask;
        };
        rejectDialog.Show();
        try
        {
            await IdleAsync();

            // Also edit Lock Escalation on General to confirm OK does not commit earlier batches when validation fails.
            var generalPage = Assert.IsType<TablePropertiesGeneralPage>(Find<ContentControl>(rejectDialog, "TaskPageContent").Content);
            generalPage.Entries.Single(e => e.Id == "LockEscalation").Value = TablePropertiesGeneralModel.LockEscalationAuto;

            var pageList = Find<ListBox>(rejectDialog, "TaskPages");
            pageList.SelectedIndex = 4; // Extended Properties
            await IdleAsync();

            var extPage = Assert.IsType<TablePropertiesExtendedPropertiesPage>(Find<ContentControl>(rejectDialog, "TaskPageContent").Content);
            var dupRow = extPage.Model.Rows[^1];
            dupRow.Name = "X\u1E9EY";
            dupRow.Value = "SharpS";
            await IdleAsync();

            // Switch back to General to confirm validation switches back to Extended Properties and focuses the offending row.
            pageList.SelectedIndex = 0;
            await IdleAsync();

            Find<SplitButton>(rejectDialog, "TaskScript").RaiseEvent(new RoutedEventArgs(SplitButton.ClickEvent));
            await IdleAsync();
            Assert.Null(rejectedScript);
            Assert.Equal(4, pageList.SelectedIndex);
            var validation = Find<TextBlock>(rejectDialog, "TaskValidation");
            Assert.True(validation.IsVisible);
            Assert.Same(dupRow, extPage.Model.SelectedRow);

            Click(Find<Button>(rejectDialog, "TaskOK"));
            await IdleAsync();
            Assert.Empty(rejectSession.AppliedBatches);
            Assert.True(rejectDialog.IsVisible);
            Assert.True(validation.IsVisible);
            Assert.Same(dupRow, extPage.Model.SelectedRow);
        }
        finally
        {
            rejectDialog.Close();
        }
    }

    [AvaloniaFact]
    public async Task DLG006_ExtendedPropertiesPreflightBlocksSingleConcurrentDuplicateBeforeApplyingLockEscalation()
    {
        // Table had no extended properties when opened; another session concurrently adds "Owner".
        var serverCatalog = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "Owner" };
        var preflightCalls = 0;
        var session = new FakeTablePropertiesSession(SampleGeneral, SampleNonPartitionedStorage)
        {
            ExtendedProperties = new TableExtendedPropertiesData("Sales", "dbo", "Customers", []),
            OnFindDuplicateExtendedPropertyIndex = (names, firstNewIndex, excludedCatalogNames, _) =>
            {
                preflightCalls++;
                var excluded = new HashSet<string>(excludedCatalogNames ?? [], StringComparer.OrdinalIgnoreCase);
                for (var i = firstNewIndex; i < names.Count; i++)
                {
                    if (serverCatalog.Contains(names[i]) && !excluded.Contains(names[i]))
                        return Task.FromResult<int?>(i);
                }

                return Task.FromResult<int?>(null);
            }
        };

        string? emittedScript = null;
        var dialog = CreateDialog(session);
        dialog.OpenScriptInQueryWindow = (sql, _) =>
        {
            emittedScript = sql;
            return Task.CompletedTask;
        };
        dialog.Show();
        try
        {
            await IdleAsync();

            var generalPage = Assert.IsType<TablePropertiesGeneralPage>(Find<ContentControl>(dialog, "TaskPageContent").Content);
            generalPage.Entries.Single(e => e.Id == "LockEscalation").Value = TablePropertiesGeneralModel.LockEscalationAuto;

            var pageList = Find<ListBox>(dialog, "TaskPages");
            pageList.SelectedIndex = 4; // Extended Properties
            await IdleAsync();

            var extPage = Assert.IsType<TablePropertiesExtendedPropertiesPage>(Find<ContentControl>(dialog, "TaskPageContent").Content);
            var singleNewRow = extPage.Model.Rows[^1];
            singleNewRow.Name = "Owner";
            singleNewRow.Value = "ConcurrentDup";
            await IdleAsync();

            pageList.SelectedIndex = 0;
            await IdleAsync();

            Find<SplitButton>(dialog, "TaskScript").RaiseEvent(new RoutedEventArgs(SplitButton.ClickEvent));
            await IdleAsync();
            Assert.Equal(1, preflightCalls);
            Assert.Null(emittedScript);
            Assert.Equal(4, pageList.SelectedIndex);
            var validation = Find<TextBlock>(dialog, "TaskValidation");
            Assert.True(validation.IsVisible);
            Assert.Same(singleNewRow, extPage.Model.SelectedRow);

            Click(Find<Button>(dialog, "TaskOK"));
            await IdleAsync();
            Assert.Equal(2, preflightCalls);
            Assert.Empty(session.AppliedBatches);
            Assert.True(dialog.IsVisible);
            Assert.True(validation.IsVisible);
            Assert.Same(singleNewRow, extPage.Model.SelectedRow);
        }
        finally
        {
            dialog.Close();
        }
    }

    [AvaloniaFact]
    public async Task DLG006_ChangeTrackingToggleAndReadOnlyAvailability()
    {
        // Unavailable (DB change tracking off) -> all rows read-only
        var unavailableSession = new FakeTablePropertiesSession(SampleGeneral, SampleNonPartitionedStorage)
        {
            ChangeTracking = SampleChangeTrackingUnavailable
        };
        var unavailableDialog = CreateDialog(unavailableSession);
        unavailableDialog.Show();
        try
        {
            await IdleAsync();
            var pageList = Find<ListBox>(unavailableDialog, "TaskPages");
            pageList.SelectedIndex = 2; // Change Tracking
            await IdleAsync();

            var ctPage = Assert.IsType<TablePropertiesChangeTrackingPage>(Find<ContentControl>(unavailableDialog, "TaskPageContent").Content);
            Assert.All(ctPage.Entries, e => Assert.Equal(PropertyEditorKind.ReadOnly, e.Editor));
        }
        finally
        {
            unavailableDialog.Close();
        }

        // Available -> enable Change Tracking + Track Columns Updated and apply
        var availableSession = new FakeTablePropertiesSession(SampleGeneral, SampleNonPartitionedStorage)
        {
            ChangeTracking = SampleChangeTrackingAvailable
        };
        var availableDialog = CreateDialog(availableSession);
        availableDialog.Show();
        try
        {
            await IdleAsync();
            var pageList = Find<ListBox>(availableDialog, "TaskPages");
            pageList.SelectedIndex = 2; // Change Tracking
            await IdleAsync();

            var ctPage = Assert.IsType<TablePropertiesChangeTrackingPage>(Find<ContentControl>(availableDialog, "TaskPageContent").Content);
            var ctEntry = ctPage.Entries.Single(e => e.Id == "ChangeTracking");
            var trackEntry = ctPage.Entries.Single(e => e.Id == "TrackColumnsUpdated");
            Assert.Equal(PropertyEditorKind.Boolean, ctEntry.Editor);
            Assert.Equal(PropertyEditorKind.ReadOnly, trackEntry.Editor);

            ctEntry.Value = "True";
            await IdleAsync();

            // After enabling Change Tracking, Track Columns Updated becomes editable
            trackEntry = ctPage.Entries.Single(e => e.Id == "TrackColumnsUpdated");
            Assert.Equal(PropertyEditorKind.Boolean, trackEntry.Editor);
            trackEntry.Value = "True";
            await IdleAsync();

            Click(Find<Button>(availableDialog, "TaskOK"));
            await IdleAsync();

            Assert.Contains(
                availableSession.AppliedBatches,
                b => b.Contains("ALTER TABLE [dbo].[Customers] ENABLE CHANGE_TRACKING WITH (TRACK_COLUMNS_UPDATED = ON);", StringComparison.Ordinal));
        }
        finally
        {
            availableDialog.Close();
        }
    }

    [AvaloniaFact]
    public async Task DLG006_ChangeTrackingOffOnTogglePreservesTrackColumnsUpdatedAndGeneratesNoSql()
    {
        var session = new FakeTablePropertiesSession(SampleGeneral, SampleNonPartitionedStorage)
        {
            ChangeTracking = SampleChangeTrackingAvailable with { IsEnabled = true, TrackColumnsUpdated = true }
        };
        var scriptOpened = false;
        var dialog = CreateDialog(session);
        dialog.OpenScriptInQueryWindow = (_, _) =>
        {
            scriptOpened = true;
            return Task.CompletedTask;
        };
        dialog.Show();
        try
        {
            await IdleAsync();
            var pageList = Find<ListBox>(dialog, "TaskPages");
            pageList.SelectedIndex = 2; // Change Tracking
            await IdleAsync();

            var ctPage = Assert.IsType<TablePropertiesChangeTrackingPage>(Find<ContentControl>(dialog, "TaskPageContent").Content);
            Assert.Equal("True", ctPage.Entries.Single(e => e.Id == "ChangeTracking").Value);
            Assert.Equal("True", ctPage.Entries.Single(e => e.Id == "TrackColumnsUpdated").Value);

            // Toggle Change Tracking off, then back on before saving
            ctPage.Entries.Single(e => e.Id == "ChangeTracking").Value = "False";
            await IdleAsync();
            Assert.Equal("False", ctPage.Entries.Single(e => e.Id == "TrackColumnsUpdated").Value);

            ctPage.Entries.Single(e => e.Id == "ChangeTracking").Value = "True";
            await IdleAsync();
            Assert.Equal("True", ctPage.Entries.Single(e => e.Id == "TrackColumnsUpdated").Value);

            // Script generates no SQL and OK applies nothing
            var scriptButton = Find<SplitButton>(dialog, "TaskScript");
            scriptButton.RaiseEvent(new RoutedEventArgs(SplitButton.ClickEvent));
            await IdleAsync();
            Assert.False(scriptOpened);

            Click(Find<Button>(dialog, "TaskOK"));
            await IdleAsync();
            Assert.Empty(session.AppliedBatches);
        }
        finally
        {
            dialog.Close();
        }
    }

    [AvaloniaFact]
    public async Task DLG006_ChangeTrackingTrackColumnsToggleShowsResetWarningBeforeApplying()
    {
        var session = new FakeTablePropertiesSession(SampleGeneral, SampleNonPartitionedStorage)
        {
            ChangeTracking = SampleChangeTrackingAvailable with { IsEnabled = true, TrackColumnsUpdated = false }
        };
        string? generatedScript = null;
        var dialog = CreateDialog(session);
        dialog.OpenScriptInQueryWindow = (script, _) =>
        {
            generatedScript = script;
            return Task.CompletedTask;
        };
        dialog.Show();
        try
        {
            await IdleAsync();
            var pageList = Find<ListBox>(dialog, "TaskPages");
            pageList.SelectedIndex = 2; // Change Tracking
            await IdleAsync();

            var ctPage = Assert.IsType<TablePropertiesChangeTrackingPage>(Find<ContentControl>(dialog, "TaskPageContent").Content);
            ctPage.Entries.Single(e => e.Id == "TrackColumnsUpdated").Value = "True";
            await IdleAsync();

            // Script wraps DISABLE + ENABLE in a single atomic transaction with no GO between them
            var scriptButton = Find<SplitButton>(dialog, "TaskScript");
            scriptButton.RaiseEvent(new RoutedEventArgs(SplitButton.ClickEvent));
            await IdleAsync();

            Assert.NotNull(generatedScript);
            Assert.Contains("SET XACT_ABORT ON;", generatedScript, StringComparison.Ordinal);
            Assert.Contains("SET XACT_ABORT OFF;", generatedScript, StringComparison.Ordinal);
            Assert.Contains("BEGIN TRANSACTION;", generatedScript, StringComparison.Ordinal);
            Assert.Contains("SAVE TRANSACTION [__tsdm_ct_reset];", generatedScript, StringComparison.Ordinal);
            Assert.Contains("ROLLBACK TRANSACTION [__tsdm_ct_reset];", generatedScript, StringComparison.Ordinal);
            var disableIdx = generatedScript.IndexOf("ALTER TABLE [dbo].[Customers] DISABLE CHANGE_TRACKING;", StringComparison.Ordinal);
            var enableIdx = generatedScript.IndexOf("ALTER TABLE [dbo].[Customers] ENABLE CHANGE_TRACKING WITH (TRACK_COLUMNS_UPDATED = ON);", StringComparison.Ordinal);
            Assert.True(disableIdx >= 0 && enableIdx > disableIdx);
            Assert.DoesNotContain("GO", generatedScript[disableIdx..enableIdx], StringComparison.OrdinalIgnoreCase);

            // Press OK -> confirmation dialog appears warning about history reset and sync versions
            Click(Find<Button>(dialog, "TaskOK"));
            await IdleAsync();

            var confirmDialog = Assert.Single(dialog.OwnedWindows);
            var message = Find<TextBlock>(confirmDialog, "TablePropertiesChangeTrackingResetMessage");
            Assert.Contains("history", message.Text, StringComparison.OrdinalIgnoreCase);
            Assert.Contains("sync", message.Text, StringComparison.OrdinalIgnoreCase);

            // Decline confirmation -> nothing applied, Table Properties dialog stays open
            var cancelButton = confirmDialog.GetVisualDescendants().OfType<Button>().Single(b => b.IsCancel);
            Click(cancelButton);
            await IdleAsync();
            Assert.Empty(session.AppliedBatches);
            Assert.True(dialog.IsVisible);

            // Press OK again and confirm -> single atomic disable + re-enable batch applied
            Click(Find<Button>(dialog, "TaskOK"));
            await IdleAsync();

            confirmDialog = Assert.Single(dialog.OwnedWindows);
            Click(Find<Button>(confirmDialog, "TablePropertiesConfirmChangeTrackingReset"));
            await IdleAsync();

            var resetBatch = Assert.Single(
                session.AppliedBatches,
                b => b.Contains("CHANGE_TRACKING", StringComparison.Ordinal));
            Assert.Contains("SET XACT_ABORT ON;", resetBatch, StringComparison.Ordinal);
            Assert.Contains("BEGIN TRANSACTION;", resetBatch, StringComparison.Ordinal);
            Assert.Contains("ALTER TABLE [dbo].[Customers] DISABLE CHANGE_TRACKING;", resetBatch, StringComparison.Ordinal);
            Assert.Contains("ALTER TABLE [dbo].[Customers] ENABLE CHANGE_TRACKING WITH (TRACK_COLUMNS_UPDATED = ON);", resetBatch, StringComparison.Ordinal);
            Assert.Contains("ROLLBACK TRANSACTION;", resetBatch, StringComparison.Ordinal);
        }
        finally
        {
            dialog.Close();
        }
    }

    [AvaloniaFact]
    public async Task DLG006_OkAndScriptKeepStorageLazyWhenStorageQueryRequiresExtraPermissions()
    {
        var session = new FakeTablePropertiesSession(SampleGeneral, SampleNonPartitionedStorage)
        {
            ExtendedProperties = new TableExtendedPropertiesData("Sales", "dbo", "Customers", []),
            OnLoadStorage = _ => throw new InvalidOperationException("VIEW DATABASE STATE permission was denied."),
            OnLoadChangeTracking = _ => throw new InvalidOperationException("Unvisited Change Tracking page should not load.")
        };

        string? generatedScript = null;
        var dialog = CreateDialog(session);
        dialog.OpenScriptInQueryWindow = (script, _) =>
        {
            generatedScript = script;
            return Task.CompletedTask;
        };
        dialog.Show();
        try
        {
            await IdleAsync();

            var pageList = Find<ListBox>(dialog, "TaskPages");
            pageList.SelectedIndex = 4; // Extended Properties (Storage and Change Tracking are never visited)
            await IdleAsync();

            var extPage = Assert.IsType<TablePropertiesExtendedPropertiesPage>(Find<ContentControl>(dialog, "TaskPageContent").Content);
            var newRow = extPage.Model.Rows[^1];
            newRow.Name = "MS_Description";
            newRow.Value = "Alter-only user edit";
            await IdleAsync();

            // Script succeeds without loading unvisited Storage or Change Tracking
            var scriptButton = Find<SplitButton>(dialog, "TaskScript");
            scriptButton.RaiseEvent(new RoutedEventArgs(SplitButton.ClickEvent));
            await IdleAsync();

            Assert.Equal(0, session.LoadStorageCount);
            Assert.Equal(0, session.LoadChangeTrackingCount);
            Assert.NotNull(generatedScript);
            Assert.Contains("sp_addextendedproperty @name=N'MS_Description'", generatedScript, StringComparison.Ordinal);
            Assert.Empty(dialog.OwnedWindows);

            // OK succeeds without loading unvisited Storage or Change Tracking
            Click(Find<Button>(dialog, "TaskOK"));
            await IdleAsync();

            Assert.Equal(0, session.LoadStorageCount);
            Assert.Equal(0, session.LoadChangeTrackingCount);
            Assert.Contains(
                session.AppliedBatches,
                b => b.Contains("sp_addextendedproperty @name=N'MS_Description'", StringComparison.Ordinal));
            Assert.False(dialog.IsVisible);
        }
        finally
        {
            dialog.Close();
        }
    }

    [AvaloniaFact]
    public async Task DLG006_GeneralOnlyEditScriptsAndAppliesWithoutLoadingUnvisitedPages()
    {
        var session = new FakeTablePropertiesSession(SampleGeneral, SampleNonPartitionedStorage)
        {
            OnLoadStorage = _ => throw new InvalidOperationException("Unvisited Storage page should not load."),
            OnLoadChangeTracking = _ => throw new InvalidOperationException("Unvisited Change Tracking page should not load."),
            OnLoadExtendedProperties = _ => throw new InvalidOperationException("Unvisited Extended Properties page should not load.")
        };

        string? generatedScript = null;
        var dialog = CreateDialog(session);
        dialog.OpenScriptInQueryWindow = (script, _) =>
        {
            generatedScript = script;
            return Task.CompletedTask;
        };
        dialog.Show();
        try
        {
            await IdleAsync();

            var generalPage = Assert.IsType<TablePropertiesGeneralPage>(Find<ContentControl>(dialog, "TaskPageContent").Content);
            var lockEscalation = generalPage.Entries.Single(e => e.Id == "LockEscalation");
            lockEscalation.Value = TablePropertiesGeneralModel.LockEscalationAuto;
            await IdleAsync();

            // Script succeeds with only Lock Escalation without loading any unvisited page
            var scriptButton = Find<SplitButton>(dialog, "TaskScript");
            scriptButton.RaiseEvent(new RoutedEventArgs(SplitButton.ClickEvent));
            await IdleAsync();

            Assert.Equal(0, session.LoadStorageCount);
            Assert.Equal(0, session.LoadChangeTrackingCount);
            Assert.Equal(0, session.LoadExtendedPropertiesCount);
            Assert.NotNull(generatedScript);
            Assert.Contains("ALTER TABLE [dbo].[Customers] SET (LOCK_ESCALATION = AUTO);", generatedScript, StringComparison.Ordinal);
            Assert.Empty(dialog.OwnedWindows);

            // OK applies Lock Escalation and closes without loading any unvisited page
            Click(Find<Button>(dialog, "TaskOK"));
            await IdleAsync();

            Assert.Equal(0, session.LoadStorageCount);
            Assert.Equal(0, session.LoadChangeTrackingCount);
            Assert.Equal(0, session.LoadExtendedPropertiesCount);
            Assert.Contains(
                session.AppliedBatches,
                b => b.Contains("ALTER TABLE [dbo].[Customers] SET (LOCK_ESCALATION = AUTO);", StringComparison.Ordinal));
            Assert.False(dialog.IsVisible);
        }
        finally
        {
            dialog.Close();
        }
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task DLG006_RendersTablePropertiesChangeTrackingAndExtendedPropertiesInLightAndDarkThemes(bool dark)
    {
        var previousTheme = Application.Current!.RequestedThemeVariant;
        Application.Current.RequestedThemeVariant = dark ? ThemeVariant.Dark : ThemeVariant.Light;
        try
        {
            var session = new FakeTablePropertiesSession(SampleGeneral, SampleNonPartitionedStorage)
            {
                ChangeTracking = SampleChangeTrackingAvailable with { IsEnabled = true, TrackColumnsUpdated = true },
                ExtendedProperties = new TableExtendedPropertiesData(
                    "Sales",
                    "dbo",
                    "Customers",
                    [
                        new TableExtendedProperty("MS_Description", "Primary customer master table"),
                        new TableExtendedProperty("DataClassification", "Confidential")
                    ])
            };
            var dialog = CreateDialog(session);
            dialog.Show();
            try
            {
                await IdleAsync();

                var pageList = Find<ListBox>(dialog, "TaskPages");
                pageList.SelectedIndex = 2; // Change Tracking
                await IdleAsync();

                var directory = Environment.GetEnvironmentVariable("TSDM_D15_CAPTURE_DIR");
                if (!string.IsNullOrWhiteSpace(directory))
                {
                    Directory.CreateDirectory(directory);
                    dialog.UpdateLayout();
                    using var ctBmp = new RenderTargetBitmap(PixelSize.FromSize(dialog.ClientSize, 1), new Vector(96, 96));
                    ctBmp.Render(dialog);
                    ctBmp.Save(Path.Combine(directory, $"D-15-changetracking-{(dark ? "dark" : "light")}.png"),
                        new PngBitmapEncoderOptions());
                }

                pageList.SelectedIndex = 4; // Extended Properties
                await IdleAsync();

                if (!string.IsNullOrWhiteSpace(directory))
                {
                    dialog.UpdateLayout();
                    using var extBmp = new RenderTargetBitmap(PixelSize.FromSize(dialog.ClientSize, 1), new Vector(96, 96));
                    extBmp.Render(dialog);
                    extBmp.Save(Path.Combine(directory, $"D-15-extendedproperties-{(dark ? "dark" : "light")}.png"),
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
        public ObjectPermissionSnapshot Permissions { get; init; } = ObjectPermissionSnapshot.Empty;
        public Task<ObjectPermissionSnapshot> LoadObjectPermissionsAsync(CancellationToken token) => Task.FromResult(Permissions);

        public TableGeneralProperties General { get; } = general;
        public TableStorageProperties Storage { get; } = storage;
        public TableChangeTrackingProperties ChangeTracking { get; init; } = SampleChangeTrackingUnavailable;
        public TableExtendedPropertiesData ExtendedProperties { get; init; } = SampleExtendedProperties;
        public int LoadGeneralCount { get; private set; }
        public int LoadStorageCount { get; private set; }
        public int LoadChangeTrackingCount { get; private set; }
        public int LoadExtendedPropertiesCount { get; private set; }
        public List<string> AppliedBatches { get; } = [];
        public Func<CancellationToken, Task>? OnLoadStorage { get; init; }
        public Func<CancellationToken, Task>? OnLoadChangeTracking { get; init; }
        public Func<CancellationToken, Task>? OnLoadExtendedProperties { get; init; }
        public Func<IReadOnlyList<string>, int, IReadOnlyList<string>?, CancellationToken, Task<int?>>? OnFindDuplicateExtendedPropertyIndex { get; init; }
        public Action<string>? OnApplyBatch { get; init; }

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

        public async Task<TableChangeTrackingProperties> LoadChangeTrackingAsync(CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            LoadChangeTrackingCount++;
            if (OnLoadChangeTracking is not null)
                await OnLoadChangeTracking(cancellationToken);
            return ChangeTracking;
        }

        public async Task<TableExtendedPropertiesData> LoadExtendedPropertiesAsync(CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            LoadExtendedPropertiesCount++;
            if (OnLoadExtendedProperties is not null)
                await OnLoadExtendedProperties(cancellationToken);
            return ExtendedProperties;
        }

        public Task<int?> FindDuplicateExtendedPropertyIndexAsync(
            IReadOnlyList<string> names,
            int firstNewIndex,
            IReadOnlyList<string>? excludedCatalogNames = null,
            CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (OnFindDuplicateExtendedPropertyIndex is not null)
                return OnFindDuplicateExtendedPropertyIndex(names, firstNewIndex, excludedCatalogNames, cancellationToken);

            return Task.FromResult(
                TablePropertiesExtendedPropertiesModel.FindDuplicateNameIndex(names, firstNewIndex, ExtendedProperties));
        }

        public Task ApplyBatchesAsync(IReadOnlyList<string> batches, CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            foreach (var batch in batches)
            {
                OnApplyBatch?.Invoke(batch);
                AppliedBatches.Add(batch);
            }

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
