using Tsdm.Core;
using Xunit;

namespace Tsdm.Core.Tests;

public class ObjectExplorerRenameTests
{
    [Fact]
    public void OE004_11_RenameSqlBuildsExpectedStatementsAndEscapesIdentifiers()
    {
        var table = new ObjectExplorerRenameTarget(ObjectExplorerRenameKind.Table, "Orders", "Sales", "dbo");
        Assert.Equal("Sales", ObjectExplorerRenameSql.ResolveExecutionDatabase(table));
        Assert.Equal(
            "EXEC sys.sp_rename N'[dbo].[Orders]', N'OrdersArchive', N'OBJECT';",
            ObjectExplorerRenameSql.BuildRenameStatement(table, "OrdersArchive"));

        var column = new ObjectExplorerRenameTarget(
            ObjectExplorerRenameKind.Column,
            "Col]Name",
            "Sales",
            "sales",
            ParentTableSchema: "sales",
            ParentTableName: "Order's");
        Assert.Equal("Sales", ObjectExplorerRenameSql.ResolveExecutionDatabase(column));
        Assert.Equal(
            "EXEC sys.sp_rename N'[sales].[Order''s].[Col]]Name]', N'New''Col[1]', N'COLUMN';",
            ObjectExplorerRenameSql.BuildRenameStatement(column, "New'Col[1]"));

        var index = new ObjectExplorerRenameTarget(
            ObjectExplorerRenameKind.Index,
            "IX_Orders",
            "Sales",
            "dbo",
            ParentTableSchema: "dbo",
            ParentTableName: "Orders");
        Assert.Equal(
            "EXEC sys.sp_rename N'[dbo].[Orders].[IX_Orders]', N'IX_Orders_V2', N'INDEX';",
            ObjectExplorerRenameSql.BuildRenameStatement(index, "IX_Orders_V2"));

        var constraint = new ObjectExplorerRenameTarget(
            ObjectExplorerRenameKind.KeyOrConstraint,
            "PK_Orders",
            "Sales",
            "dbo",
            ParentTableSchema: "dbo",
            ParentTableName: "Orders");
        Assert.Equal(
            "EXEC sys.sp_rename N'[dbo].[PK_Orders]', N'PK_Orders_New', N'OBJECT';",
            ObjectExplorerRenameSql.BuildRenameStatement(constraint, "PK_Orders_New"));

        var database = new ObjectExplorerRenameTarget(ObjectExplorerRenameKind.Database, "Sales]1", "Sales]1");
        Assert.Equal("master", ObjectExplorerRenameSql.ResolveExecutionDatabase(database));
        Assert.Equal(
            "ALTER DATABASE [Sales]]1] MODIFY NAME = [Sales]]2];",
            ObjectExplorerRenameSql.BuildRenameStatement(database, "Sales]2"));

        var login = new ObjectExplorerRenameTarget(ObjectExplorerRenameKind.Login, "app_login");
        Assert.Equal("master", ObjectExplorerRenameSql.ResolveExecutionDatabase(login));
        Assert.Equal(
            "ALTER LOGIN [app_login] WITH NAME = [app_login_v2];",
            ObjectExplorerRenameSql.BuildRenameStatement(login, "app_login_v2"));

        var serverRole = new ObjectExplorerRenameTarget(ObjectExplorerRenameKind.ServerRole, "ops_role");
        Assert.Equal("master", ObjectExplorerRenameSql.ResolveExecutionDatabase(serverRole));
        Assert.Equal(
            "ALTER SERVER ROLE [ops_role] WITH NAME = [ops_role_v2];",
            ObjectExplorerRenameSql.BuildRenameStatement(serverRole, "ops_role_v2"));

        var user = new ObjectExplorerRenameTarget(ObjectExplorerRenameKind.User, "app_user", "Sales");
        Assert.Equal("Sales", ObjectExplorerRenameSql.ResolveExecutionDatabase(user));
        Assert.Equal(
            "ALTER USER [app_user] WITH NAME = [app_user_v2];",
            ObjectExplorerRenameSql.BuildRenameStatement(user, "app_user_v2"));
    }

