using Tsdm.Core;
using Xunit;

namespace Tsdm.Core.Tests;

public class ObjectExplorerModelTests
{
    [Fact]
    public void OE001_3_ConnectServerFormatsRootLabelAndExpandsOneLevel()
    {
        var model = new ObjectExplorerModel();
        var server = new StubServerConnection(new ServerFacts("srv01", "16.0.4135", "sa"));

        var (root, added) = model.ConnectServer(server);

        Assert.True(added);
        Assert.Same(root, Assert.Single(model.Roots));
        Assert.Equal("srv01 (SQL Server 16.0.4135 - sa)", root.Text);
        Assert.Equal(ObjectExplorerNodeKind.Server, root.Kind);
        Assert.True(root.IsExpanded);
        Assert.Same(root, model.SelectedNode);
        Assert.Same(server, model.SelectedServer);
        Assert.Equal(["Databases", "Security", "Server Objects", "Management", "XEvent Profiler"],
            root.Children.Select(child => child.Text));
        Assert.All(root.Children, child =>
        {
            Assert.False(child.IsExpanded);
            Assert.Equal(ObjectExplorerNodeKind.Folder, child.Kind);
            Assert.Same(root, child.ServerRoot);
        });
    }

    [Fact]
    public void OE001_4_SecondServerAddsSecondRootAtBottomAndBothStayUsable()
    {
        var model = new ObjectExplorerModel();
        var first = new StubServerConnection(new ServerFacts("srv01", "16.0.4135", "sa"));
        var second = new StubServerConnection(new ServerFacts("srv02,1444", "15.0.2000", "app"));

        var (firstRoot, firstAdded) = model.ConnectServer(first);
        var (secondRoot, secondAdded) = model.ConnectServer(second);

        Assert.True(firstAdded);
        Assert.True(secondAdded);
        Assert.Equal([firstRoot, secondRoot], model.Roots);
        Assert.Equal("srv02,1444 (SQL Server 15.0.2000 - app)", secondRoot.Text);
        Assert.Same(secondRoot, model.SelectedNode);
        Assert.Same(second, model.SelectedServer);

        model.SelectedNode = firstRoot.Children[0];
        Assert.Same(first, model.SelectedServer);
        Assert.True(model.CanDisconnect);
        Assert.True(model.CanRefresh);
        Assert.True(model.CanFilter);
    }

    [Fact]
    public void OE001_DuplicateServerAndLoginSelectsExistingRootWhenReuseEnabled()
    {
        var model = new ObjectExplorerModel();
        var first = new StubServerConnection(new ServerFacts("srv01", "16.0.4135", "sa"));
        var duplicate = new StubServerConnection(new ServerFacts("SRV01", "16.0.4135", "SA"));
        var differentLogin = new StubServerConnection(new ServerFacts("srv01", "16.0.4135", "reader"));

        var (firstRoot, firstAdded) = model.ConnectServer(first);
        firstRoot.IsExpanded = false;
        model.SelectedNode = null;

        var (reused, reusedAdded) = model.ConnectServer(duplicate);
        Assert.True(firstAdded);
        Assert.False(reusedAdded);
        Assert.Same(firstRoot, reused);
        Assert.True(firstRoot.IsExpanded);
        Assert.Same(firstRoot, model.SelectedNode);
        Assert.Single(model.Roots);

        var (secondRoot, secondAdded) = model.ConnectServer(differentLogin);
        Assert.True(secondAdded);
        Assert.Equal([firstRoot, secondRoot], model.Roots);
    }

    [Fact]
    public void OE001_9_DisconnectRemovesOwningServerFromRootOrChildSelectionAndKeepsOtherRoots()
    {
        var model = new ObjectExplorerModel();
        var first = new StubServerConnection(new ServerFacts("srv01", "16.0.4135", "sa"));
        var second = new StubServerConnection(new ServerFacts("srv02", "17.0.1000", "sa"));

        var (firstRoot, _) = model.ConnectServer(first);
        var (secondRoot, _) = model.ConnectServer(second);

        // Select a child folder under the first server and disconnect.
        model.SelectedNode = firstRoot.Children[1];
        Assert.Same(first, model.SelectedServer);

        var removed = model.DisconnectSelected();
        Assert.Same(first, removed);
        Assert.Equal([secondRoot], model.Roots);
        Assert.Null(model.SelectedNode);
        Assert.False(model.CanDisconnect);
        Assert.False(model.CanRefresh);

        // Second server remains usable.
        model.SelectedNode = secondRoot;
        Assert.Same(second, model.SelectedServer);
        Assert.True(model.CanDisconnect);
        Assert.True(model.CanRefresh);
    }

