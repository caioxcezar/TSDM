using Tsdm.Core;

namespace Tsdm.Data;

/// <summary>One connected server of a multi-server query: the registered name shown in <c>Server Name</c> and its
/// session.</summary>
public sealed record MultiServerMember(string Name, IQuerySession Session);

/// <summary>P2-004 §7.7 multi-server query: one editor whose batches run on every server of a registered group, in
/// group order †. Result sets gain a leading <c>Server Name</c> (and optional <c>Login Name</c>) column; with
/// <c>MergeResults</c> the n-th set of every server whose columns match goes into one grid (QE-008 §5). Messages are
/// prefixed with the server name †. Rows are buffered until every server finished the batch.</summary>
public sealed class MultiServerQuerySession : IQuerySession
{
    public const string ServerNameColumn = "Server Name";
    public const string LoginNameColumn = "Login Name";

    /// <summary>The status bar color of a multi-server editor (pink †).</summary>
    public const string StatusColor = "#F4B6C2";

    private readonly IReadOnlyList<MultiServerMember> _members;

    public MultiServerQuerySession(string groupName, IReadOnlyList<MultiServerMember> members)
    {
        ArgumentNullException.ThrowIfNull(members);
        if (members.Count == 0)
            throw new ArgumentException("A multi-server query needs at least one server.", nameof(members));
        GroupName = groupName;
        _members = members;
    }

    public string GroupName { get; }
    public IReadOnlyList<MultiServerMember> Members => _members;

    /// <summary>The group name stands in for the server in the title and the status bar (P2-004 §7.7).</summary>
    public string Server => GroupName;
    public string Login => _members[0].Session.Login;
    public int Spid => 0;
    public string Database => _members[0].Session.Database;
    public string? CustomColor => StatusColor;
    public bool IsOpen => _members.Any(member => member.Session.IsOpen);

    public QueryMultiserverResultOptions? MultiserverOptions { get; set; }

    public int? CommandTimeoutSeconds
    {
        get => _members[0].Session.CommandTimeoutSeconds;
        set
        {
            foreach (var member in _members)
                member.Session.CommandTimeoutSeconds = value;
        }
    }

    public Task<IQuerySession> OpenSiblingAsync(CancellationToken cancellationToken = default) =>
        throw new NotSupportedException("A multi-server query cannot open a sibling session.");

    public Task<IReadOnlyList<string>> ListDatabasesAsync(CancellationToken cancellationToken = default) =>
        _members[0].Session.ListDatabasesAsync(cancellationToken);

    /// <summary>Changes the database on every server; a server without it reports the error.</summary>
    public async Task ChangeDatabaseAsync(string database, CancellationToken cancellationToken = default)
    {
        foreach (var member in _members)
            await member.Session.ChangeDatabaseAsync(database, cancellationToken).ConfigureAwait(false);
    }

    public async Task ApplyOptionsAsync(string sql, CancellationToken cancellationToken = default)
    {
        foreach (var member in _members)
            await member.Session.ApplyOptionsAsync(sql, cancellationToken).ConfigureAwait(false);
    }

    public async Task<int?> GetOpenTransactionCountAsync(CancellationToken cancellationToken = default)
    {
        var total = 0;
        foreach (var member in _members)
            total += await member.Session.GetOpenTransactionCountAsync(cancellationToken).ConfigureAwait(false) ?? 0;
        return total;
    }

    public async Task CommitTransactionsAsync(CancellationToken cancellationToken = default)
    {
        foreach (var member in _members)
            await member.Session.CommitTransactionsAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Runs <paramref name="sql"/> on each server in turn, then publishes the combined result sets, the
    /// prefixed messages and one <see cref="BatchEvent.BatchEnd"/>. A server that fails does not stop the others.</summary>
    public async Task<BatchResult> ExecuteAsync(string sql, Action<BatchEvent> receive, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(receive);
        var options = MultiserverOptions ?? QueryMultiserverResultOptions.Default;
        var runs = new List<(MultiServerMember Member, List<BatchEvent> Events, BatchResult? Result)>();
        foreach (var member in _members)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var events = new List<BatchEvent>();
            BatchResult? result;
            try
            {
                result = await member.Session.ExecuteAsync(sql, events.Add, cancellationToken).ConfigureAwait(false);
            }
            catch (Exception error) when (error is System.Data.Common.DbException or InvalidOperationException or IOException)
            {
                events.Add(new BatchEvent.Diagnostic(0, 16, 1, 0, null, error.Message));
                events.Add(new BatchEvent.BatchEnd(false));
                result = new BatchResult(BatchOutcome.Failed, CanReuseConnection: member.Session.IsOpen);
            }
            runs.Add((member, events, result));
        }

        var success = true;
        foreach (var output in Combine(runs.Select(run => (run.Member, (IReadOnlyList<BatchEvent>)run.Events)).ToList(), options))
        {
            if (output is BatchEvent.BatchEnd end)
            {
                success &= end.Success;
                continue;
            }
            receive(output);
        }
        receive(new BatchEvent.BatchEnd(success));
        var failed = runs.Any(run => run.Result?.Outcome is not BatchOutcome.Succeeded);
        return new BatchResult(failed ? BatchOutcome.Failed : BatchOutcome.Succeeded, CanReuseConnection: true, Database);
    }

