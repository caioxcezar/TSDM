using Microsoft.Data.SqlClient;
using Tsdm.Core;
using Tsdm.Data;
using Xunit;

namespace Tsdm.IntegrationTests;

public class XEventProfilerIntegrationTests
{
    private const string DropSessionsSql = """
        IF EXISTS (SELECT 1 FROM sys.server_event_sessions WHERE name = N'QuickSessionStandard')
            DROP EVENT SESSION [QuickSessionStandard] ON SERVER;
        IF EXISTS (SELECT 1 FROM sys.server_event_sessions WHERE name = N'QuickSessionTSQL')
            DROP EVENT SESSION [QuickSessionTSQL] ON SERVER;
        """;

    [Theory]
    [InlineData(15417)]
    [InlineData(15422)]
    [InlineData(15425)]
    public async Task P2014_LaunchCreatesAndStartsStandard_StreamsBatches_StopTurnsNodeStopped(int port)
    {
        var token = TestContext.Current.CancellationToken;
        var profile = Profile(port, out var password);
        await ExecuteAsync(profile, password, DropSessionsSql, token);
        try
        {
            await using var session = await ObjectExplorerSession.OpenAsync(
                profile,
                t => SqlConnections.OpenAsync(profile, password, t, pooled: true),
                t => SqlConnections.OpenAsync(profile, password, t, pooled: false),
                token);
            var model = new ObjectExplorerModel();
            var (root, _) = model.ConnectServer(session);

            // P2014 #1: the folder shows Standard and TSQL; neither session exists yet.
            var folder = root.Children.Single(node => node.FolderKind == ObjectExplorerFolderKind.XEventProfiler);
            await model.ExpandNodeAsync(folder);
            Assert.Equal(["Standard", "TSQL"], folder.Children.Select(node => node.Text));
            Assert.All(folder.Children, node => Assert.Equal(ObjectExplorerNodeKind.StoppedEventSession, node.Kind));

            // P2014 #2: Launch creates and starts the session.
            var standard = XEventProfiler.Sessions[0];
            await session.LaunchProfilerSessionAsync(standard, token);
            await model.RefreshNodeAsync(folder);
            Assert.Equal(ObjectExplorerNodeKind.RunningEventSession, folder.Children[0].Kind);
            Assert.Equal(ObjectExplorerNodeKind.StoppedEventSession, folder.Children[1].Kind);

            // Launching a running session again leaves it running.
            await session.LaunchProfilerSessionAsync(standard, token);

            // The ring-buffer feed returns a completed batch with its text and duration, not its own polls.
            var marker = "p38-" + Guid.NewGuid().ToString("N");
            var first = await session.PollEventsAsync(standard.SessionName, 0, token);
            Assert.True(first.IsRunning);
            var lastSequence = first.LastSequence;
            XEventRecord? found = null;
            var polled = new List<XEventRecord>(first.Events);
            for (var attempt = 0; attempt < 30 && found is null; attempt++)
            {
                // The session allows event loss, and parallel tests share its ring buffer, so one batch can go missing.
                await ExecuteAsync(profile, password, $"SELECT '{marker}' AS marker;", token);
                await Task.Delay(XEventProfiler.PollInterval, token);
                var result = await session.PollEventsAsync(standard.SessionName, lastSequence, token);
                Assert.True(result.LastSequence >= lastSequence);
                lastSequence = result.LastSequence;
                polled.AddRange(result.Events);
                found = result.Events.FirstOrDefault(e => e.GetValue("batch_text").Contains(marker, StringComparison.Ordinal));
            }
            Assert.True(found is not null, $"No marker event among {polled.Count} polled events; last sequence {lastSequence}.");
            Assert.Equal("sql_batch_completed", found.Name);
            Assert.True(long.TryParse(found.GetValue("duration"), out _));
            Assert.NotEqual(string.Empty, found.GetValue("session_id"));
            Assert.DoesNotContain(polled, e => e.Fields.Any(f => f.Value.Contains(XEventProfiler.PollMarker, StringComparison.Ordinal)));
            Assert.Equal(polled.Count, polled.Select(e => e.Sequence).Distinct().Count());

            // P2014 #7: Stop Session stops the server session; the icon is stopped after refresh.
            await session.SetSessionStateAsync(standard.SessionName, start: false, token);
            await model.RefreshNodeAsync(folder);
            Assert.Equal(ObjectExplorerNodeKind.StoppedEventSession, folder.Children[0].Kind);
            Assert.False((await session.PollEventsAsync(standard.SessionName, lastSequence, token)).IsRunning);

            // Stopping keeps the session definition (it is not dropped).
            Assert.Equal(1, await ScalarAsync(profile, password,
                "SELECT COUNT(*) FROM sys.server_event_sessions WHERE name = N'QuickSessionStandard';", token));
        }
        finally
        {
            await ExecuteAsync(profile, password, DropSessionsSql, token);
        }
    }

    [Theory]
    [InlineData(15417)]
    [InlineData(15425)]
    public async Task P2014_LaunchAddsRingBufferToAnExistingSessionWithoutOne(int port)
    {
        var token = TestContext.Current.CancellationToken;
        var profile = Profile(port, out var password);
        await ExecuteAsync(profile, password, DropSessionsSql, token);
        try
        {
            await ExecuteAsync(profile, password, """
                CREATE EVENT SESSION [QuickSessionTSQL] ON SERVER ADD EVENT sqlserver.sql_batch_starting;
                ALTER EVENT SESSION [QuickSessionTSQL] ON SERVER STATE = START;
                """, token);
            await using var session = await ObjectExplorerSession.OpenAsync(
                profile,
                t => SqlConnections.OpenAsync(profile, password, t, pooled: true),
                t => SqlConnections.OpenAsync(profile, password, t, pooled: false),
                token);
            Assert.False((await session.PollEventsAsync(XEventProfiler.TsqlSessionName, 0, token)).IsRunning);

            await session.LaunchProfilerSessionAsync(XEventProfiler.Sessions[1], token);

            Assert.True((await session.PollEventsAsync(XEventProfiler.TsqlSessionName, 0, token)).IsRunning);
            Assert.Equal(1, await ScalarAsync(profile, password,
                "SELECT COUNT(*) FROM sys.dm_xe_sessions WHERE name = N'QuickSessionTSQL';", token));
        }
        finally
        {
            await ExecuteAsync(profile, password, DropSessionsSql, token);
        }
    }

    private static ConnectionProfile Profile(int port, out string password)
    {
        var value = Environment.GetEnvironmentVariable("MSSQL_SA_PASSWORD");
        Assert.SkipWhen(string.IsNullOrEmpty(value), "Start the SQL fixtures and export MSSQL_SA_PASSWORD.");
        password = value!;
        return new ConnectionProfile(FormattableString.Invariant($"127.0.0.1,{port}"), "sa") { TrustServerCertificate = true };
    }

    private static async Task ExecuteAsync(ConnectionProfile profile, string password, string sql, CancellationToken token)
    {
        await using var connection = await SqlConnections.OpenAsync(profile, password, token, pooled: false);
        await using var command = new SqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync(token);
    }

    private static async Task<int> ScalarAsync(ConnectionProfile profile, string password, string sql, CancellationToken token)
    {
        await using var connection = await SqlConnections.OpenAsync(profile, password, token, pooled: false);
        await using var command = new SqlCommand(sql, connection);
        return Convert.ToInt32(await command.ExecuteScalarAsync(token), System.Globalization.CultureInfo.InvariantCulture);
    }
}
