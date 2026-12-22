using Tsdm.Core;
using Xunit;

namespace Tsdm.Core.Tests;

public class XEventProfilerTests
{
    [Fact]
    public async Task P2014_1_ConnectedServerShowsXEventProfilerFolderWithStandardAndTsql()
    {
        var model = new ObjectExplorerModel();
        var (root, _) = model.ConnectServer(new StubConnection(new Dictionary<string, XEventSessionState>()));

        var folder = Assert.Single(root.Children, node => node.FolderKind == ObjectExplorerFolderKind.XEventProfiler);
        Assert.Equal("XEvent Profiler", folder.Text);
        Assert.Same(folder, root.Children[^1]);
        Assert.Equal(["Refresh"], ObjectExplorerContextMenuBuilder.Build(folder).Select(item => item.DefaultLabel));

        await model.ExpandNodeAsync(folder);

        Assert.Equal(["Standard", "TSQL"], folder.Children.Select(node => node.Text));
        Assert.Equal([XEventProfiler.StandardSessionName, XEventProfiler.TsqlSessionName],
            folder.Children.Select(node => node.ObjectName));
        Assert.All(folder.Children, node => Assert.False(node.ShowExpander));
    }

    [Theory]
    [InlineData(XEventSessionState.Running, ObjectExplorerNodeKind.RunningEventSession, "xesession.running")]
    [InlineData(XEventSessionState.Stopped, ObjectExplorerNodeKind.StoppedEventSession, "xesession.stopped")]
    [InlineData(XEventSessionState.NotCreated, ObjectExplorerNodeKind.StoppedEventSession, "xesession.stopped")]
    public void P2014_7_SessionNodeIconFollowsServerState(XEventSessionState state, ObjectExplorerNodeKind kind, string icon)
    {
        var states = new Dictionary<string, XEventSessionState>();
        if (state != XEventSessionState.NotCreated)
            states[XEventProfiler.StandardSessionName] = state;

        var standard = XEventProfiler.CreateSessionNodes(states)[0];

        Assert.Equal(kind, standard.Kind);
        Assert.Equal(icon, ObjectExplorerIcons.ResolveKey(standard.Kind, ObjectExplorerIconState.None, _ => { }));
    }

    [Fact]
    public async Task P2014_6_ProfilerSessionMenuHasStopAndBoldLaunchSession()
    {
        var (folder, _) = await ExpandProfilerAsync(new() { [XEventProfiler.StandardSessionName] = XEventSessionState.Running });
        var standard = folder.Children[0];
        var tsql = folder.Children[1];

        var menu = ObjectExplorerContextMenuBuilder.Build(standard);
        Assert.Equal(["Stop Session", "Launch Session", "---", "Refresh"], menu.Select(item => item.DefaultLabel));
        Assert.True(menu[0].IsEnabled);
        Assert.True(menu[1].IsDefault);
        Assert.Equal(XEventProfiler.LaunchSessionCommandName, menu[1].CommandName);
        Assert.Equal(XEventProfiler.StopSessionCommandName, menu[0].CommandName);

        // A session that is not running cannot be stopped.
        Assert.False(ObjectExplorerContextMenuBuilder.Build(tsql)[0].IsEnabled);

        var action = ObjectExplorerContextMenuBuilder.GetDefaultAction(standard);
        Assert.NotNull(action);
        Assert.Equal(ObjectExplorerDefaultActionKind.LaunchSession, action.Kind);
        Assert.Equal(XEventProfiler.LaunchSessionCommandName, action.CommandName);
        Assert.Equal(XEventProfiler.Sessions[0], XEventProfiler.GetDefinition(standard));
    }

