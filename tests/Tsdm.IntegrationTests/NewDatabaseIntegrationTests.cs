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
}
