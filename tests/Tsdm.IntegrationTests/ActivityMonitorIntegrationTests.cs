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
        Assert.True(second.DatabaseIoBytes >= first.DatabaseIoBytes);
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
}
