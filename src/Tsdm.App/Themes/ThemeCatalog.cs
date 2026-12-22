using System.Globalization;
using Tsdm.Core;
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
            "MenuFlyoutItemForeground", "MenuFlyoutItemForegroundPointerOver", "MenuFlyoutItemForegroundPressed",
            "SqlNumberBrush", "SqlPlainTextBrush", "SqlQuotedIdentifierBrush", "SqlVariableBrush"]),
        ("Accent", ["AccentBrush", "DockTabActiveIndicatorBrush", "DockTargetIndicatorBrush",
            "DockSplitterHoverBrush", "DockSplitterDragBrush"]),
        ("Selection", ["SelectionBrush", "DockTabActiveBackgroundBrush", "DockChromeButtonPressedBackgroundBrush",
            "DockSurfaceHeaderActiveBrush", "TreeViewItemBackgroundSelected", "TreeViewItemBackgroundSelectedPointerOver",
            "MenuFlyoutItemBackgroundPressed"]),
        ("Hover", ["HoverBrush", "DockTabHoverBackgroundBrush", "DockChromeButtonHoverBackgroundBrush",
            "MenuFlyoutItemBackgroundPointerOver", "TreeViewItemBackgroundPointerOver", "EditorCurrentLineBrush"]),
        ("ScrollThumb", ["ScrollThumbBrush"]),
        ("Keyword", ["SqlKeywordBrush"]),
        ("String", ["SqlStringBrush"]),
        ("Comment", ["SqlCommentBrush"]),
        ("Function", ["SqlFunctionBrush"]),
        ("Operator", ["SqlOperatorBrush"]),
        ("SystemObject", ["SqlSystemObjectBrush"]),
        ("StoredProcedure", ["SqlStoredProcedureBrush"]),
        ("TemplateParameter", ["SqlTemplateParameterBrush", "SqlLineNumberBrush"])
    ];

    private const string LabelPrefix = "PaletteLabel";

    /// <summary>ResX key for a palette's label (<c>PaletteLabel&lt;Name&gt;</c>), or null for a palette
    /// dropped into the folder without one; such palettes are listed by their <c>Name</c>.</summary>
    internal static string? LabelKey(string name) =>
        DesktopApp.AppStrings.GetString(LabelPrefix + name, CultureInfo.InvariantCulture) != null ? LabelPrefix + name : null;

    /// <summary>The Light or Dark base a theme sits on (SH-001 §7). Tinted themes inherit it;
    /// Default (Use system setting) stays Default.</summary>
    internal static ThemeVariant BaseVariant(ThemeVariant? variant)
    {
        for (var current = variant; current != null; current = current.InheritVariant)
        {
            if (current == ThemeVariant.Light || current == ThemeVariant.Dark)
                return current;
        }
        return ThemeVariant.Default;
    }

    /// <summary>Name Fonts and Colors stores colors under (DLG-010: "the &lt;Light|Dark&gt; theme").</summary>
    internal static string BaseName(ThemeVariant? variant) =>
        BaseVariant(variant) == ThemeVariant.Dark ? "Dark" : "Light";

    internal static string UserPalettesFolder(AppPaths paths) =>
        Path.Combine(paths.Config, "Themes", "Palettes");

    internal static IReadOnlyList<ShellPalette> Load(string folder, Localizer? language = null, Action<string>? reportError = null) =>
        Load([folder], language, reportError);

    internal static IReadOnlyList<ShellPalette> Load(IEnumerable<string> folders, Localizer? language = null,
        Action<string>? reportError = null, IEnumerable<string>? reservedNames = null)
    {
        language ??= new Localizer(CultureInfo.CurrentUICulture, viewResources: DesktopApp.AppStrings);
        reportError ??= Console.Error.WriteLine;
        var themes = new Dictionary<string, ShellPalette>(StringComparer.OrdinalIgnoreCase);
        var reserved = new HashSet<string>(reservedNames ?? [], StringComparer.OrdinalIgnoreCase);
        var seenFolders = new HashSet<string>(OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal);
        foreach (var folder in folders)
        {
            if (string.IsNullOrWhiteSpace(folder))
                continue;
            var fullFolder = Path.GetFullPath(folder);
            if (!seenFolders.Add(fullFolder) || !Directory.Exists(fullFolder))
                continue;
            string[] files;
            try
            {
                files = Directory.EnumerateFiles(fullFolder, "*.json").Order(StringComparer.Ordinal).ToArray();
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                reportError(language.Format("ThemeLoadError", fullFolder, ex.Message));
                continue;
            }
            foreach (var path in files)
            {
                try
                {
                    var palette = Read(path, language);
                    if (reserved.Contains(palette.Name) || !themes.TryAdd(palette.Name, palette))
                        throw new FormatException(language.Format("ThemeDuplicate", palette.Name));
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or FormatException)
                {
                    reportError(language.Format("ThemeLoadError", path, ex.Message));
                }
            }
        }

        return themes.Values.OrderBy(theme => theme.Name switch { "Light" => 0, "Dark" => 1, _ => 2 })
            .ThenBy(theme => theme.Name, StringComparer.OrdinalIgnoreCase).ToArray();
    }

    private static ShellPalette Read(string path, Localizer language)
    {
        using var input = File.OpenRead(path);
        var values = JsonSerializer.Deserialize<Dictionary<string, string>>(input);
        var name = Required(values, "Name", language).Trim();
        var baseVariant = Required(values, "Base", language) switch
        {
            "Light" => ThemeVariant.Light,
            "Dark" => ThemeVariant.Dark,
            _ => throw new FormatException(language["ThemeBaseInvalid"])
        };

        if (name.Length == 0 || name.Equals(DesktopApp.AppStrings.GetString("SystemTheme", CultureInfo.InvariantCulture), StringComparison.OrdinalIgnoreCase) ||
            name.Equals(ThemeVariant.Default.Key.ToString(), StringComparison.OrdinalIgnoreCase) ||
            (name.Equals("Light", StringComparison.OrdinalIgnoreCase) && (name != "Light" || baseVariant != ThemeVariant.Light)) ||
            (name.Equals("Dark", StringComparison.OrdinalIgnoreCase) && (name != "Dark" || baseVariant != ThemeVariant.Dark)))
            throw new FormatException(language.Format("ThemeNameInvalid", name));

        var variant = name == baseVariant.Key.ToString() ? baseVariant : new ThemeVariant(name, baseVariant);
        var resources = new ResourceDictionary();
        foreach (var (role, keys) in BrushKeys)
        {
            if (role is "SystemObject" or "StoredProcedure" or "TemplateParameter" && !values!.ContainsKey(role))
                continue;
            if (!Color.TryParse(Required(values, role, language), out var color))
                throw new FormatException(language.Format("ThemeColorInvalid", role));
            var brush = new SolidColorBrush(color).ToImmutable();
            foreach (var key in keys)
                resources.Add(key, brush);
            if (role == "Accent")
                resources.Add("SystemAccentColor", color);
        }
        return new ShellPalette(name, variant, resources);
    }

    private static string Required(Dictionary<string, string>? values, string key, Localizer language) =>
        values != null && values.TryGetValue(key, out var value) && !string.IsNullOrWhiteSpace(value)
            ? value : throw new FormatException(language.Format("ThemePropertyMissing", key));
}
