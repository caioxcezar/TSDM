using System.ComponentModel;
using Microsoft.Data.SqlClient;
using Tsdm.Core;
using Tsdm.Data;
using Xunit;

namespace Tsdm.IntegrationTests;

public class ObjectExplorerRenameIntegrationTests
{
    private static async Task<ObjectExplorerSession> OpenAsync(int port)
    {
        var password = Environment.GetEnvironmentVariable("MSSQL_SA_PASSWORD");
        Assert.SkipWhen(string.IsNullOrEmpty(password), "Start the SQL fixtures and export MSSQL_SA_PASSWORD.");
        var profile = new ConnectionProfile(FormattableString.Invariant($"127.0.0.1,{port}"), "sa")
        {
            TrustServerCertificate = true
        };
        return await ObjectExplorerSession.OpenAsync(
            profile,
            token => SqlConnections.OpenAsync(profile, password!, token, pooled: true),
            token => SqlConnections.OpenAsync(profile, password!, token, pooled: false),
            TestContext.Current.CancellationToken);
    }

    [Theory]
    [InlineData(15417)]
    [InlineData(15422)]
    [InlineData(15425)]
    public async Task OE004_11_RenameTableColumnIndexAndDatabaseAndReportDuplicateNameError(int port)
    {
        var token = TestContext.Current.CancellationToken;
        await using var session = await OpenAsync(port);
        await using var admin = await session.OpenQuerySessionAsync(token);

        var suffix = Guid.NewGuid().ToString("N")[..10];
        var dbName = $"tsdm_ren_{suffix}";
        var renamedDbName = $"tsdm_ren_{suffix}_v2";
        var modelGate = new object();
        var loadFailures = new List<Exception>();
        ObjectExplorerModel? model = null;

        try
        {
            await ExecuteOkAsync(admin, $"CREATE DATABASE [{dbName}];");
            await using (var dbQuery = await session.OpenQuerySessionAsync(dbName, token))
            {
                await ExecuteOkAsync(dbQuery, """
                    CREATE TABLE [dbo].[Orders]
                    (
                        [OrderId] int NOT NULL CONSTRAINT [PK_Orders] PRIMARY KEY,
                        [Total] int NOT NULL
                    );
                    CREATE NONCLUSTERED INDEX [IX_Orders_Total] ON [dbo].[Orders]([Total]);
                    CREATE TABLE [dbo].[Existing] ([Id] int NOT NULL);
                    """);
            }

            model = new ObjectExplorerModel
            {
                Dispatch = action =>
                {
                    lock (modelGate)
                        action();
                }
            };
            model.LoadFailed += (_, error) => loadFailures.Add(error);

            var (root, _) = model.ConnectServer(session);
            var databases = root.Children.Single(c => c.FolderKind == ObjectExplorerFolderKind.Databases);
            await model.ExpandNodeAsync(databases);
            var dbNode = databases.Children.Single(c => c.DatabaseName == dbName);
            await model.ExpandNodeAsync(dbNode);
            var tables = dbNode.Children.Single(c => c.FolderKind == ObjectExplorerFolderKind.Tables);
            await model.ExpandNodeAsync(tables);

            var orders = tables.Children.Single(c => c.ObjectName == "Orders");
            model.SelectedNode = orders;

            // 1. Rename table dbo.Orders -> dbo.OrdersRenamed via sp_rename.
            Assert.True(await model.RenameNodeAsync(orders, "OrdersRenamed", token));
            Assert.NotNull(model.SelectedNode);
            Assert.Equal("dbo.OrdersRenamed", model.SelectedNode!.Text);
            Assert.Equal("OrdersRenamed", model.SelectedNode.ObjectName);
            Assert.DoesNotContain(tables.Children, c => c.ObjectName == "Orders");

            // 2. Duplicate target name throws SqlException and keeps dbo.OrdersRenamed intact.
            var renamedTable = model.SelectedNode;
            var duplicateError = await Assert.ThrowsAsync<SqlException>(() =>
                model.RenameNodeAsync(renamedTable, "Existing", token));
            Assert.False(string.IsNullOrWhiteSpace(duplicateError.Message));
            Assert.Equal("dbo.OrdersRenamed", renamedTable.Text);
            Assert.Equal("OrdersRenamed", renamedTable.ObjectName);

            // 3. Rename column Total -> Amount via sp_rename 'COLUMN'.
            await model.ExpandNodeAsync(renamedTable);
            var columns = renamedTable.Children.Single(c => c.FolderKind == ObjectExplorerFolderKind.Columns);
            await model.ExpandNodeAsync(columns);
            var totalColumn = columns.Children.Single(c => c.ObjectName == "Total");
            model.SelectedNode = totalColumn;

            Assert.True(await model.RenameNodeAsync(totalColumn, "Amount", token));
            Assert.Equal("Amount", model.SelectedNode!.ObjectName);
            Assert.StartsWith("Amount (", model.SelectedNode.Text, StringComparison.Ordinal);

            // 4. Rename index IX_Orders_Total -> IX_Orders_Amount via sp_rename 'INDEX'.
            var indexes = renamedTable.Children.Single(c => c.FolderKind == ObjectExplorerFolderKind.Indexes);
            await model.ExpandNodeAsync(indexes);
            var idxNode = indexes.Children.Single(c => c.ObjectName == "IX_Orders_Total");
            model.SelectedNode = idxNode;

            Assert.True(await model.RenameNodeAsync(idxNode, "IX_Orders_Amount", token));
            Assert.Equal("IX_Orders_Amount", model.SelectedNode!.ObjectName);
            Assert.StartsWith("IX_Orders_Amount (", model.SelectedNode.Text, StringComparison.Ordinal);

            // 5. Rename database via ALTER DATABASE ... MODIFY NAME.
            model.SelectedNode = dbNode;
            Assert.True(await model.RenameNodeAsync(dbNode, renamedDbName, token));
            Assert.Equal(renamedDbName, model.SelectedNode!.DatabaseName);
            Assert.Equal(renamedDbName, model.SelectedNode.BaseText);
            // Wait for restored expansion of the renamed database subtree to finish loading.
            await WaitForActiveLoadsAsync(model, modelGate, token);
            Assert.Equal(renamedDbName, model.SelectedNode.Text);
            Assert.DoesNotContain(databases.Children, c => c.DatabaseName == dbName);
            Assert.Empty(loadFailures);
        }
        finally
        {
            if (model != null)
            {
                lock (modelGate)
                    model.StopAll();
            }

            await DropDatabaseQuietlyAsync(admin, dbName);
            await DropDatabaseQuietlyAsync(admin, renamedDbName);
        }
    }

