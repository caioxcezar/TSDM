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
            var items = view.ContextMenu!.Items.OfType<MenuItem>().ToDictionary(item => item.Name!);
            Assert.Equal(["ExecutionPlanZoomIn", "ExecutionPlanZoomOut", "ExecutionPlanZoomToFit"], items.Keys);
            Assert.Equal(["Zoom In", "Zoom Out", "Zoom to Fit"], items.Values.Select(item => (string)item.Header!));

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
