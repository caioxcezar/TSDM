using System.Text.Json;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Styling;

namespace Tsdm.App;

internal sealed record ShellPalette(string Name, ThemeVariant Variant, ResourceDictionary Resources);

internal static class ThemeCatalog
{
    // One color can drive several template parts without sharing a mutable brush between palettes.
    private static readonly (string Role, string[] Keys)[] BrushKeys =
    [
        ("Shell", ["ShellBrush", "DockThemeBackgroundBrush", "DockDocumentTabStripBackgroundBrush",
            "MenuFlyoutPresenterBackground"]),
        ("Surface", ["SurfaceBrush", "DockSurfaceSidebarBrush", "DockSurfacePanelBrush",
            "DockSurfaceEditorBrush", "DockThemeControlBackgroundBrush"]),
        ("Well", ["DocumentWellBrush", "DockSurfaceWorkbenchBrush"]),
        ("Header", ["HeaderBrush", "DockSurfaceHeaderBrush"]),
        ("Border", ["BorderBrush", "DockBorderSubtleBrush", "DockBorderStrongBrush",
            "DockSeparatorBrush", "DockSplitterIdleBrush", "DockDocumentContentBorderBrush",
            "MenuFlyoutPresenterBorderBrush"]),
        ("Text", ["TextBrush", "DockThemeForegroundBrush", "DockTabForegroundBrush",
            "DockTabSelectedForegroundBrush", "DockTabActiveForegroundBrush", "DockChromeButtonForegroundBrush",
            "MenuFlyoutItemForeground", "MenuFlyoutItemForegroundPointerOver", "MenuFlyoutItemForegroundPressed", "SqlNumberBrush"]),
        ("Accent", ["AccentBrush", "DockTabActiveIndicatorBrush", "DockTargetIndicatorBrush",
            "DockSplitterHoverBrush", "DockSplitterDragBrush"]),
        ("Selection", ["SelectionBrush", "DockTabActiveBackgroundBrush", "DockChromeButtonPressedBackgroundBrush",
            "DockSurfaceHeaderActiveBrush", "TreeViewItemBackgroundSelected", "TreeViewItemBackgroundSelectedPointerOver",
            "MenuFlyoutItemBackgroundPressed"]),
        ("Hover", ["HoverBrush", "DockTabHoverBackgroundBrush", "DockChromeButtonHoverBackgroundBrush",
            "MenuFlyoutItemBackgroundPointerOver", "TreeViewItemBackgroundPointerOver"]),
        ("ScrollThumb", ["ScrollThumbBrush"]),
        ("Keyword", ["SqlKeywordBrush"]),
        ("String", ["SqlStringBrush"]),
        ("Comment", ["SqlCommentBrush"]),
        ("Function", ["SqlFunctionBrush"]),
        ("Operator", ["SqlOperatorBrush"])
    ];

    internal static IReadOnlyList<ShellPalette> Load(string folder)
    {
        var themes = new Dictionary<string, ShellPalette>(StringComparer.OrdinalIgnoreCase);
        if (!Directory.Exists(folder))
            return [];
        foreach (var path in Directory.EnumerateFiles(folder, "*.json").Order(StringComparer.Ordinal))
        {
            try
            {
                var palette = Read(path);
                if (!themes.TryAdd(palette.Name, palette))
                    throw new FormatException($"Duplicate theme name '{palette.Name}'.");
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or FormatException)
            {
                Console.Error.WriteLine($"Could not load TSDM theme '{path}': {ex.Message}");
            }
        }

        return themes.Values.OrderBy(theme => theme.Name switch { "Light" => 0, "Dark" => 1, _ => 2 })
            .ThenBy(theme => theme.Name, StringComparer.OrdinalIgnoreCase).ToArray();
    }

    private static ShellPalette Read(string path)
    {
        using var input = File.OpenRead(path);
        var values = JsonSerializer.Deserialize<Dictionary<string, string>>(input);
        var name = Required(values, "Name").Trim();
        var baseVariant = Required(values, "Base") switch
        {
            "Light" => ThemeVariant.Light,
            "Dark" => ThemeVariant.Dark,
            _ => throw new FormatException("Base must be Light or Dark.")
        };

        if (name.Length == 0 || name.Equals("Use system setting", StringComparison.OrdinalIgnoreCase) ||
            name.Equals(ThemeVariant.Default.Key.ToString(), StringComparison.OrdinalIgnoreCase) ||
            (name.Equals("Light", StringComparison.OrdinalIgnoreCase) && (name != "Light" || baseVariant != ThemeVariant.Light)) ||
            (name.Equals("Dark", StringComparison.OrdinalIgnoreCase) && (name != "Dark" || baseVariant != ThemeVariant.Dark)))
            throw new FormatException($"Invalid theme name or base: '{name}'.");

        var variant = name == baseVariant.Key.ToString() ? baseVariant : new ThemeVariant(name, baseVariant);
        var resources = new ResourceDictionary();
        foreach (var (role, keys) in BrushKeys)
        {
            if (!Color.TryParse(Required(values, role), out var color))
                throw new FormatException($"Invalid color for '{role}'.");
            var brush = new SolidColorBrush(color).ToImmutable();
            foreach (var key in keys)
                resources.Add(key, brush);
            if (role == "Accent")
                resources.Add("SystemAccentColor", color);
        }
        return new ShellPalette(name, variant, resources);
    }

    private static string Required(Dictionary<string, string>? values, string key) =>
        values != null && values.TryGetValue(key, out var value) && !string.IsNullOrWhiteSpace(value)
            ? value : throw new FormatException($"Missing theme property '{key}'.");
}
