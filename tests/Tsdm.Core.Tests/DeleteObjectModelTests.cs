using Tsdm.Core;
using Xunit;

namespace Tsdm.Core.Tests;

public class DeleteObjectModelTests
{
    [Fact]
    public void DLG011_BuildDropStatements_CoversAllDocumentedObjectKinds()
    {
        var defaultOptions = new DeleteObjectOptions();

        Assert.Equal(
            [
                "EXEC msdb.dbo.sp_delete_database_backuphistory @database_name = N'Sales';",
                "DROP DATABASE [Sales];"
            ],
            DeleteObjectSql.BuildDropStatements(
                new DeleteObjectTarget("Sales", DeleteObjectKind.Database, "DeleteObjectTypeDatabase", "Database", DatabaseName: "Sales"),
                defaultOptions));

        var closeOptions = new DeleteObjectOptions { DeleteBackupHistory = false, CloseExistingConnections = true };
        Assert.Equal(
            [
                "ALTER DATABASE [Sales] SET SINGLE_USER WITH ROLLBACK IMMEDIATE;",
                "DROP DATABASE [Sales];"
            ],
            DeleteObjectSql.BuildDropStatements(
                new DeleteObjectTarget("Sales", DeleteObjectKind.Database, "DeleteObjectTypeDatabase", "Database", DatabaseName: "Sales"),
                closeOptions));

        Assert.Equal(
            ["DROP TABLE [dbo].[Customers];"],
            DeleteObjectSql.BuildDropStatements(
                new DeleteObjectTarget("Customers", DeleteObjectKind.Table, "DeleteObjectTypeTable", "Table", "dbo", "Sales", "dbo"),
                defaultOptions));

        Assert.Equal(
            ["DROP VIEW [sales].[vOrders];"],
            DeleteObjectSql.BuildDropStatements(
                new DeleteObjectTarget("vOrders", DeleteObjectKind.View, "DeleteObjectTypeView", "View", "sales", "Sales", "sales"),
                defaultOptions));

        Assert.Equal(
            ["DROP PROCEDURE [dbo].[uspGetOrders];"],
            DeleteObjectSql.BuildDropStatements(
                new DeleteObjectTarget("uspGetOrders", DeleteObjectKind.StoredProcedure, "DeleteObjectTypeStoredProcedure", "Stored Procedure", "dbo", "Sales", "dbo"),
                defaultOptions));

        Assert.Equal(
            ["DROP FUNCTION [dbo].[fnTotal];"],
            DeleteObjectSql.BuildDropStatements(
                new DeleteObjectTarget("fnTotal", DeleteObjectKind.Function, "DeleteObjectTypeFunction", "Function", "dbo", "Sales", "dbo"),
                defaultOptions));

        Assert.Equal(
            ["DROP SYNONYM [dbo].[synCust];"],
            DeleteObjectSql.BuildDropStatements(
                new DeleteObjectTarget("synCust", DeleteObjectKind.Synonym, "DeleteObjectTypeSynonym", "Synonym", "dbo", "Sales", "dbo"),
                defaultOptions));

        Assert.Equal(
            ["DROP SEQUENCE [dbo].[seqOrder];"],
            DeleteObjectSql.BuildDropStatements(
                new DeleteObjectTarget("seqOrder", DeleteObjectKind.Sequence, "DeleteObjectTypeSequence", "Sequence", "dbo", "Sales", "dbo"),
                defaultOptions));

        Assert.Equal(
            ["DROP TYPE [dbo].[IdList];"],
            DeleteObjectSql.BuildDropStatements(
                new DeleteObjectTarget("IdList", DeleteObjectKind.UserDefinedType, "DeleteObjectTypeType", "User-Defined Type", "dbo", "Sales", "dbo"),
                defaultOptions));

        Assert.Equal(
            ["DROP TRIGGER [dbo].[trCustomers];"],
            DeleteObjectSql.BuildDropStatements(
                new DeleteObjectTarget("trCustomers", DeleteObjectKind.DmlTrigger, "DeleteObjectTypeTrigger", "Trigger", "dbo", "Sales", "dbo"),
                defaultOptions));

        Assert.Equal(
            ["DROP TRIGGER [trDbAudit] ON DATABASE;"],
            DeleteObjectSql.BuildDropStatements(
                new DeleteObjectTarget("trDbAudit", DeleteObjectKind.DatabaseTrigger, "DeleteObjectTypeTrigger", "Trigger", DatabaseName: "Sales"),
                defaultOptions));

        Assert.Equal(
            ["DROP INDEX [IX_Customers_Name] ON [dbo].[Customers];"],
            DeleteObjectSql.BuildDropStatements(
                new DeleteObjectTarget("IX_Customers_Name", DeleteObjectKind.Index, "DeleteObjectTypeIndex", "Index", "dbo", "Sales", "dbo", "dbo", "Customers"),
                defaultOptions));

        Assert.Equal(
            ["ALTER TABLE [dbo].[Customers] DROP CONSTRAINT [PK_Customers];"],
            DeleteObjectSql.BuildDropStatements(
                new DeleteObjectTarget("PK_Customers", DeleteObjectKind.KeyOrConstraint, "DeleteObjectTypeKey", "Key", "dbo", "Sales", "dbo", "dbo", "Customers"),
                defaultOptions));

        Assert.Equal(
            ["ALTER TABLE [dbo].[Customers] DROP COLUMN [MiddleName];"],
            DeleteObjectSql.BuildDropStatements(
                new DeleteObjectTarget("MiddleName", DeleteObjectKind.Column, "DeleteObjectTypeColumn", "Column", "dbo", "Sales", "dbo", "dbo", "Customers"),
                defaultOptions));

        Assert.Equal(
            ["DROP STATISTICS [dbo].[Customers].[ST_Customers_Name];"],
            DeleteObjectSql.BuildDropStatements(
                new DeleteObjectTarget("ST_Customers_Name", DeleteObjectKind.Statistics, "DeleteObjectTypeStatistics", "Statistics", "dbo", "Sales", "dbo", "dbo", "Customers"),
                defaultOptions));

        Assert.Equal(
            ["DROP USER [app_user];"],
            DeleteObjectSql.BuildDropStatements(
                new DeleteObjectTarget("app_user", DeleteObjectKind.User, "DeleteObjectTypeUser", "User", DatabaseName: "Sales"),
                defaultOptions));

        Assert.Equal(
            ["DROP ROLE [sales_reader];"],
            DeleteObjectSql.BuildDropStatements(
                new DeleteObjectTarget("sales_reader", DeleteObjectKind.DatabaseRole, "DeleteObjectTypeDatabaseRole", "Database Role", DatabaseName: "Sales"),
                defaultOptions));

        Assert.Equal(
            ["DROP APPLICATION ROLE [app_role];"],
            DeleteObjectSql.BuildDropStatements(
                new DeleteObjectTarget("app_role", DeleteObjectKind.ApplicationRole, "DeleteObjectTypeApplicationRole", "Application Role", DatabaseName: "Sales"),
                defaultOptions));

        Assert.Equal(
            ["DROP SCHEMA [reporting];"],
            DeleteObjectSql.BuildDropStatements(
                new DeleteObjectTarget("reporting", DeleteObjectKind.Schema, "DeleteObjectTypeSchema", "Schema", DatabaseName: "Sales"),
                defaultOptions));

        Assert.Equal(
            ["DROP LOGIN [app_login];"],
            DeleteObjectSql.BuildDropStatements(
                new DeleteObjectTarget("app_login", DeleteObjectKind.Login, "DeleteObjectTypeLogin", "Login"),
                defaultOptions));

        Assert.Equal(
            ["DROP SERVER ROLE [custom_admin];"],
            DeleteObjectSql.BuildDropStatements(
                new DeleteObjectTarget("custom_admin", DeleteObjectKind.ServerRole, "DeleteObjectTypeServerRole", "Server Role"),
                defaultOptions));

        Assert.Equal(
            ["DROP EVENT SESSION [audit_session] ON SERVER;"],
            DeleteObjectSql.BuildDropStatements(
                new DeleteObjectTarget("audit_session", DeleteObjectKind.XEventSession, "DeleteObjectTypeEventSession", "Event Session"),
                defaultOptions));
    }

