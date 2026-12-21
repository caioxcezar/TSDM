using Microsoft.Data.SqlClient;
using Tsdm.Core;
using Tsdm.Data;
using Xunit;

namespace Tsdm.IntegrationTests;

/// <summary>P2-001 §7.3, §9: sampling a running query's plan and operator counters from a second connection.</summary>
public class LiveQueryStatisticsTests
{
    // Runs for minutes unless canceled: a counted cross join with a single thread, so counters grow steadily.
    private const string LongQuery = """
        SELECT COUNT_BIG(*)
        FROM sys.all_columns AS a CROSS JOIN sys.all_columns AS b CROSS JOIN sys.all_columns AS c
        OPTION (MAXDOP 1);
        """;

    private static async Task<QuerySession> Open(int port, string login = "sa", string? password = null)
    {
        password ??= Environment.GetEnvironmentVariable("MSSQL_SA_PASSWORD");
        Assert.SkipWhen(string.IsNullOrEmpty(password), "Start the SQL fixtures and export MSSQL_SA_PASSWORD.");
        var profile = new ConnectionProfile($"127.0.0.1,{port}", login) { TrustServerCertificate = true };
        return await QuerySession.OpenAsync("fixture", token => SqlConnections.OpenAsync(profile, password!, token),
            TestContext.Current.CancellationToken);
    }

    [Theory]
    [InlineData(15417)]
    [InlineData(15422)]
    [InlineData(15425)]
    public async Task P2001_7_3_SamplingWithoutViewServerStateFailsInsteadOfLookingIdle(int port)
    {
        var ct = TestContext.Current.CancellationToken;
        await using var admin = await Open(port);
        var login = $"tsdm_lqs_{Guid.NewGuid():N}"[..20];
        var password = $"Lq!{Guid.NewGuid():N}";
        await admin.ExecuteAsync($"CREATE LOGIN [{login}] WITH PASSWORD = N'{password}', CHECK_POLICY = OFF;", _ => { }, ct);
        try
        {
            await using (var session = await Open(port, login, password))
            {
                await using var source = session.CreateLiveQueryStatisticsSource();
                // Without the permission the session's request is invisible, so the server's denial on
                // sys.dm_exec_query_profiles is the only signal; it must reach the caller (P2-001 §7.3).
                using var stop = CancellationTokenSource.CreateLinkedTokenSource(ct);
                var running = session.ExecuteWithActualPlanAsync(BatchSplitter.Split(LongQuery), _ => { },
                    collectStatistics: false, cancellationToken: stop.Token);
                try
                {
                    await Task.Delay(LiveQueryStatistics.PollInterval, ct);
                    var error = await Assert.ThrowsAsync<SqlException>(() => source.SampleAsync(session.Spid, ct));
                    Assert.Contains("permission", error.Message, StringComparison.OrdinalIgnoreCase);
                }
                finally
                {
                    await stop.CancelAsync();
                    await running;
                }
            }
        }
        finally
        {
            await admin.ExecuteAsync(
                $"""
                DECLARE @kill nvarchar(max) = N'';
                SELECT @kill += N'KILL ' + CONVERT(nvarchar(10), session_id) + N';'
                FROM sys.dm_exec_sessions WHERE login_name = N'{login}';
                EXEC (@kill);
                DROP LOGIN [{login}];
                """,
                _ => { },
                ct);
        }
    }

    [Theory]
    [InlineData(15417)]
    [InlineData(15422)]
    [InlineData(15425)]
    public async Task P2001_7_3_SamplesTheRunningStatementPlanAndOperatorProgress(int port)
    {
        var ct = TestContext.Current.CancellationToken;
        await using var session = await Open(port);
        await using var source = session.CreateLiveQueryStatisticsSource();

        // An idle session has nothing to sample.
        Assert.Null(await source.SampleAsync(session.Spid, ct));

        using var stop = CancellationTokenSource.CreateLinkedTokenSource(ct);
        var running = session.ExecuteWithActualPlanAsync(BatchSplitter.Split(LongQuery), _ => { },
            collectStatistics: false, cancellationToken: stop.Token);
        var tracker = new LiveQueryStatisticsTracker();
        List<LiveQuerySample> samples = [];
        try
        {
            for (var i = 0; i < 100 && samples.Count(sample => sample.Operators.Any(op => op.Rows > 0)) < 2; i++)
            {
                await Task.Delay(LiveQueryStatistics.PollInterval, ct);
                if (await source.SampleAsync(session.Spid, ct) is { } sample)
                {
                    samples.Add(sample);
                    tracker.Apply(sample);
                }
            }
        }
        finally
        {
            await stop.CancelAsync();
            await running;
        }

        var counted = samples.Where(sample => sample.Operators.Any(op => op.Rows > 0)).ToList();
        Assert.True(counted.Count >= 2, $"Expected two samples with rows; got {samples.Count} samples.");
        // One statement plan, read once and reused for each sample of the same statement.
        Assert.Single(samples.Select(sample => sample.StatementKey).Distinct());
        Assert.Contains("ShowPlanXML", counted[0].PlanXml, StringComparison.Ordinal);
        // The counters keep growing while the statement runs.
        Assert.True(counted[^1].Operators.Sum(op => op.Rows) > counted[0].Operators.Sum(op => op.Rows));

        var plan = tracker.Build();
        Assert.NotNull(plan);
        Assert.True(plan.IsLive);
        var statement = Assert.Single(plan.Statements);
        Assert.Contains("CROSS JOIN", statement.Text, StringComparison.Ordinal);
        var operators = statement.Root!.Flatten().Select(item => item.Operator).ToList();
        Assert.All(operators, op => Assert.NotNull(op.Live));
        Assert.Contains(operators, op => op.Live!.IsRunning && op.Live.Rows > 0);
        Assert.Contains(operators, op => op.PhysicalOperation == "Nested Loops");

        // Once the canceled statement is gone the session samples as idle again.
        LiveQuerySample? after = null;
        for (var i = 0; i < 20; i++)
        {
            after = await source.SampleAsync(session.Spid, ct);
            if (after is null)
                break;
            await Task.Delay(100, ct);
        }
        Assert.Null(after);
    }
}
