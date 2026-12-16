using System.Text.Json;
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

public class AutoRecoverTests
{
    [AvaloniaTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task D45_RestartRecoversModifiedQueryOnlyWhenEnabled(bool enabled)
    {
        var directory = Directory.CreateTempSubdirectory("tsdm-d45-startup-");
        var settings = CreateSettings(directory);
        settings.Set(SettingsStore.StartupOpenObjectExplorer, false);
        settings.Set(SettingsStore.AutoRecoverEnabled, enabled);
        var previous = Directory.CreateDirectory(Path.Combine(directory.FullName, "auto-recover", Guid.NewGuid().ToString("N")));
        File.WriteAllText(Path.Combine(previous.FullName, "owner"), "");
        var path = Path.Combine(previous.FullName, $"{Guid.NewGuid():N}.json");
        File.WriteAllText(path, JsonSerializer.Serialize(new QueryRecoverySnapshot(
            "Recovered.sql", "SELECT 42;", TextFileFormat.Default, DateTimeOffset.UtcNow)));

        var window = new MainWindow(settings: settings, runStartup: true);
        window.Show();
        try
        {
            for (var index = 0; index < 10; index++)
            {
                await Task.Yield();
                Update(window);
            }

            var editors = window.GetVisualDescendants().OfType<QueryDocumentView>().ToArray();
            if (enabled)
            {
                Assert.Equal("SELECT 42;", Assert.Single(editors).Editor.Text);
                Assert.Contains("Recovered.sql", window.Title, StringComparison.Ordinal);
                Assert.Contains("*", window.Title, StringComparison.Ordinal);
                Assert.False(File.Exists(path));
            }
            else
            {
                Assert.Empty(editors);
                Assert.True(File.Exists(path));
            }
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
    public void D45_OptionsShowsDefaultsAndDisablesDependentFields(bool dark)
    {
        var directory = Directory.CreateTempSubdirectory("tsdm-d45-options-");
        var settings = CreateSettings(directory);
        var window = new MainWindow(settings: settings)
        {
            Width = 1100,
            Height = 720,
            RequestedThemeVariant = dark ? ThemeVariant.Dark : ThemeVariant.Light
        };
        window.Show();
        try
        {
            window.Commands["Options"].Execute(null);
            Update(window);
            window.GetVisualDescendants().OfType<OptionsDocumentView>().Single().SelectCategory("environment.autoRecover");
            Update(window);

            var enabled = Setting<CheckBox>(SettingsStore.AutoRecoverEnabled.Key);
            var interval = Setting<TextBox>(SettingsStore.AutoRecoverIntervalMinutes.Key);
            var lifetime = Setting<TextBox>(SettingsStore.AutoRecoverLifetimeDays.Key);
            Assert.True(enabled.IsChecked);
            Assert.Equal("5", interval.Text);
            Assert.Equal("7", lifetime.Text);

            if (Environment.GetEnvironmentVariable("TSDM_CAPTURE_D45_DIR") is { Length: > 0 } output)
            {
                Directory.CreateDirectory(output);
                using var bitmap = new RenderTargetBitmap(PixelSize.FromSize(window.ClientSize, 1), new Vector(96, 96));
                bitmap.Render(window);
                bitmap.Save(Path.Combine(output, $"D-45-{(dark ? "dark" : "light")}.png"), new PngBitmapEncoderOptions());
            }

            interval.Text = "3";
            Update(window);
            lifetime.Text = "10";
            Update(window);
            enabled.IsChecked = false;
            Update(window);
            Assert.Equal(3, settings.Get(SettingsStore.AutoRecoverIntervalMinutes));
            Assert.Equal(10, settings.Get(SettingsStore.AutoRecoverLifetimeDays));
            Assert.False(settings.Get(SettingsStore.AutoRecoverEnabled));
            Assert.False(interval.IsEnabled);
            Assert.False(lifetime.IsEnabled);
        }
        finally
        {
            window.Close();
            directory.Delete(recursive: true);
        }

        T Setting<T>(string key) where T : Control =>
            Assert.Single(window.GetVisualDescendants().OfType<T>(), control => control.Name == $"Setting_{key}");
    }

    private static SettingsStore CreateSettings(DirectoryInfo root) =>
        new(new AppPaths(root.FullName, root.FullName, root.FullName, root.FullName), _ => { });

    private static void Update(Window window)
    {
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        Dispatcher.UIThread.RunJobs();
    }
}