    [Fact]
    public void DLG011_BuildDropStatements_EscapesBracketsAndSingleQuotes()
    {
        var options = new DeleteObjectOptions { DeleteBackupHistory = true, CloseExistingConnections = true };
        var dbTarget = new DeleteObjectTarget("O'Brien]Db", DeleteObjectKind.Database, "DeleteObjectTypeDatabase", "Database", DatabaseName: "O'Brien]Db");
        var statements = DeleteObjectSql.BuildDropStatements(dbTarget, options);

        Assert.Equal(
            [
                "EXEC msdb.dbo.sp_delete_database_backuphistory @database_name = N'O''Brien]Db';",
                "ALTER DATABASE [O'Brien]]Db] SET SINGLE_USER WITH ROLLBACK IMMEDIATE;",
                "DROP DATABASE [O'Brien]]Db];"
            ],
            statements);
    }

    [Fact]
    public void DLG011_6_DatabaseOptionsVisibility_DependsOnWhetherDatabaseIsQueued()
    {
        var tableModel = new DeleteObjectModel(
        [
            new DeleteObjectTarget("Customers", DeleteObjectKind.Table, "DeleteObjectTypeTable", "Table", "dbo", "Sales", "dbo")
        ]);
        Assert.False(tableModel.HasDatabaseTargets);
        Assert.True(tableModel.ShowDependenciesButtonVisible);
        Assert.True(tableModel.CanShowDependencies);

        var dbModel = new DeleteObjectModel(
        [
            new DeleteObjectTarget("Sales", DeleteObjectKind.Database, "DeleteObjectTypeDatabase", "Database", DatabaseName: "Sales")
        ]);
        Assert.True(dbModel.HasDatabaseTargets);
        Assert.True(dbModel.Options.DeleteBackupHistory);
        Assert.False(dbModel.Options.CloseExistingConnections);
        Assert.False(dbModel.ShowDependenciesButtonVisible);
        Assert.False(dbModel.CanShowDependencies);
    }

