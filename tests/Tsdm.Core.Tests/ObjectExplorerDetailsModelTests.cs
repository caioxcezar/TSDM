using Tsdm.Core;
using Xunit;

namespace Tsdm.Core.Tests;

public class ObjectExplorerDetailsModelTests
{
    [Fact]
    public async Task OE008_1_ShowsChildrenOfSelectedTreeNodeAndServerPath()
    {
        var (explorer, root) = Connect();
        using var details = new ObjectExplorerDetailsModel(explorer);

        Assert.Same(root, details.CurrentNode);
        Assert.Equal(["Databases", "Security", "Server Objects", "Management", "XEvent Profiler"], details.Items.Select(item => item.Text));
        Assert.Equal("srv01 (SQL Server 16.0.4135 - sa)", details.PathText);
        Assert.False(details.CanGoUp);

        var databases = Child(root, "Databases");
        explorer.SelectedNode = databases;
        await WaitLoadedAsync(databases);

        Assert.Same(databases, details.CurrentNode);
        Assert.Contains(details.Items, item => item.Text == "Sales");
        Assert.Equal(@"srv01 (SQL Server 16.0.4135 - sa)\Databases", details.PathText);
        Assert.True(details.CanGoUp);
    }

    [Fact]
    public async Task OE008_2_SelectingAnotherTreeNodeUpdatesListAndPath()
    {
        var (explorer, root) = Connect();
        using var details = new ObjectExplorerDetailsModel(explorer);
        var tables = await OpenTablesAsync(explorer, root);

        Assert.Same(tables, details.CurrentNode);
        Assert.Equal(["System Tables", "dbo.Customer", "dbo.Orders"],
            details.Items.Where(item => item.Text != "FileTables" && item.Text != "External Tables" && item.Text != "Graph Tables")
                .Select(item => item.Text));
        Assert.Equal(@"srv01 (SQL Server 16.0.4135 - sa)\Databases\Sales\Tables", details.PathText);
    }

    [Fact]
    public async Task OE008_3_ClickingNameHeaderTogglesSortAndChoiceSurvivesRestart()
    {
        using var temp = new TempSettings();
        var (explorer, root) = Connect();
        using (var details = new ObjectExplorerDetailsModel(explorer, temp.Open()))
        {
            await OpenTablesAsync(explorer, root);
            Assert.Equal(ObjectExplorerDetailsColumns.Name, details.SortColumn);
            Assert.False(details.SortDescending);
            Assert.Equal(["dbo.Customer", "dbo.Orders"], ObjectTexts(details));

            details.ToggleSort(ObjectExplorerDetailsColumns.Name);
            Assert.True(details.SortDescending);
            Assert.Equal(["dbo.Orders", "dbo.Customer"], ObjectTexts(details));
            // Folders stay ahead of objects whatever the direction (OE-008 §7.3).
            Assert.Equal("System Tables", details.Items[0].Text);

            details.ToggleSort(ObjectExplorerDetailsColumns.Name);
            Assert.False(details.SortDescending);
            details.ToggleSort(ObjectExplorerDetailsColumns.Name);
        }

        var (restartedExplorer, restartedRoot) = Connect();
        using var restarted = new ObjectExplorerDetailsModel(restartedExplorer, temp.Open());
        await OpenTablesAsync(restartedExplorer, restartedRoot);
        Assert.True(restarted.SortDescending);
        Assert.Equal(["dbo.Orders", "dbo.Customer"], ObjectTexts(restarted));
    }

    [Fact]
    public async Task OE008_4_AddingRowCountColumnToTablesSurvivesRestart()
    {
        using var temp = new TempSettings();
        var (explorer, root) = Connect();
        using (var details = new ObjectExplorerDetailsModel(explorer, temp.Open()))
        {
            await OpenTablesAsync(explorer, root);
            Assert.Equal(ObjectExplorerDetailsFolderType.Tables, details.FolderType);
            Assert.Equal(["name", "schema", "createDate"], details.VisibleColumns.Select(column => column.Id));
            Assert.Contains(details.AvailableColumns, column => column.Id == ObjectExplorerDetailsColumns.RowCount);

            details.SetColumnVisible(ObjectExplorerDetailsColumns.RowCount, true);

            Assert.Equal(["name", "schema", "createDate", "rowCount"], details.VisibleColumns.Select(column => column.Id));
            var customer = details.Items.Single(item => item.Text == "dbo.Customer");
            Assert.Equal("500", details.GetCellText(customer, ObjectExplorerDetailsColumns.RowCount));
            Assert.Equal("dbo", details.GetCellText(customer, ObjectExplorerDetailsColumns.Schema));
        }

        var connection = new CatalogConnection(new ServerFacts("srv01", "16.0.4135", "sa"));
        var restartedExplorer = new ObjectExplorerModel();
        var (restartedRoot, _) = restartedExplorer.ConnectServer(connection);
        using var restarted = new ObjectExplorerDetailsModel(restartedExplorer, temp.Open());
        await OpenTablesAsync(restartedExplorer, restartedRoot);

        Assert.True(restarted.IsColumnVisible(ObjectExplorerDetailsColumns.RowCount));
        Assert.Contains(connection.DetailRequests, request => request.Contains(ObjectExplorerDetailsColumns.RowCount));
        Assert.Equal("20", restarted.GetCellText(restarted.Items.Single(item => item.Text == "dbo.Orders"),
            ObjectExplorerDetailsColumns.RowCount));
    }