    [Fact]
    public void OE001_10_SingleSelectionAndToolbarStatesTrackSelectedNode()
    {
        var model = new ObjectExplorerModel();
        Assert.False(model.CanDisconnect);
        Assert.False(model.CanStop);
        Assert.False(model.CanFilter);
        Assert.False(model.CanRefresh);

        var (root, _) = model.ConnectServer(new StubServerConnection(new ServerFacts("srv01", "16.0", "sa")));
        Assert.Same(root, model.SelectedNode);
        Assert.True(model.CanDisconnect);
        Assert.True(model.CanRefresh);
        Assert.False(model.CanFilter);

        var databases = root.Children[0];
        var security = root.Children[1];
        model.SelectedNode = databases;
        Assert.Same(databases, model.SelectedNode);
        Assert.True(model.CanFilter);

        model.SelectedNode = security;
        Assert.Same(security, model.SelectedNode);
        Assert.False(model.CanFilter);

        // Detached nodes cannot be selected.
        var orphan = new ObjectExplorerModel();
        var (otherRoot, _) = orphan.ConnectServer(new StubServerConnection(new ServerFacts("other", "16.0", "sa")));
        model.SelectedNode = otherRoot;
        Assert.Null(model.SelectedNode);
    }

    [Fact]
    public void OE001_ApplyLocalizationUpdatesBuiltInFoldersAndServerNode()
    {
        var model = new ObjectExplorerModel();
        var (root, _) = model.ConnectServer(new StubServerConnection(new ServerFacts("srv01", "16.0", "sa")));

        model.ApplyLocalization(key => key switch
        {
            "ObjectExplorerDatabases" => "Bancos de Dados",
            "ObjectExplorerSecurity" => "Seguranca",
            "ObjectExplorerServerObjects" => "Objetos do Servidor",
            "ObjectExplorerManagement" => "Gerenciamento",
            "ObjectExplorerXEventProfiler" => "XEvent Profiler",
            _ => key
        }, "{0} [SQL Server {1} | {2}]");

        Assert.Equal("srv01 [SQL Server 16.0 | sa]", root.Text);
        Assert.Equal(["Bancos de Dados", "Seguranca", "Objetos do Servidor", "Gerenciamento", "XEvent Profiler"],
            root.Children.Select(child => child.Text));
    }

    [Fact]
    public async Task OE001_1_StopBeforeAnyRowArrives_DiscardsStaleRowsAndCompletionKeepsExpanderAndAllowsFreshLoad()
    {
        var loader = new ControlledServerConnection(new ServerFacts("srv01", "16.0.4135", "sa"));
        var model = new ObjectExplorerModel();
        var (root, _) = model.ConnectServer(loader);
        var databases = root.Children[0];

        Assert.True(databases.ShowExpander);
        Assert.False(model.CanStop);

        var firstLoad = model.ExpandNodeAsync(databases);
        var attempt1 = Assert.Single(loader.Requests);
        Assert.True(databases.IsLoading);
        Assert.Equal("Databases (expanding...)", databases.Text);
        Assert.Empty(databases.Children);
        Assert.True(databases.ShowExpander);
        Assert.True(model.CanStop);

        // Stop before any row arrives.
        model.Stop(databases);
        Assert.True(attempt1.CancellationToken.IsCancellationRequested);
        Assert.False(model.CanStop);
        Assert.Equal(0, model.ActiveLoadCount);
        Assert.False(databases.IsLoading);
        Assert.Equal("Databases", databases.Text);
        Assert.False(databases.IsExpanded);
        Assert.True(databases.ShowExpander);
        Assert.False(databases.HasCompletedLoad);

        // Deliver late rows and completion from the stopped load: everything must be discarded.
        attempt1.Emit(new ObjectExplorerNodeDescriptor("Database:OldDb", "OldDb", ObjectExplorerNodeKind.Database));
        attempt1.Complete();
        await firstLoad;

        Assert.Empty(databases.Children);
        Assert.True(databases.ShowExpander);
        Assert.False(databases.HasCompletedLoad);
        Assert.False(model.CanStop);
        Assert.Equal(0, model.ActiveLoadCount);

        // Expanding again starts a fresh load.
        var secondLoad = model.ExpandNodeAsync(databases);
        Assert.Equal(2, loader.Requests.Count);
        var attempt2 = loader.Requests[1];
        Assert.True(databases.IsLoading);
        Assert.True(model.CanStop);

        attempt2.Emit(new ObjectExplorerNodeDescriptor("Database:Sales", "Sales", ObjectExplorerNodeKind.Database));
        attempt2.Complete();
        await secondLoad;

        Assert.False(databases.IsLoading);
        Assert.False(model.CanStop);
        Assert.True(databases.HasCompletedLoad);
        Assert.True(databases.ShowExpander);
        Assert.Equal(["Sales"], databases.Children.Select(child => child.Text));
    }

    [Fact]
    public async Task OE001_5_ExpandingDatabasesFirstTimeRunsOneQueryShowsExpandingSuffixWithoutPlaceholder()
    {
        var loader = new ControlledServerConnection(new ServerFacts("srv01", "16.0.4135", "sa"));
        var model = new ObjectExplorerModel();
        var (root, _) = model.ConnectServer(loader);
        var databases = root.Children[0];

        var loadTask = model.ExpandNodeAsync(databases);

        var request = Assert.Single(loader.Requests);
        Assert.Same(databases, request.Node);
        Assert.Equal("Databases (expanding...)", databases.Text);
        Assert.Empty(databases.Children);
        Assert.True(databases.ShowExpander);
        Assert.True(model.CanStop);

        request.Emit(new ObjectExplorerNodeDescriptor("Database:Sales", "Sales", ObjectExplorerNodeKind.Database));
        request.Complete();
        await loadTask;

        Assert.Equal("Databases", databases.Text);
        Assert.False(model.CanStop);
        Assert.Equal(["Sales"], databases.Children.Select(child => child.Text));

        // Collapsing and re-expanding reuses the loaded children without running another query.
        databases.IsExpanded = false;
        databases.IsExpanded = true;
        Assert.Single(loader.Requests);
    }

