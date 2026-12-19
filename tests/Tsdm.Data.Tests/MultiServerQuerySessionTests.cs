using Tsdm.Core;
using Tsdm.Data;
using Xunit;

namespace Tsdm.Data.Tests;

/// <summary>P2-004 §7.7 / QE-008 §5 multi-server result combining (P-15, #169).</summary>
public sealed class MultiServerQuerySessionTests
{
    private static readonly ResultColumn Name = new("name", "nvarchar", false);
    private static readonly ResultColumn Id = new("id", "int", false);

    private sealed class Member(string server, string login, params BatchEvent[] events) : IQuerySession
    {
        public string Server => server;
        public string Login => login;
        public int Spid => 1;
        public string Database => "master";
        public List<string> Executed { get; } = [];
        public int? Timeout { get; private set; }
        public int? CommandTimeoutSeconds { get => Timeout; set => Timeout = value; }

        public Task<IQuerySession> OpenSiblingAsync(CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<BatchResult> ExecuteAsync(string sql, Action<BatchEvent> receive, CancellationToken cancellationToken = default)
        {
            Executed.Add(sql);
            if (server == "down")
                throw new InvalidOperationException("The connection is closed.");
            foreach (var item in events)
                receive(item);
            var success = events.OfType<BatchEvent.BatchEnd>().All(end => end.Success);
            return Task.FromResult(new BatchResult(success ? BatchOutcome.Succeeded : BatchOutcome.Failed, true));
        }

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }

    private static BatchEvent[] Set(params string[] names) =>
    [
        new BatchEvent.Columns(0, [Name]),
        .. names.Select(name => (BatchEvent)new BatchEvent.Row(0, [name])),
        new BatchEvent.SetEnd(0),
        new BatchEvent.RowCount(0, names.Length),
        new BatchEvent.BatchEnd(true)
    ];

    [Fact]
    public async Task P2004_7_7_MergesTheNthSetOfEveryServerWithAServerNameColumn()
    {
        var one = new Member("srv01", "sa", Set("a", "b"));
        var two = new Member("srv02", "app", Set("c"));
        var session = new MultiServerQuerySession("Production", [new("Accounts", one), new("Reports", two)]);
        var events = new List<BatchEvent>();

        var result = await session.ExecuteAsync("SELECT name FROM t;", events.Add, TestContext.Current.CancellationToken);

        Assert.Equal(BatchOutcome.Succeeded, result.Outcome);
        Assert.Equal(["SELECT name FROM t;"], one.Executed);
        Assert.Equal(["SELECT name FROM t;"], two.Executed);
        var columns = Assert.Single(events.OfType<BatchEvent.Columns>());
        Assert.Equal(["Server Name", "name"], columns.Items.Select(column => column.Name));
        Assert.Equal(["Accounts|a", "Accounts|b", "Reports|c"], events.OfType<BatchEvent.Row>().Select(row => string.Join('|', row.Cells)));
        Assert.Single(events.OfType<BatchEvent.SetEnd>());
        Assert.Equal(2, events.OfType<BatchEvent.RowCount>().Count());
        Assert.Equal(new BatchEvent.BatchEnd(true), events[^1]);
        Assert.Single(events.OfType<BatchEvent.BatchEnd>());
        Assert.Equal(("Production", MultiServerQuerySession.StatusColor), (session.Server, session.CustomColor));

        session.CommandTimeoutSeconds = 30;
        Assert.Equal((30, 30), (one.Timeout, two.Timeout));
    }

    [Fact]
    public async Task P2004_7_7_OptionsControlColumnsAndMerging()
    {
        var one = new Member("srv01", "sa", Set("a"));
        var two = new Member("srv02", "app", Set("c"));
        var session = new MultiServerQuerySession("Production", [new("Accounts", one), new("Reports", two)])
        {
            MultiserverOptions = new QueryMultiserverResultOptions { InsertLoginNameColumn = true, MergeResults = false }
        };
        var events = new List<BatchEvent>();

        await session.ExecuteAsync("SELECT 1;", events.Add, TestContext.Current.CancellationToken);

        var sets = events.OfType<BatchEvent.Columns>().ToList();
        Assert.Equal([0, 1], sets.Select(set => set.Set));
        Assert.All(sets, set => Assert.Equal(["Server Name", "Login Name", "name"], set.Items.Select(column => column.Name)));
        Assert.Equal(["0:Accounts|sa|a", "1:Reports|app|c"],
            events.OfType<BatchEvent.Row>().Select(row => row.Set + ":" + string.Join('|', row.Cells)));

        session.MultiserverOptions = new QueryMultiserverResultOptions { InsertServerNameColumn = false };
        events.Clear();
        await session.ExecuteAsync("SELECT 1;", events.Add, TestContext.Current.CancellationToken);
        Assert.Equal(["name"], Assert.Single(events.OfType<BatchEvent.Columns>()).Items.Select(column => column.Name));
    }

    [Fact]
    public void P2004_7_7_SetsWithDifferentColumnsStaySeparate()
    {
        var accounts = new MultiServerMember("Accounts", new Member("srv01", "sa"));
        var reports = new MultiServerMember("Reports", new Member("srv02", "sa"));
        IReadOnlyList<BatchEvent> first =
        [
            new BatchEvent.Columns(0, [Name]), new BatchEvent.Row(0, ["a"]), new BatchEvent.SetEnd(0),
            new BatchEvent.Columns(1, [Id]), new BatchEvent.Row(1, ["1"]), new BatchEvent.SetEnd(1)
        ];
        IReadOnlyList<BatchEvent> second =
        [
            new BatchEvent.Columns(0, [Name, Id]), new BatchEvent.Row(0, ["b", "2"]), new BatchEvent.SetEnd(0),
            new BatchEvent.Columns(1, [new ResultColumn("ID", "int", false)]), new BatchEvent.Row(1, ["3"]), new BatchEvent.SetEnd(1)
        ];

        var output = MultiServerQuerySession.Combine([(accounts, first), (reports, second)], QueryMultiserverResultOptions.Default);

        // Set 0 differs (one vs two columns); set 1 matches case-insensitively and merges.
        Assert.Equal(["Server Name,name", "Server Name,id", "Server Name,name,id"],
            output.OfType<BatchEvent.Columns>().Select(set => string.Join(',', set.Items.Select(column => column.Name))));
        Assert.Equal(["0:Accounts|a", "1:Accounts|1", "1:Reports|3", "2:Reports|b|2"],
            output.OfType<BatchEvent.Row>().Select(row => row.Set + ":" + string.Join('|', row.Cells)));
    }

    [Fact]
    public async Task P2004_7_7_AFailingServerIsReportedAndTheOthersStillRun()
    {
        var down = new Member("down", "sa");
        var up = new Member("srv02", "sa", Set("c"));
        var session = new MultiServerQuerySession("Production", [new("Broken", down), new("Reports", up)]);
        var events = new List<BatchEvent>();

        var result = await session.ExecuteAsync("SELECT 1;", events.Add, TestContext.Current.CancellationToken);

        Assert.Equal(BatchOutcome.Failed, result.Outcome);
        Assert.Contains(events.OfType<BatchEvent.Diagnostic>(), message => message.Text == "Broken: The connection is closed.");
        Assert.Equal(["Reports|c"], events.OfType<BatchEvent.Row>().Select(row => string.Join('|', row.Cells)));
        Assert.Equal(new BatchEvent.BatchEnd(false), events[^1]);
    }
}