    [Fact]
    public async Task OE008_3_SortingByOptionalColumnUsesValuesAndResetViewRestoresDefaults()
    {
        using var temp = new TempSettings();
        var settings = temp.Open();
        var (explorer, root) = Connect();
        using var details = new ObjectExplorerDetailsModel(explorer, settings);
        await OpenTablesAsync(explorer, root);
        details.SetColumnVisible(ObjectExplorerDetailsColumns.RowCount, true);

        details.Sort(ObjectExplorerDetailsColumns.RowCount, descending: false);
        Assert.Equal(["dbo.Orders", "dbo.Customer"], ObjectTexts(details));
        details.ToggleSort(ObjectExplorerDetailsColumns.RowCount);
        Assert.Equal(["dbo.Customer", "dbo.Orders"], ObjectTexts(details));

        // Hiding the sort column falls back to Name ascending.
        details.SetColumnVisible(ObjectExplorerDetailsColumns.RowCount, false);
        Assert.Equal(ObjectExplorerDetailsColumns.Name, details.SortColumn);
        Assert.False(details.SortDescending);

        details.SetColumnVisible(ObjectExplorerDetailsColumns.Name, false);
        Assert.True(details.IsColumnVisible(ObjectExplorerDetailsColumns.Name));

        details.SetColumnVisible("owner", true);
        details.ToggleSort(ObjectExplorerDetailsColumns.Name);
        details.ResetView();
        Assert.Equal(["name", "schema", "createDate"], details.VisibleColumns.Select(column => column.Id));
        Assert.False(details.SortDescending);
        Assert.Null(settings.Get(SettingsStore.ObjectExplorerDetailsView(ObjectExplorerDetailsFolderType.Tables)));
    }

    [Fact]
    public async Task OE008_5_ColumnChoicePersistsPerFolderTypeAndIgnoresUnknownColumns()
    {
        using var temp = new TempSettings();
        var settings = temp.Open();
        settings.Set(SettingsStore.ObjectExplorerDetailsView(ObjectExplorerDetailsFolderType.Tables),
            new ObjectExplorerDetailsViewState(["name", "bogus", "rowCount"], "bogus", true));
        var (explorer, root) = Connect();
        using var details = new ObjectExplorerDetailsModel(explorer, settings);

        Assert.Equal(ObjectExplorerDetailsFolderType.Generic, details.FolderType);
        Assert.Equal(["name"], details.VisibleColumns.Select(column => column.Id));

        await OpenTablesAsync(explorer, root);
        Assert.Equal(["name", "rowCount"], details.VisibleColumns.Select(column => column.Id));
        Assert.Equal(ObjectExplorerDetailsColumns.Name, details.SortColumn);
        Assert.False(details.SortDescending);
    }

    [Fact]
    public void OE008_5_CatalogMatchesSpecDefaultsAndFolderTypes()
    {
        static string[] Defaults(ObjectExplorerDetailsFolderType type) =>
            [.. ObjectExplorerDetailsColumns.For(type).Where(column => column.IsDefault).Select(column => column.Id)];

        Assert.Equal(["name", "recoveryModel", "compatibilityLevel", "collation", "owner", "containmentType"],
            Defaults(ObjectExplorerDetailsFolderType.Databases));
        Assert.Equal(["name", "schema", "createDate", "owner"], Defaults(ObjectExplorerDetailsFolderType.Views));
        Assert.Equal(["name", "createDate"], Defaults(ObjectExplorerDetailsFolderType.Logins));
        Assert.Equal(["name"], Defaults(ObjectExplorerDetailsFolderType.Indexes));
        Assert.Equal(11, ObjectExplorerDetailsColumns.For(ObjectExplorerDetailsFolderType.Tables).Count(column => !column.IsDefault));
        Assert.All(Enum.GetValues<ObjectExplorerDetailsFolderType>(), type =>
            Assert.Equal("name", ObjectExplorerDetailsColumns.For(type)[0].Id));
        Assert.Equal("ObjectExplorerDetailsColumnRowCount",
            ObjectExplorerDetailsColumns.For(ObjectExplorerDetailsFolderType.Tables).Single(column => column.Id == "rowCount").LabelKey);
        Assert.Equal(string.Empty, ObjectExplorerDetailsColumns.Format(null));
        Assert.Equal("True", ObjectExplorerDetailsColumns.Format(true));
        Assert.True(ObjectExplorerDetailsColumns.CompareValues(null, 1) < 0);
        Assert.True(ObjectExplorerDetailsColumns.CompareValues(2, 10L) < 0);
    }

