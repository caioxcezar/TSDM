using System.Globalization;
using System.Xml.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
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

/// <summary>Checks P-04 execution plan operator SVG artwork: existence, light/dark palette coverage,
/// contrast against the operator node background, theme switching, and rasterized rendering.</summary>
public sealed class ExecutionPlanIconArtworkTests
{
    private static readonly double[] Scales = [1.0, 1.5, 2.0];

    // QuickInfoBackgroundBrush values from Themes/ShellResources.axaml used as operator node background.
    private static readonly Color LightNodeBackground = Color.Parse("#FFFFE1");
    private static readonly Color DarkNodeBackground = Color.Parse("#3A3820");

    public static TheoryData<string> IconKeys()
    {
        var data = new TheoryData<string>();
        foreach (var key in Enum.GetValues<ExecutionPlanOperatorIconKind>()
            .Select(ExecutionPlanOperatorIcons.KeyFor)
            .Distinct(StringComparer.Ordinal)
            .Order(StringComparer.Ordinal))
        {
            data.Add(key);
        }
        return data;
    }

    [AvaloniaFact]
    public void P04_EveryOperatorIconAssetExistsAndLoadsInLightAndDark()
    {
        foreach (var kind in Enum.GetValues<ExecutionPlanOperatorIconKind>())
        {
            var uri = ExecutionPlanIconAssets.For(kind);
            Assert.True(AssetLoader.Exists(uri), $"Missing execution plan SVG asset: {uri}");

            var light = ExecutionPlanIconAssets.ImageFor(kind, ThemeVariant.Light);
            var dark = ExecutionPlanIconAssets.ImageFor(kind, ThemeVariant.Dark);
            Assert.NotNull(light);
            Assert.NotNull(dark);
            Assert.NotSame(light, dark);
        }
    }

    [AvaloniaFact]
    public void P04_UnknownIconKeyFallsBackToGenericAsset()
    {
        Assert.Equal(
            ExecutionPlanIconAssets.For(ExecutionPlanOperatorIconKind.Generic),
            ExecutionPlanIconAssets.ForKey("definitely-unknown-op"));
        Assert.Same(
            ExecutionPlanIconAssets.ImageFor(ExecutionPlanOperatorIconKind.Generic, ThemeVariant.Light),
            ExecutionPlanIconAssets.ImageForKey("definitely-unknown-op", ThemeVariant.Light));
    }

    [AvaloniaFact]
    public void P04_EveryArtworkColorHasALightAndDarkVariant()
    {
        foreach (var key in IconKeys().Select(row => row.Data))
        {
            foreach (var color in Colors(LoadSvg(key)))
                Assert.True(ObjectExplorerIconPalette.LightToDark.ContainsKey(color), $"{key}: {color} has no dark variant");
        }
    }

    [AvaloniaFact]
    public void P04_LineArtContrastsWithNodeBackgroundInLightAndDarkThemes()
    {
        var strokes = IconKeys().Select(row => row.Data)
            .SelectMany(key => LoadSvg(key).Descendants().Select(element => (string?)element.Attribute("stroke")))
            .OfType<string>()
            .Where(value => value != "none")
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();
        Assert.NotEmpty(strokes);

        foreach (var (theme, dark, background) in new[]
        {
            ("Light", false, LightNodeBackground),
            ("Dark", true, DarkNodeBackground)
        })
        {
            foreach (var stroke in strokes)
            {
                var ratio = ObjectExplorerIconArtworkTests.Contrast(ObjectExplorerIconPalette.Resolve(stroke, dark), background);
                Assert.True(ratio >= 3.0, $"{theme}: {stroke} on node background is {ratio:0.00}:1");
            }
        }
    }

    [AvaloniaTheory]
    [MemberData(nameof(IconKeys))]
    public void P04_IconRendersClearlyAt100_150_200PercentInLightAndDarkThemes(string key)
    {
        var svg = LoadSvg(key);
        foreach (var (theme, dark, background) in new[]
        {
            ("Light", false, LightNodeBackground),
            ("Dark", true, DarkNodeBackground)
        })
        {
            foreach (var scale in Scales)
            {
                var (solidShare, inkPixels, visiblePixels) = Measure(svg, dark, scale, background);
                Assert.True(inkPixels > 0, $"{key} {theme} {scale:0.0}x rendered nothing");
                Assert.True(solidShare >= 0.45,
                    $"{key} {theme} {scale:0.0}x: only {solidShare:P0} of covered pixels are solid");
                Assert.True(visiblePixels >= inkPixels * 0.15,
                    $"{key} {theme} {scale:0.0}x: only {(double)visiblePixels / inkPixels:P0} of covered pixels stand out from the node background");
            }
        }
    }