    [Fact]
    public async Task DLG011_5_PartialFailure_MarksErrorAndSuccessAndRetriesOnlyFailedRows()
    {
        var targets = new[]
        {
            new DeleteObjectTarget("Customers", DeleteObjectKind.Table, "DeleteObjectTypeTable", "Table", "dbo", "Sales", "dbo"),
            new DeleteObjectTarget("Orders", DeleteObjectKind.Table, "DeleteObjectTypeTable", "Table", "dbo", "Sales", "dbo"),
            new DeleteObjectTarget("AuditLog", DeleteObjectKind.Table, "DeleteObjectTypeTable", "Table", "dbo", "Sales", "dbo")
        };
        var model = new DeleteObjectModel(targets);
        var dropped = new List<string>();
        var failCustomers = true;
        var session = new FakeDeleteSession((target, _) =>
        {
            dropped.Add(target.Name);
            if (target.Name == "Customers" && failCustomers)
                throw new InvalidOperationException("Could not drop object 'dbo.Customers' because it is referenced by a FOREIGN KEY constraint.");
            return Task.CompletedTask;
        });

        var allSucceeded = await model.ExecutePendingAsync(
            session,
            ex => [new OperationError(ex.Message)],
            cancellationToken: TestContext.Current.CancellationToken);

        Assert.False(allSucceeded);
        Assert.False(model.AllSucceeded);
        Assert.True(model.HasPendingObjects);
        Assert.True(model.AnySucceeded);

        Assert.Equal(DeleteObjectRowStatus.Error, model.Rows[0].Status);
        Assert.Contains("FOREIGN KEY", model.Rows[0].Message, StringComparison.Ordinal);
        Assert.Equal(DeleteObjectRowStatus.Success, model.Rows[1].Status);
        Assert.Equal(DeleteObjectRowStatus.Success, model.Rows[2].Status);

        // Retry should only attempt Customers
        dropped.Clear();
        failCustomers = false;
        var retrySucceeded = await model.ExecutePendingAsync(
            session,
            ex => [new OperationError(ex.Message)],
            cancellationToken: TestContext.Current.CancellationToken);

        Assert.True(retrySucceeded);
        Assert.True(model.AllSucceeded);
        Assert.False(model.HasPendingObjects);
        Assert.Equal(["Customers"], dropped);
        Assert.Equal(DeleteObjectRowStatus.Success, model.Rows[0].Status);
        Assert.Empty(model.Rows[0].Message);
    }

