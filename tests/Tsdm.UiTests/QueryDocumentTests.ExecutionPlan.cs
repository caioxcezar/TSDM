using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.LogicalTree;
using Avalonia.Media.Imaging;
using Avalonia.Styling;
using Avalonia.VisualTree;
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
}
