using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Tsdm.App;
using Xunit;

namespace Tsdm.UiTests;

public class FeatureSearchTests
{
    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void S09_MenuBarSearchRunsAvailableCommandAndFindsSettings(bool dark)
    {
        var window = new MainWindow
        {
            Width = 1100,
            Height = 700,
            RequestedThemeVariant = dark ? ThemeVariant.Dark : ThemeVariant.Light
        };
        window.Show();
        try
        {
            var search = Assert.Single(window.GetVisualDescendants().OfType<FeatureSearch>());
            var flyout = Assert.IsType<Flyout>(search.Flyout);
            var content = Assert.IsType<StackPanel>(flyout.Content);
            var query = Assert.Single(content.Children.OfType<TextBox>());
            var results = Assert.Single(content.Children.OfType<ListBox>());

            flyout.ShowAt(search);
            Dispatcher.UIThread.RunJobs();
            query.Text = "disconnect object explorer";
            Dispatcher.UIThread.RunJobs();
            Assert.Empty(results.Items);

            query.Text = "FULL SCREEN";
            Dispatcher.UIThread.RunJobs();
            Assert.Contains("Full Screen", Assert.IsType<string>(results.SelectedItem), StringComparison.Ordinal);
            query.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Enter });
            Assert.Equal(WindowState.FullScreen, window.WindowState);
            Assert.False(flyout.IsOpen);
            window.Commands["FullScreen"].Execute(null);

            flyout.ShowAt(search);
            Dispatcher.UIThread.RunJobs();
            query.Text = "color theme";
            Dispatcher.UIThread.RunJobs();
            Assert.NotEmpty(results.Items);
            if (Environment.GetEnvironmentVariable("TSDM_CAPTURE_S09_SCREENSHOTS") is { } path)
            {
                window.UpdateLayout();
                using var bitmap = new Avalonia.Media.Imaging.RenderTargetBitmap(
                    PixelSize.FromSize(window.ClientSize, 1), new Vector(96, 96));
                bitmap.Render(window);
                bitmap.Save(Path.Combine(path, $"S-09-{(dark ? "dark" : "light")}.png"),
                    new Avalonia.Media.Imaging.PngBitmapEncoderOptions());
            }
            query.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Enter });
            Dispatcher.UIThread.RunJobs();
            var options = Assert.Single(window.GetVisualDescendants().OfType<OptionsDocumentView>());
            Assert.Contains("Color Theme", options.SearchBox.Text, StringComparison.OrdinalIgnoreCase);
        }
        finally
        {
            window.Close();
        }
    }
}
