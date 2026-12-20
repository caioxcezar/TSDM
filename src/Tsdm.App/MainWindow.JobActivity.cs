using Tsdm.Core;

namespace Tsdm.App;

/// <summary>Job Activity Monitor row commands (P2-013 §4): Start Job at Step..., Stop Job, Enable, Disable.</summary>
public sealed partial class MainWindow
{
    private static string AgentServerName(IObjectExplorerConnection connection, ObjectExplorerNode serverRoot) =>
        !string.IsNullOrWhiteSpace(connection.Facts.Server) ? connection.Facts.Server : serverRoot.BaseText;

    private async Task RunJobActivityActionAsync(Localizer language, JobActivityMonitorView view,
        IObjectExplorerConnection connection, string serverName, JobActivityAction action, AgentJobActivityRow row)
    {
        switch (action)
        {
            case JobActivityAction.Start:
                await StartAgentJobAsync(language, connection, serverName, row.Name);
                break;
            case JobActivityAction.Stop:
                await StopAgentJobAsync(language, connection, serverName, row.Name);
                break;
            case JobActivityAction.Enable or JobActivityAction.Disable:
                var enabled = action == JobActivityAction.Enable;
                await RunAgentJobCommandAsync(language, language[enabled ? "ObjectExplorerEnable" : "ObjectExplorerDisable"],
                    () => connection.SetAgentJobEnabledAsync(row.Name, enabled));
                // The Jobs folder shows the disabled icon, so it is refreshed too when it is loaded.
                if (ObjectExplorerModel.FindAgentNode(view.ServerRoot)?.Children
                        .FirstOrDefault(child => child.FolderKind == ObjectExplorerFolderKind.Jobs) is { HasCompletedLoad: true } jobs)
                    await Explorer.RefreshNodeAsync(jobs);
                break;
        }
        await view.RefreshAsync();
    }
}
