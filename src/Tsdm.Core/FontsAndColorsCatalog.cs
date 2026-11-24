using System.Globalization;

namespace Tsdm.Core;

/// <summary>A single display item shown in Environment ▸ Fonts and Colors (DLG-010 §5).</summary>
public sealed record FontsAndColorsDisplayItem(
    string Key,
    string LabelKey,
    string? DefaultForegroundResourceKey,
    string? DefaultBackgroundResourceKey,
    bool SupportsForeground = true,
    bool SupportsBackground = true,
    bool SupportsBold = true);

/// <summary>A "Show settings for" category in Environment ▸ Fonts and Colors (DLG-010 §5).</summary>
public sealed record FontsAndColorsCategory(
    string Id,
    string LabelKey,
    string DefaultFontFamily,
    int DefaultFontSize,
    IReadOnlyList<FontsAndColorsDisplayItem> DisplayItems);

/// <summary>A named color swatch offered in the Fonts and Colors swatch drop-down.</summary>
public sealed record FontsAndColorsSwatch(string NameKey, string Hex);

/// <summary>Catalog, persistence helpers, and reset logic for Environment ▸ Fonts and Colors
/// (DLG-010 §5, §7).</summary>
public static class FontsAndColorsCatalog
{
    public const string SettingPrefix = "environment.fontsAndColors.";
    public const string TextEditorId = "textEditor";
    public const string PrinterId = "printer";
    public const string AllTextToolWindowsId = "allTextToolWindows";
    public const string OutputWindowId = "outputWindow";
    public const string GridResultsId = "gridResults";
    public const string TextResultsId = "textResults";

    public const string DefaultMonospaceFontFamily = "Cascadia Mono";
    public const string DefaultUiFontFamily = "Selawik";
    public const int DefaultEditorFontSize = 10;
    public const int DefaultGridFontSize = 9;
    public const int MinFontSize = 6;
    public const int MaxFontSize = 24;

    /// <summary>Sample text rendered in the Preview column (DLG-010 §5, options capture).</summary>
    public const string PreviewSampleText = "ij = I::oO(0xB81l);";

    public static IReadOnlyList<int> FontSizes { get; } =
        Enumerable.Range(MinFontSize, MaxFontSize - MinFontSize + 1).ToArray();

    /// <summary>Standard palette swatches shown in Foreground / Background pickers.</summary>
    public static IReadOnlyList<FontsAndColorsSwatch> Swatches { get; } =
    [
        new("ColorBlack", "#000000"),
        new("ColorWhite", "#FFFFFF"),
        new("ColorMaroon", "#800000"),
        new("ColorDarkGreen", "#006400"),
        new("ColorOlive", "#808000"),
        new("ColorNavy", "#000080"),
        new("ColorPurple", "#800080"),
        new("ColorTeal", "#008080"),
        new("ColorSilver", "#C0C0C0"),
        new("ColorGray", "#808080"),
        new("ColorRed", "#FF0000"),
        new("ColorGreen", "#008000"),
        new("ColorYellow", "#FFFF00"),
        new("ColorBlue", "#0000FF"),
        new("ColorMagenta", "#FF00FF"),
        new("ColorCyan", "#00FFFF"),
        new("ColorCornflowerBlue", "#6495ED"),
        new("ColorCoral", "#FF7F50"),
        new("ColorLightYellow", "#FFFFE1"),
        new("ColorDarkSlate", "#1F1F23")
    ];

