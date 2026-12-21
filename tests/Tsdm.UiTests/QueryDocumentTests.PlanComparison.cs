using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.LogicalTree;
using Avalonia.Media;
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

/// <summary>P2-001 §7.8 Compare Showplan (issue #279).</summary>
public partial class QueryDocumentTests
{
    // Two statements: a join over two inputs, then an aggregate over a scan. The join operator and the scan's rows vary.
    private static string ComparePlan(string joinOperator, string aggregateRows) => $"""
        <ShowPlanXML xmlns="http://schemas.microsoft.com/sqlserver/2004/07/showplan" Version="1.5">
          <BatchSequence><Batch><Statements>
            <StmtSimple StatementText="SELECT * FROM dbo.Customers c JOIN dbo.Orders o ON o.CustomerId = c.Id;" StatementSubTreeCost="0.3">
              <QueryPlan>
                <RelOp NodeId="0" PhysicalOp="{joinOperator}" LogicalOp="Inner Join" EstimateRows="500" EstimatedTotalSubtreeCost="0.3">
                  <Hash>
                    <RelOp NodeId="1" PhysicalOp="Clustered Index Scan" LogicalOp="Clustered Index Scan" EstimateRows="100" EstimatedTotalSubtreeCost="0.05">
                      <IndexScan><Object Table="[Customers]" Index="[PK_Customers]" /></IndexScan>
                    </RelOp>
                    <RelOp NodeId="2" PhysicalOp="Index Seek" LogicalOp="Index Seek" EstimateRows="5000" EstimatedTotalSubtreeCost="0.15">
                      <IndexScan><Object Table="[Orders]" Index="[IX_Orders_Customer]" /></IndexScan>
                    </RelOp>
                  </Hash>
                </RelOp>
              </QueryPlan>
            </StmtSimple>
            <StmtSimple StatementText="SELECT COUNT(*) FROM dbo.Orders;" StatementSubTreeCost="0.9">
              <QueryPlan>
                <RelOp NodeId="0" PhysicalOp="Stream Aggregate" LogicalOp="Aggregate" EstimateRows="1" EstimatedTotalSubtreeCost="0.9">
                  <StreamAggregate>
                    <RelOp NodeId="1" PhysicalOp="Clustered Index Scan" LogicalOp="Clustered Index Scan" EstimateRows="{aggregateRows}" EstimatedTotalSubtreeCost="0.85">
                      <IndexScan><Object Table="[Orders]" Index="[PK_Orders]" /></IndexScan>
                    </RelOp>
                  </StreamAggregate>
                </RelOp>
              </QueryPlan>
            </StmtSimple>
          </Statements></Batch></BatchSequence>
        </ShowPlanXML>
        """;

    private static ExecutionPlanOperator PlanNode(ExecutionPlan plan, int statement, int nodeId) =>
        plan.Statements[statement].Root!.Flatten().Select(item => item.Operator).Single(op => op.NodeId == nodeId);

