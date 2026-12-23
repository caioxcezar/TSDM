using Avalonia.Media;
using System.Collections;
using System.Globalization;
using System.Resources;
using Avalonia.Data;
using Avalonia.Data.Converters;
using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Themes.Fluent;
using Avalonia.Controls;
using Avalonia.Styling;
using Avalonia.Markup.Xaml.Styling;
using Dock.Avalonia.Themes;
using Dock.Avalonia.Themes.Fluent;
using Dock.Settings;
using Tsdm.Core;

namespace Tsdm.App;

public sealed class DesktopApp : Application
{
    internal static ResourceManager AppStrings { get; } = new("Tsdm.App.Strings", typeof(DesktopApp).Assembly);

    public DesktopApp() : this(null, null, null) { }

    private readonly WindowLayoutStore? _layoutStore;
    private readonly ConnectionHistory? _history;
    private readonly StartupArguments? _startup;
    private readonly AppPaths? _paths;
    private readonly Action<string>? _reportError;

    public DesktopApp(SettingsStore? settings, WindowLayoutStore? layoutStore = null, Localizer? language = null,
        ConnectionHistory? history = null, StartupArguments? startup = null, StartupUpdateCheck? updateCheck = null,
        AppPaths? paths = null, Action<string>? reportError = null)
    {
        Settings = settings;
        UpdateCheck = updateCheck;
        Language = language ?? new Localizer(CultureInfo.CurrentUICulture, Console.Error.WriteLine, AppStrings);
        _layoutStore = layoutStore;
        _history = history;
        _startup = startup;
        _paths = paths;
        _reportError = reportError;
    }

    public SettingsStore? Settings { get; }

    /// <summary>The startup check for a newer release (S-38); null in tests and embedded hosts.</summary>
    public StartupUpdateCheck? UpdateCheck { get; }

    /// <summary>Whether this build shows the update setting in Options (S-38 rule 0).</summary>
    internal static bool ShowsUpdateSetting => (Current as DesktopApp)?.UpdateCheck?.IsAvailable == true;
    public Localizer Language { get; }

    private ResourceDictionary? _localizedControls;
    private string? _selectedLanguage;

    private IReadOnlyList<ShellPalette> _palettes = [];
    private IReadOnlyList<ShellPalette> _editorPalettes = [];
    private ThemeVariant _selectedTheme = ThemeVariant.Default;

