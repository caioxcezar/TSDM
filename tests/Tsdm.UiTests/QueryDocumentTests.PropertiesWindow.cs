using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Media.Imaging;
using Avalonia.Styling;
using Avalonia.VisualTree;
using Dock.Avalonia.Controls;
using Dock.Model.Avalonia.Controls;
using Dock.Model.Core;
using Tsdm.App;
using Tsdm.Core;
using Tsdm.Data;
using Xunit;

namespace Tsdm.UiTests;

public partial class QueryDocumentTests
{
    [AvaloniaFact]
    public void SH008_F4OpensPropertiesWindowDockedRight()
    {
        var window = new MainWindow { Width = 1280, Height = 720 };
        window.Show();
        try
        {
            Assert.Empty(window.GetVisualDescendants().OfType<PropertyGrid>());

            window.KeyPress(Key.F4, RawInputModifiers.None, PhysicalKey.F4, null);
            window.KeyRelease(Key.F4, RawInputModifiers.None, PhysicalKey.F4, null);
            Update(window);

            var grid = Assert.Single(window.GetVisualDescendants().OfType<PropertyGrid>());
            Assert.True(grid.IsEffectivelyVisible);
            var host = Assert.Single(window.GetVisualDescendants().OfType<DockControl>());
            var tool = Assert.IsType<Tool>(host.Factory!.FindDockable(host.Layout!, d => d.Id == ShellDockFactory.PropertiesId));
            Assert.Equal("Properties", tool.Title);
            Assert.Equal(Alignment.Right, Assert.IsType<ToolDock>(tool.Owner).Alignment);

            var documents = FindDock(window);
            var documentsControl = window.GetVisualDescendants().OfType<Control>()
                .First(control => ReferenceEquals(control.DataContext, documents));
            var gridLeft = grid.TranslatePoint(new Point(0, 0), window)!.Value.X;
            var documentsRight = documentsControl.TranslatePoint(new Point(documentsControl.Bounds.Width, 0), window)!.Value.X;
            Assert.True(gridLeft >= documentsRight - 1, $"grid at {gridLeft}, documents end at {documentsRight}");
            Assert.InRange(grid.Bounds.Width, 200, 400);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void SH008_ConnectedQueryShowsServerLoginSpidAndServerVersion()
    {
        var session = new FakeQuerySession { EngineVersion = "16.0.4175.1", EngineProductLevel = "RTM", IsEncrypted = true };
        var window = new MainWindow { ServerConnection = _ => Task.FromResult<IQuerySession>(session) };
        window.Show();
        try
        {
            OpenQuery(window, FindDock(window));
            var grid = ShowProperties(window);

            var values = Values(grid);
            Assert.Equal(QueryConnectionProperties.Rows.Select(row => row.Id), grid.Properties.Select(row => row.Id));
            Assert.Equal("srv01", values["ServerName"]);
            Assert.Equal("sa", values["LoginName"]);
            Assert.Equal("57", values["Spid"]);
            Assert.Equal("16.0.4175.1", values["ServerVersion"]);
            Assert.Equal("Open", values["State"]);
            Assert.Equal("Encrypted", values["ConnectionEncryption"]);

            var list = grid.GetVisualDescendants().OfType<ListBox>().Single();
            Assert.Equal(["Aggregate Status", "Connection", "Connection Details"],
                list.Items.OfType<PropertyCategory>().Select(category => category.Label));
        }
        finally { window.Close(); }
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task SH008_AfterFourRowQueryRowsReturnedIsFourAndElapsedTimeIsSet(bool dark)
    {
        var session = new FakeQuerySession
        {
            EngineVersion = "16.0.4175.1",
            EngineProductLevel = "RTM",
            IsEncrypted = true,
            TdsProtocolVersion = 0x74000004,
            OnExecute = receive =>
            {
                PostStatusRows(receive, 0, 4);
                return Task.CompletedTask;
            }
        };
        var app = Assert.IsType<DesktopApp>(Application.Current);
        var originalTheme = app.RequestedThemeVariant;
        app.RequestedThemeVariant = dark ? ThemeVariant.Dark : ThemeVariant.Light;
        var window = new MainWindow
        {
            Width = 1280,
            Height = 720,
            ServerConnection = _ => Task.FromResult<IQuerySession>(session)
        };
        window.Show();
        try
        {
            var tab = OpenSelect(window);
            var grid = ShowProperties(window);
            Assert.Equal("0", Values(grid)["RowsReturned"]);
            Assert.Equal(string.Empty, Values(grid)["ElapsedTime"]);

            await State(tab).ExecuteAsync();
            Update(window);

            var values = Values(grid);
            Assert.Equal("4", values["RowsReturned"]);
            Assert.False(string.IsNullOrEmpty(values["ElapsedTime"]));
            Assert.False(string.IsNullOrEmpty(values["StartTime"]));
            Assert.False(string.IsNullOrEmpty(values["FinishTime"]));
            var list = grid.GetVisualDescendants().OfType<ListBox>().Single();
            Assert.Contains(list.Items.OfType<PropertyGridEntry>(), row => row.Id == "RowsReturned" && row.Value == "4");

            if (Environment.GetEnvironmentVariable("TSDM_S25_CAPTURE_DIR") is { Length: > 0 } directory)
            {
                list.SelectedItem = list.Items.OfType<PropertyGridEntry>().First(row => row.Id == "RowsReturned");
                Update(window);
                using var bitmap = new RenderTargetBitmap(PixelSize.FromSize(window.ClientSize, 1), new Vector(96, 96));
                bitmap.Render(window);
                bitmap.Save(Path.Combine(directory, $"S-25-{(dark ? "dark" : "light")}.png"), new PngBitmapEncoderOptions());
            }
        }
        finally
        {
            window.Close();
            app.RequestedThemeVariant = originalTheme;
        }
    }

    [AvaloniaFact]
    public void SH008_ActivatingDocumentWithoutPropertiesShowsEmptyGrid()
    {
        var session = new FakeQuerySession { EngineVersion = "16.0.4175.1" };
        var window = new MainWindow { ServerConnection = _ => Task.FromResult<IQuerySession>(session) };
        window.Show();
        try
        {
            var dock = FindDock(window);
            var query = OpenQuery(window, dock);
            var grid = ShowProperties(window);
            Assert.NotEmpty(grid.Properties);

            window.Commands["Options"].Execute(null);
            Update(window);
            Assert.NotSame(query, dock.ActiveDockable);
            Assert.Empty(grid.Properties);
            Assert.Empty(grid.GetVisualDescendants().OfType<ListBox>().Single().Items);

            dock.ActiveDockable = query;
            Update(window);
            Assert.Equal("srv01", Values(grid)["ServerName"]);
        }
        finally { window.Close(); }
    }

    private static PropertyGrid ShowProperties(MainWindow window)
    {
        window.Commands["PropertiesWindow"].Execute(null);
        Update(window);
        return Assert.Single(window.GetVisualDescendants().OfType<PropertyGrid>());
    }

    private static Dictionary<string, string> Values(PropertyGrid grid) =>
        grid.Properties.ToDictionary(row => row.Id, row => row.Value);
}
