using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using System.Xml.Linq;
using Avalonia;
using Avalonia.Media;
using Avalonia.Platform;
using Tsdm.Core;

namespace Tsdm.App;

public static class ObjectExplorerIconAssets
{
    private static readonly ConcurrentDictionary<string, IImage> Images = new(StringComparer.Ordinal);

    public static Uri For(ObjectExplorerNodeKind kind) =>
        ForKey(ObjectExplorerIcons.KeyFor(kind));

    public static Uri ForKey(string? iconKey)
    {
        var normalized = NormalizeKey(iconKey);
        return new Uri($"avares://Tsdm.App/Assets/ObjectExplorer/{normalized}.svg");
    }

    internal static IImage ImageFor(ObjectExplorerNodeKind kind) =>
        ImageForKey(ObjectExplorerIcons.KeyFor(kind));

    internal static IImage ImageForKey(string? iconKey) =>
        Images.GetOrAdd(NormalizeKey(iconKey), LoadImage);

    private static string NormalizeKey(string? iconKey)
    {
        if (ObjectExplorerIcons.IsKnownKey(iconKey))
            return iconKey!;

        Trace.TraceWarning("Unknown Object Explorer icon key '{0}'; falling back to '{1}'.", iconKey, ObjectExplorerIcons.FallbackKey);
        return ObjectExplorerIcons.FallbackKey;
    }

    private static IImage LoadImage(string iconKey)
    {
        using var stream = AssetLoader.Open(new Uri($"avares://Tsdm.App/Assets/ObjectExplorer/{iconKey}.svg"));
        var root = XElement.Load(stream);
        var ns = root.Name.Namespace;
        var group = new DrawingGroup();

        // Keep an explicit 16x16 coordinate frame so every icon aligns uniformly in trees and menus.
        group.Children.Add(new GeometryDrawing
        {
            Geometry = new RectangleGeometry(new Rect(0, 0, 16, 16)),
            Brush = new SolidColorBrush(default)
        });

        var lineCap = ParseLineCap((string?)root.Attribute("stroke-linecap"));
        var lineJoin = ParseLineJoin((string?)root.Attribute("stroke-linejoin"));

        foreach (var element in root.Descendants())
        {
            var localName = element.Name.LocalName;
            if (localName == "path")
            {
                var data = (string?)element.Attribute("d");
                if (string.IsNullOrWhiteSpace(data))
                    continue;
                group.Children.Add(new GeometryDrawing
                {
                    Geometry = Geometry.Parse(data),
                    Brush = ParseBrush((string?)element.Attribute("fill")),
                    Pen = ParsePen(element, lineCap, lineJoin)
                });
            }
            else if (localName == "rect")
            {
                var x = ParseDouble((string?)element.Attribute("x"));
                var y = ParseDouble((string?)element.Attribute("y"));
                var width = ParseDouble((string?)element.Attribute("width"));
                var height = ParseDouble((string?)element.Attribute("height"));
                var radius = ParseDouble((string?)element.Attribute("rx"));
                group.Children.Add(new GeometryDrawing
                {
                    Geometry = new RectangleGeometry(new Rect(x, y, width, height), radius, radius),
                    Brush = ParseBrush((string?)element.Attribute("fill")),
                    Pen = ParsePen(element, lineCap, lineJoin)
                });
            }
        }

        return new DrawingImage(group);
    }

    private static IBrush? ParseBrush(string? value) =>
        string.IsNullOrWhiteSpace(value) || string.Equals(value, "none", StringComparison.OrdinalIgnoreCase)
            ? null
            : new SolidColorBrush(Color.Parse(value));

    private static Pen? ParsePen(XElement element, PenLineCap defaultCap, PenLineJoin defaultJoin)
    {
        var stroke = ParseBrush((string?)element.Attribute("stroke"));
        if (stroke == null)
            return null;
        var thickness = ParseDouble((string?)element.Attribute("stroke-width"), 1.0);
        return new Pen(
            stroke,
            thickness,
            lineCap: ParseLineCap((string?)element.Attribute("stroke-linecap"), defaultCap),
            lineJoin: ParseLineJoin((string?)element.Attribute("stroke-linejoin"), defaultJoin));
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
