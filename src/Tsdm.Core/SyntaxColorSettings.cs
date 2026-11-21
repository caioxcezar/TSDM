namespace Tsdm.Core;

/// <summary>Per-theme syntax color override stored in <see cref="SettingsStore"/> for
/// Environment ▸ Fonts and Colors (DLG-010 §5, QE-002 §5).</summary>
/// <param name="Foreground">Hex color string (for example <c>#800080</c>), or null to use the theme default.</param>
/// <param name="Background">Hex color string, or null to use the theme default.</param>
/// <param name="Bold">True for bold, false for normal, or null to use the theme default.</param>
public sealed record SyntaxColorOverride(string? Foreground = null, string? Background = null, bool? Bold = null);