    [Fact]
    public async Task OE001_6_StopDuringLongExpansionCancelsQueryAndLeavesPartialList()
    {
        var loader = new ControlledServerConnection(new ServerFacts("srv01", "16.0.4135", "sa"));
        var model = new ObjectExplorerModel();
        var (root, _) = model.ConnectServer(loader);
        var databases = root.Children[0];

        var loadTask = model.ExpandNodeAsync(databases);
        var attempt1 = Assert.Single(loader.Requests);

        attempt1.Emit(new ObjectExplorerNodeDescriptor("Database:Alpha", "Alpha", ObjectExplorerNodeKind.Database));
        attempt1.Emit(new ObjectExplorerNodeDescriptor("Database:Beta", "Beta", ObjectExplorerNodeKind.Database));
        Assert.Equal(["Alpha", "Beta"], databases.Children.Select(child => child.Text));

        model.StopAll();
        Assert.True(attempt1.CancellationToken.IsCancellationRequested);
        Assert.False(model.CanStop);
        Assert.False(databases.IsLoading);
        Assert.Equal("Databases", databases.Text);
        Assert.True(databases.IsExpanded);
        Assert.True(databases.HasPartialLoad);
        Assert.Equal(["Alpha", "Beta"], databases.Children.Select(child => child.Text));

        // Late rows and cancellation/completion from the stopped query are ignored.
        attempt1.Emit(new ObjectExplorerNodeDescriptor("Database:Late", "Late", ObjectExplorerNodeKind.Database));
        attempt1.Cancel();
        await loadTask;

        Assert.Equal(["Alpha", "Beta"], databases.Children.Select(child => child.Text));
        Assert.False(model.CanStop);

        // Collapsing and re-expanding keeps the partial list until Refresh is used.
        databases.IsExpanded = false;
        databases.IsExpanded = true;
        Assert.Single(loader.Requests);
        Assert.Equal(["Alpha", "Beta"], databases.Children.Select(child => child.Text));

        // Refresh loads the complete list.
        var refreshTask = model.RefreshNodeAsync(databases);
        Assert.Equal(2, loader.Requests.Count);
        var attempt2 = loader.Requests[1];
        attempt2.Emit(new ObjectExplorerNodeDescriptor("Database:Alpha", "Alpha", ObjectExplorerNodeKind.Database));
        attempt2.Emit(new ObjectExplorerNodeDescriptor("Database:Beta", "Beta", ObjectExplorerNodeKind.Database));
        attempt2.Emit(new ObjectExplorerNodeDescriptor("Database:Gamma", "Gamma", ObjectExplorerNodeKind.Database));
        attempt2.Complete();
        await refreshTask;

        Assert.Equal(["Alpha", "Beta", "Gamma"], databases.Children.Select(child => child.Text));
        Assert.False(databases.HasPartialLoad);
        Assert.True(databases.HasCompletedLoad);
    }

    [Fact]
    public async Task OE001_7_TreeDoesNotReloadAutomaticallyUntilRefreshIsUsed()
    {
        var tables = new List<string> { "dbo.Customer" };
        var server = new DynamicTablesConnection(new ServerFacts("srv01", "16.0.4135", "sa"), tables);
        var model = new ObjectExplorerModel();
        var (root, _) = model.ConnectServer(server);
        var databases = root.Children[0];

        await model.ExpandNodeAsync(databases);
        var sales = Assert.Single(databases.Children);
        var tablesFolder = Assert.Single(sales.Children);
        await model.ExpandNodeAsync(tablesFolder);
        Assert.Equal(["dbo.Customer"], tablesFolder.Children.Select(child => child.Text));

        // Creating a table in a query editor updates the engine catalog, not the tree.
        tables.Add("dbo.Orders");
        tablesFolder.IsExpanded = false;
        tablesFolder.IsExpanded = true;
        Assert.Equal(["dbo.Customer"], tablesFolder.Children.Select(child => child.Text));

        // Refresh on Tables reloads the folder and shows the new table.
        await model.RefreshNodeAsync(tablesFolder);
        Assert.Equal(["dbo.Customer", "dbo.Orders"], tablesFolder.Children.Select(child => child.Text));
    }

