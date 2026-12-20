using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using Tsdm.App;
using Tsdm.Core;
using Xunit;

namespace Tsdm.UiTests;

/// <summary>P2-002 Processes pane, Details and Kill Process (issue #147).</summary>
public partial class ActivityMonitorTests
{
    private static ActivityMonitorProcess Process(int id, string login = "app", int? blockedBy = null, bool user = true,
        string state = "", string command = "", long? wait = null, string waitType = "") =>
        new(id, user, login, "Sales", state, command, "TSDM", wait, waitType, "", blockedBy, 512, "host01", "default");

    private static MonitorServerSession WithProcesses()
    {
        var session = new MonitorServerSession();
        session.Monitor.Processes.AddRange(
        [
            Process(1, "sa", user: false, state: "BACKGROUND", command: "TASK MANAGER"),
            Process(57, state: "SUSPENDED", command: "UPDATE", blockedBy: 58, wait: 1500, waitType: "LCK_M_X"),
            Process(58, "etl"),
            Process(59, "report", state: "SUSPENDED", command: "SELECT", blockedBy: 57, wait: 900, waitType: "LCK_M_S"),
            Process(61, "sa", state: "RUNNING", command: "SELECT"),
            Process(70, "web")
        ]);
        return session;
    }

    [AvaloniaFact]
    public void P2002_3_ExpandingProcessesListsSessions_CollapsingStopsItsPolling()
    {
        var (window, session, clock) = Open(WithProcesses());
        try
        {
            var view = Assert.Single(window.GetVisualDescendants().OfType<ActivityMonitorView>());
            // Collapsed on open: no Processes query.
            Assert.Equal(0, session.Monitor.ProcessReads);
            clock.Advance(TimeSpan.FromSeconds(10));
            Update(window);
            Assert.Equal(0, session.Monitor.ProcessReads);

            view.ProcessesPane.IsExpanded = true;
            Update(window);
            Assert.Equal(1, session.Monitor.ProcessReads);
            Assert.Equal([1, 57, 58, 59, 61, 70], view.Processes.Shown.Select(row => row.SessionId));
            Assert.Equal(
                ["Session ID ▲", "User Process", "Login", "Database", "Task State", "Command", "Application", "Wait Time (ms)",
                    "Wait Type", "Wait Resource", "Blocked By", "Head Blocker", "Memory Use (KB)", "Host Name", "Workload Group"],
                view.Processes.GetVisualDescendants().OfType<Button>().Where(button => button.Name!.StartsWith("ActivityMonitorProcessHeader", StringComparison.Ordinal))
                    .Select(button => ((TextBlock)button.Content!).Text));
            var head = Assert.Single(view.Processes.Shown, row => row.IsHeadBlocker);
            Assert.Equal(58, head.SessionId);

            // Polls follow the refresh interval while expanded.
            session.Monitor.Processes.Add(Process(72, "new"));
            clock.Advance(TimeSpan.FromSeconds(10));
            Update(window);
            Assert.Equal(2, session.Monitor.ProcessReads);
            Assert.Contains(view.Processes.Shown, row => row.SessionId == 72);

            // Collapsing stops its polling; the Overview keeps polling.
            var overviewReads = session.Monitor.Reads;
            view.ProcessesPane.IsExpanded = false;
            Update(window);
            clock.Advance(TimeSpan.FromSeconds(30));
            Update(window);
            Assert.Equal(2, session.Monitor.ProcessReads);
            Assert.Equal(overviewReads + 3, session.Monitor.Reads);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void P2002_ProcessesSortByHeaderAndShowBlockingSessions()
    {
        var (window, _, _) = Open(WithProcesses());
        try
        {
            var view = Assert.Single(window.GetVisualDescendants().OfType<ActivityMonitorView>());
            view.ProcessesPane.IsExpanded = true;
            Update(window);
            var login = view.Processes.GetVisualDescendants().OfType<Button>().Single(button => button.Name == "ActivityMonitorProcessHeaderLogin");
            login.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Assert.Equal(["app", "etl", "report", "sa", "sa", "web"], view.Processes.Shown.Select(row => row.Login));
            login.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Assert.Equal("web", view.Processes.Shown[0].Login);
            Assert.Equal("Login ▼", ((TextBlock)login.Content!).Text);

            Assert.True(view.Processes.Select(59));
            var chain = Assert.Single(view.Processes.Menu.Items.OfType<Avalonia.Controls.MenuItem>(), item => item.Name == "ActivityMonitorShowBlockingSessions");
            Assert.True(chain.IsEnabled);
            chain.RaiseEvent(new RoutedEventArgs(Avalonia.Controls.MenuItem.ClickEvent));
            Assert.Equal([57, 58, 59], view.Processes.Shown.Select(row => row.SessionId).Order());
            Assert.True(view.Processes.Filter.IsVisible);
            Assert.True(chain.IsChecked);
            chain.RaiseEvent(new RoutedEventArgs(Avalonia.Controls.MenuItem.ClickEvent));
            Assert.Equal(6, view.Processes.Shown.Count);
            Assert.False(view.Processes.Filter.IsVisible);

            Assert.True(view.Processes.Select(70));
            view.Processes.List.ContextMenu!.Open(view.Processes.List);
            Update(window);
            Assert.False(chain.IsEnabled);
            view.Processes.List.ContextMenu.Close();
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task P2002_5_KillProcessAsksForConfirmationAndTerminatesTheSession()
    {
        var (window, session, _) = Open(WithProcesses());
        try
        {
            var view = Assert.Single(window.GetVisualDescendants().OfType<ActivityMonitorView>());
            view.ProcessesPane.IsExpanded = true;
            Update(window);
            var asked = new List<int>();
            var answer = false;
            view.ConfirmKill = id =>
            {
                asked.Add(id);
                return Task.FromResult(answer);
            };
            var errors = new List<string>();
            view.ShowErrorBox = (title, message) =>
            {
                errors.Add(title + ": " + message);
                return Task.CompletedTask;
            };

            // "No" keeps the session.
            Assert.True(view.Processes.Select(58));
            var kill = Assert.Single(view.Processes.Menu.Items.OfType<Avalonia.Controls.MenuItem>(), item => item.Name == "ActivityMonitorKillProcess");
            kill.RaiseEvent(new RoutedEventArgs(Avalonia.Controls.MenuItem.ClickEvent));
            Update(window);
            Assert.Equal([58], asked);
            Assert.Empty(session.Monitor.Killed);

            // "Yes" runs KILL, logs it and refreshes the pane.
            answer = true;
            await view.KillAsync(view.Processes.Selected!);
            Update(window);
            Assert.Equal([58], session.Monitor.Killed);
            Assert.DoesNotContain(view.Processes.Shown, row => row.SessionId == 58);
            Assert.Contains("Killed session 58.", window.OutputLog.GetText("activityMonitor"), StringComparison.Ordinal);

            // The monitor's own session and system sessions are refused without asking.
            asked.Clear();
            await view.KillAsync(view.Processes.Shown.Single(row => row.SessionId == 61));
            await view.KillAsync(view.Processes.Shown.Single(row => row.SessionId == 1));
            Assert.Empty(asked);
            Assert.Equal(
                ["Kill Process: Session 61 is the Activity Monitor's own connection and cannot be killed from here.",
                    "Kill Process: Session 1 is a system session and cannot be killed."],
                errors);

            // Server errors (for example without ALTER ANY CONNECTION) go to the error box.
            errors.Clear();
            session.Monitor.KillFailure = new InvalidOperationException("User does not have permission to use the KILL statement.");
            await view.KillAsync(view.Processes.Shown.Single(row => row.SessionId == 70));
            Assert.Equal(["Kill Process: User does not have permission to use the KILL statement."], errors);
            Assert.Contains(view.Processes.Shown, row => row.SessionId == 70);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task P2002_DetailsShowsTheLastBatchAndCanKill()
    {
        var (window, session, _) = Open(WithProcesses());
        try
        {
            var view = Assert.Single(window.GetVisualDescendants().OfType<ActivityMonitorView>());
            view.ProcessesPane.IsExpanded = true;
            Update(window);
            view.ConfirmKill = _ => Task.FromResult(true);
            ActivityMonitorProcessDetailsDialog? shown = null;
            view.ShowDetails = dialog =>
            {
                shown = dialog;
                return Task.FromResult(true);
            };
            await view.ShowDetailsAsync(view.Processes.Shown.Single(row => row.SessionId == 57));
            Assert.NotNull(shown);
            Assert.Equal("Session 57 Details", shown.Title);
            Assert.Equal("UPDATE dbo.Orders SET Status = 2; -- session 57", shown.BatchText.Text);
            Assert.True(shown.BatchText.IsReadOnly);
            Assert.Equal("Kill Process", shown.KillButton.Content);
            Assert.Equal([57], session.Monitor.Killed);

            var captureDir = Environment.GetEnvironmentVariable("TSDM_CAPTURE_DIR");
            if (!string.IsNullOrWhiteSpace(captureDir))
            {
                view.OverviewPane.IsExpanded = false;
                session.Monitor.Processes.Insert(1, Process(57, state: "SUSPENDED", command: "UPDATE", blockedBy: 58, wait: 1500, waitType: "LCK_M_X"));
                await view.RefreshAsync();
                view.Processes.Select(59);
                Capture(window, captureDir, "P-09-processes");
            }
        }
        finally { window.Close(); }
    }
}