    [Fact]
    public void OE004_11_ConfirmationOptionPromptsForKeyboardAndSlowClickNotContextMenu()
    {
        Assert.True(ObjectExplorerRenameModel.ShouldPromptForConfirmation(true, ObjectExplorerRenameTrigger.Keyboard));
        Assert.True(ObjectExplorerRenameModel.ShouldPromptForConfirmation(true, ObjectExplorerRenameTrigger.SlowDoubleClick));
        Assert.False(ObjectExplorerRenameModel.ShouldPromptForConfirmation(true, ObjectExplorerRenameTrigger.ContextMenu));

        Assert.False(ObjectExplorerRenameModel.ShouldPromptForConfirmation(false, ObjectExplorerRenameTrigger.Keyboard));
        Assert.False(ObjectExplorerRenameModel.ShouldPromptForConfirmation(false, ObjectExplorerRenameTrigger.SlowDoubleClick));
        Assert.False(ObjectExplorerRenameModel.ShouldPromptForConfirmation(false, ObjectExplorerRenameTrigger.ContextMenu));
    }

    [Fact]
    public void OE004_11_EmptyOrUnchangedNameCancelsSilentlyWhileCaseChangeIsAllowed()
    {
        var target = new ObjectExplorerRenameTarget(ObjectExplorerRenameKind.Table, "Orders", "Sales", "dbo");

        Assert.False(ObjectExplorerRenameModel.IsEffectiveRename(target, null));
        Assert.False(ObjectExplorerRenameModel.IsEffectiveRename(target, ""));
        Assert.False(ObjectExplorerRenameModel.IsEffectiveRename(target, "   "));
        Assert.False(ObjectExplorerRenameModel.IsEffectiveRename(target, "Orders"));
        Assert.True(ObjectExplorerRenameModel.IsEffectiveRename(target, "orders"));
        Assert.True(ObjectExplorerRenameModel.IsEffectiveRename(target, "OrdersArchive"));
    }

