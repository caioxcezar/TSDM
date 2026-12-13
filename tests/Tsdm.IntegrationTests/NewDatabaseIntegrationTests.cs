using Microsoft.Data.SqlClient;
using Tsdm.Core;
using Tsdm.Data;
using Xunit;

namespace Tsdm.IntegrationTests;

public class NewDatabaseIntegrationTests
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
    public async Task DLG005_2_LoadDefaultsReadsModelFilesAndInstancePaths(int port)
    {
        var token = TestContext.Current.CancellationToken;
        await using var explorer = await Open(port);
        var taskSession = await explorer.OpenNewDatabaseSessionAsync(token);
        await using var session = taskSession.Connection;

        var defaults = await session.LoadDefaultsAsync(token);
        Assert.True(defaults.PrimaryData.InitialSizeMb >= 1);
        Assert.True(defaults.Log.InitialSizeMb >= 1);
        Assert.False(string.IsNullOrWhiteSpace(defaults.DefaultDataPath));
        Assert.False(string.IsNullOrWhiteSpace(defaults.DefaultLogPath));
        Assert.False(string.IsNullOrWhiteSpace(defaults.ModelRecoveryModel));
        Assert.True(defaults.ModelCompatibilityLevel >= 140);
        Assert.False(string.IsNullOrWhiteSpace(defaults.ModelCollation));
    }

    [Theory]
    [InlineData(15417)]
    [InlineData(15422)]
    [InlineData(15425)]
    public async Task DLG005_4_And_6_CreateDatabaseSucceedsAndDuplicateThrowsError1801(int port)
    {
        var token = TestContext.Current.CancellationToken;
        await using var explorer = await Open(port);
        await using var cleanup = await explorer.OpenQuerySessionAsync(token);
        var dbName = $"tsdm_newdb_{Guid.NewGuid():N}";

        try
        {
            var taskSession = await explorer.OpenNewDatabaseSessionAsync(token);
            await using var session = taskSession.Connection;

            var defaults = await session.LoadDefaultsAsync(token);
            var model = new NewDatabaseModel();
            model.ApplyDefaults(defaults);
            model.DatabaseName = dbName;

            var batches = model.BuildBatches();
            await session.CreateDatabaseAsync(batches, token);

            // Duplicate creation must fail with SQL Server error 1801 ("already exists").
            var duplicateError = await Assert.ThrowsAsync<SqlException>(() =>
                session.CreateDatabaseAsync(batches, token));
            Assert.Equal(1801, duplicateError.Number);
        }
        finally
        {
            SqlPools.ClearBeforeRollbackImmediate();
            await cleanup.ExecuteAsync(
                $"IF DB_ID(N'{dbName}') IS NOT NULL BEGIN ALTER DATABASE [{dbName}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [{dbName}]; END",
                _ => { },
                CancellationToken.None);
        }
    }

    [Theory]
    [InlineData(15417)]
    [InlineData(15422)]
    [InlineData(15425)]
    public async Task DLG005_8_And_9_CreateDatabaseWithOptionsFilegroupAndAutogrowthAppliesOnServer(int port)
    {
        var token = TestContext.Current.CancellationToken;
        await using var explorer = await Open(port);
        await using var verify = await explorer.OpenQuerySessionAsync(token);
        var dbName = $"tsdm_newdb_opt_{Guid.NewGuid():N}";

        try
        {
            var taskSession = await explorer.OpenNewDatabaseSessionAsync(token);
            await using var session = taskSession.Connection;

            var defaults = await session.LoadDefaultsAsync(token);
            var optionsSnapshot = await session.LoadOptionsAsync(token);
            Assert.Equal(NewDatabaseModel.DefaultCollationToken, optionsSnapshot.Collation);
            Assert.Contains("Latin1_General_100_CI_AS", optionsSnapshot.Collations);

            var model = new NewDatabaseModel();
            model.ApplyDefaults(defaults);
            model.DatabaseName = dbName;
            model.Files[0].Autogrowth = new DatabaseFileAutogrowth(Enabled: true, IsPercent: true, GrowthValue: 15, MaxSizeMb: 512);

            var options = new DatabasePropertiesOptionsModel(key => key);
            options.Load(optionsSnapshot);
            options.Collation = "Latin1_General_100_CI_AS";
            options.RecoveryModel = DatabasePropertiesOptionsModel.RecoverySimple;

            var filegroups = new DatabasePropertiesFilegroupsModel();
            filegroups.Load(model.CreateInitialFilegroupsSnapshot());
            filegroups.AddFilegroup("ARCHIVE");

            var batches = model.BuildBatches(options, filegroups);
            await session.CreateDatabaseAsync(batches, token);

            var propsTask = await explorer.OpenDatabasePropertiesSessionAsync(dbName, token);
            await using var propsSession = propsTask.Connection;
            var createdOptions = await propsSession.LoadOptionsAsync(token);
            Assert.Equal("Latin1_General_100_CI_AS", createdOptions.Collation);
            Assert.Equal(DatabasePropertiesOptionsModel.RecoverySimple, createdOptions.RecoveryModel);

            var createdFilegroups = await propsSession.LoadFilegroupsAsync(token);
            Assert.Contains(createdFilegroups.Filegroups, fg => string.Equals(fg.Name, "ARCHIVE", StringComparison.OrdinalIgnoreCase));
        }
        finally
        {
            SqlPools.ClearBeforeRollbackImmediate();
            await verify.ExecuteAsync(
                $"IF DB_ID(N'{dbName}') IS NOT NULL BEGIN ALTER DATABASE [{dbName}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [{dbName}]; END",
                _ => { },
                CancellationToken.None);
        }
    }

    [Theory]
    [InlineData(15417)]
    [InlineData(15422)]
    [InlineData(15425)]
    public async Task DLG005_7_4_PostCreateBatchFailureThrowsPartialCreateException(int port)
    {
        var token = TestContext.Current.CancellationToken;
        await using var explorer = await Open(port);
        await using var cleanup = await explorer.OpenQuerySessionAsync(token);
        var dbName = $"tsdm_newdb_partial_{Guid.NewGuid():N}";

        try
        {
            var taskSession = await explorer.OpenNewDatabaseSessionAsync(token);
            await using var session = taskSession.Connection;

            var defaults = await session.LoadDefaultsAsync(token);
            var model = new NewDatabaseModel();
            model.ApplyDefaults(defaults);
            model.DatabaseName = dbName;

            var createBatches = model.BuildBatches();
            // Append an invalid post-create ALTER DATABASE batch so CREATE DATABASE succeeds and the alter fails.
            string[] batches = [.. createBatches, $"ALTER DATABASE [{dbName}] MODIFY FILEGROUP [NONEXISTENT_FG] DEFAULT;"];

            var partial = await Assert.ThrowsAsync<NewDatabasePartialCreateException>(() =>
                session.CreateDatabaseAsync(batches, token));
            Assert.IsType<SqlException>(partial.InnerException);
        }
        finally
        {
            SqlPools.ClearBeforeRollbackImmediate();
            await cleanup.ExecuteAsync(
                $"IF DB_ID(N'{dbName}') IS NOT NULL BEGIN ALTER DATABASE [{dbName}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [{dbName}]; END",
                _ => { },
                CancellationToken.None);
        }
    }

    [Theory]
    [InlineData(15417)]
    [InlineData(15422)]
    [InlineData(15425)]
    public async Task DLG005_7_4_PostCreateBatchCancellationThrowsPartialCreateException(int port)
    {
        var token = TestContext.Current.CancellationToken;
        await using var explorer = await Open(port);
        await using var cleanup = await explorer.OpenQuerySessionAsync(token);
        var dbName = $"tsdm_newdb_cancel_{Guid.NewGuid():N}";

        try
        {
            var taskSession = await explorer.OpenNewDatabaseSessionAsync(token);
            await using var session = taskSession.Connection;

            var defaults = await session.LoadDefaultsAsync(token);
            var model = new NewDatabaseModel();
            model.ApplyDefaults(defaults);
            model.DatabaseName = dbName;

            var createBatches = model.BuildBatches();
            string[] batches = [.. createBatches, "WAITFOR DELAY '00:00:30';"];

            using var cts = CancellationTokenSource.CreateLinkedTokenSource(token);
            var createTask = session.CreateDatabaseAsync(batches, cts.Token);

            // Wait until CREATE DATABASE has committed, then cancel the post-create batch.
            var deadline = DateTime.UtcNow.AddSeconds(15);
            var created = false;
            while (!created && DateTime.UtcNow < deadline)
            {
                await cleanup.ExecuteAsync(
                    $"SELECT DB_ID(N'{dbName}');",
                    evt =>
                    {
                        if (evt is BatchEvent.Row row && row.Cells.Count > 0 && row.Cells[0] is not null)
                            created = true;
                    },
                    token);
                if (!created)
                    await Task.Delay(100, token);
            }

            Assert.True(created, "Expected CREATE DATABASE to commit before cancelling the post-create batch.");
            cts.Cancel();

            await Assert.ThrowsAsync<NewDatabasePartialCreateException>(() => createTask);
        }
        finally
        {
            SqlPools.ClearBeforeRollbackImmediate();
            await cleanup.ExecuteAsync(
                $"IF DB_ID(N'{dbName}') IS NOT NULL BEGIN ALTER DATABASE [{dbName}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [{dbName}]; END",
                _ => { },
                CancellationToken.None);
        }
    }
}