    [AvaloniaFact]
    public void P04_OperatorIconImageSwapsArtworkWhenThemeChanges()
    {
        var image = new ExecutionPlanOperatorIconImage { IconKey = "hash-match" };
        var window = new Window
        {
            Width = 120,
            Height = 120,
            RequestedThemeVariant = ThemeVariant.Light,
            Content = image
        };
        window.Show();
        try
        {
            Dispatcher.UIThread.RunJobs();
            var lightSource = image.Source;
            Assert.Same(ExecutionPlanIconAssets.ImageForKey("hash-match", ThemeVariant.Light), lightSource);

            window.RequestedThemeVariant = ThemeVariant.Dark;
            Dispatcher.UIThread.RunJobs();
            var darkSource = image.Source;
            Assert.Same(ExecutionPlanIconAssets.ImageForKey("hash-match", ThemeVariant.Dark), darkSource);
            Assert.NotSame(lightSource, darkSource);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void CaptureOperatorIconSheet()
    {
        // Requires TSDM_USE_SKIA=1 so the headless renderer produces pixels.
        var directory = Environment.GetEnvironmentVariable("TSDM_CAPTURE_P04_DIR");
        if (string.IsNullOrWhiteSpace(directory))
            return;
        Directory.CreateDirectory(directory);
        var keys = IconKeys().Select(row => row.Data).ToArray();
        foreach (var (variant, name, bg) in new[]
        {
            (ThemeVariant.Light, "light", LightNodeBackground),
            (ThemeVariant.Dark, "dark", DarkNodeBackground)
        })
        {
            var grid = new WrapPanel { Width = 8 * 116, Margin = new Thickness(12) };
            foreach (var key in keys)
            {
                var card = new Border
                {
                    Width = 108,
                    Height = 68,
                    Margin = new Thickness(4),
                    Padding = new Thickness(4),
                    CornerRadius = new CornerRadius(3),
                    BorderThickness = new Thickness(1),
                    Background = new SolidColorBrush(bg),
                    BorderBrush = new SolidColorBrush(variant == ThemeVariant.Dark ? Color.Parse("#8A8A8A") : Color.Parse("#767676")),
                    Child = new StackPanel
                    {
                        Spacing = 4,
                        HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Center,
                        VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center,
                        Children =
                        {
                            new ExecutionPlanOperatorIconImage { IconKey = key, HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Center },
                            new TextBlock
                            {
                                Text = key,
                                FontSize = 10,
                                TextAlignment = TextAlignment.Center,
                                TextTrimming = TextTrimming.CharacterEllipsis,
                                MaxWidth = 98
                            }
                        }
                    }
                };
                grid.Children.Add(card);
            }

            var window = new Window
            {
                Width = 8 * 116 + 24,
                Height = 4 * 76 + 32,
                RequestedThemeVariant = variant,
                Content = grid
            };
            window[!TemplatedControl.BackgroundProperty] = window.GetResourceObservable("SurfaceBrush").ToBinding();
            window.Show();
            try
            {
                Dispatcher.UIThread.RunJobs();
                window.UpdateLayout();
                Dispatcher.UIThread.RunJobs();
                var size = new PixelSize((int)window.Bounds.Width, (int)window.Bounds.Height);
                using var bitmap = new RenderTargetBitmap(size, new Vector(96, 96));
                bitmap.Render(window);
                bitmap.Save(Path.Combine(directory, $"P-04-icons-{name}.png"), new PngBitmapEncoderOptions());
            }
            finally
            {
                window.Close();
            }
        }
    }

    private static XElement LoadSvg(string key)
    {
        using var stream = AssetLoader.Open(ExecutionPlanIconAssets.ForKey(key));
        return XElement.Load(stream);
    }

    private static IEnumerable<string> Colors(XElement svg) =>
        svg.Descendants().SelectMany(element => new[] { (string?)element.Attribute("fill"), (string?)element.Attribute("stroke") })
            .OfType<string>().Where(value => value.StartsWith('#'));

    private static (double SolidShare, int InkPixels, int VisiblePixels) Measure(XElement svg, bool dark, double scale, Color background)
    {
        var size = (int)Math.Ceiling(ExecutionPlanIconAssets.IconSize * scale);
        var info = new SKImageInfo(size, size, SKColorType.Rgba8888, SKAlphaType.Unpremul);
        using var coverage = new SKBitmap(info);
        using var colored = new SKBitmap(info);
        Draw(coverage, svg, dark, scale, SKColors.Transparent);
        Draw(colored, svg, dark, scale, new SKColor(background.R, background.G, background.B));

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
                if (ObjectExplorerIconArtworkTests.Contrast(Color.FromRgb(pixel.Red, pixel.Green, pixel.Blue), background) >= 3.0)
                    visible++;
            }
        }

        return (ink == 0 ? 0 : (double)solid / ink, ink, visible);
    }

    private static void Draw(SKBitmap bitmap, XElement svg, bool dark, double scale, SKColor background)
    {
        using var canvas = new SKCanvas(bitmap);
        canvas.Clear(background);
        canvas.Scale((float)scale);
        var cap = (string?)svg.Attribute("stroke-linecap") ?? "butt";
        var join = (string?)svg.Attribute("stroke-linejoin") ?? "miter";
        foreach (var element in svg.Elements())
        {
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
                    stroke.StrokeJoin = ((string?)element.Attribute("stroke-linejoin") ?? join) switch
                    {
                        "round" => SKStrokeJoin.Round,
                        "bevel" => SKStrokeJoin.Bevel,
                        _ => SKStrokeJoin.Miter
                    };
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
}
