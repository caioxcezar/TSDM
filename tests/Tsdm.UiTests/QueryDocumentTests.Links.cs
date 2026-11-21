using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Platform.Storage;
using Avalonia.VisualTree;
using Dock.Model.Avalonia.Controls;
using Tsdm.App;
using Tsdm.Core;
using Tsdm.Data;
using Xunit;

namespace Tsdm.UiTests;

/// <summary>R-09: XML/JSON cell links opening in a viewer tab (RS-001 §5, §11).</summary>
public partial class QueryDocumentTests
{
    private const string ProfileXml = "<profile><tier>gold</tier><tags><tag>a</tag></tags></profile>";

    private static Task SelectProfiles(Action<BatchEvent> receive)
    {
        receive(new BatchEvent.Columns(0, [new("CustomerId", "int", false), new("Profile", "xml", true),
            new("Settings", "nvarchar", true)]));
        receive(new BatchEvent.Row(0, ["1", ProfileXml, "{\"theme\":\"dark\",\"zoom\":[1,2]}"]));
        receive(new BatchEvent.SetEnd(0));
        receive(new BatchEvent.RowCount(0, 1));
        return Task.CompletedTask;
    }

    private static async Task<(MainWindow Window, Document Query, ResultGrid Grid)> RunProfiles(SettingsStore? settings = null)
    {
        var window = new MainWindow(settings: settings)
        {
            ServerConnection = _ => Task.FromResult<IQuerySession>(new FakeQuerySession { OnExecute = SelectProfiles })
        };
        window.Show();
        var tab = OpenSelect(window);
        await State(tab).ExecuteAsync();
        Update(window);
        var grid = Assert.Single(Pane(tab).Grids);
        ResultGridTests.Draw(grid);
        return (window, tab, grid);
    }

    private static void ClickCell(MainWindow window, ResultGrid grid, int row, int column)
    {
        var layout = grid.Surface.Layout;
        var local = new Point(layout.RowHeaderWidth + layout.ColumnLeft(column) + 10, 19 * (row + 1) + 5);
        var point = grid.Surface.TranslatePoint(local, window)!.Value;
        window.MouseDown(point, MouseButton.Left);
        window.MouseUp(point, MouseButton.Left);
        Update(window);
    }

    [AvaloniaFact]
    public async Task RS001_10_XmlValue_IsShownAsLinkAndOpensInNewTabWhenClicked()
    {
        var (window, query, grid) = await RunProfiles();
        try
        {
            var dock = FindDock(window);
            Assert.True(grid.Surface.LastFrameTexts.Single(text => text.Cell == new GridCell(0, 1)).IsLink);

            ClickCell(window, grid, 0, 1);

            var viewerTab = Assert.IsType<Document>(dock.ActiveDockable);
            Assert.NotSame(query, viewerTab);
            Assert.Contains(query, dock.VisibleDockables!);
            Assert.Equal("Profile1.xml", viewerTab.Title);
            var viewer = Assert.IsType<ValueViewer>(viewerTab.Content);
            Assert.Equal(CellLinkKind.Xml, viewer.Kind);
            Assert.True(viewer.IsReadOnly);
            Assert.Equal("<profile>\n  <tier>gold</tier>\n  <tags>\n    <tag>a</tag>\n  </tags>\n</profile>", viewer.Text);
            Assert.Equal(2, viewer.Folds.Count);
            Assert.Equal("XML viewer", Avalonia.Automation.AutomationProperties.GetName(viewer));
            Assert.Equal("Profile1.xml - TSDM", window.Title);

            // Read-only: typing changes nothing.
            viewer.TextArea.Focus();
            window.KeyTextInput("x");
            Update(window);
            Assert.StartsWith("<profile>", viewer.Text, StringComparison.Ordinal);
            Assert.False(viewerTab.IsModified);

            // Each click opens another tab with the next number.
            dock.ActiveDockable = query;
            Update(window);
            ClickCell(window, grid, 0, 1);
            Assert.Equal("Profile2.xml", Assert.IsType<Document>(dock.ActiveDockable).Title);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task RS001_JsonTextValue_OpensIndentedInJsonTab()
    {
        var (window, _, grid) = await RunProfiles();
        try
        {
            ClickCell(window, grid, 0, 2);
            var tab = Assert.IsType<Document>(FindDock(window).ActiveDockable);
            Assert.Equal("Settings1.json", tab.Title);
            var viewer = Assert.IsType<ValueViewer>(tab.Content);
            Assert.Equal("{\n  \"theme\": \"dark\",\n  \"zoom\": [\n    1,\n    2\n  ]\n}", viewer.Text);
            Assert.Equal("JSON viewer", Avalonia.Automation.AutomationProperties.GetName(viewer));
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task RS001_DisplayJsonAsHyperlinkOff_LeavesJsonTextPlain()
    {
        var directory = Directory.CreateTempSubdirectory();
        try
        {
            var settings = new SettingsStore(new AppPaths(directory.FullName, directory.FullName, directory.FullName,
                directory.FullName), _ => { });
            settings.Set(SettingsStore.DisplayJsonAsHyperlink, false);
            var (window, _, grid) = await RunProfiles(settings);
            try
            {
                var dock = FindDock(window);
                var before = dock.VisibleDockables!.Count;
                Assert.False(grid.Surface.LastFrameTexts.Single(text => text.Cell == new GridCell(0, 2)).IsLink);
                Assert.True(grid.Surface.LastFrameTexts.Single(text => text.Cell == new GridCell(0, 1)).IsLink);
                ClickCell(window, grid, 0, 2);
                Assert.Equal(before, dock.VisibleDockables!.Count);
            }
            finally { window.Close(); }
        }
        finally { directory.Delete(recursive: true); }
    }

    [AvaloniaFact]
    public async Task RS001_ValueViewer_SaveWritesValueAndShowsFileName()
    {
        var (window, _, grid) = await RunProfiles();
        var directory = Directory.CreateTempSubdirectory();
        try
        {
            ClickCell(window, grid, 0, 1);
            var tab = Assert.IsType<Document>(FindDock(window).ActiveDockable);
            var viewer = Assert.IsType<ValueViewer>(tab.Content);
            var path = Path.Combine(directory.FullName, "profile.xml");
            File.WriteAllText(path, new string('-', 500));
            FilePickerSaveOptions? asked = null;
            viewer.PickFile = async options =>
            {
                asked = options;
                return Assert.IsAssignableFrom<IStorageFile>(await window.StorageProvider.TryGetFileFromPathAsync(path));
            };
            Assert.True(window.Commands["SaveDocument"].CanExecute(null));
            Assert.True(await viewer.SaveAsync());
            Update(window);

            Assert.Equal("Profile1.xml", asked?.SuggestedFileName);
            Assert.Equal("*.xml", asked?.FileTypeChoices?[0].Patterns?[0]);
            Assert.Equal([0xEF, 0xBB, 0xBF, .. System.Text.Encoding.UTF8.GetBytes(viewer.Text)], File.ReadAllBytes(path));
            Assert.Equal("profile.xml", tab.Title);
            Assert.True(viewer.IsReadOnly);
        }
        finally
        {
            window.Close();
            directory.Delete(recursive: true);
        }
    }
}