    private static void Click(MenuItem item) => item.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(MenuItem.ClickEvent));

    private static MenuItem MenuItemNamed(Control control, string name) =>
        control.ContextMenu!.Items.OfType<MenuItem>().Single(item => item.Name == name);

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task P2001_7_CompareShowplanShowsTwoPlansWithMatchingRegionsHighlighted(bool dark)
    {
        var tempDir = Directory.CreateTempSubdirectory("tsdm-p06-");
        var otherPath = Path.Combine(tempDir.FullName, "nested-loops.sqlplan");
        await File.WriteAllTextAsync(otherPath, ComparePlan("Nested Loops", "7000"));
        using var paths = new TemporaryMessageSettings();
        var app = Assert.IsType<DesktopApp>(Application.Current);
        var original = app.SelectedTheme;
        app.SelectTheme(dark ? ThemeVariant.Dark : ThemeVariant.Light);
        var session = new FakeQuerySession
        {
            EngineVersion = "16.0.4175.1",
            OnExecute = SelectTwoCustomers,
            PlanFor = _ => ComparePlan("Hash Match", "5000")
        };
        var window = new MainWindow(settings: paths.Store)
        {
            Width = 1280,
            Height = 900,
            ServerConnection = _ => Task.FromResult<IQuerySession>(session)
        };
        window.Show();
        try
        {
            // Entry point: the results pane's Execution plan context menu (P2-001 §6).
            var queryTab = OpenSelect(window);
            var queryView = Assert.IsType<QueryDocumentView>(queryTab.Content);
            queryView.Editor.Text = "SELECT * FROM dbo.Customers;";
            Assert.True(queryView.Editor.TextArea.Focus());
            Press(window, Key.L, RawInputModifiers.Control, PhysicalKey.L, "l");
            await WaitUntilAsync(window, () => queryView.ResultsPane.ExecutionPlan.Plan is not null);
            var resultsPlan = queryView.ResultsPane.ExecutionPlan;
            var compare = MenuItemNamed(resultsPlan, "ExecutionPlanCompareShowplan");
            Assert.True(compare.IsVisible);
            Assert.True(compare.IsEnabled);
            Assert.Equal("Compare Showplan", compare.Header);
            var menuNames = resultsPlan.ContextMenu!.Items.OfType<MenuItem>().Select(item => item.Name).ToList();
            Assert.Equal(menuNames.IndexOf("ExecutionPlanShowXml") + 1, menuNames.IndexOf("ExecutionPlanCompareShowplan"));

            FilePickerOpenOptions? pickerOptions = null;
            window.PickOpenFiles = async options =>
            {
                pickerOptions = options;
                var file = await window.StorageProvider.TryGetFileFromPathAsync(otherPath);
                return file is null ? [] : [file];
            };
            Click(compare);
            var dock = FindDock(window);
            await WaitUntilAsync(window, () => dock.ActiveDockable is Document { Content: ExecutionPlanComparisonView });

            Assert.NotNull(pickerOptions);
            Assert.False(pickerOptions!.AllowMultiple);
            Assert.Contains(pickerOptions.FileTypeFilter!, filter => filter.Patterns?.Contains("*.sqlplan") == true);
            var tab = Assert.IsType<Document>(dock.ActiveDockable);
            var view = Assert.IsType<ExecutionPlanComparisonView>(tab.Content);
            Assert.Equal("SQLQuery1.sql vs nested-loops.sqlplan", tab.Title);
            Assert.Same(resultsPlan.Plan, view.Top.Plan);
            Assert.Equal("Nested Loops", view.Bottom.Plan!.Statements[0].Root!.PhysicalOperation);

            // Split top/bottom by default.
            Assert.False(view.SideBySide);
            Assert.True(view.Bottom.TranslatePoint(default, view)!.Value.Y > view.Top.TranslatePoint(default, view)!.Value.Y);

            // Matching operators share their region's colour and number; the differing join operators have none.
            var comparison = view.Comparison;
            Assert.Equal([2, 1, 1], comparison.Regions.Select(region => region.Pairs.Count));
            foreach (var region in comparison.Regions)
            {
                foreach (var (top, bottom) in region.Pairs)
                {
                    var topBox = view.Top.NodeBox(top)!;
                    var bottomBox = view.Bottom.NodeBox(bottom)!;
                    foreach (var box in new[] { topBox, bottomBox })
                    {
                        Assert.Contains("comparisonRegion", box.Classes);
                        Assert.Equal(region.Number.ToString(System.Globalization.CultureInfo.CurrentCulture),
                            box.GetLogicalDescendants().OfType<Border>().Single(b => b.Name == "ExecutionPlanRegionBadge")
                                .GetLogicalDescendants().OfType<TextBlock>().Single().Text);
                        Assert.EndsWith("Matching region " + region.Number, AutomationProperties.GetName(box), StringComparison.Ordinal);
                    }
                    Assert.Equal(((ISolidColorBrush)topBox.Background!).Color, ((ISolidColorBrush)bottomBox.Background!).Color);
                    Assert.Equal(((ISolidColorBrush)topBox.BorderBrush!).Color, ((ISolidColorBrush)bottomBox.BorderBrush!).Color);
                }
            }
            var regionColors = comparison.Regions
                .Select(region => ((ISolidColorBrush)view.Top.NodeBox(region.Pairs[0].Top)!.Background!).Color).ToList();
            Assert.Equal(regionColors.Count, regionColors.Distinct().Count());
            foreach (var (side, plan) in new[] { (view.Top, view.Top.Plan!), (view.Bottom, view.Bottom.Plan!) })
            {
                var join = side.NodeBox(PlanNode(plan, 0, 0))!;
                Assert.DoesNotContain("comparisonRegion", join.Classes);
                Assert.DoesNotContain(join.GetLogicalDescendants().OfType<Border>(), b => b.Name == "ExecutionPlanRegionBadge");
                Assert.DoesNotContain("Matching region", AutomationProperties.GetName(join), StringComparison.Ordinal);
            }
            Assert.Equal(comparison.Regions.Sum(region => region.Pairs.Count),
                view.Top.GetLogicalDescendants().OfType<Border>().Count(b => b.Name == "ExecutionPlanRegionBadge"));

            Assert.Equal("Select an operator to compare its properties with its match in the other plan.", view.AnalysisMessage);

            if (Environment.GetEnvironmentVariable("TSDM_CAPTURE_P06_DIR") is { Length: > 0 } directory)
            {
                view.Top.SelectOperator(PlanNode(view.Top.Plan!, 1, 1));
                Update(window);
                Directory.CreateDirectory(directory);
                using var bitmap = new RenderTargetBitmap(PixelSize.FromSize(window.ClientSize, 1), new Vector(96, 96));
                bitmap.Render(window);
                bitmap.Save(Path.Combine(directory, dark ? "P-06-compare-dark.png" : "P-06-compare-light.png"),
                    new PngBitmapEncoderOptions());
                view.Top.SelectOperator(null);
                Update(window);
            }

            // Clicking a matched operator selects its counterpart and centres it in the other plan.
            var topSeek = PlanNode(view.Top.Plan!, 0, 2);
            var seekBox = view.Top.NodeBox(topSeek)!;
            var seekCenter = seekBox.TranslatePoint(new Point(seekBox.Bounds.Width / 2, seekBox.Bounds.Height / 2), window)!.Value;
            window.MouseDown(seekCenter, MouseButton.Left);
            window.MouseUp(seekCenter, MouseButton.Left);
            Update(window);
            Assert.Same(topSeek, view.Top.SelectedOperator);
            Assert.Same(PlanNode(view.Bottom.Plan!, 0, 2), view.Bottom.SelectedOperator);
            Assert.Equal("The selected operator and its match have the same properties.", view.AnalysisMessage);

            view.Bottom.SetZoom(4);
            Update(window);
            var topScan = PlanNode(view.Top.Plan!, 1, 1);
            var bottomScan = PlanNode(view.Bottom.Plan!, 1, 1);
            view.Top.SelectOperator(topScan);
            Update(window);
            Assert.Same(bottomScan, view.Bottom.SelectedOperator);
            Assert.NotEqual(default, view.Bottom.Offset);
            var bottomBox2 = view.Bottom.NodeBox(bottomScan)!;
            var centre = bottomBox2.TranslatePoint(new Point(bottomBox2.Bounds.Width / 2, bottomBox2.Bounds.Height / 2), view.Bottom)!.Value;
            Assert.InRange(centre.X, view.Bottom.Viewport.Width / 2 - 2, view.Bottom.Viewport.Width / 2 + 2);
            Assert.InRange(centre.Y, view.Bottom.Viewport.Height / 2 - 2, view.Bottom.Viewport.Height / 2 + 2);

            // The Showplan Analysis pane lists the properties that differ between the pair.
            Assert.Null(view.AnalysisMessage);
            var rows = Assert.Single(view.Differences, difference => difference.Id == "EstimatedRows");
            Assert.Equal("5,000", rows.Top);
            Assert.Equal("7,000", rows.Bottom);
            var analysisGrid = view.GetLogicalDescendants().OfType<Grid>().Single(grid => grid.Name == "ShowplanAnalysisGrid");
            var texts = analysisGrid.Children.OfType<TextBlock>().Select(text => text.Text).ToList();
            Assert.Equal(["Property", "SQLQuery1.sql", "nested-loops.sqlplan"], texts.Take(3));
            Assert.Contains("Estimated Number of Rows", texts);

            // An operator without a match clears the other plan's selection.
            view.Top.SelectOperator(PlanNode(view.Top.Plan!, 0, 0));
            Update(window);
            Assert.Null(view.Bottom.SelectedOperator);
            Assert.Equal("The selected operator has no match in the other plan.", view.AnalysisMessage);

            // The Properties window follows the operator selected last, on either side.
            view.Bottom.SelectOperator(bottomScan);
            Update(window);
            Assert.Same(topScan, view.Top.SelectedOperator);
            Click(MenuItemNamed(view.Bottom, "ExecutionPlanProperties"));
            Update(window);
            var properties = Values(Assert.Single(window.GetVisualDescendants().OfType<PropertyGrid>()));
            Assert.Equal("Clustered Index Scan", properties["PhysicalOperation"]);
            Assert.Equal("7,000", properties["EstimatedRows"]);

            // Clicking the counterpart already selected in the other plan makes that plan drive the Properties window.
            view.Top.SelectOperator(topSeek);
            Update(window);
            Assert.Same(view.Top, view.ActiveView);
            var bottomSeekBox = view.Bottom.NodeBox(PlanNode(view.Bottom.Plan!, 0, 2))!;
            view.Bottom.SetZoom(1);
            Update(window);
            bottomSeekBox.BringIntoView();
            Update(window);
            var bottomSeekCenter = bottomSeekBox.TranslatePoint(
                new Point(bottomSeekBox.Bounds.Width / 2, bottomSeekBox.Bounds.Height / 2), window)!.Value;
            window.MouseDown(bottomSeekCenter, MouseButton.Left);
            window.MouseUp(bottomSeekCenter, MouseButton.Left);
            Update(window);
            Assert.Same(view.Bottom, view.ActiveView);
            Assert.Same(PlanNode(view.Bottom.Plan!, 0, 2), view.SelectedOperator);
            properties = Values(Assert.Single(window.GetVisualDescendants().OfType<PropertyGrid>()));
            Assert.Equal("Index Seek", properties["PhysicalOperation"]);

            // Toggle Splitter Orientation replaces Compare Showplan in the comparison's menus and puts the plans side by side.
            Assert.DoesNotContain(view.Top.ContextMenu!.Items.OfType<MenuItem>(), item => item.Name == "ExecutionPlanCompareShowplan");
            var toggle = MenuItemNamed(view.Top, "ExecutionPlanToggleSplitterOrientation");
            Assert.Equal("Toggle Splitter Orientation", toggle.Header);
            Click(toggle);
            Update(window);
            Assert.True(view.SideBySide);
            var topOrigin = view.Top.TranslatePoint(default, view)!.Value;
            var bottomOrigin = view.Bottom.TranslatePoint(default, view)!.Value;
            Assert.True(bottomOrigin.X > topOrigin.X);
            Assert.Equal(topOrigin.Y, bottomOrigin.Y, 1);
            Click(MenuItemNamed(view.Bottom, "ExecutionPlanToggleSplitterOrientation"));
            Update(window);
            Assert.False(view.SideBySide);
        }
        finally
        {
            window.Close();
            app.SelectTheme(original);
            tempDir.Delete(recursive: true);
        }
    }

    [AvaloniaFact]
    public async Task P2001_7_CompareShowplanFromStandaloneSqlPlanAndCancel()
    {
        var tempDir = Directory.CreateTempSubdirectory("tsdm-p06-file-");
        using var paths = new TemporaryMessageSettings();
        var firstPath = Path.Combine(tempDir.FullName, "first.sqlplan");
        var secondPath = Path.Combine(tempDir.FullName, "second.sqlplan");
        var corruptPath = Path.Combine(tempDir.FullName, "corrupt.sqlplan");
        await File.WriteAllTextAsync(firstPath, ComparePlan("Hash Match", "5000"));
        await File.WriteAllTextAsync(secondPath, ComparePlan("Hash Match", "5000"));
        await File.WriteAllTextAsync(corruptPath, "<ShowPlanXML");
        var window = new MainWindow(settings: paths.Store)
        {
            Width = 1100,
            Height = 760,
            ServerConnection = _ => throw new InvalidOperationException("Comparing .sqlplan files must not open a SQL connection.")
        };
        window.Show();
        try
        {
            var next = firstPath;
            window.PickOpenFiles = async _ =>
            {
                if (next is null)
                    return [];
                var file = await window.StorageProvider.TryGetFileFromPathAsync(next);
                return file is null ? [] : [file];
            };
            window.Commands["OpenFile"].Execute(null);
            var dock = FindDock(window);
            await WaitUntilAsync(window, () => dock.VisibleDockables!.OfType<Document>().Any());
            var planTab = Assert.Single(dock.VisibleDockables!.OfType<Document>());
            var planView = Assert.IsType<ExecutionPlanView>(planTab.Content);
            var compare = MenuItemNamed(planView, "ExecutionPlanCompareShowplan");
            Assert.True(compare.IsVisible);

            // Canceling the picker opens nothing.
            next = null;
            Click(compare);
            Update(window);
            Assert.Single(dock.VisibleDockables!.OfType<Document>());

            // An unreadable plan reports an error and opens nothing.
            next = corruptPath;
            Click(compare);
            await WaitUntilAsync(window, () => window.OwnedWindows.OfType<ErrorDialog>().Any());
            var error = Assert.Single(window.OwnedWindows.OfType<ErrorDialog>());
            error.Close();
            Update(window);
            Assert.Single(dock.VisibleDockables!.OfType<Document>());

            next = secondPath;
            Click(compare);
            await WaitUntilAsync(window, () => dock.ActiveDockable is Document { Content: ExecutionPlanComparisonView });
            var tab = Assert.IsType<Document>(dock.ActiveDockable);
            Assert.Equal("first.sqlplan vs second.sqlplan", tab.Title);
            var view = Assert.IsType<ExecutionPlanComparisonView>(tab.Content);
            // Identical plans: each statement is one region covering every operator.
            Assert.Equal([3, 2], view.Comparison.Regions.Select(region => region.Pairs.Count));
            Assert.All(view.Top.GetLogicalDescendants().OfType<Border>().Where(b => b.Tag is ExecutionPlanOperator),
                box => Assert.Contains("comparisonRegion", box.Classes));
        }
        finally
        {
            window.Close();
            tempDir.Delete(recursive: true);
        }
    }

    [AvaloniaFact]
    public void P2001_7_CompareShowplanIsHiddenWithoutAHost()
    {
        var view = new ExecutionPlanView(((DesktopApp)Application.Current!).Language);
        view.ShowPlan(ExecutionPlan.Parse(ComparePlan("Hash Match", "5000")));
        Assert.False(MenuItemNamed(view, "ExecutionPlanCompareShowplan").IsVisible);
    }
}
