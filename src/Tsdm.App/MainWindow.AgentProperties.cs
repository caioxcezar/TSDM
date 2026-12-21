using Tsdm.Core;
using Tsdm.Data;

namespace Tsdm.App;

/// <summary>SQL Server Agent Properties, Configure Error Logs and Recycle commands (P2-013 §4, §6).</summary>
public sealed partial class MainWindow
{
    /// <summary>Test hook replacing <see cref="IServerSession.OpenAgentPropertiesSessionAsync"/>.</summary>
    internal Func<ObjectExplorerNode, CancellationToken, Task<TaskDialogSession<IAgentPropertiesSession>>>? OpenAgentPropertiesSession { get; set; }

    private void RegisterAgentPropertiesCommands(Localizer language)
    {
        Commands.Global.Register(ObjectExplorerContextMenuBuilder.AgentPropertiesCommandName,
            () => OpenAgentPropertiesDialog(language, configureErrorLogsOnly: false),
            CanOpenAgentPropertiesDialog);
        Commands.Global.Register(ObjectExplorerContextMenuBuilder.ConfigureAgentErrorLogsCommandName,
            () => OpenAgentPropertiesDialog(language, configureErrorLogsOnly: true),
            CanRunAgentErrorLogsCommand);
        Commands.Global.Register(ObjectExplorerContextMenuBuilder.RecycleAgentErrorLogCommandName,
            () => _ = RecycleSelectedAgentErrorLogAsync(language),
            CanRunAgentErrorLogsCommand);
    }

    private bool CanOpenAgentPropertiesDialog() =>
        Explorer.SelectedNode is { FolderKind: ObjectExplorerFolderKind.Agent } node &&
        node.ServerRoot.Connection is not null;

    private bool CanRunAgentErrorLogsCommand() =>
        !_agentJobCommandRunning &&
        Explorer.SelectedNode is { FolderKind: ObjectExplorerFolderKind.AgentErrorLogs } node &&
        node.ServerRoot.Connection is not null;

    internal TaskDialogWindow<IAgentPropertiesSession>? OpenAgentPropertiesDialog(Localizer language, bool configureErrorLogsOnly)
    {
        if (Explorer.SelectedNode is not { } node || node.ServerRoot.Connection is not { } connection)
            return null;

        var serverRoot = node.ServerRoot;
        var serverName = ServerName(connection, node);
        Func<CancellationToken, Task<TaskDialogSession<IAgentPropertiesSession>>> openSession = token =>
        {
            if (OpenAgentPropertiesSession is { } customOpen)
                return customOpen(serverRoot, token);
            if (connection is IServerSession serverSession)
                return serverSession.OpenAgentPropertiesSessionAsync(token);
            throw new NotSupportedException(language["NewQueryConnectError"]);
        };

        var dialog = configureErrorLogsOnly
            ? AgentPropertiesDialog.CreateConfigureErrorLogs(language, serverName, connection.Facts.Login, openSession)
            : AgentPropertiesDialog.Create(language, serverName, connection.Facts.Login, openSession);
        dialog.RequestedThemeVariant = RequestedThemeVariant;
        dialog.OpenScriptInQueryWindow = async (sql, token) =>
        {
            IQuerySession? session = null;
            if (connection is IServerSession serverSession)
                session = await serverSession.OpenQuerySessionAsync(token);
            await OpenScriptQueryAsync(sql, session);
        };
        dialog.Show(this);
        return dialog;
    }

    private async Task RecycleSelectedAgentErrorLogAsync(Localizer language)
    {
        if (!CanRunAgentErrorLogsCommand() ||
            Explorer.SelectedNode is not { FolderKind: ObjectExplorerFolderKind.AgentErrorLogs } folder ||
            folder.ServerRoot.Connection is not { } connection)
            return;

        await RunAgentJobCommandAsync(language, language["ObjectExplorerRecycleAgentErrorLog"], async () =>
        {
            await connection.RecycleAgentErrorLogAsync();
            await Explorer.RefreshNodeAsync(folder);
        });
    }
}
