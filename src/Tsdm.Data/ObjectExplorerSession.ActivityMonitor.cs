namespace Tsdm.Data;

public sealed partial class ObjectExplorerSession : IActivityMonitorSource
{
    /// <summary>Activity Monitor uses its own non-pooled connection (P2-002 §7.1).</summary>
    public async Task<IActivityMonitorSession> OpenActivityMonitorSessionAsync(CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        var connection = await _openQuery(cancellationToken).ConfigureAwait(false);
        return new SqlActivityMonitorSession(connection);
    }
}
