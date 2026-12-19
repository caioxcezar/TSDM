using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Media.Imaging;
using Avalonia.Styling;
using Tsdm.App;
using Tsdm.Core;
using Tsdm.Data;
using Xunit;

namespace Tsdm.UiTests;

public partial class QueryDocumentTests
{
    [AvaloniaFact]
    public async Task P65_MultiserverPageShowsMiscPropertyGridWithDefaultsAndNoReset()
    {
        var window = new MainWindow
        {
            ServerConnection = _ => Task.FromResult<IQuerySession>(new FakeQuerySession())
        };
        window.Show();
        try
        {
            var dock = FindDock(window);
            OpenQuery(window, dock);
            var dialog = await OpenQueryOptionsDialogAsync(window);

            Assert.True(Find<Button>(dialog, "ResetToDefault").IsVisible);
            SelectQueryOptionsNode(dialog, "QueryOptionsResultsMultiserverNode");
            Update(window);

            Assert.Equal(QueryOptionsDialog.PageIdResultsMultiserver, dialog.ActivePageId);
            Assert.True(dialog.MultiserverGrid.IsVisible);
            Assert.False(Find<Button>(dialog, "ResetToDefault").IsVisible);

            var properties = dialog.MultiserverGrid.Properties;
            Assert.Equal(["InsertLoginNameColumn", "InsertServerNameColumn", "MergeResults"],
                properties.Select(property => property.Label));
            Assert.All(properties, property =>
            {
                Assert.Equal("Misc", property.Category.Label);
                Assert.Equal(PropertyEditorKind.Boolean, property.Editor);
            });
            Assert.Equal(["False", "True", "True"], properties.Select(property => property.Value));

            SelectQueryOptionsNode(dialog, "QueryOptionsResultsGridNode");
            Update(window);
            Assert.True(Find<Button>(dialog, "ResetToDefault").IsVisible);
            Assert.False(dialog.MultiserverGrid.IsVisible);
            Assert.Equal(QueryOptionsDialog.PageIdResultsGrid, dialog.ActivePageId);

            Click(Find<Button>(dialog, "CancelButton"));
            Update(window);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task P65_OkAppliesMultiserverChoicesToActiveEditorOnlyAndCancelDiscards()
    {
        var window = new MainWindow
        {
            ServerConnection = _ => Task.FromResult<IQuerySession>(new FakeQuerySession())
        };
        window.Show();
        try
        {
            var dock = FindDock(window);
            var first = OpenQuery(window, dock);
            var second = OpenQuery(window, dock);

            dock.ActiveDockable = first;
            Update(window);
            var dialog = await OpenQueryOptionsDialogAsync(window);
            SelectQueryOptionsNode(dialog, "QueryOptionsResultsMultiserverNode");
            Update(window);
            SetMultiserverProperty(dialog, "InsertLoginNameColumn", "True");
            SetMultiserverProperty(dialog, "MergeResults", "False");
            Click(Find<Button>(dialog, "OkButton"));
            await WaitUntilAsync(window, () => !window.OwnedWindows.Any(child => child is QueryOptionsDialog));

            var applied = State(first).QueryOptions.Multiserver;
            Assert.True(applied.InsertLoginNameColumn);
            Assert.True(applied.InsertServerNameColumn);
            Assert.False(applied.MergeResults);
            Assert.Equal(QueryMultiserverResultOptions.Default, State(second).QueryOptions.Multiserver);

            // Reopening shows the editor's values; Cancel discards further edits.
            dialog = await OpenQueryOptionsDialogAsync(window);
            Assert.Equal(["True", "True", "False"], dialog.MultiserverGrid.Properties.Select(property => property.Value));
            SetMultiserverProperty(dialog, "InsertServerNameColumn", "False");
            Click(Find<Button>(dialog, "CancelButton"));
            await WaitUntilAsync(window, () => !window.OwnedWindows.Any(child => child is QueryOptionsDialog));
            Assert.Equal(applied, State(first).QueryOptions.Multiserver);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task P65_ToolsOptionsMultiserverDefaultsSeedEditorsOpenedAfterwards()
    {
        using var paths = new TemporaryMessageSettings();
        var window = new MainWindow(settings: paths.Store)
        {
            ServerConnection = _ => Task.FromResult<IQuerySession>(new FakeQuerySession())
        };
        window.Show();
        try
        {
            var dock = FindDock(window);
            var existing = OpenQuery(window, dock);

            paths.Store.Set(SettingsStore.QueryResultsMultiserverAddLoginName, true);
            paths.Store.Set(SettingsStore.QueryResultsMultiserverAddServerName, false);
            paths.Store.Set(SettingsStore.QueryResultsMultiserverMergeResults, false);
            var openedAfter = OpenQuery(window, dock);

            Assert.Equal(QueryMultiserverResultOptions.Default, State(existing).QueryOptions.Multiserver);
            Assert.Equal(new QueryMultiserverResultOptions
            {
                InsertLoginNameColumn = true,
                InsertServerNameColumn = false,
                MergeResults = false
            }, State(openedAfter).QueryOptions.Multiserver);

            // The existing editor's grid shows its snapshot; each row resets to the current Tools ▸ Options default.
            dock.ActiveDockable = existing;
            Update(window);
            var dialog = await OpenQueryOptionsDialogAsync(window);
            var properties = dialog.MultiserverGrid.Properties;
            Assert.Equal(["False", "True", "True"], properties.Select(property => property.Value));
            foreach (var property in properties)
                property.Reset();
            Assert.Equal(["True", "False", "False"], properties.Select(property => property.Value));

            Click(Find<Button>(dialog, "CancelButton"));
            Update(window);
        }
        finally { window.Close(); }
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task P65_MultiserverPageRendersInLightAndDarkThemes(bool dark)
    {
        var app = Application.Current!;
        var previousTheme = app.RequestedThemeVariant;
        app.RequestedThemeVariant = dark ? ThemeVariant.Dark : ThemeVariant.Light;
        var window = new MainWindow
        {
            ServerConnection = _ => Task.FromResult<IQuerySession>(new FakeQuerySession())
        };
        window.Show();
        try
        {
            var dock = FindDock(window);
            OpenQuery(window, dock);
            var dialog = await OpenQueryOptionsDialogAsync(window);
            SelectQueryOptionsNode(dialog, "QueryOptionsResultsMultiserverNode");
            Update(window);
            dialog.MultiserverGrid.FocusRows();
            Update(window);
            Assert.True(dialog.MultiserverGrid.Bounds.Height > 0);

            var directory = Environment.GetEnvironmentVariable("TSDM_P65_CAPTURE_DIR");
            if (!string.IsNullOrWhiteSpace(directory))
            {
                Directory.CreateDirectory(directory);
                dialog.UpdateLayout();
                using var bitmap = new RenderTargetBitmap(PixelSize.FromSize(dialog.ClientSize, 1), new Vector(96, 96));
                bitmap.Render(dialog);
                bitmap.Save(Path.Combine(directory, $"P-65-multiserver-{(dark ? "dark" : "light")}.png"),
                    new PngBitmapEncoderOptions());
            }

            Click(Find<Button>(dialog, "CancelButton"));
            Update(window);
        }
        finally
        {
            window.Close();
            app.RequestedThemeVariant = previousTheme;
        }
    }

    private static async Task<QueryOptionsDialog> OpenQueryOptionsDialogAsync(MainWindow window)
    {
        window.Commands["QueryOptions"].Execute(null);
        await WaitUntilAsync(window, () => window.OwnedWindows.Any(child => child is QueryOptionsDialog));
        return Assert.IsType<QueryOptionsDialog>(Assert.Single(window.OwnedWindows, child => child is QueryOptionsDialog));
    }

    private static void SetMultiserverProperty(QueryOptionsDialog dialog, string label, string value) =>
        Assert.Single(dialog.MultiserverGrid.Properties, property => property.Label == label).Value = value;
}