    [Fact]
    public async Task P2014_6_ManagementSessionMenuAddsStartAndStopSession()
    {
        var model = new ObjectExplorerModel();
        var (root, _) = model.ConnectServer(new StubConnection([]));
        var management = root.Children.Single(node => node.FolderKind == ObjectExplorerFolderKind.Management);
        await model.ExpandNodeAsync(management);
        var events = management.Children.Single(node => node.FolderKind == ObjectExplorerFolderKind.ExtendedEvents);
        await model.ExpandNodeAsync(events);
        var sessions = events.Children.Single();
        await model.ExpandNodeAsync(sessions);
        var running = sessions.Children.Single(node => node.Text == "system_health");
        var stopped = sessions.Children.Single(node => node.Text == "audit]trail");

        var runningMenu = ObjectExplorerContextMenuBuilder.Build(running);
        Assert.Equal(["Start Session", "Stop Session", "---", "Script Session as", "---", "Refresh"],
            runningMenu.Select(item => item.DefaultLabel));
        Assert.False(runningMenu[0].IsEnabled);
        Assert.True(runningMenu[1].IsEnabled);
        Assert.Contains(runningMenu, item => item.DefaultLabel == "Refresh");

        var stoppedMenu = ObjectExplorerContextMenuBuilder.Build(stopped);
        Assert.True(stoppedMenu[0].IsEnabled);
        Assert.False(stoppedMenu[1].IsEnabled);
        Assert.Null(ObjectExplorerContextMenuBuilder.GetDefaultAction(stopped));
        Assert.Equal("audit]trail", XEventProfiler.GetSessionName(stopped));
        Assert.Equal("ALTER EVENT SESSION [audit]]trail] ON SERVER STATE = START;", XEventProfiler.BuildStateSql("audit]trail", true));
    }

    [Fact]
    public void P2014_9_CreateSqlHasTheStandardEventsAndNoFileTarget()
    {
        var sql = XEventProfiler.BuildCreateSql(XEventProfiler.Sessions[0]);

        Assert.StartsWith("CREATE EVENT SESSION [QuickSessionStandard] ON SERVER", sql, StringComparison.Ordinal);
        foreach (var name in new[] { "sql_batch_completed", "rpc_completed", "login", "logout", "attention", "existing_connection" })
            Assert.Contains($"ADD EVENT sqlserver.{name} (ACTION (sqlserver.client_app_name", sql, StringComparison.Ordinal);
        Assert.Contains("ADD TARGET package0.ring_buffer", sql, StringComparison.Ordinal);
        Assert.DoesNotContain("event_file", sql, StringComparison.Ordinal);
        Assert.Contains("MAX_DISPATCH_LATENCY = 1 SECONDS", sql, StringComparison.Ordinal);
        Assert.Contains("STARTUP_STATE = OFF", sql, StringComparison.Ordinal);

        var launch = XEventProfiler.BuildLaunchSql(XEventProfiler.Sessions[1]);
        Assert.Contains("IF NOT EXISTS (SELECT 1 FROM sys.server_event_sessions WHERE name = N'QuickSessionTSQL')", launch, StringComparison.Ordinal);
        Assert.Contains("ADD EVENT sqlserver.sql_batch_starting", launch, StringComparison.Ordinal);
        Assert.Contains("ALTER EVENT SESSION [QuickSessionTSQL] ON SERVER STATE = START;", launch, StringComparison.Ordinal);
    }

