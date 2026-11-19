using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Themes.Fluent;
using Avalonia.Controls;
using Avalonia.Automation;
using Avalonia.Styling;
using Dock.Avalonia.Themes.Fluent;
using Dock.Settings;
using Tsdm.Core;

namespace Tsdm.App;

public sealed class DesktopApp : Application
{
    public DesktopApp() { }

    private readonly WindowLayoutStore? _layoutStore;

    public DesktopApp(SettingsStore settings, WindowLayoutStore? layoutStore = null)
    {
        Settings = settings;
        _layoutStore = layoutStore;
    }

    public SettingsStore? Settings { get; }

    public override void Initialize()
    {
        Name = "TSDM";
        DockSettings.UsePinnedDockWindow = false;
        DockSettings.UseFloatingDockAdorner = false;
        DockSettings.UseManagedWindows = !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("HYPRLAND_INSTANCE_SIGNATURE"));
        Styles.Add(new FluentTheme());
        Styles.Add(new DockFluentTheme());
        foreach (var (part, label) in new[] { ("PART_PinButton", "Auto Hide"), ("PART_MenuButton", "Window Position"), ("PART_CloseButton", "Close") })
            Styles.Add(new Style(s => s.Is<Button>().Name(part)) { Setters = { new Setter(AutomationProperties.NameProperty, label) } });
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
            desktop.MainWindow = new MainWindow(_layoutStore);
        base.OnFrameworkInitializationCompleted();
    }
}
