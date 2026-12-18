using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Media.Imaging;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Tsdm.App;
using Xunit;

namespace Tsdm.UiTests;

public class ThemeMenuCaptureTests
{
    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void CaptureThemeMenu(bool dark)
    {
        // Requires TSDM_USE_SKIA=1 so the headless renderer produces pixels.
        var directory = Environment.GetEnvironmentVariable("TSDM_CAPTURE_S28_SCREENSHOTS");
        if (string.IsNullOrWhiteSpace(directory))
            return;
        Capture(dark ? ThemeVariant.Dark : ThemeVariant.Default, Path.Combine(directory, $"S-28-{(dark ? "dark" : "light")}.png"));
    }

    [AvaloniaTheory]
    [InlineData("Harbor", "light")]
    [InlineData("Midnight", "dark")]
    public void CaptureTintedThemeMenu(string themeName, string suffix)
    {
        // Requires TSDM_USE_SKIA=1 so the headless renderer produces pixels.
        var directory = Environment.GetEnvironmentVariable("TSDM_CAPTURE_S36_SCREENSHOTS");
        if (string.IsNullOrWhiteSpace(directory))
            return;
        var app = Assert.IsType<DesktopApp>(Application.Current);
        Capture(app.Palettes.Single(palette => palette.Name == themeName).Variant,
            Path.Combine(directory, $"S-36-{suffix}.png"));
    }

    private static void Capture(ThemeVariant variant, string path)
    {
        var app = Assert.IsType<DesktopApp>(Application.Current);
        var original = app.SelectedTheme;
        app.SelectTheme(variant);
        var window = new MainWindow { Width = 1280, Height = 800, OpenDisconnectedNewQuery = true };
        window.Show();
        try
        {
            window.Commands["NewQuery"].Execute(null);
            Dispatcher.UIThread.RunJobs();
            var editor = window.GetVisualDescendants().OfType<QueryDocumentView>().First().Editor;
            editor.Text = "-- Monthly totals\nSELECT c.Name, SUM(o.Total) AS Total\nFROM dbo.Customers AS c\nJOIN dbo.Orders AS o ON o.CustomerId = c.CustomerId\nWHERE o.OrderDate >= '2026-01-01'\nGROUP BY c.Name;";
            var menu = Assert.Single(window.GetVisualDescendants().OfType<Menu>());
            var tools = Assert.Single(menu.Items.Cast<MenuItem>(), item => item.Name == "ToolsMenu");
            tools.IsSubMenuOpen = true;
            Dispatcher.UIThread.RunJobs();
            var theme = Assert.Single(tools.Items.OfType<MenuItem>(), item => item.Name == "ThemeMenu");
            theme.IsSubMenuOpen = true;
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
            Dispatcher.UIThread.RunJobs();
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            Save(window, path);
        }
        finally
        {
            window.Close();
            app.SelectTheme(original);
        }
    }

    private static void Save(TopLevel root, string path)
    {
        var size = root.ClientSize;
        using var bitmap = new RenderTargetBitmap(PixelSize.FromSize(size, 1), new Vector(96, 96));
        bitmap.Render(root);
        bitmap.Save(path, new PngBitmapEncoderOptions());
    }
}
