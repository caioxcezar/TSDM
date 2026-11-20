using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Themes.Fluent;
using Avalonia.Controls;
using Avalonia.Automation;
using Avalonia.Styling;
using Avalonia.Markup.Xaml.Styling;
using Dock.Avalonia.Themes;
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

    private IReadOnlyList<ShellPalette> _palettes = [];
    private ThemeVariant _selectedTheme = ThemeVariant.Default;
    private static readonly Setting<string> ThemeSetting = new("environment.theme", string.Empty);

    public override void Initialize()
    {
        Name = "TSDM";
        DockSettings.UsePinnedDockWindow = false;
        DockSettings.UseFloatingDockAdorner = false;
        DockSettings.UseManagedWindows = !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("HYPRLAND_INSTANCE_SIGNATURE"));
        Styles.Add(new FluentTheme { DensityStyle = DensityStyle.Compact });
        Styles.Add(new DockFluentTheme { DensityStyle = DockDensityStyle.Compact });
        var baseUri = new Uri("avares://Tsdm.App/Themes/");
        Resources.MergedDictionaries.Add(new ResourceInclude(baseUri) { Source = new Uri(baseUri, "ShellResources.axaml") });
        Styles.Add(new StyleInclude(baseUri) { Source = new Uri(baseUri, "ShellStyles.axaml") });

        _palettes = ThemeCatalog.Load(Path.Combine(AppContext.BaseDirectory, "Themes", "Palettes"));
        foreach (var palette in _palettes)
            Resources.ThemeDictionaries.Add(palette.Variant, palette.Resources);
        _selectedTheme = _palettes.FirstOrDefault(palette => palette.Name == Settings?.Get(ThemeSetting))?.Variant
            ?? ThemeVariant.Default;
        RequestedThemeVariant = _selectedTheme;
        foreach (var (part, label) in new[] { ("PART_PinButton", "Auto Hide"), ("PART_MenuButton", "Window Position"), ("PART_CloseButton", "Close") })
            Styles.Add(new Style(s => s.Is<Button>().Name(part)) { Setters = { new Setter(AutomationProperties.NameProperty, label) } });
    }

    internal IReadOnlyList<ShellPalette> Palettes => _palettes;
    internal ThemeVariant SelectedTheme => _selectedTheme;

    internal void SelectTheme(ThemeVariant variant)
    {
        _selectedTheme = variant;
        RequestedThemeVariant = variant;
        try
        {
            Settings?.Set(ThemeSetting, variant == ThemeVariant.Default ? string.Empty : variant.Key.ToString()!);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Console.Error.WriteLine($"Could not save TSDM theme: {ex.Message}");
        }
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
            desktop.MainWindow = new MainWindow(_layoutStore);
        base.OnFrameworkInitializationCompleted();
    }
}
