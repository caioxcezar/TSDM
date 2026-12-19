using Tsdm.Core;
using Tsdm.Data;

namespace Tsdm.App;

/// <summary>SQL Server Agent proxy commands: New Proxy... and Properties (P2-013 §6, Proxy Account Properties).</summary>
public sealed partial class MainWindow
{
    /// <summary>Test hook replacing <see cref="IServerSession.OpenAgentProxySessionAsync"/>.</summary>
    internal Func<ObjectExplorerNode, CancellationToken, Task<TaskDialogSession<IAgentProxySession>>>? OpenAgentProxySession { get; set; }

    private void RegisterAgentProxyCommands(Localizer language)
    {
        Commands.Global.Register(ObjectExplorerContextMenuBuilder.NewAgentProxyCommandName,
            () => OpenAgentProxyDialog(language, proxyName: null), CanOpenAgentAlertDialog);
        Commands.Global.Register(ObjectExplorerContextMenuBuilder.AgentProxyPropertiesCommandName,
            () => OpenAgentProxyDialog(language, Explorer.SelectedNode?.ObjectName),
            () => CanOpenAgentAlertDialog() && AgentProxies.IsProxy(Explorer.SelectedNode));
    }

    private void OpenAgentProxyDialog(Localizer language, string? proxyName)
    {
        if (Explorer.SelectedNode is not { } node || node.ServerRoot.Connection is not { } connection)
            return;

        var serverRoot = node.ServerRoot;
        var dialog = AgentProxyDialog.Create(
            language,
            ServerName(connection, node),
            connection.Facts.Login,
            proxyName,
            openSession: token =>
            {
                if (OpenAgentProxySession is { } customOpen)
                    return customOpen(serverRoot, token);
                if (connection is IServerSession serverSession)
                    return serverSession.OpenAgentProxySessionAsync(token);
                throw new NotSupportedException(language["NewQueryConnectError"]);
            },
            onApplied: name => _ = Explorer.RefreshAndSelectProxyAsync(serverRoot, name));
        dialog.RequestedThemeVariant = RequestedThemeVariant;
        dialog.OpenScriptInQueryWindow = async (sql, token) =>
        {
            IQuerySession? session = null;
            if (connection is IServerSession serverSession)
                session = await serverSession.OpenQuerySessionAsync(token);
            await OpenScriptQueryAsync(sql, session);
        };
        dialog.Show(this);
    }
}
