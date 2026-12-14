using Microsoft.Data.SqlClient;
using Tsdm.Core;
using Tsdm.Data;
using Xunit;

namespace Tsdm.IntegrationTests;

public class NewDatabaseIntegrationTests
{
    private static async Task<ObjectExplorerSession> Open(int port, string login = "sa", string? passwordOverride = null)
    {
        string? password = passwordOverride ?? Environment.GetEnvironmentVariable("MSSQL_SA_PASSWORD");
        Assert.SkipWhen(string.IsNullOrEmpty(password), "Start the SQL fixtures and export MSSQL_SA_PASSWORD.");
        var profile = new ConnectionProfile(FormattableString.Invariant($"127.0.0.1,{port}"), login)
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
            var marker = $"tsdm_cancel_marker_{Guid.NewGuid():N}";
            string[] batches = [.. createBatches, $"/* {marker} */ WAITFOR DELAY '00:00:30';"];

            using var cts = CancellationTokenSource.CreateLinkedTokenSource(token);
            var createTask = session.CreateDatabaseAsync(batches, cts.Token);

            // Wait until the post-create batch is executing on SQL Server so CREATE DATABASE has
            // returned and SqlNewDatabaseSession has transitioned into the post-create phase.
            var deadline = DateTime.UtcNow.AddSeconds(15);
            var postCreateRunning = false;
            while (!postCreateRunning && !createTask.IsCompleted && DateTime.UtcNow < deadline)
            {
                await cleanup.ExecuteAsync(
                    $"""
                    SELECT 1
                    FROM sys.dm_exec_requests r
                    CROSS APPLY sys.dm_exec_sql_text(r.sql_handle) t
                    WHERE r.session_id <> @@SPID
                      AND t.text LIKE N'%{marker}%';
                    """,
                    evt =>
                    {
                        if (evt is BatchEvent.Row row && row.Cells.Count > 0 && row.Cells[0] is not null)
                            postCreateRunning = true;
                    },
                    token);
                if (!postCreateRunning && !createTask.IsCompleted)
                    await Task.Delay(50, token);
            }

            Assert.True(postCreateRunning, "Expected the post-create batch to start before cancelling.");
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

    [Theory]
    [InlineData(15417)]
    [InlineData(15422)]
    [InlineData(15425)]
    public async Task DLG005_7_1_And_2_RestrictedCreateDatabaseLoginWithoutModelAccessCanScriptAndCreate(int port)
    {
        var token = TestContext.Current.CancellationToken;
        await using var adminExplorer = await Open(port);
        await using var adminQuery = await adminExplorer.OpenQuerySessionAsync(token);

        var suffix = Guid.NewGuid().ToString("N")[..12];
        var loginName = $"tsdm_creator_{suffix}";
        var loginPassword = $"Tsdm!{suffix}Aa1";
        var dbName = $"tsdm_newdb_restricted_{suffix}";

        try
        {
            await adminQuery.ExecuteAsync(
                $"""
                USE [master];
                CREATE LOGIN [{loginName}] WITH PASSWORD = N'{loginPassword}', CHECK_POLICY = OFF;
                CREATE USER [{loginName}] FOR LOGIN [{loginName}];
                GRANT CREATE DATABASE TO [{loginName}];
                """,
                _ => { },
                token);

            await using (var restrictedExplorer = await Open(port, loginName, loginPassword))
            {
                await using (var restrictedQuery = await restrictedExplorer.OpenQuerySessionAsync(token))
                {
                    int? modelAccess = null;
                    await restrictedQuery.ExecuteAsync(
                        "SELECT HAS_DBACCESS(N'model');",
                        evt =>
                        {
                            if (evt is BatchEvent.Row row && row.Cells.Count > 0 && row.Cells[0] is not null)
                                modelAccess = Convert.ToInt32(row.Cells[0], System.Globalization.CultureInfo.InvariantCulture);
                        },
                        token);
                    Assert.Equal(0, modelAccess);
                }

                var taskSession = await restrictedExplorer.OpenNewDatabaseSessionAsync(token);
                await using var session = taskSession.Connection;

                // Simulate TaskDialogWindow loading General and Options before Script / OK.
                var defaults = await session.LoadDefaultsAsync(token);
                var optionsSnapshot = await session.LoadOptionsAsync(token);

                var model = new NewDatabaseModel();
                model.ApplyDefaults(defaults);
                model.DatabaseName = dbName;

                var options = new DatabasePropertiesOptionsModel(key => key);
                options.Load(NewDatabaseModel.CreateInitialOptionsSnapshot(optionsSnapshot));
                Assert.Null(options.Validate());

                var filegroups = new DatabasePropertiesFilegroupsModel();
                filegroups.Load(model.CreateInitialFilegroupsSnapshot());

                var script = model.BuildScript(options, filegroups);
                Assert.Contains($"CREATE DATABASE [{dbName}]", script, StringComparison.Ordinal);
                Assert.DoesNotContain("ALTER DATABASE", script, StringComparison.Ordinal);

                var batches = model.BuildBatches(options, filegroups);
                await session.CreateDatabaseAsync(batches, token);
            }

            bool created = false;
            await adminQuery.ExecuteAsync(
                $"SELECT 1 FROM sys.databases WHERE name = N'{dbName}';",
                evt =>
                {
                    if (evt is BatchEvent.Row row && row.Cells.Count > 0 && row.Cells[0] is not null)
                        created = true;
                },
                token);
            Assert.True(created, $"Expected database '{dbName}' to be created by restricted login '{loginName}'.");
        }
        finally
        {
            SqlPools.ClearBeforeRollbackImmediate();
            await adminQuery.ExecuteAsync(
                $"""
                USE [master];
                IF DB_ID(N'{dbName}') IS NOT NULL
                BEGIN
                    ALTER DATABASE [{dbName}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE;
                    DROP DATABASE [{dbName}];
                END;
                IF DATABASE_PRINCIPAL_ID(N'{loginName}') IS NOT NULL
                    DROP USER [{loginName}];
                IF SUSER_ID(N'{loginName}') IS NOT NULL
                    DROP LOGIN [{loginName}];
                """,
                _ => { },
                CancellationToken.None);
        }
    }

    [Theory]
    [InlineData(15417)]
    [InlineData(15422)]
    [InlineData(15425)]
    public async Task DLG005_9_CreateDatabaseWithScopedOptionAndReadOnlyAppliesBothOnServer(int port)
    {
        var token = TestContext.Current.CancellationToken;
        await using var explorer = await Open(port);
        await using var verify = await explorer.OpenQuerySessionAsync(token);
        var dbName = $"tsdm_newdb_ro_{Guid.NewGuid():N}";

        try
        {
            var taskSession = await explorer.OpenNewDatabaseSessionAsync(token);
            await using var session = taskSession.Connection;

            var defaults = await session.LoadDefaultsAsync(token);
            var optionsSnapshot = await session.LoadOptionsAsync(token);

            var model = new NewDatabaseModel();
            model.ApplyDefaults(defaults);
            model.DatabaseName = dbName;

            var options = new DatabasePropertiesOptionsModel(key => key);
            options.Load(optionsSnapshot);
            options.SetValue(DatabaseOptionIds.DatabaseReadOnly, "True");
            options.SetValue(DatabaseOptionIds.MaxDop, "2");

            var filegroups = new DatabasePropertiesFilegroupsModel();
            filegroups.Load(model.CreateInitialFilegroupsSnapshot());

            var batches = model.BuildBatches(options, filegroups);
            await session.CreateDatabaseAsync(batches, token);

            var propsTask = await explorer.OpenDatabasePropertiesSessionAsync(dbName, token);
            await using var propsSession = propsTask.Connection;
            var createdOptions = await propsSession.LoadOptionsAsync(token);

            Assert.Equal("True", createdOptions.Options[DatabaseOptionIds.DatabaseReadOnly]);
            Assert.Equal("2", createdOptions.Options[DatabaseOptionIds.MaxDop]);
        }
        finally
        {
            SqlPools.ClearBeforeRollbackImmediate();
            await verify.ExecuteAsync(
                $"""
                IF DB_ID(N'{dbName}') IS NOT NULL
                BEGIN
                    ALTER DATABASE [{dbName}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE;
                    DROP DATABASE [{dbName}];
                END;
                """,
                _ => { },
                CancellationToken.None);
        }
    }

    [Theory]
    [InlineData(15417)]
    [InlineData(15422)]
    [InlineData(15425)]
    public async Task DLG005_9_CreateDatabaseWithBrokerDisabledEmitsDisableBrokerAndPersistsOnServer(int port)
    {
        var token = TestContext.Current.CancellationToken;
        await using var explorer = await Open(port);
        await using var verify = await explorer.OpenQuerySessionAsync(token);
        var dbName = $"tsdm_newdb_nobroker_{Guid.NewGuid():N}";

        try
        {
            var taskSession = await explorer.OpenNewDatabaseSessionAsync(token);
            await using var session = taskSession.Connection;

            var defaults = await session.LoadDefaultsAsync(token);
            var optionsSnapshot = await session.LoadOptionsAsync(token);
            Assert.Equal("True", optionsSnapshot.Options[DatabaseOptionIds.BrokerEnabled]);

            var model = new NewDatabaseModel();
            model.ApplyDefaults(defaults);
            model.DatabaseName = dbName;

            var options = new DatabasePropertiesOptionsModel(key => key);
            options.Load(optionsSnapshot);
            Assert.Equal("True", options.Value(DatabaseOptionIds.BrokerEnabled));
            options.SetValue(DatabaseOptionIds.BrokerEnabled, "False");

            var filegroups = new DatabasePropertiesFilegroupsModel();
            filegroups.Load(model.CreateInitialFilegroupsSnapshot());

            var script = model.BuildScript(options, filegroups);
            Assert.Contains($"ALTER DATABASE [{dbName}] SET DISABLE_BROKER", script, StringComparison.Ordinal);

            var batches = model.BuildBatches(options, filegroups);
            Assert.Contains($"ALTER DATABASE [{dbName}] SET DISABLE_BROKER WITH NO_WAIT;", batches);

            await session.CreateDatabaseAsync(batches, token);

            int? isBrokerEnabled = null;
            await verify.ExecuteAsync(
                $"SELECT CAST(is_broker_enabled AS int) FROM sys.databases WHERE name = N'{dbName}';",
                evt =>
                {
                    if (evt is BatchEvent.Row row && row.Cells.Count > 0 && row.Cells[0] is not null)
                        isBrokerEnabled = Convert.ToInt32(row.Cells[0], System.Globalization.CultureInfo.InvariantCulture);
                },
                token);
            Assert.Equal(0, isBrokerEnabled);

            var propsTask = await explorer.OpenDatabasePropertiesSessionAsync(dbName, token);
            await using var propsSession = propsTask.Connection;
            var createdOptions = await propsSession.LoadOptionsAsync(token);
            Assert.Equal("False", createdOptions.Options[DatabaseOptionIds.BrokerEnabled]);
        }
        finally
        {
            SqlPools.ClearBeforeRollbackImmediate();
            await verify.ExecuteAsync(
                $"""
                IF DB_ID(N'{dbName}') IS NOT NULL
                BEGIN
                    ALTER DATABASE [{dbName}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE;
                    DROP DATABASE [{dbName}];
                END;
                """,
                _ => { },
                CancellationToken.None);
        }
    }
}
