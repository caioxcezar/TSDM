using System.Globalization;
using System.Reflection;
using Avalonia.Media;
using Avalonia;
using Avalonia.Threading;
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
            // S-38: failures of the update check go only to the -log activity log, written on the UI thread.
            var activityLog = file;
            var version = AboutDialog.ProductVersion;
            using var http = new HttpClient { Timeout = GitHubReleaseSource.Timeout };
            var updateCheck = new StartupUpdateCheck(DetectPackage(), settings, version, new GitHubReleaseSource(http, version),
                message => Dispatcher.UIThread.Post(() => activityLog?.WriteLine(message)));
            var builder = AppBuilder.Configure(() => new DesktopApp(settings, new WindowLayoutStore(paths, log.WriteLine), language, history, startup,
                    updateCheck)).UsePlatformDetect()
                .With(new X11PlatformOptions { WmClass = "TSDM" })
                .With(new FontManagerOptions
                {
                    FontFallbacks = [new FontFallback { FontFamily = FontFamily.Default }]
                });
            if (Environment.GetEnvironmentVariable("TSDM_NATIVE_WAYLAND") == "1")
            {
                // S-39: skip server-side decorations so the compositor does not draw a title bar over TSDM's.
                // Avalonia marks the option experimental; native Wayland is itself opt-in pending F-16.
#pragma warning disable AVALONIA_WAYLAND_FORCE_CSD
                builder.UseWayland().With(new WaylandPlatformOptions
                {
                    AppId = "org.tsdm.TSDM",
                    ForceDrawnDecorations = !ShellTitleBar.NativeTitleBarRequested(Environment.GetEnvironmentVariable)
                });
#pragma warning restore AVALONIA_WAYLAND_FORCE_CSD
                _ = NativeWaylandKeyRepeat.Install();
            }

            var result = builder.StartWithClassicDesktopLifetime([]);
            log.WriteLine(language.Format("Exited", DateTimeOffset.Now, result));
            return result;
        }
    }

    /// <summary>S-38 rule 0: the build marker from <c>-p:TsdmAppImage</c> or <c>-p:TsdmWindowsPortable</c>,
    /// checked against the running environment.</summary>
    private static TsdmPackageKind DetectPackage() => TsdmPackage.Detect(
        typeof(Program).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>()
            .FirstOrDefault(attribute => attribute.Key == TsdmPackage.MetadataKey)?.Value,
        OperatingSystem.IsLinux(), OperatingSystem.IsWindows(), Environment.GetEnvironmentVariable, File.Exists);
}
