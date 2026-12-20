using Tsdm.Core;
using Tsdm.Data;

namespace Tsdm.App;

/// <summary>SQL Server Agent alert commands: New Alert..., Properties, Enable, Disable (P2-013 §6, Alert Properties).</summary>
public sealed partial class MainWindow
{
    /// <summary>Test hook replacing <see cref="IServerSession.OpenAgentAlertSessionAsync"/>.</summary>
    internal Func<ObjectExplorerNode, CancellationToken, Task<TaskDialogSession<IAgentAlertSession>>>? OpenAgentAlertSession { get; set; }

    private void RegisterAgentAlertCommands(Localizer language)
    {
        Commands.Global.Register(ObjectExplorerContextMenuBuilder.NewAgentAlertCommandName,
            () => OpenAgentAlertDialog(language, alertName: null), CanOpenAgentAlertDialog);
        Commands.Global.Register(ObjectExplorerContextMenuBuilder.AgentAlertPropertiesCommandName,
            () => OpenAgentAlertDialog(language, Explorer.SelectedNode?.ObjectName),
            () => CanOpenAgentAlertDialog() && AgentAlerts.IsAlert(Explorer.SelectedNode));
        Commands.Global.Register(ObjectExplorerContextMenuBuilder.EnableAgentAlertCommandName,
            () => _ = SetSelectedAgentAlertEnabledAsync(language, enabled: true),
            () => CanRunAgentAlertCommand() && AgentAlerts.IsDisabledAlert(Explorer.SelectedNode));
        Commands.Global.Register(ObjectExplorerContextMenuBuilder.DisableAgentAlertCommandName,
            () => _ = SetSelectedAgentAlertEnabledAsync(language, enabled: false),
            () => CanRunAgentAlertCommand() && !AgentAlerts.IsDisabledAlert(Explorer.SelectedNode));
    }

    private bool CanOpenAgentAlertDialog() =>
        Explorer.SelectedNode is { } node && ObjectExplorerContextMenuBuilder.IsAgentNode(node) && node.ServerRoot.Connection != null;

    private bool CanRunAgentAlertCommand() =>
        !_agentJobCommandRunning && AgentAlerts.IsAlert(Explorer.SelectedNode) && Explorer.SelectedNode!.ServerRoot.Connection != null;

    private void OpenAgentAlertDialog(Localizer language, string? alertName)
    {
        if (Explorer.SelectedNode is not { } node || node.ServerRoot.Connection is not { } connection)
            return;

        var serverRoot = node.ServerRoot;
        var dialog = AgentAlertDialog.Create(
            language,
            ServerName(connection, node),
            connection.Facts.Login,
            alertName,
            openSession: token =>
            {
                if (OpenAgentAlertSession is { } customOpen)
                    return customOpen(serverRoot, token);
                if (connection is IServerSession serverSession)
                    return serverSession.OpenAgentAlertSessionAsync(token);
                throw new NotSupportedException(language["NewQueryConnectError"]);
            },
            onApplied: name => _ = Explorer.RefreshAndSelectAlertAsync(serverRoot, name));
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

    private async Task SetSelectedAgentAlertEnabledAsync(Localizer language, bool enabled)
    {
        if (!CanRunAgentAlertCommand() || Explorer.SelectedNode is not { } node)
            return;

        var title = language[enabled ? "ObjectExplorerEnable" : "ObjectExplorerDisable"];
        await RunAgentJobCommandAsync(language, title, () => Explorer.SetAgentAlertEnabledAsync(node, enabled));
    }
}
