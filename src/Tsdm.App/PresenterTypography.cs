using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Tsdm.Core;

namespace Tsdm.App;

internal sealed record PresenterFont(FontFamily Family, double Size);

internal sealed class PresenterTypography
{
    private readonly Application _application;
    private ResourceDictionary? _overrides;

    internal PresenterTypography(Application application) => _application = application;

    internal static PresenterFont? EditorFont => FindFont("PresenterEditorFont");

    internal static PresenterFont? EnvironmentFont => FindFont("PresenterEnvironmentFont");

    private static PresenterFont? FindFont(string key) =>
        Application.Current?.TryGetResource(key, null, out var value) == true ? value as PresenterFont : null;

    internal void Apply(PresenterSettings? settings)
    {
        if (_overrides != null)
            _application.Resources.MergedDictionaries.Remove(_overrides);
        _overrides = null;

        if (settings == null)
            return;

        var environment = ResolveFont(settings.EnvironmentFontFamily, settings.EnvironmentFontSize, "UiFont", "Selawik");
        var editor = ResolveFont(settings.EditorFontFamily, settings.EditorFontSize, "EditorFont", "Cascadia Mono");

        _overrides = new ResourceDictionary
        {
            ["UiFont"] = environment.Family,
            ["UiFontSize"] = environment.Size,
            ["ContentControlThemeFontFamily"] = environment.Family,
            ["ControlContentThemeFontSize"] = environment.Size,
            ["DockFontSizeNormal"] = environment.Size,
            ["EditorFont"] = editor.Family,
            ["EditorFontSize"] = editor.Size,
            ["PresenterEnvironmentFont"] = environment,
            ["PresenterEditorFont"] = editor
        };
        _application.Resources.MergedDictionaries.Add(_overrides);
    }

    private PresenterFont ResolveFont(string family, int points, string resourceKey, string defaultFamily)
    {
        var font = string.Equals(family, defaultFamily, StringComparison.OrdinalIgnoreCase) &&
                   _application.TryGetResource(resourceKey, null, out var value) && value is FontFamily embedded
            ? embedded : new FontFamily(family);
        return new PresenterFont(font, FontsAndColorsCatalog.PointsToDips(points));
    }
}
