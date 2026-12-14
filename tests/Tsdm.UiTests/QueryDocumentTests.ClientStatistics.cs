using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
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
    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task QE006_9_ClientStatisticsShowsOneColumnPerRunAndAverage(bool dark)
    {
        using var paths = new TemporaryMessageSettings();
        var app = Assert.IsType<DesktopApp>(Application.Current);
        var original = app.SelectedTheme;
        app.SelectTheme(dark ? ThemeVariant.Dark : ThemeVariant.Light);
        int measured = 0;
        var session = new FakeQuerySession
        {
            OnExecute = SelectTwoCustomers,
            CaptureStatistics = () =>
            {
                measured++;
                return new ClientStatistics
                {
                    IduStatements = 1,
                    IduRows = measured * 3,
                    SelectStatements = 2,
                    SelectRows = 4,
                    Transactions = 2,
                    RoundTrips = 2,
                    PacketsSent = 2,
                    PacketsReceived = 7 - measured,
                    BytesSent = 254,
                    BytesReceived = 986 - (measured * 80),
                    ExecutionMilliseconds = 26 - (measured * 2),
                    ServerWaitMilliseconds = 18 - measured
                };
            }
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
            var include = FindQueryAction(window, "ClientStatistics");
            var reset = FindQueryAction(window, "ResetClientStatistics");
            var toolbar = Assert.Single(window.GetVisualDescendants().OfType<ToggleButton>(),
                button => button.Name == "ClientStatistics");
            Assert.True(reset.Command!.CanExecute(reset.CommandParameter));
            Invoke(reset);
            Assert.False(pane.ClientStatisticsTab.IsVisible);
            await document.ExecuteAsync();
            Update(window);
            Assert.False(pane.ClientStatisticsTab.IsVisible);
            Assert.True(reset.Command.CanExecute(reset.CommandParameter));

            Assert.True(view.Editor.TextArea.Focus());
            Press(window, Key.S, RawInputModifiers.Shift | RawInputModifiers.Alt, PhysicalKey.S, "s");
            Assert.True(include.IsChecked);
            Assert.True(toolbar.IsChecked);
            var contextToggle = Assert.Single(view.Editor.ContextMenu!.Items.OfType<MenuItem>(),
                item => item.Name == "ClientStatistics");
            Assert.True(contextToggle.IsChecked);

            await document.ExecuteAsync();
            Update(window);
            await document.ExecuteAsync();
            Update(window);
            Assert.Equal(2, measured);
            Assert.Equal([pane.ResultsTab, pane.MessagesTab, pane.ClientStatisticsTab],
                pane.Tabs.Items.OfType<TabItem>().Where(item => item.IsVisible));
            Assert.Same(pane.ResultsTab, pane.Tabs.SelectedItem);
            Assert.Equal("Client Statistics", AutomationProperties.GetName(pane.ClientStatisticsTab));

            var statistics = Assert.IsType<ClientStatisticsView>(pane.ClientStatisticsTab.Content);
            var table = Assert.IsType<Grid>(statistics.Content);
            Assert.Equal(["", "Trial 2", "Trial 1", "Average"], Row(table, 0));
            Assert.Equal(["Query Profile Statistics"], Row(table, 1));
            Assert.Equal(["Rows affected by INSERT, DELETE, or UPDATE statements", "6 ↑", "3", "4.5"], Row(table, 3));
            Assert.Equal(["Network Statistics"], Row(table, 7));
            Assert.Equal(["TDS packets received from server", "5 ↓", "6", "5.5"], Row(table, 10));
            Assert.Equal(["Time Statistics"], Row(table, 13));
            Assert.Equal(["Client processing time", "6 ms ↓", "7 ms", "6.5 ms"], Row(table, 14));

            Assert.True(pane.SelectAdjacentTab(-1));
            Assert.Same(pane.ClientStatisticsTab, pane.Tabs.SelectedItem);
            view.RowDefinitions[Grid.GetRow(pane)].Height = new GridLength(460);
            Update(window);

            if (Environment.GetEnvironmentVariable("TSDM_CAPTURE_Q37_SCREENSHOTS") is { Length: > 0 } directory)
            {
                Directory.CreateDirectory(directory);
                using var bitmap = new RenderTargetBitmap(PixelSize.FromSize(window.ClientSize, 1), new Vector(96, 96));
                bitmap.Render(window);
                bitmap.Save(Path.Combine(directory, dark ? "Q-37-dark.png" : "Q-37-light.png"),
                    new PngBitmapEncoderOptions());
            }

            Invoke(include);
            await document.ExecuteAsync();
            Update(window);
            Assert.Equal(2, measured);
            Assert.Same(table, statistics.Content);

            pane.Tabs.SelectedItem = pane.ClientStatisticsTab;
            Invoke(reset);
            Assert.False(pane.ClientStatisticsTab.IsVisible);
            Assert.Same(pane.ResultsTab, pane.Tabs.SelectedItem);
            Assert.True(reset.Command.CanExecute(reset.CommandParameter));
            Invoke(include);
            await document.ExecuteAsync();
            Update(window);
            Assert.Equal(["", "Trial 1", "Average"], Row(Assert.IsType<Grid>(statistics.Content), 0));
        }
        finally
        {
            window.Close();
            app.SelectTheme(original);
        }
    }

    [AvaloniaFact]
    public async Task QE006_ClientStatisticsDefaultAppliesPerEditorAndParseDoesNotAddATrial()
    {
        using var paths = new TemporaryMessageSettings();
        paths.Store.Set(SettingsStore.QueryIncludeClientStatistics, true);
        var session = new FakeQuerySession
        {
            CaptureStatistics = () => new ClientStatistics { SelectStatements = 1 },
            RunParse = (_, _, _, _) => Task.FromResult(new BatchResult(BatchOutcome.Succeeded, true))
        };
        var window = new MainWindow(settings: paths.Store)
        {
            ServerConnection = _ => Task.FromResult<IQuerySession>(session)
        };
        window.Show();
        try
        {
            var first = OpenSelect(window);
            Assert.True(FindQueryAction(window, "ClientStatistics").IsChecked);
            await State(first).ExecuteAsync();
            Update(window);
            var parse = FindQueryAction(window, "ParseQuery");
            Invoke(parse);
            Update(window);
            var content = Assert.IsType<ClientStatisticsView>(Pane(first).ClientStatisticsTab.Content);
            Assert.Equal(["", "Trial 1", "Average"], Row(Assert.IsType<Grid>(content.Content), 0));

            var second = OpenSelect(window);
            Assert.True(FindQueryAction(window, "ClientStatistics").IsChecked);
            Assert.False(Pane(second).ClientStatisticsTab.IsVisible);
            Invoke(FindQueryAction(window, "ClientStatistics"));
            Assert.False(State(second).IsToggled("ClientStatistics"));
            Assert.True(State(first).IsToggled("ClientStatistics"));
        }
        finally { window.Close(); }
    }

    private static MenuItem FindQueryAction(MainWindow window, string command)
    {
        var menu = Assert.Single(window.GetVisualDescendants().OfType<Menu>());
        var query = Assert.Single(menu.Items.OfType<MenuItem>(), item => item.Name == "QueryMenu");
        return Assert.Single(query.Items.OfType<MenuItem>(), item => item.Name == command);
    }

    private static string[] Row(Grid table, int row) => table.Children.OfType<Border>()
        .Where(cell => Grid.GetRow(cell) == row)
        .Select(cell => Assert.IsType<TextBlock>(cell.Child).Text!)
        .ToArray();
}
