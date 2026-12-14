namespace Tsdm.Core;

/// <summary>Client-side counters measured over one query execution (QE-006 §7).</summary>
public sealed record ClientStatistics
{
    public long IduStatements { get; init; }
    public long IduRows { get; init; }
    public long SelectStatements { get; init; }
    public long SelectRows { get; init; }
    public long Transactions { get; init; }
    public long RoundTrips { get; init; }
    public long PacketsSent { get; init; }
    public long PacketsReceived { get; init; }
    public long BytesSent { get; init; }
    public long BytesReceived { get; init; }
    public long ExecutionMilliseconds { get; init; }
    public long ServerWaitMilliseconds { get; init; }
    public long ClientMilliseconds => Math.Max(0, ExecutionMilliseconds - ServerWaitMilliseconds);
}

public sealed record ClientStatisticsTrial(int Number, ClientStatistics Statistics);

/// <summary>The most recent measured executions in one query editor, newest first (OQ-044).</summary>
public sealed class ClientStatisticsHistory
{
    private const int MaximumTrials = 10;
    private readonly List<ClientStatisticsTrial> _trials = [];
    private int _lastNumber;

    public IReadOnlyList<ClientStatisticsTrial> Trials => _trials;

    public void Record(ClientStatistics statistics)
    {
        _trials.Insert(0, new ClientStatisticsTrial(++_lastNumber, statistics));
        if (_trials.Count > MaximumTrials)
            _trials.RemoveAt(MaximumTrials);
    }

    public void Reset()
    {
        _trials.Clear();
        _lastNumber = 0;
    }
}