    [Fact]
    public async Task OE001_8_RefreshOnFolderReloadsAndKeepsExpandedDescendantsAndSelection()
    {
        var tables = new List<string> { "dbo.Customer", "dbo.Order" };
        var server = new DynamicTablesConnection(new ServerFacts("srv01", "16.0.4135", "sa"), tables, includeArchive: true);
        var model = new ObjectExplorerModel();
        var (root, _) = model.ConnectServer(server);
        var databases = root.Children[0];

        await model.ExpandNodeAsync(databases);
        var sales = databases.Children.Single(child => child.Text == "Sales");
        var archive = databases.Children.Single(child => child.Text == "Archive");
        sales.IsExpanded = true;
        var salesTables = sales.Children.Single(child => child.Text == "Tables");
        await model.ExpandNodeAsync(salesTables);
        Assert.False(archive.IsExpanded);

        // Select a descendant inside Tables, then add a new table and refresh Databases.
        var customer = salesTables.Children.Single(child => child.Text == "dbo.Customer");
        model.SelectedNode = customer;
        tables.Add("dbo.Invoice");

        await model.RefreshNodeAsync(databases);

        var refreshedSales = databases.Children.Single(child => child.Text == "Sales");
        var refreshedArchive = databases.Children.Single(child => child.Text == "Archive");
        Assert.True(refreshedSales.IsExpanded);
        Assert.False(refreshedArchive.IsExpanded);

        var refreshedTables = refreshedSales.Children.Single(child => child.Text == "Tables");
        Assert.True(refreshedTables.IsExpanded);
        Assert.Equal(["dbo.Customer", "dbo.Order", "dbo.Invoice"],
            refreshedTables.Children.Select(child => child.Text));
        Assert.Same(refreshedTables.Children.Single(child => child.Text == "dbo.Customer"), model.SelectedNode);

        // When the selected node disappears before refresh, selection falls back to the refreshed folder.
        var order = refreshedTables.Children.Single(child => child.Text == "dbo.Order");
        model.SelectedNode = order;
        tables.Remove("dbo.Order");

        await model.RefreshNodeAsync(refreshedTables);
        Assert.Same(refreshedTables, model.SelectedNode);
        Assert.Equal(["dbo.Customer", "dbo.Invoice"], refreshedTables.Children.Select(child => child.Text));
    }

    [Fact]
    public async Task OE002_1_RefreshDuringDelayedFirstLoad_DiscardsOldLoadAndOnlySuccessfulEmptyLoadRemovesArrow()
    {
        var loader = new ControlledServerConnection(new ServerFacts("srv01", "16.0.4135", "sa"));
        var model = new ObjectExplorerModel();
        var (root, _) = model.ConnectServer(loader);
        var databases = root.Children[0];

        // Start delayed first load.
        var firstLoad = model.ExpandNodeAsync(databases);
        var oldRequest = Assert.Single(loader.Requests);
        oldRequest.Emit(new ObjectExplorerNodeDescriptor("Database:StaleEarly", "StaleEarly", ObjectExplorerNodeKind.Database));

        // Refresh supersedes the delayed first load.
        var refreshLoad = model.RefreshNodeAsync(databases);
        Assert.Equal(2, loader.Requests.Count);
        var newRequest = loader.Requests[1];
        Assert.True(oldRequest.CancellationToken.IsCancellationRequested);
        Assert.Empty(databases.Children);
        Assert.True(databases.IsLoading);
        Assert.True(databases.ShowExpander);
        Assert.Equal(1, model.ActiveLoadCount);

        // Deliver late children and completion from the old load after Refresh.
        oldRequest.Emit(new ObjectExplorerNodeDescriptor("Database:StaleLate", "StaleLate", ObjectExplorerNodeKind.Database));
        oldRequest.Complete();
        await firstLoad;

        Assert.Empty(databases.Children);
        Assert.True(databases.IsLoading);
        Assert.True(databases.ShowExpander);
        Assert.Equal(1, model.ActiveLoadCount);

        // Now deliver the refreshed children and completion.
        newRequest.Emit(new ObjectExplorerNodeDescriptor("Database:Fresh", "Fresh", ObjectExplorerNodeKind.Database));
        newRequest.Complete();
        await refreshLoad;

        Assert.Equal(["Fresh"], databases.Children.Select(child => child.Text));
        Assert.True(databases.HasCompletedLoad);
        Assert.True(databases.ShowExpander);
        Assert.False(model.CanStop);

        // Now verify only a successful empty current load removes the expand arrow.
        var security = root.Children[1];
        Assert.True(security.ShowExpander);
        var emptyFirst = model.ExpandNodeAsync(security);
        var emptyOld = loader.Requests[^1];
        var emptyRefresh = model.RefreshNodeAsync(security);
        var emptyNew = loader.Requests[^1];

        // Old empty completion must NOT remove the arrow.
        emptyOld.Complete();
        await emptyFirst;
        Assert.True(security.ShowExpander);
        Assert.True(security.IsLoading);
        Assert.False(security.HasCompletedLoad);

        // Current load succeeds with zero children: arrow disappears and node collapses.
        emptyNew.Complete();
        await emptyRefresh;
        Assert.Empty(security.Children);
        Assert.True(security.HasCompletedLoad);
        Assert.False(security.ShowExpander);
        Assert.False(security.IsExpanded);
        Assert.False(model.CanStop);
    }

