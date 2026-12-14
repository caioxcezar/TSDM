using System.Globalization;
using System.Text.Json;
using System.Xml.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Data;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Styling;
using Avalonia.Threading;
using SkiaSharp;
using Tsdm.App;
using Tsdm.Core;
using Xunit;

namespace Tsdm.UiTests;

/// <summary>Checks the final OE-003 artwork itself: palette coverage, contrast and rasterized sharpness.</summary>
public class ObjectExplorerIconArtworkTests
{
    private static readonly double[] Scales = [1.0, 1.5, 2.0];

    // Share of covered pixels that must be fully inked. Grid-aligned 1 px strokes reach well above
    // these values at 100 % and 200 %; the same artwork shifted by half a device pixel falls below them.
    // At 150 % a 1 px stroke spans 1.5 device pixels, so one edge is always blended.
    private static readonly IReadOnlyDictionary<double, double> MinimumSolidShare = new Dictionary<double, double>
    {
        [1.0] = 0.55,
        [1.5] = 0.30,
        [2.0] = 0.65
    };

    // Share of covered pixels that reach 3:1 against the tree background, so every icon keeps a legible outline.
    private const double MinimumOutlineShare = 0.15;

    public static TheoryData<string> IconKeys()
    {
        var data = new TheoryData<string>();
        foreach (var key in Enum.GetValues<ObjectExplorerNodeKind>().Select(ObjectExplorerIcons.KeyFor).Distinct().Order(StringComparer.Ordinal))
            data.Add(key);
        return data;
    }

    [AvaloniaFact]
    public void OE003_4_EveryArtworkColorHasALightAndDarkVariant()
    {
        foreach (var key in IconKeys().Select(row => row.Data))
        {
            foreach (var color in Colors(LoadSvg(key)))
                Assert.True(ObjectExplorerIconPalette.LightToDark.ContainsKey(color), $"{key}: {color} has no dark variant");
        }
    }

    [AvaloniaFact]
    public void OE003_6_LineArtContrastsWithTreeBackgroundsInLightAndDarkThemes()
    {
        var strokes = IconKeys().Select(row => row.Data)
            .SelectMany(key => LoadSvg(key).Descendants().Select(element => (string?)element.Attribute("stroke")))
            .OfType<string>().Where(value => value != "none").Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        Assert.NotEmpty(strokes);

        foreach (var (theme, dark) in new[] { ("Light", false), ("Dark", true) })
        {
            var palette = ReadPalette(theme);
            foreach (var background in new[] { "Surface", "Selection", "Hover" })
            {
                var backgroundColor = Color.Parse(palette[background]);
                foreach (var stroke in strokes)
                {
                    // Badge marks sit on their own plate, not on the tree background.
                    if (IsBadgeMarkColor(stroke))
                        continue;
                    var ratio = Contrast(ObjectExplorerIconPalette.Resolve(stroke, dark), backgroundColor);
                    Assert.True(ratio >= 3.0, $"{theme}: {stroke} on {background} is {ratio:0.00}:1");
                }
            }
        }
    }

    [AvaloniaTheory]
    [MemberData(nameof(IconKeys))]
    public void OE003_6_IconRendersSharplyAt100_150_200PercentInLightAndDarkThemes(string key)
    {
        var svg = LoadSvg(key);
        foreach (var (theme, dark) in new[] { ("Light", false), ("Dark", true) })
        {
            var background = Color.Parse(ReadPalette(theme)["Surface"]);
            foreach (var scale in Scales)
            {
                var (solidShare, inkPixels, visiblePixels) = Measure(svg, dark, scale, 0, background);
                Assert.True(inkPixels > 0, $"{key} {theme} {scale:0.0}x rendered nothing");
                Assert.True(solidShare >= MinimumSolidShare[scale],
                    $"{key} {theme} {scale:0.0}x: only {solidShare:P0} of covered pixels are solid");
                Assert.True(visiblePixels >= inkPixels * MinimumOutlineShare,
                    $"{key} {theme} {scale:0.0}x: only {(double)visiblePixels / inkPixels:P0} of covered pixels stand out from the background");
            }
        }
    }

