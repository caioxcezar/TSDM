using Microsoft.Data.SqlClient;
using Tsdm.Core;
using Tsdm.Data;
using Xunit;

namespace Tsdm.IntegrationTests;

public class DeleteObjectIntegrationTests
{
    private static async Task<ObjectExplorerSession> Open(int port)
    {
        string? password = Environment.GetEnvironmentVariable("MSSQL_SA_PASSWORD");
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
    public async Task DLG011_3_4_5_DropTablesAndForeignKeyPartialFailure(int port)
    {
        var token = TestContext.Current.CancellationToken;
        await using var explorer = await Open(port);
        await using var admin = await explorer.OpenQuerySessionAsync(token);
        var dbName = $"tsdm_delobj_{Guid.NewGuid():N}";

        try
        {
            await admin.ExecuteAsync($"CREATE DATABASE [{dbName}];", _ => { }, token);
            await admin.ExecuteAsync(
                $"""
                USE [{dbName}];
                CREATE TABLE dbo.ParentTbl (Id int NOT NULL PRIMARY KEY);
                CREATE TABLE dbo.ChildTbl (
                    Id int NOT NULL PRIMARY KEY,
                    ParentId int NOT NULL CONSTRAINT FK_Child_Parent FOREIGN KEY REFERENCES dbo.ParentTbl(Id)
                );
                CREATE TABLE dbo.StandaloneTbl (Id int NOT NULL PRIMARY KEY);
                """,
                _ => { },
                token);

            var taskSession = await explorer.OpenDeleteObjectSessionAsync(token);
            await using var session = taskSession.Connection;

            // DLG-011 #5: Dropping ParentTbl first fails due to FK, while StandaloneTbl succeeds.
            var parentTarget = new DeleteObjectTarget("ParentTbl", DeleteObjectKind.Table, "DeleteObjectTypeTable", "Table", "dbo", dbName, "dbo");
            var standaloneTarget = new DeleteObjectTarget("StandaloneTbl", DeleteObjectKind.Table, "DeleteObjectTypeTable", "Table", "dbo", dbName, "dbo");
            var childTarget = new DeleteObjectTarget("ChildTbl", DeleteObjectKind.Table, "DeleteObjectTypeTable", "Table", "dbo", dbName, "dbo");

            var model = new DeleteObjectModel([parentTarget, standaloneTarget]);
            var allOk = await model.ExecutePendingAsync(session, OperationErrors.Capture, cancellationToken: token);

            Assert.False(allOk);
            Assert.Equal(DeleteObjectRowStatus.Error, model.Rows[0].Status);
            Assert.Contains("FOREIGN KEY", model.Rows[0].Message, StringComparison.OrdinalIgnoreCase);
            Assert.Equal(DeleteObjectRowStatus.Success, model.Rows[1].Status);

            // Drop ChildTbl, then retry ParentTbl
            await session.DropObjectAsync(childTarget, new DeleteObjectOptions(), token);
            var retryOk = await model.ExecutePendingAsync(session, OperationErrors.Capture, cancellationToken: token);
            Assert.True(retryOk);
            Assert.Equal(DeleteObjectRowStatus.Success, model.Rows[0].Status);
        }
        finally
        {
            SqlPools.ClearBeforeRollbackImmediate();
            await admin.ExecuteAsync(
                $"IF DB_ID(N'{dbName}') IS NOT NULL BEGIN ALTER DATABASE [{dbName}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [{dbName}]; END;",
                _ => { },
                CancellationToken.None);
        }
    }

    [Theory]
    [InlineData(15417)]
    [InlineData(15422)]
    [InlineData(15425)]
    public async Task DLG011_7_CloseExistingConnectionsAllowsDroppingActiveDatabase(int port)
    {
        var token = TestContext.Current.CancellationToken;
        await using var explorer = await Open(port);
        await using var admin = await explorer.OpenQuerySessionAsync(token);
        var dbName = $"tsdm_deldb_{Guid.NewGuid():N}";

        try
        {
            await admin.ExecuteAsync($"CREATE DATABASE [{dbName}];", _ => { }, token);

            // Open another active session on the target database
            await using var otherSession = await explorer.OpenQuerySessionAsync(dbName, token);
            await otherSession.ExecuteAsync("SELECT DB_NAME();", _ => { }, token);

            var taskSession = await explorer.OpenDeleteObjectSessionAsync(token);
            await using var deleteSession = taskSession.Connection;
            var dbTarget = new DeleteObjectTarget(dbName, DeleteObjectKind.Database, "DeleteObjectTypeDatabase", "Database", DatabaseName: dbName);

            // Without Close existing connections, DROP DATABASE fails with "currently in use"
            var withoutClose = new DeleteObjectOptions { DeleteBackupHistory = false, CloseExistingConnections = false };
            await Assert.ThrowsAsync<SqlException>(() => deleteSession.DropObjectAsync(dbTarget, withoutClose, token));

            // With Close existing connections, DROP DATABASE succeeds
            var withClose = new DeleteObjectOptions { DeleteBackupHistory = true, CloseExistingConnections = true };
            await deleteSession.DropObjectAsync(dbTarget, withClose, token);
        }
        finally
        {
            SqlPools.ClearBeforeRollbackImmediate();
            await admin.ExecuteAsync(
                $"IF DB_ID(N'{dbName}') IS NOT NULL BEGIN ALTER DATABASE [{dbName}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [{dbName}]; END;",
                _ => { },
                CancellationToken.None);
        }
    }

    [Theory]
    [InlineData(15417)]
    [InlineData(15422)]
    [InlineData(15425)]
    public async Task DLG011_8_LoadDependenciesReturnsDependentsAndDependencies(int port)
    {
        var token = TestContext.Current.CancellationToken;
        await using var explorer = await Open(port);
        await using var admin = await explorer.OpenQuerySessionAsync(token);
        var dbName = $"tsdm_deps_{Guid.NewGuid():N}";

        try
        {
            await admin.ExecuteAsync($"CREATE DATABASE [{dbName}];", _ => { }, token);
            await admin.ExecuteAsync(
                $"""
                USE [{dbName}];
                CREATE TABLE dbo.BaseTbl (Id int NOT NULL PRIMARY KEY);
                """,
                _ => { },
                token);
            await admin.ExecuteAsync(
                $"""
                USE [{dbName}];
                EXEC(N'CREATE VIEW dbo.vBase WITH SCHEMABINDING AS SELECT Id FROM dbo.BaseTbl;');
                """,
                _ => { },
                token);
            await admin.ExecuteAsync(
                $"""
                USE [{dbName}];
                EXEC(N'CREATE PROCEDURE dbo.uspReadBase AS SELECT Id FROM dbo.vBase;');
                """,
                _ => { },
                token);

            var taskSession = await explorer.OpenDeleteObjectSessionAsync(token);
            await using var session = taskSession.Connection;

            var baseTarget = new DeleteObjectTarget("BaseTbl", DeleteObjectKind.Table, "DeleteObjectTypeTable", "Table", "dbo", dbName, "dbo");
            var dependents = await session.LoadDependenciesAsync(baseTarget, ObjectDependencyDirection.Dependents, token);

            var viewNode = Assert.Single(dependents.ChildItems, c => c.Name == "vBase");
            Assert.Equal("View", viewNode.TypeDescription);
            Assert.Equal("Schema-bound dependency", viewNode.DependencyType);
            Assert.Contains(viewNode.ChildItems, c => c.Name == "uspReadBase");

            var procTarget = new DeleteObjectTarget("uspReadBase", DeleteObjectKind.StoredProcedure, "DeleteObjectTypeStoredProcedure", "Stored Procedure", "dbo", dbName, "dbo");
            var dependencies = await session.LoadDependenciesAsync(procTarget, ObjectDependencyDirection.Dependencies, token);

            var depView = Assert.Single(dependencies.ChildItems, c => c.Name == "vBase");
            Assert.Contains(depView.ChildItems, c => c.Name == "BaseTbl");
        }
        finally
        {
            SqlPools.ClearBeforeRollbackImmediate();
            await admin.ExecuteAsync(
                $"IF DB_ID(N'{dbName}') IS NOT NULL BEGIN ALTER DATABASE [{dbName}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [{dbName}]; END;",
                _ => { },
                CancellationToken.None);
        }
    }
}
