using System.Data.Common;
using Avalonia;
using Tsdm.Core;
using Tsdm.Data;

namespace Tsdm.App;

/// <summary>SQL Server Agent job commands: Start Job at Step..., Stop Job, Enable, Disable (P2-013 §6, §7.2, §7.6).</summary>
public sealed partial class MainWindow
{
    private bool _agentJobCommandRunning;

    /// <summary>Interval between job activity reads in the Start Jobs progress dialog (P2-013 §7.6 †).</summary>
    internal TimeSpan AgentJobPollInterval { get; set; } = AgentJobStartWorkflow.DefaultPollInterval;

    /// <summary>Test hook: opens the Job Properties dialog session for a server root.</summary>
    internal Func<ObjectExplorerNode, CancellationToken, Task<TaskDialogSession<IAgentJobSession>>>? OpenAgentJobSession { get; set; }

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
        // P2-013 §4, §6: New Job... on the Agent node, the Jobs folder or a job; Properties on a job.
        Commands.Global.Register(ObjectExplorerContextMenuBuilder.NewAgentJobCommandName,
            () => OpenAgentJobDialog(newJob: true), CanOpenNewAgentJob);
        Commands.Global.Register(ObjectExplorerContextMenuBuilder.AgentJobPropertiesCommandName,
            () => OpenAgentJobDialog(newJob: false), () => ObjectExplorerAgent.IsJob(Explorer.SelectedNode) &&
                Explorer.SelectedNode!.ServerRoot.Connection != null);
        // P2-013 #10: Script Job as ▸ CREATE / DROP / DROP And CREATE To a new query window.
        Commands.Global.Register("ScriptAgentJobCreate", () => _ = ScriptSelectedAgentJobAsync(language, create: true, drop: false),
            CanRunAgentJobCommand);
        Commands.Global.Register("ScriptAgentJobDrop", () => _ = ScriptSelectedAgentJobAsync(language, create: false, drop: true),
            CanRunAgentJobCommand);
        Commands.Global.Register("ScriptAgentJobDropAndCreate", () => _ = ScriptSelectedAgentJobAsync(language, create: true, drop: true),
            CanRunAgentJobCommand);
    }

    private bool CanOpenNewAgentJob() =>
        Explorer.SelectedNode is { } node && node.ServerRoot.Connection != null &&
        ObjectExplorerModel.FindAgentNode(node.ServerRoot) is { } agent &&
        (node == agent || node.FolderKind == ObjectExplorerFolderKind.Jobs || ObjectExplorerAgent.IsJob(node));

    /// <summary>Opens New Job or Job Properties for the selected node (P2-013 §4).</summary>
    internal TaskDialogWindow<IAgentJobSession>? OpenAgentJobDialog(bool newJob)
    {
        if (Explorer.SelectedNode is not { } node || node.ServerRoot.Connection is not { } connection)
            return null;
        if (!newJob && !ObjectExplorerAgent.IsJob(node))
            return null;
        var language = ((DesktopApp)Application.Current!).Language;
        var serverRoot = node.ServerRoot;
        var dialog = AgentJobPropertiesDialog.Create(
            language,
            ServerName(connection, node),
            connection.Facts.Login,
            newJob ? null : node.ObjectName,
            openSession: token =>
            {
                if (OpenAgentJobSession is { } customOpen)
                    return customOpen(serverRoot, token);
                if (connection is ObjectExplorerSession explorerSession)
                    return explorerSession.OpenAgentJobSessionAsync(token);
                throw new NotSupportedException(language["NewQueryConnectError"]);
            },
            onApplied: jobName => _ = RefreshJobsFolderAsync(serverRoot));
        dialog.OpenScriptInQueryWindow = async (sql, _) =>
        {
            IQuerySession? session = null;
            if (connection is IServerSession serverSession)
                session = await serverSession.OpenQuerySessionAsync();
            await OpenScriptQueryAsync(sql, session);
        };
        dialog.RequestedThemeVariant = RequestedThemeVariant;
        dialog.Show(this);
        return dialog;
    }

    private async Task RefreshJobsFolderAsync(ObjectExplorerNode serverRoot)
    {
        var agent = ObjectExplorerModel.FindAgentNode(serverRoot);
        if (agent is null)
            return;
        foreach (var kind in new[] { ObjectExplorerFolderKind.Jobs, ObjectExplorerFolderKind.AgentAlerts })
        {
            if (agent.Children.FirstOrDefault(child => child.FolderKind == kind) is { HasCompletedLoad: true } folder)
                await Explorer.RefreshNodeAsync(folder);
        }
    }

    private async Task ScriptSelectedAgentJobAsync(Localizer language, bool create, bool drop)
    {
        if (!CanRunAgentJobCommand() || Explorer.SelectedNode is not { ObjectName: { } jobName } node ||
            node.ServerRoot.Connection is not { } connection)
            return;
        await RunAgentJobCommandAsync(language, language["ObjectExplorerScriptJobAs"], async () =>
        {
            var sql = "";
            if (drop)
                sql = AgentJobModel.BuildDropScript(jobName);
            if (create)
            {
                var record = await connection.LoadAgentJobAsync(jobName)
                    ?? throw new InvalidOperationException(language.Format("AgentJobNotFound", jobName));
                var model = new AgentJobModel();
                model.Load(new AgentJobDefaults(record.Owner, [], [], []), record);
                sql += (sql.Length > 0 ? "GO\n" : "") + model.BuildCreateScript();
            }
            IQuerySession? session = null;
            if (connection is IServerSession serverSession)
                session = await serverSession.OpenQuerySessionAsync();
            await OpenScriptQueryAsync(sql, session);
        });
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
