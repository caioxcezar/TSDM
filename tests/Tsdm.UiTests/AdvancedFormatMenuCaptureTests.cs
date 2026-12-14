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

public class AdvancedFormatMenuCaptureTests
{
    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void CaptureSetIndentationMenu(bool dark)
    {
        // Requires TSDM_USE_SKIA=1 so the headless renderer produces pixels.
        var directory = Environment.GetEnvironmentVariable("TSDM_CAPTURE_Q42_SCREENSHOTS");
        if (string.IsNullOrWhiteSpace(directory))
            return;
        var app = Assert.IsType<DesktopApp>(Application.Current);
        var original = app.SelectedTheme;
        app.SelectTheme(dark ? ThemeVariant.Dark : ThemeVariant.Default);
        var window = new MainWindow { Width = 1280, Height = 800, OpenDisconnectedNewQuery = true };
        window.Show();
        try
        {
            window.Commands["NewQuery"].Execute(null);
            Dispatcher.UIThread.RunJobs();
            var editor = window.GetVisualDescendants().OfType<QueryDocumentView>().First().Editor;
            editor.Text = "SELECT c.Name, SUM(o.Total) AS Total\n\tFROM dbo.Customers AS c\n\tJOIN dbo.Orders AS o ON o.CustomerId = c.CustomerId\nGROUP BY c.Name;";
            editor.Focus();
            Dispatcher.UIThread.RunJobs();
            window.Commands["Spaces"].Execute(null);
            window.Commands["CrLf"].Execute(null);
            Dispatcher.UIThread.RunJobs();
            var menu = Assert.Single(window.GetVisualDescendants().OfType<Menu>());
            var edit = Assert.Single(menu.Items.Cast<MenuItem>(), item => item.Name == "EditMenu");
            edit.IsSubMenuOpen = true;
            Dispatcher.UIThread.RunJobs();
            var advanced = Assert.Single(edit.Items.OfType<MenuItem>(), item => item.Name == "AdvancedMenu");
            advanced.IsSubMenuOpen = true;
            Dispatcher.UIThread.RunJobs();
            var indentation = Assert.Single(advanced.Items.OfType<MenuItem>(), item => item.Name == "IndentationMenu");
            indentation.IsSubMenuOpen = true;
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
            Dispatcher.UIThread.RunJobs();
            Directory.CreateDirectory(directory);
            Save(window, Path.Combine(directory, $"Q-42-{(dark ? "dark" : "light")}.png"));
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
