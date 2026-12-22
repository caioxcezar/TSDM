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

    [Theory]
    [InlineData(15417)]
    [InlineData(15422)]
    [InlineData(15425)]
    public async Task P2012_3_4_5_6_7_CopyReplaceCloseConnectionsAndNoRecoveryOnTheServer(int port)
    {
        var token = TestContext.Current.CancellationToken;
        var password = Environment.GetEnvironmentVariable("MSSQL_SA_PASSWORD");
        await using var explorer = await Open(port);
        await using var query = await explorer.OpenQuerySessionAsync(token);
        var source = $"tsdm_rsrc_{Guid.NewGuid():N}";
        var copy = source + "_copy";
        var other = $"tsdm_rdst_{Guid.NewGuid():N}";
        var taskSession = await SqlRestoreDatabaseSession.OpenAsync(explorer, token);
        await using var session = taskSession.Connection;
        var folder = await session.LoadDefaultBackupDirectoryAsync(token);
        var device = ServerPath.Parse(folder)!.Append(folder, source + ".bak");

        try
        {
            await Execute($"""
                CREATE DATABASE [{source}];
                EXEC (N'CREATE TABLE [{source}].dbo.t (id int); INSERT [{source}].dbo.t VALUES (1), (2);');
                BACKUP DATABASE [{source}] TO DISK = N'{device}' WITH FORMAT, INIT;
                CREATE DATABASE [{other}];
                """);

            async Task<RestoreDatabaseModel> Model(string destination)
            {
                var sets = await session.ReadBackupSetsAsync(device, token);
                var model = new RestoreDatabaseModel(source);
                model.SetDevices([(device, sets)]);
                model.SetExistingDatabases(await session.ListDatabasesAsync(token));
                var (data, log) = await session.LoadDefaultFileFoldersAsync(token);
                model.SetDefaultFolders(data, log);
                model.SetFiles(await session.ReadFileListAsync(sets[0], token));
                model.DestinationDatabase = destination;
                return model;
            }

            Task Restore(RestoreDatabaseModel model) => session.RestoreAsync(model.BuildBatches(), new SyncProgress(_ => { }), token);

            // P2-012 #3, #7: a new name with relocated files restores a copy next to the original.
            var copyModel = await Model(copy);
            Assert.False(copyModel.RelocateAllFiles);
            copyModel.RelocateAllFiles = true;
            Assert.Contains("MOVE N'" + source + "' TO", copyModel.BuildScript(), StringComparison.Ordinal);
            await Restore(copyModel);
            Assert.Equal("2|ONLINE|ONLINE", await Scalar(
                $"SELECT CONCAT((SELECT COUNT(*) FROM [{copy}].dbo.t), '|', (SELECT state_desc FROM sys.databases WHERE name = N'{copy}'), '|', (SELECT state_desc FROM sys.databases WHERE name = N'{source}'))"));
            var copyFiles = await Scalar(
                $"SELECT STRING_AGG(physical_name, N'|') WITHIN GROUP (ORDER BY file_id) FROM sys.master_files WHERE database_id = DB_ID(N'{copy}')");
            Assert.Equal(string.Join('|', copyModel.Files.Select(copyModel.RestoreAs)), copyFiles);

            // P2-012 #4: restoring over a different existing database needs REPLACE.
            var overModel = await Model(other);
            var refused = await Assert.ThrowsAnyAsync<Exception>(() => Restore(overModel));
            Assert.Contains("3154", (refused as Microsoft.Data.SqlClient.SqlException)?.Number.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? refused.Message, StringComparison.Ordinal);

            // P2-012 §9: with Close existing connections, a RESTORE that fails still sets the database back to MULTI_USER.
            overModel.CloseExistingConnections = true;
            var refusedAfterClose = await Assert.ThrowsAsync<Microsoft.Data.SqlClient.SqlException>(() =>
                RestorePlan.RunStepsAsync(session, overModel.BuildSteps(), new SyncProgress(_ => { }), null, token));
            Assert.Equal(3154, refusedAfterClose.Number);
            Assert.Equal("MULTI_USER|ONLINE", await Scalar(
                $"SELECT CONCAT(user_access_desc, '|', state_desc) FROM sys.databases WHERE name = N'{other}'"));
            overModel.CloseExistingConnections = false;

            // P2-012 #5: a connection in the database blocks the restore until Close existing connections.
            await using (var user = await SqlConnections.OpenAsync(
                new ConnectionProfile(FormattableString.Invariant($"127.0.0.1,{port}"), "sa") { TrustServerCertificate = true },
                password!, token, pooled: false))
            {
                await user.ChangeDatabaseAsync(other, token);
                overModel.Replace = true;
                var busy = await Assert.ThrowsAsync<Microsoft.Data.SqlClient.SqlException>(() => Restore(overModel));
                Assert.Contains("exclusive access", busy.Message, StringComparison.OrdinalIgnoreCase);

                overModel.CloseExistingConnections = true;
                await Restore(overModel);
                Assert.Equal("2", await Scalar($"SELECT COUNT(*) FROM [{other}].dbo.t"));
            }

            // P2-012 #6: RESTORE WITH NORECOVERY leaves the database Restoring.
            var restoringModel = await Model(other);
            restoringModel.Replace = true;
            restoringModel.RecoveryState = RestoreRecoveryState.NoRecovery;
            await Restore(restoringModel);
            Assert.Equal("RESTORING", await Scalar($"SELECT state_desc FROM sys.databases WHERE name = N'{other}'"));
        }
        finally
        {
            SqlPools.ClearBeforeRollbackImmediate();
            foreach (var database in new[] { source, copy })
                await Execute($"IF DB_ID(N'{database}') IS NOT NULL BEGIN ALTER DATABASE [{database}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [{database}]; END");
            await Execute($"IF DB_ID(N'{other}') IS NOT NULL DROP DATABASE [{other}];");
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

    [Theory]
    [InlineData(15417)]
    [InlineData(15422)]
    [InlineData(15425)]
    public async Task P2012_P32_HistoryPlanAndPointInTimeTimelineRestoreOnTheServer(int port)
    {
        var token = TestContext.Current.CancellationToken;
        await using var explorer = await Open(port);
        await using var query = await explorer.OpenQuerySessionAsync(token);
        var source = $"tsdm_rhist_{Guid.NewGuid():N}";
        var copy = source + "_pit";
        var taskSession = await SqlRestoreDatabaseSession.OpenAsync(explorer, token);
        await using var session = taskSession.Connection;
        var folder = await session.LoadDefaultBackupDirectoryAsync(token);
        var fullDevice = ServerPath.Parse(folder)!.Append(folder, source + "_full.bak");
        var logDevice = ServerPath.Parse(folder)!.Append(folder, source + "_log.trn");

        try
        {
            await Execute($"""
                CREATE DATABASE [{source}];
                ALTER DATABASE [{source}] SET RECOVERY FULL;
                EXEC (N'CREATE TABLE [{source}].dbo.t (id int); INSERT [{source}].dbo.t VALUES (1);');
                BACKUP DATABASE [{source}] TO DISK = N'{fullDevice}' WITH FORMAT, INIT, NAME = N'{source}-Full';
                INSERT [{source}].dbo.t VALUES (2);
                """);
            await WaitForServerClock();

            var targetText = await Scalar("SELECT CONVERT(varchar(19), GETDATE(), 126);");
            Assert.False(string.IsNullOrWhiteSpace(targetText));
            var targetTime = DateTime.ParseExact(targetText!, "yyyy-MM-ddTHH:mm:ss",
                System.Globalization.CultureInfo.InvariantCulture);

            await WaitForServerClock();
            await Execute($"""
                INSERT [{source}].dbo.t VALUES (3);
                BACKUP LOG [{source}] TO DISK = N'{logDevice}' WITH FORMAT, INIT, NAME = N'{source}-Log';
                """);

            // P2-012 §5: Source -> Database lists databases with msdb backup history.
            var historyDatabases = await session.ListBackupHistoryDatabasesAsync(token);
            Assert.Contains(source, historyDatabases);

            // P2-012 §9: ReadBackupHistoryAsync reads backupset + backupmediafamily for the database.
            var history = await session.ReadBackupHistoryAsync(source, token);
            Assert.Equal([RestoreBackupType.Full, RestoreBackupType.TransactionLog], history.Select(set => set.Type));
            Assert.Equal(fullDevice, history[0].DevicePath);
            Assert.Equal(logDevice, history[1].DevicePath);

            // Build history-based plan and apply Timeline point-in-time target.
            var model = new RestoreDatabaseModel(source);
            model.SetExistingDatabases(await session.ListDatabasesAsync(token));
            var (data, log) = await session.LoadDefaultFileFoldersAsync(token);
            model.SetDefaultFolders(data, log);
            model.SetHistoryDatabases(historyDatabases);
            model.SetHistoryBackupSets(source, history);
            model.SetFiles(await session.ReadFileListAsync(history[0], token));
            model.DestinationDatabase = copy;
            model.TargetTime = targetTime;

            Assert.Equal(2, model.CheckedSets.Count);
            Assert.Contains("STOPAT = N'" + targetTime.ToString("yyyy-MM-ddTHH:mm:ss",
                System.Globalization.CultureInfo.InvariantCulture) + "'", model.BuildScript(), StringComparison.Ordinal);

            await session.RestoreAsync(model.BuildBatches(), new SyncProgress(_ => { }), token);

            // Row 1 and 2 existed before targetTime; row 3 was inserted after targetTime and must not be present.
            Assert.Equal("2|ONLINE", await Scalar(
                $"SELECT CONCAT((SELECT COUNT(*) FROM [{copy}].dbo.t), '|', (SELECT state_desc FROM sys.databases WHERE name = N'{copy}'))"));
        }
        finally
        {
            SqlPools.ClearBeforeRollbackImmediate();
            foreach (var database in new[] { source, copy })
                await Execute($"IF DB_ID(N'{database}') IS NOT NULL BEGIN ALTER DATABASE [{database}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [{database}]; END");
        }

        // Backup times and STOPAT compare server times in whole seconds, so the steps must be seconds apart on the
        // server's clock. WAITFOR DELAY alone did not ensure that on SQL Server 2025 in CI.
        async Task WaitForServerClock()
        {
            var start = await Scalar("SELECT CONVERT(varchar(23), GETDATE(), 126);");
            var passed = await Polling.ReadUntilAsync(
                () => Scalar($"SELECT CASE WHEN GETDATE() >= DATEADD(second, 2, CONVERT(datetime, '{start}', 126)) THEN 1 ELSE 0 END;"),
                value => value == "1", token);
            Assert.True(passed == "1", "The server clock did not advance by 2 s.");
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
