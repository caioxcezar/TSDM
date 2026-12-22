using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.LogicalTree;
using Avalonia.Media.Imaging;
using Avalonia.Platform.Storage;
using Avalonia.Styling;
using Avalonia.VisualTree;
using Dock.Model.Avalonia.Controls;
using Tsdm.App;
using Tsdm.Core;
using Tsdm.Data;
using Xunit;

namespace Tsdm.UiTests;

public partial class QueryDocumentTests
{
    private static string ScanPlan(string statement, string? actualRows) => $"""
        <ShowPlanXML xmlns="http://schemas.microsoft.com/sqlserver/2004/07/showplan" Version="1.5">
          <BatchSequence><Batch><Statements>
            <StmtSimple StatementText="{statement}" StatementSubTreeCost="0.5">
              <QueryPlan>
                <RelOp NodeId="0" PhysicalOp="Nested Loops" LogicalOp="Inner Join" EstimateRows="2" EstimatedTotalSubtreeCost="0.5">
                  {(actualRows is null ? "" : $"<RunTimeInformation><RunTimeCountersPerThread Thread=\"0\" ActualRows=\"{actualRows}\" ActualExecutions=\"1\" /></RunTimeInformation>")}
                  <NestedLoops>
                    <RelOp NodeId="1" PhysicalOp="Clustered Index Scan" LogicalOp="Clustered Index Scan" EstimateRows="2" EstimatedTotalSubtreeCost="0.3">
                      {(actualRows is null ? "" : $"<RunTimeInformation><RunTimeCountersPerThread Thread=\"0\" ActualRows=\"{actualRows}\" ActualExecutions=\"1\" /></RunTimeInformation>")}
                      <IndexScan><Object Table="[Customers]" Index="[PK_Customers]" /></IndexScan>
                    </RelOp>
                  </NestedLoops>
                </RelOp>
              </QueryPlan>
            </StmtSimple>
          </Statements></Batch></BatchSequence>
        </ShowPlanXML>
        """;

