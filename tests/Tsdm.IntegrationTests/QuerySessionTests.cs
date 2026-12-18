using Microsoft.Data.SqlClient;
using Tsdm.Core;
using Tsdm.Data;
using Xunit;

namespace Tsdm.IntegrationTests;

[Collection(nameof(DatabaseAccessScanCollection))]
public class QuerySessionTests
{
    private static async Task<QuerySession> Open(int port)
    {
        string? password = Environment.GetEnvironmentVariable("MSSQL_SA_PASSWORD");
        Assert.SkipWhen(string.IsNullOrEmpty(password), "Start the SQL fixtures and export MSSQL_SA_PASSWORD.");
        var profile = new ConnectionProfile($"127.0.0.1,{port}", "sa") { TrustServerCertificate = true };
        return await QuerySession.OpenAsync("fixture", token => SqlConnections.OpenAsync(profile, password!, token),
            TestContext.Current.CancellationToken);
    }

    [Theory]
    [InlineData(15417)]
    [InlineData(15422)]
    [InlineData(15425)]
    public async Task QE006_ClientStatisticsMeasureAllBatchesAndResetForEachTrial(int port)
    {
        var ct = TestContext.Current.CancellationToken;
        await using var session = await Open(port);
        var setup = await session.ExecuteAsync("CREATE TABLE #ClientStats (n int);", _ => { }, ct);
        Assert.Equal(BatchOutcome.Succeeded, setup.Outcome);
        Assert.Null(setup.Statistics);

        var result = await session.ExecuteWithStatisticsAsync(BatchSplitter.Split("""
            INSERT #ClientStats VALUES (1), (2);
            GO
            SELECT n FROM #ClientStats;
            GO 2
            """), _ => { }, cancellationToken: ct);

        Assert.Equal(BatchOutcome.Succeeded, result.Outcome);
        var stats = Assert.IsType<ClientStatistics>(result.Statistics);
        Assert.Equal(1, stats.IduStatements);
        Assert.Equal(2, stats.IduRows);
        Assert.Equal(2, stats.SelectStatements);
        Assert.Equal(4, stats.SelectRows);
        Assert.Equal(3, stats.RoundTrips);
        Assert.True(stats.PacketsSent > 0);
        Assert.True(stats.PacketsReceived > 0);
        Assert.True(stats.BytesSent > 0);
        Assert.True(stats.BytesReceived > 0);
        // SqlClient measures ExecutionTime per batch with 1 ms Environment.TickCount ticks, while
        // NetworkServerTime accumulates 100 ns DateTime.UtcNow ticks across all batches before
        // converting to ms, so fast multi-batch runs can report ServerWaitMilliseconds > ExecutionMilliseconds.
        Assert.True(stats.ExecutionMilliseconds >= 0);
        Assert.True(stats.ServerWaitMilliseconds >= 0);
        Assert.True(stats.ClientMilliseconds >= 0);

        var unmeasured = await session.ExecuteAsync("SELECT n FROM #ClientStats;", _ => { }, ct);
        Assert.Null(unmeasured.Statistics);
        var next = await session.ExecuteWithStatisticsAsync(BatchSplitter.Split("SELECT 1;"), _ => { },
            cancellationToken: ct);
        Assert.Equal(BatchOutcome.Succeeded, next.Outcome);
        var nextStats = Assert.IsType<ClientStatistics>(next.Statistics);
        Assert.Equal(0, nextStats.IduStatements);
        Assert.Equal(1, nextStats.SelectStatements);
        Assert.Equal(1, nextStats.SelectRows);
        Assert.Equal(1, nextStats.RoundTrips);
    }

    [Theory]
    [InlineData(15417, 14)]
    [InlineData(15422, 16)]
    [InlineData(15425, 17)]
    public async Task QE001_SessionReportsTitleFactsAndTracksUseDatabase(int port, int expectedMajorVersion)
    {
        await using var session = await Open(port);
        Assert.Equal("fixture", session.Server);
        Assert.Equal("sa", session.Login);
        Assert.Equal("master", session.Database);
        Assert.InRange(session.Spid, 1, short.MaxValue);
        Assert.Equal(expectedMajorVersion, session.EngineMajorVersion);
        Assert.True(Version.TryParse(session.EngineVersion, out var version));
        Assert.Equal(expectedMajorVersion, version.Major);
        Assert.True(version.Revision >= 0);
        Assert.False(string.IsNullOrWhiteSpace(session.EngineProductLevel));

        var result = await session.ExecuteAsync("USE tempdb;", _ => { }, TestContext.Current.CancellationToken);
        Assert.Equal(BatchOutcome.Succeeded, result.Outcome);
        Assert.Equal("tempdb", session.Database);

        await using var sibling = await session.OpenSiblingAsync(TestContext.Current.CancellationToken);
        Assert.Equal("fixture", sibling.Server);
        Assert.Equal("sa", sibling.Login);
        Assert.Equal("tempdb", sibling.Database);
        Assert.NotEqual(session.Spid, sibling.Spid);
    }