    [Fact]
    public async Task OE008_7_1_SelectingLeafShowsParentFolderWithLeafSelected()
    {
        var (explorer, root) = Connect();
        using var details = new ObjectExplorerDetailsModel(explorer);
        var tables = await OpenTablesAsync(explorer, root);
        var sales = tables.Parent!;
        var security = Child(sales, "Security");
        explorer.SelectedNode = security;
        await WaitLoadedAsync(security);
        var leaf = security.Children.First(child => !child.ShowExpander);

        explorer.SelectedNode = leaf;

        Assert.Same(security, details.CurrentNode);
        Assert.Same(leaf, details.SelectedItem);
    }

    [Fact]
    public async Task OE008_8_SynchronizeSelectsRowObjectInTreeWithoutChangingList()
    {
        var (explorer, root) = Connect();
        using var details = new ObjectExplorerDetailsModel(explorer);
        var tables = await OpenTablesAsync(explorer, root);
        var orders = details.Items.Single(item => item.Text == "dbo.Orders");
        Assert.False(details.CanSynchronize);

        details.SelectedItem = orders;
        Assert.True(details.CanSynchronize);
        Assert.True(details.Synchronize());

        Assert.Same(orders, explorer.SelectedNode);
        Assert.Same(tables, details.CurrentNode);
        Assert.Same(orders, details.SelectedItem);
        for (var ancestor = orders.Parent; ancestor != null; ancestor = ancestor.Parent)
            Assert.True(ancestor.IsExpanded);
    }

    [Fact]
    public async Task OE008_9_BackForwardAndUpNavigateFolders()
    {
        var (explorer, root) = Connect();
        using var details = new ObjectExplorerDetailsModel(explorer);
        var databases = Child(root, "Databases");
        explorer.SelectedNode = databases;
        await WaitLoadedAsync(databases);
        var tables = await OpenTablesAsync(explorer, root);
        var sales = tables.Parent!;

        Assert.True(details.CanGoBack);
        Assert.False(details.CanGoForward);

        Assert.True(details.GoBack());
        Assert.Same(sales, details.CurrentNode);
        Assert.Same(sales, explorer.SelectedNode);
        Assert.True(details.CanGoForward);

        Assert.True(details.GoForward());
        Assert.Same(tables, details.CurrentNode);
        Assert.Same(tables, explorer.SelectedNode);
        Assert.False(details.CanGoForward);

        Assert.True(details.GoUp());
        Assert.Same(sales, details.CurrentNode);
        Assert.Same(tables, details.SelectedItem);
        Assert.Same(sales, explorer.SelectedNode);
        Assert.False(details.CanGoForward);

        Assert.True(details.GoBack());
        Assert.Same(tables, details.CurrentNode);
    }

    [Fact]
    public async Task OE008_7_2_OpenDrillsIntoFoldersButNotLeaves()
    {
        var (explorer, root) = Connect();
        using var details = new ObjectExplorerDetailsModel(explorer);
        var databases = Child(root, "Databases");

        Assert.True(details.Open(databases));
        await WaitLoadedAsync(databases);

        Assert.Same(databases, details.CurrentNode);
        Assert.Same(databases, explorer.SelectedNode);
        Assert.True(details.CanGoBack);

        var tables = await OpenTablesAsync(explorer, root);
        var orders = details.Items.Single(item => item.Text == "dbo.Orders");
        Assert.True(details.Open(orders));
        await WaitLoadedAsync(orders);
        Assert.Same(orders, details.CurrentNode);
        Assert.Contains(details.Items, item => item.Text == "Columns");

        var columns = Child(orders, "Columns");
        Assert.True(details.Open(columns));
        await WaitLoadedAsync(columns);
        Assert.True(details.GoBack());
        Assert.True(details.GoBack());
        Assert.Same(tables, details.CurrentNode);

        var sales = tables.Parent!;
        var security = Child(sales, "Security");
        explorer.SelectedNode = security;
        await WaitLoadedAsync(security);
        var leaf = details.Items.First(item => !item.ShowExpander);
        Assert.False(details.Open(leaf));
        Assert.Same(security, details.CurrentNode);
    }

