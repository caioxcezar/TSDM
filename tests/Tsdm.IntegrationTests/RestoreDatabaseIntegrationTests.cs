using Tsdm.Core;
using Tsdm.Data;
using Xunit;

namespace Tsdm.IntegrationTests;

public class RestoreDatabaseIntegrationTests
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
    public async Task P2012_2_8_DeviceBackupSetsProposePlanVerifyAndRestoreInOrder(int port)
    {
        var token = TestContext.Current.CancellationToken;
        await using var explorer = await Open(port);
        await using var query = await explorer.OpenQuerySessionAsync(token);
        var name = $"tsdm_restore_{Guid.NewGuid():N}";
        var taskSession = await SqlRestoreDatabaseSession.OpenAsync(explorer, token);
        await using var session = taskSession.Connection;
        var folder = await session.LoadDefaultBackupDirectoryAsync(token);
        var device = ServerPath.Parse(folder)!.Append(folder, name + ".bak");

        try
        {
            await Execute($"""
                CREATE DATABASE [{name}];
                ALTER DATABASE [{name}] SET RECOVERY FULL;
                EXEC (N'CREATE TABLE [{name}].dbo.t (id int); INSERT [{name}].dbo.t VALUES (1);');
                BACKUP DATABASE [{name}] TO DISK = N'{device}' WITH FORMAT, INIT, NAME = N'{name}-Full Database Backup';
                INSERT [{name}].dbo.t VALUES (2);
                BACKUP DATABASE [{name}] TO DISK = N'{device}' WITH DIFFERENTIAL, NAME = N'{name}-Diff';
                INSERT [{name}].dbo.t VALUES (3);
                BACKUP LOG [{name}] TO DISK = N'{device}' WITH NAME = N'{name}-Log';
                """);

            // P2-012 #2: the device lists its backup sets with the documented columns and a plan.
            var sets = await session.ReadBackupSetsAsync(device, token);
            Assert.Equal([RestoreBackupType.Full, RestoreBackupType.Differential, RestoreBackupType.TransactionLog],
                sets.Select(set => set.Type));
            Assert.Equal([1, 2, 3], sets.Select(set => set.Position));
            Assert.All(sets, set =>
            {
                Assert.Equal(name, set.DatabaseName);
                Assert.False(string.IsNullOrWhiteSpace(set.ServerName));
                Assert.False(string.IsNullOrWhiteSpace(set.UserName));
                Assert.True(set.Size > 0);
                Assert.True(set.LastLsn >= set.FirstLsn);
                Assert.True(set.FinishDate >= set.StartDate);
            });
            Assert.Equal($"{name}-Full Database Backup", sets[0].Name);
            Assert.Equal(sets[0].CheckpointLsn, sets[1].DatabaseBackupLsn);
            Assert.Equal(sets, RestorePlan.Propose(sets));
            Assert.Null(RestorePlan.Validate(sets));

            var files = await session.ReadFileListAsync(sets[0], token);
            Assert.Equal(['D', 'L'], files.Select(file => file.Type));
            Assert.Equal([name, name + "_log"], files.Select(file => file.LogicalName));

            // P2-012 #8: Verify Backup Media reports valid sets.
            Assert.All(sets, set => Assert.True(session.VerifyAsync(set, token).GetAwaiter().GetResult().IsValid));

            // P2-012 §7.3: OK runs the statements in order with STATS progress.
            SqlPools.ClearBeforeRollbackImmediate();
            await Execute($"ALTER DATABASE [{name}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [{name}];");
            var percents = new List<int>();
            await session.RestoreAsync(RestorePlan.BuildRestoreBatches(name, sets), new SyncProgress(percents.Add), token);
            Assert.Equal(100, percents[^1]);
            Assert.Contains(percents, percent => percent is > 0 and < 100);
            Assert.Equal("3|ONLINE", await Scalar(
                $"SELECT CONCAT((SELECT COUNT(*) FROM [{name}].dbo.t), '|', (SELECT state_desc FROM sys.databases WHERE name = N'{name}'))"));

            // P2-012 #8: once the media is overwritten, the second set no longer verifies.
            await Execute($"BACKUP DATABASE [{name}] TO DISK = N'{device}' WITH FORMAT, INIT, COPY_ONLY;");
            var invalid = await session.VerifyAsync(sets[1], token);
            Assert.False(invalid.IsValid);
            Assert.False(string.IsNullOrWhiteSpace(invalid.Message));
            Assert.True((await session.VerifyAsync(sets[0], token)).IsValid);
        }
        finally
        {
            SqlPools.ClearBeforeRollbackImmediate();
            await Execute($"IF DB_ID(N'{name}') IS NOT NULL BEGIN ALTER DATABASE [{name}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [{name}]; END");
        }

        async Task Execute(string sql)
        {
            Exception? error = null;
            await query.ExecuteAsync(sql, batch =>
            {
                if (batch is BatchEvent.Diagnostic { Severity: > 10 } failed)
                    error ??= new InvalidOperationException(failed.Text);
            }, token);
            if (error is not null)
                throw error;
        }

        async Task<string?> Scalar(string sql)
        {
            string? value = null;
            await query.ExecuteAsync(sql, batch =>
            {
                if (batch is BatchEvent.Row row)
                    value = row.Cells[0];
            }, token);
            return value;
        }
    }

    private sealed class SyncProgress(Action<int> report) : IProgress<int>
    {
        public void Report(int value) => report(value);
    }
}
