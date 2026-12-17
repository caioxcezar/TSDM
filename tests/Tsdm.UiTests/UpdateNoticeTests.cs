using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Tsdm.App;
using Tsdm.Core;
using Xunit;

namespace Tsdm.UiTests;

public sealed class UpdateNoticeTests : IDisposable
{
    private readonly DirectoryInfo _home = Directory.CreateTempSubdirectory("tsdm-s38-ui-");

    public void Dispose() => _home.Delete(recursive: true);

    [AvaloniaFact]
    public async Task S38_NewerReleaseShowsNoticeAboveStatusBarAfterBackgroundCheck()
    {
        var settings = CreateSettings();
        var window = new MainWindow(settings: settings);
        window.Show();
        try
        {
            var bar = Find<UpdateNoticeBar>(window, "UpdateNotice");
            Assert.False(bar.IsVisible);

            var source = new FakeSource("v1.2.0");
            await window.CheckForUpdatesAsync(Check(settings, source, "1.1.0"), TimeSpan.Zero);
            Dispatcher.UIThread.RunJobs();

            Assert.True(bar.IsVisible);
            Assert.False(source.RanOnUiThread);
            Assert.Equal("TSDM 1.2.0 is available.", Find<TextBlock>(bar, "UpdateNoticeText").Text);
            Assert.Equal("TSDM 1.2.0 is available.", AutomationProperties.GetName(bar));
            Assert.Equal(["View release", "Skip this version", "Dismiss"],
                bar.GetVisualDescendants().OfType<Button>().Select(button => (string)button.Content!));
            var status = Find<ShellStatusBar>(window, "AppStatusBar");
            Assert.True(bar.Bounds.Bottom <= status.Bounds.Top + 0.5);
            Assert.Equal(status.Bounds.Width, bar.Bounds.Width);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task S38_SameOlderOrPrereleaseShowsNoNotice()
    {
        var settings = CreateSettings();
        var window = new MainWindow(settings: settings);
        window.Show();
        try
        {
            foreach (var tag in new[] { "v1.1.0", "v1.0.0", "v1.3.0-rc.1" })
                await window.CheckForUpdatesAsync(Check(settings, new FakeSource(tag), "1.1.0"), TimeSpan.Zero);
            Dispatcher.UIThread.RunJobs();
            Assert.False(Find<UpdateNoticeBar>(window, "UpdateNotice").IsVisible);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task S38_SettingOffOrUnmanagedBuildMakesNoRequest()
    {
        var settings = CreateSettings();
        var window = new MainWindow(settings: settings);
        window.Show();
        try
        {
            var unmanaged = new FakeSource("v9.0.0");
            await window.CheckForUpdatesAsync(Check(settings, unmanaged, "1.1.0", TsdmPackageKind.Unmanaged), TimeSpan.Zero);
            settings.Set(SettingsStore.CheckForUpdatesOnStartup, false);
            var off = new FakeSource("v9.0.0");
            await window.CheckForUpdatesAsync(Check(settings, off, "1.1.0"), TimeSpan.Zero);

            Assert.Equal(0, unmanaged.Calls);
            Assert.Equal(0, off.Calls);
            Assert.False(Find<UpdateNoticeBar>(window, "UpdateNotice").IsVisible);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task S38_FailedCheckShowsNothing()
    {
        var settings = CreateSettings();
        var window = new MainWindow(settings: settings);
        window.Show();
        try
        {
            var source = new FakeSource(error: new HttpRequestException("offline"));
            await window.CheckForUpdatesAsync(Check(settings, source, "1.1.0"), TimeSpan.Zero);
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(1, source.Calls);
            Assert.False(Find<UpdateNoticeBar>(window, "UpdateNotice").IsVisible);
            Assert.Empty(window.Notifications.Items);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task S38_SkipThisVersionPersistsAndHides()
    {
        var settings = CreateSettings();
        var window = new MainWindow(settings: settings);
        window.Show();
        try
        {
            await window.CheckForUpdatesAsync(Check(settings, new FakeSource("v1.2.0"), "1.1.0"), TimeSpan.Zero);
            var bar = Find<UpdateNoticeBar>(window, "UpdateNotice");
            Click(Find<Button>(bar, "UpdateNoticeSkip"));

            Assert.False(bar.IsVisible);
            Assert.Equal("1.2.0", CreateSettings().Get(SettingsStore.SkippedUpdateVersion));

            // The next launch stays quiet for 1.2.0 and shows a later release.
            await window.CheckForUpdatesAsync(Check(CreateSettings(), new FakeSource("v1.2.0"), "1.1.0"), TimeSpan.Zero);
            Assert.False(bar.IsVisible);
            await window.CheckForUpdatesAsync(Check(CreateSettings(), new FakeSource("v1.2.1"), "1.1.0"), TimeSpan.Zero);
            Assert.True(bar.IsVisible);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void S38_ViewReleaseOpensThePageAndDismissHidesWithoutSkipping()
    {
        var settings = CreateSettings();
        var opened = new List<Uri>();
        var skipped = new List<UpdateNotice>();
        var bar = new UpdateNoticeBar(new Localizer(System.Globalization.CultureInfo.InvariantCulture, viewResources: DesktopApp.AppStrings),
            skipped.Add, opened.Add);
        var window = new Window { Content = bar };
        window.Show();
        try
        {
            Assert.True(ReleaseVersion.TryParse("1.2.0", out var version));
            var page = new Uri("https://github.com/caioxcezar/TSDM/releases/tag/v1.2.0");
            bar.Show(new UpdateNotice(version, page));

            Click(Find<Button>(bar, "UpdateNoticeView"));
            Assert.Equal([page], opened);
            Assert.True(bar.IsVisible);

            Click(Find<Button>(bar, "UpdateNoticeDismiss"));
            Assert.False(bar.IsVisible);
            Assert.Empty(skipped);
            Assert.Equal(string.Empty, settings.Get(SettingsStore.SkippedUpdateVersion));
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void S38_OptionsHidesTheUpdateSettingOutsideAppImageAndPortableBuilds()
    {
        // The headless app, like dotnet run, has no update check.
        Assert.False(DesktopApp.ShowsUpdateSetting);
    }

    [AvaloniaFact]
    public async Task S38_CaptureScreenshotsWhenRequested()
    {
        var outputDir = Environment.GetEnvironmentVariable("TSDM_SCREENSHOT_DIR");
        if (string.IsNullOrWhiteSpace(outputDir))
            return;

        Directory.CreateDirectory(outputDir);
        var app = Avalonia.Application.Current!;
        var originalTheme = app.RequestedThemeVariant;
        try
        {
            foreach (var (variant, suffix) in new[] { (Avalonia.Styling.ThemeVariant.Light, "light"), (Avalonia.Styling.ThemeVariant.Dark, "dark") })
            {
                app.RequestedThemeVariant = variant;
                var settings = CreateSettings();
                var window = new MainWindow(settings: settings) { Width = 1000, Height = 600 };
                window.Show();
                await window.CheckForUpdatesAsync(Check(settings, new FakeSource("v1.2.0"), "1.1.0"), TimeSpan.Zero);
                Dispatcher.UIThread.RunJobs();
                window.Measure(new Avalonia.Size(1000, 600));
                window.Arrange(new Avalonia.Rect(0, 0, 1000, 600));
                using var bitmap = new Avalonia.Media.Imaging.RenderTargetBitmap(new Avalonia.PixelSize(1000, 600), new Avalonia.Vector(96, 96));
                bitmap.Render(window);
                bitmap.Save(Path.Combine(outputDir, $"S-38-update-notice-{suffix}.png"), new Avalonia.Media.Imaging.PngBitmapEncoderOptions());
                window.Close();
            }
        }
        finally
        {
            app.RequestedThemeVariant = originalTheme;
        }
    }

    private SettingsStore CreateSettings()
    {
        var store = new SettingsStore(AppPaths.Resolve(_home.FullName, _ => null), _ => { });
        store.Reload();
        return store;
    }

    private static StartupUpdateCheck Check(SettingsStore settings, IReleaseSource source, string running,
        TsdmPackageKind package = TsdmPackageKind.AppImage) =>
        new(package, settings, running, source, _ => { });

    private static T Find<T>(Avalonia.Visual root, string name) where T : Control =>
        root.GetVisualDescendants().OfType<T>().First(control => control.Name == name);

    private static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

    private sealed class FakeSource(string tag = "v0.0.0", Exception? error = null) : IReleaseSource
    {
        public int Calls { get; private set; }
        public bool RanOnUiThread { get; private set; }

        public Task<LatestRelease> GetLatestAsync(CancellationToken cancellationToken)
        {
            Calls++;
            RanOnUiThread = Dispatcher.UIThread.CheckAccess();
            if (error != null)
                throw error;
            return Task.FromResult(new LatestRelease(tag, new Uri($"https://github.com/caioxcezar/TSDM/releases/tag/{tag}"), false));
        }
    }
}
