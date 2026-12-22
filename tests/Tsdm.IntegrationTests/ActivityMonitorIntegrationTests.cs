using Microsoft.Data.SqlClient;
using Tsdm.Core;
using Tsdm.Data;
using Xunit;

namespace Tsdm.IntegrationTests;

public class ActivityMonitorIntegrationTests
{
    private static string Password()
    {
        var password = Environment.GetEnvironmentVariable("MSSQL_SA_PASSWORD");
        Assert.SkipWhen(string.IsNullOrEmpty(password), "Start the SQL fixtures and export MSSQL_SA_PASSWORD.");
        return password!;
    }

    private static Task<ObjectExplorerSession> Open(int port, string login, string password)
    {
        var profile = new ConnectionProfile(FormattableString.Invariant($"127.0.0.1,{port}"), login)
        {
            TrustServerCertificate = true
        };
        return ObjectExplorerSession.OpenAsync(
            profile,
            token => SqlConnections.OpenAsync(profile, password, token, pooled: true),
            token => SqlConnections.OpenAsync(profile, password, token, pooled: false),
            TestContext.Current.CancellationToken);
    }

    [Theory]
    [InlineData(15417)]
    [InlineData(15422)]
    [InlineData(15425)]
    public async Task P2002_2_OverviewSampleReadsEngineCountersOnItsOwnConnection(int port)
    {
        var token = TestContext.Current.CancellationToken;
        await using var explorer = await Open(port, "sa", Password());
        await using var monitor = await explorer.OpenActivityMonitorSessionAsync(token);
        Assert.True(await monitor.HasViewServerStateAsync(token));

        var first = await monitor.ReadOverviewAsync(token);
        await using (var query = await explorer.OpenQuerySessionAsync(token))
        {
            for (var batch = 0; batch < 5; batch++)
                await query.ExecuteAsync("SELECT 1;", _ => { }, token);
        }
        var second = await monitor.ReadOverviewAsync(token);

        Assert.InRange(first.ProcessorPercent, 0, 100);
        Assert.True(first.WaitingTasks >= 0);
        Assert.True(first.DatabaseIoBytes > 0);
        Assert.True(first.BatchRequests > 0);
        Assert.True(second.BatchRequests > first.BatchRequests);
        // DatabaseIoBytes sums every database file, so it drops when a parallel test drops a database;
        // the Overview plots such a drop as 0 (ActivityMonitorOverview.Add).
        Assert.True(second.DatabaseIoBytes > 0);
    }

    [Theory]
    [InlineData(15417)]
    [InlineData(15422)]
    [InlineData(15425)]
    public async Task P2002_7_LoginWithoutViewServerStateIsDetected(int port)
    {
        var token = TestContext.Current.CancellationToken;
        await using var admin = await Open(port, "sa", Password());
        await using var query = await admin.OpenQuerySessionAsync(token);
        var login = $"tsdm_am_{Guid.NewGuid():N}"[..20];
        var password = $"Am!{Guid.NewGuid():N}";
        await query.ExecuteAsync($"CREATE LOGIN [{login}] WITH PASSWORD = N'{password}', CHECK_POLICY = OFF;", _ => { }, token);
        try
        {
            await using (var explorer = await Open(port, login, password))
            await using (var monitor = await explorer.OpenActivityMonitorSessionAsync(token))
            {
                Assert.False(await monitor.HasViewServerStateAsync(token));
                await Assert.ThrowsAsync<SqlException>(() => monitor.ReadOverviewAsync(token));
            }
            // Clear only this login's pool: ClearAllPools would also empty the pools of tests running
            // in parallel, such as SH002_CloseIdleConnections, which asserts pool reuse.
            var profile = new ConnectionProfile(FormattableString.Invariant($"127.0.0.1,{port}"), login)
            {
                TrustServerCertificate = true
            };
            using var poolKey = new SqlConnection(SqlConnections.BuildOptions(profile, password, pooled: true).ConnectionString);
            SqlConnection.ClearPool(poolKey);
        }
        finally
        {
            await query.ExecuteAsync(
                $"""
                DECLARE @kill nvarchar(max) = N'';
                SELECT @kill += N'KILL ' + CONVERT(nvarchar(10), session_id) + N';'
                FROM sys.dm_exec_sessions WHERE login_name = N'{login}';
                EXEC (@kill);
                DROP LOGIN [{login}];
                """,
                _ => { },
                token);
        }
    }