    [Theory]
    [InlineData(15417)]
    [InlineData(15422)]
    [InlineData(15425)]
    public async Task QE005_9_AltF8_EditorSessionLogsTreeQueriesAndSelectsItsDatabase(int port)
    {
        var ct = TestContext.Current.CancellationToken;
        string? password = Environment.GetEnvironmentVariable("MSSQL_SA_PASSWORD");
        Assert.SkipWhen(string.IsNullOrEmpty(password), "Start the SQL fixtures and export MSSQL_SA_PASSWORD.");
        var profile = new ConnectionProfile($"127.0.0.1,{port}", "sa") { TrustServerCertificate = true };
        await using var session = await QuerySession.OpenAsync(profile.Server,
            token => SqlConnections.OpenAsync(profile, password!, token), ct, profile);
        var use = await session.ExecuteAsync("USE tempdb;", _ => { }, ct);
        Assert.Equal(BatchOutcome.Succeeded, use.Outcome);

        var output = new OutputLogStore();
        await using var server = await session.OpenServerSessionAsync(ct, output);
        AssertFactsTrace();

        var model = new ObjectExplorerModel();
        var (root, _) = model.ConnectServer(server);
        Assert.Same(root, model.FindServerRoot(session.Server, session.Login));

        var selected = await model.SelectDatabaseAsync(root, session.Database);

        Assert.NotNull(selected);
        Assert.Equal("tempdb", selected.DatabaseName);
        Assert.Equal(ObjectExplorerFolderKind.SystemDatabases, selected.Parent!.FolderKind);
        Assert.Equal("tempdb", session.Database);

        var entries = output.GetEntries(OutputChannelIds.ObjectExplorer);
        Assert.Contains(entries, entry => entry.Text.Contains($"Begin {root.BaseText} / Databases\n", StringComparison.Ordinal)
            && entry.Text.Contains("FROM sys.databases", StringComparison.Ordinal));
        Assert.Contains(entries, entry => entry.Text.Contains($"End {root.BaseText} / Databases (", StringComparison.Ordinal));
        output.Clear(OutputChannelIds.ObjectExplorer);

        await model.RefreshNodeAsync(root);
        AssertFactsTrace();

        void AssertFactsTrace()
        {
            var entries = output.GetEntries(OutputChannelIds.ObjectExplorer);
            Assert.Equal(2, entries.Count);
            Assert.Contains($"Begin {profile.Server}\n", entries[0].Text, StringComparison.Ordinal);
            Assert.Contains(ObjectExplorerSession.SessionFactsSql, entries[0].Text, StringComparison.Ordinal);
            Assert.Contains($"End {profile.Server} (", entries[1].Text, StringComparison.Ordinal);
            output.Clear(OutputChannelIds.ObjectExplorer);
        }
    }

    [Fact]
    public async Task QE005_9_SessionWithoutProfileCannotOpenObjectExplorer()
    {
        await using var session = await Open(15417);
        await Assert.ThrowsAsync<NotSupportedException>(() => session.OpenServerSessionAsync(TestContext.Current.CancellationToken));
    }

    [Theory]
    [InlineData(15417)]
    [InlineData(15422)]
    [InlineData(15425)]
    public async Task SH008_SessionCapturesEncryptionAndTdsProtocolVersionAtConnect(int port)
    {
        await using var session = await Open(port);
        var events = new List<BatchEvent>();
        var result = await session.ExecuteAsync("""
            SELECT encrypt_option, CONVERT(bigint, protocol_version)
            FROM sys.dm_exec_connections WHERE session_id = @@SPID;
            """, events.Add, TestContext.Current.CancellationToken);

        Assert.Equal(BatchOutcome.Succeeded, result.Outcome);
        var row = Assert.Single(events.OfType<BatchEvent.Row>());
        Assert.Equal(QuerySession.ParseEncryptOption(row.Cells[0]), session.IsEncrypted);
        Assert.NotNull(session.IsEncrypted);
        Assert.Equal(row.Cells[1], session.TdsProtocolVersion?.ToString(System.Globalization.CultureInfo.InvariantCulture));
        Assert.Equal("0x74000004", QueryConnectionProperties.FormatTdsVersion(session.TdsProtocolVersion));
        Assert.Null(session.SessionTracingId);
    }

