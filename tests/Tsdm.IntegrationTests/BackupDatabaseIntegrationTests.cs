using System.Collections.Concurrent;
using Tsdm.Core;
using Tsdm.Data;
using Xunit;

namespace Tsdm.IntegrationTests;

public class BackupDatabaseIntegrationTests
{
    private static async Task<ObjectExplorerSession> Open(int port)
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
    public async Task P2011_3_OkCreatesTheBackupFileOnTheServerAndReportsProgress(int port)
    {
        var token = TestContext.Current.CancellationToken;
        await using var explorer = await Open(port);
        await using var admin = await explorer.OpenQuerySessionAsync(token);
        var dbName = $"tsdm_backup_{Guid.NewGuid():N}";
        await admin.ExecuteAsync(
            $"CREATE DATABASE [{dbName}]; ALTER DATABASE [{dbName}] SET RECOVERY SIMPLE;",
            _ => { }, token);
        string? backupFile = null;
        try
        {
            var taskSession = await explorer.OpenBackupDatabaseSessionAsync(token);
            await using var session = taskSession.Connection;

            var defaults = await session.LoadDefaultsAsync(token);
            Assert.DoesNotContain(defaults.Databases, db => db.Name == "tempdb");
            Assert.False(string.IsNullOrWhiteSpace(defaults.BackupDirectory));
            Assert.Equal("SIMPLE", Assert.Single(defaults.Databases, db => db.Name == dbName).RecoveryModel);

            var model = new BackupDatabaseModel();
            model.Load(defaults, dbName);
            Assert.Equal([BackupType.Full, BackupType.Differential], model.AvailableTypes);
            backupFile = Assert.Single(model.Destinations).Value;
            Assert.EndsWith($"{dbName}.bak", backupFile, StringComparison.Ordinal);

            var reported = new ConcurrentQueue<int>();
            await session.ExecuteBackupAsync(model.BuildScript(), new SynchronousProgress(reported.Enqueue), token);

            Assert.NotEmpty(reported);
            Assert.Equal(100, reported.Max());
            var set = Assert.Single(await session.ReadBackupSetsAsync(new BackupDestination(BackupDestinationKind.File, backupFile), token));
            Assert.Equal($"{dbName}-Full Database Backup", set.Name);
            Assert.Equal(1, set.TypeCode);
            Assert.Equal(dbName, set.Database);
            Assert.Equal(1, set.Position);
        }
        finally
        {
            SqlPools.ClearBeforeRollbackImmediate();
            var deleteFile = backupFile is null
                ? string.Empty
                : $"IF CONVERT(int, SERVERPROPERTY('ProductMajorVersion')) >= 15 BEGIN TRY EXEC master.sys.xp_delete_files N'{backupFile.Replace("'", "''", StringComparison.Ordinal)}'; END TRY BEGIN CATCH END CATCH;";
            await admin.ExecuteAsync(
                $"IF DB_ID(N'{dbName}') IS NOT NULL BEGIN ALTER DATABASE [{dbName}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [{dbName}]; END; {deleteFile}",
                _ => { },
                CancellationToken.None);
        }
    }

    private sealed class SynchronousProgress(Action<int> report) : IProgress<int>
    {
        public void Report(int value) => report(value);
    }
}