    [Fact]
    public async Task OE004_11_CanRenameMatchesContextMenuEligibilityAndPrefixSuffixRules()
    {
        var session = new RenameFakeSession();
        var model = new ObjectExplorerModel();
        var (root, _) = model.ConnectServer(session);
        var databases = root.Children.Single(c => c.FolderKind == ObjectExplorerFolderKind.Databases);
        await model.ExpandNodeAsync(databases);

        var sysDbs = databases.Children.Single(c => c.FolderKind == ObjectExplorerFolderKind.SystemDatabases);
        await model.ExpandNodeAsync(sysDbs);
        var master = sysDbs.Children.Single(c => c.DatabaseName == "master");
        var sales = databases.Children.Single(c => c.DatabaseName == "Sales");
        var readOnlyDb = databases.Children.Single(c => c.DatabaseName == "Archive");

        await model.ExpandNodeAsync(sales);
        var tables = sales.Children.Single(c => c.FolderKind == ObjectExplorerFolderKind.Tables);
        await model.ExpandNodeAsync(tables);
        var orders = tables.Children.Single(c => c.ObjectName == "Orders");
        var sysTables = tables.Children.Single(c => c.FolderKind == ObjectExplorerFolderKind.SystemTables);
        await model.ExpandNodeAsync(sysTables);
        var sysTable = Assert.Single(sysTables.Children);

        await model.ExpandNodeAsync(orders);
        var columns = orders.Children.Single(c => c.FolderKind == ObjectExplorerFolderKind.Columns);
        await model.ExpandNodeAsync(columns);
        var idColumn = Assert.Single(columns.Children);
        var keys = orders.Children.Single(c => c.FolderKind == ObjectExplorerFolderKind.Keys);
        await model.ExpandNodeAsync(keys);
        var pk = Assert.Single(keys.Children);
        var indexes = orders.Children.Single(c => c.FolderKind == ObjectExplorerFolderKind.Indexes);
        await model.ExpandNodeAsync(indexes);
        var idx = Assert.Single(indexes.Children);
        var triggers = orders.Children.Single(c => c.FolderKind == ObjectExplorerFolderKind.Triggers);
        await model.ExpandNodeAsync(triggers);
        var trigger = Assert.Single(triggers.Children);

        var views = sales.Children.Single(c => c.FolderKind == ObjectExplorerFolderKind.Views);
        await model.ExpandNodeAsync(views);
        var view = views.Children.Single(c => c.FolderKind == ObjectExplorerFolderKind.View);
        await model.ExpandNodeAsync(view);
        var viewColumns = view.Children.Single(c => c.FolderKind == ObjectExplorerFolderKind.Columns);
        await model.ExpandNodeAsync(viewColumns);
        var viewColumn = Assert.Single(viewColumns.Children);

        var security = root.Children.Single(c => c.FolderKind == ObjectExplorerFolderKind.Security);
        await model.ExpandNodeAsync(security);
        var logins = security.Children.Single(c => c.FolderKind == ObjectExplorerFolderKind.Logins);
        await model.ExpandNodeAsync(logins);
        var login = Assert.Single(logins.Children);
        var serverRoles = security.Children.Single(c => c.FolderKind == ObjectExplorerFolderKind.ServerRoles);
        await model.ExpandNodeAsync(serverRoles);
        var fixedRole = serverRoles.Children.Single(c => c.ObjectName == "sysadmin");
        var customRole = serverRoles.Children.Single(c => c.ObjectName == "ops_role");

        // Eligible nodes
        Assert.True(ObjectExplorerRenameModel.CanRename(sales));
        Assert.True(ObjectExplorerRenameModel.CanRename(readOnlyDb));
        Assert.True(ObjectExplorerRenameModel.CanRename(orders));
        Assert.True(ObjectExplorerRenameModel.CanRename(view));
        Assert.True(ObjectExplorerRenameModel.CanRename(idColumn));
        Assert.True(ObjectExplorerRenameModel.CanRename(pk));
        Assert.True(ObjectExplorerRenameModel.CanRename(idx));
        Assert.True(ObjectExplorerRenameModel.CanRename(login));
        Assert.True(ObjectExplorerRenameModel.CanRename(customRole));

        // Ineligible nodes
        Assert.False(ObjectExplorerRenameModel.CanRename(root));
        Assert.False(ObjectExplorerRenameModel.CanRename(databases));
        Assert.False(ObjectExplorerRenameModel.CanRename(master));
        Assert.False(ObjectExplorerRenameModel.CanRename(tables));
        Assert.False(ObjectExplorerRenameModel.CanRename(sysTable));
        Assert.False(ObjectExplorerRenameModel.CanRename(trigger));
        Assert.False(ObjectExplorerRenameModel.CanRename(viewColumn));
        Assert.False(ObjectExplorerRenameModel.CanRename(fixedRole));

        // Non-editable prefixes and suffixes
        var tableTarget = ObjectExplorerRenameModel.TryFromNode(orders)!;
        Assert.Equal("Orders", tableTarget.CurrentName);
        Assert.Equal("dbo.", tableTarget.GetNonEditablePrefix(orders));
        Assert.Null(tableTarget.GetNonEditableSuffix(orders));

        var colTarget = ObjectExplorerRenameModel.TryFromNode(idColumn)!;
        Assert.Equal("OrderId", colTarget.CurrentName);
        Assert.Null(colTarget.GetNonEditablePrefix(idColumn));
        Assert.Equal(" (PK, int, not null)", colTarget.GetNonEditableSuffix(idColumn));

        var keyTarget = ObjectExplorerRenameModel.TryFromNode(pk)!;
        Assert.Equal("PK_Orders", keyTarget.CurrentName);
        Assert.Equal("Orders", keyTarget.ParentTableName);

        var idxTarget = ObjectExplorerRenameModel.TryFromNode(idx)!;
        Assert.Equal("IX_Orders_Date", idxTarget.CurrentName);
        Assert.Equal(" (Non-Unique, Non-Clustered)", idxTarget.GetNonEditableSuffix(idx));

        var dbTarget = ObjectExplorerRenameModel.TryFromNode(readOnlyDb)!;
        Assert.Equal("Archive", dbTarget.CurrentName);
        Assert.Equal(" (Read-Only)", dbTarget.GetNonEditableSuffix(readOnlyDb));
    }