    [Fact]
    public void P2014_9_RingBufferPollReturnsOnlyNewEventsWithTheirFields()
    {
        const string xml = """
            <RingBufferTarget truncated="0" totalEventsProcessed="6" eventCount="4" droppedCount="0">
              <event name="sql_batch_completed" package="sqlserver" timestamp="2026-11-15T14:02:11.120Z">
                <data name="duration"><type name="uint64" package="package0" /><value>1532</value></data>
                <data name="result"><type name="rpc_return_result" package="sqlserver" /><value>0</value><text>OK</text></data>
                <data name="batch_text"><type name="unicode_string" package="package0" /><value>SELECT * FROM dbo.Customers</value></data>
                <action name="client_app_name" package="sqlserver"><type name="unicode_string" package="package0" /><value>TSDM</value></action>
              </event>
              <event name="sql_batch_completed" package="sqlserver" timestamp="2026-11-15T14:02:12.000Z">
                <data name="batch_text"><value>/* TSDM XEvent Profiler poll */ SELECT 1</value></data>
              </event>
              <event name="rpc_completed" package="sqlserver" timestamp="2026-11-15T14:02:12.500Z">
                <data name="statement"><value>exec sp_executesql N'/* TSDM XEvent Profiler poll */ SELECT 1',N'@name nvarchar(128)',@name=N'QuickSessionStandard'</value></data>
              </event>
              <event name="rpc_completed" package="sqlserver" timestamp="2026-11-15T14:02:13.000Z">
                <data name="statement"><value>exec sp_who</value></data>
              </event>
            </RingBufferTarget>
            """;

        var all = XEventProfiler.ParseRingBuffer(xml, 0);
        Assert.True(all.IsRunning);
        Assert.Equal(6, all.LastSequence);
        Assert.Equal(["sql_batch_completed", "rpc_completed"], all.Events.Select(e => e.Name));
        var batch = all.Events[0];
        Assert.Equal(3, batch.Sequence);
        Assert.Equal(6, all.Events[1].Sequence);
        Assert.Equal("1532", batch.GetValue("duration"));
        Assert.Equal("OK", batch.GetValue("result"));
        Assert.Equal("SELECT * FROM dbo.Customers", batch.GetValue("batch_text"));
        Assert.Equal("TSDM", batch.GetValue("client_app_name"));
        Assert.Equal("sql_batch_completed", batch.GetValue("name"));
        Assert.Equal(string.Empty, batch.GetValue("cpu_time"));

        var next = XEventProfiler.ParseRingBuffer(xml, 5);
        Assert.Equal(["rpc_completed"], next.Events.Select(e => e.Name));
        Assert.Empty(XEventProfiler.ParseRingBuffer(xml, 6).Events);

        // A restarted session numbers its events from one again.
        Assert.Equal(2, XEventProfiler.ParseRingBuffer(xml, 900).Events.Count);
        Assert.Empty(XEventProfiler.ParseRingBuffer("<RingBufferTarget totalEventsProcessed=\"0\" />", 0).Events);
        Assert.Empty(XEventProfiler.ParseRingBuffer("not xml", 0).Events);
    }

    [Fact]
    public void P2014_9_TruncatedRingBufferKeepsNumbersAndReturnsOmittedEventsLater()
    {
        // The buffer holds events 11-15; the server returned the three oldest.
        var first = XEventProfiler.ParseRingBuffer(RingBuffer(total: 15, eventCount: 5, 11, 12, 13), 10);
        Assert.Equal([11L, 12L, 13L], first.Events.Select(e => e.Sequence));
        Assert.Equal(["11", "12", "13"], first.Events.Select(e => e.GetValue("batch_text")));
        Assert.Equal(13, first.LastSequence);
        Assert.Equal(0, first.Missed);
        Assert.Equal(2, first.Waiting);

        // Unchanged buffer: nothing is repeated and the omitted events still wait.
        var unchanged = XEventProfiler.ParseRingBuffer(RingBuffer(total: 15, eventCount: 5, 11, 12, 13), first.LastSequence);
        Assert.Empty(unchanged.Events);
        Assert.Equal(13, unchanged.LastSequence);
        Assert.Equal(2, unchanged.Waiting);

        // Older events left, so the omitted ones are returned with their own numbers.
        var later = XEventProfiler.ParseRingBuffer(RingBuffer(total: 16, eventCount: 4, 13, 14, 15, 16), first.LastSequence);
        Assert.Equal(["14", "15", "16"], later.Events.Select(e => e.GetValue("batch_text")));
        Assert.Equal([14L, 15L, 16L], later.Events.Select(e => e.Sequence));
        Assert.Equal(16, later.LastSequence);
        Assert.Equal(0, later.Missed);
        Assert.Equal(0, later.Waiting);
    }

    [Fact]
    public void P2014_9_EventsThatLeftTheRingBufferUnreadAreCountedAsMissed()
    {
        // Events 14-19 were overwritten after the last poll read 13.
        var gap = XEventProfiler.ParseRingBuffer(RingBuffer(total: 24, eventCount: 5, 20, 21, 22), 13);
        Assert.Equal([20L, 21L, 22L], gap.Events.Select(e => e.Sequence));
        Assert.Equal(6, gap.Missed);
        Assert.Equal(2, gap.Waiting);

        // Events from before the first poll, or before a restart, are not missed.
        Assert.Equal(0, XEventProfiler.ParseRingBuffer(RingBuffer(total: 24, eventCount: 5, 20, 21, 22), 0).Missed);
        var restarted = XEventProfiler.ParseRingBuffer(RingBuffer(total: 3, eventCount: 3, 1, 2), 900);
        Assert.Equal([1L, 2L], restarted.Events.Select(e => e.Sequence));
        Assert.Equal(0, restarted.Missed);
        Assert.Equal(2, restarted.LastSequence);
    }

