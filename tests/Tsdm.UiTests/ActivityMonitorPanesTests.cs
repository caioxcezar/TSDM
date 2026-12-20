using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using Tsdm.App;
using Tsdm.Core;
using Xunit;

namespace Tsdm.UiTests;

/// <summary>P2-002 Resource Waits, Data File I/O, Expensive Queries and shared column controls (issue #148).</summary>
public partial class ActivityMonitorTests
{
    private const string SamplePlanXml = """
        <ShowPlanXML xmlns="http://schemas.microsoft.com/sqlserver/2004/07/showplan" Version="1.5" Build="16.0.4135">
          <BatchSequence>
            <Batch>
              <Statements>
                <StmtSimple StatementText="SELECT TOP (10) * FROM dbo.Orders;" StatementId="1" StatementCompId="1" StatementType="SELECT" StatementSubTreeCost="0.012" StatementEstRows="10">
                  <QueryPlan>
                    <RelOp NodeId="0" PhysicalOp="Clustered Index Scan" LogicalOp="Clustered Index Scan" EstimateRows="10" EstimateCPU="0.002" EstimateIO="0.01" AvgRowSize="32" EstimatedTotalSubtreeCost="0.012">
                      <IndexScan>
                        <Object Database="[Sales]" Schema="[dbo]" Table="[Orders]" Index="[PK_Orders]" />
                      </IndexScan>
                    </RelOp>
                  </QueryPlan>
                </StmtSimple>
              </Statements>
            </Batch>
          </BatchSequence>
        </ShowPlanXML>
        """;

    private static MonitorServerSession WithAllPanes()
    {
        var session = WithProcesses();
        session.Monitor.Waits.AddRange(
        [
            new("LCK_M_X", 10, 4000),
            new("PAGEIOLATCH_SH", 25, 2000),
            new("WRITELOG", 5, 1000),
            new("SLEEP_TASK", 500, 900_000)
        ]);
        const long mb = 1024 * 1024;
        session.Monitor.DataFileIo.AddRange(
        [
            new(1, 1, "master", "/var/opt/mssql/data/master.mdf", 10, 4 * mb, 2, 1 * mb, 50),
            new(5, 1, "Sales", "/var/opt/mssql/data/Sales.mdf", 40, 20 * mb, 10, 5 * mb, 200),
            new(5, 2, "Sales", "/var/opt/mssql/data/Sales_log.ldf", 2, 1 * mb, 30, 10 * mb, 120)
        ]);
        var planHandle = new byte[] { 0x06, 0x00, 0x05, 0x00, 0xAA, 0xBB };
        session.Monitor.PlansByHexHandle[Convert.ToHexString(planHandle)] = SamplePlanXml;
        session.Monitor.RecentExpensiveQueries.AddRange(
        [
            new("SELECT TOP (10) * FROM dbo.Orders;", 12.0, 45.5, 2.0, 0.0, 120.0, 18.4, 1, "Sales", planHandle),
            new("UPDATE dbo.Inventory SET Qty = Qty - 1;", 6.0, 22.0, 0.5, 3.0, 40.0, 9.5, 2, "Sales"),
            new("SELECT name FROM sys.databases;", 30.0, 1.5, 0.0, 0.0, 5.0, 0.8, 1, "")
        ]);
        session.Monitor.ActiveExpensiveQueries.AddRange(
        [
            new("SELECT * FROM dbo.Orders WHERE Status = 1;", 1.0, 88.0, 5.0, 0.0, 300.0, 1450.0, 1, "Sales", planHandle, 57, 1450, 250, 4096),
            new("BACKUP DATABASE Sales TO DISK = N'/tmp/sales.bak';", 0.5, 15.0, 20.0, 0.0, 80.0, 5000.0, 1, "master", null, 62, 5000, 0, 8192)
        ]);
        return session;
    }