    [Fact]
    public async Task OE004_11_ModelRenameUpdatesDisplayAndRefreshesParentOnSuccessAndPreservesOldNameOnError()
    {
        var session = new RenameFakeSession();
        var model = new ObjectExplorerModel();
        var (root, _) = model.ConnectServer(session);
        var databases = root.Children.Single(c => c.FolderKind == ObjectExplorerFolderKind.Databases);
        await model.ExpandNodeAsync(databases);
        var sales = databases.Children.Single(c => c.DatabaseName == "Sales");
        await model.ExpandNodeAsync(sales);
        var tables = sales.Children.Single(c => c.FolderKind == ObjectExplorerFolderKind.Tables);
        await model.ExpandNodeAsync(tables);
        var orders = tables.Children.Single(c => c.ObjectName == "Orders");
        model.SelectedNode = orders;

        // Empty or unchanged cancels silently without calling the server.
        var ct = TestContext.Current.CancellationToken;
        Assert.False(await model.RenameNodeAsync(orders, "", ct));
        Assert.False(await model.RenameNodeAsync(orders, "Orders", ct));
        Assert.Empty(session.ExecutedRenames);

        // Server error preserves the old name and does not refresh.
        session.NextError = new InvalidOperationException("There is already an object named 'Customers' in the database.");
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => model.RenameNodeAsync(orders, "Customers", ct));
        Assert.Contains("Customers", ex.Message, StringComparison.Ordinal);
        Assert.Equal("dbo.Orders", orders.Text);
        Assert.Equal("Orders", orders.ObjectName);

        // Successful rename runs sp_rename, refreshes the parent folder, sorts, and keeps the renamed node selected.
        session.NextError = null;
        Assert.True(await model.RenameNodeAsync(orders, "A_Orders", ct));
        var call = Assert.Single(session.ExecutedRenames);
        Assert.Equal(ObjectExplorerRenameKind.Table, call.Target.Kind);
        Assert.Equal("Orders", call.Target.CurrentName);
        Assert.Equal("A_Orders", call.NewName);