    [AvaloniaTheory]
    [MemberData(nameof(IconKeys))]
    public void OE003_6_GridAlignedIconIsSharperThanHalfPixelShiftedCopy(string key)
    {
        var svg = LoadSvg(key);
        var background = Color.Parse(ReadPalette("Light")["Surface"]);
        // At 100 % every straight edge sits on a device pixel boundary; round glyphs at 200 % are
        // covered by the absolute threshold in the rendering test above.
        var aligned = Measure(svg, dark: false, 1.0, 0, background).SolidShare;
        var shifted = Measure(svg, dark: false, 1.0, 0.5, background).SolidShare;
        Assert.True(aligned > shifted, $"{key}: aligned {aligned:P0} vs shifted {shifted:P0}");
    }

    [AvaloniaFact]
    public void CaptureIconSheet()
    {
        // Requires TSDM_USE_SKIA=1 so the headless renderer produces pixels.
        var directory = Environment.GetEnvironmentVariable("TSDM_CAPTURE_O13_SCREENSHOTS");
        if (string.IsNullOrWhiteSpace(directory))
            return;
        Directory.CreateDirectory(directory);
        var keys = IconKeys().Select(row => row.Data).ToArray();
        foreach (var (variant, name) in new[] { (ThemeVariant.Light, "light"), (ThemeVariant.Dark, "dark") })
        {
            var rows = new StackPanel { Spacing = 12, Margin = new Thickness(12) };
            foreach (var zoom in Scales)
            {
                var wrap = new WrapPanel { Width = 16 * 24 * 2 };
                foreach (var key in keys)
                {
                    var icon = new ObjectExplorerIconImage { IconKey = key, Width = 16 * zoom, Height = 16 * zoom };
                    wrap.Children.Add(new Border { Padding = new Thickness(4 * zoom), Child = icon });
                }

                rows.Children.Add(new TextBlock { Text = $"{zoom * 100:0} %" });
                rows.Children.Add(wrap);
            }

            var window = new Window
            {
                Width = 16 * 24 * 2 + 24,
                Height = 900,
                RequestedThemeVariant = variant,
                Content = rows
            };
            window[!TemplatedControl.BackgroundProperty] = window.GetResourceObservable("SurfaceBrush").ToBinding();
            window.Show();
            try
            {
                Dispatcher.UIThread.RunJobs();
                window.UpdateLayout();
                Dispatcher.UIThread.RunJobs();
                var size = new PixelSize((int)window.Bounds.Width, (int)rows.DesiredSize.Height);
                using var bitmap = new RenderTargetBitmap(size, new Vector(96, 96));
                bitmap.Render(window);
                bitmap.Save(Path.Combine(directory, $"O-13-icons-{name}.png"), new PngBitmapEncoderOptions());
            }
            finally
            {
                window.Close();
            }
        }
    }

    internal static XElement LoadSvg(string key)
    {
        using var stream = AssetLoader.Open(ObjectExplorerIconAssets.ForKey(key));
        return XElement.Load(stream);
    }