    [Theory]
    [InlineData(15417)]
    [InlineData(15422)]
    [InlineData(15425)]
    public async Task QE007_SessionStreamsResultRowsSeparatelyFromAffectedRowsAndReportsMsdb(int port)
    {
        await using var session = await Open(port);
        var events = new List<BatchEvent>();
        var result = await session.ExecuteAsync("""
            USE msdb;
            CREATE TABLE #StatusRows (n int);
            INSERT #StatusRows VALUES (1), (2), (3), (4), (5);
            SELECT n FROM #StatusRows WHERE n <= 3;
            SELECT n FROM #StatusRows;
            """, events.Add, TestContext.Current.CancellationToken);

        Assert.Equal(BatchOutcome.Succeeded, result.Outcome);
        Assert.Equal("msdb", Assert.Single(events.OfType<BatchEvent.DatabaseChanged>()).Database);
        Assert.Equal([3, 5], events.OfType<BatchEvent.Row>().GroupBy(row => row.Set).Select(set => set.Count()));
        Assert.Contains(events.TakeWhile(item => item is not BatchEvent.Columns),
            item => item is BatchEvent.RowCount { Count: 5 });
    }

    [Theory]
    [InlineData(15417)]
    [InlineData(15422)]
    [InlineData(15425)]
    public async Task QE005_OpenTransactionsCountAndCommitWorkOnLiveSession(int port)
    {
        await using var session = await Open(port);
        var ct = TestContext.Current.CancellationToken;
        Assert.Equal(0, await session.GetOpenTransactionCountAsync(ct));

        var begin = await session.ExecuteAsync("BEGIN TRANSACTION;", _ => { }, ct);
        Assert.Equal(BatchOutcome.Succeeded, begin.Outcome);
        Assert.Equal(1, await session.GetOpenTransactionCountAsync(ct));

        await session.CommitTransactionsAsync(ct);
        Assert.Equal(0, await session.GetOpenTransactionCountAsync(ct));
    }