    [Fact]
    public async Task OE001_FailedFirstAttemptRetainsExpanderAndDiscardsStaleErrors()
    {
        var loader = new ControlledServerConnection(new ServerFacts("srv01", "16.0.4135", "sa"));
        var model = new ObjectExplorerModel();
        var failures = new List<(ObjectExplorerNode Node, Exception Error)>();
        model.LoadFailed += (node, error) => failures.Add((node, error));

        var (root, _) = model.ConnectServer(loader);
        var databases = root.Children[0];

        // Failed first attempt keeps the expander arrow so the user can retry.
        var failedLoad = model.ExpandNodeAsync(databases);
        loader.Requests[0].Fail(new InvalidOperationException("Temporary network drop"));
        await failedLoad;

        Assert.Single(failures);
        Assert.Same(databases, failures[0].Node);
        Assert.False(databases.HasCompletedLoad);
        Assert.False(databases.IsExpanded);
        Assert.True(databases.ShowExpander);
        Assert.False(model.CanStop);

        // Stopped load that later faults must NOT raise LoadFailed.
        var stoppedLoad = model.ExpandNodeAsync(databases);
        var stoppedRequest = loader.Requests[1];
        model.Stop(databases);
        stoppedRequest.Fail(new InvalidOperationException("Late failure after stop"));
        await stoppedLoad;

        Assert.Single(failures);
        Assert.True(databases.ShowExpander);
        Assert.False(model.CanStop);
    }

    [Fact]
    public async Task OE001_ConcurrentLoadsAndOverflowCapAndDisconnectCleanup()
    {
        var loader = new ControlledServerConnection(new ServerFacts("srv01", "16.0.4135", "sa"));
        var model = new ObjectExplorerModel { MaxChildrenPerFolder = 2 };
        var (root, _) = model.ConnectServer(loader);
        var databases = root.Children[0];
        var security = root.Children[1];

        var dbLoad = model.ExpandNodeAsync(databases);
        var secLoad = model.ExpandNodeAsync(security);
        Assert.Equal(2, model.ActiveLoadCount);
        Assert.True(model.CanStop);

        // Overflow cap shows first N items plus the non-expandable sentinel and cancels the stream.
        var dbRequest = loader.Requests[0];
        dbRequest.Emit(new ObjectExplorerNodeDescriptor("Database:One", "One", ObjectExplorerNodeKind.Database));
        dbRequest.Emit(new ObjectExplorerNodeDescriptor("Database:Two", "Two", ObjectExplorerNodeKind.Database));
        dbRequest.Emit(new ObjectExplorerNodeDescriptor("Database:Three", "Three", ObjectExplorerNodeKind.Database));
        Assert.True(dbRequest.CancellationToken.IsCancellationRequested);
        dbRequest.Cancel();
        await dbLoad;

        Assert.Equal(["One", "Two", ObjectExplorerModel.DefaultMoreItemsText],
            databases.Children.Select(child => child.Text));
        Assert.False(databases.Children[2].ShowExpander);
        Assert.True(databases.HasCompletedLoad);
        Assert.Equal(1, model.ActiveLoadCount);

        // Disconnecting cancels remaining loads on the server root and drops ActiveLoadCount to 0.
        model.SelectedNode = security;
        model.DisconnectSelected();
        Assert.True(loader.Requests[1].CancellationToken.IsCancellationRequested);
        Assert.Equal(0, model.ActiveLoadCount);
        Assert.False(model.CanStop);
        loader.Requests[1].Complete();
        await secLoad;
    }

    [Theory]
    [InlineData("13.0.6300.2", true)]
    [InlineData("12.0.2000.8", true)]
    [InlineData("11.0.2100.60", true)]
    [InlineData("14.0.3465.1", false)]
    [InlineData("15.0.4382.1", false)]
    [InlineData("16.0.4135.4", false)]
    [InlineData("17.0.1000.0", false)]
    [InlineData("", false)]
    [InlineData("unknown", false)]
    public void OE002_13_ServerFactsChecksMinimumSupportedEngineVersion(string productVersion, bool expectedBelowMinimum)
    {
        var facts = new ServerFacts("srv01", productVersion, "sa");
        Assert.Equal(expectedBelowMinimum, facts.IsBelowMinimumSupportedVersion);
    }