    [Fact]
    public async Task OE008_7_9_RefreshKeepsSelectionByObjectIdentity()
    {
        var (explorer, root) = Connect();
        using var details = new ObjectExplorerDetailsModel(explorer);
        var tables = await OpenTablesAsync(explorer, root);
        var orders = details.Items.Single(item => item.Text == "dbo.Orders");
        details.SelectedItem = orders;

        await details.RefreshAsync();

        Assert.Same(tables, details.CurrentNode);
        var reloaded = details.Items.Single(item => item.Text == "dbo.Orders");
        Assert.Same(reloaded, details.SelectedItem);
        Assert.Equal(tables.Children, details.Items);
    }

    [Fact]
    public async Task OE008_7_9_OverlappingRefreshWhileLoadingPreservesSelectionByIdentity()
    {
        var connection = new CatalogConnection(new ServerFacts("srv01", "16.0.4135", "sa"));
        var explorer = new ObjectExplorerModel();
        var (root, _) = explorer.ConnectServer(connection);
        using var details = new ObjectExplorerDetailsModel(explorer);

        var databases = Child(root, "Databases");
        explorer.SelectedNode = databases;
        await WaitLoadedAsync(databases);
        var originalSales = details.Items.Single(item => item.Text == "Sales");
        details.SelectedItem = originalSales;
        Assert.True(details.Synchronize());
        Assert.Same(originalSales, explorer.SelectedNode);
        Assert.Same(databases, details.CurrentNode);

        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        connection.LoadGate = gate.Task;

        var firstRefresh = details.RefreshAsync();
        Assert.True(details.IsLoading);
        Assert.Empty(details.Items);
        Assert.Null(details.SelectedItem);

        var secondRefresh = details.RefreshAsync();
        Assert.True(details.IsLoading);
        Assert.Empty(details.Items);
        Assert.Null(details.SelectedItem);

        gate.SetResult();
        await Task.WhenAll(firstRefresh, secondRefresh);

        Assert.Same(databases, details.CurrentNode);
        Assert.False(details.IsLoading);
        var reloadedSales = details.Items.Single(item => item.Text == "Sales");
        Assert.NotSame(originalSales, reloadedSales);
        Assert.Same(reloadedSales, details.SelectedItem);
        Assert.Same(reloadedSales, explorer.SelectedNode);
        Assert.Equal(databases.Children, details.Items);
    }

    [Fact]
    public async Task OE008_7_9_RefreshAfterSynchronizeKeepsFolderAndRestoresRowByIdentity()
    {
        var (explorer, root) = Connect();
        using var details = new ObjectExplorerDetailsModel(explorer);
        var tables = await OpenTablesAsync(explorer, root);
        var orders = details.Items.Single(item => item.Text == "dbo.Orders");
        Assert.True(orders.ShowExpander);
        details.SelectedItem = orders;
        Assert.True(details.Synchronize());
        Assert.Same(orders, explorer.SelectedNode);
        Assert.Same(tables, details.CurrentNode);

        await details.RefreshAsync();

        Assert.Same(tables, details.CurrentNode);
        var reloaded = details.Items.Single(item => item.Text == "dbo.Orders");
        Assert.NotSame(orders, reloaded);
        Assert.Same(reloaded, details.SelectedItem);
        Assert.Same(reloaded, explorer.SelectedNode);
        Assert.Equal(tables.Children, details.Items);
    }

    [Fact]
    public async Task OE008_7_1_AncestorRefreshRemovingCurrentFolderUpdatesDetailsToFallbackSelection()
    {
        var connection = new CatalogConnection(new ServerFacts("srv01", "16.0.4135", "sa"));
        var explorer = new ObjectExplorerModel();
        var (root, _) = explorer.ConnectServer(connection);
        using var details = new ObjectExplorerDetailsModel(explorer);

        var databases = Child(root, "Databases");
        explorer.SelectedNode = databases;
        await WaitLoadedAsync(databases);
        var sales = Child(databases, "Sales");
        explorer.SelectedNode = sales;
        await WaitLoadedAsync(sales);

        Assert.Same(sales, details.CurrentNode);
        Assert.Equal(@"srv01 (SQL Server 16.0.4135 - sa)\Databases\Sales", details.PathText);
        Assert.Contains(details.Items, item => item.Text == "Tables");

        // Simulate Delete on Sales: catalog drops Sales, then Databases refreshes.
        connection.RemoveDatabase("Sales");
        await explorer.RefreshNodeAsync(databases);

        Assert.Same(databases, explorer.SelectedNode);
        Assert.Same(databases, details.CurrentNode);
        Assert.Equal(@"srv01 (SQL Server 16.0.4135 - sa)\Databases", details.PathText);
        Assert.DoesNotContain(details.Items, item => item.Text == "Sales");
        Assert.Equal(databases.Children, details.Items);
        Assert.Null(details.SelectedItem);
    }

