using Tsdm.Core;
using Tsdm.Data;
using Xunit;

namespace Tsdm.IntegrationTests;

public class DatabasePropertiesIntegrationTests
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
    public async Task DLG004_1_And_2_LoadGeneralAndFilesReturnsDocumentedDatabaseInfo(int port)
    {
        var token = TestContext.Current.CancellationToken;
        await using var explorer = await Open(port);
        var taskSession = await explorer.OpenDatabasePropertiesSessionAsync("master", token);
        await using var session = taskSession.Connection;

        Assert.True(taskSession.CanAlter);

        var general = await session.LoadGeneralAsync(token);
        Assert.Equal("master", general.Name);
        Assert.Equal("Normal", general.Status);
        Assert.False(general.IsOffline);
        Assert.True(general.IsSystemDatabase);
        Assert.False(string.IsNullOrWhiteSpace(general.Owner));
        Assert.NotNull(general.DateCreated);
        Assert.True(general.SizeMb > 0m);
        Assert.NotNull(general.SpaceAvailableMb);
        Assert.False(string.IsNullOrWhiteSpace(general.CollationName));

        var files = await session.LoadFilesAsync(token);
        Assert.Equal("master", files.DatabaseName);
        Assert.True(files.IsOwnerReadOnly);
        Assert.True(files.Files.Count >= 2);
        Assert.Contains(files.Files, f => f.IsPrimaryData && f.FileType == DatabaseFileType.Data && !string.IsNullOrWhiteSpace(f.Path) && !string.IsNullOrWhiteSpace(f.FileName));
        Assert.Contains(files.Files, f => f.IsPrimaryLog && f.FileType == DatabaseFileType.Log && f.Filegroup is null);
    }

    [Theory]
    [InlineData(15417)]
    [InlineData(15422)]
    [InlineData(15425)]
    public async Task DLG004_3_And_9_AddDataFileCreatesFileAndOfflineDatabaseLoadsGeneralOnly(int port)
    {
        var token = TestContext.Current.CancellationToken;
        await using var explorer = await Open(port);
        await using var admin = await explorer.OpenQuerySessionAsync(token);
        var dbName = $"tsdm_dbprops_{Guid.NewGuid():N}";

        try
        {
            await admin.ExecuteAsync($"CREATE DATABASE [{dbName}];", _ => { }, token);

            // DLG-004 #3: Add a secondary data file via DatabasePropertiesFilesModel + ApplyBatchesAsync
            var taskSession = await explorer.OpenDatabasePropertiesSessionAsync(dbName, token);
            await using (var session = taskSession.Connection)
            {
                var snapshot = await session.LoadFilesAsync(token);
                var model = new DatabasePropertiesFilesModel();
                model.Load(snapshot);

                var added = model.AddFile();
                added.LogicalName = $"{dbName}_data2";
                added.SizeMb = 8;

                Assert.Null(model.Validate());
                var batches = model.BuildBatches();
                var batch = Assert.Single(batches);
                Assert.Contains("ALTER DATABASE", batch, StringComparison.Ordinal);
                Assert.Contains("ADD FILE", batch, StringComparison.Ordinal);

                await session.ApplyBatchesAsync(batches, token);

                var reloaded = await session.LoadFilesAsync(token);
                Assert.Contains(reloaded.Files, f => string.Equals(f.LogicalName, $"{dbName}_data2", StringComparison.OrdinalIgnoreCase));
            }

            // DLG-004 #9: Take database offline and verify General still loads with IsOffline = true
            await admin.ExecuteAsync(
                $"ALTER DATABASE [{dbName}] SET OFFLINE WITH ROLLBACK IMMEDIATE;",
                _ => { },
                token);

            var offlineTask = await explorer.OpenDatabasePropertiesSessionAsync(dbName, token);
            await using (var offlineSession = offlineTask.Connection)
            {
                var general = await offlineSession.LoadGeneralAsync(token);
                Assert.Equal(dbName, general.Name);
                Assert.True(general.IsOffline);
                Assert.Equal("Offline", general.Status);
                Assert.Null(general.SpaceAvailableMb);
            }
        }
        finally
        {
            await admin.ExecuteAsync(
                $"IF DB_ID(N'{dbName}') IS NOT NULL BEGIN IF (SELECT state_desc FROM sys.databases WHERE name = N'{dbName}') = 'OFFLINE' ALTER DATABASE [{dbName}] SET ONLINE; ALTER DATABASE [{dbName}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [{dbName}]; END",
                _ => { },
                CancellationToken.None);
        }
    }
}