    [Theory]
    [InlineData(15417)]
    [InlineData(15422)]
    [InlineData(15425)]
    public async Task P2002_3_5_ProcessesListBlockingChainDetailsAndKillTerminatesTheSession(int port)
    {
        var token = TestContext.Current.CancellationToken;
        await using var explorer = await Open(port, "sa", Password());
        await using var monitor = await explorer.OpenActivityMonitorSessionAsync(token);
        var own = await monitor.ReadOwnSessionIdAsync(token);
        var table = $"##tsdm_am_{Guid.NewGuid():N}";
        await using var holder = await explorer.OpenQuerySessionAsync(token);
        await using var waiter = await explorer.OpenQuerySessionAsync(token);
        await holder.ExecuteAsync($"CREATE TABLE [{table}] (id int); INSERT [{table}] VALUES (1);", _ => { }, token);
        await holder.ExecuteAsync($"BEGIN TRAN; UPDATE [{table}] SET id = 2;", _ => { }, token);
        var killed = false;
        var blocked = Task.Run(() => waiter.ExecuteAsync($"SELECT id FROM [{table}];", _ => { }, token), token);
        try
        {
            IReadOnlyList<ActivityMonitorProcess> rows = [];
            for (var attempt = 0; attempt < 50; attempt++)
            {
                rows = await monitor.ReadProcessesAsync(token);
                if (rows.Any(row => row.SessionId == waiter.Spid && row.BlockedBy == holder.Spid))
                    break;
                await Task.Delay(100, token);
            }

            var me = Assert.Single(rows, row => row.SessionId == own);
            Assert.True(me.IsUserProcess);
            Assert.Equal("sa", me.Login);
            Assert.Equal("RUNNING", me.TaskState);
            Assert.Contains(rows, row => !row.IsUserProcess);
            var waiting = Assert.Single(rows, row => row.SessionId == waiter.Spid);
            Assert.Equal(holder.Spid, waiting.BlockedBy);
            Assert.Equal("SUSPENDED", waiting.TaskState);
            Assert.StartsWith("LCK_M_", waiting.WaitType, StringComparison.Ordinal);
            Assert.Equal("master", waiting.Database);
            var head = Assert.Single(rows, row => row.SessionId == holder.Spid);
            Assert.True(head.IsHeadBlocker);
            Assert.Null(head.BlockedBy);
            Assert.Equal(new[] { holder.Spid, waiter.Spid }.Order(), ActivityMonitorProcesses.BlockingChain(rows, waiter.Spid).Select(row => row.SessionId).Order());

            // P2-002 §7.1: Details and Kill share the monitor connection with the background refresh. Started while
            // a refresh is running, they wait for it instead of failing with "connection busy".
            var refreshing = Task.WhenAll(monitor.ReadProcessesAsync(token), monitor.ReadOverviewAsync(token));
            var details = monitor.ReadLastBatchAsync(holder.Spid, token);
            await refreshing;
            Assert.Contains($"UPDATE [{table}]", await details, StringComparison.Ordinal);
            Assert.Equal("ActivityMonitorKillOwnSession", ActivityMonitorProcesses.KillRefusal(me, own));

            refreshing = Task.WhenAll(monitor.ReadProcessesAsync(token), monitor.ReadOverviewAsync(token));
            var kill = monitor.KillAsync(holder.Spid, token);
            await refreshing;
            await kill;
            killed = true;
            // The waiter has no lock timeout, so it finishes only once the kill rolled back the holder's lock.
            // The holder's session id is not checked afterwards: a parallel test's connection can reuse it.
            await blocked.WaitAsync(TimeSpan.FromSeconds(30), token);
            var after = await monitor.ReadProcessesAsync(token);
            Assert.DoesNotContain(after, row => row.SessionId == waiter.Spid && row.BlockedBy == holder.Spid);
        }
        finally
        {
            // Release the lock even when an assertion failed, so disposing the waiter cannot hang. Once the
            // holder is killed its session id can belong to a parallel test, so it is never killed twice.
            if (!killed)
            {
                try { await monitor.KillAsync(holder.Spid, token); } catch (SqlException) { }
            }
            await blocked.WaitAsync(TimeSpan.FromSeconds(30), token);
            await waiter.ExecuteAsync($"IF OBJECT_ID(N'tempdb..{table}') IS NOT NULL DROP TABLE [{table}];", _ => { }, token);
        }
    }

