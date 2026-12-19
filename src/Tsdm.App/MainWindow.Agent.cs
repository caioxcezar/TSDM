using System.Data.Common;
using Tsdm.Core;
using Tsdm.Data;

namespace Tsdm.App;

/// <summary>SQL Server Agent job commands: Start Job at Step..., Stop Job, Enable, Disable (P2-013 §6, §7.2, §7.6).</summary>
public sealed partial class MainWindow
{
    private bool _agentJobCommandRunning;

    /// <summary>Interval between job activity reads in the Start Jobs progress dialog (P2-013 §7.6 †).</summary>
    internal TimeSpan AgentJobPollInterval { get; set; } = AgentJobStartWorkflow.DefaultPollInterval;

    private void RegisterAgentJobCommands(Localizer language)
    {
        Commands.Global.Register(ObjectExplorerContextMenuBuilder.StartAgentJobCommandName,
            () => _ = StartSelectedAgentJobAsync(language), CanRunAgentJobCommand);
        Commands.Global.Register(ObjectExplorerContextMenuBuilder.StopAgentJobCommandName,
            () => _ = StopSelectedAgentJobAsync(language), CanRunAgentJobCommand);
        Commands.Global.Register(ObjectExplorerContextMenuBuilder.EnableAgentJobCommandName,
            () => _ = SetSelectedAgentJobEnabledAsync(language, enabled: true),
            () => CanRunAgentJobCommand() && ObjectExplorerAgent.IsDisabledJob(Explorer.SelectedNode));
        Commands.Global.Register(ObjectExplorerContextMenuBuilder.DisableAgentJobCommandName,
            () => _ = SetSelectedAgentJobEnabledAsync(language, enabled: false),
            () => CanRunAgentJobCommand() && !ObjectExplorerAgent.IsDisabledJob(Explorer.SelectedNode));
    }

    private bool CanRunAgentJobCommand() =>
        !_agentJobCommandRunning &&
        ObjectExplorerAgent.IsJob(Explorer.SelectedNode) &&
        Explorer.SelectedNode!.ServerRoot.Connection != null;

    private async Task StartSelectedAgentJobAsync(Localizer language)
    {
        if (!CanRunAgentJobCommand() || Explorer.SelectedNode is not { ObjectName: { } jobName } node ||
            node.ServerRoot.Connection is not { } connection)
            return;

        await StartAgentJobAsync(language, connection, ServerName(connection, node), jobName);
    }

    /// <summary>Start Job at Step... for one job, from Object Explorer or the Job Activity Monitor (P2-013 §7.6).</summary>
    internal async Task StartAgentJobAsync(Localizer language, IObjectExplorerConnection connection, string serverName, string jobName)
    {
        var title = language["ObjectExplorerStartAgentJob"];
        await RunAgentJobCommandAsync(language, title, async () =>
        {
            var steps = await connection.LoadAgentJobStepsAsync(jobName);
            string? stepName = null;
            if (steps.Count > 1)
            {
                // P2-013 §7.6: several steps → ask for the start step; one step starts immediately.
                var picker = new StartJobAtStepDialog(language, serverName, jobName, steps)
                {
                    RequestedThemeVariant = RequestedThemeVariant
                };
                if (await picker.ShowDialog<AgentJobStep?>(this) is not { } step)
                    return;
                stepName = step.Name;
            }

            var progress = new AgentJobProgressDialog(
                language,
                language.Format("AgentStartJobsTitle", serverName),
                [language.Format("AgentStartJobAction", jobName), language.Format("AgentExecuteJobAction", jobName)],
                (report, token) => AgentJobStartWorkflow.RunAsync(connection, jobName, stepName, report, AgentJobPollInterval, token))
            {
                RequestedThemeVariant = RequestedThemeVariant
            };
            await progress.ShowDialog(this);
        });
    }

    private async Task StopSelectedAgentJobAsync(Localizer language)
    {
        if (!CanRunAgentJobCommand() || Explorer.SelectedNode is not { ObjectName: { } jobName } node ||
            node.ServerRoot.Connection is not { } connection)
            return;

        await StopAgentJobAsync(language, connection, ServerName(connection, node), jobName);
    }

    /// <summary>Stop Job for one job, from Object Explorer or the Job Activity Monitor (P2-013 §6).</summary>
    internal async Task StopAgentJobAsync(Localizer language, IObjectExplorerConnection connection, string serverName, string jobName)
    {
        await RunAgentJobCommandAsync(language, language["ObjectExplorerStopAgentJob"], async () =>
        {
            var progress = new AgentJobProgressDialog(
                language,
                language.Format("AgentStopJobsTitle", serverName),
                [language.Format("AgentStopJobAction", jobName)],
                async (report, token) =>
                {
                    report(0, AgentJobActionStatus.InProgress, null);
                    try
                    {
                        await connection.StopAgentJobAsync(jobName, token);
                    }
                    catch (Exception error) when (error is not OperationCanceledException)
                    {
                        report(0, AgentJobActionStatus.Error, error.Message);
                        throw;
                    }
                    report(0, AgentJobActionStatus.Success, null);
                })
            {
                RequestedThemeVariant = RequestedThemeVariant
            };
            await progress.ShowDialog(this);
        });
    }

    private async Task SetSelectedAgentJobEnabledAsync(Localizer language, bool enabled)
    {
        if (!CanRunAgentJobCommand() || Explorer.SelectedNode is not { } node)
            return;

        var title = language[enabled ? "ObjectExplorerEnable" : "ObjectExplorerDisable"];
        await RunAgentJobCommandAsync(language, title, () => Explorer.SetAgentJobEnabledAsync(node, enabled));
    }

    private async Task RunAgentJobCommandAsync(Localizer language, string title, Func<Task> action)
    {
        _agentJobCommandRunning = true;
        Commands.Refresh();
        try
        {
            await action();
        }
        catch (Exception error) when (IsAgentCommandFailure(error))
        {
            await new ErrorDialog(title, language["AgentJobCommandError"], OperationErrors.Capture(error)).ShowDialog(this);
        }
        finally
        {
            _agentJobCommandRunning = false;
            Commands.Refresh();
        }
    }

    private static bool IsAgentCommandFailure(Exception error) =>
        error is DbException or InvalidOperationException or NotSupportedException
            or CertificateValidationException or EntraSignInException or KerberosAuthenticationException or IOException;

    private static string ServerName(IObjectExplorerConnection connection, ObjectExplorerNode node) =>
        !string.IsNullOrWhiteSpace(connection.Facts.Server) ? connection.Facts.Server : node.ServerRoot.BaseText;
}