    public static FontsAndColorsCategory TextEditor { get; } = new(
        TextEditorId,
        "FontsColorsCategoryTextEditor",
        DefaultMonospaceFontFamily,
        DefaultEditorFontSize,
        [
            new("PlainText", "FontsColorsItemPlainText", "SqlPlainTextBrush", "SurfaceBrush"),
            new("SelectedText", "FontsColorsItemSelectedText", "TextBrush", "SelectionBrush", SupportsBold: false),
            new("InactiveSelectedText", "FontsColorsItemInactiveSelectedText", "TextBrush", "HoverBrush", SupportsBold: false),
            new("IndicatorMargin", "FontsColorsItemIndicatorMargin", null, "ShellBrush", SupportsForeground: false, SupportsBold: false),
            new("LineNumber", "FontsColorsItemLineNumber", "SqlLineNumberBrush", "SurfaceBrush"),
            new("VisibleWhiteSpace", "FontsColorsItemVisibleWhiteSpace", "PropertyGridReadOnlyBrush", "SurfaceBrush"),
            new("ActiveStatement", "FontsColorsItemActiveStatement", "TextBrush", "WarningBannerBackgroundBrush"),
            new("Comment", "FontsColorsItemComment", "SqlCommentBrush", "SurfaceBrush"),
            new("Keyword", "FontsColorsItemKeyword", "SqlKeywordBrush", "SurfaceBrush"),
            new("Number", "FontsColorsItemNumber", "SqlNumberBrush", "SurfaceBrush"),
            new("Operator", "FontsColorsItemOperator", "SqlOperatorBrush", "SurfaceBrush"),
            new("String", "FontsColorsItemString", "SqlStringBrush", "SurfaceBrush"),
            new("Function", "FontsColorsItemSqlSystemFunction", "SqlFunctionBrush", "SurfaceBrush"),
            new("StoredProcedure", "FontsColorsItemSqlStoredProcedure", "SqlStoredProcedureBrush", "SurfaceBrush"),
            new("SystemObject", "FontsColorsItemSqlSystemTable", "SqlSystemObjectBrush", "SurfaceBrush"),
            new("QuotedIdentifier", "FontsColorsItemQuotedIdentifier", "SqlQuotedIdentifierBrush", "SurfaceBrush"),
            new("Variable", "FontsColorsItemVariable", "SqlVariableBrush", "SurfaceBrush"),
            new("SqlCmdCommand", "FontsColorsItemSqlCmdCommand", "SqlCmdForegroundBrush", "SqlCmdBackgroundBrush"),
            new("TemplateParameter", "FontsColorsItemTemplateParameter", "SqlTemplateParameterBrush", "SurfaceBrush")
        ]);

    public static FontsAndColorsCategory Printer { get; } = new(
        PrinterId,
        "FontsColorsCategoryPrinter",
        DefaultMonospaceFontFamily,
        DefaultEditorFontSize,
        [
            new("PlainText", "FontsColorsItemPlainText", "TextBrush", "SurfaceBrush"),
            new("Comment", "FontsColorsItemComment", "SqlCommentBrush", "SurfaceBrush"),
            new("Keyword", "FontsColorsItemKeyword", "SqlKeywordBrush", "SurfaceBrush"),
            new("String", "FontsColorsItemString", "SqlStringBrush", "SurfaceBrush")
        ]);

    public static FontsAndColorsCategory AllTextToolWindows { get; } = new(
        AllTextToolWindowsId,
        "FontsColorsCategoryAllTextToolWindows",
        DefaultMonospaceFontFamily,
        DefaultEditorFontSize,
        [
            new("PlainText", "FontsColorsItemPlainText", "TextBrush", "SurfaceBrush"),
            new("SelectedText", "FontsColorsItemSelectedText", "TextBrush", "SelectionBrush", SupportsBold: false)
        ]);

    public static FontsAndColorsCategory OutputWindow { get; } = new(
        OutputWindowId,
        "FontsColorsCategoryOutputWindow",
        DefaultMonospaceFontFamily,
        DefaultEditorFontSize,
        [
            new("PlainText", "FontsColorsItemPlainText", "TextBrush", "SurfaceBrush"),
            new("SelectedText", "FontsColorsItemSelectedText", "TextBrush", "SelectionBrush", SupportsBold: false),
            new("Error", "FontsColorsItemError", "QueryMessageErrorBrush", "SurfaceBrush")
        ]);

    public static FontsAndColorsCategory GridResults { get; } = new(
        GridResultsId,
        "FontsColorsCategoryGridResults",
        DefaultUiFontFamily,
        DefaultGridFontSize,
        [
            new("PlainText", "FontsColorsItemPlainText", "TextBrush", "SurfaceBrush"),
            new("NullCell", "FontsColorsItemNullValue", "TextBrush", "NullCellBrush"),
            new("Hyperlink", "FontsColorsItemHyperlink", "LinkCellBrush", "SurfaceBrush")
        ]);

