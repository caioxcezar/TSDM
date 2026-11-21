using System.Xml.Linq;
using Avalonia;
using Avalonia.Media;
using Avalonia.Platform;
using Avalonia.Styling;
using AvaloniaEdit.Highlighting;
using AvaloniaEdit.Highlighting.Xshd;

namespace Tsdm.App;

/// <summary>Loads an editor syntax definition from <c>Assets/Editor</c> with each named color
/// replaced by the theme palette's <c>Sql&lt;name&gt;Brush</c> for <paramref name="variant"/>.</summary>
internal static class EditorHighlighting
{
    public static IHighlightingDefinition Load(string asset, ThemeVariant? variant)
    {
        using var stream = AssetLoader.Open(new Uri($"avares://Tsdm.App/Assets/Editor/{asset}"));
        var definition = XDocument.Load(stream);
        var resources = Application.Current!;
        foreach (var color in definition.Root!.Elements(definition.Root.Name.Namespace + "Color"))
        {
            var key = $"Sql{color.Attribute("name")!.Value}Brush";
            for (ThemeVariant? current = variant ?? ThemeVariant.Light; current != null; current = current.InheritVariant)
            {
                if (resources.TryGetResource(key, current, out var value) && value is ISolidColorBrush brush)
                {
                    color.SetAttributeValue("foreground", brush.Color.ToString());
                    break;
                }
            }
        }

        using var reader = definition.CreateReader();
        return HighlightingLoader.Load(reader, HighlightingManager.Instance);
    }
}
