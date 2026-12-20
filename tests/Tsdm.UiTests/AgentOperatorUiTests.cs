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

/// <summary>P2-013 Operators folder and New Operator / Operator Properties (General, Notifications).</summary>
public class AgentOperatorUiTests
{
    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task P2013_OperatorPropertiesLoadsScheduleAndNotificationsAndSavesChanges(bool dark)
    {
        var session = new OperatorFakeSession();
        var window = new MainWindow { Width = 1120, Height = 720, OpenExplorerSession = (_, _, _, _) => Task.FromResult<IServerSession>(session) };
        window.RequestedThemeVariant = dark ? ThemeVariant.Dark : ThemeVariant.Light;
        window.Show();
        try
        {
            var (view, folder) = await ConnectAndExpandAsync(window, session);
            Assert.Equal(["DBA", "night shift"], folder.Children.Select(child => child.Text));
            var dba = folder.Children[0];
            window.Explorer.SelectedNode = dba;
            Execute(view, dba, "ObjectExplorerProperties");
            await WaitUntilAsync(window, () => window.OwnedWindows.Count == 1);
            var dialog = Assert.Single(window.OwnedWindows);
            await WaitUntilAsync(dialog, () => Any<TextBox>(dialog, "AgentOperatorName") && Find<TextBox>(dialog, "AgentOperatorName").Text == "DBA");

            Assert.Equal("Operator Properties - DBA", dialog.Title);
            Assert.Equal(["General", "Notifications"],
                Find<ListBox>(dialog, "TaskPages").Items.Cast<TaskDialogPage<IAgentOperatorSession>>().Select(page => page.Title));
            Assert.Equal("dba@example.invalid", Find<TextBox>(dialog, "AgentOperatorEmail").Text);
            Assert.True(Find<CheckBox>(dialog, "AgentOperatorDayMonday").IsChecked);
            Assert.False(Find<CheckBox>(dialog, "AgentOperatorDaySaturday").IsChecked);
            Assert.Equal(new TimeSpan(7, 30, 0), Find<TimePicker>(dialog, "AgentOperatorWeekdayBegin").SelectedTime);
            Assert.False(Find<TimePicker>(dialog, "AgentOperatorSaturdayBegin").IsEnabled);
            Capture(dialog, dark ? "P-56-operator-dark.png" : "P-56-operator-light.png");

            Find<CheckBox>(dialog, "AgentOperatorDaySaturday").IsChecked = true;
            Update(dialog);
            Assert.True(Find<TimePicker>(dialog, "AgentOperatorSaturdayBegin").IsEnabled);

            Find<ListBox>(dialog, "TaskPages").SelectedIndex = 1;
            await WaitUntilAsync(dialog, () => Any<CheckBox>(dialog, "AgentOperatorAlertPager0"));
            Find<CheckBox>(dialog, "AgentOperatorAlertPager0").IsChecked = true;
            Capture(dialog, dark ? "P-56-operator-notifications-dark.png" : "P-56-operator-notifications-light.png");
            Find<RadioButton>(dialog, "AgentOperatorShowJobs").IsChecked = true;
            Update(dialog);
            Assert.True(Find<Grid>(dialog, "AgentOperatorJobList").IsVisible);
            Assert.False(Find<CheckBox>(dialog, "AgentOperatorJobEmail0").IsEnabled);
            Assert.True(Find<CheckBox>(dialog, "AgentOperatorJobEmail0").IsChecked);

            Find<Button>(dialog, "TaskOK").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await WaitUntilAsync(window, () => session.Scripts.Count == 1);
            var script = session.Scripts[0];
            Assert.StartsWith("EXEC msdb.dbo.sp_update_operator @name = N'DBA',", script, StringComparison.Ordinal);
            Assert.Contains("@pager_days = 71", script, StringComparison.Ordinal);
            Assert.EndsWith("EXEC msdb.dbo.sp_add_notification @alert_name = N'Low memory', @operator_name = N'DBA', @notification_method = 2;\n",
                script, StringComparison.Ordinal);
        }
        finally
        {
            window.Close();
        }
    }

    private static async Task<(ObjectExplorerView View, ObjectExplorerNode Folder)> ConnectAndExpandAsync(MainWindow window, OperatorFakeSession session)
    {
        Update(window);
        var (root, _) = window.Explorer.ConnectServer(session);
        var agent = Assert.IsType<ObjectExplorerNode>(ObjectExplorerModel.FindAgentNode(root));
        await window.Explorer.ExpandNodeAsync(agent);
        var folder = Assert.Single(agent.Children, child => child.FolderKind == ObjectExplorerFolderKind.AgentOperators);
        await window.Explorer.ExpandNodeAsync(folder);
        Update(window);
        return (Assert.Single(window.GetVisualDescendants().OfType<ObjectExplorerView>()), folder);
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

    private sealed class OperatorFakeSession : IServerSession
    {
        public List<string> Scripts { get; } = [];
        public ConnectionProfile Profile { get; } = new("srv01", "sa");
        public ServerFacts Facts { get; } = new("srv01", "16.0.4135", "sa", EngineEdition: 3, AgentXpsEnabled: true);

        public Task<ServerFacts> RefreshFactsAsync(CancellationToken cancellationToken = default) => Task.FromResult(Facts);

        public Task LoadChildrenAsync(ObjectExplorerNode node, Action<ObjectExplorerNodeDescriptor> onChild,
            CancellationToken cancellationToken = default)
        {
            var children = node.FolderKind switch
            {
                ObjectExplorerFolderKind.Agent => ObjectExplorerAgent.CreateAgentChildren(),
                ObjectExplorerFolderKind.AgentOperators => AgentOperators.CreateNodes([new("DBA", true), new("night shift", false)]),
                _ => []
            };
            foreach (var child in children)
                onChild(child);
            return Task.CompletedTask;
        }

        public Task<TaskDialogSession<IAgentOperatorSession>> OpenAgentOperatorSessionAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(new TaskDialogSession<IAgentOperatorSession>(new FakeOperatorSession(this),
                new TaskDialogConnection("srv01", "sa", "16.0.4135", "Developer", 55, "SQL", "TRUE", "SQL_Latin1_General_CP1_CI_AS"),
                CanAlter: true));

        public Task<IQuerySession> OpenQuerySessionAsync(CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<IQuerySession> OpenQuerySessionAsync(string database, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;

        private sealed class FakeOperatorSession(OperatorFakeSession owner) : IAgentOperatorSession
        {
            public Task<IReadOnlyList<string>> LoadAlertNamesAsync(CancellationToken cancellationToken = default) =>
                Task.FromResult<IReadOnlyList<string>>(["Low memory", "Severity 17"]);

            public Task<AgentOperatorDefinition?> LoadOperatorAsync(string name, CancellationToken cancellationToken = default) =>
                Task.FromResult<AgentOperatorDefinition?>(new AgentOperatorDefinition
                {
                    Name = name,
                    EmailAddress = "dba@example.invalid",
                    PagerAddress = "dba-pager@example.invalid",
                    PagerDays = AgentPagerDays.Monday | AgentPagerDays.Tuesday | AgentPagerDays.Sunday,
                    WeekdayBegin = new(7, 30, 0),
                    AlertNotifications = [new("Severity 17", Email: true, Pager: false)],
                    JobNotifications = [new("Nightly", Email: true, Pager: false)]
                });

            public Task ExecuteAsync(string script, CancellationToken cancellationToken = default)
            {
                owner.Scripts.Add(script);
                return Task.CompletedTask;
            }

            public ValueTask DisposeAsync() => ValueTask.CompletedTask;
        }
    }
}
