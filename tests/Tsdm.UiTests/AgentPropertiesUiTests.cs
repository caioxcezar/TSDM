using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Interactivity;
using Avalonia.Media.Imaging;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Dock.Model.Avalonia.Controls;
using Tsdm.App;
using Tsdm.Core;
using Tsdm.Data;
using Xunit;

namespace Tsdm.UiTests;

/// <summary>P2-013 SQL Server Agent Properties (6 pages), Configure Error Logs, Recycle and Agent error logs in
/// the Log File Viewer (issue #227).</summary>
public class AgentPropertiesUiTests
{
    private static readonly DateTime LogTime = new(2026, 12, 21, 14, 0, 0);

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task P2013_AgentPropertiesLoadsAllSixPagesAndSavesChanges(bool dark)
    {
        var session = new AgentPropertiesFakeSession();
        var window = new MainWindow
        {
            Width = 1120,
            Height = 720,
            OpenExplorerSession = (_, _, _, _) => Task.FromResult<IServerSession>(session),
            RequestedThemeVariant = dark ? ThemeVariant.Dark : ThemeVariant.Light
        };
        window.Show();
        try
        {
            Update(window);
            var (root, _) = window.Explorer.ConnectServer(session);
            var agent = Assert.IsType<ObjectExplorerNode>(ObjectExplorerModel.FindAgentNode(root));
            window.Explorer.SelectedNode = agent;
            Update(window);

            var explorerView = Assert.Single(window.GetVisualDescendants().OfType<ObjectExplorerView>());
            var propsItem = Assert.Single(explorerView.BuildNodeContextMenuItems(agent).OfType<MenuItem>(),
                item => item.Name == "ObjectExplorerProperties");
            propsItem.Command!.Execute(propsItem.CommandParameter);

            await WaitUntilAsync(window, () => window.OwnedWindows.Count == 1);
            var dialog = Assert.Single(window.OwnedWindows);
            await WaitUntilAsync(dialog, () => Any<TextBox>(dialog, "AgentPropertiesErrorLogFile") &&
                Find<TextBox>(dialog, "AgentPropertiesErrorLogFile").Text == "/var/opt/mssql/log/sqlagent.out");

            Assert.Equal("SQL Server Agent Properties - srv01", dialog.Title);
            Assert.Equal("Running", Find<TextBox>(dialog, "AgentPropertiesServiceState").Text);
            Assert.True(Find<CheckBox>(dialog, "AgentPropertiesAutoRestartSql").IsChecked);
            Assert.False(Find<CheckBox>(dialog, "AgentPropertiesIncludeTrace").IsChecked);

            // Verify all 6 pages exist in order.
            var pageList = Find<ListBox>(dialog, "TaskPages");
            Assert.Equal(6, pageList.ItemCount);
            Capture(dialog, dark ? "P-58-properties-dark.png" : "P-58-properties-light.png");

            // General: toggle Include execution trace messages.
            Find<CheckBox>(dialog, "AgentPropertiesIncludeTrace").IsChecked = true;

            // Advanced: enable Idle CPU condition.
            pageList.SelectedIndex = 1;
            await WaitUntilAsync(dialog, () => Any<CheckBox>(dialog, "AgentPropertiesDefineIdleCpu"));
            Find<CheckBox>(dialog, "AgentPropertiesDefineIdleCpu").IsChecked = true;
            Find<NumericUpDown>(dialog, "AgentPropertiesIdleCpuPercent").Value = 25;

            // Alert System: check catalog loaded and enable fail-safe operator.
            pageList.SelectedIndex = 2;
            await WaitUntilAsync(dialog, () => Any<ComboBox>(dialog, "AgentPropertiesFailSafeOperator"));
            Find<CheckBox>(dialog, "AgentPropertiesEnableFailSafe").IsChecked = true;
            var opCombo = Find<ComboBox>(dialog, "AgentPropertiesFailSafeOperator");
            opCombo.SelectedItem = "DBA Ops";
            Find<CheckBox>(dialog, "AgentPropertiesFailSafeEmail").IsChecked = true;
            Find<CheckBox>(dialog, "AgentPropertiesReplaceTokens").IsChecked = true;

            // Job System: update shutdown timeout.
            pageList.SelectedIndex = 3;
            await WaitUntilAsync(dialog, () => Any<NumericUpDown>(dialog, "AgentPropertiesShutdownTimeout"));
            Find<NumericUpDown>(dialog, "AgentPropertiesShutdownTimeout").Value = 30;

            // Connection: verify alias loaded.
            pageList.SelectedIndex = 4;
            await WaitUntilAsync(dialog, () => Any<TextBox>(dialog, "AgentPropertiesLocalHostAlias"));
            Assert.Equal("(local)", Find<TextBox>(dialog, "AgentPropertiesLocalHostAlias").Text);

            // History: verify limits loaded and request purge.
            pageList.SelectedIndex = 5;
            await WaitUntilAsync(dialog, () => Any<CheckBox>(dialog, "AgentPropertiesRemoveHistory"));
            Assert.Equal(1000m, Find<NumericUpDown>(dialog, "AgentPropertiesMaxHistoryRows").Value);
            Find<CheckBox>(dialog, "AgentPropertiesRemoveHistory").IsChecked = true;

            Find<Button>(dialog, "TaskOK").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await WaitUntilAsync(window, () => session.ExecutedScripts.Count == 1);
            var sql = session.ExecutedScripts[0];
            Assert.Contains("@errorlogging_level = 7", sql, StringComparison.Ordinal);
            Assert.Contains("@cpu_poller_enabled = 1", sql, StringComparison.Ordinal);
            Assert.Contains("@idle_cpu_percent = 25", sql, StringComparison.Ordinal);
            Assert.Contains("@alert_replace_runtime_tokens = 1", sql, StringComparison.Ordinal);
            Assert.Contains("@job_shutdown_timeout = 30", sql, StringComparison.Ordinal);
            Assert.Contains("@failsafeoperator = N'DBA Ops'", sql, StringComparison.Ordinal);
            Assert.Contains("@notificationmethod = 1", sql, StringComparison.Ordinal);
            Assert.Contains("sp_purge_jobhistory", sql, StringComparison.Ordinal);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task P2013_AgentErrorLogsExpandViewConfigureAndRecycleWork(bool dark)
    {
        var session = new AgentPropertiesFakeSession();
        var window = new MainWindow
        {
            Width = 1280,
            Height = 720,
            OpenExplorerSession = (_, _, _, _) => Task.FromResult<IServerSession>(session),
            RequestedThemeVariant = dark ? ThemeVariant.Dark : ThemeVariant.Light
        };
        window.Show();
        try
        {
            Update(window);
            var (root, _) = window.Explorer.ConnectServer(session);
            var agent = Assert.IsType<ObjectExplorerNode>(ObjectExplorerModel.FindAgentNode(root));
            await window.Explorer.ExpandNodeAsync(agent);
            var logsFolder = Assert.Single(agent.Children, child => child.FolderKind == ObjectExplorerFolderKind.AgentErrorLogs);
            await window.Explorer.ExpandNodeAsync(logsFolder);
            Update(window);

            Assert.Equal(["Current", "Archive #1"], logsFolder.Children.Select(child => child.Text));
            var currentLog = logsFolder.Children[0];
            Assert.Equal(ObjectExplorerNodeKind.AgentErrorLog, currentLog.Kind);

            // View Agent Log opens Log File Viewer with SQL Server Agent -> Current checked.
            window.Explorer.SelectedNode = currentLog;
            Update(window);
            var explorerView = Assert.Single(window.GetVisualDescendants().OfType<ObjectExplorerView>());
            var viewItem = Assert.Single(explorerView.BuildNodeContextMenuItems(currentLog).OfType<MenuItem>(),
                item => item.Name == "ObjectExplorerViewAgentLog");
            viewItem.Command!.Execute(viewItem.CommandParameter);

            await WaitUntilAsync(window, () => window.GetVisualDescendants().OfType<LogFileViewerView>().Any());
            var viewer = Assert.Single(window.GetVisualDescendants().OfType<LogFileViewerView>());
            await WaitUntilAsync(window, () => viewer.Shown.Count == 2);

            Assert.Equal([0], viewer.SelectedAgentLogs);
            Assert.Empty(viewer.SelectedJobs);
            Assert.Equal("No filter applied. 2 entries.", viewer.Summary.Text);
            Assert.Equal("Warning", viewer.Text(viewer.Shown[0], Column("StepName")));
            Assert.Equal("Information", viewer.Text(viewer.Shown[1], Column("StepName")));

            viewer.List.SelectedItem = viewer.Shown[0];
            Update(window);
            Assert.Equal("[396] Idle CPU condition has not been defined.\nDetail line.", viewer.Details.Text);
            Capture(window, dark ? "P-58-errorlog-dark.png" : "P-58-errorlog-light.png");

            // Filter narrows Agent error log entries.
            viewer.ApplyFilter(new AgentJobHistoryFilter(Message: "started"));
            Assert.Single(viewer.Shown);
            Assert.Equal("Filter applied. 1 entries.", viewer.Summary.Text);
            viewer.ApplyFilter(new AgentJobHistoryFilter());

            // Configure dialog on Error Logs folder saves logging level changes.
            window.Explorer.SelectedNode = logsFolder;
            Update(window);
            var configureItem = Assert.Single(explorerView.BuildNodeContextMenuItems(logsFolder).OfType<MenuItem>(),
                item => item.Name == "ObjectExplorerConfigureAgentErrorLogs");
            configureItem.Command!.Execute(configureItem.CommandParameter);
            await WaitUntilAsync(window, () => window.OwnedWindows.Count == 1);
            var configDialog = Assert.Single(window.OwnedWindows);
            await WaitUntilAsync(configDialog, () => Any<CheckBox>(configDialog, "AgentErrorLogConfigWriteOem"));
            Assert.Equal("Configure SQL Server Agent Error Logs - srv01", configDialog.Title);
            Find<CheckBox>(configDialog, "AgentErrorLogConfigWriteOem").IsChecked = true;
            Find<Button>(configDialog, "TaskOK").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await WaitUntilAsync(window, () => session.ExecutedScripts.Count == 1);
            Assert.Contains("@oem_errorlog = 1", session.ExecutedScripts[0], StringComparison.Ordinal);
            await WaitUntilAsync(window, () => window.OwnedWindows.Count == 0);

            // Recycle calls sp_cycle_agent_errorlog and refreshes the Error Logs folder.
            var recycleItem = Assert.Single(explorerView.BuildNodeContextMenuItems(logsFolder).OfType<MenuItem>(),
                item => item.Name == "ObjectExplorerRecycleAgentErrorLog");
            recycleItem.Command!.Execute(recycleItem.CommandParameter);
            await WaitUntilAsync(window, () => session.RecycleCount == 1 && logsFolder.Children.Count == 3);
            Assert.Equal(["Current", "Archive #1", "Archive #2"], logsFolder.Children.Select(child => child.Text));
        }
        finally
        {
            window.Close();
        }
    }

    private static AgentJobHistoryColumn Column(string name) =>
        AgentJobHistory.Columns.Single(column => column.Name == name);

    private static T Find<T>(Window window, string name) where T : Control =>
        Assert.Single(window.GetVisualDescendants().OfType<T>(), control => control.Name == name);

    private static bool Any<T>(Window window, string name) where T : Control =>
        window.GetVisualDescendants().OfType<T>().Any(control => control.Name == name);

    private static void Capture(Window dialog, string fileName)
    {
        var directory = Environment.GetEnvironmentVariable("TSDM_CAPTURE_DIR");
        if (string.IsNullOrEmpty(directory))
            return;
        Directory.CreateDirectory(directory);
        Update(dialog);
        var bounds = dialog.Bounds;
        using var bitmap = new RenderTargetBitmap(
            new PixelSize((int)Math.Ceiling(bounds.Width), (int)Math.Ceiling(bounds.Height)), new Vector(96, 96));
        bitmap.Render(dialog);
        bitmap.Save(Path.Combine(directory, fileName), new PngBitmapEncoderOptions());
    }

    private static async Task WaitUntilAsync(TopLevel window, Func<bool> condition)
    {
        for (var i = 0; i < 300 && !condition(); i++)
        {
            await Task.Delay(10);
            Update(window);
        }
        Assert.True(condition());
    }

    private static void Update(TopLevel window)
    {
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        Dispatcher.UIThread.RunJobs();
    }

    private sealed class AgentPropertiesFakeSession : IServerSession, IAgentPropertiesSession
    {
        private readonly List<int> _archives = [0, 1];

        public List<string> ExecutedScripts { get; } = [];
        public int RecycleCount { get; private set; }
        public ConnectionProfile Profile { get; } = new("srv01", "sa");
        public ServerFacts Facts { get; } = new("srv01", "16.0.4325.4", "RTM", "Developer Edition", "sa",
            EngineEdition: 3, AgentXpsEnabled: true);

        public Task<ServerFacts> RefreshFactsAsync(CancellationToken cancellationToken = default) => Task.FromResult(Facts);
        public Task<IQuerySession> OpenQuerySessionAsync(CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();
        public Task<IQuerySession> OpenQuerySessionAsync(string databaseName, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task LoadChildrenAsync(ObjectExplorerNode folder, Action<ObjectExplorerNodeDescriptor> onChild, CancellationToken cancellationToken = default)
        {
            IReadOnlyList<ObjectExplorerNodeDescriptor> nodes = folder.FolderKind switch
            {
                ObjectExplorerFolderKind.Agent => ObjectExplorerAgent.CreateAgentChildren(),
                ObjectExplorerFolderKind.Jobs => ObjectExplorerAgent.CreateJobNodes([new("Nightly", true)]),
                ObjectExplorerFolderKind.AgentErrorLogs => AgentProperties.CreateErrorLogNodes(_archives),
                _ => []
            };
            foreach (var node in nodes)
                onChild(node);
            return Task.CompletedTask;
        }

        public Task<IReadOnlyList<int>> LoadAgentErrorLogArchivesAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<int>>(_archives.ToArray());

        public Task<IReadOnlyList<AgentErrorLogEntry>> ReadAgentErrorLogAsync(int archiveNumber, CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<AgentErrorLogEntry>>(
            [
                new(LogTime, 3, "[101] SQLServerAgent service successfully started", archiveNumber),
                new(LogTime.AddSeconds(5), 2, "[396] Idle CPU condition has not been defined.\nDetail line.", archiveNumber)
            ]);

        public Task RecycleAgentErrorLogAsync(CancellationToken cancellationToken = default)
        {
            RecycleCount++;
            _archives.Add(_archives.Max() + 1);
            return Task.CompletedTask;
        }

        public Task<TaskDialogSession<IAgentPropertiesSession>> OpenAgentPropertiesSessionAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(new TaskDialogSession<IAgentPropertiesSession>(
                this,
                new TaskDialogConnection("srv01", "sa", "16.0.4325.4", "Developer", 55, "SQL", "TRUE", "SQL_Latin1_General_CP1_CI_AS"),
                CanAlter: true));

        public Task<AgentPropertiesCatalog> LoadCatalogAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(new AgentPropertiesCatalog("Running", ["DefaultMail"], ["DBA Ops"]));

        public Task<AgentPropertiesDefinition> LoadPropertiesAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(new AgentPropertiesDefinition
            {
                AutoRestartSqlServer = true,
                AutoRestartAgent = true,
                ErrorLogFile = "/var/opt/mssql/log/sqlagent.out",
                ErrorLoggingLevel = 3,
                LocalHostServerAlias = "(local)",
                ShutdownTimeoutSeconds = 15,
                LimitJobHistoryLogSize = true,
                MaxJobHistoryLogRows = 1000,
                MaxJobHistoryRowsPerJob = 100
            });

        public Task ExecuteAsync(string script, CancellationToken cancellationToken = default)
        {
            ExecutedScripts.Add(script);
            return Task.CompletedTask;
        }

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