    public static FontsAndColorsCategory TextResults { get; } = new(
        TextResultsId,
        "FontsColorsCategoryTextResults",
        DefaultMonospaceFontFamily,
        DefaultEditorFontSize,
        [
            new("PlainText", "FontsColorsItemPlainText", "TextBrush", "SurfaceBrush"),
            new("SelectedText", "FontsColorsItemSelectedText", "TextBrush", "SelectionBrush", SupportsBold: false),
            new("Error", "FontsColorsItemError", "QueryMessageErrorBrush", "SurfaceBrush")
        ]);

    public static IReadOnlyList<FontsAndColorsCategory> Categories { get; } =
    [
        TextEditor,
        Printer,
        AllTextToolWindows,
        OutputWindow,
        GridResults,
        TextResults
    ];

    public static FontsAndColorsCategory FindCategory(string? id) =>
        Categories.FirstOrDefault(category => string.Equals(category.Id, id, StringComparison.OrdinalIgnoreCase))
        ?? TextEditor;

    /// <summary>Converts a point size (6–24 pt) to Avalonia DIPs (96 DPI).</summary>
    public static double PointsToDips(int points) =>
        Math.Clamp(points, MinFontSize, MaxFontSize) * 96.0 / 72.0;

    /// <summary>Returns the configured font family for <paramref name="category"/>, or its default.</summary>
    public static string GetEffectiveFontFamily(SettingsStore? settings, FontsAndColorsCategory category)
    {
        ArgumentNullException.ThrowIfNull(category);
        if (settings == null)
            return category.DefaultFontFamily;

        var configured = settings.Get(SettingsStore.FontsAndColorsFontFamily(category.Id));
        return string.IsNullOrWhiteSpace(configured) ? category.DefaultFontFamily : configured.Trim();
    }

    /// <summary>Returns the non-default font family override for <paramref name="category"/>, or null when using default.</summary>
    public static string? GetCustomFontFamily(SettingsStore? settings, FontsAndColorsCategory category)
    {
        ArgumentNullException.ThrowIfNull(category);
        if (settings == null)
            return null;

        var configured = settings.Get(SettingsStore.FontsAndColorsFontFamily(category.Id));
        if (string.IsNullOrWhiteSpace(configured) ||
            string.Equals(configured.Trim(), category.DefaultFontFamily, StringComparison.OrdinalIgnoreCase))
            return null;

        return configured.Trim();
    }

    /// <summary>Returns the effective font size in points (clamped to 6–24) for <paramref name="category"/>.</summary>
    public static int GetEffectiveFontSize(SettingsStore? settings, FontsAndColorsCategory category)
    {
        ArgumentNullException.ThrowIfNull(category);
        if (settings == null)
            return category.DefaultFontSize;

        var configured = settings.Get(SettingsStore.FontsAndColorsFontSize(category.Id, category.DefaultFontSize));
        return Math.Clamp(configured, MinFontSize, MaxFontSize);
    }

    public static void SetFontFamily(SettingsStore settings, FontsAndColorsCategory category, string? fontFamily)
    {
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(category);
        var trimmed = fontFamily?.Trim() ?? string.Empty;
        var valueToStore = string.IsNullOrEmpty(trimmed) ||
            string.Equals(trimmed, category.DefaultFontFamily, StringComparison.OrdinalIgnoreCase)
            ? string.Empty
            : trimmed;
        settings.Set(SettingsStore.FontsAndColorsFontFamily(category.Id), valueToStore);
    }

    public static void SetFontSize(SettingsStore settings, FontsAndColorsCategory category, int points)
    {
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(category);
        var clamped = Math.Clamp(points, MinFontSize, MaxFontSize);
        settings.Set(SettingsStore.FontsAndColorsFontSize(category.Id, category.DefaultFontSize), clamped);
    }

    public static SyntaxColorOverride? GetColorOverride(SettingsStore? settings, string categoryId, string themeName, string itemKey)
    {
        if (settings == null)
            return null;

        var map = settings.Get(SettingsStore.FontsAndColorsColors(categoryId, themeName));
        foreach (var (key, value) in map)
        {
            if (string.Equals(key, itemKey, StringComparison.OrdinalIgnoreCase))
                return value;
        }
        return null;
    }

