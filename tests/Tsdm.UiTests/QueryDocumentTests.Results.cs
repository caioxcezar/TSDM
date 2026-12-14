using System.Text;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform.Storage;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Dock.Model.Avalonia.Controls;
using Tsdm.App;
using Tsdm.Core;
using Tsdm.Data;
using Xunit;

namespace Tsdm.UiTests;

/// <summary>Q-17: results pane container (QE-006 §7, §8, §11).</summary>
public partial class QueryDocumentTests
{
    private static readonly ResultColumn[] CustomerColumns =
        [new("CustomerId", "int", false), new("Day", "date", true)];

    private static Document OpenSelect(MainWindow window)
    {
        var tab = OpenQuery(window, FindDock(window));
        Assert.IsType<QueryDocumentView>(tab.Content).Editor.Text = "SELECT CustomerId, Day FROM Customers;";
        return tab;
    }

    private static Task SelectTwoCustomers(Action<BatchEvent> receive)
    {
        receive(new BatchEvent.Columns(0, CustomerColumns));
        receive(new BatchEvent.Row(0, ["1", "2026-11-15"]));
        receive(new BatchEvent.Row(0, ["2", null]));
        receive(new BatchEvent.SetEnd(0));
        receive(new BatchEvent.RowCount(0, 2));
        return Task.CompletedTask;
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task RS001_11_HoverShowsTheCurrentQueryResultColumnType(bool dark)
    {
        var session = new FakeQuerySession
        {
            OnExecute = receive =>
            {
                receive(new BatchEvent.Columns(0,
                [
                    new ResultColumn("CustomerId", "int", false),
                    new ResultColumn("Name", "nvarchar", true, ColumnSize: 50),
                    new ResultColumn("Notes", "nvarchar", true, IsLong: true)
                ]));
                receive(new BatchEvent.Row(0, ["1", "Ana Souza", "First line\r\nSecond line\twith tab"]));
                receive(new BatchEvent.Row(0, ["2", "Bruno Lima", string.Concat(Enumerable.Repeat("Long customer note. ", 12))]));
                receive(new BatchEvent.Row(0, ["3", null, "Preferences pending"]));
                receive(new BatchEvent.SetEnd(0));
                receive(new BatchEvent.RowCount(0, 3));
                return Task.CompletedTask;
            }
        };
        var app = Assert.IsType<DesktopApp>(Application.Current);
        var previousTheme = app.RequestedThemeVariant;
        app.RequestedThemeVariant = dark ? ThemeVariant.Dark : ThemeVariant.Light;
        var window = new MainWindow { ServerConnection = _ => Task.FromResult<IQuerySession>(session) };
        window.Show();
        try
        {
            var tab = OpenQuery(window, FindDock(window));
            Assert.IsType<QueryDocumentView>(tab.Content).Editor.Text = "SELECT CustomerId, Name, Notes FROM dbo.Customer;";
            await State(tab).ExecuteAsync();
            Update(window);

            var surface = Assert.Single(Pane(tab).Grids).Surface;
            ToolTip.SetShouldUseOverlayLayer(surface, true);
            ToolTip.SetShowDelay(surface, 0);
            Point InHeader(int column) => surface.TranslatePoint(
                new Point(surface.Layout.RowHeaderWidth + surface.Layout.ColumnLeft(column) + 8, 8), window)!.Value;

            window.MouseMove(InHeader(0));
            Assert.True(ToolTip.GetIsOpen(surface));
            Assert.Equal("int, not null", ToolTip.GetTip(surface));

            var nameHeader = InHeader(1);
            window.MouseMove(nameHeader);
            Assert.True(ToolTip.GetIsOpen(surface));
            Assert.Equal("nvarchar(50), null", ToolTip.GetTip(surface));

            if (Environment.GetEnvironmentVariable("TSDM_CAPTURE_R04_SCREENSHOTS") is { Length: > 0 } directory)
            {
                await Task.Delay(250, TestContext.Current.CancellationToken);
                Update(window);
                using var bitmap = new RenderTargetBitmap(PixelSize.FromSize(window.ClientSize, 1), new Vector(96, 96));
                bitmap.Render(window);
                bitmap.Save(Path.Combine(directory, $"R-04-{(dark ? "dark" : "light")}.png"), new PngBitmapEncoderOptions());
            }

            window.MouseMove(InHeader(2));
            Assert.True(ToolTip.GetIsOpen(surface));
            Assert.Equal("nvarchar(max), null", ToolTip.GetTip(surface));

            window.MouseMove(nameHeader + new Point(0, surface.Layout.RowHeight));
            Assert.False(ToolTip.GetIsOpen(surface));
        }
        finally
        {
            window.Close();
            app.RequestedThemeVariant = previousTheme;
        }
    }

    [AvaloniaFact]
    public async Task QE006_SelectByDefaultShowsResultsGridAndMessagesTabsAtTop()
    {
        var window = new MainWindow
        {
            ServerConnection = _ => Task.FromResult<IQuerySession>(new FakeQuerySession { OnExecute = SelectTwoCustomers })
        };
        window.Show();
        try
        {
            var tab = OpenSelect(window);
            Assert.Equal(ResultDestination.Grid, State(tab).Destination);
            await State(tab).ExecuteAsync();
            Update(window);

            var pane = Pane(tab);
            Assert.Equal(Avalonia.Controls.Dock.Top, pane.Tabs.TabStripPlacement);
            Assert.Equal([pane.ResultsTab, pane.MessagesTab], pane.Tabs.Items.OfType<TabItem>().Where(item => item.IsVisible));
            Assert.True(pane.ResultsTab.IsVisible);
            Assert.True(pane.MessagesTab.IsVisible);
            Assert.Same(pane.ResultsTab, pane.Tabs.SelectedItem);
            Assert.Equal(18, pane.ResultsTab.Bounds.Height);
            var grid = Assert.Single(pane.Grids);
            var scroll = Assert.IsType<ScrollViewer>(pane.ResultsTab.Content);
            Assert.Same(scroll.Content, grid.Parent);
            Assert.Equal(scroll.Viewport.Height, grid.Bounds.Height);
            Assert.Equal(0, scroll.ScrollBarMaximum.Y);
            Assert.Equal(["CustomerId", "Day"], grid.Columns);
            Assert.Equal(["1|2026-11-15", "2|NULL"], Rows(grid));
            Assert.StartsWith("\n(2 rows affected)\n\nCompletion time: ", State(tab).Output, StringComparison.Ordinal);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task QE006_2_TwoSelectsStackGridsWithADraggableSplitter()
    {
        var session = new FakeQuerySession
        {
            OnExecute = async receive =>
            {
                await SelectTwoCustomers(receive);
                receive(new BatchEvent.Columns(0, [new ResultColumn("Total", "int", false)]));
                receive(new BatchEvent.Row(0, ["2"]));
                receive(new BatchEvent.SetEnd(0));
                receive(new BatchEvent.RowCount(0, 1));
            }
        };
        var window = new MainWindow { ServerConnection = _ => Task.FromResult<IQuerySession>(session) };
        window.Show();
        try
        {
            var tab = OpenQuery(window, FindDock(window));
            Assert.IsType<QueryDocumentView>(tab.Content).Editor.Text =
                "SELECT CustomerId, Day FROM Customers;\nSELECT COUNT(*) AS Total FROM Customers;";
            await State(tab).ExecuteAsync();
            Update(window);

            var pane = Pane(tab);
            Assert.Collection(pane.Grids, grid => Assert.Equal(["CustomerId", "Day"], grid.Columns),
                grid => Assert.Equal(["Total"], grid.Columns));
            var first = pane.Grids[0];
            var second = pane.Grids[1];
            var scroll = Assert.IsType<ScrollViewer>(pane.ResultsTab.Content);
            var splitter = Assert.Single(scroll.GetVisualDescendants().OfType<GridSplitter>());
            Assert.Equal("Resize result grids", AutomationProperties.GetName(splitter));
            Assert.InRange(splitter.Bounds.Top - first.Bounds.Bottom, -1, 1);
            Assert.InRange(second.Bounds.Top - splitter.Bounds.Bottom, -1, 1);
            Assert.InRange(first.Bounds.Height - second.Bounds.Height, -1, 1);
            double firstHeight = first.Bounds.Height;
            double secondHeight = second.Bounds.Height;
            var start = splitter.TranslatePoint(new Point(splitter.Bounds.Width / 2, splitter.Bounds.Height / 2), window)!.Value;
            var end = start + new Point(0, 30);
            window.MouseDown(start, MouseButton.Left);
            window.MouseMove(end, RawInputModifiers.LeftMouseButton);
            window.MouseUp(end, MouseButton.Left);
            Update(window);

            Assert.InRange(first.Bounds.Height - firstHeight, 29, 31);
            Assert.InRange(secondHeight - second.Bounds.Height, 29, 31);
        }
        finally { window.Close(); }
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task RS001_9_ThreeResultsStackInOneTabAndTheEmptyGridShowsOnlyHeaders(bool dark)
    {
        var session = new FakeQuerySession
        {
            OnExecute = async receive =>
            {
                await SelectTwoCustomers(receive);
                receive(new BatchEvent.Columns(0, [new ResultColumn("PendingOrderId", "int", false)]));
                receive(new BatchEvent.SetEnd(0));
                receive(new BatchEvent.RowCount(0, 0));
                receive(new BatchEvent.Columns(0, [new ResultColumn("Total", "int", false)]));
                receive(new BatchEvent.Row(0, ["2"]));
                receive(new BatchEvent.SetEnd(0));
                receive(new BatchEvent.RowCount(0, 1));
            }
        };
        var app = Assert.IsType<DesktopApp>(Application.Current);
        var previousTheme = app.RequestedThemeVariant;
        app.RequestedThemeVariant = dark ? ThemeVariant.Dark : ThemeVariant.Light;
        var window = new MainWindow
        {
            Width = 1040,
            Height = 900,
            ServerConnection = _ => Task.FromResult<IQuerySession>(session)
        };
        window.Show();
        try
        {
            var tab = OpenQuery(window, FindDock(window));
            Assert.IsType<QueryDocumentView>(tab.Content).Editor.Text =
                "SELECT CustomerId, Day FROM Customers;\nSELECT TOP (0) OrderId AS PendingOrderId FROM Orders;\n"
                + "SELECT COUNT(*) AS Total FROM Customers;";
            await State(tab).ExecuteAsync();
            Update(window);

            var pane = Pane(tab);
            Assert.Same(pane.ResultsTab, pane.Tabs.SelectedItem);
            var scroll = Assert.IsType<ScrollViewer>(pane.ResultsTab.Content);
            Assert.Equal(pane.Grids, scroll.GetVisualDescendants().OfType<ResultGrid>());
            Assert.Equal(2, scroll.GetVisualDescendants().OfType<GridSplitter>().Count());
            Assert.Collection(pane.Grids,
                grid => Assert.Equal(["1|2026-11-15", "2|NULL"], Rows(grid)),
                grid =>
                {
                    Assert.Equal(["PendingOrderId"], grid.Surface.Headers);
                    Assert.Equal(0, grid.RowCount);
                    Assert.Null(grid.Surface.CurrentCell);
                },
                grid => Assert.Equal(["2"], Rows(grid)));
            Assert.All(pane.Grids, grid => Assert.True(grid.Bounds.Height >= 120));

            if (Environment.GetEnvironmentVariable("TSDM_CAPTURE_R05_SCREENSHOTS") is { Length: > 0 } directory)
            {
                using var bitmap = new RenderTargetBitmap(PixelSize.FromSize(window.ClientSize, 1), new Vector(96, 96));
                bitmap.Render(window);
                bitmap.Save(Path.Combine(directory, $"R-05-{(dark ? "dark" : "light")}.png"), new PngBitmapEncoderOptions());
            }

            window.Height = 440;
            Update(window);
            Assert.True(scroll.ScrollBarMaximum.Y > 0);
            Assert.All(pane.Grids, grid => Assert.Equal(120, grid.Bounds.Height));

            var first = pane.Grids[0].Surface;
            var point = first.TranslatePoint(new Point(20, 20), window)!.Value;
            window.MouseWheel(point, new Vector(0, -1));
            Update(window);
            Assert.True(scroll.Offset.Y > 0);
            scroll.Offset = new Vector(0, scroll.ScrollBarMaximum.Y);
            Update(window);
            var last = pane.Grids[^1];
            var bottom = last.TranslatePoint(new Point(0, last.Bounds.Height), scroll)!.Value.Y;
            Assert.InRange(bottom, 0, scroll.Bounds.Height);

            session.OnExecute = SelectTwoCustomers;
            await State(tab).ExecuteAsync();
            Update(window);
            Assert.Single(pane.Grids);
            Assert.Empty(scroll.GetVisualDescendants().OfType<GridSplitter>());
            Assert.Equal(0, scroll.Offset.Y);
            Assert.Equal(0, scroll.ScrollBarMaximum.Y);
        }
        finally
        {
            window.Close();
            app.RequestedThemeVariant = previousTheme;
        }
    }

    [AvaloniaFact]
    public async Task R05_ClickingVisibleXmlInClippedGridKeepsViewportAndOpensViewer()
    {
        var (window, tab, scroll, surface) = await RunScrollableResultStack();
        try
        {
            // Keyboard focus still brings the focused grid into view.
            Assert.True(Pane(tab).Grids[^1].Surface.Focus(NavigationMethod.Tab));
            Update(window);
            Assert.Equal(scroll.ScrollBarMaximum.Y, scroll.Offset.Y);

            scroll.Offset = new Vector(0, 60);
            Update(window);
            Assert.Equal(60, scroll.Offset.Y);
            var cell = new Point(surface.Layout.RowHeaderWidth + 10, 4 * surface.Layout.RowHeight + 5);
            var point = surface.TranslatePoint(cell, window)!.Value;
            Assert.InRange(surface.TranslatePoint(cell, scroll)!.Value.Y, 0, scroll.Viewport.Height);
            Assert.True(surface.IsLinkCell(new GridCell(3, 0)));

            window.MouseDown(point, MouseButton.Left);
            Update(window);
            double offsetAfterPress = scroll.Offset.Y;
            window.MouseUp(point, MouseButton.Left);
            Update(window);

            Assert.Equal(60, offsetAfterPress);
            var viewerTab = Assert.IsType<Document>(FindDock(window).ActiveDockable);
            Assert.NotSame(tab, viewerTab);
            var viewer = Assert.IsType<ValueViewer>(viewerTab.Content);
            Assert.Equal(CellLinkKind.Xml, viewer.Kind);
        }
        finally { window.Close(); }
    }

    [AvaloniaTheory]
    [InlineData(-0.1)]
    [InlineData(0.1)]
    public async Task R05_FractionalWheelInputReachesTheStackOnlyAtTheGridEdge(double delta)
    {
        var (window, _, scroll, surface) = await RunScrollableResultStack();
        try
        {
            scroll.Offset = new Vector(0, 60);
            Update(window);
            Assert.Equal(60, scroll.Offset.Y);
            Assert.True(scroll.Offset.Y < scroll.ScrollBarMaximum.Y);
            Assert.True(surface.MaxFirstRow > 1);
            var point = surface.TranslatePoint(new Point(20, 80), window)!.Value;

            // Start at the opposite edge. Rows are available in the wheel's direction.
            surface.FirstRow = delta < 0 ? 0 : surface.MaxFirstRow;
            int firstRow = surface.FirstRow;
            window.MouseWheel(point, new Vector(0, delta));
            Update(window);
            Assert.Equal(firstRow, surface.FirstRow);
            Assert.Equal(60, scroll.Offset.Y);

            // At the directional limit, the same delta scrolls the stack.
            surface.FirstRow = delta < 0 ? surface.MaxFirstRow : 0;
            firstRow = surface.FirstRow;
            window.MouseWheel(point, new Vector(0, delta));
            Update(window);
            Assert.Equal(firstRow, surface.FirstRow);
            Assert.True(delta < 0 ? scroll.Offset.Y > 60 : scroll.Offset.Y < 60);
        }
        finally { window.Close(); }
    }

    private static async Task<(MainWindow Window, Document Tab, ScrollViewer Scroll, ResultGridSurface Surface)>
        RunScrollableResultStack()
    {
        var session = new FakeQuerySession
        {
            OnExecute = async receive =>
            {
                receive(new BatchEvent.Columns(0, [new ResultColumn("Profile", "xml", false)]));
                for (int row = 0; row < 100; row++)
                    receive(new BatchEvent.Row(0, [ProfileXml]));
                receive(new BatchEvent.SetEnd(0));
                receive(new BatchEvent.RowCount(0, 100));
                await SelectTwoCustomers(receive);
                await SelectTwoCustomers(receive);
            }
        };
        var window = new MainWindow
        {
            Width = 1040,
            Height = 440,
            ServerConnection = _ => Task.FromResult<IQuerySession>(session)
        };
        window.Show();
        try
        {
            var tab = OpenQuery(window, FindDock(window));
            Assert.IsType<QueryDocumentView>(tab.Content).Editor.Text =
                "SELECT Profile FROM Customers; SELECT CustomerId, Day FROM Customers; SELECT CustomerId, Day FROM Customers;";
            await State(tab).ExecuteAsync();
            Update(window);
            var pane = Pane(tab);
            Assert.Equal(3, pane.Grids.Count);
            Assert.Same(pane.ResultsTab, pane.Tabs.SelectedItem);
            return (window, tab, Assert.IsType<ScrollViewer>(pane.ResultsTab.Content), pane.Grids[0].Surface);
        }
        catch
        {
            window.Close();
            throw;
        }
    }

    [AvaloniaFact]
    public async Task QE006_SelectWithNoRowsShowsGridWithHeadersOnly()
    {
        var session = new FakeQuerySession
        {
            OnExecute = receive =>
            {
                receive(new BatchEvent.Columns(0, CustomerColumns));
                receive(new BatchEvent.SetEnd(0));
                receive(new BatchEvent.RowCount(0, 0));
                return Task.CompletedTask;
            }
        };
        var window = new MainWindow { ServerConnection = _ => Task.FromResult<IQuerySession>(session) };
        window.Show();
        try
        {
            var tab = OpenSelect(window);
            await State(tab).ExecuteAsync();
            Update(window);

            var pane = Pane(tab);
            Assert.True(pane.ResultsTab.IsVisible);
            Assert.Same(pane.ResultsTab, pane.Tabs.SelectedItem);
            var grid = Assert.Single(pane.Grids);
            Assert.Equal(0, grid.RowCount);
            Assert.Equal(["CustomerId", "Day"], grid.Surface.Headers);
            Assert.True(grid.IsEffectivelyVisible);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task QE006_UpdateAloneShowsOnlyMessagesTabActiveWithRowsAffected()
    {
        var session = new FakeQuerySession
        {
            OnExecute = receive =>
            {
                receive(new BatchEvent.RowCount(0, 3));
                return Task.CompletedTask;
            }
        };
        var window = new MainWindow { ServerConnection = _ => Task.FromResult<IQuerySession>(session) };
        window.Show();
        try
        {
            var tab = OpenSelect(window);
            Assert.IsType<QueryDocumentView>(tab.Content).Editor.Text = "UPDATE t SET a = 1;";
            await State(tab).ExecuteAsync();
            Update(window);

            var pane = Pane(tab);
            Assert.False(pane.ResultsTab.IsVisible);
            Assert.True(pane.MessagesTab.IsVisible);
            Assert.Same(pane.MessagesTab, pane.Tabs.SelectedItem);
            Assert.Empty(pane.Grids);
            Assert.StartsWith("\n(3 rows affected)\n\nCompletion time: ", pane.Messages.Text, StringComparison.Ordinal);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task QE006_ResultsToTextShowsHeadersUnderlineRowsAndRowCountInOneView()
    {
        var session = new FakeQuerySession
        {
            OnExecute = receive =>
            {
                receive(new BatchEvent.Diagnostic(5703, 0, 1, 1, null, "Changed language setting to us_english."));
                return SelectTwoCustomers(receive);
            }
        };
        var window = new MainWindow { ServerConnection = _ => Task.FromResult<IQuerySession>(session) };
        window.Show();
        try
        {
            var tab = OpenSelect(window);
            Press(window, Key.T, RawInputModifiers.Control, PhysicalKey.T, "t");
            Assert.Equal(ResultDestination.Text, State(tab).Destination);
            await State(tab).ExecuteAsync();
            Update(window);

            var pane = Pane(tab);
            Assert.True(pane.ResultsTab.IsVisible);
            Assert.False(pane.MessagesTab.IsVisible);
            Assert.Same(pane.ResultsTab, pane.Tabs.SelectedItem);
            Assert.Same(pane.TextView, pane.ResultsTab.Content);
            Assert.Empty(pane.Grids);
            Assert.StartsWith("""
                Changed language setting to us_english.
                CustomerId  Day
                ----------- ----------
                1           2026-11-15
                2           NULL

                (2 rows affected)


                """.ReplaceLineEndings("\n").TrimEnd() + "\n\n\nCompletion time: ", pane.TextView.Text, StringComparison.Ordinal);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task QE006_ResultsToTextViewShowsEveryLineThatFits()
    {
        var session = new FakeQuerySession
        {
            OnExecute = receive =>
            {
                receive(new BatchEvent.Columns(0, [new ResultColumn("n", "int", false)]));
                for (int row = 1; row <= 10; row++)
                    receive(new BatchEvent.Row(0, [row.ToString(System.Globalization.CultureInfo.InvariantCulture)]));
                receive(new BatchEvent.SetEnd(0));
                receive(new BatchEvent.RowCount(0, 10));
                return Task.CompletedTask;
            }
        };
        var window = new MainWindow { ServerConnection = _ => Task.FromResult<IQuerySession>(session) };
        window.Show();
        try
        {
            var tab = OpenSelect(window);
            State(tab).Destination = ResultDestination.Text;
            await State(tab).ExecuteAsync();
            Update(window);
            await State(tab).ExecuteAsync();
            Update(window);

            var textView = Pane(tab).TextView.TextArea.TextView;
            Assert.True(textView.VisualLinesValid);
            var viewport = ((Avalonia.Controls.Primitives.IScrollable)textView).Viewport;
            Assert.InRange(viewport.Height, textView.Bounds.Height - 0.5, textView.Bounds.Height + 0.5);
            Assert.True(textView.DocumentHeight < viewport.Height);
            Assert.Equal(textView.Document.LineCount, textView.VisualLines[^1].LastDocumentLine.LineNumber);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task QE006_SwitchingDestinationDoesNotAlterResultsOnScreen()
    {
        var window = new MainWindow
        {
            ServerConnection = _ => Task.FromResult<IQuerySession>(new FakeQuerySession { OnExecute = SelectTwoCustomers })
        };
        window.Show();
        try
        {
            var tab = OpenSelect(window);
            await State(tab).ExecuteAsync();
            Update(window);
            var pane = Pane(tab);
            var grid = Assert.Single(pane.Grids);

            foreach (var (key, physical, symbol, destination) in new[]
            {
                (Key.T, PhysicalKey.T, "t", ResultDestination.Text),
                (Key.F, PhysicalKey.F, "F", ResultDestination.File),
                (Key.D, PhysicalKey.D, "d", ResultDestination.Grid)
            })
            {
                var modifiers = destination == ResultDestination.File
                    ? RawInputModifiers.Control | RawInputModifiers.Shift : RawInputModifiers.Control;
                Press(window, key, modifiers, physical, symbol);
                Assert.Equal(destination, State(tab).Destination);
                Assert.Same(grid, Assert.Single(pane.Grids));
                Assert.Same(pane.ResultsTab, pane.Tabs.SelectedItem);
                Assert.Equal(["1|2026-11-15", "2|NULL"], Rows(grid));
                Assert.StartsWith("\n(2 rows affected)\n\nCompletion time: ", State(tab).Output, StringComparison.Ordinal);
            }

            // The new destination applies on the next execution.
            Press(window, Key.T, RawInputModifiers.Control, PhysicalKey.T, "t");
            await State(tab).ExecuteAsync();
            Update(window);
            Assert.Empty(pane.Grids);
            Assert.StartsWith("CustomerId  Day\n", pane.TextView.Text, StringComparison.Ordinal);
        }
        finally { window.Close(); }
    }

    private static async Task<ResultsFileSaveDialog> WaitForResultsFileDialogAsync(MainWindow window)
    {
        await WaitUntilAsync(window, () => window.OwnedWindows.OfType<ResultsFileSaveDialog>().Any());
        return Assert.Single(window.OwnedWindows.OfType<ResultsFileSaveDialog>());
    }

    private static T ResultsFileControl<T>(ResultsFileSaveDialog dialog, string name) where T : Control =>
        Assert.Single(dialog.GetVisualDescendants().OfType<T>(), control => control.Name == name);

    private static void ChooseResultsFile(ResultsFileSaveDialog dialog) =>
        ResultsFileControl<Button>(dialog, "ResultsFileChooseFile").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

    private static void CancelResultsFile(ResultsFileSaveDialog dialog) =>
        ResultsFileControl<Button>(dialog, "ResultsFileCancel").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

    private static string NormalizeCompletionTimestamps(string text) =>
        System.Text.RegularExpressions.Regex.Replace(
            text.ReplaceLineEndings("\n"),
            @"Completion time: [^\n]+",
            "Completion time: <timestamp>");

    [AvaloniaFact]
    public async Task QE006_ResultsToFilePromptsAtExecutionAndWritesTextOutput()
    {
        var session = new FakeQuerySession { OnExecute = SelectTwoCustomers };
        var window = new MainWindow { ServerConnection = _ => Task.FromResult<IQuerySession>(session) };
        window.Show();
        var directory = Directory.CreateTempSubdirectory();
        try
        {
            var tab = OpenSelect(window);
            var query = State(tab);
            var path = Path.Combine(directory.FullName, "out.rpt");
            File.WriteAllText(path, "old content that is longer than the report");
            FilePickerSaveOptions? asked = null;
            query.PickFile = async options =>
            {
                asked = options;
                Assert.Empty(session.Sent);
                return Assert.IsAssignableFrom<IStorageFile>(await window.StorageProvider.TryGetFileFromPathAsync(path));
            };
            Press(window, Key.F, RawInputModifiers.Control | RawInputModifiers.Shift, PhysicalKey.F, "F");
            Assert.Equal(ResultDestination.File, query.Destination);
            var execution = query.ExecuteAsync();
            var dialog = await WaitForResultsFileDialogAsync(window);
            Assert.Equal("Save Results", dialog.Title);
            Assert.Equal("Unicode (UTF-8 with signature) - Codepage 65001",
                ResultsFileControl<ComboBox>(dialog, "ResultsFileEncoding").SelectedItem?.ToString());
            ChooseResultsFile(dialog);
            await execution;
            Update(window);

            Assert.Equal("Save Results", asked?.Title);
            Assert.Equal("SQLQuery1.rpt", asked?.SuggestedFileName);
            Assert.Equal("rpt", asked?.DefaultExtension);
            Assert.True(asked?.ShowOverwritePrompt);
            Assert.Equal("*.rpt", asked?.FileTypeChoices?[0].Patterns?[0]);
            Assert.Equal("*", asked?.FileTypeChoices?[1].Patterns?[0]);
            Assert.Single(session.Sent);
            var rawBytes = File.ReadAllBytes(path);
            Assert.True(rawBytes.AsSpan().StartsWith(Encoding.UTF8.GetPreamble()));
            var expectedNewLine = ResultsFileOptions.Default.NewLine;
            Assert.StartsWith("""
                CustomerId  Day
                ----------- ----------
                1           2026-11-15
                2           NULL

                (2 rows affected)


                """.ReplaceLineEndings(expectedNewLine).TrimEnd('\r', '\n') + expectedNewLine + expectedNewLine + expectedNewLine + "Completion time: ",
                File.ReadAllText(path, Encoding.UTF8), StringComparison.Ordinal);
            var pane = Pane(tab);
            Assert.False(pane.ResultsTab.IsVisible);
            Assert.True(pane.MessagesTab.IsVisible);
            Assert.Same(pane.MessagesTab, pane.Tabs.SelectedItem);
            Assert.Empty(pane.Grids);
            Assert.StartsWith("\n(2 rows affected)\n\nCompletion time: ", query.Output, StringComparison.Ordinal);
            Assert.EndsWith($"Results saved to: {path}\n", query.Output, StringComparison.Ordinal);

            // Canceling the options dialog runs nothing and keeps the previous results.
            var canceledOptions = query.ExecuteAsync();
            CancelResultsFile(await WaitForResultsFileDialogAsync(window));
            await canceledOptions;
            Update(window);
            Assert.Single(session.Sent);
            Assert.EndsWith($"Results saved to: {path}\n", query.Output, StringComparison.Ordinal);
            Assert.Equal("Query executed successfully.", query.Status);

            // Canceling the native chooser runs nothing and keeps the previous results.
            query.PickFile = _ => Task.FromResult<IStorageFile?>(null);
            var canceledPicker = query.ExecuteAsync();
            ChooseResultsFile(await WaitForResultsFileDialogAsync(window));
            await canceledPicker;
            Update(window);
            Assert.Single(session.Sent);
            Assert.EndsWith($"Results saved to: {path}\n", query.Output, StringComparison.Ordinal);
            Assert.Equal("Query executed successfully.", query.Status);
        }
        finally
        {
            window.Close();
            directory.Delete(recursive: true);
        }
    }

    [AvaloniaFact]
    public async Task RS003_8_ResultsToFilePromptsBeforeRunningWritesIdenticalTextAndCancelRunsNothing()
    {
        var session = new FakeQuerySession
        {
            OnExecute = receive =>
            {
                receive(new BatchEvent.Diagnostic(0, 0, 1, 1, null, "Starting report"));
                receive(new BatchEvent.Columns(0,
                [
                    new ResultColumn("Id", "int", false, ColumnSize: 4),
                    new ResultColumn("Code", "varchar", true, ColumnSize: 8)
                ]));
                receive(new BatchEvent.Row(0, ["7", "ABC"]));
                receive(new BatchEvent.Row(0, ["8", null]));
                receive(new BatchEvent.SetEnd(0));
                receive(new BatchEvent.RowCount(0, 2));
                receive(new BatchEvent.Diagnostic(0, 0, 1, 3, null, "Done"));
                return Task.CompletedTask;
            }
        };
        var window = new MainWindow { ServerConnection = _ => Task.FromResult<IQuerySession>(session) };
        window.Show();
        var directory = Directory.CreateTempSubdirectory();
        try
        {
            var tab = OpenQuery(window, FindDock(window));
            var view = Assert.IsType<QueryDocumentView>(tab.Content);
            view.Editor.Text = "PRINT 'Starting report';\nSELECT Id, Code FROM Items;\nPRINT 'Done';";
            var query = State(tab);
            Assert.True(await query.ApplyQueryOptionsAsync(query.QueryOptions with
            {
                Text = query.QueryOptions.Text with { IncludeQuery = true }
            }));

            // First run in Results to Text to capture the reference output.
            query.Destination = ResultDestination.Text;
            await query.ExecuteAsync();
            Update(window);
            var textModeOutput = Pane(tab).TextView.Text;
            Assert.Single(session.Sent);

            // Switch to Results to File; previous text view stays intact until a run starts.
            Press(window, Key.F, RawInputModifiers.Control | RawInputModifiers.Shift, PhysicalKey.F, "F");
            Assert.Equal(ResultDestination.File, query.Destination);
            Assert.Equal(textModeOutput, Pane(tab).TextView.Text);

            // Cancel in Save Results options dialog: runs nothing, keeps previous text and status.
            var cancelOptions = query.ExecuteAsync();
            CancelResultsFile(await WaitForResultsFileDialogAsync(window));
            await cancelOptions;
            Update(window);
            Assert.Single(session.Sent);
            Assert.Equal(textModeOutput, Pane(tab).TextView.Text);
            Assert.Equal("Query executed successfully.", query.Status);

            // Cancel in native file chooser: runs nothing, keeps previous text and status.
            query.PickFile = _ => Task.FromResult<IStorageFile?>(null);
            var cancelNative = query.ExecuteAsync();
            ChooseResultsFile(await WaitForResultsFileDialogAsync(window));
            await cancelNative;
            Update(window);
            Assert.Single(session.Sent);
            Assert.Equal(textModeOutput, Pane(tab).TextView.Text);
            Assert.Equal("Query executed successfully.", query.Status);

            // Confirm both dialogs: asks before running and writes identical text to the file.
            var reportPath = Path.Combine(directory.FullName, "identical.rpt");
            File.WriteAllText(reportPath, string.Empty);
            var pickerSawNoSecondExecution = false;
            query.PickFile = async _ =>
            {
                pickerSawNoSecondExecution = session.Sent.Count == 1;
                return Assert.IsAssignableFrom<IStorageFile>(await window.StorageProvider.TryGetFileFromPathAsync(reportPath));
            };
            var runToFile = query.ExecuteAsync();
            ChooseResultsFile(await WaitForResultsFileDialogAsync(window));
            await runToFile;
            Update(window);

            Assert.True(pickerSawNoSecondExecution);
            Assert.Equal(2, session.Sent.Count);
            var fileText = File.ReadAllText(reportPath, Encoding.UTF8);
            Assert.Equal(NormalizeCompletionTimestamps(textModeOutput), NormalizeCompletionTimestamps(fileText));
            Assert.False(Pane(tab).ResultsTab.IsVisible);
            Assert.True(Pane(tab).MessagesTab.IsVisible);
            Assert.EndsWith($"Results saved to: {reportPath}\n", query.Output, StringComparison.Ordinal);
        }
        finally
        {
            window.Close();
            directory.Delete(recursive: true);
        }
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task RS003_ResultsToFileRespectsEncodingLineEndingsAndQueryResultsDirectory(bool dark)
    {
        using var paths = new TemporaryMessageSettings();
        var resultsDir = Directory.CreateTempSubdirectory();
        var app = Assert.IsType<DesktopApp>(Application.Current);
        var previousTheme = app.RequestedThemeVariant;
        app.RequestedThemeVariant = dark ? ThemeVariant.Dark : ThemeVariant.Light;
        var session = new FakeQuerySession
        {
            OnExecute = receive =>
            {
                receive(new BatchEvent.Columns(0, [new ResultColumn("Name", "nvarchar", false, ColumnSize: 16)]));
                receive(new BatchEvent.Row(0, ["Café"]));
                receive(new BatchEvent.SetEnd(0));
                receive(new BatchEvent.RowCount(0, 1));
                return Task.CompletedTask;
            }
        };
        var window = new MainWindow(settings: paths.Store)
        {
            ServerConnection = _ => Task.FromResult<IQuerySession>(session)
        };
        window.Show();
        try
        {
            var tab = OpenSelect(window);
            var query = State(tab);
            // Updating Query results directory after the editor opens takes effect on the next run.
            paths.Store.Set(SettingsStore.QueryResultsDirectory, resultsDir.FullName);

            var firstPath = Path.Combine(resultsDir.FullName, "utf16-crlf.rpt");
            File.WriteAllText(firstPath, string.Empty);
            FilePickerSaveOptions? firstAsked = null;
            query.PickFile = async options =>
            {
                firstAsked = options;
                return Assert.IsAssignableFrom<IStorageFile>(await window.StorageProvider.TryGetFileFromPathAsync(firstPath));
            };
            query.Destination = ResultDestination.File;

            var firstRun = query.ExecuteAsync();
            var dialog = await WaitForResultsFileDialogAsync(window);
            var encodingBox = ResultsFileControl<ComboBox>(dialog, "ResultsFileEncoding");
            var lineEndingBox = ResultsFileControl<ComboBox>(dialog, "ResultsFileLineEndings");
            Assert.Equal("Unicode (UTF-8 with signature) - Codepage 65001", encodingBox.SelectedItem?.ToString());
            var expectedLineEndingIndex = OperatingSystem.IsWindows() ? 1 : 0;
            Assert.Equal(expectedLineEndingIndex, lineEndingBox.SelectedIndex);

            if (Environment.GetEnvironmentVariable("TSDM_CAPTURE_R13_SCREENSHOTS") is { Length: > 0 } captureDir)
            {
                Directory.CreateDirectory(captureDir);
                await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background);
                dialog.UpdateLayout();
                var size = new PixelSize((int)Math.Ceiling(dialog.Bounds.Width), (int)Math.Ceiling(dialog.Bounds.Height));
                using var bitmap = new RenderTargetBitmap(size, new Vector(96, 96));
                bitmap.Render(dialog);
                bitmap.Save(Path.Combine(captureDir, $"R-13-{(dark ? "dark" : "light")}.png"),
                    new PngBitmapEncoderOptions());
            }

            // Pick UTF-16 LE and Windows (CR LF).
            encodingBox.SelectedIndex = 2;
            lineEndingBox.SelectedIndex = 1;
            ChooseResultsFile(dialog);
            await firstRun;
            Update(window);

            Assert.Equal(resultsDir.FullName, firstAsked?.SuggestedStartLocation?.TryGetLocalPath());
            var bytes = File.ReadAllBytes(firstPath);
            Assert.True(bytes.AsSpan().StartsWith(Encoding.Unicode.GetPreamble()));
            var decoded = Encoding.Unicode.GetString(bytes.AsSpan(Encoding.Unicode.GetPreamble().Length));
            Assert.Contains("Café\r\n", decoded, StringComparison.Ordinal);
            Assert.DoesNotContain("\n", decoded.Replace("\r\n", string.Empty, StringComparison.Ordinal), StringComparison.Ordinal);
            Assert.EndsWith($"Results saved to: {firstPath}\n", query.Output, StringComparison.Ordinal);

            // Second execution asks for a file again (RS-003 §7.3).
            var secondPath = Path.Combine(resultsDir.FullName, "second.rpt");
            File.WriteAllText(secondPath, string.Empty);
            var secondPickerCalled = false;
            query.PickFile = async _ =>
            {
                secondPickerCalled = true;
                return Assert.IsAssignableFrom<IStorageFile>(await window.StorageProvider.TryGetFileFromPathAsync(secondPath));
            };
            var secondRun = query.ExecuteAsync();
            ChooseResultsFile(await WaitForResultsFileDialogAsync(window));
            await secondRun;
            Update(window);

            Assert.True(secondPickerCalled);
            Assert.True(File.ReadAllBytes(secondPath).AsSpan().StartsWith(Encoding.UTF8.GetPreamble()));
            Assert.EndsWith($"Results saved to: {secondPath}\n", query.Output, StringComparison.Ordinal);
        }
        finally
        {
            window.Close();
            app.RequestedThemeVariant = previousTheme;
            resultsDir.Delete(recursive: true);
        }
    }

    [AvaloniaFact]
    public async Task RS003_ReportWriteFailureStopsExecutionAndShowsErrorStatus()
    {
        var directory = Directory.CreateTempSubdirectory();
        var reportPath = Path.Combine(directory.FullName, "out.rpt");
        File.WriteAllText(reportPath, string.Empty);
        var session = new FakeQuerySession
        {
            RunBatch = async (receive, token) =>
            {
                receive(new BatchEvent.Diagnostic(0, 0, 1, 1, null, new string('x', 4096)));
                await Task.Delay(Timeout.InfiniteTimeSpan, token)
                    .ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
                return new BatchResult(BatchOutcome.Canceled, true);
            }
        };
        var window = new MainWindow { ServerConnection = _ => Task.FromResult<IQuerySession>(session) };
        window.Show();
        try
        {
            var tab = OpenSelect(window);
            var query = State(tab);
            query.PickFile = async _ => Assert.IsAssignableFrom<IStorageFile>(
                await window.StorageProvider.TryGetFileFromPathAsync(reportPath));
            query.OpenReportStream = _ => Task.FromResult<Stream>(new FailingReportStream());
            Press(window, Key.F, RawInputModifiers.Control | RawInputModifiers.Shift, PhysicalKey.F, "F");

            var execution = query.ExecuteAsync();
            ChooseResultsFile(await WaitForResultsFileDialogAsync(window));
            await WaitUntilAsync(window, () => window.OwnedWindows.OfType<ErrorDialog>().Any());
            var errorDialog = Assert.Single(window.OwnedWindows.OfType<ErrorDialog>());
            Assert.Contains(errorDialog.GetVisualDescendants().OfType<TextBlock>(),
                text => text.Text == "Could not write to the results file.");
            Assert.Contains(errorDialog.GetVisualDescendants().OfType<TextBlock>(),
                text => text.Text == "↳  " + FailingReportStream.WriteError);
            errorDialog.Close();
            await execution.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
            Update(window);

            Assert.Equal("Query completed with errors.", query.Status);
            var firstIndex = query.Output.IndexOf(FailingReportStream.WriteError, StringComparison.Ordinal);
            Assert.True(firstIndex >= 0);
            Assert.Equal(-1, query.Output.IndexOf(FailingReportStream.WriteError, firstIndex + 1, StringComparison.Ordinal));
            Assert.DoesNotContain("Query was canceled by user.", query.Output, StringComparison.Ordinal);
            Assert.DoesNotContain("Completion time:", query.Output, StringComparison.Ordinal);
            Assert.DoesNotContain("Results saved to:", query.Output, StringComparison.Ordinal);
        }
        finally
        {
            window.Close();
            directory.Delete(recursive: true);
        }
    }

    [AvaloniaFact]
    public async Task RS003_ReportCloseFlushFailureShowsErrorDialogAndOmitsSavedPath()
    {
        var directory = Directory.CreateTempSubdirectory();
        var reportPath = Path.Combine(directory.FullName, "out.rpt");
        File.WriteAllText(reportPath, string.Empty);
        var session = new FakeQuerySession { OnExecute = SelectTwoCustomers };
        var window = new MainWindow { ServerConnection = _ => Task.FromResult<IQuerySession>(session) };
        window.Show();
        try
        {
            var tab = OpenSelect(window);
            var query = State(tab);
            query.PickFile = async _ => Assert.IsAssignableFrom<IStorageFile>(
                await window.StorageProvider.TryGetFileFromPathAsync(reportPath));
            query.OpenReportStream = _ => Task.FromResult<Stream>(new FailingFlushReportStream());
            query.Destination = ResultDestination.File;

            var execution = query.ExecuteAsync();
            ChooseResultsFile(await WaitForResultsFileDialogAsync(window));
            await WaitUntilAsync(window, () => window.OwnedWindows.OfType<ErrorDialog>().Any());
            var errorDialog = Assert.Single(window.OwnedWindows.OfType<ErrorDialog>());
            Assert.Contains(errorDialog.GetVisualDescendants().OfType<TextBlock>(),
                text => text.Text == "Could not write to the results file.");
            Assert.Contains(errorDialog.GetVisualDescendants().OfType<TextBlock>(),
                text => text.Text == "↳  " + FailingFlushReportStream.FlushError);
            errorDialog.Close();
            await execution.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
            Update(window);

            Assert.Equal("Query completed with errors.", query.Status);
            Assert.Contains(FailingFlushReportStream.FlushError, query.Output, StringComparison.Ordinal);
            Assert.DoesNotContain("Results saved to:", query.Output, StringComparison.Ordinal);
        }
        finally
        {
            window.Close();
            directory.Delete(recursive: true);
        }
    }

    private sealed class FailingReportStream : MemoryStream
    {
        public const string WriteError = "The report destination is full.";

        public override void Write(byte[] buffer, int offset, int count) => throw new IOException(WriteError);
        public override void Write(ReadOnlySpan<byte> buffer) => throw new IOException(WriteError);
    }

    private sealed class FailingFlushReportStream : MemoryStream
    {
        public const string FlushError = "Disk quota exceeded while flushing report.";

        public override void Flush() => throw new IOException(FlushError);
    }

    [AvaloniaFact]
    public async Task QE006_CtrlRHidesAndRestoresPaneAtPreviousHeight()
    {
        var window = new MainWindow
        {
            ServerConnection = _ => Task.FromResult<IQuerySession>(new FakeQuerySession { OnExecute = SelectTwoCustomers })
        };
        window.Show();
        try
        {
            var tab = OpenSelect(window);
            await State(tab).ExecuteAsync();
            Update(window);
            var view = Assert.IsType<QueryDocumentView>(tab.Content);
            // As left by dragging the splitter.
            view.RowDefinitions[0].Height = new GridLength(3, GridUnitType.Star);
            view.RowDefinitions[2].Height = new GridLength(7, GridUnitType.Star);
            Update(window);
            var height = view.ResultsPane.Bounds.Height;
            Assert.True(height > 0);

            Press(window, Key.R, RawInputModifiers.Control, PhysicalKey.R, "r");
            Assert.False(view.ResultsPane.IsVisible);
            Assert.Equal(0, view.RowDefinitions[2].Height.Value);

            Press(window, Key.R, RawInputModifiers.Control, PhysicalKey.R, "r");
            Assert.True(view.ResultsPane.IsVisible);
            Assert.Equal(new GridLength(3, GridUnitType.Star), view.RowDefinitions[0].Height);
            Assert.Equal(new GridLength(7, GridUnitType.Star), view.RowDefinitions[2].Height);
            Assert.Equal(height, view.ResultsPane.Bounds.Height);
            Assert.Single(view.ResultsPane.Grids);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task QE006_RowsAppearProgressivelyDuringLongRunningSelect()
    {
        var more = new TaskCompletionSource();
        var release = new TaskCompletionSource();
        var session = new FakeQuerySession
        {
            OnExecute = async receive =>
            {
                receive(new BatchEvent.Columns(0, [new ResultColumn("n", "int", false)]));
                for (int row = 1; row <= 3; row++)
                    receive(new BatchEvent.Row(0, [row.ToString(System.Globalization.CultureInfo.InvariantCulture)]));
                await more.Task;
                for (int row = 4; row <= 3 + QueryDocument.GridRefreshRows; row++)
                    receive(new BatchEvent.Row(0, [row.ToString(System.Globalization.CultureInfo.InvariantCulture)]));
                await release.Task;
                receive(new BatchEvent.SetEnd(0));
            }
        };
        var window = new MainWindow { ServerConnection = _ => Task.FromResult<IQuerySession>(session) };
        window.Show();
        try
        {
            var tab = OpenSelect(window);
            var running = State(tab).ExecuteAsync();
            Update(window);
            var grid = Assert.Single(Pane(tab).Grids);
            Assert.True(State(tab).IsExecuting);

            // The refresh interval shows the first rows while the query still runs.
            var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(5);
            while (grid.RowCount < 3 && DateTime.UtcNow < deadline)
            {
                await Task.Delay(QueryDocument.GridRefreshInterval);
                Update(window);
            }
            Assert.Equal(3, grid.RowCount);
            Assert.True(State(tab).IsExecuting);

            // A full chunk of rows shows without waiting for the interval.
            more.SetResult();
            await Task.Run(() => Task.Delay(50));
            Dispatcher.UIThread.RunJobs();
            Assert.True(grid.RowCount >= QueryDocument.GridRefreshRows);
            Assert.True(State(tab).IsExecuting);

            release.SetResult();
            await running;
            Update(window);
            Assert.Equal(3 + QueryDocument.GridRefreshRows, grid.RowCount);
            // Only the visible rows are realized.
            ResultGridTests.Draw(grid);
            Assert.InRange(grid.Surface.RowsReadLastFrame, 1, 100);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void QE006_ResultsToMenuChecksActiveEditorDestination()
    {
        var window = new MainWindow();
        window.Show();
        try
        {
            var tab = OpenSelect(window);
            State(tab).Destination = ResultDestination.Text;
            var menu = window.GetLogicalDescendants().OfType<MenuItem>().Single(item => item.Name == "ResultsToMenu");
            menu.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(MenuItem.SubmenuOpenedEvent, menu));
            var items = menu.Items.OfType<MenuItem>().ToDictionary(item => item.Name!, item => item.IsChecked);
            Assert.Equal(new Dictionary<string, bool>
            {
                ["ResultsText"] = true,
                ["ResultsGrid"] = false,
                ["ResultsFile"] = false
            }, items);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task RS003_2_IntColumnIs11CharsAndVarchar8Is8CharsInTextView()
    {
        var session = new FakeQuerySession
        {
            OnExecute = receive =>
            {
                receive(new BatchEvent.Columns(0,
                [
                    new ResultColumn("Id", "int", false, ColumnSize: 4),
                    new ResultColumn("Code", "varchar", true, ColumnSize: 8)
                ]));
                receive(new BatchEvent.Row(0, ["7", "ABC"]));
                receive(new BatchEvent.Row(0, [null, null]));
                receive(new BatchEvent.SetEnd(0));
                receive(new BatchEvent.RowCount(0, 2));
                return Task.CompletedTask;
            }
        };
        var window = new MainWindow { ServerConnection = _ => Task.FromResult<IQuerySession>(session) };
        window.Show();
        try
        {
            var tab = OpenSelect(window);
            State(tab).Destination = ResultDestination.Text;
            await State(tab).ExecuteAsync();
            Update(window);

            var lines = Pane(tab).TextView.Text.Split('\n');
            Assert.Equal("Id          Code", lines[0]);
            Assert.Equal("----------- --------", lines[1]);
            Assert.Equal("7           ABC", lines[2]);
            Assert.Equal("NULL        NULL", lines[3]);
            Assert.Equal(string.Empty, lines[4]);
            Assert.Equal("(2 rows affected)", lines[5]);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task RS003_3_VarcharMaxTruncatesAt256ByDefaultAnd1000InNewEditorWhenRaised()
    {
        using var paths = new TemporaryMessageSettings();
        var longText = new string('a', 1200);
        var session = new FakeQuerySession
        {
            OnExecute = receive =>
            {
                receive(new BatchEvent.Columns(0, [new ResultColumn("Body", "varchar", true, ColumnSize: null)]));
                receive(new BatchEvent.Row(0, [longText]));
                receive(new BatchEvent.SetEnd(0));
                receive(new BatchEvent.RowCount(0, 1));
                return Task.CompletedTask;
            }
        };
        var window = new MainWindow(null, paths.Store)
        {
            ServerConnection = _ => Task.FromResult<IQuerySession>(session)
        };
        window.Show();
        try
        {
            var tab = OpenSelect(window);
            State(tab).Destination = ResultDestination.Text;
            await State(tab).ExecuteAsync();
            Update(window);

            var defaultLines = Pane(tab).TextView.Text.Split('\n');
            Assert.Equal(256, defaultLines[1].Length);
            Assert.Equal(new string('a', 256), defaultLines[2]);

            paths.Store.Set(SettingsStore.ResultsToTextMaxCharsPerColumn, 1000);
            await State(tab).ExecuteAsync();
            Update(window);
            var existingLines = Pane(tab).TextView.Text.Split('\n');
            Assert.Equal(defaultLines[1..3], existingLines[1..3]);

            session.Sibling = new FakeQuerySession { OnExecute = session.OnExecute };
            var newTab = OpenSelect(window);
            State(newTab).Destination = ResultDestination.Text;
            await State(newTab).ExecuteAsync();
            Update(window);

            var raisedLines = Pane(newTab).TextView.Text.Split('\n');
            Assert.Equal(1000, raisedLines[1].Length);
            Assert.Equal(new string('a', 1000), raisedLines[2]);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task RS003_5_PrintOutputAppearsInOrderWithResultSets()
    {
        var session = new FakeQuerySession
        {
            OnExecute = receive =>
            {
                receive(new BatchEvent.Diagnostic(0, 0, 1, 1, null, "before"));
                receive(new BatchEvent.Columns(0, [new ResultColumn("A", "int", false)]));
                receive(new BatchEvent.Row(0, ["1"]));
                receive(new BatchEvent.SetEnd(0));
                receive(new BatchEvent.RowCount(0, 1));
                receive(new BatchEvent.Diagnostic(0, 0, 1, 3, null, "between"));
                receive(new BatchEvent.Columns(1, [new ResultColumn("B", "int", false)]));
                receive(new BatchEvent.Row(1, ["2"]));
                receive(new BatchEvent.SetEnd(1));
                receive(new BatchEvent.RowCount(1, 1));
                receive(new BatchEvent.Diagnostic(0, 0, 1, 5, null, "after"));
                return Task.CompletedTask;
            }
        };
        var window = new MainWindow { ServerConnection = _ => Task.FromResult<IQuerySession>(session) };
        window.Show();
        try
        {
            var tab = OpenSelect(window);
            State(tab).Destination = ResultDestination.Text;
            await State(tab).ExecuteAsync();
            Update(window);

            var text = Pane(tab).TextView.Text;
            Assert.False(Pane(tab).MessagesTab.IsVisible);
            int beforeIdx = text.IndexOf("before\n", StringComparison.Ordinal);
            int firstSetIdx = text.IndexOf("A\n-----------\n1\n", StringComparison.Ordinal);
            int betweenIdx = text.IndexOf("between\n", StringComparison.Ordinal);
            int secondSetIdx = text.IndexOf("B\n-----------\n2\n", StringComparison.Ordinal);
            int afterIdx = text.IndexOf("after\n", StringComparison.Ordinal);
            Assert.True(beforeIdx >= 0 && beforeIdx < firstSetIdx);
            Assert.True(firstSetIdx < betweenIdx && betweenIdx < secondSetIdx);
            Assert.True(secondSetIdx < afterIdx);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task RS003_9_TextViewContextMenuCopiesAndSavesResults()
    {
        var session = new FakeQuerySession { OnExecute = SelectTwoCustomers };
        var window = new MainWindow { ServerConnection = _ => Task.FromResult<IQuerySession>(session) };
        window.Show();
        var directory = Directory.CreateTempSubdirectory();
        try
        {
            var tab = OpenSelect(window);
            var query = State(tab);
            query.Destination = ResultDestination.Text;
            await query.ExecuteAsync();
            Update(window);

            var pane = Pane(tab);
            var menu = Assert.IsType<ContextMenu>(pane.TextView.ContextMenu);
            var items = menu.Items.OfType<MenuItem>().ToDictionary(item => item.Name!);
            Assert.Equal(["Copy", "SelectAll", "SaveResultsAs", "Find", "Print"], items.Keys);

            // Select All and Copy via context menu.
            items["SelectAll"].RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(MenuItem.ClickEvent));
            Update(window);
            Assert.Equal(pane.TextView.Text, pane.TextView.SelectedText);

            items["Copy"].RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(MenuItem.ClickEvent));
            Update(window);
            var clipboard = await window.Clipboard!.TryGetTextAsync();
            Assert.Equal(pane.TextView.Text, clipboard);

            // Save Results As... via context menu.
            var savePath = Path.Combine(directory.FullName, "saved.rpt");
            File.WriteAllText(savePath, string.Empty);
            FilePickerSaveOptions? asked = null;
            query.PickFile = async options =>
            {
                asked = options;
                return Assert.IsAssignableFrom<IStorageFile>(await window.StorageProvider.TryGetFileFromPathAsync(savePath));
            };
            items["SaveResultsAs"].RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(MenuItem.ClickEvent));
            await WaitUntilAsync(window, () => File.ReadAllText(savePath, Encoding.UTF8).Length > 0);

            Assert.Equal("Save Results", asked?.Title);
            Assert.Equal("SQLQuery1.rpt", asked?.SuggestedFileName);
            Assert.Equal(pane.TextView.Text, File.ReadAllText(savePath, Encoding.UTF8));
        }
        finally
        {
            window.Close();
            directory.Delete(recursive: true);
        }
    }

    [AvaloniaFact]
    public async Task RS003_10_TextViewFollowsStreamingOutputAndStopsAfterUserScrollsUp()
    {
        var chunk1Sent = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var allowChunk2 = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var session = new FakeQuerySession
        {
            OnExecute = async receive =>
            {
                receive(new BatchEvent.Columns(0, [new ResultColumn("n", "int", false)]));
                for (int row = 1; row <= 80; row++)
                    receive(new BatchEvent.Row(0, [row.ToString(System.Globalization.CultureInfo.InvariantCulture)]));
                chunk1Sent.TrySetResult();
                await allowChunk2.Task;
                for (int row = 81; row <= 160; row++)
                    receive(new BatchEvent.Row(0, [row.ToString(System.Globalization.CultureInfo.InvariantCulture)]));
                receive(new BatchEvent.SetEnd(0));
                receive(new BatchEvent.RowCount(0, 160));
            }
        };
        var window = new MainWindow { ServerConnection = _ => Task.FromResult<IQuerySession>(session) };
        window.Show();
        try
        {
            var tab = OpenSelect(window);
            State(tab).Destination = ResultDestination.Text;
            var running = State(tab).ExecuteAsync();
            await chunk1Sent.Task;
            await WaitUntilAsync(window, () => Pane(tab).TextView.Document.LineCount >= 82);

            var pane = Pane(tab);
            var textView = pane.TextView.TextArea.TextView;
            var scrollable = (Avalonia.Controls.Primitives.IScrollable)textView;
            Assert.True(pane.IsFollowingTextOutput);
            Assert.True(textView.DocumentHeight > scrollable.Viewport.Height);
            Assert.True(scrollable.Offset.Y > 0);
            Assert.True(TextScrollFollowState.IsAtBottom(scrollable.Offset.Y, scrollable.Viewport.Height, textView.DocumentHeight));

            // User scrolls up: following stops.
            var scrollViewer = Assert.IsType<ScrollViewer>(pane.TextView.TextArea.TextView.FindAncestorOfType<ScrollViewer>());
            scrollViewer.Offset = new Avalonia.Vector(0, 0);
            Update(window);
            Assert.Equal(0, scrollable.Offset.Y);
            Assert.False(pane.IsFollowingTextOutput);

            // Second chunk streams in: view stays at top instead of jumping to bottom.
            allowChunk2.SetResult();
            await running;
            Update(window);
            Assert.True(pane.TextView.Document.LineCount >= 162);
            Assert.False(pane.IsFollowingTextOutput);
            Assert.Equal(0, scrollable.Offset.Y);
        }
        finally { window.Close(); }
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task RS003_CaptureResultsToTextScreenshots(bool dark)
    {
        var directory = Environment.GetEnvironmentVariable("TSDM_R11_CAPTURE_DIR");
        if (string.IsNullOrWhiteSpace(directory))
            return;

        var app = Application.Current!;
        var previousTheme = app.RequestedThemeVariant;
        app.RequestedThemeVariant = dark ? ThemeVariant.Dark : ThemeVariant.Light;
        var session = new FakeQuerySession
        {
            OnExecute = receive =>
            {
                receive(new BatchEvent.Diagnostic(0, 0, 1, 1, null, "Starting customer report"));
                receive(new BatchEvent.Columns(0,
                [
                    new ResultColumn("CustomerId", "int", false, ColumnSize: 4),
                    new ResultColumn("Code", "varchar", true, ColumnSize: 8),
                    new ResultColumn("Name", "nvarchar", false, ColumnSize: 16),
                    new ResultColumn("Balance", "money", true),
                    new ResultColumn("BirthDate", "date", true)
                ]));
                receive(new BatchEvent.Row(0, ["1", "CUST-001", "Ana Souza", "1234.56", "1990-02-28"]));
                receive(new BatchEvent.Row(0, ["2", "CUST-002", "Bruno Lima", "0.00", null]));
                receive(new BatchEvent.Row(0, ["3", null, "Carla Dias", "99999.9999", "2001-12-31"]));
                receive(new BatchEvent.SetEnd(0));
                receive(new BatchEvent.RowCount(0, 3));
                receive(new BatchEvent.Diagnostic(0, 0, 1, 5, null, "Report complete"));
                return Task.CompletedTask;
            }
        };
        var window = new MainWindow { ServerConnection = _ => Task.FromResult<IQuerySession>(session) };
        window.Show();
        try
        {
            var tab = OpenQuery(window, FindDock(window));
            Assert.IsType<QueryDocumentView>(tab.Content).Editor.Text =
                "PRINT 'Starting customer report';\nSELECT CustomerId, Code, Name, Balance, BirthDate FROM dbo.Customer;\nPRINT 'Report complete';";
            State(tab).Destination = ResultDestination.Text;
            await State(tab).ExecuteAsync();
            Update(window);

            Directory.CreateDirectory(directory);
            window.UpdateLayout();
            Assert.Equal(1, Pane(tab).TextView.TextArea.TextView.VisualLines[0].FirstDocumentLine.LineNumber);
            using var bitmap = new RenderTargetBitmap(PixelSize.FromSize(window.ClientSize, 1), new Vector(96, 96));
            bitmap.Render(window);
            bitmap.Save(Path.Combine(directory, $"R-11-{(dark ? "dark" : "light")}.png"),
                new PngBitmapEncoderOptions());
        }
        finally
        {
            window.Close();
            app.RequestedThemeVariant = previousTheme;
        }
    }

    [AvaloniaFact]
    public async Task RS001_14_NewEditorGridFollowsGridResultsFontAndColorSettings()
    {
        var directory = Directory.CreateTempSubdirectory();
        var paths = new AppPaths(directory.FullName, directory.FullName, directory.FullName, directory.FullName);
        var settings = new SettingsStore(paths, _ => { });
        FontsAndColorsCatalog.SetFontFamily(settings, FontsAndColorsCatalog.GridResults,
            FontsAndColorsCatalog.DefaultMonospaceFontFamily);
        FontsAndColorsCatalog.SetFontSize(settings, FontsAndColorsCatalog.GridResults, 14);
        FontsAndColorsCatalog.SetColorOverride(settings, FontsAndColorsCatalog.GridResultsId, "Light", "PlainText",
            new SyntaxColorOverride(Foreground: "#112233", Background: "#F8F9FA", Bold: true));
        FontsAndColorsCatalog.SetColorOverride(settings, FontsAndColorsCatalog.GridResultsId, "Light", "NullCell",
            new SyntaxColorOverride(Foreground: "#665500", Background: "#FFEEAA", Bold: true));
        FontsAndColorsCatalog.SetColorOverride(settings, FontsAndColorsCatalog.GridResultsId, "Light", "Hyperlink",
            new SyntaxColorOverride(Foreground: "#0055AA", Background: "#EEF6FF", Bold: true));

        var session = new FakeQuerySession
        {
            OnExecute = receive =>
            {
                receive(new BatchEvent.Columns(0,
                [
                    new ResultColumn("Name", "nvarchar", false, 50),
                    new ResultColumn("Notes", "nvarchar", true, 50),
                    new ResultColumn("Profile", "xml", true)
                ]));
                receive(new BatchEvent.Row(0, ["Ana Souza", null, "<profile tier=\"gold\" />"]));
                receive(new BatchEvent.SetEnd(0));
                receive(new BatchEvent.RowCount(0, 1));
                return Task.CompletedTask;
            }
        };
        var window = new MainWindow(settings: settings)
        {
            RequestedThemeVariant = ThemeVariant.Light,
            ServerConnection = _ => Task.FromResult<IQuerySession>(session)
        };
        window.Show();
        try
        {
            var tab = OpenQuery(window, FindDock(window));
            Assert.IsType<QueryDocumentView>(tab.Content).Editor.Text = "SELECT Name, Notes, Profile FROM dbo.Customer;";
            await State(tab).ExecuteAsync();
            Update(window);

            var grid = Assert.Single(Pane(tab).Grids);
            ResultGridTests.Draw(grid);
            var surface = grid.Surface;

            Assert.Equal(FontsAndColorsCatalog.DefaultMonospaceFontFamily, surface.FontFamily.Name);
            Assert.Equal(FontsAndColorsCatalog.PointsToDips(14), surface.FontSize, precision: 3);
            Assert.True(surface.Layout.RowHeight > ResultGridLayout.DefaultRowHeight);
            Assert.Equal(FontWeight.Bold, surface.PlainTextFontWeight);
            Assert.Equal(FontWeight.Bold, surface.NullFontWeight);
            Assert.Equal(FontWeight.Bold, surface.LinkFontWeight);
            Assert.Equal(Color.Parse("#112233"), Assert.IsAssignableFrom<ISolidColorBrush>(surface.Foreground).Color);
            Assert.Equal(Color.Parse("#F8F9FA"), Assert.IsAssignableFrom<ISolidColorBrush>(surface.CellBackground).Color);
            Assert.Equal(Color.Parse("#665500"), Assert.IsAssignableFrom<ISolidColorBrush>(surface.NullForeground).Color);
            Assert.Equal(Color.Parse("#FFEEAA"), Assert.IsAssignableFrom<ISolidColorBrush>(surface.NullBackground).Color);
            Assert.Equal(Color.Parse("#0055AA"), Assert.IsAssignableFrom<ISolidColorBrush>(surface.LinkForeground).Color);
            Assert.Equal(Color.Parse("#EEF6FF"), Assert.IsAssignableFrom<ISolidColorBrush>(surface.LinkBackground).Color);
        }
        finally
        {
            window.Close();
            directory.Delete(recursive: true);
        }
    }

    [AvaloniaFact]
    public async Task RS001_14_ChangingGridResultsFontInOptionsUpdatesOpenAndNewlyOpenedEditors()
    {
        var directory = Directory.CreateTempSubdirectory();
        var paths = new AppPaths(directory.FullName, directory.FullName, directory.FullName, directory.FullName);
        var settings = new SettingsStore(paths, _ => { });
        var session = new FakeQuerySession { OnExecute = SelectTwoCustomers };
        var window = new MainWindow(settings: settings)
        {
            RequestedThemeVariant = ThemeVariant.Light,
            ServerConnection = _ => Task.FromResult<IQuerySession>(session)
        };
        window.Show();
        try
        {
            var dock = FindDock(window);
            var firstTab = OpenQuery(window, dock);
            Assert.IsType<QueryDocumentView>(firstTab.Content).Editor.Text = "SELECT CustomerId, Day FROM Customers;";
            await State(firstTab).ExecuteAsync();
            Update(window);

            var firstGrid = Assert.Single(Pane(firstTab).Grids);
            Assert.Equal(FontsAndColorsCatalog.PointsToDips(9), firstGrid.Surface.FontSize, precision: 3);
            Assert.Equal(ResultGridLayout.DefaultRowHeight, firstGrid.Surface.Layout.RowHeight);

            window.Commands["Options"].Execute(null);
            Update(window);
            var optionsView = Assert.IsType<OptionsDocumentView>(Assert.IsType<Document>(dock.ActiveDockable).Content);
            optionsView.SelectCategory(OptionsCatalog.EnvironmentFontsAndColorsId);
            Update(window);

            var fontsView = Assert.Single(optionsView.GetVisualDescendants().OfType<FontsAndColorsView>());
            var gridResultsIndex = FontsAndColorsCatalog.Categories
                .Select((category, index) => (category, index))
                .Single(entry => entry.category.Id == FontsAndColorsCatalog.GridResultsId).index;
            fontsView.CategoryCombo.SelectedIndex = gridResultsIndex;
            Update(window);

            Assert.Equal(9, fontsView.SizeCombo.SelectedItem);
            fontsView.SizeCombo.SelectedItem = 16;
            var monoItem = fontsView.FontCombo.ItemsSource!.Cast<object>()
                .First(item => string.Equals(item.ToString(), FontsAndColorsCatalog.DefaultMonospaceFontFamily, StringComparison.OrdinalIgnoreCase)
                    || item.GetType().GetProperty("FamilyName")?.GetValue(item)?.ToString() == FontsAndColorsCatalog.DefaultMonospaceFontFamily);
            fontsView.FontCombo.SelectedItem = monoItem;
            Update(window);

            // Already-open grid updates immediately.
            Assert.Equal(FontsAndColorsCatalog.PointsToDips(16), firstGrid.Surface.FontSize, precision: 3);
            Assert.Equal(FontsAndColorsCatalog.DefaultMonospaceFontFamily, firstGrid.Surface.FontFamily.Name);
            Assert.True(firstGrid.Surface.Layout.RowHeight > ResultGridLayout.DefaultRowHeight);

            // An editor opened after the change follows the Grid Results font setting (RS-001 #14).
            var secondTab = OpenQuery(window, dock);
            Assert.IsType<QueryDocumentView>(secondTab.Content).Editor.Text = "SELECT CustomerId, Day FROM Customers;";
            await State(secondTab).ExecuteAsync();
            Update(window);

            var secondGrid = Assert.Single(Pane(secondTab).Grids);
            Assert.Equal(FontsAndColorsCatalog.PointsToDips(16), secondGrid.Surface.FontSize, precision: 3);
            Assert.Equal(FontsAndColorsCatalog.DefaultMonospaceFontFamily, secondGrid.Surface.FontFamily.Name);

            // Resetting the category restores defaults immediately on open grids.
            fontsView.ResetCategoryButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Update(window);

            Assert.Equal(FontsAndColorsCatalog.PointsToDips(9), firstGrid.Surface.FontSize, precision: 3);
            Assert.Equal(FontsAndColorsCatalog.PointsToDips(9), secondGrid.Surface.FontSize, precision: 3);
            Assert.Equal(ResultGridLayout.DefaultRowHeight, secondGrid.Surface.Layout.RowHeight);
        }
        finally
        {
            window.Close();
            directory.Delete(recursive: true);
        }
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task RS001_GridZoom_DropDownAndCtrlWheelScalePerEditorAndPersistAcrossRuns(bool dark)
    {
        var directory = Directory.CreateTempSubdirectory();
        var paths = new AppPaths(directory.FullName, directory.FullName, directory.FullName, directory.FullName);
        var settings = new SettingsStore(paths, _ => { });
        var app = Application.Current!;
        var previousTheme = app.RequestedThemeVariant;
        app.RequestedThemeVariant = dark ? ThemeVariant.Dark : ThemeVariant.Light;
        var session = new FakeQuerySession
        {
            OnExecute = async receive =>
            {
                await SelectTwoCustomers(receive);
                receive(new BatchEvent.Columns(0, [new ResultColumn("Total", "int", false)]));
                receive(new BatchEvent.Row(0, ["2"]));
                receive(new BatchEvent.SetEnd(0));
                receive(new BatchEvent.RowCount(0, 1));
            }
        };
        var window = new MainWindow(settings: settings)
        {
            ServerConnection = _ => Task.FromResult<IQuerySession>(session)
        };
        window.Show();
        try
        {
            var dock = FindDock(window);
            var firstTab = OpenQuery(window, dock);
            var firstView = Assert.IsType<QueryDocumentView>(firstTab.Content);
            firstView.Editor.Text = "SELECT CustomerId, Day FROM Customers;\nSELECT COUNT(*) AS Total FROM Customers;";
            await State(firstTab).ExecuteAsync();
            Update(window);

            var secondTab = OpenQuery(window, dock);
            var secondView = Assert.IsType<QueryDocumentView>(secondTab.Content);
            secondView.Editor.Text = "SELECT CustomerId, Day FROM Customers;";
            await State(secondTab).ExecuteAsync();
            Update(window);

            dock.ActiveDockable = firstTab;
            Update(window);

            var firstPane = firstView.ResultsPane;
            var secondPane = secondView.ResultsPane;

            Assert.True(firstPane.GridZoomBar.IsVisible);
            Assert.Equal("100 %", firstPane.GridZoomButton.Content);
            var presets = Assert.IsType<MenuFlyout>(firstPane.GridZoomButton.Flyout).Items.OfType<MenuItem>().ToList();
            Assert.Equal(GridZoom.Presets.Select(GridZoom.FormatPercent), presets.Select(item => item.Header));

            // Selecting 150 % from the results-pane zoom drop-down scales every grid in editor 1 only.
            presets.Single(item => Equals(item.Header, "150 %")).RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            Update(window);

            Assert.Equal(150, firstPane.GridZoomPercent);
            Assert.Equal("150 %", firstPane.GridZoomButton.Content);
            Assert.Equal(100, firstView.Editor.ZoomPercent);
            Assert.Equal(100, secondPane.GridZoomPercent);
            Assert.All(firstPane.Grids, grid =>
            {
                Assert.Equal(150, grid.ZoomPercent);
                Assert.Equal(GridZoom.ScaleFontSize(GridZoom.DefaultFontSizeDip, 150), grid.Surface.FontSize, precision: 3);
                Assert.Equal(29.0, grid.Surface.Layout.RowHeight);
            });
            Assert.All(secondPane.Grids, grid =>
            {
                Assert.Equal(100, grid.ZoomPercent);
                Assert.Equal(GridZoom.DefaultFontSizeDip, grid.Surface.FontSize, precision: 3);
                Assert.Equal(ResultGridLayout.DefaultRowHeight, grid.Surface.Layout.RowHeight);
            });

            if (Environment.GetEnvironmentVariable("TSDM_CAPTURE_R14_SCREENSHOTS") is { Length: > 0 } captureDir)
            {
                Directory.CreateDirectory(captureDir);
                window.UpdateLayout();
                using var bitmap = new RenderTargetBitmap(PixelSize.FromSize(window.ClientSize, 1), new Vector(96, 96));
                bitmap.Render(window);
                bitmap.Save(Path.Combine(captureDir, $"R-14-{(dark ? "dark" : "light")}.png"),
                    new PngBitmapEncoderOptions());
            }

            // Ctrl+wheel over a grid scales all grids in the editor without scrolling.
            var secondGridSurface = firstPane.Grids[1].Surface;
            var gridPoint = secondGridSurface.TranslatePoint(new Point(20, 20), window)!.Value;
            window.MouseWheel(gridPoint, new Vector(0, 1), RawInputModifiers.Control);
            Update(window);
            Assert.Equal(160, firstPane.GridZoomPercent);
            Assert.Equal("160 %", firstPane.GridZoomButton.Content);
            Assert.All(firstPane.Grids, grid => Assert.Equal(160, grid.ZoomPercent));

            // Ctrl+wheel over the zoom box also changes the grid zoom.
            var zoomPoint = firstPane.GridZoomButton.TranslatePoint(
                new Point(firstPane.GridZoomButton.Bounds.Width / 2, firstPane.GridZoomButton.Bounds.Height / 2), window)!.Value;
            window.MouseWheel(zoomPoint, new Vector(0, -1), RawInputModifiers.Control);
            Update(window);
            Assert.Equal(150, firstPane.GridZoomPercent);
            Assert.Equal("150 %", firstPane.GridZoomButton.Content);

            // Re-executing preserves the editor's grid zoom for the newly created grids.
            await State(firstTab).ExecuteAsync();
            Update(window);
            Assert.Equal(150, firstPane.GridZoomPercent);
            Assert.All(firstPane.Grids, grid =>
            {
                Assert.Equal(150, grid.ZoomPercent);
                Assert.Equal(GridZoom.ScaleFontSize(GridZoom.DefaultFontSizeDip, 150), grid.Surface.FontSize, precision: 3);
            });

            // Switching to Messages hides the grid zoom bar; switching back restores it.
            firstPane.Tabs.SelectedItem = firstPane.MessagesTab;
            Update(window);
            Assert.False(firstPane.GridZoomBar.IsVisible);

            firstPane.Tabs.SelectedItem = firstPane.ResultsTab;
            Update(window);
            Assert.True(firstPane.GridZoomBar.IsVisible);

            // Results to Text hides the grid zoom bar.
            State(firstTab).Destination = ResultDestination.Text;
            await State(firstTab).ExecuteAsync();
            Update(window);
            Assert.False(firstPane.GridZoomBar.IsVisible);
        }
        finally
        {
            window.Close();
            app.RequestedThemeVariant = previousTheme;
            directory.Delete(recursive: true);
        }
    }

    [AvaloniaFact]
    public async Task RS003_6_TurningOffIncludeColumnHeadersRemovesHeaderAndUnderlineInActiveEditorOnly()
    {
        var emptyMode = false;
        var firstSession = new FakeQuerySession
        {
            Spid = 71,
            OnExecute = receive =>
            {
                receive(new BatchEvent.Columns(0,
                [
                    new ResultColumn("CustomerId", "int", false, ColumnSize: 4),
                    new ResultColumn("Name", "varchar", true, ColumnSize: 8)
                ]));
                if (!emptyMode)
                {
                    receive(new BatchEvent.Row(0, ["1", "Alice"]));
                    receive(new BatchEvent.Row(0, ["2", null]));
                    receive(new BatchEvent.SetEnd(0));
                    receive(new BatchEvent.RowCount(0, 2));
                }
                else
                {
                    receive(new BatchEvent.SetEnd(0));
                    receive(new BatchEvent.RowCount(0, 0));
                }
                return Task.CompletedTask;
            }
        };
        var secondSession = new FakeQuerySession
        {
            Spid = 72,
            OnExecute = firstSession.OnExecute
        };
        firstSession.Sibling = secondSession;
        var window = new MainWindow { ServerConnection = _ => Task.FromResult<IQuerySession>(firstSession) };
        window.Show();
        try
        {
            var dock = FindDock(window);
            var editor1 = OpenQuery(window, dock);
            var editor2 = OpenQuery(window, dock);

            Assert.IsType<QueryDocumentView>(editor1.Content).Editor.Text = "SELECT CustomerId, Name FROM Customers;";
            Assert.IsType<QueryDocumentView>(editor2.Content).Editor.Text = "SELECT CustomerId, Name FROM Customers;";
            State(editor1).Destination = ResultDestination.Text;
            State(editor2).Destination = ResultDestination.Text;

            dock.ActiveDockable = editor1;
            Update(window);

            // Turn off "Include column headers in the result set" via Query Options for editor1 only.
            window.Commands["QueryOptions"].Execute(null);
            await WaitUntilAsync(window, () => window.OwnedWindows.Any(child => child is QueryOptionsDialog));
            var dialog = Assert.IsType<QueryOptionsDialog>(Assert.Single(window.OwnedWindows, child => child is QueryOptionsDialog));
            SelectQueryOptionsNode(dialog, "QueryOptionsResultsTextNode");
            Update(window);
            Find<CheckBox>(dialog, "TextIncludeHeaders").IsChecked = false;
            Click(Find<Button>(dialog, "OkButton"));
            await WaitUntilAsync(window, () => window.OwnedWindows.Count == 0);

            await State(editor1).ExecuteAsync();
            Update(window);
            var editor1Text = Pane(editor1).TextView.Text;
            Assert.StartsWith("""
                1           Alice
                2           NULL

                (2 rows affected)
                """.ReplaceLineEndings("\n"), editor1Text, StringComparison.Ordinal);
            Assert.DoesNotContain("CustomerId", editor1Text, StringComparison.Ordinal);
            Assert.DoesNotContain("-----------", editor1Text, StringComparison.Ordinal);

            // Empty result set with headers off produces no leading blank line before the row count.
            emptyMode = true;
            await State(editor1).ExecuteAsync();
            Update(window);
            Assert.StartsWith("(0 rows affected)\n", Pane(editor1).TextView.Text, StringComparison.Ordinal);

            // editor2 keeps default headers and dashed underline.
            emptyMode = false;
            dock.ActiveDockable = editor2;
            Update(window);
            await State(editor2).ExecuteAsync();
            Update(window);
            Assert.StartsWith("""
                CustomerId  Name
                ----------- --------
                1           Alice
                2           NULL

                (2 rows affected)
                """.ReplaceLineEndings("\n"), Pane(editor2).TextView.Text, StringComparison.Ordinal);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task RS003_7_CommaDelimitedAndTextFormattingOptionsRenderPerActiveEditorAndFile(bool dark)
    {
        var app = Assert.IsType<DesktopApp>(Application.Current);
        var previousTheme = app.RequestedThemeVariant;
        app.RequestedThemeVariant = dark ? ThemeVariant.Dark : ThemeVariant.Light;
        var session = new FakeQuerySession
        {
            OnExecute = receive =>
            {
                receive(new BatchEvent.Columns(0,
                [
                    new ResultColumn("a", "int", false, ColumnSize: 4),
                    new ResultColumn("b", "varchar", true, ColumnSize: 12),
                    new ResultColumn("c", "decimal", false, NumericPrecision: 6, NumericScale: 2)
                ]));
                receive(new BatchEvent.Row(0, ["1", "Alice", "12.50"]));
                receive(new BatchEvent.Row(0, ["2", null, "0.00"]));
                receive(new BatchEvent.SetEnd(0));
                receive(new BatchEvent.RowCount(0, 2));
                return Task.CompletedTask;
            }
        };
        var window = new MainWindow { ServerConnection = _ => Task.FromResult<IQuerySession>(session) };
        window.Show();
        var directory = Directory.CreateTempSubdirectory();
        try
        {
            var dock = FindDock(window);
            var tab = OpenQuery(window, dock);
            var view = Assert.IsType<QueryDocumentView>(tab.Content);
            view.Editor.Text = "SELECT a, b, c FROM Sample;";
            var query = State(tab);
            query.Destination = ResultDestination.Text;

            // Choose "Comma delimited" through Query Options ▸ Results ▸ Text.
            window.Commands["QueryOptions"].Execute(null);
            await WaitUntilAsync(window, () => window.OwnedWindows.Any(child => child is QueryOptionsDialog));
            var dialog = Assert.IsType<QueryOptionsDialog>(Assert.Single(window.OwnedWindows, child => child is QueryOptionsDialog));
            SelectQueryOptionsNode(dialog, "QueryOptionsResultsTextNode");
            Update(window);
            Find<ComboBox>(dialog, "TextOutputFormat").SelectedIndex = 1; // Comma delimited
            Click(Find<Button>(dialog, "OkButton"));
            await WaitUntilAsync(window, () => window.OwnedWindows.Count == 0);

            await query.ExecuteAsync();
            Update(window);

            var commaText = Pane(tab).TextView.Text;
            Assert.StartsWith("""
                a,b,c
                1,Alice,12.50
                2,NULL,0.00

                (2 rows affected)
                """.ReplaceLineEndings("\n"), commaText, StringComparison.Ordinal);
            Assert.DoesNotContain("---", commaText, StringComparison.Ordinal);

            if (Environment.GetEnvironmentVariable("TSDM_CAPTURE_R12_SCREENSHOTS") is { Length: > 0 } captureDir)
            {
                Directory.CreateDirectory(captureDir);
                await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background);
                window.UpdateLayout();
                using var bitmap = new RenderTargetBitmap(PixelSize.FromSize(window.ClientSize, 1), new Vector(96, 96));
                bitmap.Render(window);
                bitmap.Save(Path.Combine(captureDir, $"R-12-{(dark ? "dark" : "light")}.png"),
                    new PngBitmapEncoderOptions());
            }

            // Tab delimited
            await query.ApplyQueryOptionsAsync(query.QueryOptions with
            {
                Text = query.QueryOptions.Text with { OutputFormat = QueryTextOutputFormat.TabDelimited }
            });
            await query.ExecuteAsync();
            Update(window);
            Assert.StartsWith("a\tb\tc\n1\tAlice\t12.50\n2\tNULL\t0.00\n\n(2 rows affected)",
                Pane(tab).TextView.Text, StringComparison.Ordinal);

            // Space delimited
            await query.ApplyQueryOptionsAsync(query.QueryOptions with
            {
                Text = query.QueryOptions.Text with { OutputFormat = QueryTextOutputFormat.SpaceDelimited }
            });
            await query.ExecuteAsync();
            Update(window);
            Assert.StartsWith("a b c\n1 Alice 12.50\n2 NULL 0.00\n\n(2 rows affected)",
                Pane(tab).TextView.Text, StringComparison.Ordinal);

            // Custom delimiter without headers
            await query.ApplyQueryOptionsAsync(query.QueryOptions with
            {
                Text = query.QueryOptions.Text with
                {
                    OutputFormat = QueryTextOutputFormat.CustomDelimiter,
                    CustomDelimiter = "|",
                    IncludeHeaders = false
                }
            });
            await query.ExecuteAsync();
            Update(window);
            Assert.StartsWith("1|Alice|12.50\n2|NULL|0.00\n\n(2 rows affected)",
                Pane(tab).TextView.Text, StringComparison.Ordinal);

            // Results to File uses the same active editor text-result settings.
            var reportPath = Path.Combine(directory.FullName, "delimited.rpt");
            File.WriteAllText(reportPath, string.Empty);
            query.PickFile = async _ =>
                Assert.IsAssignableFrom<IStorageFile>(await window.StorageProvider.TryGetFileFromPathAsync(reportPath));
            query.Destination = ResultDestination.File;
            var fileRun = query.ExecuteAsync();
            ChooseResultsFile(await WaitForResultsFileDialogAsync(window));
            await fileRun;
            Update(window);
            var expectedNewLine = ResultsFileOptions.Default.NewLine;
            Assert.StartsWith(
                $"1|Alice|12.50{expectedNewLine}2|NULL|0.00{expectedNewLine}{expectedNewLine}(2 rows affected)",
                File.ReadAllText(reportPath, Encoding.UTF8), StringComparison.Ordinal);

            // Column aligned with Right align numeric values on
            query.Destination = ResultDestination.Text;
            await query.ApplyQueryOptionsAsync(query.QueryOptions with
            {
                Text = query.QueryOptions.Text with
                {
                    OutputFormat = QueryTextOutputFormat.ColumnAligned,
                    IncludeHeaders = true,
                    RightAlignNumeric = true
                }
            });
            await query.ExecuteAsync();
            Update(window);
            Assert.StartsWith("""
                a           b            c
                ----------- ------------ --------
                          1 Alice           12.50
                          2 NULL             0.00

                (2 rows affected)
                """.ReplaceLineEndings("\n"), Pane(tab).TextView.Text, StringComparison.Ordinal);
        }
        finally
        {
            window.Close();
            app.RequestedThemeVariant = previousTheme;
            directory.Delete(recursive: true);
        }
    }

    [AvaloniaFact]
    public async Task RS003_ToolsOptionsTextFormattingDefaultsApplyToNewEditorsOnly()
    {
        using var paths = new TemporaryMessageSettings();
        var firstSession = new FakeQuerySession
        {
            Spid = 73,
            OnExecute = receive =>
            {
                receive(new BatchEvent.Columns(0,
                [
                    new ResultColumn("a", "int", false, ColumnSize: 4),
                    new ResultColumn("b", "varchar", true, ColumnSize: 6)
                ]));
                receive(new BatchEvent.Row(0, ["1", "ok"]));
                receive(new BatchEvent.SetEnd(0));
                receive(new BatchEvent.RowCount(0, 1));
                return Task.CompletedTask;
            }
        };
        var secondSession = new FakeQuerySession
        {
            Spid = 74,
            OnExecute = firstSession.OnExecute
        };
        firstSession.Sibling = secondSession;
        var window = new MainWindow(settings: paths.Store)
        {
            ServerConnection = _ => Task.FromResult<IQuerySession>(firstSession)
        };
        window.Show();
        try
        {
            var dock = FindDock(window);
            var openedBefore = OpenQuery(window, dock);

            paths.Store.Set(SettingsStore.QueryResultsTextOutputFormat, QueryTextOutputFormat.CommaDelimited);
            paths.Store.Set(SettingsStore.QueryResultsTextIncludeHeaders, false);

            var openedAfter = OpenQuery(window, dock);

            Assert.IsType<QueryDocumentView>(openedBefore.Content).Editor.Text = "SELECT 1 AS a, 'ok' AS b;";
            Assert.IsType<QueryDocumentView>(openedAfter.Content).Editor.Text = "SELECT 1 AS a, 'ok' AS b;";
            State(openedBefore).Destination = ResultDestination.Text;
            State(openedAfter).Destination = ResultDestination.Text;

            await State(openedBefore).ExecuteAsync();
            await State(openedAfter).ExecuteAsync();
            Update(window);

            Assert.StartsWith("a           b\n----------- ------\n1           ok\n",
                Pane(openedBefore).TextView.Text, StringComparison.Ordinal);
            Assert.StartsWith("1,ok\n\n(1 row affected)",
                Pane(openedAfter).TextView.Text, StringComparison.Ordinal);
        }
        finally
        {
            window.Close();
        }
    }
}
