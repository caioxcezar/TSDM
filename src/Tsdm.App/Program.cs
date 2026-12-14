using System.Globalization;
using Avalonia.Media;
using Avalonia;
using Tsdm.Core;

namespace Tsdm.App;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        // The Windows build has no console window; write to the terminal that started it, if any.
        ParentConsole.Attach();
        // Money and float results use the numeric locale's decimal separator (RS-001 §10).
        var culture = RegionalCulture.Apply(CultureInfo.CurrentCulture, Environment.GetEnvironmentVariable);
        CultureInfo.CurrentCulture = culture;
        CultureInfo.DefaultThreadCurrentCulture = culture;
        var paths = AppPaths.Resolve(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
            Environment.GetEnvironmentVariable);
        StreamWriter? file;
        TextWriter log = Console.Error;
        var language = new Localizer(CultureInfo.CurrentUICulture, message => log.WriteLine(message), DesktopApp.AppStrings);
        StartupArguments startup;
        try
        {
            startup = StartupArguments.Parse(args);
        }
        catch (ArgumentException ex)
        {
            Console.Error.WriteLine(ex.Message);
            return 1;
        }
        if (startup.ShowHelp)
        {
            Console.WriteLine(language["StartupUsage"]);
            return 0;
        }

        try
        {
            file = ActivityLog.Open(startup.LogArguments, paths);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            Console.Error.WriteLine(language.Format("LogInitializeError", ex.Message));
            return 1;
        }

        using (file)
        {
            log = file ?? Console.Error;
            log.WriteLine(language.Format("Starting", DateTimeOffset.Now));
            var settings = new SettingsStore(paths, log.WriteLine);
            try
            {
                settings.Reload();
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                log.WriteLine(language.Format("SettingsReadError", ex.Message));
            }
            var history = new ConnectionHistory(paths, log.WriteLine);
            var builder = AppBuilder.Configure(() => new DesktopApp(settings, new WindowLayoutStore(paths, log.WriteLine), language, history, startup)).UsePlatformDetect()
                .With(new X11PlatformOptions { WmClass = "TSDM" })
                .With(new FontManagerOptions
                {
                    FontFallbacks = [new FontFallback { FontFamily = FontFamily.Default }]
                });
            if (Environment.GetEnvironmentVariable("TSDM_NATIVE_WAYLAND") == "1")
            {
                builder.UseWayland().With(new WaylandPlatformOptions { AppId = "org.tsdm.TSDM" });
                _ = NativeWaylandKeyRepeat.Install();
            }

            var result = builder.StartWithClassicDesktopLifetime([]);
            log.WriteLine(language.Format("Exited", DateTimeOffset.Now, result));
            return result;
        }
    }
}