    // Each section's heading and statement text, then one description per operator node (root first).
    private static string[] PlanLines(ResultsPane pane) =>
        [.. pane.ExecutionPlan.GetLogicalDescendants().OfType<StackPanel>()
            .Where(section => section.Classes.Contains("executionPlanSection"))
            .SelectMany(section => section.Children.OfType<TextBlock>().Select(text => text.Text ?? string.Empty)
                .Concat(section.GetLogicalDescendants().OfType<Border>().Where(node => node.Tag is ExecutionPlanOperator)
                    .Select(node => AutomationProperties.GetName(node) ?? string.Empty)))];

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task P2001_1_CtrlL_ShowsExecutionPlanTabWithoutRunningTheQuery(bool dark)
    {
        using var paths = new TemporaryMessageSettings();
        var app = Assert.IsType<DesktopApp>(Application.Current);
        var original = app.SelectedTheme;
        app.SelectTheme(dark ? ThemeVariant.Dark : ThemeVariant.Light);
        var session = new FakeQuerySession
        {
            OnExecute = SelectTwoCustomers,
            PlanFor = sql => ScanPlan(sql.Trim(), actualRows: null)
        };
        var window = new MainWindow(settings: paths.Store)
        {
            Width = 1200,
            Height = 820,
            ServerConnection = _ => Task.FromResult<IQuerySession>(session)
        };
        window.Show();
        try
        {
            var tab = OpenSelect(window);
            var view = Assert.IsType<QueryDocumentView>(tab.Content);
            var pane = view.ResultsPane;
            view.Editor.Text = "SELECT CustomerId, Day FROM Customers;\nGO\nDELETE Customers;";
            Assert.True(view.Editor.TextArea.Focus());
            var estimated = FindQueryAction(window, "EstimatedPlan");
            Assert.True(estimated.Command!.CanExecute(null));

            Press(window, Key.L, RawInputModifiers.Control, PhysicalKey.L, "l");
            Update(window);
            Update(window);

            // Nothing executed: no batch reached ExecuteAsync and no result set is shown.
            Assert.Empty(session.Sent);
            Assert.Equal(["SELECT CustomerId, Day FROM Customers;\n", "DELETE Customers;"], session.EstimatedPlanRequests);
            Assert.False(pane.ResultsTab.IsVisible);
            Assert.Equal([pane.MessagesTab, pane.ExecutionPlanTab],
                pane.Tabs.Items.OfType<TabItem>().Where(item => item.IsVisible));
            Assert.Same(pane.ExecutionPlanTab, pane.Tabs.SelectedItem);
            Assert.Equal("Execution plan", AutomationProperties.GetName(pane.ExecutionPlanTab));
            Assert.DoesNotContain("row", pane.MessagesText, StringComparison.OrdinalIgnoreCase);
            var lines = PlanLines(pane);
            Assert.Equal("Query 1: Query cost (relative to the batch): 100%", lines[0]);
            Assert.Equal("SELECT CustomerId, Day FROM Customers;", lines[1]);
            Assert.Equal("Nested Loops (Inner Join)  ·  Cost: 40 %  ·  Estimated rows: 2", lines[2]);
            Assert.Equal("Clustered Index Scan  ·  [Customers].[PK_Customers]  ·  Cost: 60 %  ·  Estimated rows: 2", lines[3]);
            Assert.Contains("Query 2: Query cost (relative to the batch): 100%", lines);
            Assert.DoesNotContain(lines, line => line.Contains("Actual rows", StringComparison.Ordinal));

            if (Environment.GetEnvironmentVariable("TSDM_CAPTURE_P01_SCREENSHOTS") is { Length: > 0 } directory)
            {
                view.RowDefinitions[Grid.GetRow(pane)].Height = new GridLength(460);
                Update(window);
                Directory.CreateDirectory(directory);
                using var bitmap = new RenderTargetBitmap(PixelSize.FromSize(window.ClientSize, 1), new Vector(96, 96));
                bitmap.Render(window);
                bitmap.Save(Path.Combine(directory, dark ? "P-01-estimated-dark.png" : "P-01-estimated-light.png"),
                    new PngBitmapEncoderOptions());
            }

            // A normal execution clears the previous plan (QE-006 §7 Clearing).
            await State(tab).ExecuteAsync();
            Update(window);
            Assert.False(pane.ExecutionPlanTab.IsVisible);
            Assert.Same(pane.ResultsTab, pane.Tabs.SelectedItem);
        }
        finally
        {
            window.Close();
            app.SelectTheme(original);
        }
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task P2001_2_IncludeActualPlanShowsResultsAndPlanWithActualRowCounts(bool dark)
    {
        using var paths = new TemporaryMessageSettings();
        var app = Assert.IsType<DesktopApp>(Application.Current);
        var original = app.SelectedTheme;
        app.SelectTheme(dark ? ThemeVariant.Dark : ThemeVariant.Light);
        var session = new FakeQuerySession
        {
            OnExecute = SelectTwoCustomers,
            PlanFor = sql => ScanPlan(sql.Trim(), actualRows: "2")
        };
        var window = new MainWindow(settings: paths.Store)
        {
            Width = 1200,
            Height = 820,
            ServerConnection = _ => Task.FromResult<IQuerySession>(session)
        };
        window.Show();
        try
        {
            var tab = OpenSelect(window);
            var view = Assert.IsType<QueryDocumentView>(tab.Content);
            var document = State(tab);
            var pane = view.ResultsPane;
            var include = FindQueryAction(window, "ActualPlan");
            var toolbar = Assert.Single(window.GetVisualDescendants().OfType<ToggleButton>(),
                button => button.Name == "ActualPlan");
            Assert.False(include.IsChecked);

            Assert.True(view.Editor.TextArea.Focus());
            Press(window, Key.M, RawInputModifiers.Control, PhysicalKey.M, "m");
            Assert.True(document.IsToggled("ActualPlan"));
            Assert.True(include.IsChecked);
            Assert.True(toolbar.IsChecked);
            Assert.True(Assert.Single(view.Editor.ContextMenu!.Items.OfType<MenuItem>(),
                item => item.Name == "ActualPlan").IsChecked);

            await document.ExecuteAsync();
            Update(window);

            Assert.Equal(1, session.ActualPlanRuns);
            Assert.Equal(["1|2026-11-15", "2|NULL"], Rows(Assert.Single(pane.Grids)));
            Assert.Equal([pane.ResultsTab, pane.MessagesTab, pane.ExecutionPlanTab],
                pane.Tabs.Items.OfType<TabItem>().Where(item => item.IsVisible));
            // Results stay the active tab after an execution; the plan is one click away.
            Assert.Same(pane.ResultsTab, pane.Tabs.SelectedItem);
            var lines = PlanLines(pane);
            Assert.Equal("Nested Loops (Inner Join)  ·  Cost: 40 %  ·  Estimated rows: 2  ·  Actual rows: 2", lines[2]);
            Assert.EndsWith("Actual rows: 2", lines[3], StringComparison.Ordinal);

            if (Environment.GetEnvironmentVariable("TSDM_CAPTURE_P01_SCREENSHOTS") is { Length: > 0 } directory)
            {
                pane.Tabs.SelectedItem = pane.ExecutionPlanTab;
                view.RowDefinitions[Grid.GetRow(pane)].Height = new GridLength(460);
                Update(window);
                Directory.CreateDirectory(directory);
                using var bitmap = new RenderTargetBitmap(PixelSize.FromSize(window.ClientSize, 1), new Vector(96, 96));
                bitmap.Render(window);
                bitmap.Save(Path.Combine(directory, dark ? "P-01-actual-dark.png" : "P-01-actual-light.png"),
                    new PngBitmapEncoderOptions());
            }

            Invoke(include);
            Assert.False(document.IsToggled("ActualPlan"));
            await document.ExecuteAsync();
            Update(window);
            Assert.Equal(1, session.ActualPlanRuns);
            Assert.False(pane.ExecutionPlanTab.IsVisible);
        }
        finally
        {
            window.Close();
            app.SelectTheme(original);
        }
    }

    [AvaloniaFact]
    public void P2001_2_IncludeActualPlanDefaultAppliesPerEditor()
    {
        using var paths = new TemporaryMessageSettings();
        paths.Store.Set(SettingsStore.QueryIncludeActualExecutionPlan, true);
        var window = new MainWindow(settings: paths.Store);
        window.Show();
        try
        {
            var first = OpenSelect(window);
            Assert.True(FindQueryAction(window, "ActualPlan").IsChecked);
            var second = OpenSelect(window);
            Invoke(FindQueryAction(window, "ActualPlan"));
            Assert.False(State(second).IsToggled("ActualPlan"));
            Assert.True(State(first).IsToggled("ActualPlan"));
        }
        finally { window.Close(); }
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task P2001_3_ClickingPlanOperatorPopulatesPropertiesWindowAndRevertsOnTabSwitchOrDeselect(bool dark)
    {
        const string richPlan = """
            <ShowPlanXML xmlns="http://schemas.microsoft.com/sqlserver/2004/07/showplan" Version="1.5">
              <BatchSequence><Batch><Statements>
                <StmtSimple StatementText="SELECT CustomerId, Day FROM Customers WHERE CustomerId &gt; 0;" StatementSubTreeCost="0.5">
                  <QueryPlan>
                    <RelOp NodeId="0" PhysicalOp="Hash Match" LogicalOp="Inner Join" EstimateRows="250" EstimateIO="0.01" EstimateCPU="0.045" AvgRowSize="64" EstimatedTotalSubtreeCost="0.5">
                      <Warnings NoJoinPredicate="true" />
                      <Hash>
                        <RelOp NodeId="1" PhysicalOp="Clustered Index Scan" LogicalOp="Clustered Index Scan" EstimateRows="100" EstimateIO="0.02" EstimateCPU="0.005" AvgRowSize="48" EstimatedTotalSubtreeCost="0.3">
                          <OutputList>
                            <ColumnReference Database="[Sales]" Schema="[dbo]" Table="[Customers]" Column="[CustomerId]" />
                            <ColumnReference Database="[Sales]" Schema="[dbo]" Table="[Customers]" Column="[Day]" />
                          </OutputList>
                          <IndexScan Ordered="true" ScanDirection="FORWARD">
                            <Object Database="[Sales]" Schema="[dbo]" Table="[Customers]" Index="[PK_Customers]" />
                            <Predicate>
                              <ScalarOperator ScalarString="[Customers].[CustomerId]&gt;(0)" />
                            </Predicate>
                          </IndexScan>
                        </RelOp>
                      </Hash>
                    </RelOp>
                  </QueryPlan>
                </StmtSimple>
              </Statements></Batch></BatchSequence>
            </ShowPlanXML>
            """;

        using var paths = new TemporaryMessageSettings();
        var app = Assert.IsType<DesktopApp>(Application.Current);
        var original = app.SelectedTheme;
        app.SelectTheme(dark ? ThemeVariant.Dark : ThemeVariant.Light);
        var session = new FakeQuerySession
        {
            EngineVersion = "16.0.4175.1",
            OnExecute = SelectTwoCustomers,
            PlanFor = _ => richPlan
        };
        var window = new MainWindow(settings: paths.Store)
        {
            Width = 1280,
            Height = 760,
            ServerConnection = _ => Task.FromResult<IQuerySession>(session)
        };
        window.Show();
        try
        {
            var tab = OpenSelect(window);
            var view = Assert.IsType<QueryDocumentView>(tab.Content);
            var pane = view.ResultsPane;
            view.Editor.Text = "SELECT CustomerId, Day FROM Customers WHERE CustomerId > 0;";
            Assert.True(view.Editor.TextArea.Focus());

            Press(window, Key.L, RawInputModifiers.Control, PhysicalKey.L, "l");
            Update(window);
            Update(window);
            Assert.Same(pane.ExecutionPlanTab, pane.Tabs.SelectedItem);

            // Clicking an operator and opening Properties via the plan context menu populates the Properties window.
            var nodes = pane.ExecutionPlan.GetLogicalDescendants().OfType<Border>()
                .Where(b => b.Tag is ExecutionPlanOperator)
                .ToDictionary(b => ((ExecutionPlanOperator)b.Tag!).NodeId);
            Assert.Equal(2, nodes.Count);

            var scanCenter = nodes[1].TranslatePoint(new Point(nodes[1].Bounds.Width / 2, nodes[1].Bounds.Height / 2), window)!.Value;
            window.MouseDown(scanCenter, MouseButton.Left);
            window.MouseUp(scanCenter, MouseButton.Left);
            Update(window);

            var propsMenuItem = pane.ExecutionPlan.ContextMenu!.Items.OfType<MenuItem>()
                .Single(item => item.Name == "ExecutionPlanProperties");
            propsMenuItem.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(MenuItem.ClickEvent));
            Update(window);

            var grid = Assert.Single(window.GetVisualDescendants().OfType<PropertyGrid>());
            var values = Values(grid);
            Assert.Equal("Clustered Index Scan", values["PhysicalOperation"]);
            Assert.Equal("100", values["EstimatedRows"]);
            Assert.Equal("0.3 (60%)", values["EstimatedOperatorCost"]);
            Assert.Equal("0.3", values["EstimatedSubtreeCost"]);
            Assert.Equal("0.02", values["EstimatedIoCost"]);
            Assert.Equal("0.005", values["EstimatedCpuCost"]);
            Assert.Equal("[Sales].[dbo].[Customers].[PK_Customers]", values["Object"]);
            Assert.Equal("[Customers].[CustomerId]>(0)", values["Predicate"]);

            if (Environment.GetEnvironmentVariable("TSDM_CAPTURE_P03_DIR") is { Length: > 0 } directory)
            {
                view.RowDefinitions[Grid.GetRow(pane)].Height = new GridLength(420);
                Update(window);
                Directory.CreateDirectory(directory);
                using var bitmap = new RenderTargetBitmap(PixelSize.FromSize(window.ClientSize, 1), new Vector(96, 96));
                bitmap.Render(window);
                bitmap.Save(Path.Combine(directory, dark ? "P-03-properties-dark.png" : "P-03-properties-light.png"),
                    new PngBitmapEncoderOptions());
            }

            // Moving selection to the root operator with the Left arrow updates the Properties window.
            pane.ExecutionPlan.Focus();
            window.KeyPress(Key.Left, RawInputModifiers.None, PhysicalKey.ArrowLeft, null);
            Update(window);
            values = Values(grid);
            Assert.Equal("Hash Match", values["PhysicalOperation"]);
            Assert.Equal("Inner Join", values["LogicalOperation"]);
            Assert.Equal("No Join Predicate", values["Warnings"]);

            // Switching to Messages tab reverts Properties window to query connection properties;
            // switching back to Execution plan restores the selected operator.
            pane.Tabs.SelectedItem = pane.MessagesTab;
            Update(window);
            Assert.Equal("srv01", Values(grid)["ServerName"]);

            pane.Tabs.SelectedItem = pane.ExecutionPlanTab;
            Update(window);
            Assert.Equal("Hash Match", Values(grid)["PhysicalOperation"]);

            // Hiding the results pane reverts to connection properties; showing it restores the operator.
            window.Commands["ShowResultsPane"].Execute(null);
            Update(window);
            Assert.Equal("srv01", Values(grid)["ServerName"]);

            window.Commands["ShowResultsPane"].Execute(null);
            Update(window);
            Assert.Equal("Hash Match", Values(grid)["PhysicalOperation"]);

            // Executing a normal query clears the plan and reverts Properties window to connection properties.
            await State(tab).ExecuteAsync();
            Update(window);
            Assert.Equal("srv01", Values(grid)["ServerName"]);
        }
        finally
        {
            window.Close();
            app.SelectTheme(original);
        }
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task P2001_5_SaveAsSqlPlanAndReopenWithoutConnection(bool dark)
    {
        var tempDir = Directory.CreateTempSubdirectory("tsdm-p05-");
        using var paths = new TemporaryMessageSettings();
        var app = Assert.IsType<DesktopApp>(Application.Current);
        var original = app.SelectedTheme;
        app.SelectTheme(dark ? ThemeVariant.Dark : ThemeVariant.Light);
        var savedPath = Path.Combine(tempDir.FullName, "saved-query.sqlplan");
        var session = new FakeQuerySession
        {
            OnExecute = SelectTwoCustomers,
            PlanFor = sql => ScanPlan(sql.Trim(), actualRows: "42")
        };

        // 1. Capture an actual execution plan in a connected query and save it via "Save Execution Plan As...".
        var connected = new MainWindow(settings: paths.Store)
        {
            Width = 1200,
            Height = 820,
            ServerConnection = _ => Task.FromResult<IQuerySession>(session)
        };
        connected.Show();
        try
        {
            FilePickerSaveOptions? capturedSaveOptions = null;
            connected.PickSaveFile = async options =>
            {
                capturedSaveOptions = options;
                await File.WriteAllTextAsync(savedPath, string.Empty);
                return await connected.StorageProvider.TryGetFileFromPathAsync(savedPath);
            };

            var tab = OpenSelect(connected);
            var view = Assert.IsType<QueryDocumentView>(tab.Content);
            view.Editor.Text = "SELECT CustomerId, Day FROM Customers;";
            connected.Commands["ActualPlan"].Execute(null);
            await State(tab).ExecuteAsync();
            Update(connected);

            var saveMenuItem = view.ResultsPane.ExecutionPlan.ContextMenu!.Items.OfType<MenuItem>()
                .Single(item => item.Name == "ExecutionPlanSaveAs");
            Assert.True(saveMenuItem.IsEnabled);
            saveMenuItem.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(MenuItem.ClickEvent));
            await WaitUntilAsync(connected, () => File.Exists(savedPath) && new FileInfo(savedPath).Length > 0);

            Assert.NotNull(capturedSaveOptions);
            Assert.Equal("sqlplan", capturedSaveOptions!.DefaultExtension);
            Assert.Contains(capturedSaveOptions.FileTypeChoices!, choice => choice.Patterns?.Contains("*.sqlplan") == true);
            var writtenXml = await File.ReadAllTextAsync(savedPath);
            Assert.Contains("<ShowPlanXML", writtenXml, StringComparison.Ordinal);
            Assert.Contains("ActualRows=\"42\"", writtenXml, StringComparison.Ordinal);
        }
        finally
        {
            connected.Close();
        }

        // 2. Reopen the .sqlplan file in a fresh window with NO server connection available.
        var disconnected = new MainWindow(settings: paths.Store)
        {
            Width = 1200,
            Height = 820,
            ServerConnection = _ => throw new InvalidOperationException("Opening .sqlplan must not open a SQL connection.")
        };
        disconnected.Show();
        try
        {
            FilePickerOpenOptions? capturedOpenOptions = null;
            disconnected.PickOpenFiles = async options =>
            {
                capturedOpenOptions = options;
                var file = await disconnected.StorageProvider.TryGetFileFromPathAsync(savedPath);
                return file is null ? [] : [file];
            };

            disconnected.Commands["OpenFile"].Execute(null);
            await WaitUntilAsync(disconnected, () => FindDock(disconnected).VisibleDockables!.OfType<Document>().Any());

            Assert.NotNull(capturedOpenOptions);
            Assert.Contains(capturedOpenOptions!.FileTypeFilter!, filter => filter.Patterns?.Contains("*.sqlplan") == true);

            var dock = FindDock(disconnected);
            var planDoc = Assert.Single(dock.VisibleDockables!.OfType<Document>());
            Assert.Equal("saved-query.sqlplan", planDoc.Title);
            var planView = Assert.IsType<ExecutionPlanView>(planDoc.Content);
            Assert.NotNull(planView.Plan);
            Assert.True(planView.Plan!.IsActual);
            var stmt = Assert.Single(planView.Plan.Statements);
            Assert.Equal("SELECT CustomerId, Day FROM Customers;", stmt.Text);
            Assert.Equal(42, stmt.Root!.ActualRows);

            // Selecting an operator in a standalone .sqlplan tab populates the Properties window.
            planView.SelectOperator(stmt.Root);
            Update(disconnected);
            planView.ContextMenu!.Items.OfType<MenuItem>()
                .Single(item => item.Name == "ExecutionPlanProperties")
                .RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(MenuItem.ClickEvent));
            Update(disconnected);

            var grid = Assert.Single(disconnected.GetVisualDescendants().OfType<PropertyGrid>());
            var entries = Values(grid);
            Assert.Equal("Nested Loops", entries["PhysicalOperation"]);
            Assert.Equal("42", entries["ActualRows"]);

            if (Environment.GetEnvironmentVariable("TSDM_CAPTURE_P05_DIR") is { Length: > 0 } directory)
            {
                Directory.CreateDirectory(directory);
                using var bitmap = new RenderTargetBitmap(PixelSize.FromSize(disconnected.ClientSize, 1), new Vector(96, 96));
                bitmap.Render(disconnected);
                bitmap.Save(Path.Combine(directory, dark ? "P-05-sqlplan-dark.png" : "P-05-sqlplan-light.png"),
                    new PngBitmapEncoderOptions());
            }

            // Reopening the same .sqlplan activates the existing tab rather than opening a duplicate.
            disconnected.Commands["OpenFile"].Execute(null);
            await Task.Delay(50);
            Update(disconnected);
            Assert.Single(dock.VisibleDockables!.OfType<Document>());
        }
        finally
        {
            disconnected.Close();
            app.SelectTheme(original);
            tempDir.Delete(recursive: true);
        }
    }