    [Fact]
    public void DLG011_9_BuildScript_IncludesUseAndGoForPendingObjectsOnly()
    {
        var model = new DeleteObjectModel(
        [
            new DeleteObjectTarget("Customers", DeleteObjectKind.Table, "DeleteObjectTypeTable", "Table", "dbo", "Sales", "dbo"),
            new DeleteObjectTarget("Orders", DeleteObjectKind.Table, "DeleteObjectTypeTable", "Table", "dbo", "Sales", "dbo")
        ]);

        var script = model.BuildScript();
        Assert.NotNull(script);
        Assert.Contains("USE [Sales]", script, StringComparison.Ordinal);
        Assert.Contains("DROP TABLE [dbo].[Customers];", script, StringComparison.Ordinal);
        Assert.Contains("DROP TABLE [dbo].[Orders];", script, StringComparison.Ordinal);

        model.Rows[0].MarkSuccess();
        var pendingScript = model.BuildScript();
        Assert.NotNull(pendingScript);
        Assert.DoesNotContain("[Customers]", pendingScript, StringComparison.Ordinal);
        Assert.Contains("DROP TABLE [dbo].[Orders];", pendingScript, StringComparison.Ordinal);
    }

    [Fact]
    public async Task DLG011_SystemObjectsAndFolders_CannotBeDeleted()
    {
        var model = new ObjectExplorerModel();
        var (root, _) = model.ConnectServer(new FakeExplorerConnection());

        Assert.False(DeleteObjectModel.CanDelete(root));

        var databasesFolder = root.Children.Single(c => c.FolderKind == ObjectExplorerFolderKind.Databases);
        Assert.False(DeleteObjectModel.CanDelete(databasesFolder));

        await model.ExpandNodeAsync(databasesFolder);
        var sysDbFolder = databasesFolder.Children.Single(c => c.FolderKind == ObjectExplorerFolderKind.SystemDatabases);
        await model.ExpandNodeAsync(sysDbFolder);
        var masterDb = sysDbFolder.Children.Single(c => c.ObjectName == "master");
        Assert.False(DeleteObjectModel.CanDelete(masterDb));

        var userDb = databasesFolder.Children.Single(c => c.DatabaseName == "Sales");
        Assert.True(DeleteObjectModel.CanDelete(userDb));
        var dbTarget = DeleteObjectModel.TryFromNode(userDb);
        Assert.NotNull(dbTarget);
        Assert.Equal(DeleteObjectKind.Database, dbTarget.Kind);
        Assert.Equal("Sales", dbTarget.Name);
    }

    private sealed class FakeDeleteSession(Func<DeleteObjectTarget, DeleteObjectOptions, Task> onDrop) : IDeleteObjectSession
    {
        public Task DropObjectAsync(DeleteObjectTarget target, DeleteObjectOptions options, CancellationToken cancellationToken = default) =>
            onDrop(target, options);

        public Task<ObjectDependencyItem> LoadDependenciesAsync(DeleteObjectTarget target, ObjectDependencyDirection direction, CancellationToken cancellationToken = default) =>
            Task.FromResult(new ObjectDependencyItem(target.SchemaName, target.Name, target.DefaultObjectTypeLabel, string.Empty, ObjectExplorerNodeKind.Table));

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }

    private sealed class FakeExplorerConnection : IObjectExplorerConnection
    {
        public ConnectionProfile Profile { get; } = new("localhost", "sa");
        public ServerFacts Facts { get; } = new("localhost", "16.0.1000.6", "sa");

        public Task<ServerFacts> RefreshFactsAsync(CancellationToken cancellationToken = default) => Task.FromResult(Facts);

        public Task LoadChildrenAsync(ObjectExplorerNode node, Action<ObjectExplorerNodeDescriptor> onChild, CancellationToken cancellationToken = default)
        {
            if (node.FolderKind == ObjectExplorerFolderKind.Databases)
            {
                var entry = new DatabaseCatalogEntry("Sales", 5, "ONLINE", false, "MULTI_USER");
                foreach (var child in ObjectExplorerDatabases.CreateDatabasesFolderChildren([entry]))
                    onChild(child);
            }
            else if (node.FolderKind == ObjectExplorerFolderKind.SystemDatabases)
            {
                onChild(new ObjectExplorerNodeDescriptor("db:master", "master", ObjectExplorerNodeKind.SystemDatabase, ObjectExplorerFolderKind.Database, HasLazyChildren: true, DatabaseName: "master", ObjectName: "master"));
            }
            return Task.CompletedTask;
        }

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