    [Fact]
    public async Task OE008_7_1_LoadedEmptyFolderShowsFolderNotParentWhenSelectedOrOpened()
    {
        var (explorer, root) = Connect();
        var databases = Child(root, "Databases");
        await explorer.ExpandNodeAsync(databases);
        var sales = Child(databases, "Sales");
        await explorer.ExpandNodeAsync(sales);
        var tables = Child(sales, "Tables");
        await explorer.ExpandNodeAsync(tables);
        var orders = Child(tables, "dbo.Orders");
        await explorer.ExpandNodeAsync(orders);
        var triggers = Child(orders, "Triggers");
        await explorer.ExpandNodeAsync(triggers);

        Assert.True(triggers.HasCompletedLoad);
        Assert.Empty(triggers.Children);
        Assert.False(triggers.ShowExpander);

        // Opening Details while the loaded empty folder is already selected in the tree.
        explorer.SelectedNode = triggers;
        using var details = new ObjectExplorerDetailsModel(explorer);
        Assert.Same(triggers, details.CurrentNode);
        Assert.Equal(@"srv01 (SQL Server 16.0.4135 - sa)\Databases\Sales\Tables\dbo.Orders\Triggers", details.PathText);
        Assert.Empty(details.Items);

        // Selecting the loaded empty folder while Details is open on its parent table.
        explorer.SelectedNode = orders;
        Assert.Same(orders, details.CurrentNode);
        explorer.SelectedNode = triggers;
        Assert.Same(triggers, details.CurrentNode);
        Assert.Equal(@"srv01 (SQL Server 16.0.4135 - sa)\Databases\Sales\Tables\dbo.Orders\Triggers", details.PathText);
        Assert.Empty(details.Items);

        // Activating the loaded empty folder row from its parent table's Details list.
        explorer.SelectedNode = orders;
        Assert.Same(orders, details.CurrentNode);
        Assert.True(details.Open(triggers));
        Assert.Same(triggers, details.CurrentNode);
        Assert.Same(triggers, explorer.SelectedNode);
        Assert.Equal(@"srv01 (SQL Server 16.0.4135 - sa)\Databases\Sales\Tables\dbo.Orders\Triggers", details.PathText);
        Assert.Empty(details.Items);
    }

    [Fact]
    public async Task OE008_9_RefreshPreservesForwardHistoryForSurvivingObjectByIdentity()
    {
        var connection = new CatalogConnection(new ServerFacts("srv01", "16.0.4135", "sa"));
        var explorer = new ObjectExplorerModel();
        var (root, _) = explorer.ConnectServer(connection);
        using var details = new ObjectExplorerDetailsModel(explorer);

        var tables = await OpenTablesAsync(explorer, root);
        var originalOrders = details.Items.Single(item => item.Text == "dbo.Orders");
        Assert.True(details.Open(originalOrders));
        await WaitLoadedAsync(originalOrders);
        Assert.Same(originalOrders, details.CurrentNode);

        Assert.True(details.GoBack());
        Assert.Same(tables, details.CurrentNode);
        Assert.True(details.CanGoForward);

        await details.RefreshAsync();

        var reloadedOrders = details.Items.Single(item => item.Text == "dbo.Orders");
        Assert.NotSame(originalOrders, reloadedOrders);
        Assert.True(details.CanGoForward);

        Assert.True(details.GoForward());
        await WaitLoadedAsync(reloadedOrders);
        Assert.Same(reloadedOrders, details.CurrentNode);
        Assert.Same(reloadedOrders, explorer.SelectedNode);
        Assert.Contains(details.Items, item => item.Text == "Columns");
        Assert.False(details.CanGoForward);

        // If the object is removed before refresh, Forward becomes disabled.
        Assert.True(details.GoBack());
        Assert.True(details.CanGoForward);
        connection.RemoveTable("dbo", "Orders");
        await details.RefreshAsync();

        Assert.False(details.CanGoForward);
        Assert.False(details.GoForward());
    }

    [Fact]
    public void OE008_DisconnectClearsListAndHistorySkipsRemovedFolders()
    {
        var (explorer, root) = Connect();
        using var details = new ObjectExplorerDetailsModel(explorer);
        explorer.SelectedNode = Child(root, "Security");

        explorer.DisconnectSelected();

        Assert.Null(details.CurrentNode);
        Assert.Empty(details.Items);
        Assert.Equal(string.Empty, details.PathText);
        Assert.False(details.CanGoBack);
        Assert.False(details.CanGoForward);
    }

    [Fact]
    public void OE008_DisposeStopsFollowingTree()
    {
        var (explorer, root) = Connect();
        var details = new ObjectExplorerDetailsModel(explorer);
        details.Dispose();

        explorer.SelectedNode = Child(root, "Security");

        Assert.Null(details.CurrentNode);
        Assert.Empty(details.Items);
    }

