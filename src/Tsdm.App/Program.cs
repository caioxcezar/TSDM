using Avalonia;
using Tsdm.Core;

namespace Tsdm.App;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        var paths = AppPaths.Resolve(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
            Environment.GetEnvironmentVariable);
        StreamWriter? file;
        try
        {
            file = ActivityLog.Open(args, paths);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            Console.Error.WriteLine($"Could not initialize activity log: {ex.Message}");
            return 1;
        }

        using (file)
        {
            var log = file ?? Console.Error;
            log.WriteLine($"{DateTimeOffset.Now:O} Starting TSDM");
            var settings = new SettingsStore(paths, log.WriteLine);
            try
            {
                settings.Reload();
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                log.WriteLine($"Could not read TSDM settings: {ex.Message}");
            }
            var builder = AppBuilder.Configure(() => new DesktopApp(settings, new WindowLayoutStore(paths, log.WriteLine))).UsePlatformDetect()
                .With(new X11PlatformOptions { WmClass = "TSDM" });
            if (Environment.GetEnvironmentVariable("TSDM_NATIVE_WAYLAND") == "1")
                builder.UseWayland().With(new WaylandPlatformOptions { AppId = "org.tsdm.TSDM" });

            var result = builder.StartWithClassicDesktopLifetime(args);
            log.WriteLine($"{DateTimeOffset.Now:O} TSDM exited ({result})");
            return result;
        }
    }
}
