using System.Globalization;
using System.Xml.Linq;
using Avalonia;
using Avalonia.Media;
using Avalonia.Platform;

namespace Tsdm.App;

/// <summary>Loads bundled SVG icon assets into Avalonia <see cref="DrawingImage"/> instances with
/// light/dark color mapping via <see cref="ObjectExplorerIconPalette"/>.</summary>
internal static class SvgIconLoader
{
    public static IImage Load(Uri uri, double frameSize, bool dark)
    {
        using var stream = AssetLoader.Open(uri);
        var root = XElement.Load(stream);
        var group = new DrawingGroup();

        // Keep an explicit coordinate frame so every icon aligns uniformly.
        group.Children.Add(new GeometryDrawing
        {
            Geometry = new RectangleGeometry(new Rect(0, 0, frameSize, frameSize)),
            Brush = new SolidColorBrush(default)
        });

        var clips = root.Descendants(root.Name.Namespace + "clipPath")
            .Where(clip => clip.Attribute("id") != null)
            .ToDictionary(clip => (string)clip.Attribute("id")!, ClipGeometry, StringComparer.Ordinal);
        var style = new SvgStyle(
            dark,
            ParseLineCap((string?)root.Attribute("stroke-linecap")),
            ParseLineJoin((string?)root.Attribute("stroke-linejoin")));
        AddChildren(group, root, style, clips);
        return new DrawingImage(group);
    }

    private sealed record SvgStyle(bool Dark, PenLineCap LineCap, PenLineJoin LineJoin);

    private static void AddChildren(DrawingGroup target, XElement parent, SvgStyle style, IReadOnlyDictionary<string, Geometry> clips)
    {
        foreach (var element in parent.Elements())
        {
            switch (element.Name.LocalName)
            {
                case "g":
                    var child = new DrawingGroup();
                    if (ParseClipReference((string?)element.Attribute("clip-path")) is { } id && clips.TryGetValue(id, out var clip))
                        child.ClipGeometry = clip;
                    AddChildren(child, element, style, clips);
                    target.Children.Add(child);
                    break;
                case "path" or "rect" or "circle" when ShapeGeometry(element) is { } geometry:
                    target.Children.Add(new GeometryDrawing
                    {
                        Geometry = geometry,
                        Brush = ParseBrush((string?)element.Attribute("fill"), style.Dark),
                        Pen = ParsePen(element, style)
                    });
                    break;
            }
        }
    }

    private static Geometry ClipGeometry(XElement clipPath)
    {
        var geometries = clipPath.Elements().Select(ShapeGeometry).OfType<Geometry>().ToArray();
        if (geometries.Length == 1)
            return geometries[0];
        var group = new GeometryGroup { FillRule = FillRule.NonZero };
        foreach (var geometry in geometries)
            group.Children.Add(geometry);
        return group;
    }

    private static string? ParseClipReference(string? value) =>
        value is { Length: > 6 } && value.StartsWith("url(#", StringComparison.Ordinal) && value.EndsWith(')')
            ? value[5..^1]
            : null;

    private static Geometry? ShapeGeometry(XElement element)
    {
        switch (element.Name.LocalName)
        {
            case "path":
                var data = (string?)element.Attribute("d");
                return string.IsNullOrWhiteSpace(data) ? null : Geometry.Parse(data);
            case "rect":
                var radius = ParseDouble((string?)element.Attribute("rx"));
                return new RectangleGeometry(new Rect(
                    ParseDouble((string?)element.Attribute("x")),
                    ParseDouble((string?)element.Attribute("y")),
                    ParseDouble((string?)element.Attribute("width")),
                    ParseDouble((string?)element.Attribute("height"))), radius, radius);
            case "circle":
                var r = ParseDouble((string?)element.Attribute("r"));
                return new EllipseGeometry(new Rect(
                    ParseDouble((string?)element.Attribute("cx")) - r,
                    ParseDouble((string?)element.Attribute("cy")) - r,
                    2 * r,
                    2 * r));
            default:
                return null;
        }
    }

    private static IBrush? ParseBrush(string? value, bool dark) =>
        string.IsNullOrWhiteSpace(value) || string.Equals(value, "none", StringComparison.OrdinalIgnoreCase)
            ? null
            : new SolidColorBrush(ObjectExplorerIconPalette.Resolve(value, dark));

    private static Pen? ParsePen(XElement element, SvgStyle style)
    {
        var stroke = ParseBrush((string?)element.Attribute("stroke"), style.Dark);
        if (stroke == null)
            return null;
        var thickness = ParseDouble((string?)element.Attribute("stroke-width"), 1.0);
        return new Pen(
            stroke,
            thickness,
            lineCap: ParseLineCap((string?)element.Attribute("stroke-linecap"), style.LineCap),
            lineJoin: ParseLineJoin((string?)element.Attribute("stroke-linejoin"), style.LineJoin));
    }

    private static double ParseDouble(string? value, double fallback = 0) =>
        double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var parsed) ? parsed : fallback;

    private static PenLineCap ParseLineCap(string? value, PenLineCap fallback = PenLineCap.Flat) => value switch
    {
        "round" => PenLineCap.Round,
        "square" => PenLineCap.Square,
        "butt" => PenLineCap.Flat,
        _ => fallback
    };

    private static PenLineJoin ParseLineJoin(string? value, PenLineJoin fallback = PenLineJoin.Miter) => value switch
    {
        "round" => PenLineJoin.Round,
        "bevel" => PenLineJoin.Bevel,
        "miter" => PenLineJoin.Miter,
        _ => fallback
    };
}