    [Fact]
    public async Task OE008_7_WithSeveralRowsSelectedPropertyPaneShowsOnlyCount()
    {
        var (explorer, root) = Connect();
        using var details = new ObjectExplorerDetailsModel(explorer);
        await OpenTablesAsync(explorer, root);
        var customer = details.Items.Single(item => item.Text == "dbo.Customer");
        var orders = details.Items.Single(item => item.Text == "dbo.Orders");

        details.SelectItems([customer, orders]);

        var pane = details.PropertyPane;
        Assert.Equal(ObjectExplorerDetailsPaneKind.Multiple, pane.Kind);
        Assert.Equal(2, pane.Count);
        Assert.Null(pane.Node);
        Assert.Empty(pane.Properties);
        Assert.Equal([customer, orders], details.SelectedItems);
        Assert.Same(customer, details.SelectedItem);

        // Re-sorting keeps the multi-row selection.
        details.ToggleSort(ObjectExplorerDetailsColumns.Name);
        Assert.Equal(2, details.SelectedItems.Count);
        Assert.Equal(ObjectExplorerDetailsPaneKind.Multiple, details.PropertyPane.Kind);
    }

    [Fact]
    public async Task OE008_7_5_PropertyPaneShowsSelectedRowPropertiesAndFolderSummary()
    {
        var (explorer, root) = Connect();
        var connection = (CatalogConnection)root.Connection!;
        using var details = new ObjectExplorerDetailsModel(explorer);
        var tables = await OpenTablesAsync(explorer, root);

        var summary = details.PropertyPane;
        Assert.Equal(ObjectExplorerDetailsPaneKind.Summary, summary.Kind);
        Assert.Same(tables, summary.Node);
        Assert.Equal(details.Items.Count, summary.Count);

        var customer = details.Items.Single(item => item.Text == "dbo.Customer");
        details.SelectedItem = customer;
        for (var i = 0; i < 200 && details.PropertyPane.Properties.Single(p => p.Id == "rowCount").Value.Length == 0; i++)
            await Task.Delay(5, TestContext.Current.CancellationToken);

        var pane = details.PropertyPane;
        Assert.Equal(ObjectExplorerDetailsPaneKind.Single, pane.Kind);
        Assert.Same(customer, pane.Node);
        // Every Tables column except Name, in check-list order, whether or not it is visible in the list.
        Assert.Equal(details.AvailableColumns.Skip(1).Select(column => column.Id), pane.Properties.Select(p => p.Id));
        Assert.Equal("ObjectExplorerDetailsColumnRowCount", pane.Properties.Single(p => p.Id == "rowCount").LabelKey);
        Assert.Equal("500", pane.Properties.Single(p => p.Id == "rowCount").Value);
        Assert.Equal("dbo", pane.Properties.Single(p => p.Id == "schema").Value);
        Assert.Equal(new DateTime(2024, 3, 14).ToString("g", System.Globalization.CultureInfo.CurrentCulture),
            pane.Properties.Single(p => p.Id == "createDate").Value);
        Assert.Contains(connection.DetailRequests, request =>
            request.SequenceEqual(details.AvailableColumns.Skip(1).Select(column => column.Id)));

        // The full property load runs once per folder.
        var requests = connection.DetailRequests.Count;
        details.SelectedItem = details.Items.Single(item => item.Text == "dbo.Orders");
        Assert.Equal(requests, connection.DetailRequests.Count);
        Assert.Equal("20", details.PropertyPane.Properties.Single(p => p.Id == "rowCount").Value);

        details.SelectItems([]);
        Assert.Equal(ObjectExplorerDetailsPaneKind.Summary, details.PropertyPane.Kind);
    }

    [Fact]
    public void OE008_11_PropertyCopyTextIsValueOrNameTabValueOnePerLine()
    {
        (string, string)[] properties = [("Owner", "sa"), ("Row Count", "500")];

        Assert.Equal("sa", ObjectExplorerDetailsPane.FormatForCopy(properties[..1], withNames: false));
        Assert.Equal("Owner\tsa", ObjectExplorerDetailsPane.FormatForCopy(properties[..1], withNames: true));
        Assert.Equal("sa" + Environment.NewLine + "500", ObjectExplorerDetailsPane.FormatForCopy(properties, withNames: false));
        Assert.Equal("Owner\tsa" + Environment.NewLine + "Row Count\t500",
            ObjectExplorerDetailsPane.FormatForCopy(properties, withNames: true));
    }

