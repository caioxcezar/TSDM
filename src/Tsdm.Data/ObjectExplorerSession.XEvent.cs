using System.Data;
using Microsoft.Data.SqlClient;
using Tsdm.Core;

namespace Tsdm.Data;

/// <summary>Extended Events session control for the XEvent Profiler and the Management sessions
/// (P2-014 §6, §7, §9).</summary>
public interface IXEventSessionControl
{
    /// <summary>Creates the profiler session if it does not exist, then starts it (P2-014 §7.1).</summary>
    Task LaunchProfilerSessionAsync(XEventProfilerSessionDefinition definition, CancellationToken cancellationToken = default);

    /// <summary>Starts or stops <paramref name="sessionName"/> on the server (P2-014 §5, §6).</summary>
    Task SetSessionStateAsync(string sessionName, bool start, CancellationToken cancellationToken = default);

    /// <summary>Reads the events added to the session's ring buffer after <paramref name="lastSequence"/>.</summary>
    Task<XEventPollResult> PollEventsAsync(string sessionName, long lastSequence, CancellationToken cancellationToken = default);
}

public sealed partial class ObjectExplorerSession : IXEventSessionControl
{
    private async Task LoadXEventProfilerAsync(
        ObjectExplorerNode node,
        Action<ObjectExplorerNodeDescriptor> onChild,
        CancellationToken cancellationToken)
    {
        await using var connection = await _openPooled(cancellationToken).ConfigureAwait(false);
        await using var command = connection.CreateCommand();
        command.CommandText = XEventProfiler.SessionStatesSql;
        command.Parameters.Add(new SqlParameter("@standard", SqlDbType.NVarChar, 128) { Value = XEventProfiler.StandardSessionName });
        command.Parameters.Add(new SqlParameter("@tsql", SqlDbType.NVarChar, 128) { Value = XEventProfiler.TsqlSessionName });
        var entries = await ReadCatalogEntriesAsync(command, reader => (
            Name: reader.GetString(0),
            State: reader.IsDBNull(1) ? XEventSessionState.Unknown
                : reader.GetBoolean(1) ? XEventSessionState.Running : XEventSessionState.Stopped),
            GetQueryPath(node), cancellationToken).ConfigureAwait(false);
        var states = entries.ToDictionary(entry => entry.Name, entry => entry.State, StringComparer.Ordinal);
        foreach (var descriptor in XEventProfiler.CreateSessionNodes(states))
        {
            cancellationToken.ThrowIfCancellationRequested();
            onChild(descriptor);
        }
    }

    public Task LaunchProfilerSessionAsync(XEventProfilerSessionDefinition definition, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(definition);
        return ExecuteXEventSqlAsync(XEventProfiler.BuildLaunchSql(definition), cancellationToken);
    }

    public Task SetSessionStateAsync(string sessionName, bool start, CancellationToken cancellationToken = default) =>
        ExecuteXEventSqlAsync(XEventProfiler.BuildStateSql(sessionName, start), cancellationToken);

    public async Task<XEventPollResult> PollEventsAsync(string sessionName, long lastSequence, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(sessionName);
        await using var connection = await _openPooled(cancellationToken).ConfigureAwait(false);
        await using var command = connection.CreateCommand();
        command.CommandText = XEventProfiler.PollSql;
        command.Parameters.Add(new SqlParameter("@name", SqlDbType.NVarChar, 128) { Value = sessionName });
        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        if (!await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
            return new XEventPollResult(false, [], lastSequence);
        var xml = reader.IsDBNull(0) ? null : reader.GetString(0);
        return XEventProfiler.ParseRingBuffer(xml, lastSequence);
    }

    private async Task ExecuteXEventSqlAsync(string sql, CancellationToken cancellationToken)
    {
        await using var connection = await _openPooled(cancellationToken).ConfigureAwait(false);
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        await ObjectExplorerQueryLog.RunAsync(_outputLog, null, command,
            async () => await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false),
            cancellationToken).ConfigureAwait(false);
    }
}