    public static void SetColorOverride(SettingsStore settings, string categoryId, string themeName, string itemKey,
        SyntaxColorOverride? value)
    {
        ArgumentNullException.ThrowIfNull(settings);
        var setting = SettingsStore.FontsAndColorsColors(categoryId, themeName);
        var current = settings.Get(setting);
        var next = new Dictionary<string, SyntaxColorOverride>(StringComparer.OrdinalIgnoreCase);
        foreach (var (existingKey, existingValue) in current)
        {
            if (!string.Equals(existingKey, itemKey, StringComparison.OrdinalIgnoreCase))
                next[existingKey] = existingValue;
        }

        if (value is not null && (!string.IsNullOrWhiteSpace(value.Foreground) ||
            !string.IsNullOrWhiteSpace(value.Background) || value.Bold.HasValue))
        {
            next[itemKey] = value;
        }

        settings.Set(setting, next);
    }

    public static bool IsCategoryModified(SettingsStore? settings, FontsAndColorsCategory category, string themeName)
    {
        ArgumentNullException.ThrowIfNull(category);
        if (settings == null)
            return false;

        if (GetCustomFontFamily(settings, category) != null)
            return true;

        if (GetEffectiveFontSize(settings, category) != category.DefaultFontSize)
            return true;

        var colors = settings.Get(SettingsStore.FontsAndColorsColors(category.Id, themeName));
        return colors.Count > 0;
    }

    public static bool IsAnyCategoryModified(SettingsStore? settings, string themeName) =>
        settings != null && Categories.Any(category => IsCategoryModified(settings, category, themeName));

    public static bool HasAnyModification(SettingsStore? settings)
    {
        if (settings == null)
            return false;

        foreach (var category in Categories)
        {
            if (GetCustomFontFamily(settings, category) != null ||
                GetEffectiveFontSize(settings, category) != category.DefaultFontSize)
                return true;
        }

        return settings.HasKeyPrefix(SettingPrefix);
    }

    public static void ResetCategory(SettingsStore settings, FontsAndColorsCategory category, string themeName)
    {
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(category);
        settings.Set(SettingsStore.FontsAndColorsFontFamily(category.Id), string.Empty);
        settings.Set(SettingsStore.FontsAndColorsFontSize(category.Id, category.DefaultFontSize), category.DefaultFontSize);
        settings.Set(SettingsStore.FontsAndColorsColors(category.Id, themeName), []);
    }

    public static void ResetAllCategories(SettingsStore settings, string themeName)
    {
        ArgumentNullException.ThrowIfNull(settings);
        foreach (var category in Categories)
            ResetCategory(settings, category, themeName);
    }

    public static IReadOnlyList<FontsAndColorsDisplayItem> FilterDisplayItems(
        FontsAndColorsCategory category,
        string? query,
        Func<string, string> localize)
    {
        ArgumentNullException.ThrowIfNull(category);
        ArgumentNullException.ThrowIfNull(localize);
        var term = query?.Trim() ?? string.Empty;
        if (term.Length == 0)
            return category.DisplayItems;

        return category.DisplayItems
            .Where(item => localize(item.LabelKey).Contains(term, StringComparison.OrdinalIgnoreCase))
            .ToArray();
    }

    /// <summary>Validates and normalizes a CSS-style hex color (<c>#RGB</c> or <c>#RRGGBB</c>, with
    /// or without leading <c>#</c>) to uppercase <c>#RRGGBB</c>.</summary>
    public static bool TryNormalizeHexColor(string? input, out string normalized)
    {
        normalized = string.Empty;
        if (string.IsNullOrWhiteSpace(input))
            return false;

        var trimmed = input.Trim();
        if (trimmed.StartsWith('#'))
            trimmed = trimmed[1..];

        if (trimmed.Length == 3 && uint.TryParse(trimmed, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out _))
        {
            normalized = string.Create(7, trimmed, static (span, raw) =>
            {
                span[0] = '#';
                span[1] = char.ToUpperInvariant(raw[0]);
                span[2] = char.ToUpperInvariant(raw[0]);
                span[3] = char.ToUpperInvariant(raw[1]);
                span[4] = char.ToUpperInvariant(raw[1]);
                span[5] = char.ToUpperInvariant(raw[2]);
                span[6] = char.ToUpperInvariant(raw[2]);
            });
            return true;
        }

        if (trimmed.Length == 6 && uint.TryParse(trimmed, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out _))
        {
            normalized = "#" + trimmed.ToUpperInvariant();
            return true;
        }

        return false;
    }
}
