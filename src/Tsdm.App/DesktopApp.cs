using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Themes.Fluent;
using Tsdm.Core;

namespace Tsdm.App;

public sealed class DesktopApp : Application
{
    public DesktopApp() { }

    public DesktopApp(SettingsStore settings) => Settings = settings;

    public SettingsStore? Settings { get; }

    public override void Initialize()
    {
        Name = "TSDM";
        Styles.Add(new FluentTheme());
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
            desktop.MainWindow = new MainWindow();
        base.OnFrameworkInitializationCompleted();
    }
}
