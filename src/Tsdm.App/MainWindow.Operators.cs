using Tsdm.Core;
using Tsdm.Data;

namespace Tsdm.App;

/// <summary>SQL Server Agent operator commands: New Operator... and Properties (P2-013 §6, Operator Properties).</summary>
public sealed partial class MainWindow
{
    /// <summary>Test hook replacing <see cref="IServerSession.OpenAgentOperatorSessionAsync"/>.</summary>
    internal Func<ObjectExplorerNode, CancellationToken, Task<TaskDialogSession<IAgentOperatorSession>>>? OpenAgentOperatorSession { get; set; }

    private void RegisterAgentOperatorCommands(Localizer language)
    {
        Commands.Global.Register(ObjectExplorerContextMenuBuilder.NewAgentOperatorCommandName,
            () => OpenAgentOperatorDialog(language, operatorName: null), CanOpenAgentAlertDialog);
        Commands.Global.Register(ObjectExplorerContextMenuBuilder.AgentOperatorPropertiesCommandName,
            () => OpenAgentOperatorDialog(language, Explorer.SelectedNode?.ObjectName),
            () => CanOpenAgentAlertDialog() && AgentOperators.IsOperator(Explorer.SelectedNode));
    }

    private void OpenAgentOperatorDialog(Localizer language, string? operatorName)
    {
        if (Explorer.SelectedNode is not { } node || node.ServerRoot.Connection is not { } connection)
            return;

        var serverRoot = node.ServerRoot;
        var dialog = AgentOperatorDialog.Create(
            language,
            ServerName(connection, node),
            connection.Facts.Login,
            operatorName,
            openSession: token =>
            {
                if (OpenAgentOperatorSession is { } customOpen)
                    return customOpen(serverRoot, token);
                if (connection is IServerSession serverSession)
                    return serverSession.OpenAgentOperatorSessionAsync(token);
                throw new NotSupportedException(language["NewQueryConnectError"]);
            },
            onApplied: name => _ = Explorer.RefreshAndSelectOperatorAsync(serverRoot, name));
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