    [Fact]
    public async Task OE008_5_MultiSelectContextMenuOffersScriptAsDeleteAndRefreshOnly()
    {
        var (explorer, root) = Connect();
        using var details = new ObjectExplorerDetailsModel(explorer);
        await OpenTablesAsync(explorer, root);

        var customer = details.Items.Single(item => item.Text == "dbo.Customer");
        var orders = details.Items.Single(item => item.Text == "dbo.Orders");
        var systemFolder = details.Items.First(item => item.Kind == ObjectExplorerNodeKind.Folder);

        // Single row receives the full OE-004 table context menu.
        var singleMenu = ObjectExplorerContextMenuBuilder.BuildMultiSelect([customer]);
        Assert.Contains(singleMenu, item => item.Name == "ObjectExplorerNewTable");
        Assert.Contains(singleMenu, item => item.Name == "ObjectExplorerScriptAs");
        Assert.Contains(singleMenu, item => item.Name == "ObjectExplorerDelete");
        Assert.Contains(singleMenu, item => item.Name == "ObjectExplorerProperties");

        // Several tables receive only Script Table as, Delete, separator, Refresh.
        var multiMenu = ObjectExplorerContextMenuBuilder.BuildMultiSelect([customer, orders]);
        Assert.Equal(
            ["ObjectExplorerScriptAs", "ObjectExplorerDelete", "---", "Refresh"],
            multiMenu.Select(item => item.IsSeparator ? "---" : item.Name).ToArray());
        Assert.Equal("Script Table as", multiMenu[0].DefaultLabel);
        Assert.Equal(["Customer", "Orders"], multiMenu[0].ScriptAsMenu!.AllRequests.Select(r => r.ObjectName).ToArray());

        // Mixing a folder and a table leaves only Refresh.
        var mixedMenu = ObjectExplorerContextMenuBuilder.BuildMultiSelect([systemFolder, customer]);
        Assert.Equal(["Refresh"], mixedMenu.Select(item => item.Name).ToArray());

        // Selection delete availability tracks whether all selected items are deletable.
        details.SelectItems([customer, orders]);
        Assert.True(details.CanDeleteSelection);

        details.SelectItems([systemFolder, customer]);
        Assert.False(details.CanDeleteSelection);
    }

    [Fact]
    public async Task OE008_7_4_FormatSelectedRowsForCopyUsesVisibleColumnsAndTabSeparation()
    {
        var (explorer, root) = Connect();
        using var details = new ObjectExplorerDetailsModel(explorer);
        await OpenTablesAsync(explorer, root);

        var orders = details.Items.Single(item => item.Text == "dbo.Orders");
        var customer = details.Items.Single(item => item.Text == "dbo.Customer");
        for (var i = 0; i < 200 && string.IsNullOrEmpty(details.GetCellText(orders, "createDate")); i++)
            await Task.Delay(5, TestContext.Current.CancellationToken);

        details.SelectItems([orders, customer]);
        var copied = details.FormatSelectedRowsForCopy().Split(Environment.NewLine);

        Assert.Equal(2, copied.Length);
        Assert.StartsWith("dbo.Orders\tdbo\t", copied[0], StringComparison.Ordinal);
        Assert.StartsWith("dbo.Customer\tdbo\t", copied[1], StringComparison.Ordinal);
    }

    [Fact]
    public void OE008_8_DeleteKeyIsBoundInObjectExplorerDetailsScope()
    {
        var map = DefaultKeyBindings.CreateMap();
        var chord = KeyChord.Parse("Del");
        Assert.Contains(map.Entries, entry =>
            entry.Command == "Delete" &&
            entry.Scope == KeyBindingScopes.ObjectExplorerDetails &&
            entry.Chord == chord);
    }

    private static (ObjectExplorerModel Explorer, ObjectExplorerNode Root) Connect()
    {
        var explorer = new ObjectExplorerModel();
        var (root, _) = explorer.ConnectServer(new CatalogConnection(new ServerFacts("srv01", "16.0.4135", "sa")));
        return (explorer, root);
    }

    private static async Task<ObjectExplorerNode> OpenTablesAsync(ObjectExplorerModel explorer, ObjectExplorerNode root)
    {
        var databases = Child(root, "Databases");
        await explorer.LoadNodeAsync(databases);
        var sales = Child(databases, "Sales");
        explorer.SelectedNode = sales;
        await WaitLoadedAsync(sales);
        var tables = Child(sales, "Tables");
        explorer.SelectedNode = tables;
        await WaitLoadedAsync(tables);
        return tables;
    }

    private static string[] ObjectTexts(ObjectExplorerDetailsModel details) =>
        [.. details.Items.Where(item => item.Kind != ObjectExplorerNodeKind.Folder).Select(item => item.Text)];

    private static ObjectExplorerNode Child(ObjectExplorerNode parent, string text) =>
        parent.Children.Single(child => child.Text == text);

    private static async Task WaitLoadedAsync(ObjectExplorerNode node)
    {
        for (var i = 0; i < 200 && (node.IsLoading || (node.HasLazyChildren && !node.HasCompletedLoad)); i++)
            await Task.Delay(5);
        Assert.False(node.IsLoading);
    }

