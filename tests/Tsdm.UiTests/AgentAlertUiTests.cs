using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Interactivity;
using Avalonia.Media.Imaging;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Tsdm.App;
using Tsdm.Core;
using Tsdm.Data;
using Xunit;

namespace Tsdm.UiTests;

/// <summary>P2-013 Alerts folder, alert menu and New Alert / Alert Properties (General, Response, Options).</summary>
public class AgentAlertUiTests
{
    [AvaloniaFact]
    public async Task P2013_AlertsFolderListsAlertsAndNewAlertSavesAnEventAlertWithNotifications()
    {
        var session = new AlertFakeSession();
        var window = CreateWindow(session);
        window.Show();
        try
        {
            var (view, alerts) = await ConnectAndExpandAlertsAsync(window, session);
            Assert.Equal(["Low memory", "Severity 17"], alerts.Children.Select(child => child.Text));
            Assert.Equal("alert.disabled", alerts.Children[0].IconKey);

            window.Explorer.SelectedNode = alerts;
            Execute(view, alerts, "ObjectExplorerNewAlert");
            var dialog = await WaitForDialogAsync(window);
            Assert.Equal("New Alert", dialog.Title);
            Assert.Equal(["General", "Response", "Options"],
                Find<ListBox>(dialog, "TaskPages").Items.Cast<TaskDialogPage<IAgentAlertSession>>().Select(page => page.Title));

            Find<TextBox>(dialog, "AgentAlertName").Text = "Error 50001";
            Find<NumericUpDown>(dialog, "AgentAlertErrorNumber").Value = 50001;
            Find<ComboBox>(dialog, "AgentAlertDatabase").SelectedItem = "Sales";
            Find<ListBox>(dialog, "TaskPages").SelectedIndex = 1;
            await WaitUntilAsync(dialog, () => Any<CheckBox>(dialog, "AgentAlertNotifyOperators"));
            Find<CheckBox>(dialog, "AgentAlertNotifyOperators").IsChecked = true;
            Find<CheckBox>(dialog, "AgentAlertEmail0").IsChecked = true;
            Find<CheckBox>(dialog, "AgentAlertExecuteJob").IsChecked = true;
            Find<ComboBox>(dialog, "AgentAlertJob").SelectedItem = "Nightly";
            Find<ListBox>(dialog, "TaskPages").SelectedIndex = 2;
            await WaitUntilAsync(dialog, () => Any<NumericUpDown>(dialog, "AgentAlertDelayMinutes"));
            Find<NumericUpDown>(dialog, "AgentAlertDelayMinutes").Value = 5;
            Update(dialog);

            Click(dialog, "TaskOK");
            await WaitUntilAsync(window, () => session.Scripts.Count == 1 && !dialog.IsVisible);
            var script = Assert.Single(session.Scripts);
            Assert.StartsWith("EXEC msdb.dbo.sp_add_alert @name = N'Error 50001',", script, StringComparison.Ordinal);
            Assert.Contains("@message_id = 50001", script, StringComparison.Ordinal);
            Assert.Contains("@database_name = N'Sales'", script, StringComparison.Ordinal);
            Assert.Contains("@delay_between_responses = 300", script, StringComparison.Ordinal);
            Assert.Contains("@job_name = N'Nightly'", script, StringComparison.Ordinal);
            Assert.Contains("EXEC msdb.dbo.sp_add_notification @alert_name = N'Error 50001', @operator_name = N'DBA', @notification_method = 1;",
                script, StringComparison.Ordinal);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task P2013_AlertPropertiesLoadsAPerformanceAlertAndValidatesBeforeSaving(bool dark)
    {
        var session = new AlertFakeSession();
        var window = CreateWindow(session);
        window.RequestedThemeVariant = dark ? ThemeVariant.Dark : ThemeVariant.Light;
        window.Show();
        try
        {
            var (view, alerts) = await ConnectAndExpandAlertsAsync(window, session);
            var alert = Assert.Single(alerts.Children, child => child.Text == "Low memory");
            window.Explorer.SelectedNode = alert;
            Execute(view, alert, "ObjectExplorerProperties");
            var dialog = await WaitForDialogAsync(window);
            await WaitUntilAsync(dialog, () => Find<TextBox>(dialog, "AgentAlertName").Text == "Low memory");

            Assert.Equal("Alert Properties - Low memory", dialog.Title);
            Assert.Equal(1, Find<ComboBox>(dialog, "AgentAlertType").SelectedIndex);
            Assert.False(Find<Control>(dialog, "AgentAlertEventSection").IsVisible);
            Assert.True(Find<Control>(dialog, "AgentAlertPerformanceSection").IsVisible);
            Assert.Equal("SQLServer:Memory Manager", Find<ComboBox>(dialog, "AgentAlertObject").SelectedItem);
            Assert.Equal("Free Memory (KB)", Find<ComboBox>(dialog, "AgentAlertCounter").SelectedItem);
            Assert.Equal(0, Find<ComboBox>(dialog, "AgentAlertComparison").SelectedIndex);
            Assert.Equal(2048m, Find<NumericUpDown>(dialog, "AgentAlertValue").Value);
            Assert.False(Find<CheckBox>(dialog, "AgentAlertEnabled").IsChecked);
            CaptureDialog(dialog, dark ? "P-55-alert-dark.png" : "P-55-alert-light.png");
            Find<ListBox>(dialog, "TaskPages").SelectedIndex = 1;
            await WaitUntilAsync(dialog, () => Any<CheckBox>(dialog, "AgentAlertEmail1"));
            Find<CheckBox>(dialog, "AgentAlertNotifyOperators").IsChecked = true;
            Find<CheckBox>(dialog, "AgentAlertEmail0").IsChecked = true;
            Find<CheckBox>(dialog, "AgentAlertPager1").IsChecked = true;
            CaptureDialog(dialog, dark ? "P-55-alert-response-dark.png" : "P-55-alert-response-light.png");
            Find<CheckBox>(dialog, "AgentAlertNotifyOperators").IsChecked = false;
            Find<ListBox>(dialog, "TaskPages").SelectedIndex = 0;
            Update(dialog);

            // Switching the type back to an event alert with no error number blocks OK with a message.
            Find<ComboBox>(dialog, "AgentAlertType").SelectedIndex = 0;
            Update(dialog);
            Assert.True(Find<Control>(dialog, "AgentAlertEventSection").IsVisible);
            Click(dialog, "TaskOK");
            Update(dialog);
            Assert.Equal("Enter an error number greater than 0.", Find<TextBlock>(dialog, "TaskValidation").Text);
            Assert.Empty(session.Scripts);

            Find<ComboBox>(dialog, "AgentAlertType").SelectedIndex = 1;
            Find<CheckBox>(dialog, "AgentAlertEnabled").IsChecked = true;
            Update(dialog);
            Click(dialog, "TaskOK");
            await WaitUntilAsync(window, () => session.Scripts.Count == 1);
            Assert.Equal("""
                EXEC msdb.dbo.sp_update_alert @name = N'Low memory',
                    @enabled = 1,
                    @message_id = 0,
                    @severity = 0,
                    @delay_between_responses = 0,
                    @include_event_description_in = 0,
                    @notification_message = N'',
                    @database_name = N'',
                    @event_description_keyword = N'',
                    @performance_condition = N'SQLServer:Memory Manager|Free Memory (KB)||<|2048',
                    @job_id = '00000000-0000-0000-0000-000000000000';

                """.ReplaceLineEndings("\n"), session.Scripts[0]);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task P2013_6_DisableAndEnableToggleTheAlertIcon()
    {
        var session = new AlertFakeSession();
        var window = CreateWindow(session);
        window.Show();
        try
        {
            var (view, alerts) = await ConnectAndExpandAlertsAsync(window, session);
            var alert = Assert.Single(alerts.Children, child => child.Text == "Severity 17");
            window.Explorer.SelectedNode = alert;
            Execute(view, alert, "ObjectExplorerDisable");
            await WaitUntilAsync(window, () => alerts.Children.Any(child => child.Text == "Severity 17" && child.IconKey == "alert.disabled"));
            Assert.Equal([("Severity 17", false)], session.EnabledChanges);
        }
        finally
        {
            window.Close();
        }
    }

    private static MainWindow CreateWindow(AlertFakeSession session) =>
        new()
        {
            Width = 1120,
            Height = 720,
            OpenExplorerSession = (_, _, _, _) => Task.FromResult<IServerSession>(session)
        };

    private static async Task<(ObjectExplorerView View, ObjectExplorerNode Alerts)> ConnectAndExpandAlertsAsync(
        MainWindow window, AlertFakeSession session)
    {
        Update(window);
        var (root, _) = window.Explorer.ConnectServer(session);
        var agent = Assert.IsType<ObjectExplorerNode>(ObjectExplorerModel.FindAgentNode(root));
        await window.Explorer.ExpandNodeAsync(agent);
        var alerts = Assert.Single(agent.Children, child => child.FolderKind == ObjectExplorerFolderKind.AgentAlerts);
        await window.Explorer.ExpandNodeAsync(alerts);
        Update(window);
        return (Assert.Single(window.GetVisualDescendants().OfType<ObjectExplorerView>()), alerts);
    }

    private static async Task<Window> WaitForDialogAsync(MainWindow window)
    {
        await WaitUntilAsync(window, () => window.OwnedWindows.Count == 1);
        var dialog = Assert.Single(window.OwnedWindows);
        await WaitUntilAsync(dialog, () => Any<TextBox>(dialog, "AgentAlertName"));
        return dialog;
    }

    private static void Execute(ObjectExplorerView view, ObjectExplorerNode node, string name)
    {
        var item = Assert.Single(view.BuildNodeContextMenuItems(node).OfType<MenuItem>(), item => item.Name == name);
        Assert.True(item.IsEnabled, name);
        item.Command!.Execute(item.CommandParameter);
    }

    private static T Find<T>(Window window, string name) where T : Control =>
        Assert.Single(window.GetVisualDescendants().OfType<T>(), control => control.Name == name);

    private static bool Any<T>(Window window, string name) where T : Control =>
        window.GetVisualDescendants().OfType<T>().Any(control => control.Name == name);

    private static void Click(Window dialog, string name) =>
        Find<Button>(dialog, name).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

    private static void CaptureDialog(Window dialog, string fileName)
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

    private sealed class AlertFakeSession : IServerSession
    {
        private readonly Dictionary<string, bool> _alerts = new(StringComparer.Ordinal) { ["Severity 17"] = true, ["Low memory"] = false };

        public List<string> Scripts { get; } = [];
        public List<(string, bool)> EnabledChanges { get; } = [];
        public ConnectionProfile Profile { get; } = new("srv01", "sa");
        public ServerFacts Facts { get; } = new("srv01", "16.0.4135", "sa", EngineEdition: 3, AgentXpsEnabled: true);

        public Task<ServerFacts> RefreshFactsAsync(CancellationToken cancellationToken = default) => Task.FromResult(Facts);

        public Task LoadChildrenAsync(ObjectExplorerNode node, Action<ObjectExplorerNodeDescriptor> onChild,
            CancellationToken cancellationToken = default)
        {
            var children = node.FolderKind switch
            {
                ObjectExplorerFolderKind.Agent => ObjectExplorerAgent.CreateAgentChildren(),
                ObjectExplorerFolderKind.AgentAlerts => AgentAlerts.CreateNodes(
                    _alerts.Select(alert => new AgentAlertCatalogEntry(alert.Key, alert.Value))),
                _ => []
            };
            foreach (var child in children)
                onChild(child);
            return Task.CompletedTask;
        }

        public Task SetAgentAlertEnabledAsync(string alertName, bool enabled, CancellationToken cancellationToken = default)
        {
            EnabledChanges.Add((alertName, enabled));
            _alerts[alertName] = enabled;
            return Task.CompletedTask;
        }

        public Task<TaskDialogSession<IAgentAlertSession>> OpenAgentAlertSessionAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(new TaskDialogSession<IAgentAlertSession>(new FakeAlertSession(this),
                new TaskDialogConnection("srv01", "sa", "16.0.4135", "Developer", 55, "SQL", "TRUE", "SQL_Latin1_General_CP1_CI_AS"),
                CanAlter: true));

        public Task<IQuerySession> OpenQuerySessionAsync(CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<IQuerySession> OpenQuerySessionAsync(string database, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;

        private sealed class FakeAlertSession(AlertFakeSession owner) : IAgentAlertSession
        {
            public Task<AgentAlertCatalog> LoadCatalogAsync(CancellationToken cancellationToken = default) =>
                Task.FromResult(new AgentAlertCatalog(["master", "Sales"], ["Nightly"], ["DBA", "Ops"],
                [
                    new("SQLServer:Memory Manager", "Free Memory (KB)", ""),
                    new("SQLServer:Databases", "Percent Log Used", "Sales")
                ]));

            public Task<AgentAlertDefinition?> LoadAlertAsync(string name, CancellationToken cancellationToken = default) =>
                Task.FromResult<AgentAlertDefinition?>(name == "Low memory"
                    ? new AgentAlertDefinition
                    {
                        Name = "Low memory",
                        Enabled = false,
                        Type = AgentAlertType.PerformanceCondition,
                        PerformanceObject = "SQLServer:Memory Manager",
                        PerformanceCounter = "Free Memory (KB)",
                        Comparison = AgentAlertComparison.FallsBelow,
                        Value = 2048
                    }
                    : null);

            public Task ExecuteAsync(string script, CancellationToken cancellationToken = default)
            {
                owner.Scripts.Add(script);
                return Task.CompletedTask;
            }

            public ValueTask DisposeAsync() => ValueTask.CompletedTask;
        }
    }
}
