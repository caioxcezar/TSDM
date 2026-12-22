using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Media.Imaging;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Dock.Avalonia.Controls;
using Dock.Model.Avalonia.Controls;
using Dock.Model.Controls;
using Tsdm.App;
using Tsdm.Core;
using Tsdm.Data;
using Xunit;

namespace Tsdm.UiTests;

public class XEventProfilerUiTests
{
    [AvaloniaFact]
    public async Task P2014_1_ConnectedServerShowsXEventProfilerFolderWithStandardAndTsql()
    {
        var session = new XEventServerSession();
        var window = new MainWindow();
        window.Show();
        try
        {
            var folder = await ExpandProfilerAsync(window, session);
            var tree = Assert.Single(window.GetVisualDescendants().OfType<TreeView>(), t => t.Name == "ObjectExplorerTree");
            Update(window);

            Assert.Equal("XEvent Profiler", folder.Text);
            Assert.Equal(["Standard", "TSQL"], folder.Children.Select(node => node.Text));
            Assert.All(folder.Children, node => Assert.Equal("xesession.stopped", node.IconKey));
            Assert.Contains(tree.GetVisualDescendants().OfType<TreeViewItem>(), item => item.DataContext == folder.Children[0]);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task P2014_2_DoubleClickStandardCreatesStartsSessionAndOpensLiveViewer()
    {
        var session = new XEventServerSession();
        var window = new MainWindow();
        window.Show();
        try
        {
            var folder = await ExpandProfilerAsync(window, session);
            var standard = folder.Children[0];
            var tree = Assert.Single(window.GetVisualDescendants().OfType<TreeView>(), t => t.Name == "ObjectExplorerTree");
            Update(window);
            var item = Assert.Single(tree.GetVisualDescendants().OfType<TreeViewItem>(), i => i.DataContext == standard);
            window.Explorer.SelectedNode = standard;
            session.Pending.Enqueue([Event(1, "sql_batch_completed", "SELECT * FROM dbo.Customers", "1532")]);

            item.RaiseEvent(new TappedEventArgs(InputElement.DoubleTappedEvent, null!) { Source = item });
            var view = await WaitForViewerAsync(window);

            Assert.Equal([XEventProfiler.StandardSessionName], session.Launched);
            Assert.Equal("srv01 - XEvent Profiler: Standard (Live Data)", FindTab(window, view).Title);
            Assert.True(view.IsFeeding);
            await WaitUntilAsync(window, () => view.Grid.RowCount == 1);
            Assert.Equal("SELECT * FROM dbo.Customers", view.Buffer.Events[0].GetValue("batch_text"));
            Assert.Equal("Receiving data: 1 events", view.Status.Text);

            // The tree reloads the folder, so the launched session shows its running icon.
            await WaitUntilAsync(window, () => folder.Children.Count == 2 && folder.Children[0].IconKey == "xesession.running");

            var captureDir = Environment.GetEnvironmentVariable("TSDM_CAPTURE_DIR");
            if (!string.IsNullOrWhiteSpace(captureDir))
            {
                session.Pending.Enqueue([
                    Event(2, "rpc_completed", string.Empty, "210"),
                    Event(3, "sql_batch_completed", "SELECT name FROM sys.databases", "804")]);
                await view.PollAsync();
                Capture(window, captureDir, "P-38");
            }

            // Launching again activates the open viewer instead of creating a second one.
            window.Explorer.SelectedNode = folder.Children[0];
            window.Commands[XEventProfiler.LaunchSessionCommandName].Execute(null);
            Update(window);
            Assert.Single(window.GetVisualDescendants().OfType<XEventViewerView>());
            Assert.Single(session.Launched);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task P2014_9_StatusShowsMissedAndWaitingEvents()
    {
        var session = new XEventServerSession();
        var window = new MainWindow();
        window.Show();
        try
        {
            var folder = await ExpandProfilerAsync(window, session);
            window.Explorer.SelectedNode = folder.Children[0];
            window.Commands[XEventProfiler.LaunchSessionCommandName].Execute(null);
            var view = await WaitForViewerAsync(window);
            view.Pause();
            await view.StartAsync();
            await WaitUntilAsync(window, () => session.Polls > 0 && view.Status.Text == "Receiving data: 0 events");

            session.Missed = 6;
            session.Waiting = 2;
            await view.PollAsync();
            Assert.Contains("events missed) (2 newer events waiting on the server)", view.Status.Text, StringComparison.Ordinal);

            // Waiting events were delivered; missed ones stay reported until Clear.
            session.Missed = 0;
            session.Waiting = 0;
            await view.PollAsync();
            Assert.EndsWith("events missed)", view.Status.Text, StringComparison.Ordinal);
            view.Clear();
            Assert.Equal("Receiving data: 0 events", view.Status.Text);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task P2014_7_PauseFreezesGridAndStopSessionTurnsNodeStoppedAfterRefresh()
    {
        var session = new XEventServerSession();
        var window = new MainWindow();
        window.Show();
        try
        {
            var folder = await ExpandProfilerAsync(window, session);
            window.Explorer.SelectedNode = folder.Children[0];
            window.Commands[XEventProfiler.LaunchSessionCommandName].Execute(null);
            var view = await WaitForViewerAsync(window);
            session.Pending.Enqueue([Event(1, "sql_batch_completed", "SELECT 1", "10")]);
            await view.PollAsync();
            Assert.Equal(1, view.Grid.RowCount);

            view.PauseButton.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
            Update(window);
            Assert.False(view.IsFeeding);
            Assert.True(view.StartButton.IsEnabled);
            Assert.False(view.PauseButton.IsEnabled);
            Assert.Equal("Paused: 1 events", view.Status.Text);

            session.Pending.Enqueue([Event(2, "sql_batch_completed", "SELECT 2", "12")]);
            var polls = session.Polls;
            await view.PollAsync();
            Assert.Equal(polls, session.Polls);
            Assert.Equal(1, view.Grid.RowCount);
            Assert.Empty(session.StateChanges);

            // Start resumes the feed of the running session and picks up what arrived meanwhile.
            view.StartButton.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
            await WaitUntilAsync(window, () => view.Grid.RowCount == 2);
            Assert.Empty(session.StateChanges);

            view.StopButton.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
            await WaitUntilAsync(window, () => !view.IsSessionRunning);
            Assert.Equal([(XEventProfiler.StandardSessionName, false)], session.StateChanges);
            Assert.False(view.StopButton.IsEnabled);
            Assert.Equal("Session stopped: 2 events", view.Status.Text);

            await window.Explorer.RefreshNodeAsync(folder);
            Update(window);
            Assert.Equal("xesession.stopped", folder.Children[0].IconKey);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task P2014_7_StopSessionFromTreeStopsServerSessionAndIconTurnsStopped()
    {
        var session = new XEventServerSession();
        session.States[XEventProfiler.TsqlSessionName] = XEventSessionState.Running;
        var window = new MainWindow();
        window.Show();
        try
        {
            var folder = await ExpandProfilerAsync(window, session);
            var tsql = folder.Children[1];
            Assert.Equal("xesession.running", tsql.IconKey);
            window.Explorer.SelectedNode = tsql;
            var stop = window.Commands[XEventProfiler.StopSessionCommandName];
            Assert.True(stop.CanExecute(null));
            Assert.False(window.Commands[XEventProfiler.StartSessionCommandName].CanExecute(null));

            stop.Execute(null);
            await WaitUntilAsync(window, () => session.StateChanges.Count == 1);
            Assert.Equal([(XEventProfiler.TsqlSessionName, false)], session.StateChanges);

            await window.Explorer.RefreshNodeAsync(folder);
            Update(window);
            Assert.Equal("xesession.stopped", folder.Children[1].IconKey);
            window.Explorer.SelectedNode = folder.Children[1];
            Assert.False(stop.CanExecute(null));
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task P2014_6_ManagementSessionStartSessionStartsTheServerSession()
    {
        var session = new XEventServerSession();
        var window = new MainWindow();
        window.Show();
        try
        {
            var language = ((DesktopApp)Application.Current!).Language;
            var (root, _) = window.Explorer.ConnectServer(session, key => language[key], language["ObjectExplorerServerNode"]);
            var management = root.Children.Single(node => node.FolderKind == ObjectExplorerFolderKind.Management);
            await window.Explorer.ExpandNodeAsync(management);
            var events = management.Children.Single(node => node.FolderKind == ObjectExplorerFolderKind.ExtendedEvents);
            await window.Explorer.ExpandNodeAsync(events);
            var sessions = events.Children.Single();
            await window.Explorer.ExpandNodeAsync(sessions);
            window.Explorer.SelectedNode = sessions.Children.Single(node => node.Text == "audit_trail");

            var start = window.Commands[XEventProfiler.StartSessionCommandName];
            Assert.True(start.CanExecute(null));
            start.Execute(null);
            await WaitUntilAsync(window, () => session.StateChanges.Count == 1);

            Assert.Equal([("audit_trail", true)], session.StateChanges);
            await WaitUntilAsync(window, () => sessions.Children.SingleOrDefault(node => node.Text == "audit_trail")?.IconKey == "xesession.running");
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task P2014_7_4_ClosingTheViewerStopsTheSessionWithoutDroppingIt()
    {
        var session = new XEventServerSession();
        var window = new MainWindow();
        window.Show();
        try
        {
            var folder = await ExpandProfilerAsync(window, session);
            window.Explorer.SelectedNode = folder.Children[0];
            window.Commands[XEventProfiler.LaunchSessionCommandName].Execute(null);
            var view = await WaitForViewerAsync(window);

            var (factory, _) = GetDock(window);
            factory.CloseDockable(FindTab(window, view));
            await WaitUntilAsync(window, () => session.StateChanges.Count == 1);

            Assert.Empty(window.GetVisualDescendants().OfType<XEventViewerView>());
            Assert.Equal([(XEventProfiler.StandardSessionName, false)], session.StateChanges);
            Assert.Equal(XEventSessionState.Stopped, session.States[XEventProfiler.StandardSessionName]);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task P2014_3_4_RowsShowTextAndDurationAndSelectingOneFillsDetails()
    {
        var session = new XEventServerSession();
        var window = new MainWindow { Width = 1100, Height = 640 };
        window.Show();
        try
        {
            var folder = await ExpandProfilerAsync(window, session);
            window.Explorer.SelectedNode = folder.Children[0];
            session.Pending.Enqueue([
                Event(1, "sql_batch_completed", "SELECT * FROM dbo.Customers", "1532"),
                Event(2, "rpc_completed", "exec sp_who", "210")]);
            window.Commands[XEventProfiler.LaunchSessionCommandName].Execute(null);
            var view = await WaitForViewerAsync(window);
            await WaitUntilAsync(window, () => view.Grid.RowCount == 2);

            Assert.Contains("batch_text", view.Definition.DefaultColumns);
            Assert.Contains("duration", view.Definition.DefaultColumns);
            Assert.Equal("SELECT * FROM dbo.Customers", ReadCell(view, 0, "batch_text"));
            Assert.Equal("1532", ReadCell(view, 0, "duration"));
            Assert.True(view.AutoScroll.IsChecked);

            view.Grid.Surface.MoveCurrentCell(1, 0);
            Update(window);
            Assert.Equal("rpc_completed", view.Details.Items.Cast<KeyValuePair<string, string>>().First().Value);
            view.Grid.Surface.MoveCurrentCell(0, 0);
            Update(window);
            Assert.Equal(
                ["name", "timestamp", "batch_text", "duration", "cpu_time", "client_app_name", "session_id"],
                view.Details.Items.Cast<KeyValuePair<string, string>>().Select(field => field.Key));
            Assert.Equal("SELECT * FROM dbo.Customers",
                view.Details.Items.Cast<KeyValuePair<string, string>>().Single(field => field.Key == "batch_text").Value);
            var captureDir = Environment.GetEnvironmentVariable("TSDM_CAPTURE_DIR");
            if (!string.IsNullOrWhiteSpace(captureDir))
                Capture(window, captureDir, "P-39");

            // Auto Scroll keeps the newest row visible as events arrive; off, the grid stays where it is.
            session.Pending.Enqueue([.. Enumerable.Range(3, 80).Select(i => Event(i, "sql_batch_completed", $"SELECT {i}", "1"))]);
            await view.PollAsync();
            await WaitUntilAsync(window, () => view.Grid.Surface.FirstRow > 0 && view.Grid.Surface.FirstRow == view.Grid.Surface.MaxFirstRow);
            view.AutoScroll.IsChecked = false;
            view.Grid.Surface.FirstRow = 0;
            session.Pending.Enqueue([Event(90, "sql_batch_completed", "SELECT 90", "1")]);
            await view.PollAsync();
            Update(window);
            Assert.Equal(0, view.Grid.Surface.FirstRow);

            // Clear empties the Details pane too.
            view.Clear();
            Assert.Empty(view.Details.Items);
        }
        finally
        {
            window.Close();
        }
    }

    private static string? ReadCell(XEventViewerView view, int row, string column) =>
        view.Buffer.Events[row].GetValue(column);

    [AvaloniaFact]
    public async Task P2014_7_7_LaunchFailureShowsErrorBoxAndOpensNoViewer()
    {
        var session = new XEventServerSession { LaunchFailure = new InvalidOperationException("ALTER ANY EVENT SESSION permission denied.") };
        var window = new MainWindow();
        window.Show();
        try
        {
            var folder = await ExpandProfilerAsync(window, session);
            window.Explorer.SelectedNode = folder.Children[0];
            window.Commands[XEventProfiler.LaunchSessionCommandName].Execute(null);
            await WaitUntilAsync(window, () => window.OwnedWindows.OfType<ErrorDialog>().Any());

            var dialog = Assert.Single(window.OwnedWindows.OfType<ErrorDialog>());
            Assert.Equal("XEvent Profiler", dialog.Title);
            Assert.Contains(dialog.GetVisualDescendants().OfType<TextBlock>(), text =>
                text.Text == "Unable to launch session 'QuickSessionStandard'.");
            Assert.Empty(window.GetVisualDescendants().OfType<XEventViewerView>());
            dialog.Close();
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task P2014_5_FilterOnDatabaseNameSalesHidesEventsFromOtherDatabases()
    {
        var session = new XEventServerSession();
        var window = new MainWindow { Width = 1100, Height = 640 };
        window.Show();
        try
        {
            var folder = await ExpandProfilerAsync(window, session);
            window.Explorer.SelectedNode = folder.Children[0];
            session.Pending.Enqueue([
                DbEvent(1, "sql_batch_completed", "SELECT * FROM dbo.Orders", "1200", "Sales"),
                DbEvent(2, "sql_batch_completed", "SELECT name FROM sys.databases", "45", "master"),
                DbEvent(3, "rpc_completed", "", "310", "Analytics", statement: "EXEC dbo.Rebuild")]);
            window.Commands[XEventProfiler.LaunchSessionCommandName].Execute(null);
            var view = await WaitForViewerAsync(window);
            await WaitUntilAsync(window, () => view.Grid.RowCount == 3);

            // Open the Filters dialog via Ctrl+R (P2-014 §8), add database_name = Sales, and confirm.
            var dialogTask = view.ShowFiltersDialogAsync();
            await WaitUntilAsync(window, () => window.OwnedWindows.OfType<XEventFiltersDialog>().Any());
            var dialog = Assert.Single(window.OwnedWindows.OfType<XEventFiltersDialog>());
            dialog.AddClause(new XEventFilterClause("database_name", XEventFilterOperator.Equals, "Sales"));
            var ok = Assert.Single(dialog.GetVisualDescendants().OfType<Button>(), b => b.Name == "XEventFiltersOkButton");
            ok.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
            await dialogTask;
            Update(window);

            Assert.Equal(1, view.Grid.RowCount);
            Assert.Equal("SELECT * FROM dbo.Orders", view.Projection.GetEvent(0)!.GetValue("batch_text"));
            Assert.Contains("(filtered: 1 of 3)", view.Status.Text, StringComparison.Ordinal);

            // Newly polled events from other databases stay hidden while Sales events appear.
            session.Pending.Enqueue([
                DbEvent(4, "sql_batch_completed", "SELECT 1", "10", "master"),
                DbEvent(5, "sql_batch_completed", "SELECT * FROM dbo.Invoices", "850", "Sales")]);
            await view.PollAsync();
            Update(window);

            Assert.Equal(2, view.Grid.RowCount);
            Assert.Contains("(filtered: 2 of 5)", view.Status.Text, StringComparison.Ordinal);
            Assert.All(Enumerable.Range(0, view.Grid.RowCount), r =>
                Assert.Equal("Sales", view.Projection.GetEvent(r)!.GetValue("database_name")));
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task P2014_6_ChooseColumnsAddsRemovesAndMergesGridColumns()
    {
        var session = new XEventServerSession();
        var window = new MainWindow { Width = 1100, Height = 640 };
        window.Show();
        try
        {
            var folder = await ExpandProfilerAsync(window, session);
            window.Explorer.SelectedNode = folder.Children[0];
            session.Pending.Enqueue([
                DbEvent(1, "sql_batch_completed", "SELECT * FROM dbo.Customers", "1532", "Sales"),
                DbEvent(2, "rpc_completed", "", "210", "Sales", statement: "EXEC dbo.GetOrders"),
                DbEvent(3, "sql_batch_completed", "SELECT name FROM sys.databases", "42", "master")]);
            window.Commands[XEventProfiler.LaunchSessionCommandName].Execute(null);
            var view = await WaitForViewerAsync(window);
            await WaitUntilAsync(window, () => view.Grid.RowCount == 3);

            Assert.DoesNotContain("database_name", view.Grid.Columns);
            Assert.Contains("cpu_time", view.Grid.Columns);

            var dialogTask = view.ShowChooseColumnsDialogAsync();
            await WaitUntilAsync(window, () => window.OwnedWindows.OfType<XEventChooseColumnsDialog>().Any());
            var dialog = Assert.Single(window.OwnedWindows.OfType<XEventChooseColumnsDialog>());

            // Add database_name from Available to Selected.
            dialog.AvailableList.SelectedItem = "database_name";
            var addBtn = Assert.Single(dialog.GetVisualDescendants().OfType<Button>(), b => b.Name == "XEventColumnsAddButton");
            addBtn.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));

            // Remove cpu_time from Selected.
            dialog.SelectedList.SelectedItem = "cpu_time";
            var removeBtn = Assert.Single(dialog.GetVisualDescendants().OfType<Button>(), b => b.Name == "XEventColumnsRemoveButton");
            removeBtn.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));

            // Create a merged column combining batch_text and statement.
            dialog.MergeNameInput.Text = "command";
            dialog.MergeSourceInput.Text = "batch_text, statement";
            var mergeBtn = Assert.Single(dialog.GetVisualDescendants().OfType<Button>(), b => b.Name == "XEventColumnsMergeButton");
            mergeBtn.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));

            var ok = Assert.Single(dialog.GetVisualDescendants().OfType<Button>(), b => b.Name == "XEventChooseColumnsOkButton");
            ok.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
            await dialogTask;
            Update(window);

            Assert.Contains("database_name", view.Grid.Columns);
            Assert.DoesNotContain("cpu_time", view.Grid.Columns);
            Assert.Contains("command", view.Grid.Columns);

            var commandCol = view.Grid.Columns.ToList().IndexOf("command");
            var dbCol = view.Grid.Columns.ToList().IndexOf("database_name");
            Assert.Equal("Sales", view.Projection.GetRowValues(0)[dbCol]);
            Assert.Equal("SELECT * FROM dbo.Customers", view.Projection.GetRowValues(0)[commandCol]);
            Assert.Equal("EXEC dbo.GetOrders", view.Projection.GetRowValues(1)[commandCol]);

            var captureDir = Environment.GetEnvironmentVariable("TSDM_CAPTURE_DIR");
            if (!string.IsNullOrWhiteSpace(captureDir))
            {
                view.ApplyFilter(new XEventFilter(XEventTimeRange.None,
                    [new XEventFilterClause("database_name", XEventFilterOperator.Equals, "Sales")]));
                Update(window);
                Capture(window, captureDir, "P-40");
            }
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task P2014_GroupingAndExportCsv_GroupsEventsAndExportsVisibleAndSelectedRows()
    {
        var session = new XEventServerSession();
        var window = new MainWindow { Width = 1100, Height = 640 };
        var tempDir = Path.Combine(Path.GetTempPath(), $"tsdm-xevent-export-{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);
        // The CSV separator follows the regional list separator; pin it so the expected commas hold on any host.
        var savedCulture = System.Globalization.CultureInfo.CurrentCulture;
        System.Globalization.CultureInfo.CurrentCulture = System.Globalization.CultureInfo.GetCultureInfo("en-US");
        window.Show();
        try
        {
            var folder = await ExpandProfilerAsync(window, session);
            window.Explorer.SelectedNode = folder.Children[0];
            session.Pending.Enqueue([
                DbEvent(1, "sql_batch_completed", "SELECT 1", "100", "Sales"),
                DbEvent(2, "sql_batch_completed", "SELECT 2", "300", "Sales"),
                DbEvent(3, "sql_batch_completed", "SELECT 3", "50", "master")]);
            window.Commands[XEventProfiler.LaunchSessionCommandName].Execute(null);
            var view = await WaitForViewerAsync(window);
            await WaitUntilAsync(window, () => view.Grid.RowCount == 3);

            // Configure grouping via the Grouping dialog.
            var dialogTask = view.ShowGroupingDialogAsync();
            await WaitUntilAsync(window, () => window.OwnedWindows.OfType<XEventGroupingDialog>().Any());
            var dialog = Assert.Single(window.OwnedWindows.OfType<XEventGroupingDialog>());
            dialog.AvailableList.SelectedItem = "database_name";
            Assert.Single(dialog.GetVisualDescendants().OfType<Button>(), b => b.Name == "XEventGroupingAddButton")
                .RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
            dialog.FunctionBox.SelectedIndex = 0; // SUM
            dialog.FieldBox.SelectedItem = "duration";
            Assert.Single(dialog.GetVisualDescendants().OfType<Button>(), b => b.Name == "XEventAddAggregationButton")
                .RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
            Assert.Single(dialog.GetVisualDescendants().OfType<Button>(), b => b.Name == "XEventGroupingOkButton")
                .RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
            await dialogTask;
            Update(window);

            Assert.Equal(["database_name", "Count", "SUM(duration)"], view.Grid.Columns);
            Assert.Equal(2, view.Grid.RowCount);
            Assert.Equal(["Sales", "2", "400"], view.Projection.GetRowValues(0));
            Assert.Equal(["master", "1", "50"], view.Projection.GetRowValues(1));
            Assert.Contains("(2 groups)", view.Status.Text, StringComparison.Ordinal);

            // Export all visible grouped rows to CSV.
            var allPath = Path.Combine(tempDir, "all.csv");
            view.PickExportPathOverride = _ => Task.FromResult<string?>(allPath);
            Assert.True(await view.ExportCsvAsync(selectedOnly: false));
            var allLines = File.ReadAllLines(allPath);
            Assert.Equal(3, allLines.Length);
            Assert.Equal("database_name,Count,SUM(duration)", allLines[0]);
            Assert.Equal("Sales,2,400", allLines[1]);
            Assert.Equal("master,1,50", allLines[2]);

            // Select only row 1 ("master") and export selected rows.
            view.Grid.Surface.MoveCurrentCell(1, 0);
            Update(window);
            var selectedPath = Path.Combine(tempDir, "selected.csv");
            view.PickExportPathOverride = _ => Task.FromResult<string?>(selectedPath);
            Assert.True(await view.ExportCsvAsync(selectedOnly: true));
            var selectedLines = File.ReadAllLines(selectedPath);
            Assert.Equal(2, selectedLines.Length);
            Assert.Equal("database_name,Count,SUM(duration)", selectedLines[0]);
            Assert.Equal("master,1,50", selectedLines[1]);
        }
        finally
        {
            System.Globalization.CultureInfo.CurrentCulture = savedCulture;
            window.Close();
            try { Directory.Delete(tempDir, recursive: true); } catch { /* best effort */ }
        }
    }

    [AvaloniaFact]
    public async Task P2014_ColumnHeaderSortPausesAutoScroll_AndFindBarJumpsToMatch()
    {
        var session = new XEventServerSession();
        var window = new MainWindow { Width = 1100, Height = 640 };
        window.Show();
        try
        {
            var folder = await ExpandProfilerAsync(window, session);
            window.Explorer.SelectedNode = folder.Children[0];
            session.Pending.Enqueue([
                DbEvent(1, "sql_batch_completed", "SELECT first", "500", "Sales"),
                DbEvent(2, "sql_batch_completed", "SELECT target_needle", "100", "master"),
                DbEvent(3, "sql_batch_completed", "SELECT third", "900", "Sales")]);
            window.Commands[XEventProfiler.LaunchSessionCommandName].Execute(null);
            var view = await WaitForViewerAsync(window);
            await WaitUntilAsync(window, () => view.Grid.RowCount == 3);

            Assert.True(view.AutoScroll.IsChecked);

            // Clicking the duration column header sorts ascending and pauses Auto Scroll.
            var durationCol = view.Grid.Columns.ToList().IndexOf("duration");
            Assert.True(view.Grid.Surface.InterceptColumnHeaderClick!(durationCol));
            Update(window);

            Assert.False(view.AutoScroll.IsChecked);
            Assert.Equal("100", view.Projection.GetEvent(0)!.GetValue("duration"));
            Assert.Equal("500", view.Projection.GetEvent(1)!.GetValue("duration"));
            Assert.Equal("900", view.Projection.GetEvent(2)!.GetValue("duration"));

            // Find bar jumps to the row containing "third".
            view.OpenFindBar(column: null);
            Assert.True(view.IsFindBarOpen);
            view.FindInput.Text = "third";
            Assert.True(view.FindNext());
            Assert.Equal(2, view.Grid.Surface.CurrentCell?.Row);
            Assert.Equal("SELECT third", view.SelectedEvent?.GetValue("batch_text"));
        }
        finally
        {
            window.Close();
        }
    }

    private static XEventRecord Event(long sequence, string name, string batchText, string duration) => new(
        sequence, name, new DateTime(2026, 11, 15, 14, 2, 11).AddSeconds(sequence),
        [new("batch_text", batchText), new("duration", duration), new("cpu_time", "0"),
            new("client_app_name", "TSDM"), new("session_id", "57")]);

    private static XEventRecord DbEvent(long sequence, string name, string batchText, string duration,
        string databaseName, string statement = "") => new(
        sequence, name, new DateTime(2026, 11, 15, 14, 2, 11).AddSeconds(sequence),
        [new("batch_text", batchText), new("statement", statement), new("database_name", databaseName),
            new("duration", duration), new("cpu_time", "0"),
            new("client_app_name", "TSDM"), new("session_id", "57")]);

    private static async Task<ObjectExplorerNode> ExpandProfilerAsync(MainWindow window, XEventServerSession session)
    {
        var language = ((DesktopApp)Application.Current!).Language;
        var (root, _) = window.Explorer.ConnectServer(session, key => language[key], language["ObjectExplorerServerNode"]);
        Update(window);
        var folder = root.Children.Single(node => node.FolderKind == ObjectExplorerFolderKind.XEventProfiler);
        await window.Explorer.ExpandNodeAsync(folder);
        Update(window);
        return folder;
    }

    private static async Task<XEventViewerView> WaitForViewerAsync(MainWindow window)
    {
        await WaitUntilAsync(window, () => window.GetVisualDescendants().OfType<XEventViewerView>().Any());
        return window.GetVisualDescendants().OfType<XEventViewerView>().Single();
    }

    [AvaloniaFact]
    public void P2014_ViewerDialogsLocalizeOperatorsCombinatorsAndAccessibleNames()
    {
        // ADR-0002: word operators, And/Or and accessible names come from ResX; symbols and SQL aggregates stay literal.
        var savedCulture = System.Globalization.CultureInfo.CurrentUICulture;
        var language = new Localizer(System.Globalization.CultureInfo.GetCultureInfo("pt-BR"),
            viewResources: [LocalizationTests.FixtureStrings, DesktopApp.AppStrings]);
        language.SelectLanguage("pt-BR");
        try
        {
            string[] fields = ["name", "database_name", "duration"];

            var filters = new XEventFiltersDialog(language, fields, XEventFilter.Empty);
            filters.Show();
            try
            {
                filters.AddClause(new XEventFilterClause("database_name", XEventFilterOperator.IsNull, string.Empty));
                filters.AddClause(new XEventFilterClause("name", XEventFilterOperator.Contains, "x", XEventFilterCombinator.Or));
                Dispatcher.UIThread.RunJobs();
                var boxes = filters.GetVisualDescendants().OfType<ComboBox>().ToArray();
                var operatorBox = boxes.First(b =>
                    Avalonia.Automation.AutomationProperties.GetName(b) == language["XEventFiltersColumnOperator"]);
                Assert.Equal(
                    ["=", "<>", "<", ">", "Contém (teste)", "Não contém (teste)", "É nulo (teste)", "Não é nulo (teste)"],
                    operatorBox.ItemsSource!.Cast<string>());
                Assert.Equal("É nulo (teste)", operatorBox.SelectedItem);
                var combinatorBox = boxes.Last(b =>
                    Avalonia.Automation.AutomationProperties.GetName(b) == language["XEventFiltersColumnAndOr"]);
                Assert.Equal(["E (teste)", "Ou (teste)"], combinatorBox.ItemsSource!.Cast<string>());
                Assert.Equal("Ou (teste)", combinatorBox.SelectedItem);
            }
            finally
            {
                filters.Close();
            }

            var columns = new XEventChooseColumnsDialog(language, ["name"], fields, new XEventColumnLayout(["name"], []));
            columns.Show();
            try
            {
                Assert.Equal("Adicionar colunas selecionadas (teste)", AccessibleName(columns, "XEventColumnsAddButton"));
                Assert.Equal("Remover colunas selecionadas (teste)", AccessibleName(columns, "XEventColumnsRemoveButton"));
                Assert.Equal("Adicionar todas as colunas (teste)", AccessibleName(columns, "XEventColumnsAddAllButton"));
                Assert.Equal("Campos de origem para mesclar (teste)", AccessibleName(columns, "XEventMergeColumnSourcesInput"));
            }
            finally
            {
                columns.Close();
            }

            var grouping = new XEventGroupingDialog(language, fields, XEventGrouping.None);
            grouping.Show();
            try
            {
                Assert.Equal("Adicionar coluna de agrupamento (teste)", AccessibleName(grouping, "XEventGroupingAddButton"));
                Assert.Equal("Remover coluna de agrupamento (teste)", AccessibleName(grouping, "XEventGroupingRemoveButton"));
                Assert.Equal("Função de agregação (teste)", AccessibleName(grouping, "XEventAggregationFunctionBox"));
                Assert.Equal("Campo de agregação (teste)", AccessibleName(grouping, "XEventAggregationFieldBox"));
                Assert.Equal(["SUM", "AVG", "MIN", "MAX"], grouping.FunctionBox.ItemsSource!.Cast<string>());
            }
            finally
            {
                grouping.Close();
            }
        }
        finally
        {
            System.Globalization.CultureInfo.CurrentUICulture = savedCulture;
        }

        static string? AccessibleName(Window dialog, string name) => Avalonia.Automation.AutomationProperties.GetName(
            Assert.Single(dialog.GetVisualDescendants().OfType<Control>(), c => c.Name == name));
    }

    private static async Task WaitUntilAsync(MainWindow window, Func<bool> condition)
    {
        for (var i = 0; i < 200 && !condition(); i++)
        {
            Update(window);
            await Task.Delay(5);
        }
        Update(window);
        Assert.True(condition());
    }

    private static (ShellDockFactory Factory, IRootDock Layout) GetDock(MainWindow window)
    {
        var host = window.GetVisualDescendants().OfType<DockControl>().First();
        return ((ShellDockFactory)host.Factory!, (IRootDock)host.Layout!);
    }

    private static Document FindTab(MainWindow window, XEventViewerView view)
    {
        var (factory, layout) = GetDock(window);
        return Assert.IsType<Document>(Assert.Single(factory.GetOpenDocuments(layout), doc => doc.Content == view));
    }

    private static void Capture(MainWindow window, string captureDir, string prefix)
    {
        Directory.CreateDirectory(captureDir);
        window.Width = 1100;
        window.Height = 640;
        foreach (var (variant, suffix) in new[] { (ThemeVariant.Light, "light"), (ThemeVariant.Dark, "dark") })
        {
            window.RequestedThemeVariant = variant;
            Update(window);
            Update(window);
            using var bitmap = new RenderTargetBitmap(new PixelSize(1100, 640), new Vector(96, 96));
            bitmap.Render(window);
            bitmap.Save(Path.Combine(captureDir, $"{prefix}-{suffix}.png"), new PngBitmapEncoderOptions());
        }
    }

    private static void Update(MainWindow window)
    {
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        Dispatcher.UIThread.RunJobs();
    }

    private sealed class XEventServerSession : IServerSession, IXEventSessionControl
    {
        public ConnectionProfile Profile { get; } = new("srv01", "sa");
        public ServerFacts Facts { get; } = new("srv01", "16.0.4135", "sa", Database: "master");
        public Dictionary<string, XEventSessionState> States { get; } = new(StringComparer.Ordinal)
        {
            ["audit_trail"] = XEventSessionState.Stopped
        };
        public List<string> Launched { get; } = [];
        public List<(string Name, bool Start)> StateChanges { get; } = [];
        public Queue<XEventRecord[]> Pending { get; } = new();
        public long Missed { get; set; }
        public long Waiting { get; set; }
        public Exception? LaunchFailure { get; init; }
        public int Polls { get; private set; }

        public Task<ServerFacts> RefreshFactsAsync(CancellationToken cancellationToken = default) => Task.FromResult(Facts);

        public Task LoadChildrenAsync(ObjectExplorerNode node, Action<ObjectExplorerNodeDescriptor> onChild,
            CancellationToken cancellationToken = default)
        {
            var children = node.FolderKind switch
            {
                ObjectExplorerFolderKind.XEventProfiler => XEventProfiler.CreateSessionNodes(States),
                ObjectExplorerFolderKind.Management => ObjectExplorerServerCatalog.CreateManagementFolders(),
                ObjectExplorerFolderKind.ExtendedEvents => ObjectExplorerServerCatalog.CreateExtendedEventsFolders(),
                ObjectExplorerFolderKind.EventSessions =>
                [
                    ObjectExplorerServerCatalog.CreateObject("audit_trail",
                        States["audit_trail"] == XEventSessionState.Running
                            ? ObjectExplorerNodeKind.RunningEventSession : ObjectExplorerNodeKind.StoppedEventSession, 7)
                ],
                _ => (IReadOnlyList<ObjectExplorerNodeDescriptor>)[]
            };
            foreach (var child in children)
                onChild(child);
            return Task.CompletedTask;
        }

        public Task LaunchProfilerSessionAsync(XEventProfilerSessionDefinition definition, CancellationToken cancellationToken = default)
        {
            if (LaunchFailure != null)
                return Task.FromException(LaunchFailure);
            Launched.Add(definition.SessionName);
            States[definition.SessionName] = XEventSessionState.Running;
            return Task.CompletedTask;
        }

        public Task SetSessionStateAsync(string sessionName, bool start, CancellationToken cancellationToken = default)
        {
            StateChanges.Add((sessionName, start));
            States[sessionName] = start ? XEventSessionState.Running : XEventSessionState.Stopped;
            return Task.CompletedTask;
        }

        public Task<XEventPollResult> PollEventsAsync(string sessionName, long lastSequence, CancellationToken cancellationToken = default)
        {
            Polls++;
            var running = States.GetValueOrDefault(sessionName) == XEventSessionState.Running;
            var events = running && Pending.TryDequeue(out var next) ? next : [];
            return Task.FromResult(new XEventPollResult(running, events,
                events.Length > 0 ? events[^1].Sequence : lastSequence, Missed, Waiting));
        }

        public Task<IQuerySession> OpenQuerySessionAsync(CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<IQuerySession> OpenQuerySessionAsync(string database, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