    [AvaloniaFact]
    public async Task P2001_5_ShowExecutionPlanXmlOpensReadOnlyXmlTabWithoutConnection()
    {
        var tempDir = Directory.CreateTempSubdirectory("tsdm-p05-xml-");
        using var paths = new TemporaryMessageSettings();
        var planPath = Path.Combine(tempDir.FullName, "offline-plan.sqlplan");
        await File.WriteAllTextAsync(planPath, ScanPlan("SELECT 1;", actualRows: null));

        var window = new MainWindow(settings: paths.Store)
        {
            Width = 1100,
            Height = 760
        };
        window.Show();
        try
        {
            window.PickOpenFiles = async _ =>
            {
                var file = await window.StorageProvider.TryGetFileFromPathAsync(planPath);
                return file is null ? [] : [file];
            };

            window.Commands["OpenFile"].Execute(null);
            await WaitUntilAsync(window, () => FindDock(window).VisibleDockables!.OfType<Document>().Any());

            var dock = FindDock(window);
            var planTab = Assert.Single(dock.VisibleDockables!.OfType<Document>());
            var planView = Assert.IsType<ExecutionPlanView>(planTab.Content);
            var showXmlItem = planView.ContextMenu!.Items.OfType<MenuItem>()
                .Single(item => item.Name == "ExecutionPlanShowXml");
            showXmlItem.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(MenuItem.ClickEvent));
            Update(window);

            var docs = dock.VisibleDockables!.OfType<Document>().ToList();
            Assert.Equal(2, docs.Count);
            var xmlTab = docs.Single(d => d.Content is ValueViewer);
            Assert.EndsWith(".xml", xmlTab.Title, StringComparison.Ordinal);
            var viewer = Assert.IsType<ValueViewer>(xmlTab.Content);
            Assert.Equal(CellLinkKind.Xml, viewer.Kind);
            Assert.True(viewer.IsReadOnly);
            Assert.Contains("<ShowPlanXML", viewer.Text, StringComparison.Ordinal);
            Assert.Contains("SELECT 1;", viewer.Text, StringComparison.Ordinal);
            Assert.NotEmpty(viewer.Folds);
        }
        finally
        {
            window.Close();
            tempDir.Delete(recursive: true);
        }
    }

    [AvaloniaFact]
    public async Task P2001_5_DragDropSqlPlanOpensWithoutConnection()
    {
        var tempDir = Directory.CreateTempSubdirectory("tsdm-p05-drop-");
        using var paths = new TemporaryMessageSettings();
        var planPath = Path.Combine(tempDir.FullName, "dropped.sqlplan");
        await File.WriteAllTextAsync(planPath, ScanPlan("SELECT 42;", actualRows: null));

        var window = new MainWindow(settings: paths.Store)
        {
            Width = 1000,
            Height = 700,
            ServerConnection = _ => throw new InvalidOperationException("Dropping .sqlplan must not open a SQL connection.")
        };
        window.Show();
        try
        {
            var storageFile = await window.StorageProvider.TryGetFileFromPathAsync(planPath);
            Assert.NotNull(storageFile);
            var transfer = new DataTransfer();
            transfer.Add(DataTransferItem.CreateFile(storageFile!));
            var dropArgs = new DragEventArgs(DragDrop.DropEvent, transfer, window, new Point(100, 100), KeyModifiers.None);
            window.RaiseEvent(dropArgs);

            await WaitUntilAsync(window, () => FindDock(window).VisibleDockables!.OfType<Document>().Any());

            var doc = Assert.Single(FindDock(window).VisibleDockables!.OfType<Document>());
            Assert.Equal("dropped.sqlplan", doc.Title);
            var view = Assert.IsType<ExecutionPlanView>(doc.Content);
            Assert.Equal("SELECT 42;", Assert.Single(view.Plan!.Statements).Text);
        }
        finally
        {
            window.Close();
            tempDir.Delete(recursive: true);
        }
    }

    [AvaloniaFact]
    public async Task P2001_5_InvalidSqlPlanShowsErrorDialog()
    {
        var tempDir = Directory.CreateTempSubdirectory("tsdm-p05-bad-");
        using var paths = new TemporaryMessageSettings();
        var badPath = Path.Combine(tempDir.FullName, "corrupt.sqlplan");
        await File.WriteAllTextAsync(badPath, "<not-a-showplan />");

        var window = new MainWindow(settings: paths.Store)
        {
            Width = 1000,
            Height = 700
        };
        window.Show();
        try
        {
            window.PickOpenFiles = async _ =>
            {
                var file = await window.StorageProvider.TryGetFileFromPathAsync(badPath);
                return file is null ? [] : [file];
            };

            window.Commands["OpenFile"].Execute(null);
            await WaitUntilAsync(window, () => window.OwnedWindows.OfType<ErrorDialog>().Any());

            var dialog = Assert.Single(window.OwnedWindows.OfType<ErrorDialog>());
            dialog.Close();
            Update(window);
            Assert.Empty(FindDock(window).VisibleDockables!.OfType<Document>());
        }
        finally
        {
            window.Close();
            tempDir.Delete(recursive: true);
        }
    }

    [AvaloniaFact]
    public async Task P2001_5_StandalonePlanSaveAsUpdatesTabAndWritesFile()
    {
        var tempDir = Directory.CreateTempSubdirectory("tsdm-p05-saveas-");
        using var paths = new TemporaryMessageSettings();
        var firstPath = Path.Combine(tempDir.FullName, "first.sqlplan");
        var secondPath = Path.Combine(tempDir.FullName, "second.sqlplan");
        await File.WriteAllTextAsync(firstPath, ScanPlan("SELECT 100;", actualRows: null));

        var window = new MainWindow(settings: paths.Store)
        {
            Width = 1000,
            Height = 700
        };
        window.Show();
        try
        {
            window.PickOpenFiles = async _ =>
            {
                var file = await window.StorageProvider.TryGetFileFromPathAsync(firstPath);
                return file is null ? [] : [file];
            };
            window.PickSaveFile = async _ =>
            {
                await File.WriteAllTextAsync(secondPath, string.Empty);
                return await window.StorageProvider.TryGetFileFromPathAsync(secondPath);
            };

            window.Commands["OpenFile"].Execute(null);
            await WaitUntilAsync(window, () => FindDock(window).VisibleDockables!.OfType<Document>().Any());

            var doc = Assert.Single(FindDock(window).VisibleDockables!.OfType<Document>());
            Assert.Equal("first.sqlplan", doc.Title);

            var planView = Assert.IsType<ExecutionPlanView>(doc.Content);
            planView.ContextMenu!.Items.OfType<MenuItem>()
                .Single(item => item.Name == "ExecutionPlanSaveAs")
                .RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(MenuItem.ClickEvent));

            // The tab is renamed after the file is written, so the new title means that saving is done.
            await WaitUntilAsync(window, () => doc.Title == "second.sqlplan");

            Assert.Equal("second.sqlplan", doc.Title);
            Assert.Contains("SELECT 100;", await File.ReadAllTextAsync(secondPath), StringComparison.Ordinal);
        }
        finally
        {
            window.Close();
            tempDir.Delete(recursive: true);
        }
    }

    [AvaloniaFact]
    public async Task P2001_7_ResultGridShowplanXmlLinkOpensGraphicalPlan()
    {
        using var paths = new TemporaryMessageSettings();
        var showplanXml = ScanPlan("SELECT * FROM dbo.Orders;", actualRows: null);
        var session = new FakeQuerySession
        {
            OnExecute = receive =>
            {
                receive(new BatchEvent.Columns(0, [new("Microsoft SQL Server 2005 XML Showplan", "nvarchar", true)]));
                receive(new BatchEvent.Row(0, [showplanXml]));
                receive(new BatchEvent.SetEnd(0));
                receive(new BatchEvent.RowCount(0, 1));
                return Task.CompletedTask;
            }
        };
        var window = new MainWindow(settings: paths.Store)
        {
            Width = 1100,
            Height = 760,
            ServerConnection = _ => Task.FromResult<IQuerySession>(session)
        };
        window.Show();
        try
        {
            var tab = OpenSelect(window);
            await State(tab).ExecuteAsync();
            Update(window);

            var grid = Assert.Single(Pane(tab).Grids);
            ResultGridTests.Draw(grid);
            Assert.Equal(CellLinkKind.ExecutionPlan, grid.LinkKind(0, showplanXml));

            ClickCell(window, grid, 0, 0);

            var planDoc = FindDock(window).VisibleDockables!.OfType<Document>().Single(d => d.Content is ExecutionPlanView);
            Assert.EndsWith(".sqlplan", planDoc.Title, StringComparison.Ordinal);
            var planView = Assert.IsType<ExecutionPlanView>(planDoc.Content);
            Assert.Equal("SELECT * FROM dbo.Orders;", Assert.Single(planView.Plan!.Statements).Text);
        }
        finally
        {
            window.Close();
        }
    }
}
