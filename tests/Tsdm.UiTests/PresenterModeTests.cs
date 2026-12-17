using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Tsdm.App;
using Tsdm.Core;
using Xunit;

namespace Tsdm.UiTests;

public class PresenterModeTests
{
    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task S32_ViewMenuAppliesSavesAndRestoresPresenterFonts(bool dark)
    {
        var directory = Directory.CreateTempSubdirectory();
        var path = directory.FullName;
        var settings = new SettingsStore(new AppPaths(path, path, path, path), _ => { });
        var window = new MainWindow(settings: settings)
        {
            Width = 1100,
            OpenDisconnectedNewQuery = true,
            Height = 700,
            RequestedThemeVariant = dark ? ThemeVariant.Dark : ThemeVariant.Light
        };
        window.Show();
        try
        {
            window.Commands["NewQuery"].Execute(null);
            await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background);
            window.UpdateLayout();
            Dispatcher.UIThread.RunJobs();
            var editor = Assert.Single(window.GetVisualDescendants().OfType<SqlEditor>());
            editor.Document.Text = "SELECT TOP (10) OrderId, OrderedAt\nFROM dbo.Orders\nORDER BY OrderedAt DESC;";
            editor.ZoomPercent = 110;
            var regularUi = window.FontSize;
            var regularEditor = editor.FontSize;

            var menu = Assert.Single(window.GetVisualDescendants().OfType<Menu>(), candidate => candidate.Classes.Contains("shell"));
            var view = Assert.Single(menu.Items.OfType<MenuItem>(), item => item.Name == "ViewMenu");
            var presenter = Assert.Single(view.Items.OfType<MenuItem>(), item => item.Name == "PresenterMenu");
            var actions = presenter.Items.OfType<MenuItem>().ToArray();
            Assert.Equal(new[] { "PresenterMode", "PresenterSettings", "ResetPresenterFonts" }, actions.Select(item => item.Name));
            Assert.All(actions, item => Assert.True(item.Command!.CanExecute(null)));
            actions[0].Command!.Execute(null);
            Dispatcher.UIThread.RunJobs();
            Assert.True(window.IsPresenterMode);
            Assert.Equal(FontsAndColorsCatalog.PointsToDips(14), window.FontSize);
            Assert.Equal(EditorZoom.ScaleFontSize(24, 110), editor.FontSize);

            if (Environment.GetEnvironmentVariable("TSDM_CAPTURE_S32_SCREENSHOTS") is { } screenshots)
            {
                window.UpdateLayout();
                using var bitmap = new Avalonia.Media.Imaging.RenderTargetBitmap(
                    PixelSize.FromSize(window.ClientSize, 1), new Vector(96, 96));
                bitmap.Render(window);
                bitmap.Save(Path.Combine(screenshots, $"S-32-{(dark ? "dark" : "light")}.png"),
                    new Avalonia.Media.Imaging.PngBitmapEncoderOptions());
            }

            actions[1].Command!.Execute(null);
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
            var json = Assert.Single(window.GetVisualDescendants().OfType<SettingsJsonEditor>());
            json.Text = """
                {
                  "environmentFontFamily": "DejaVu Sans",
                  "environmentFontSize": 16,
                  "editorFontFamily": "DejaVu Sans Mono",
                  "editorFontSize": 21
                }
                """;
            Assert.True(await json.SaveAsync());
            window.Commands["CloseDocument"].Execute(null);
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
            Assert.Equal(FontsAndColorsCatalog.PointsToDips(16), window.FontSize);
            Assert.Equal("DejaVu Sans", window.FontFamily.Name);
            Assert.Equal(EditorZoom.ScaleFontSize(28, 110), editor.FontSize);
            Assert.Equal("DejaVu Sans Mono", editor.FontFamily.Name);
            var reloaded = settings.CreatePresenterStore();
            reloaded.Reload();
            Assert.Equal(21, PresenterSettings.Read(reloaded).EditorFontSize);

            actions[2].Command!.Execute(null);
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(FontsAndColorsCatalog.PointsToDips(14), window.FontSize);
            Assert.Equal(EditorZoom.ScaleFontSize(24, 110), editor.FontSize);

            actions[0].Command!.Execute(null);
            Dispatcher.UIThread.RunJobs();
            Assert.False(window.IsPresenterMode);
            Assert.Equal(regularUi, window.FontSize);
            Assert.Equal(regularEditor, editor.FontSize);
            Assert.Equal(110, editor.ZoomPercent);
            editor.Document.UndoStack.MarkAsOriginalFile();
        }
        finally
        {
            window.Close();
            directory.Delete(recursive: true);
        }
    }
}