    internal static IReadOnlyDictionary<string, string> ReadPalette(string name)
    {
        var path = Path.Combine(AppContext.BaseDirectory, "Themes", "Palettes", name + ".json");
        return JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(path))!;
    }

    private static IEnumerable<string> Colors(XElement svg) =>
        svg.Descendants().SelectMany(element => new[] { (string?)element.Attribute("fill"), (string?)element.Attribute("stroke") })
            .OfType<string>().Where(value => value.StartsWith('#'));

    // White marks inside badges and the dark warning mark are drawn on badge plates.
    private static bool IsBadgeMarkColor(string color) =>
        color.Equals("#ffffff", StringComparison.OrdinalIgnoreCase) || color.Equals("#1b1d24", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Rasterizes one icon with Skia (the renderer Avalonia uses) at a device scale and returns the share of
    /// covered pixels that are fully inked, the covered pixel count and how many of them reach 3:1 against the background.
    /// </summary>
    private static (double SolidShare, int InkPixels, int VisiblePixels) Measure(XElement svg, bool dark, double scale, double offset, Color background)
    {
        var size = (int)Math.Ceiling(16 * scale);
        var info = new SKImageInfo(size, size, SKColorType.Rgba8888, SKAlphaType.Unpremul);
        using var coverage = new SKBitmap(info);
        using var colored = new SKBitmap(info);
        Draw(coverage, svg, dark, scale, offset, SKColors.Transparent);
        Draw(colored, svg, dark, scale, offset, new SKColor(background.R, background.G, background.B));

        var ink = 0;
        var solid = 0;
        var visible = 0;
        for (var y = 0; y < size; y++)
        {
            for (var x = 0; x < size; x++)
            {
                var alpha = coverage.GetPixel(x, y).Alpha;
                if (alpha < 26)
                    continue;
                ink++;
                if (alpha >= 230)
                    solid++;
                var pixel = colored.GetPixel(x, y);
                if (Contrast(Color.FromRgb(pixel.Red, pixel.Green, pixel.Blue), background) >= 3.0)
                    visible++;
            }
        }

        return (ink == 0 ? 0 : (double)solid / ink, ink, visible);
    }

    private static void Draw(SKBitmap bitmap, XElement svg, bool dark, double scale, double offset, SKColor background)
    {
        using var canvas = new SKCanvas(bitmap);
        canvas.Clear(background);
        canvas.Translate((float)offset, (float)offset);
        canvas.Scale((float)scale);
        var clips = svg.Descendants(svg.Name.Namespace + "clipPath").ToDictionary(
            clip => (string)clip.Attribute("id")!,
            clip => clip.Elements().Select(Shape).OfType<SKPath>().Single());
        var cap = (string?)svg.Attribute("stroke-linecap") ?? "butt";
        DrawChildren(canvas, svg, dark, cap, clips);
        foreach (var clip in clips.Values)
            clip.Dispose();
    }

    private static void DrawChildren(SKCanvas canvas, XElement parent, bool dark, string cap, IReadOnlyDictionary<string, SKPath> clips)
    {
        foreach (var element in parent.Elements())
        {
            if (element.Name.LocalName == "g")
            {
                canvas.Save();
                var reference = (string?)element.Attribute("clip-path");
                if (reference is not null && clips.TryGetValue(reference[5..^1], out var clip))
                    canvas.ClipPath(clip, antialias: true);
                DrawChildren(canvas, element, dark, cap, clips);
                canvas.Restore();
                continue;
            }

            using var path = Shape(element);
            if (path is null)
                continue;
            if (Paint(element, "fill", dark) is { } fill)
            {
                using (fill)
                    canvas.DrawPath(path, fill);
            }

            if (Paint(element, "stroke", dark) is { } stroke)
            {
                using (stroke)
                {
                    stroke.Style = SKPaintStyle.Stroke;
                    stroke.StrokeWidth = float.Parse((string?)element.Attribute("stroke-width") ?? "1", CultureInfo.InvariantCulture);
                    stroke.StrokeCap = ((string?)element.Attribute("stroke-linecap") ?? cap) switch
                    {
                        "square" => SKStrokeCap.Square,
                        "round" => SKStrokeCap.Round,
                        _ => SKStrokeCap.Butt
                    };
                    stroke.StrokeJoin = SKStrokeJoin.Miter;
                    canvas.DrawPath(path, stroke);
                }
            }
        }
    }

    private static SKPaint? Paint(XElement element, string attribute, bool dark)
    {
        var value = (string?)element.Attribute(attribute);
        if (value is null || !value.StartsWith('#'))
            return null;
        var color = ObjectExplorerIconPalette.Resolve(value, dark);
        return new SKPaint { Color = new SKColor(color.R, color.G, color.B, color.A), IsAntialias = true };
    }

    private static SKPath? Shape(XElement element)
    {
        float Value(string name) => float.Parse((string?)element.Attribute(name) ?? "0", CultureInfo.InvariantCulture);
        switch (element.Name.LocalName)
        {
            case "path":
                return SKPath.ParseSvgPathData((string)element.Attribute("d")!);
            case "rect":
                var rect = new SKPath();
                var bounds = SKRect.Create(Value("x"), Value("y"), Value("width"), Value("height"));
                if (Value("rx") > 0)
                    rect.AddRoundRect(bounds, Value("rx"), Value("rx"));
                else
                    rect.AddRect(bounds);
                return rect;
            case "circle":
                var circle = new SKPath();
                circle.AddCircle(Value("cx"), Value("cy"), Value("r"));
                return circle;
            default:
                return null;
        }
    }

    internal static double Contrast(Color a, Color b)
    {
        var (light, dark) = (Luminance(a), Luminance(b));
        if (light < dark)
            (light, dark) = (dark, light);
        return (light + 0.05) / (dark + 0.05);
    }

    private static double Luminance(Color color)
    {
        static double Channel(byte value)
        {
            var c = value / 255.0;
            return c <= 0.03928 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4);
        }

        return 0.2126 * Channel(color.R) + 0.7152 * Channel(color.G) + 0.0722 * Channel(color.B);
    }
}
