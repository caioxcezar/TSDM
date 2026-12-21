using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.LogicalTree;
using Avalonia.Media.Imaging;
using Avalonia.Styling;
using Avalonia.Threading;
using Tsdm.App;
using Tsdm.Core;
using Xunit;

namespace Tsdm.UiTests;

/// <summary>P2-001 graphical plan layout, zoom and pan (issue #236).</summary>
public class ExecutionPlanViewTests
{
    // Two statements of one batch: subtree costs 0.3 and 0.9 → 25 % and 75 %.
    private const string TwoStatements = """
        <ShowPlanXML xmlns="http://schemas.microsoft.com/sqlserver/2004/07/showplan" Version="1.5">
          <BatchSequence><Batch><Statements>
            <StmtSimple StatementText="SELECT * FROM dbo.Customers c JOIN dbo.Orders o ON o.CustomerId = c.Id;" StatementSubTreeCost="0.3">
              <QueryPlan>
                <RelOp NodeId="0" PhysicalOp="Hash Match" LogicalOp="Inner Join" EstimateRows="500" EstimatedTotalSubtreeCost="0.3">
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
                    <RelOp NodeId="1" PhysicalOp="Clustered Index Scan" LogicalOp="Clustered Index Scan" EstimateRows="5000" EstimatedTotalSubtreeCost="0.85">
                      <IndexScan><Object Table="[Orders]" Index="[PK_Orders]" /></IndexScan>
                    </RelOp>
                  </StreamAggregate>
                </RelOp>
              </QueryPlan>
            </StmtSimple>
          </Statements></Batch></BatchSequence>
        </ShowPlanXML>
        """;

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void P2001_6_TwoStatementsShowTwoSectionsWhoseCostsSumTo100(bool dark)
    {
        var (window, view) = Open(dark);
        try
        {
            var sections = view.GetLogicalDescendants().OfType<StackPanel>().Where(panel => panel.Classes.Contains("executionPlanSection")).ToList();
            Assert.Equal(2, sections.Count);
            Assert.Equal(["Query 1: Query cost (relative to the batch): 25%", "Query 2: Query cost (relative to the batch): 75%"],
                sections.Select(section => ((TextBlock)section.Children[0]).Text));
            Assert.Equal(1.0, view.Plan!.Statements.Sum(statement => statement.RelativeCost), 6);

            // Right to left: the root is leftmost, its children one column to the right, stacked.
            var canvas = sections[0].GetLogicalDescendants().OfType<Canvas>().Single();
            var nodes = canvas.Children.OfType<Border>().ToDictionary(node => ((ExecutionPlanOperator)node.Tag!).NodeId);
            Assert.Equal(3, nodes.Count);
            Assert.Equal(0, Canvas.GetLeft(nodes[0]));
            Assert.True(Canvas.GetLeft(nodes[1]) > Canvas.GetLeft(nodes[0]));
            Assert.Equal(Canvas.GetLeft(nodes[1]), Canvas.GetLeft(nodes[2]));
            Assert.Equal(Canvas.GetTop(nodes[0]), Canvas.GetTop(nodes[1]));
            Assert.True(Canvas.GetTop(nodes[2]) > Canvas.GetTop(nodes[1]));
            Assert.Equal("Hash Match (Inner Join)  ·  Cost: 33 %  ·  Estimated rows: 500", AutomationProperties.GetName(nodes[0]));
            Assert.Contains(nodes[0].GetLogicalDescendants().OfType<TextBlock>(), text => text.Text == "(Inner Join)");

            // P-04: each operator node renders the original SVG icon matching its physical operation.
            Assert.Equal("hash-match", nodes[0].GetLogicalDescendants().OfType<ExecutionPlanOperatorIconImage>().Single().IconKey);
            Assert.Equal("clustered-index-scan", nodes[1].GetLogicalDescendants().OfType<ExecutionPlanOperatorIconImage>().Single().IconKey);
            Assert.Equal("index-seek", nodes[2].GetLogicalDescendants().OfType<ExecutionPlanOperatorIconImage>().Single().IconKey);
            var secondSectionIcons = sections[1].GetLogicalDescendants().OfType<ExecutionPlanOperatorIconImage>()
                .Select(icon => icon.IconKey!).ToArray();
            Assert.Equal(["stream-aggregate", "clustered-index-scan"], secondSectionIcons);

            var arrows = canvas.Children.OfType<ExecutionPlanArrows>().Single();
            var edges = arrows.Layout.Edges.ToDictionary(edge => edge.Child.Operator.NodeId);
            Assert.True(edges[2].Thickness > edges[1].Thickness);
            Assert.Equal(4, ExecutionPlanArrows.Path(edges[2]).Count);
            Assert.Equal(2, ExecutionPlanArrows.Path(edges[1]).Count);
            Capture(window, dark ? "P-02-plan-dark.png" : "P-02-plan-light.png");
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void P2001_4_ZoomInOutFitAndDragPanning()
    {
        var (window, view) = Open(dark: false);
        try
        {
            var items = view.ContextMenu!.Items.OfType<MenuItem>().Where(item => item.IsVisible).ToDictionary(item => item.Name!);
            Assert.Equal(["ExecutionPlanSaveAs", "ExecutionPlanShowXml", "ExecutionPlanZoomIn", "ExecutionPlanZoomOut", "ExecutionPlanZoomToFit", "ExecutionPlanProperties"], items.Keys);
            Assert.Equal(["Save Execution Plan As...", "Show Execution Plan XML...", "Zoom In", "Zoom Out", "Zoom to Fit", "Properties"], items.Values.Select(item => (string)item.Header!));

            var size = ((Control)view.Content!).DesiredSize;
            items["ExecutionPlanZoomIn"].RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(MenuItem.ClickEvent));
            Update(window);
            Assert.Equal(1.25, view.Zoom);
            Assert.Equal(size.Width * 1.25, ((Control)view.Content!).DesiredSize.Width, 0);

            items["ExecutionPlanZoomOut"].RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(MenuItem.ClickEvent));
            items["ExecutionPlanZoomOut"].RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(MenuItem.ClickEvent));
            Update(window);
            Assert.Equal(0.8, view.Zoom);

            // Ctrl+wheel and Ctrl+plus zoom too.
            view.Focus();
            window.KeyPressQwerty(PhysicalKey.Equal, RawInputModifiers.Control);
            Update(window);
            Assert.Equal(1, view.Zoom);

            // Pan: at 300 % the plan overflows; dragging an empty area moves the view the opposite way.
            view.SetZoom(3);
            Update(window);
            Update(window);
            Assert.True(view.Extent.Width > view.Viewport.Width && view.Extent.Height > view.Viewport.Height);
            // Between the first two columns, which holds only (non hit-testable) arrows.
            var empty = new Point(540, 315);
            window.MouseDown(view.TranslatePoint(empty, window)!.Value, MouseButton.Left);
            Assert.True(view.IsPanning);
            window.MouseMove(view.TranslatePoint(empty - new Point(120, 80), window)!.Value);
            window.MouseUp(view.TranslatePoint(empty - new Point(120, 80), window)!.Value, MouseButton.Left);
            Update(window);
            Assert.False(view.IsPanning);
            Assert.Equal(new Vector(120, 80), view.Offset);

            // Zoom to Fit shows the whole plan in a window too small for it at 100 %.
            window.Width = 400;
            window.Height = 300;
            Update(window);
            items["ExecutionPlanZoomToFit"].RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(MenuItem.ClickEvent));
            Update(window);
            Assert.True(view.Zoom < 1);
            Assert.True(view.Extent.Width <= view.Viewport.Width + 1 && view.Extent.Height <= view.Viewport.Height + 1);
            Assert.Equal(default, view.Offset);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void P2001_3_OperatorAndArrowTooltipsWarningBadgeAndKeyboardSelection()
    {
        const string richPlan = """
            <ShowPlanXML xmlns="http://schemas.microsoft.com/sqlserver/2004/07/showplan" Version="1.5">
              <BatchSequence><Batch><Statements>
                <StmtSimple StatementText="SELECT * FROM dbo.Customers c JOIN dbo.Orders o ON o.CustomerId = c.Id WHERE o.Total > 10" StatementSubTreeCost="0.5">
                  <QueryPlan>
                    <RelOp NodeId="0" PhysicalOp="Hash Match" LogicalOp="Inner Join" EstimateRows="250" EstimateIO="0.01" EstimateCPU="0.045" AvgRowSize="64" EstimatedTotalSubtreeCost="0.5">
                      <Warnings NoJoinPredicate="true" />
                      <Hash>
                        <RelOp NodeId="1" PhysicalOp="Clustered Index Scan" LogicalOp="Clustered Index Scan" EstimateRows="100" EstimateIO="0.02" EstimateCPU="0.005" AvgRowSize="48" EstimatedTotalSubtreeCost="0.1">
                          <OutputList>
                            <ColumnReference Database="[Sales]" Schema="[dbo]" Table="[Customers]" Column="[Id]" />
                          </OutputList>
                          <IndexScan>
                            <Object Database="[Sales]" Schema="[dbo]" Table="[Customers]" Index="[PK_Customers]" />
                          </IndexScan>
                        </RelOp>
                        <RelOp NodeId="2" PhysicalOp="Index Seek" LogicalOp="Index Seek" EstimateRows="500" EstimateIO="0.003125" EstimateCPU="0.000707" AvgRowSize="32" EstimatedTotalSubtreeCost="0.2">
                          <IndexScan Ordered="true" ScanDirection="FORWARD">
                            <Object Database="[Sales]" Schema="[dbo]" Table="[Orders]" Index="[IX_Orders_Customer]" />
                            <Predicate>
                              <ScalarOperator ScalarString="[Orders].[Total]&gt;(10)" />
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

        var language = ((DesktopApp)Application.Current!).Language;
        var view = new ExecutionPlanView(language);
        var window = new Window { Width = 900, Height = 520, Content = view };
        window.Show();
        try
        {
            view.ShowPlan(ExecutionPlan.Parse(richPlan));
            Update(window);

            var nodes = view.GetLogicalDescendants().OfType<Border>()
                .Where(b => b.Tag is ExecutionPlanOperator)
                .ToDictionary(b => ((ExecutionPlanOperator)b.Tag!).NodeId);
            Assert.Equal(3, nodes.Count);

            // Warning badge appears only on the operator with warnings.
            Assert.Single(nodes[0].GetLogicalDescendants().OfType<Canvas>(), c => c.Name == "ExecutionPlanWarningBadge");
            Assert.DoesNotContain(nodes[1].GetLogicalDescendants().OfType<Canvas>(), c => c.Name == "ExecutionPlanWarningBadge");

            // Operator tooltip shows estimated rows, I/O & CPU costs, operator & subtree costs, warnings, and predicates.
            var rootTip = Assert.IsType<StackPanel>(ToolTip.GetTip(nodes[0]));
            Assert.Equal("ExecutionPlanOperatorTooltip", rootTip.Name);
            var rootTipTexts = rootTip.GetLogicalDescendants().OfType<TextBlock>().Select(t => t.Text).ToArray();
            Assert.Contains("Hash Match", rootTipTexts);
            Assert.Contains("Inner Join", rootTipTexts);
            Assert.Contains("Estimated Number of Rows", rootTipTexts);
            Assert.Contains("250", rootTipTexts);
            Assert.Contains("Estimated I/O Cost", rootTipTexts);
            Assert.Contains("0.01", rootTipTexts);
            Assert.Contains("Estimated CPU Cost", rootTipTexts);
            Assert.Contains("0.045", rootTipTexts);
            Assert.Contains("Estimated Subtree Cost", rootTipTexts);
            Assert.Contains("0.5", rootTipTexts);
            Assert.Contains("No Join Predicate", rootTipTexts);

            var seekTip = Assert.IsType<StackPanel>(ToolTip.GetTip(nodes[2]));
            var seekTipTexts = seekTip.GetLogicalDescendants().OfType<TextBlock>().Select(t => t.Text).ToArray();
            Assert.Contains("[Sales].[dbo].[Orders].[IX_Orders_Customer]", seekTipTexts);
            Assert.Contains("[Orders].[Total]>(10)", seekTipTexts);

            // Arrow hit targets carry arrow tooltips with rows, row size, and data size.
            var arrows = view.GetLogicalDescendants().OfType<Avalonia.Controls.Shapes.Polyline>()
                .Where(p => p.Name == "ExecutionPlanArrowHitTarget")
                .ToDictionary(p => ((ExecutionPlanEdgeLayout)p.Tag!).Child.Operator.NodeId);
            Assert.Equal(2, arrows.Count);
            var arrowTip = Assert.IsType<StackPanel>(ToolTip.GetTip(arrows[2]));
            Assert.Equal("ExecutionPlanArrowTooltip", arrowTip.Name);
            var arrowTipTexts = arrowTip.GetLogicalDescendants().OfType<TextBlock>().Select(t => t.Text).ToArray();
            Assert.Contains("Estimated Number of Rows", arrowTipTexts);
            Assert.Contains("500", arrowTipTexts);
            Assert.Contains("Estimated Row Size", arrowTipTexts);
            Assert.Contains("32 B", arrowTipTexts);
            Assert.Contains("Estimated Data Size", arrowTipTexts);
            Assert.Contains("15.6 KB", arrowTipTexts);

            // Clicking an operator selects it and highlights its border; arrow keys navigate across the tree.
            var propertiesRequested = 0;
            view.PropertiesRequested += (_, _) => propertiesRequested++;

            var rootCenter = nodes[0].TranslatePoint(new Point(nodes[0].Bounds.Width / 2, nodes[0].Bounds.Height / 2), window)!.Value;
            window.MouseDown(rootCenter, MouseButton.Left);
            window.MouseUp(rootCenter, MouseButton.Left);
            Update(window);
            Assert.Equal(0, view.SelectedOperator?.NodeId);
            Assert.Contains("selected", nodes[0].Classes);
            Assert.DoesNotContain("selected", nodes[1].Classes);

            window.KeyPress(Key.Right, RawInputModifiers.None, PhysicalKey.ArrowRight, null);
            Update(window);
            Assert.Equal(1, view.SelectedOperator?.NodeId);
            Assert.Contains("selected", nodes[1].Classes);

            window.KeyPress(Key.Down, RawInputModifiers.None, PhysicalKey.ArrowDown, null);
            Update(window);
            Assert.Equal(2, view.SelectedOperator?.NodeId);

            window.KeyPress(Key.Left, RawInputModifiers.None, PhysicalKey.ArrowLeft, null);
            Update(window);
            Assert.Equal(0, view.SelectedOperator?.NodeId);

            // Context menu Properties item triggers PropertiesRequested.
            var propsItem = view.ContextMenu!.Items.OfType<MenuItem>().Single(i => i.Name == "ExecutionPlanProperties");
            propsItem.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(MenuItem.ClickEvent));
            Assert.Equal(1, propertiesRequested);

            // Clicking empty space without dragging clears selection.
            var empty = view.TranslatePoint(new Point(view.Bounds.Width - 20, view.Bounds.Height - 20), window)!.Value;
            window.MouseDown(empty, MouseButton.Left);
            window.MouseUp(empty, MouseButton.Left);
            Update(window);
            Assert.Null(view.SelectedOperator);
            Assert.DoesNotContain("selected", nodes[0].Classes);
        }
        finally { window.Close(); }
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void P04_OperatorNodesSelectExpectedIconsAndGenericFallback(bool dark)
    {
        const string variedPlan = """
            <ShowPlanXML xmlns="http://schemas.microsoft.com/sqlserver/2004/07/showplan" Version="1.5">
              <BatchSequence><Batch><Statements>
                <StmtSimple StatementText="SELECT TOP 10 c.Name, COUNT(*) FROM dbo.Customers c JOIN dbo.Orders o ON o.CustomerId = c.Id WHERE o.Total &gt; 10 GROUP BY c.Name ORDER BY c.Name;" StatementSubTreeCost="1.0">
                  <QueryPlan>
                    <RelOp NodeId="0" PhysicalOp="Top" LogicalOp="Top" EstimateRows="10" EstimatedTotalSubtreeCost="1.0">
                      <Top>
                        <RelOp NodeId="1" PhysicalOp="Sort" LogicalOp="Sort" EstimateRows="100" EstimatedTotalSubtreeCost="0.95">
                          <Sort>
                            <RelOp NodeId="2" PhysicalOp="Nested Loops" LogicalOp="Inner Join" EstimateRows="100" EstimatedTotalSubtreeCost="0.7">
                              <NestedLoops>
                                <RelOp NodeId="3" PhysicalOp="Filter" LogicalOp="Filter" EstimateRows="100" EstimatedTotalSubtreeCost="0.3">
                                  <Filter>
                                    <RelOp NodeId="4" PhysicalOp="Table Scan" LogicalOp="Table Scan" EstimateRows="500" EstimatedTotalSubtreeCost="0.25">
                                      <TableScan><Object Table="[Customers]" /></TableScan>
                                    </RelOp>
                                  </Filter>
                                </RelOp>
                                <RelOp NodeId="5" PhysicalOp="Key Lookup (Clustered)" LogicalOp="Key Lookup" EstimateRows="1" EstimatedTotalSubtreeCost="0.2">
                                  <IndexScan><Object Table="[Orders]" Index="[PK_Orders]" /></IndexScan>
                                </RelOp>
                              </NestedLoops>
                            </RelOp>
                          </Sort>
                        </RelOp>
                      </Top>
                    </RelOp>
                  </QueryPlan>
                </StmtSimple>
                <StmtSimple StatementText="EXEC dbo.CustomOp;" StatementSubTreeCost="0.2">
                  <QueryPlan>
                    <RelOp NodeId="0" PhysicalOp="Custom Future Operator" LogicalOp="Custom Future Operator" EstimateRows="1" EstimatedTotalSubtreeCost="0.2" />
                  </QueryPlan>
                </StmtSimple>
              </Statements></Batch></BatchSequence>
            </ShowPlanXML>
            """;

        var language = ((DesktopApp)Application.Current!).Language;
        var view = new ExecutionPlanView(language);
        var window = new Window
        {
            Width = 1040,
            Height = 460,
            Content = view,
            RequestedThemeVariant = dark ? ThemeVariant.Dark : ThemeVariant.Light
        };
        window.Show();
        try
        {
            view.ShowPlan(ExecutionPlan.Parse(variedPlan));
            Update(window);

            var iconsByOp = view.GetLogicalDescendants().OfType<Border>()
                .Where(b => b.Tag is ExecutionPlanOperator)
                .ToDictionary(
                    b => ((ExecutionPlanOperator)b.Tag!).PhysicalOperation,
                    b => b.GetLogicalDescendants().OfType<ExecutionPlanOperatorIconImage>().Single());

            Assert.Equal("top", iconsByOp["Top"].IconKey);
            Assert.Equal("sort", iconsByOp["Sort"].IconKey);
            Assert.Equal("nested-loops", iconsByOp["Nested Loops"].IconKey);
            Assert.Equal("filter", iconsByOp["Filter"].IconKey);
            Assert.Equal("table-scan", iconsByOp["Table Scan"].IconKey);
            Assert.Equal("key-lookup", iconsByOp["Key Lookup (Clustered)"].IconKey);
            Assert.Equal("generic", iconsByOp["Custom Future Operator"].IconKey);

            var expectedVariant = dark ? ThemeVariant.Dark : ThemeVariant.Light;
            foreach (var icon in iconsByOp.Values)
            {
                Assert.NotNull(icon.Source);
                Assert.Same(ExecutionPlanIconAssets.ImageForKey(icon.IconKey, expectedVariant), icon.Source);
            }

            var directory = Environment.GetEnvironmentVariable("TSDM_CAPTURE_P04_DIR");
            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
                using var bitmap = new RenderTargetBitmap(new PixelSize(1040, 460), new Vector(96, 96));
                bitmap.Render(window);
                bitmap.Save(Path.Combine(directory, dark ? "P-04-plan-dark.png" : "P-04-plan-light.png"), new PngBitmapEncoderOptions());
            }
        }
        finally { window.Close(); }
    }

    private static (Window Window, ExecutionPlanView View) Open(bool dark)
    {
        var language = ((DesktopApp)Application.Current!).Language;
        var view = new ExecutionPlanView(language);
        var window = new Window
        {
            Width = 900,
            Height = 520,
            Content = view,
            RequestedThemeVariant = dark ? ThemeVariant.Dark : ThemeVariant.Light
        };
        window.Show();
        view.ShowPlan(ExecutionPlan.Parse(TwoStatements));
        Update(window);
        return (window, view);
    }

    private static void Capture(Window window, string fileName)
    {
        var directory = Environment.GetEnvironmentVariable("TSDM_CAPTURE_P02_DIR");
        if (string.IsNullOrEmpty(directory))
            return;
        Directory.CreateDirectory(directory);
        Update(window);
        using var bitmap = new RenderTargetBitmap(new PixelSize(900, 520), new Vector(96, 96));
        bitmap.Render(window);
        bitmap.Save(Path.Combine(directory, fileName), new PngBitmapEncoderOptions());
    }

    private static void Update(TopLevel window)
    {
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        Dispatcher.UIThread.RunJobs();
    }
}
