using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Media.Imaging;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Tsdm.App;
using Tsdm.Core;
using Xunit;

namespace Tsdm.UiTests;

/// <summary>DLG-010 §5 Environment ▸ Documents page (D-44).</summary>
public class OptionsDocumentsPageTests
{
    [AvaloniaFact]
    public void D44_DocumentsPage_ShowsCapturedRowsAndSaveEncodingFollowsItsCheckBox()
    {
        var captureDir = Environment.GetEnvironmentVariable("TSDM_D44_CAPTURE_DIR");
        foreach (var (variant, suffix) in new[] { (ThemeVariant.Light, "light"), (ThemeVariant.Dark, "dark") })
        {
            var directory = Directory.CreateTempSubdirectory("tsdm-d44-options-");
            var paths = new AppPaths(directory.FullName, directory.FullName, directory.FullName, directory.FullName);
            var settings = new SettingsStore(paths, _ => { });
            var window = new MainWindow(settings: settings) { RequestedThemeVariant = variant, Width = 1100, Height = 720 };
            window.Show();
            try
            {
                window.Commands["Options"].Execute(null);
                Update(window);
                var view = window.GetVisualDescendants().OfType<OptionsDocumentView>().Single();
                view.SelectCategory(OptionsCatalog.EnvironmentDocumentsId);
                Update(window);

                var texts = view.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text).ToHashSet();
                foreach (var label in new[]
                         {
                             "Detect when file is changed outside the environment",
                             "Reload modified files unless there are unsaved changes",
                             "Allow editing of read-only files; warn when attempting to save",
                             "Open file using directory of currently active document",
                             "Check for consistent line endings on load",
                             "Save documents as Unicode when data cannot be saved in codepage",
                             "Save files with a specific encoding",
                             "Save encoding"
                         })
                    Assert.True(texts.Contains(label) || view.GetVisualDescendants().OfType<CheckBox>()
                        .Any(c => Equals(c.Content, label)), label);

                var encodingCombo = view.GetVisualDescendants().OfType<ComboBox>()
                    .Single(c => c.Name == $"Setting_{SettingsStore.DocumentsSaveEncoding.Key}");
                Assert.False(encodingCombo.IsEnabled);
                var specific = view.GetVisualDescendants().OfType<CheckBox>()
                    .Single(c => c.Name == $"Setting_{SettingsStore.DocumentsSaveWithSpecificEncoding.Key}");
                specific.IsChecked = true;
                Update(window);
                Assert.True(settings.Get(SettingsStore.DocumentsSaveWithSpecificEncoding));
                Assert.True(encodingCombo.IsEnabled);

                if (!string.IsNullOrWhiteSpace(captureDir))
                {
                    Directory.CreateDirectory(captureDir);
                    using var bitmap = new RenderTargetBitmap(PixelSize.FromSize(window.ClientSize, 1), new Vector(96, 96));
                    bitmap.Render(window);
                    bitmap.Save(Path.Combine(captureDir, $"D-44-{suffix}.png"), new PngBitmapEncoderOptions());
                }
            }
            finally
            {
                window.Close();
                directory.Delete(recursive: true);
            }
        }
    }

    private static void Update(Window window)
    {
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        Dispatcher.UIThread.RunJobs();
    }
}
