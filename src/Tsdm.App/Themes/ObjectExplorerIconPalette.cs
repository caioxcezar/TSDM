using Avalonia.Media;
using Avalonia.Styling;

namespace Tsdm.App;

/// <summary>
/// Maps the light colors used in the bundled Object Explorer SVG sources to their dark-theme
/// counterparts (OE-003 §4). Every color an icon uses must appear here so both variants exist.
/// </summary>
internal static class ObjectExplorerIconPalette
{
    /// <summary>Light source color → dark variant color.</summary>
    internal static readonly IReadOnlyDictionary<string, string> LightToDark =
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            // Outlines and line art.
            ["#3d4659"] = "#c5ccdb", // ink
            ["#5f677a"] = "#a3abbd", // secondary ink, neutral badges
            ["#1f5fb4"] = "#6fa8f0", // data (databases, tables, indexes)
            ["#8a5a12"] = "#e0b66a", // folders
            ["#8c6100"] = "#f0c24a", // keys, triggers, padlock
            ["#7140ad"] = "#c3a2f0", // code (procedures, functions)
            ["#12707a"] = "#5cc8d2", // security and types
            ["#1d7a43"] = "#5fd08f", // running, restoring, check
            ["#c0272f"] = "#ff7b7f", // offline, disabled, stopped, error
            // Body fills.
            ["#ffffff"] = "#1b1d24", // paper; also the knocked-out glyph inside badges
            ["#e8ecf2"] = "#3a3f4e",
            ["#d6e6fa"] = "#24426a",
            ["#f3d9a4"] = "#6b5326",
            ["#f6d36b"] = "#7a5d10",
            ["#e7dcf7"] = "#43315f",
            ["#cdecef"] = "#1d4a50",
            // Warning badge: amber plate with a dark mark in both themes.
            ["#e3a300"] = "#f2c94c",
            ["#1b1d24"] = "#1b1d24",
        };

    /// <summary>Returns true for themes whose base variant is dark, including custom themes.</summary>
    internal static bool IsDark(ThemeVariant? variant)
    {
        for (var current = variant; current != null; current = current.InheritVariant)
        {
            if (current == ThemeVariant.Dark)
                return true;
            if (current == ThemeVariant.Light)
                return false;
        }

        return false;
    }

    internal static Color Resolve(string value, bool dark)
    {
        if (dark && LightToDark.TryGetValue(value, out var mapped))
            return Color.Parse(mapped);
        return Color.Parse(value);
    }
}
