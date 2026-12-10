namespace Tsdm.Core;

public sealed record ModernConnectionColorPreset(string Id, string ResourceKey, string? HexColor);

/// <summary>Preset connection colors for the modern connection dialog (P2-017 §5, D-CONNECT-COLOR).</summary>
public static class ModernConnectionColorCatalog
{
    public const string DefaultId = "Default";
    public const string RedHex = "#D13438";
    public const string GreenHex = "#107C10";
    public const string BlueHex = "#0078D4";
    public const string YellowHex = "#FFB900";
    public const string OrangeHex = "#FF8C00";

    public static IReadOnlyList<ModernConnectionColorPreset> Presets { get; } =
    [
        new(DefaultId, "ConnectionDefaultValue", null),
        new("Red", "ModernConnectColorRed", RedHex),
        new("Green", "ModernConnectColorGreen", GreenHex),
        new("Blue", "ModernConnectColorBlue", BlueHex),
        new("Yellow", "ModernConnectColorYellow", YellowHex),
        new("Orange", "ModernConnectColorOrange", OrangeHex)
    ];

    public static ModernConnectionColorPreset? FindPresetByHex(string? hexColor)
    {
        var normalized = ConnectionProfile.NormalizeCustomColor(hexColor);
        if (normalized == null)
            return Presets[0];
        return Presets.FirstOrDefault(preset =>
            preset.HexColor != null && string.Equals(preset.HexColor, normalized, StringComparison.OrdinalIgnoreCase));
    }
}