    [Fact]
    public async Task OE002_13_ConnectingTo13xEngineFlagsUnsupportedVersionWithoutAdaptingTreeAndUpdatesOnDisconnectAndRefresh()
    {
        var model = new ObjectExplorerModel();
        var notifications = new List<string?>();
        model.PropertyChanged += (_, args) => notifications.Add(args.PropertyName);

        Assert.False(model.HasUnsupportedEngineVersion);

        var supported = new StubServerConnection(new ServerFacts("srv14", "14.0.3465.1", "sa"));
        model.ConnectServer(supported);
        Assert.False(model.HasUnsupportedEngineVersion);

        var legacy = new StubServerConnection(new ServerFacts("srv13", "13.0.6300.2", "sa"));
        var (legacyRoot, added) = model.ConnectServer(legacy);
        Assert.True(added);
        Assert.True(legacyRoot.IsBelowMinimumSupportedVersion);
        Assert.True(model.HasUnsupportedEngineVersion);
        Assert.Contains(nameof(ObjectExplorerModel.HasUnsupportedEngineVersion), notifications);
        Assert.Equal(["Databases", "Security", "Server Objects", "Management", "XEvent Profiler"],
            legacyRoot.Children.Select(child => child.Text));

        // Refreshing server facts to a supported version clears the flag.
        notifications.Clear();
        legacy.NextFacts = new ServerFacts("srv13", "14.0.1000.169", "sa");
        await model.RefreshNodeAsync(legacyRoot);
        Assert.False(legacyRoot.IsBelowMinimumSupportedVersion);
        Assert.False(model.HasUnsupportedEngineVersion);
        Assert.Contains(nameof(ObjectExplorerModel.HasUnsupportedEngineVersion), notifications);

        // Refreshing back to 13.x re-enables the flag, and disconnecting clears it.
        legacy.NextFacts = new ServerFacts("srv13", "13.0.5026.0", "sa");
        await model.RefreshNodeAsync(legacyRoot);
        Assert.True(model.HasUnsupportedEngineVersion);

        model.SelectedNode = legacyRoot;
        model.DisconnectSelected();
        Assert.False(model.HasUnsupportedEngineVersion);
    }

    [Fact]
    public async Task OE001_12_HideSystemObjects_OmitsSystemFoldersOnNewlyConnectedServer()
    {
        var model = new ObjectExplorerModel { HideSystemObjects = true };
        var connection = new SystemObjectsCatalogConnection(new ServerFacts("srv01", "16.0.4135.4", "sa"));
        var (root, added) = model.ConnectServer(connection);

        Assert.True(added);
        Assert.True(root.HideSystemObjects);

        var databases = root.Children.Single(child => child.FolderKind == ObjectExplorerFolderKind.Databases);
        await model.ExpandNodeAsync(databases);
        Assert.DoesNotContain(databases.Children, child => child.FolderKind == ObjectExplorerFolderKind.SystemDatabases);
        Assert.Contains(databases.Children, child => child.FolderKind == ObjectExplorerFolderKind.DatabaseSnapshots);
        var sales = Assert.Single(databases.Children, child => child.DatabaseName == "Sales");

        await model.ExpandNodeAsync(sales);
        var tables = sales.Children.Single(child => child.FolderKind == ObjectExplorerFolderKind.Tables);
        await model.ExpandNodeAsync(tables);
        Assert.DoesNotContain(tables.Children, child => child.FolderKind == ObjectExplorerFolderKind.SystemTables);
        Assert.Contains(tables.Children, child => child.FolderKind == ObjectExplorerFolderKind.FileTables);
        Assert.Contains(tables.Children, child => child.Text == "dbo.Orders");

        var views = sales.Children.Single(child => child.FolderKind == ObjectExplorerFolderKind.Views);
        await model.ExpandNodeAsync(views);
        Assert.DoesNotContain(views.Children, child => child.FolderKind == ObjectExplorerFolderKind.SystemViews);
        Assert.Contains(views.Children, child => child.Text == "dbo.ActiveOrders");

        var programmability = sales.Children.Single(child => child.FolderKind == ObjectExplorerFolderKind.Programmability);
        await model.ExpandNodeAsync(programmability);
        var storedProcs = programmability.Children.Single(child => child.FolderKind == ObjectExplorerFolderKind.StoredProcedures);
        await model.ExpandNodeAsync(storedProcs);
        Assert.DoesNotContain(storedProcs.Children, child => child.FolderKind == ObjectExplorerFolderKind.SystemStoredProcedures);
        Assert.Contains(storedProcs.Children, child => child.Text == "dbo.GetOrders");

        var functions = programmability.Children.Single(child => child.FolderKind == ObjectExplorerFolderKind.Functions);
        await model.ExpandNodeAsync(functions);
        Assert.Contains(functions.Children, child => child.FolderKind == ObjectExplorerFolderKind.SystemFunctions);
    }