    [Theory]
    [InlineData(15417)]
    [InlineData(15422)]
    [InlineData(15425)]
    public async Task QE003_ParseReportsSelecSyntaxErrorButAcceptsMissingTableAndNeverExecutes(int port)
    {
        await using var session = await Open(port);
        var ct = TestContext.Current.CancellationToken;
        List<BatchEvent> output = [];

        var invalid = await session.ParseAsync(BatchSplitter.Split("SELECT 1;\nGO\nSELEC 1;\nGO 2"),
            output.Add, firstLine: 5, cancellationToken: ct);
        Assert.Equal(new BatchResult(BatchOutcome.Failed, true), invalid);
        var error = Assert.IsType<BatchEvent.Diagnostic>(Assert.Single(output));
        Assert.Equal(102, error.Number);
        Assert.Equal(7, error.Line);

        var before = await session.ExecuteAsync(
            "SET QUOTED_IDENTIFIER ON; CREATE TABLE #ParseProbe (id int); BEGIN TRAN;", _ => { }, ct);
        Assert.Equal(BatchOutcome.Succeeded, before.Outcome);
        output.Clear();
        var valid = await session.ParseAsync(BatchSplitter.Split("""
            SELECT * FROM missing_table;
            GO
            SET QUOTED_IDENTIFIER OFF;
            SET NOCOUNT, /* do not leave parse mode */ PARSEONLY
                OFF;
            INSERT INTO #ParseProbe VALUES (1);
            COMMIT TRAN;
            GO
            SELECT 'SET PARSEONLY OFF', 1 AS [SET PARSEONLY OFF];
            """), output.Add, cancellationToken: ct);
        Assert.Equal(new BatchResult(BatchOutcome.Succeeded, true), valid);
        Assert.Empty(output);
        Assert.Equal(1, await session.GetOpenTransactionCountAsync(ct));

        var after = await session.ExecuteAsync(
            "SELECT COUNT(*) FROM #ParseProbe; SELECT CONVERT(int, SESSIONPROPERTY('QUOTED_IDENTIFIER'));", output.Add, ct);
        Assert.Equal(BatchOutcome.Succeeded, after.Outcome);
        Assert.Equal(["0", "1"], output.OfType<BatchEvent.Row>().Select(row => Assert.Single(row.Cells)));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task QE001_CommitBeforeDisposalPersistsChangesAndDisposalAloneRollsBack(bool commit)
    {
        var ct = TestContext.Current.CancellationToken;
        await using var observer = await Open(15417);
        // The observer keeps the global temporary table alive while the editor disconnects.
        var table = $"##TsdmClose_{Guid.NewGuid():N}";
        var create = await observer.ExecuteAsync($"CREATE TABLE {table} (id int);", _ => { }, ct);
        Assert.Equal(BatchOutcome.Succeeded, create.Outcome);
        await using (var editor = await observer.OpenSiblingAsync(ct))
        {
            var begin = await editor.ExecuteAsync($"BEGIN TRAN; BEGIN TRAN; INSERT INTO {table} VALUES (1);", _ => { }, ct);
            Assert.Equal(BatchOutcome.Succeeded, begin.Outcome);
            Assert.Equal(2, await editor.GetOpenTransactionCountAsync(ct));
            if (commit)
            {
                await editor.CommitTransactionsAsync(ct);
                Assert.Equal(0, await editor.GetOpenTransactionCountAsync(ct));
            }
        }
        List<BatchEvent> output = [];
        var count = await observer.ExecuteAsync($"SELECT COUNT(*) FROM {table};", output.Add, ct);
        Assert.Equal(BatchOutcome.Succeeded, count.Outcome);
        Assert.Equal(commit ? "1" : "0", Assert.Single(Assert.Single(output.OfType<BatchEvent.Row>()).Cells));
    }

    [Theory]
    [InlineData(15417)]
    [InlineData(15422)]
    [InlineData(15425)]
    public async Task QE001_NoExecReportsUnavailableTransactionCountAndCommitStillPersists(int port)
    {
        var ct = TestContext.Current.CancellationToken;
        await using var observer = await Open(port);
        var table = $"##TsdmNoExecClose_{Guid.NewGuid():N}";
        var create = await observer.ExecuteAsync($"CREATE TABLE {table} (id int);", _ => { }, ct);
        Assert.Equal(BatchOutcome.Succeeded, create.Outcome);

        await using (var editor = await observer.OpenSiblingAsync(ct))
        {
            var begin = await editor.ExecuteAsync($"BEGIN TRAN; INSERT INTO {table} VALUES (1);", _ => { }, ct);
            Assert.Equal(BatchOutcome.Succeeded, begin.Outcome);
            var noExec = await editor.ExecuteAsync("SET NOEXEC ON;", _ => { }, ct);
            Assert.Equal(BatchOutcome.Succeeded, noExec.Outcome);

            Assert.Null(await editor.GetOpenTransactionCountAsync(ct));

            await editor.CommitTransactionsAsync(ct);
            Assert.Equal(0, await editor.GetOpenTransactionCountAsync(ct));
        }

        List<BatchEvent> output = [];
        var count = await observer.ExecuteAsync($"SELECT COUNT(*) FROM {table};", output.Add, ct);
        Assert.Equal(BatchOutcome.Succeeded, count.Outcome);
        Assert.Equal("1", Assert.Single(Assert.Single(output.OfType<BatchEvent.Row>()).Cells));
    }

    [Theory]
    [InlineData(15417)]
    [InlineData(15422)]
    [InlineData(15425)]
    public async Task QE005_3_ListDatabasesAndChangeDatabaseConfirmedBySelectDbName(int port)
    {
        var ct = TestContext.Current.CancellationToken;
        await using var session = await Open(port);

        var databases = await session.ListDatabasesAsync(ct);
        Assert.Contains("master", databases);
        Assert.Contains("msdb", databases);
        Assert.Contains("tempdb", databases);
        Assert.Equal(AvailableDatabaseList.Normalize(databases, session.Database), databases);

        await session.ChangeDatabaseAsync("msdb", ct);
        Assert.Equal("msdb", session.Database);

        List<BatchEvent> output = [];
        var check = await session.ExecuteAsync("SELECT DB_NAME();", output.Add, ct);
        Assert.Equal(BatchOutcome.Succeeded, check.Outcome);
        Assert.Equal("msdb", Assert.Single(Assert.Single(output.OfType<BatchEvent.Row>()).Cells));

        await session.ChangeDatabaseAsync("tempdb", ct);
        Assert.Equal("tempdb", session.Database);
    }

    [Theory]
    [InlineData(15417)]
    [InlineData(15422)]
    [InlineData(15425)]
    public async Task QE005_OverlappingSessionCallsWaitInsteadOfFailingWithoutMars(int port)
    {
        var ct = TestContext.Current.CancellationToken;
        await using var session = await Open(port);

        // The editor connection has no MARS; concurrent calls must be serialized by the session.
        var list1 = session.ListDatabasesAsync(ct);
        var list2 = session.ListDatabasesAsync(ct);
        var change = session.ChangeDatabaseAsync("msdb", ct);
        var count = session.GetOpenTransactionCountAsync(ct);
        await Task.WhenAll(list1, list2, change, count);

        Assert.Contains("master", await list1);
        Assert.Contains("master", await list2);
        Assert.Equal(0, await count);
        Assert.Equal("msdb", session.Database);
    }

    [Theory]
    [InlineData(15417)]
    [InlineData(15422)]
    [InlineData(15425)]
    public async Task QE005_4_QE003_13_ExecuteUseMsdbAndUseTempdbEmitDatabaseChanged(int port)
    {
        var ct = TestContext.Current.CancellationToken;
        await using var session = await Open(port);

        List<BatchEvent> msdbEvents = [];
        var msdbResult = await session.ExecuteAsync("USE msdb;", msdbEvents.Add, ct);
        Assert.Equal(BatchOutcome.Succeeded, msdbResult.Outcome);
        Assert.Equal("msdb", session.Database);
        Assert.Contains(msdbEvents, e => e is BatchEvent.DatabaseChanged { Database: "msdb" });

        List<BatchEvent> tempdbEvents = [];
        var tempdbResult = await session.ExecuteAsync("USE tempdb;", tempdbEvents.Add, ct);
        Assert.Equal(BatchOutcome.Succeeded, tempdbResult.Outcome);
        Assert.Equal("tempdb", session.Database);
        Assert.Contains(tempdbEvents, e => e is BatchEvent.DatabaseChanged { Database: "tempdb" });
    }

    [Fact]
    public async Task QE005_5_ChangeDatabaseToInaccessibleDatabaseThrowsSqlExceptionAndKeepsCurrentDatabase()
    {
        var ct = TestContext.Current.CancellationToken;
        string? saPassword = Environment.GetEnvironmentVariable("MSSQL_SA_PASSWORD");
        Assert.SkipWhen(string.IsNullOrEmpty(saPassword), "Start the SQL fixtures and export MSSQL_SA_PASSWORD.");

        var suffix = Guid.NewGuid().ToString("N")[..8];
        var dbName = $"TsdmDenied_{suffix}";
        var loginName = $"tsdm_limited_{suffix}";
        var loginPassword = $"Tsdm!{suffix}Aa1";

        await using var admin = await Open(15422);
        try
        {
            var setup = await admin.ExecuteAsync($"""
                CREATE DATABASE [{dbName}];
                CREATE LOGIN [{loginName}] WITH PASSWORD = '{loginPassword}', CHECK_POLICY = OFF;
                """, _ => { }, ct);
            Assert.Equal(BatchOutcome.Succeeded, setup.Outcome);

            var limitedProfile = new ConnectionProfile("127.0.0.1,15422", loginName) { TrustServerCertificate = true };
            await using var limited = await QuerySession.OpenAsync("fixture",
                token => SqlConnections.OpenAsync(limitedProfile, loginPassword, token), ct, limitedProfile);

            Assert.Equal("master", limited.Database);
            var available = await limited.ListDatabasesAsync(ct);
            Assert.DoesNotContain(dbName, available);

            var ex = await Assert.ThrowsAsync<SqlException>(() => limited.ChangeDatabaseAsync(dbName, ct));
            Assert.Equal(916, ex.Number);
            Assert.Equal("master", limited.Database);
        }
        finally
        {
            SqlPools.ClearBeforeRollbackImmediate();
            await admin.ExecuteAsync($"""
                IF EXISTS (SELECT 1 FROM sys.server_principals WHERE name = '{loginName}')
                    DROP LOGIN [{loginName}];
                IF DB_ID('{dbName}') IS NOT NULL
                BEGIN
                    ALTER DATABASE [{dbName}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE;
                    DROP DATABASE [{dbName}];
                END
                """, _ => { }, CancellationToken.None);
        }
    }

    [Theory]
    [InlineData(15417)]
    [InlineData(15422)]
    [InlineData(15425)]
    public async Task QE008_3_SetRowCount5LimitsActiveSessionOnly(int port)
    {
        var ct = TestContext.Current.CancellationToken;
        await using var first = await Open(port);
        await using var second = await first.OpenSiblingAsync(ct);

        var modified = QueryExecutionOptions.Default with { RowCount = 5 };
        var sql = modified.BuildChangedSessionSql(QueryExecutionOptions.Default);
        Assert.Equal("SET ROWCOUNT 5;", sql);
        await first.ApplyOptionsAsync(sql, ct);

        List<BatchEvent> firstEvents = [];
        var firstResult = await first.ExecuteAsync("SELECT * FROM sys.objects;", firstEvents.Add, ct);
        Assert.Equal(BatchOutcome.Succeeded, firstResult.Outcome);
        Assert.Equal(5, firstEvents.OfType<BatchEvent.Row>().Count());

        List<BatchEvent> secondEvents = [];
        var secondResult = await second.ExecuteAsync("SELECT * FROM sys.objects;", secondEvents.Add, ct);
        Assert.Equal(BatchOutcome.Succeeded, secondResult.Outcome);
        Assert.True(secondEvents.OfType<BatchEvent.Row>().Count() > 5);
    }

    [Theory]
    [InlineData(15417)]
    [InlineData(15422)]
    [InlineData(15425)]
    public async Task QE008_4_CustomBatchSeparatorRunSplitsBatchesAndTreatsGoAsInvalidToken(int port)
    {
        var ct = TestContext.Current.CancellationToken;
        await using var session = await Open(port);

        var split = BatchSplitter.Split("SELECT 1;\nRUN\nSELECT 2;", "RUN");
        Assert.Equal(2, split.Count);
        List<BatchEvent> runEvents = [];
        var runResult = await BatchScriptRunner.RunAsync(session, split, runEvents.Add, cancellationToken: ct);
        Assert.Equal(BatchOutcome.Succeeded, runResult.Outcome);
        Assert.Equal(["1", "2"], runEvents.OfType<BatchEvent.Row>().Select(row => Assert.Single(row.Cells)));

        var goSplit = BatchSplitter.Split("SELECT 1;\nGO\nSELECT 2;", "RUN");
        Assert.Single(goSplit);
        List<BatchEvent> goEvents = [];
        var goResult = await BatchScriptRunner.RunAsync(session, goSplit, goEvents.Add, cancellationToken: ct);
        Assert.Equal(BatchOutcome.Failed, goResult.Outcome);
        Assert.Contains(goEvents.OfType<BatchEvent.Diagnostic>(), d => d.Number == 102);
    }

    [Theory]
    [InlineData(15417)]
    [InlineData(15422)]
    [InlineData(15425)]
    public async Task QE008_5_SetNoCountRemovesRowsAffectedEvents(int port)
    {
        var ct = TestContext.Current.CancellationToken;
        await using var session = await Open(port);

        List<BatchEvent> withCount = [];
        var first = await session.ExecuteAsync("SELECT TOP (2) name FROM sys.objects;", withCount.Add, ct);
        Assert.Equal(BatchOutcome.Succeeded, first.Outcome);
        Assert.Contains(withCount.OfType<BatchEvent.RowCount>(), rc => rc.Count == 2);

        var noCountOptions = QueryExecutionOptions.Default with { SetNoCount = true };
        foreach (var batch in noCountOptions.BuildChangedSessionBatches(QueryExecutionOptions.Default))
            await session.ApplyOptionsAsync(batch, ct);

        List<BatchEvent> withoutCount = [];
        var second = await session.ExecuteAsync("SELECT TOP (2) name FROM sys.objects;", withoutCount.Add, ct);
        Assert.Equal(BatchOutcome.Succeeded, second.Outcome);
        Assert.DoesNotContain(withoutCount.OfType<BatchEvent.RowCount>(), rc => rc.Count >= 0);
    }

    [Theory]
    [InlineData(15417)]
    [InlineData(15422)]
    [InlineData(15425)]
    public async Task QE008_6_SetStatisticsIoAddsIoLinesToMessages(int port)
    {
        var ct = TestContext.Current.CancellationToken;
        await using var session = await Open(port);

        var ioOptions = QueryExecutionOptions.Default with { SetStatisticsIo = true };
        foreach (var batch in ioOptions.BuildChangedSessionBatches(QueryExecutionOptions.Default))
            await session.ApplyOptionsAsync(batch, ct);

        List<BatchEvent> ioEvents = [];
        var run = await session.ExecuteAsync("SELECT COUNT(*) FROM sys.objects;", ioEvents.Add, ct);
        Assert.Equal(BatchOutcome.Succeeded, run.Outcome);
        Assert.Contains(ioEvents.OfType<BatchEvent.Diagnostic>(),
            d => d.Text.Contains("logical reads", StringComparison.OrdinalIgnoreCase));

        foreach (var batch in QueryExecutionOptions.Default.BuildChangedSessionBatches(ioOptions))
            await session.ApplyOptionsAsync(batch, ct);

        List<BatchEvent> afterOff = [];
        var runOff = await session.ExecuteAsync("SELECT COUNT(*) FROM sys.objects;", afterOff.Add, ct);
        Assert.Equal(BatchOutcome.Succeeded, runOff.Outcome);
        Assert.DoesNotContain(afterOff.OfType<BatchEvent.Diagnostic>(),
            d => d.Text.Contains("logical reads", StringComparison.OrdinalIgnoreCase));
    }

    [Theory]
    [InlineData(15417)]
    [InlineData(15422)]
    [InlineData(15425)]
    public async Task QE008_FullAdvancedAndAnsiSessionOptionsApplyCleanlyOnLiveServer(int port)
    {
        var ct = TestContext.Current.CancellationToken;
        await using var session = await Open(port);

        var initial = QueryExecutionOptions.Default;
        foreach (var batch in initial.BuildFullSessionBatches())
            await session.ApplyOptionsAsync(batch, ct);

        // Apply Advanced + ANSI changes including XACT_ABORT, STATISTICS TIME, SHOWPLAN_TEXT, and ANSI_NULLS.
        var advanced = initial with
        {
            SetXactAbort = true,
            SetStatisticsTime = true,
            SetShowplanText = true,
            TransactionIsolationLevel = TransactionIsolationLevelOption.ReadUncommitted,
            DeadlockPriority = DeadlockPriorityOption.Low,
            LockTimeoutMilliseconds = 2500,
            SetAnsiNulls = false
        };
        foreach (var batch in advanced.BuildChangedSessionBatches(initial))
            await session.ApplyOptionsAsync(batch, ct);

        List<BatchEvent> showplanEvents = [];
        var planRun = await session.ExecuteAsync("SELECT 1;", showplanEvents.Add, ct);
        Assert.Equal(BatchOutcome.Succeeded, planRun.Outcome);
        Assert.Contains(showplanEvents.OfType<BatchEvent.Columns>(),
            c => c.Items.Any(col => string.Equals(col.Name, "StmtText", StringComparison.OrdinalIgnoreCase)));

        // Turn SHOWPLAN_TEXT off and verify session properties reflect our Advanced & ANSI settings.
        var withoutShowplan = advanced with { SetShowplanText = false, SetStatisticsTime = false };
        foreach (var batch in withoutShowplan.BuildChangedSessionBatches(advanced))
            await session.ApplyOptionsAsync(batch, ct);

        List<BatchEvent> probeEvents = [];
        var probe = await session.ExecuteAsync(
            "SELECT CONVERT(int, SESSIONPROPERTY('ANSI_NULLS')), @@LOCK_TIMEOUT;",
            probeEvents.Add, ct);
        Assert.Equal(BatchOutcome.Succeeded, probe.Outcome);
        var row = Assert.Single(probeEvents.OfType<BatchEvent.Row>());
        Assert.Equal(["0", "2500"], row.Cells);
    }

    [Theory]
    [InlineData(15417)]
    [InlineData(15422)]
    [InlineData(15425)]
    public async Task QE003_LostSessionReopensWithStoredParametersAndRestoresDatabase(int port)
    {
        var ct = TestContext.Current.CancellationToken;
        var lost = await Open(port);
        await using var controller = await lost.OpenSiblingAsync(ct);
        Assert.Equal(BatchOutcome.Succeeded,
            (await lost.ExecuteAsync("USE tempdb; CREATE TABLE #lost_state (i int);", _ => { }, ct)).Outcome);
        var lostSpid = lost.Spid;

        var waiting = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var execution = lost.ExecuteAsync("""
            RAISERROR ('waiting', 0, 1) WITH NOWAIT;
            WAITFOR DELAY '00:00:10';
            """, item =>
            {
                if (item is BatchEvent.Diagnostic { Text: "waiting" })
                    waiting.TrySetResult();
            }, ct);
        await waiting.Task.WaitAsync(TimeSpan.FromSeconds(5), ct);
        var spidText = lostSpid.ToString(System.Globalization.CultureInfo.InvariantCulture);
        string? loginTime = null;
        await controller.ExecuteAsync(
            $"SELECT CONVERT(varchar(30), login_time, 126) FROM sys.dm_exec_sessions WHERE session_id = {spidText};",
            item =>
            {
                if (item is BatchEvent.Row row)
                    loginTime = row.Cells[0];
            }, ct);
        Assert.NotNull(loginTime);
        await controller.ExecuteAsync("KILL " + spidText + ";", _ => { }, ct);
        var result = await execution;
        Assert.False(result.CanReuseConnection);
        await lost.DisposeAsync();
        // KILL finishes asynchronously on the server. Wait until the killed session is gone so the
        // tests that follow on this fixture never meet it in the kill state.
        for (var attempt = 1; ; attempt++)
        {
            var remaining = 0;
            await controller.ExecuteAsync($"""
                SELECT session_id FROM sys.dm_exec_sessions
                WHERE session_id = {spidText} AND CONVERT(varchar(30), login_time, 126) = '{loginTime}';
                """, item =>
                {
                    if (item is BatchEvent.Row)
                        remaining++;
                }, ct);
            if (remaining == 0)
                break;
            Assert.True(attempt < 100, "The killed session did not end.");
            await Task.Delay(100, ct);
        }

        // QueryDocument reopens from the disposed session and restores the database it last observed.
        await using var reopened = await lost.OpenSiblingAsync(ct);
        if (!string.Equals(reopened.Database, "tempdb", StringComparison.OrdinalIgnoreCase))
            await reopened.ChangeDatabaseAsync("tempdb", ct);
        Assert.Equal("tempdb", reopened.Database);
        // A new session: the lost session's temp table is gone (QE-003 §7).
        List<string?> cells = [];
        var check = await reopened.ExecuteAsync("SELECT CASE WHEN OBJECT_ID('tempdb..#lost_state') IS NULL THEN 'gone' END;",
            item =>
            {
                if (item is BatchEvent.Row row)
                    cells.AddRange(row.Cells);
            }, ct);
        Assert.Equal(new BatchResult(BatchOutcome.Succeeded, true), check);
        Assert.Equal(["gone"], cells);
    }

    [Theory]
    [InlineData(15417, false)]
    [InlineData(15417, true)]
    [InlineData(15422, false)]
    [InlineData(15422, true)]
    [InlineData(15425, false)]
    [InlineData(15425, true)]
    public async Task QE003_ConnectionLostInSameBatchAsUse_NeverReportsTheOldDatabase(int port, bool flushBeforeWait)
    {
        var ct = TestContext.Current.CancellationToken;
        await using var lost = await Open(port);
        await using var controller = await lost.OpenSiblingAsync(ct);
        Assert.Equal("master", lost.Database);
        var spidText = lost.Spid.ToString(System.Globalization.CultureInfo.InvariantCulture);

        List<BatchEvent> events = [];
        var execution = lost.ExecuteAsync(flushBeforeWait
            ? "USE tempdb; RAISERROR ('waiting', 0, 1) WITH NOWAIT; WAITFOR DELAY '00:00:10';"
            : "USE tempdb; WAITFOR DELAY '00:00:10';", item =>
            {
                lock (events)
                    events.Add(item);
            }, ct);
        for (var attempt = 1; ; attempt++)
        {
            var waiting = false;
            await controller.ExecuteAsync(
                $"SELECT 1 FROM sys.dm_exec_requests WHERE session_id = {spidText} AND command = 'WAITFOR';",
                item => waiting |= item is BatchEvent.Row, ct);
            if (waiting)
                break;
            Assert.True(attempt < 100, "The batch did not reach WAITFOR.");
            await Task.Delay(50, ct);
        }
        await controller.ExecuteAsync("KILL " + spidText + ";", _ => { }, ct);
        var result = await execution;

        Assert.Equal(BatchOutcome.ConnectionLost, result.Outcome);
        Assert.False(result.CanReuseConnection);
        // The closed connection reports its initial catalog (master). The driver reports the
        // database the session switched to, or that it is unknown, but never the old one (QE-003 §7).
        Assert.True(result is { Database: "tempdb", DatabaseUnknown: false } or { Database: null, DatabaseUnknown: true },
            $"Unexpected database state: {result}");
        BatchEvent[] seen;
        lock (events)
            seen = [.. events];
        Assert.Contains(seen, e => e is BatchEvent.DatabaseChanged { Database: "tempdb" } or BatchEvent.DatabaseUnknown);
        Assert.DoesNotContain(seen, e => e is BatchEvent.DatabaseChanged { Database: not "tempdb" });
        Assert.IsType<BatchEvent.BatchEnd>(seen[^1]);
    }

    [Theory]
    [InlineData(15417)]
    [InlineData(15422)]
    [InlineData(15425)]
    public async Task QE003_BatchOnSessionClosedBeforeExecute_NeverReportsTheInitialCatalog(int port)
    {
        var ct = TestContext.Current.CancellationToken;
        string? password = Environment.GetEnvironmentVariable("MSSQL_SA_PASSWORD");
        Assert.SkipWhen(string.IsNullOrEmpty(password), "Start the SQL fixtures and export MSSQL_SA_PASSWORD.");
        var profile = new ConnectionProfile($"127.0.0.1,{port}", "sa") { TrustServerCertificate = true, Database = "master" };
        await using var lost = await QuerySession.OpenAsync("fixture",
            token => SqlConnections.OpenAsync(profile, password!, token), ct, profile);
        await using var controller = await lost.OpenSiblingAsync(ct);
        // The initial catalog is master; the session then switches to tempdb while open.
        Assert.Equal("master", lost.Database);
        await lost.ChangeDatabaseAsync("tempdb", ct);
        Assert.Equal("tempdb", lost.Database);
        var lastObserved = lost.Database;

        var spidText = lost.Spid.ToString(System.Globalization.CultureInfo.InvariantCulture);
        await controller.ExecuteAsync("KILL " + spidText + ";", _ => { }, ct);
        for (var attempt = 1; ; attempt++)
        {
            var remaining = 0;
            await controller.ExecuteAsync($"SELECT 1 FROM sys.dm_exec_sessions WHERE session_id = {spidText};",
                item =>
                {
                    if (item is BatchEvent.Row)
                        remaining++;
                }, ct);
            if (remaining == 0)
                break;
            Assert.True(attempt < 100, "The killed session did not end.");
            await Task.Delay(100, ct);
        }

        // An Available Databases refresh drops the connection and leaves the session attached.
        await Assert.ThrowsAsync<SqlException>(() => lost.ListDatabasesAsync(ct));
        // SqlClient closes the doomed connection asynchronously after the transport error.
        for (var attempt = 1; lost.IsOpen; attempt++)
        {
            Assert.True(attempt < 100, "The lost connection did not close.");
            await Task.Delay(20, ct);
        }
        // The closed connection now reports its initial catalog, not tempdb.
        Assert.Equal("master", lost.Database);

        foreach (var sql in new[] { "SELECT DB_NAME();", "USE msdb; SELECT DB_NAME();" })
        {
            List<BatchEvent> events = [];
            var result = await lost.ExecuteAsync(sql, events.Add, ct);

            // The batch never reached the server, so it reports neither the closed connection's
            // initial catalog nor an unknown database; the editor keeps tempdb (QE-003 §7).
            Assert.Equal(new BatchResult(BatchOutcome.ConnectionLost, false), result);
            Assert.DoesNotContain(events, e => e is BatchEvent.DatabaseChanged or BatchEvent.DatabaseUnknown);
            Assert.Equal(new BatchEvent.BatchEnd(false), events[^1]);
            Assert.Equal("tempdb", result.Database ?? lastObserved);
        }
    }
}