    [AvaloniaFact]
    public void P2002_4_ColumnsCanBeSortedReorderedAndFilteredFromHeaders()
    {
        var (window, session, clock) = Open(WithAllPanes());
        try
        {
            var view = Assert.Single(window.GetVisualDescendants().OfType<ActivityMonitorView>());
            view.OverviewPane.IsExpanded = false;
            view.ProcessesPane.IsExpanded = true;
            view.DataFileIoPane.IsExpanded = true;
            Update(window);

            // 1. Sort from header click (Data File I/O: FileName ascending then descending).
            var fileNameHeader = view.DataFileIo.HeaderButton("FileName");
            fileNameHeader.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Update(window);
            var expectedAscending = session.Monitor.DataFileIo
                .Select(row => row.FileName)
                .OrderBy(name => name, StringComparer.CurrentCultureIgnoreCase)
                .ToArray();
            Assert.Equal(expectedAscending, view.DataFileIo.Shown.Select(row => row.FileName));
            Assert.Equal("File Name ▲", ((TextBlock)fileNameHeader.Content!).Text);

            fileNameHeader.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Update(window);
            Assert.Equal(expectedAscending[^1], view.DataFileIo.Shown[0].FileName);
            Assert.Equal("File Name ▼", ((TextBlock)fileNameHeader.Content!).Text);

            // 2. Reorder columns via pointer drag on header (move Database after FileName).
            var dbHeader = view.DataFileIo.HeaderButton("Database");
            var start = dbHeader.TranslatePoint(new Point(20, 8), window)!.Value;
            var end = fileNameHeader.TranslatePoint(new Point(80, 8), window)!.Value;
            window.MouseDown(start, MouseButton.Left);
            window.MouseMove(new Point((start.X + end.X) / 2, start.Y), RawInputModifiers.LeftMouseButton);
            window.MouseMove(end, RawInputModifiers.LeftMouseButton);
            window.MouseUp(end, MouseButton.Left);
            Update(window);

            Assert.Equal(["FileName", "Database", "MbPerSecRead", "MbPerSecWritten", "ResponseTime"],
                view.DataFileIo.State.Columns.Select(column => column.Name));

            // 3. Filter from header drop-down menu ((All), (Blanks), (NonBlanks), distinct values).
            var dbFilterMenu = view.DataFileIo.BuildFilterMenu(view.DataFileIo.State.Columns.Single(column => column.Name == "Database"));
            var items = dbFilterMenu.Items.OfType<MenuItem>().ToList();
            Assert.Equal(["(All)", "(Blanks)", "(NonBlanks)", "master", "Sales"],
                items.Select(item => (string?)item.Header));
            Click(items.Single(item => (string?)item.Header == "Sales"));
            Update(window);
            Assert.Equal(2, view.DataFileIo.Shown.Count);
            Assert.All(view.DataFileIo.Shown, row => Assert.Equal("Sales", row.Database));
            Assert.Equal("▼", view.DataFileIo.FilterButton("Database").Content);

            // Reorder + filter survive periodic refresh.
            clock.Advance(TimeSpan.FromSeconds(10));
            Update(window);
            Assert.Equal(["FileName", "Database", "MbPerSecRead", "MbPerSecWritten", "ResponseTime"],
                view.DataFileIo.State.Columns.Select(column => column.Name));
            Assert.Equal(2, view.DataFileIo.Shown.Count);

            // Reset to (All) restores all rows.
            var resetMenu = view.DataFileIo.BuildFilterMenu(view.DataFileIo.State.Columns.Single(column => column.Name == "Database"));
            Click(resetMenu.Items.OfType<MenuItem>().Single(item => (string?)item.Header == "(All)"));
            Update(window);
            Assert.Equal(3, view.DataFileIo.Shown.Count);

            // 4. Same shared column filter works on Processes (including (Blanks) and (NonBlanks)) and Recent Expensive Queries.
            var taskStateColumn = view.Processes.Grid.State.Columns.Single(column => column.Name == "TaskState");
            var blanksMenu = view.Processes.Grid.BuildFilterMenu(taskStateColumn);
            Click(blanksMenu.Items.OfType<MenuItem>().Single(item => (string?)item.Header == "(Blanks)"));
            Update(window);
            Assert.Equal([58, 70], view.Processes.Shown.Select(row => row.SessionId));

            var nonBlanksMenu = view.Processes.Grid.BuildFilterMenu(taskStateColumn);
            Click(nonBlanksMenu.Items.OfType<MenuItem>().Single(item => (string?)item.Header == "(NonBlanks)"));
            Update(window);
            Assert.Equal([1, 57, 59, 61], view.Processes.Shown.Select(row => row.SessionId));

            Assert.True(view.Processes.Grid.MoveColumn("Login", 0));
            Assert.Equal("Login", view.Processes.Grid.State.Columns[0].Name);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void P2002_WaitsIoAndExpensiveQueriesPollWhenExpandedAndStopWhenCollapsed()
    {
        var (window, session, clock) = Open(WithAllPanes());
        try
        {
            var view = Assert.Single(window.GetVisualDescendants().OfType<ActivityMonitorView>());
            // Collapsed on open: none of the four panes query the server.
            Assert.Equal(0, session.Monitor.WaitReads);
            Assert.Equal(0, session.Monitor.DataFileIoReads);
            Assert.Equal(0, session.Monitor.RecentExpensiveQueryReads);
            Assert.Equal(0, session.Monitor.ActiveExpensiveQueryReads);

            clock.Advance(TimeSpan.FromSeconds(10));
            Update(window);
            Assert.Equal(0, session.Monitor.WaitReads);
            Assert.Equal(0, session.Monitor.DataFileIoReads);
            Assert.Equal(0, session.Monitor.RecentExpensiveQueryReads);
            Assert.Equal(0, session.Monitor.ActiveExpensiveQueryReads);

            // Expand all four panes -> immediate poll populates them.
            view.ResourceWaitsPane.IsExpanded = true;
            view.DataFileIoPane.IsExpanded = true;
            view.RecentExpensiveQueriesPane.IsExpanded = true;
            view.ActiveExpensiveQueriesPane.IsExpanded = true;
            Update(window);

            Assert.Equal(["Buffer I/O", "Lock", "Logging"],
                view.ResourceWaits.Shown.Select(row => row.WaitCategory).Order());
            Assert.Equal(3, view.DataFileIo.Shown.Count);
            Assert.Equal(3, view.RecentExpensiveQueries.Shown.Count);
            Assert.Equal(2, view.ActiveExpensiveQueries.Shown.Count);

            // Advance counters and tick 10s -> rates update.
            session.Monitor.Waits[0] = new("LCK_M_X", 20, 9000); // +5000 ms in 10s => 500 ms/sec
            const long mb = 1024 * 1024;
            session.Monitor.DataFileIo[1] = new(5, 1, "Sales", "/var/opt/mssql/data/Sales.mdf", 50, 40 * mb, 20, 15 * mb, 400); // +20MB read, +10MB write, +20 ops, +200ms stall
            clock.Advance(TimeSpan.FromSeconds(10));
            Update(window);

            var lockWait = Assert.Single(view.ResourceWaits.Shown, row => row.WaitCategory == "Lock");
            Assert.Equal(500.0, lockWait.WaitTimeMsPerSec, 3);
            Assert.Equal(0.5, lockWait.AverageWaiterCount, 3);
            var salesIo = Assert.Single(view.DataFileIo.Shown, row => row.FileName.EndsWith("Sales.mdf", StringComparison.Ordinal));
            Assert.Equal(2.0, salesIo.MbPerSecRead, 3);
            Assert.Equal(1.0, salesIo.MbPerSecWritten, 3);
            Assert.Equal(10.0, salesIo.ResponseTimeMs, 3);

            // Collapse Resource Waits and Active Expensive Queries -> their reads stop while others continue.
            var waitReads = session.Monitor.WaitReads;
            var activeReads = session.Monitor.ActiveExpensiveQueryReads;
            var ioReads = session.Monitor.DataFileIoReads;
            var recentReads = session.Monitor.RecentExpensiveQueryReads;
            view.ResourceWaitsPane.IsExpanded = false;
            view.ActiveExpensiveQueriesPane.IsExpanded = false;
            Update(window);

            clock.Advance(TimeSpan.FromSeconds(20));
            Update(window);
            Assert.Equal(waitReads, session.Monitor.WaitReads);
            Assert.Equal(activeReads, session.Monitor.ActiveExpensiveQueryReads);
            Assert.Equal(ioReads + 2, session.Monitor.DataFileIoReads);
            Assert.Equal(recentReads + 2, session.Monitor.RecentExpensiveQueryReads);

            var captureDir = Environment.GetEnvironmentVariable("TSDM_CAPTURE_DIR");
            if (!string.IsNullOrWhiteSpace(captureDir))
            {
                view.OverviewPane.IsExpanded = false;
                view.ProcessesPane.IsExpanded = false;
                view.ResourceWaitsPane.IsExpanded = true;
                view.DataFileIoPane.IsExpanded = true;
                view.RecentExpensiveQueriesPane.IsExpanded = true;
                Update(window);
                Capture(window, captureDir, "P-10-panes");
            }
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task P2002_ExpensiveQueriesContextMenu_EditQueryTextAndShowExecutionPlan()
    {
        var (window, _, _) = Open(WithAllPanes());
        try
        {
            var view = Assert.Single(window.GetVisualDescendants().OfType<ActivityMonitorView>());
            view.RecentExpensiveQueriesPane.IsExpanded = true;
            Update(window);

            var first = view.RecentExpensiveQueries.Shown.Single(row => row.QueryText.Contains("dbo.Orders", StringComparison.Ordinal));
            view.RecentExpensiveQueries.Grid.List.SelectedItem = first;
            Update(window);

            var editItem = Assert.Single(view.RecentExpensiveQueries.Menu.Items.OfType<MenuItem>(),
                item => item.Name == "ActivityMonitorRecentExpensiveQueriesEditQueryText");
            var planItem = Assert.Single(view.RecentExpensiveQueries.Menu.Items.OfType<MenuItem>(),
                item => item.Name == "ActivityMonitorRecentExpensiveQueriesShowExecutionPlan");
            Assert.True(editItem.IsEnabled);
            Assert.True(planItem.IsEnabled);

            // Edit Query Text opens a new query document containing the SQL text.
            Click(editItem);
            Update(window);
            var (factory, layout) = GetDock(window);
            var queryDoc = Assert.Single(factory.GetOpenDocuments(layout).Select(doc => doc.Content).OfType<QueryDocumentView>());
            Assert.Contains("SELECT TOP (10) * FROM dbo.Orders;", queryDoc.Editor.Text, StringComparison.Ordinal);

            // Show Execution Plan fetches the XML and opens an ExecutionPlanView tab.
            await view.ShowExecutionPlanAsync(first);
            Update(window);
            var planView = Assert.Single(factory.GetOpenDocuments(layout).Select(doc => doc.Content).OfType<ExecutionPlanView>());
            Assert.NotNull(planView.Plan);
            Assert.Single(planView.Plan!.Statements);

            // Row without a cached plan disables Show Execution Plan and reports unavailable if invoked.
            var withoutPlan = view.RecentExpensiveQueries.Shown.First(row => row.PlanHandle is null);
            view.RecentExpensiveQueries.Grid.List.SelectedItem = withoutPlan;
            Update(window);
            Assert.False(planItem.IsEnabled);

            var errors = new List<string>();
            view.ShowErrorBox = (title, message) =>
            {
                errors.Add(title + ": " + message);
                return Task.CompletedTask;
            };
            await view.ShowExecutionPlanAsync(withoutPlan with { PlanHandle = [0x01, 0x02] });
            Assert.Equal(["Show Execution Plan: The execution plan for this query is no longer in the plan cache."], errors);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task P2002_KeyboardShortcuts_CycleExpandCollapseAndCopy()
    {
        var (window, _, _) = Open(WithAllPanes());
        try
        {
            var view = Assert.Single(window.GetVisualDescendants().OfType<ActivityMonitorView>());
            view.ResourceWaitsPane.IsExpanded = true;
            Update(window);

            // '-' collapses all panes; '+' expands all panes (P2-002 §8).
            Assert.True(ActivityMonitorView.FocusPane(view.OverviewPane));
            Press(window, Key.OemMinus, RawInputModifiers.None, PhysicalKey.Minus, "-");
            Assert.All(view.Panes, pane => Assert.False(pane.IsExpanded));

            Press(window, Key.OemPlus, RawInputModifiers.None, PhysicalKey.Equal, "+");
            Assert.All(view.Panes, pane => Assert.True(pane.IsExpanded));

            // Ctrl+- collapses the focused pane; Ctrl++ expands it.
            Assert.True(ActivityMonitorView.FocusPane(view.OverviewPane));
            Press(window, Key.OemMinus, RawInputModifiers.Control, PhysicalKey.Minus, "-");
            Assert.False(view.OverviewPane.IsExpanded);
            Assert.True(view.ProcessesPane.IsExpanded);

            Press(window, Key.OemPlus, RawInputModifiers.Control, PhysicalKey.Equal, "+");
            Assert.True(view.OverviewPane.IsExpanded);

            // F6 cycles to the next pane.
            Press(window, Key.F6, RawInputModifiers.None, PhysicalKey.F6, null);
            Assert.True(view.ProcessesPane.IsKeyboardFocusWithin);

            // Ctrl+C copies row in current column order; Ctrl+Shift+C copies active cell.
            var copied = new List<string>();
            view.DataFileIo.CopyText = text =>
            {
                copied.Add(text);
                return Task.CompletedTask;
            };
            view.DataFileIo.MoveColumn("FileName", 0);
            view.DataFileIo.List.SelectedIndex = 0;
            view.DataFileIo.ActiveColumnIndex = 0;
            await view.DataFileIo.CopySelectedRowAsync();
            await view.DataFileIo.CopySelectedCellAsync();
            Assert.Equal(2, copied.Count);
            Assert.StartsWith(view.DataFileIo.Shown[0].FileName + "\t" + view.DataFileIo.Shown[0].Database, copied[0], StringComparison.Ordinal);
            Assert.Equal(view.DataFileIo.Shown[0].FileName, copied[1]);
        }
        finally { window.Close(); }
    }
}