    /// <summary>Rewrites the members' events of one batch into the editor's events (QE-008 §5 Multiserver). Sets are
    /// renumbered from 0; a <see cref="BatchEvent.BatchEnd"/> per member is passed through for the caller.</summary>
    public static IReadOnlyList<BatchEvent> Combine(IReadOnlyList<(MultiServerMember Member, IReadOnlyList<BatchEvent> Events)> runs,
        QueryMultiserverResultOptions options)
    {
        ArgumentNullException.ThrowIfNull(runs);
        ArgumentNullException.ThrowIfNull(options);
        var sets = new List<(IReadOnlyList<ResultColumn> Columns, List<IReadOnlyList<string?>> Rows, int Ordinal)>();
        var messages = new List<BatchEvent>();
        foreach (var (member, events) in runs)
        {
            var mine = new Dictionary<int, int>();
            var ordinal = 0;
            foreach (var item in events)
            {
                switch (item)
                {
                    case BatchEvent.Columns columns:
                        var shaped = Shape(columns.Items, options);
                        var target = options.MergeResults
                            ? sets.FindIndex(set => set.Ordinal == ordinal && SameColumns(set.Columns, shaped))
                            : -1;
                        if (target < 0)
                        {
                            sets.Add((shaped, [], ordinal));
                            target = sets.Count - 1;
                        }
                        mine[columns.Set] = target;
                        ordinal++;
                        break;
                    case BatchEvent.Row row when mine.TryGetValue(row.Set, out var index):
                        sets[index].Rows.Add(Prefix(row.Cells, member, options));
                        break;
                    case BatchEvent.Diagnostic diagnostic:
                        messages.Add(diagnostic with { Text = member.Name + ": " + diagnostic.Text });
                        break;
                    case BatchEvent.RowCount or BatchEvent.BatchEnd:
                        messages.Add(item);
                        break;
                    default:
                        // SetEnd is re-issued per combined set; database changes stay per server.
                        break;
                }
            }
        }

        var output = new List<BatchEvent>();
        for (var set = 0; set < sets.Count; set++)
        {
            output.Add(new BatchEvent.Columns(set, sets[set].Columns));
            output.AddRange(sets[set].Rows.Select(cells => new BatchEvent.Row(set, cells)));
            output.Add(new BatchEvent.SetEnd(set));
        }
        output.AddRange(messages);
        return output;
    }

    private static IReadOnlyList<ResultColumn> Shape(IReadOnlyList<ResultColumn> columns, QueryMultiserverResultOptions options)
    {
        var leading = new List<ResultColumn>();
        if (options.InsertServerNameColumn)
            leading.Add(new ResultColumn(ServerNameColumn, "nvarchar", false, 128));
        if (options.InsertLoginNameColumn)
            leading.Add(new ResultColumn(LoginNameColumn, "nvarchar", false, 128));
        return [.. leading, .. columns];
    }

    private static IReadOnlyList<string?> Prefix(IReadOnlyList<string?> cells, MultiServerMember member, QueryMultiserverResultOptions options)
    {
        var leading = new List<string?>();
        if (options.InsertServerNameColumn)
            leading.Add(member.Name);
        if (options.InsertLoginNameColumn)
            leading.Add(member.Session.Login);
        return [.. leading, .. cells];
    }

    private static bool SameColumns(IReadOnlyList<ResultColumn> left, IReadOnlyList<ResultColumn> right) =>
        left.Count == right.Count && left.Zip(right).All(pair => string.Equals(pair.First.Name, pair.Second.Name, StringComparison.OrdinalIgnoreCase));

    public async ValueTask DisposeAsync()
    {
        foreach (var member in _members)
            await member.Session.DisposeAsync().ConfigureAwait(false);
    }
}
