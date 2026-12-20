using System.Collections.Concurrent;
using System.Diagnostics;
using Avalonia.Media;
using Avalonia.Styling;
using Tsdm.Core;

namespace Tsdm.App;

/// <summary>Loads and caches TSDM's original 32×32 SVG icons for execution plan operators (P2-001 §4; OQ-029).</summary>
public static class ExecutionPlanIconAssets
{
    internal const double IconSize = 32;

    private static readonly ConcurrentDictionary<(string Key, bool Dark), IImage> Images = new();

    public static Uri For(ExecutionPlanOperatorIconKind kind) =>
        ForKey(ExecutionPlanOperatorIcons.KeyFor(kind));

    public static Uri ForKey(string? iconKey)
    {
        var normalized = NormalizeKey(iconKey);
        return new Uri($"avares://Tsdm.App/Assets/ExecutionPlan/{normalized}.svg");
    }

    internal static IImage ImageFor(ExecutionPlanOperatorIconKind kind, ThemeVariant? variant = null) =>
        ImageForKey(ExecutionPlanOperatorIcons.KeyFor(kind), variant);

    /// <summary>Returns the cached operator icon in the light or dark variant matching <paramref name="variant"/>.</summary>
    internal static IImage ImageForKey(string? iconKey, ThemeVariant? variant = null) =>
        Images.GetOrAdd((NormalizeKey(iconKey), ObjectExplorerIconPalette.IsDark(variant)), LoadImage);

    private static string NormalizeKey(string? iconKey)
    {
        if (ExecutionPlanOperatorIcons.IsKnownKey(iconKey))
            return iconKey!;

        Trace.TraceWarning("Unknown execution plan operator icon key '{0}'; falling back to '{1}'.", iconKey, ExecutionPlanOperatorIcons.FallbackKey);
        return ExecutionPlanOperatorIcons.FallbackKey;
    }

    private static IImage LoadImage((string Key, bool Dark) icon) =>
        SvgIconLoader.Load(new Uri($"avares://Tsdm.App/Assets/ExecutionPlan/{icon.Key}.svg"), IconSize, icon.Dark);
}