    [Fact]
    public async Task OE001_12_HideSystemObjects_ExistingServerKeepsSettingUntilRootRefresh()
    {
        var model = new ObjectExplorerModel();
        var conn1 = new SystemObjectsCatalogConnection(new ServerFacts("srv01", "16.0.4135.4", "sa"));
        var (root1, _) = model.ConnectServer(conn1);
        Assert.False(root1.HideSystemObjects);

        var databases1 = root1.Children.Single(child => child.FolderKind == ObjectExplorerFolderKind.Databases);
        await model.ExpandNodeAsync(databases1);
        Assert.Contains(databases1.Children, child => child.FolderKind == ObjectExplorerFolderKind.SystemDatabases);

        var sales1 = Assert.Single(databases1.Children, child => child.DatabaseName == "Sales");
        await model.ExpandNodeAsync(sales1);
        var tables1 = sales1.Children.Single(child => child.FolderKind == ObjectExplorerFolderKind.Tables);
        await model.ExpandNodeAsync(tables1);
        Assert.Contains(tables1.Children, child => child.FolderKind == ObjectExplorerFolderKind.SystemTables);

        // Toggle setting: new connections hide system objects, existing root keeps them until root refresh.
        model.HideSystemObjects = true;

        var conn2 = new SystemObjectsCatalogConnection(new ServerFacts("srv02", "16.0.4135.4", "sa"));
        var (root2, _) = model.ConnectServer(conn2);
        Assert.True(root2.HideSystemObjects);
        var databases2 = root2.Children.Single(child => child.FolderKind == ObjectExplorerFolderKind.Databases);
        await model.ExpandNodeAsync(databases2);
        Assert.DoesNotContain(databases2.Children, child => child.FolderKind == ObjectExplorerFolderKind.SystemDatabases);

        Assert.False(root1.HideSystemObjects);
        Assert.Contains(databases1.Children, child => child.FolderKind == ObjectExplorerFolderKind.SystemDatabases);

        // Refreshing srv01 root applies the updated setting without collapsing expanded user branches.
        await model.RefreshNodeAsync(root1);
        Assert.True(root1.HideSystemObjects);
        Assert.True(databases1.IsExpanded);
        Assert.DoesNotContain(databases1.Children, child => child.FolderKind == ObjectExplorerFolderKind.SystemDatabases);
        var refreshedSales = Assert.Single(databases1.Children, child => child.DatabaseName == "Sales");
        Assert.True(refreshedSales.IsExpanded);
        var refreshedTables = refreshedSales.Children.Single(child => child.FolderKind == ObjectExplorerFolderKind.Tables);
        Assert.True(refreshedTables.IsExpanded);
        Assert.DoesNotContain(refreshedTables.Children, child => child.FolderKind == ObjectExplorerFolderKind.SystemTables);
        Assert.Contains(refreshedTables.Children, child => child.Text == "dbo.Orders");

        // Turning the setting back off and refreshing root restores system folders.
        model.HideSystemObjects = false;
        await model.RefreshNodeAsync(root1);
        Assert.False(root1.HideSystemObjects);
        Assert.Contains(databases1.Children, child => child.FolderKind == ObjectExplorerFolderKind.SystemDatabases);
        var restoredSales = Assert.Single(databases1.Children, child => child.DatabaseName == "Sales");
        var restoredTables = restoredSales.Children.Single(child => child.FolderKind == ObjectExplorerFolderKind.Tables);
        Assert.Contains(restoredTables.Children, child => child.FolderKind == ObjectExplorerFolderKind.SystemTables);
    }

    private sealed class SystemObjectsCatalogConnection(ServerFacts facts) : IObjectExplorerConnection
    {
        private static readonly DatabaseCatalogEntry[] Databases =
        [
            new("master", 1, "ONLINE", false, "MULTI_USER"),
            new("Sales", 5, "ONLINE", false, "MULTI_USER")
        ];

        private static readonly TableCatalogEntry[] Tables =
        [
            new("dbo", "Orders", 101, IsMsShipped: false, IsFileTable: false, IsExternal: false, IsNode: false, IsEdge: false),
            new("dbo", "spt_monitor", 102, IsMsShipped: true, IsFileTable: false, IsExternal: false, IsNode: false, IsEdge: false)
        ];

        private static readonly ViewCatalogEntry[] Views =
        [
            new("dbo", "ActiveOrders", 201, IsMsShipped: false),
            new("sys", "tables", 202, IsMsShipped: true)
        ];

        private static readonly StoredProcedureCatalogEntry[] Procedures =
        [
            new("dbo", "GetOrders", 301, IsMsShipped: false),
            new("sys", "sp_who", 302, IsMsShipped: true)
        ];

        public ConnectionProfile Profile { get; } = new(facts.Server, facts.Login);
        public ServerFacts Facts { get; } = facts;

        public Task<ServerFacts> RefreshFactsAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(Facts);

        public Task LoadChildrenAsync(
            ObjectExplorerNode node,
            Action<ObjectExplorerNodeDescriptor> onChild,
            CancellationToken cancellationToken = default)
        {
            var db = node.DatabaseName ?? string.Empty;
            IReadOnlyList<ObjectExplorerNodeDescriptor> children = node.FolderKind switch
            {
                ObjectExplorerFolderKind.Databases => ObjectExplorerDatabases.CreateDatabasesFolderChildren(Databases),
                ObjectExplorerFolderKind.SystemDatabases => ObjectExplorerDatabases.CreateSystemDatabaseNodes(Databases),
                ObjectExplorerFolderKind.DatabaseSnapshots => ObjectExplorerDatabases.CreateSnapshotNodes(Databases),
                ObjectExplorerFolderKind.Database when !string.IsNullOrEmpty(db) =>
                    ObjectExplorerDatabases.CreateDatabaseChildFolders(db),
                ObjectExplorerFolderKind.Tables when !string.IsNullOrEmpty(db) =>
                    ObjectExplorerTablesAndViews.CreateTablesFolderChildren(db, Tables),
                ObjectExplorerFolderKind.Views when !string.IsNullOrEmpty(db) =>
                    ObjectExplorerTablesAndViews.CreateViewsFolderChildren(db, Views),
                ObjectExplorerFolderKind.Programmability when !string.IsNullOrEmpty(db) =>
                    ObjectExplorerProgrammability.CreateProgrammabilityChildFolders(db),
                ObjectExplorerFolderKind.StoredProcedures when !string.IsNullOrEmpty(db) =>
                    ObjectExplorerProgrammability.CreateStoredProceduresFolderChildren(db, Procedures),
                ObjectExplorerFolderKind.Functions when !string.IsNullOrEmpty(db) =>
                    ObjectExplorerProgrammability.CreateFunctionsChildFolders(db),
                _ => []
            };

            foreach (var child in children)
                onChild(child);

            return Task.CompletedTask;
        }

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }

