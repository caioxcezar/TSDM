using Tsdm.Core;

namespace Tsdm.Data;

public sealed partial class ObjectExplorerSession
{
    /// <summary>Opens a dedicated task dialog session for Back Up Database (DLG-002 §7.1, P2-011 §9). The dialog
    /// stays interactive and SQL Server reports missing BACKUP DATABASE / BACKUP LOG permission on OK.</summary>
    public async Task<TaskDialogSession<IBackupDatabaseSession>> OpenBackupDatabaseSessionAsync(
        CancellationToken cancellationToken = default)
    {
        var raw = await OpenTaskSessionAsync((_, _) => Task.FromResult(true), cancellationToken).ConfigureAwait(false);
        return new TaskDialogSession<IBackupDatabaseSession>(
            new SqlBackupDatabaseSession(raw.Connection),
            raw.Facts,
            raw.CanAlter);
    }
}
