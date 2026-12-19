using Avalonia;
using Tsdm.Core;
using Tsdm.Data;

namespace Tsdm.App;

public sealed partial class MainWindow
{
    /// <summary>Test hook: opens the Back Up Database dialog session for a database node.</summary>
    internal Func<ObjectExplorerNode, CancellationToken, Task<TaskDialogSession<IBackupDatabaseSession>>>? OpenBackupDatabaseSession { get; set; }

    private bool CanOpenBackupDatabase() =>
        Explorer.SelectedNode is { FolderKind: ObjectExplorerFolderKind.Database } node &&
        node.ServerRoot.Connection is not null &&
        ObjectExplorerContextMenuBuilder.CanBackUpDatabase(node);

    /// <summary>database ▸ Tasks ▸ Back Up... (P2-011 §6).</summary>
    internal TaskDialogWindow<IBackupDatabaseSession>? OpenBackupDatabaseDialog()
    {
        if (!CanOpenBackupDatabase() || Explorer.SelectedNode is not { } node ||
            node.ServerRoot.Connection is not { } serverConnection ||
            ObjectExplorerDatabaseAvailability.ResolveDatabaseName(node) is not { } database)
            return null;

        var language = ((DesktopApp)Application.Current!).Language;
        var facts = serverConnection.Facts;
        var serverName = !string.IsNullOrWhiteSpace(facts.Server) ? facts.Server : node.ServerRoot.BaseText;
        var serverRoot = node.ServerRoot;
        var dialog = BackupDatabaseDialog.Create(
            language,
            serverName,
            facts.Login,
            database,
            openSession: token =>
            {
                if (OpenBackupDatabaseSession is { } customOpen)
                    return customOpen(serverRoot, token);
                if (serverConnection is ObjectExplorerSession explorerSession)
                    return explorerSession.OpenBackupDatabaseSessionAsync(token);
                throw new NotSupportedException(language["NewQueryConnectError"]);
            });
        dialog.OpenScriptInQueryWindow = async (sql, _) =>
        {
            IQuerySession? session = null;
            if (serverConnection is IServerSession serverSession)
                session = await serverSession.OpenQuerySessionAsync();
            await OpenScriptQueryAsync(sql, session);
        };
        dialog.RequestedThemeVariant = RequestedThemeVariant;
        dialog.Show(this);
        return dialog;
    }
}