    private sealed class StubServerConnection(ServerFacts facts) : IObjectExplorerConnection
    {
        public ConnectionProfile Profile { get; } = new(facts.Server, facts.Login);
        public ServerFacts Facts { get; private set; } = facts;
        public ServerFacts? NextFacts { get; set; }

        public Task<ServerFacts> RefreshFactsAsync(CancellationToken cancellationToken = default)
        {
            if (NextFacts != null)
                Facts = NextFacts;
            return Task.FromResult(Facts);
        }

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }

    private sealed class ControlledLoadRequest(
        ObjectExplorerNode node,
        Action<ObjectExplorerNodeDescriptor> onChild,
        CancellationToken cancellationToken)
    {
        private readonly TaskCompletionSource _completion = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public ObjectExplorerNode Node => node;
        public CancellationToken CancellationToken => cancellationToken;
        public Task Task => _completion.Task;

        public void Emit(ObjectExplorerNodeDescriptor descriptor) => onChild(descriptor);
        public void Complete() => _completion.TrySetResult();
        public void Cancel() => _completion.TrySetCanceled(cancellationToken);
        public void Fail(Exception error) => _completion.TrySetException(error);
    }

    private sealed class ControlledServerConnection(ServerFacts facts) : IObjectExplorerConnection
    {
        public ConnectionProfile Profile { get; } = new(facts.Server, facts.Login);
        public ServerFacts Facts { get; } = facts;
        public List<ControlledLoadRequest> Requests { get; } = [];

        public Task<ServerFacts> RefreshFactsAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(Facts);

        public Task LoadChildrenAsync(
            ObjectExplorerNode node,
            Action<ObjectExplorerNodeDescriptor> onChild,
            CancellationToken cancellationToken = default)
        {
            var request = new ControlledLoadRequest(node, onChild, cancellationToken);
            Requests.Add(request);
            return request.Task;
        }

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }

    private sealed class DynamicTablesConnection(
        ServerFacts facts,
        List<string> tables,
        bool includeArchive = false) : IObjectExplorerConnection
    {
        public ConnectionProfile Profile { get; } = new(facts.Server, facts.Login);
        public ServerFacts Facts { get; } = facts;

        public Task<ServerFacts> RefreshFactsAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(Facts);

        public Task LoadChildrenAsync(
            ObjectExplorerNode node,
            Action<ObjectExplorerNodeDescriptor> onChild,
            CancellationToken cancellationToken = default)
        {
            if (node.FolderKind == ObjectExplorerFolderKind.Databases)
            {
                onChild(new ObjectExplorerNodeDescriptor(
                    Key: "Database:Sales",
                    Text: "Sales",
                    Kind: ObjectExplorerNodeKind.Database,
                    FolderKind: ObjectExplorerFolderKind.Database,
                    DatabaseName: "Sales",
                    StaticChildren:
                    [
                        new ObjectExplorerNodeDescriptor(
                            Key: "Folder:Tables",
                            Text: "Tables",
                            Kind: ObjectExplorerNodeKind.Folder,
                            FolderKind: ObjectExplorerFolderKind.Tables,
                            HasLazyChildren: true,
                            SupportsFiltering: true,
                            DatabaseName: "Sales")
                    ]));
                if (includeArchive)
                {
                    onChild(new ObjectExplorerNodeDescriptor(
                        Key: "Database:Archive",
                        Text: "Archive",
                        Kind: ObjectExplorerNodeKind.Database,
                        FolderKind: ObjectExplorerFolderKind.Database,
                        DatabaseName: "Archive",
                        StaticChildren:
                        [
                            new ObjectExplorerNodeDescriptor(
                                Key: "Folder:Tables",
                                Text: "Tables",
                                Kind: ObjectExplorerNodeKind.Folder,
                                FolderKind: ObjectExplorerFolderKind.Tables,
                                HasLazyChildren: true,
                                SupportsFiltering: true,
                                DatabaseName: "Archive")
                        ]));
                }
            }
            else if (node.FolderKind == ObjectExplorerFolderKind.Tables)
            {
                foreach (var table in tables)
                {
                    onChild(new ObjectExplorerNodeDescriptor(
                        Key: $"Table:{table}",
                        Text: table,
                        Kind: ObjectExplorerNodeKind.Table,
                        DatabaseName: node.DatabaseName));
                }
            }

            return Task.CompletedTask;
        }

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