    private sealed class CatalogConnection(ServerFacts facts) : IObjectExplorerConnection
    {
        private readonly List<DatabaseCatalogEntry> _databases =
        [
            new("master", 1, "ONLINE", false, "MULTI_USER"),
            new("Sales", 5, "ONLINE", false, "MULTI_USER")
        ];

        private readonly List<TableCatalogEntry> _tables =
        [
            new("dbo", "Customer", 100, IsMsShipped: false, IsFileTable: false, IsExternal: false, IsNode: false, IsEdge: false),
            new("dbo", "Orders", 101, IsMsShipped: false, IsFileTable: false, IsExternal: false, IsNode: false, IsEdge: false)
        ];

        public void RemoveDatabase(string name) =>
            _databases.RemoveAll(db => string.Equals(db.Name, name, StringComparison.OrdinalIgnoreCase));

        public void RemoveTable(string schema, string name) =>
            _tables.RemoveAll(t =>
                string.Equals(t.SchemaName, schema, StringComparison.OrdinalIgnoreCase) &&
                string.Equals(t.Name, name, StringComparison.OrdinalIgnoreCase));

        public Task? LoadGate { get; set; }

        public ConnectionProfile Profile { get; } = new(facts.Server, facts.Login);
        public ServerFacts Facts { get; } = facts;

        public Task<ServerFacts> RefreshFactsAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(Facts);

        public async Task LoadChildrenAsync(
            ObjectExplorerNode node,
            Action<ObjectExplorerNodeDescriptor> onChild,
            CancellationToken cancellationToken = default)
        {
            if (LoadGate is { } gate)
                await gate.WaitAsync(cancellationToken);

            var db = node.DatabaseName ?? string.Empty;
            IReadOnlyList<ObjectExplorerNodeDescriptor> children = node.FolderKind switch
            {
                ObjectExplorerFolderKind.Databases => ObjectExplorerDatabases.CreateDatabasesFolderChildren(_databases),
                ObjectExplorerFolderKind.Database when !string.IsNullOrEmpty(db) =>
                    ObjectExplorerDatabases.CreateDatabaseChildFolders(db),
                ObjectExplorerFolderKind.Tables when !string.IsNullOrEmpty(db) =>
                    ObjectExplorerTablesAndViews.CreateTablesFolderChildren(db, _tables),
                ObjectExplorerFolderKind.Table =>
                [
                    new ObjectExplorerNodeDescriptor("Folder:Columns", "Columns", ObjectExplorerNodeKind.Folder,
                        ObjectExplorerFolderKind.Columns, HasLazyChildren: true, DatabaseName: db,
                        SchemaName: node.SchemaName, ObjectName: node.ObjectName, ObjectId: node.ObjectId),
                    new ObjectExplorerNodeDescriptor("Folder:Triggers", "Triggers", ObjectExplorerNodeKind.Folder,
                        ObjectExplorerFolderKind.Triggers, HasLazyChildren: true, DatabaseName: db,
                        SchemaName: node.SchemaName, ObjectName: node.ObjectName, ObjectId: node.ObjectId)
                ],
                ObjectExplorerFolderKind.DatabaseSecurity when !string.IsNullOrEmpty(db) =>
                    [new ObjectExplorerNodeDescriptor("User:dbo", "dbo", ObjectExplorerNodeKind.User, DatabaseName: db)],
                _ => []
            };

            foreach (var child in children)
                onChild(child);
        }

        public List<string[]> DetailRequests { get; } = [];

        public Task<IReadOnlyList<ObjectExplorerDetailsRow>> LoadDetailsAsync(
            ObjectExplorerNode folder,
            IReadOnlyCollection<string> columnIds,
            CancellationToken cancellationToken = default)
        {
            DetailRequests.Add([.. columnIds]);
            IReadOnlyList<ObjectExplorerDetailsRow> rows = folder.FolderKind == ObjectExplorerFolderKind.Tables
                ?
                [
                    new("Customer", 100, new Dictionary<string, object?>
                    {
                        ["createDate"] = new DateTime(2024, 3, 14), ["rowCount"] = 500L
                    }),
                    new("Orders", 101, new Dictionary<string, object?>
                    {
                        ["createDate"] = new DateTime(2025, 1, 2), ["rowCount"] = 20L
                    })
                ]
                : [];
            return Task.FromResult(rows);
        }

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }

    private sealed class TempSettings : IDisposable
    {
        private readonly DirectoryInfo _directory = Directory.CreateTempSubdirectory("tsdm-oed-");

        /// <summary>A fresh store over the same file, as after a restart.</summary>
        public SettingsStore Open()
        {
            var paths = new AppPaths(_directory.FullName, _directory.FullName, _directory.FullName, _directory.FullName);
            var store = new SettingsStore(paths, _ => { });
            store.Reload();
            return store;
        }

        public void Dispose() => _directory.Delete(recursive: true);
    }
}