    public override void Initialize()
    {
        _selectedLanguage = Settings == null ? SettingsStore.Language.DefaultValue : Settings.Get(SettingsStore.Language);
        Language.SelectLanguage(_selectedLanguage);
        Name = Language["ProductName"];
        UpdateControlStrings();
        Language.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == "Item[]")
                UpdateControlStrings();
        };
        DockSettings.UsePinnedDockWindow = false;
        DockSettings.UseFloatingDockAdorner = false;
        DockSettings.UseManagedWindows = !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("HYPRLAND_INSTANCE_SIGNATURE"));
        Styles.Add(new FluentTheme { DensityStyle = DensityStyle.Compact });
        Styles.Add(new StyleInclude(new Uri("avares://Tsdm.App/"))
        {
            Source = new Uri("avares://AvaloniaEdit/Themes/Fluent/AvaloniaEdit.xaml")
        });
        Styles.Add(new StyleInclude(new Uri("avares://Tsdm.App/"))
        {
            Source = new Uri("avares://Avalonia.Controls.ColorPicker/Themes/Fluent/Fluent.xaml")
        });
        Styles.Add(new DockFluentTheme { DensityStyle = DockDensityStyle.Compact });
        Styles.Add(new Style(selector => selector.OfType<Window>())
        {
            Setters = { new Setter(Visual.FlowDirectionProperty, BindFlowDirection(Language)) }
        });
        var baseUri = new Uri("avares://Tsdm.App/Themes/");
        Resources.MergedDictionaries.Add(new ResourceInclude(baseUri) { Source = new Uri(baseUri, "ShellResources.axaml") });
        Styles.Add(new StyleInclude(baseUri) { Source = new Uri(baseUri, "ShellStyles.axaml") });

        _editorPalettes = ThemeCatalog.Load(Path.Combine(AppContext.BaseDirectory, "Themes", "EditorPalettes"), Language, _reportError);
        foreach (var palette in _editorPalettes)
            Resources.ThemeDictionaries.Add(palette.Variant, palette.Resources);
        LoadPalettes(PaletteFolders());
        ApplyThemeFromSettings();
        if (Settings != null)
        {
            Settings.Changed += OnSettingsChanged;
            Settings.Changed += OnLanguageSettingChanged;
        }
        // "Use system setting" follows the desktop's light/dark preference while TSDM runs.
        if (PlatformSettings != null)
            PlatformSettings.ColorValuesChanged += (_, _) =>
                Avalonia.Threading.Dispatcher.UIThread.Post(ApplyThemeFromSettings);
    }

    private void OnSettingsChanged(object? sender, string? key)
    {
        if (key is not null &&
            key != SettingsStore.Theme.Key &&
            key != SettingsStore.SystemLightTheme.Key &&
            key != SettingsStore.SystemDarkTheme.Key)
            return;

        if (Avalonia.Threading.Dispatcher.UIThread.CheckAccess())
            ApplyThemeFromSettings();
        else
            Avalonia.Threading.Dispatcher.UIThread.Post(ApplyThemeFromSettings);
    }

    private void OnLanguageSettingChanged(object? sender, string? key)
    {
        // Posted because the change usually comes from the Options drop-down, and switching the
        // language rebuilds the page that drop-down is on.
        if (key is null || key == SettingsStore.Language.Key)
            Avalonia.Threading.Dispatcher.UIThread.Post(ApplyLanguageFromSettings);
    }

    private void ApplyLanguageFromSettings()
    {
        var language = Settings!.Get(SettingsStore.Language);
        if (string.Equals(language, _selectedLanguage, StringComparison.Ordinal))
            return;
        _selectedLanguage = language;
        Language.SelectLanguage(language);
    }

    private void ApplyThemeFromSettings()
    {
        var configured = Settings?.Get(SettingsStore.Theme);
        if (!string.IsNullOrEmpty(configured))
        {
            _selectedTheme = _palettes.FirstOrDefault(palette =>
                string.Equals(palette.Name, configured, StringComparison.OrdinalIgnoreCase))?.Variant
                ?? ThemeVariant.Default;
            RequestedThemeVariant = _selectedTheme;
            return;
        }

        _selectedTheme = ThemeVariant.Default;
        var systemDark = PlatformSettings?.GetColorValues().ThemeVariant == Avalonia.Platform.PlatformThemeVariant.Dark;
        var systemName = systemDark
            ? Settings?.Get(SettingsStore.SystemDarkTheme)
            : Settings?.Get(SettingsStore.SystemLightTheme);
        var defaultForSystem = systemDark ? "Dark" : "Light";
        if (!string.IsNullOrEmpty(systemName) &&
            !string.Equals(systemName, defaultForSystem, StringComparison.OrdinalIgnoreCase) &&
            _palettes.FirstOrDefault(palette =>
                string.Equals(palette.Name, systemName, StringComparison.OrdinalIgnoreCase)) is { } customSystem)
        {
            RequestedThemeVariant = customSystem.Variant;
            return;
        }

        RequestedThemeVariant = ThemeVariant.Default;
    }

    private void UpdateControlStrings()
    {
        var dictionary = new ResourceDictionary();
        foreach (DictionaryEntry entry in AppStrings.GetResourceSet(CultureInfo.InvariantCulture, true, false)!)
        {
            var key = (string)entry.Key;
            if (key.StartsWith("String", StringComparison.Ordinal) || key.EndsWith("String", StringComparison.Ordinal))
                dictionary.Add(key, Language[key]);
        }
        if (_localizedControls != null)
            Resources.MergedDictionaries.Remove(_localizedControls);
        Resources.MergedDictionaries.Add(dictionary);
        _localizedControls = dictionary;
    }

    public void SelectLanguage(string language)
    {
        try
        {
            Settings?.Set(SettingsStore.Language, language);
            _selectedLanguage = language;
            Language.SelectLanguage(language);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Console.Error.WriteLine(Language.Format("LanguageSaveError", ex.Message));
        }
    }

    internal static Binding BindFlowDirection(Localizer language) =>
        new(nameof(Localizer.IsRightToLeft))
        {
            Source = language,
            Converter = new FuncValueConverter<bool, FlowDirection>(rtl =>
                rtl ? FlowDirection.RightToLeft : FlowDirection.LeftToRight)
        };

    internal IReadOnlyList<ShellPalette> Palettes => _palettes;
    internal ThemeVariant SelectedTheme => _selectedTheme;

    internal IReadOnlyList<string> PaletteFolders()
    {
        var shipped = Path.Combine(AppContext.BaseDirectory, "Themes", "Palettes");
        return _paths is null ? [shipped] : [shipped, ThemeCatalog.UserPalettesFolder(_paths)];
    }

    internal void LoadPalettes(IEnumerable<string> folders, Action<string>? reportError = null)
    {
        foreach (var existing in _palettes)
            Resources.ThemeDictionaries.Remove(existing.Variant);
        _palettes = ThemeCatalog.Load(folders, Language, reportError ?? _reportError,
            _editorPalettes.Select(palette => palette.Name));
        foreach (var palette in _palettes)
            Resources.ThemeDictionaries.Add(palette.Variant, palette.Resources);
    }

    /// <summary>Theme variant for the query editor under Tools ▸ Editor Appearance (SH-001 §7).
    /// Match Theme gives the editor the Light or Dark base of <paramref name="shell"/>, so a tinted
    /// theme keeps a plain light or dark editor; the Extra Contrast rows use the editor palettes in
    /// <c>Themes/EditorPalettes</c> and fall back to their base when a palette is missing.</summary>
    internal ThemeVariant EditorVariant(EditorAppearanceOption appearance, ThemeVariant? shell = null) => appearance switch
    {
        EditorAppearanceOption.MatchTheme => ThemeCatalog.BaseVariant(shell),
        EditorAppearanceOption.Light => ThemeVariant.Light,
        EditorAppearanceOption.Dark => ThemeVariant.Dark,
        EditorAppearanceOption.LightHighContrast => EditorPalette(LightExtraContrastPalette, ThemeVariant.Light),
        EditorAppearanceOption.DarkHighContrast => EditorPalette(DarkExtraContrastPalette, ThemeVariant.Dark),
        _ => ThemeVariant.Default
    };

    internal const string LightExtraContrastPalette = "LightExtraContrast";
    internal const string DarkExtraContrastPalette = "DarkExtraContrast";

    private ThemeVariant EditorPalette(string name, ThemeVariant fallback) =>
        _editorPalettes.FirstOrDefault(palette => palette.Name == name && palette.Variant.InheritVariant == fallback)?.Variant
        ?? fallback;

    internal void SelectTheme(ThemeVariant variant)
    {
        _selectedTheme = variant;
        RequestedThemeVariant = variant;
        try
        {
            Settings?.Set(SettingsStore.Theme, variant == ThemeVariant.Default ? string.Empty : variant.Key.ToString()!);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Console.Error.WriteLine(Language.Format("ThemeSaveError", ex.Message));
        }
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
            desktop.MainWindow = new MainWindow(_layoutStore, Settings, _history, runStartup: true, startupArguments: _startup);
        base.OnFrameworkInitializationCompleted();
    }
}