        Assert.NotNull(model.SelectedNode);
        Assert.Equal("dbo.A_Orders", model.SelectedNode!.Text);
        Assert.Equal("A_Orders", model.SelectedNode.ObjectName);
        Assert.Contains(tables.Children, c => c.ObjectName == "A_Orders");
        Assert.DoesNotContain(tables.Children, c => c.ObjectName == "Orders");
    }

    [Fact]
    public async Task OE004_11_GroupBySchemaRenameHidesSchemaPrefixAndRefreshesGroupedFolder()
    {
        var session = new RenameFakeSession();
        var model = new ObjectExplorerModel();
        await model.SetGroupBySchemaAsync(true);
        var (root, _) = model.ConnectServer(session);
        var databases = root.Children.Single(c => c.FolderKind == ObjectExplorerFolderKind.Databases);
        await model.ExpandNodeAsync(databases);
        var sales = databases.Children.Single(c => c.DatabaseName == "Sales");
        await model.ExpandNodeAsync(sales);
        var tables = sales.Children.Single(c => c.FolderKind == ObjectExplorerFolderKind.Tables);
        await model.ExpandNodeAsync(tables);

        var dboGroup = tables.Children.Single(c => c.FolderKind == ObjectExplorerFolderKind.SchemaGroup && c.BaseText == "dbo");
        dboGroup.IsExpanded = true;
        var orders = dboGroup.Children.Single(c => c.ObjectName == "Orders");
        model.SelectedNode = orders;

        var target = ObjectExplorerRenameModel.TryFromNode(orders)!;
        Assert.Null(target.GetNonEditablePrefix(orders));

        Assert.True(await model.RenameNodeAsync(orders, "OrdersGrouped", TestContext.Current.CancellationToken));
        Assert.Equal("OrdersGrouped", model.SelectedNode!.Text);
        Assert.Equal("OrdersGrouped", model.SelectedNode.ObjectName);
        Assert.Equal(ObjectExplorerFolderKind.SchemaGroup, model.SelectedNode.Parent?.FolderKind);
    }

    [Fact]
    public async Task OE004_11_RenamingExpandedDatabaseKeepsActiveLoadCountNonZeroUntilRestoredChildCompletes()
    {
        var session = new RenameFakeSession();
        var model = new ObjectExplorerModel();
        var (root, _) = model.ConnectServer(session);
        var databases = root.Children.Single(c => c.FolderKind == ObjectExplorerFolderKind.Databases);
        await model.ExpandNodeAsync(databases);
        var sales = databases.Children.Single(c => c.DatabaseName == "Sales");
        await model.ExpandNodeAsync(sales);
        model.SelectedNode = sales;

        var pendingRestore = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        session.DelayDatabaseChildrenLoad = pendingRestore.Task;

        var observedCounts = new List<int>();
        model.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName == nameof(ObjectExplorerModel.ActiveLoadCount))
                observedCounts.Add(model.ActiveLoadCount);
        };

        Assert.True(await model.RenameNodeAsync(sales, "SalesV2", TestContext.Current.CancellationToken));

        Assert.NotNull(model.SelectedNode);
        Assert.Equal("SalesV2", model.SelectedNode!.DatabaseName);
        Assert.Equal("SalesV2", model.SelectedNode.BaseText);
        Assert.Equal("SalesV2 (expanding...)", model.SelectedNode.Text);
        Assert.True(model.SelectedNode.IsLoading);
        Assert.Equal(1, model.ActiveLoadCount);
        Assert.DoesNotContain(0, observedCounts);

        var idle = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        model.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName == nameof(ObjectExplorerModel.ActiveLoadCount) && model.ActiveLoadCount == 0)
                idle.TrySetResult();
        };

        pendingRestore.TrySetResult();
        await idle.Task.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);

        Assert.False(model.SelectedNode.IsLoading);
        Assert.Equal("SalesV2", model.SelectedNode.Text);
        Assert.Equal(0, model.ActiveLoadCount);
    }

    private sealed class RenameFakeSession : IObjectExplorerConnection
    {
        private readonly List<string> _databases = ["Sales", "Archive"];
        private readonly List<(string Schema, string Name, int ObjectId)> _tables =
        [
            ("dbo", "Customers", 10),
            ("dbo", "Orders", 11)
        ];

        public ConnectionProfile Profile { get; } = new("srv", "sa");
        public ServerFacts Facts { get; } = new("srv", "16.0.1000.6", "sa");
        public Exception? NextError { get; set; }
        public Task? DelayDatabaseChildrenLoad { get; set; }
        public List<(ObjectExplorerRenameTarget Target, string NewName)> ExecutedRenames { get; } = [];

        public Task<ServerFacts> RefreshFactsAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(Facts);

        public Task RenameObjectAsync(
            ObjectExplorerRenameTarget target,
            string newName,
            CancellationToken cancellationToken = default)
        {
            if (NextError != null)
                throw NextError;

            ExecutedRenames.Add((target, newName));
            if (target.Kind == ObjectExplorerRenameKind.Database)
            {
                var idx = _databases.FindIndex(d => d == target.CurrentName);
                if (idx >= 0)
                    _databases[idx] = newName;
            }
            else if (target.Kind == ObjectExplorerRenameKind.Table)
            {
                var idx = _tables.FindIndex(t => t.Schema == target.SchemaName && t.Name == target.CurrentName);
                if (idx >= 0)
                    _tables[idx] = (_tables[idx].Schema, newName, _tables[idx].ObjectId);
            }
            return Task.CompletedTask;
        }

        public async Task LoadChildrenAsync(
            ObjectExplorerNode node,
            Action<ObjectExplorerNodeDescriptor> onChild,
            CancellationToken cancellationToken = default)
        {
            switch (node.FolderKind)
            {
                case ObjectExplorerFolderKind.Databases:
                    foreach (var child in ObjectExplorerDatabases.CreateDatabasesFolderChildren(
                        _databases.Select((name, index) => new DatabaseCatalogEntry(
                            name, 5 + index, "ONLINE", index == 1, "MULTI_USER"))))
                        onChild(child);
                    break;

                case ObjectExplorerFolderKind.SystemDatabases:
                    foreach (var db in ObjectExplorerDatabases.CreateSystemDatabaseNodes(
                    [
                        new DatabaseCatalogEntry("master", 1, "ONLINE", false, "MULTI_USER")
                    ]))
                        onChild(db);
                    break;

                case ObjectExplorerFolderKind.Database:
                    if (DelayDatabaseChildrenLoad is { } delay)
                        await delay.ConfigureAwait(false);
                    foreach (var folder in ObjectExplorerDatabases.CreateDatabaseChildFolders(node.DatabaseName!))
                        onChild(folder);
                    break;

                case ObjectExplorerFolderKind.Tables:
                    foreach (var child in ObjectExplorerTablesAndViews.CreateTablesFolderChildren(
                        node.DatabaseName!,
                        _tables.Select(t => new TableCatalogEntry(t.Schema, t.Name, t.ObjectId, IsMsShipped: false))))
                        onChild(child);
                    break;

                case ObjectExplorerFolderKind.SystemTables:
                    onChild(new ObjectExplorerNodeDescriptor(
                        "Table:dbo.sysdiagrams", "dbo.sysdiagrams", ObjectExplorerNodeKind.SystemTable,
                        ObjectExplorerFolderKind.Table, DatabaseName: node.DatabaseName, SchemaName: "dbo", ObjectName: "sysdiagrams"));
                    break;

                case ObjectExplorerFolderKind.Table:
                    foreach (var folder in ObjectExplorerTablesAndViews.CreateTableChildFolders(node.DatabaseName!, node.SchemaName!, node.ObjectName!, node.ObjectId ?? 1))
                        onChild(folder);
                    break;

                case ObjectExplorerFolderKind.Views:
                    foreach (var view in ObjectExplorerTablesAndViews.CreateViewsFolderChildren(
                        node.DatabaseName!,
                        [new ViewCatalogEntry("dbo", "vOrders", 20, IsMsShipped: false)]))
                        onChild(view);
                    break;

                case ObjectExplorerFolderKind.View:
                    foreach (var folder in ObjectExplorerTablesAndViews.CreateViewChildFolders(node.DatabaseName!, node.SchemaName!, node.ObjectName!, node.ObjectId ?? 20))
                        onChild(folder);
                    break;

                case ObjectExplorerFolderKind.Columns:
                    foreach (var col in ObjectExplorerTableChildren.CreateColumns(
                    [
                        new ColumnCatalogEntry("OrderId", 1, "int", null, 4, 10, 0, false, false, true, false, false)
                    ]))
                        onChild(col);
                    break;

                case ObjectExplorerFolderKind.Keys:
                    foreach (var key in ObjectExplorerTableChildren.CreateNamedNodes([("PK_Orders", ObjectExplorerNodeKind.PrimaryKey)]))
                        onChild(key);
                    break;

                case ObjectExplorerFolderKind.Indexes:
                    foreach (var idx in ObjectExplorerTableChildren.CreateIndexes(
                    [
                        new IndexCatalogEntry("IX_Orders_Date", 2, 2, "NONCLUSTERED", false, false, false, false)
                    ], node.DatabaseName, node.SchemaName))
                        onChild(idx);
                    break;

                case ObjectExplorerFolderKind.Triggers:
                    foreach (var tr in ObjectExplorerTableChildren.CreateTriggers(
                        [new TriggerCatalogEntry("TR_Orders_Audit", 30, false)],
                        node.DatabaseName, node.SchemaName))
                        onChild(tr);
                    break;

                case ObjectExplorerFolderKind.Security:
                    foreach (var folder in ObjectExplorerServerSecurity.CreateSecurityChildFolders())
                        onChild(folder);
                    break;

                case ObjectExplorerFolderKind.Logins:
                    foreach (var login in ObjectExplorerServerSecurity.CreateLoginNodes([new ServerLoginCatalogEntry("app_login", 10, "S")]))
                        onChild(login);
                    break;

                case ObjectExplorerFolderKind.ServerRoles:
                    foreach (var role in ObjectExplorerServerSecurity.CreateServerRoleNodes(
                    [
                        new ServerRoleCatalogEntry("sysadmin", 3, IsFixedRole: true),
                        new ServerRoleCatalogEntry("ops_role", 11, IsFixedRole: false)
                    ]))
                        onChild(role);
                    break;
            }
        }

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