    private static async Task WaitForActiveLoadsAsync(
        ObjectExplorerModel model,
        object modelGate,
        CancellationToken cancellationToken)
    {
        var idle = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        void OnChanged(object? sender, PropertyChangedEventArgs args)
        {
            if (args.PropertyName == nameof(ObjectExplorerModel.ActiveLoadCount) && model.ActiveLoadCount == 0)
                idle.TrySetResult();
        }

        lock (modelGate)
        {
            if (model.ActiveLoadCount == 0)
                return;
            model.PropertyChanged += OnChanged;
        }

        try
        {
            await idle.Task.WaitAsync(TimeSpan.FromSeconds(15), cancellationToken);
        }
        finally
        {
            lock (modelGate)
                model.PropertyChanged -= OnChanged;
        }
    }

    private static async Task ExecuteOkAsync(IQuerySession session, string sql)
    {
        var result = await session.ExecuteAsync(sql, _ => { }, TestContext.Current.CancellationToken);
        Assert.Equal(BatchOutcome.Succeeded, result.Outcome);
    }

    private static async Task DropDatabaseQuietlyAsync(IQuerySession admin, string databaseName)
    {
        await admin.ExecuteAsync("USE [master];", _ => { }, CancellationToken.None);
        SqlPools.ClearBeforeRollbackImmediate();
        await admin.ExecuteAsync(
            $"""
            IF DB_ID(N'{databaseName}') IS NOT NULL
            BEGIN
                ALTER DATABASE [{databaseName}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE;
                DROP DATABASE [{databaseName}];
            END
            """,
            _ => { },
            CancellationToken.None);
    }
}