    [Theory]
    [InlineData(15417)]
    [InlineData(15422)]
    [InlineData(15425)]
    public async Task P2002_WaitsDataFileIoAndExpensiveQueriesReadFromSqlServer(int port)
    {
        var token = TestContext.Current.CancellationToken;
        await using var explorer = await Open(port, "sa", Password());
        await using var monitor = await explorer.OpenActivityMonitorSessionAsync(token);
        var now = DateTimeOffset.UtcNow;

        // 1. Resource Waits
        var waitsTracker = new ActivityMonitorWaitsTracker();
        var waitRows1 = waitsTracker.Add(now, await monitor.ReadResourceWaitsAsync(token));
        Assert.NotEmpty(waitRows1);
        Assert.All(waitRows1, row => Assert.True(row.CumulativeWaitTimeSec >= 0));
        var waitRows2 = waitsTracker.Add(now.AddSeconds(10), await monitor.ReadResourceWaitsAsync(token));
        Assert.NotEmpty(waitRows2);

        // 2. Data File I/O
        var ioTracker = new ActivityMonitorDataFileIoTracker();
        var ioRows1 = ioTracker.Add(now, await monitor.ReadDataFileIoAsync(token));
        Assert.Contains(ioRows1, row => row.Database.Equals("master", StringComparison.OrdinalIgnoreCase) && !string.IsNullOrEmpty(row.FileName));
        Assert.Contains(ioRows1, row => row.Database.Equals("tempdb", StringComparison.OrdinalIgnoreCase));
        var ioRows2 = ioTracker.Add(now.AddSeconds(10), await monitor.ReadDataFileIoAsync(token));
        // Total file count can change while parallel tests create or drop temporary databases,
        // so verify stable system databases and non-negative delta rates on the second sample.
        Assert.Contains(ioRows2, row => row.Database.Equals("master", StringComparison.OrdinalIgnoreCase) && !string.IsNullOrEmpty(row.FileName));
        Assert.Contains(ioRows2, row => row.Database.Equals("tempdb", StringComparison.OrdinalIgnoreCase));
        Assert.All(ioRows2, row =>
        {
            Assert.True(row.MbPerSecRead >= 0);
            Assert.True(row.MbPerSecWritten >= 0);
            Assert.True(row.ResponseTimeMs >= 0);
        });

        // 3. Recent Expensive Queries (excludes monitor's own queries and fetches Showplan XML)
        var marker = $"tsdm_p10_{Guid.NewGuid():N}";
        await using (var query = await explorer.OpenQuerySessionAsync(token))
        {
            await query.ExecuteAsync($"SELECT /* {marker} */ COUNT(*) FROM sys.all_objects AS a CROSS JOIN sys.all_objects AS b WHERE a.object_id = b.object_id;", _ => { }, token);
        }
        var recent = await monitor.ReadRecentExpensiveQueriesAsync(token);
        Assert.NotEmpty(recent);
        Assert.DoesNotContain(recent, row => ActivityMonitorExpensiveQueries.IsMonitorQuery(row.QueryText));
        // The rows cover the whole server, so a parallel test can evict a listed plan before it is read, for example by
        // dropping its database. Use the first plan that is still cached.
        string? planXml = null;
        foreach (var row in recent.Where(row => row.PlanHandle is { Length: > 0 }))
        {
            planXml = await monitor.ReadQueryPlanXmlAsync(row.PlanHandle!, token);
            if (!string.IsNullOrWhiteSpace(planXml))
                break;
        }
        Assert.False(string.IsNullOrWhiteSpace(planXml), "No listed query still had a cached plan.");
        var parsedPlan = ExecutionPlan.Parse(planXml!);
        Assert.NotEmpty(parsedPlan.Statements);

        // 4. Active Expensive Queries (shows running user query and excludes monitor's own query)
        await using var runner = await explorer.OpenQuerySessionAsync(token);
        var activeMarker = $"tsdm_p10_active_{Guid.NewGuid():N}";
        var running = Task.Run(() => runner.ExecuteAsync($"WAITFOR DELAY '00:00:05'; /* {activeMarker} */", _ => { }, token), token);
        try
        {
            IReadOnlyList<ActivityMonitorExpensiveQuery> active = [];
            for (var attempt = 0; attempt < 40; attempt++)
            {
                active = await monitor.ReadActiveExpensiveQueriesAsync(token);
                if (active.Any(row => row.SessionId == runner.Spid))
                    break;
                await Task.Delay(100, token);
            }
            var found = Assert.Single(active, row => row.SessionId == runner.Spid);
            Assert.Contains(activeMarker, found.QueryText, StringComparison.Ordinal);
            Assert.True(found.ElapsedTimeMs >= 0);
            Assert.DoesNotContain(active, row => ActivityMonitorExpensiveQueries.IsMonitorQuery(row.QueryText));
        }
        finally
        {
            await running.WaitAsync(TimeSpan.FromSeconds(15), token);
        }
    }
}