    [Fact]
    public void P2014_9_TruncatedRingBufferWithoutAnyEventDoesNotSkipTheBufferedOnes()
    {
        var result = XEventProfiler.ParseRingBuffer(RingBuffer(total: 15, eventCount: 5), 10);
        Assert.Empty(result.Events);
        Assert.Equal(10, result.LastSequence);
        Assert.Equal(5, result.Waiting);
    }

    /// <summary>Ring-buffer XML whose events carry their own number as <c>batch_text</c>.</summary>
    private static string RingBuffer(long total, long eventCount, params long[] returned) =>
        $"<RingBufferTarget truncated=\"{(returned.Length < eventCount ? 1 : 0)}\" totalEventsProcessed=\"{total}\" eventCount=\"{eventCount}\" droppedCount=\"0\">"
        + string.Concat(returned.Select(number =>
            $"<event name=\"sql_batch_completed\" timestamp=\"2026-11-15T14:02:11.120Z\"><data name=\"batch_text\"><value>{number}</value></data></event>"))
        + "</RingBufferTarget>";

    [Fact]
    public void P2014_7_5_BufferKeepsTheNewestEventsAndCountsDropped()
    {
        var buffer = new XEventEventBuffer(capacity: 2);
        buffer.Append([Event(1), Event(2), Event(3)]);

        Assert.Equal([2L, 3L], buffer.Events.Select(e => e.Sequence));
        Assert.Equal(1, buffer.Dropped);

        buffer.Clear();
        Assert.Empty(buffer.Events);
        Assert.Equal(0, buffer.Dropped);
    }

    private static XEventRecord Event(long sequence) => new(sequence, "login", DateTime.UnixEpoch, []);

    private static async Task<(ObjectExplorerNode Folder, ObjectExplorerModel Model)> ExpandProfilerAsync(
        Dictionary<string, XEventSessionState> states)
    {
        var model = new ObjectExplorerModel();
        var (root, _) = model.ConnectServer(new StubConnection(states));
        var folder = root.Children.Single(node => node.FolderKind == ObjectExplorerFolderKind.XEventProfiler);
        await model.ExpandNodeAsync(folder);
        return (folder, model);
    }

    private sealed class StubConnection(Dictionary<string, XEventSessionState> states) : IObjectExplorerConnection
    {
        public ConnectionProfile Profile { get; } = new("srv01", "sa");
        public ServerFacts Facts { get; } = new("srv01", "16.0.4135", "sa");
        public Task<ServerFacts> RefreshFactsAsync(CancellationToken cancellationToken = default) => Task.FromResult(Facts);

        public Task LoadChildrenAsync(ObjectExplorerNode node, Action<ObjectExplorerNodeDescriptor> onChild,
            CancellationToken cancellationToken = default)
        {
            var children = node.FolderKind switch
            {
                ObjectExplorerFolderKind.XEventProfiler => XEventProfiler.CreateSessionNodes(states),
                ObjectExplorerFolderKind.Management => ObjectExplorerServerCatalog.CreateManagementFolders(),
                ObjectExplorerFolderKind.ExtendedEvents => ObjectExplorerServerCatalog.CreateExtendedEventsFolders(),
                ObjectExplorerFolderKind.EventSessions =>
                [
                    ObjectExplorerServerCatalog.CreateObject("system_health", ObjectExplorerNodeKind.RunningEventSession, 1),
                    ObjectExplorerServerCatalog.CreateObject("audit]trail", ObjectExplorerNodeKind.StoppedEventSession, 2)
                ],
                _ => (IReadOnlyList<ObjectExplorerNodeDescriptor>)[]
            };
            foreach (var child in children)
                onChild(child);
            return Task.CompletedTask;
        }

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
