using System.Collections.Concurrent;
using System.Diagnostics;
using Avalonia.Media;
using Avalonia.Styling;
using Tsdm.Core;

namespace Tsdm.App;

public static class ObjectExplorerIconAssets
{
    private static readonly ConcurrentDictionary<(string Key, bool Dark), IImage> Images = new();

    public static Uri For(ObjectExplorerNodeKind kind) =>
        ForKey(ObjectExplorerIcons.KeyFor(kind));

    public static Uri ForKey(string? iconKey)
    {
        var normalized = NormalizeKey(iconKey);
        return new Uri($"avares://Tsdm.App/Assets/ObjectExplorer/{normalized}.svg");
    }

    internal static IImage ImageFor(ObjectExplorerNodeKind kind, ThemeVariant? variant = null) =>
        ImageForKey(ObjectExplorerIcons.KeyFor(kind), variant);

    /// <summary>Returns the cached icon for a key in the light or dark variant matching <paramref name="variant"/>.</summary>
    internal static IImage ImageForKey(string? iconKey, ThemeVariant? variant = null) =>
        Images.GetOrAdd((NormalizeKey(iconKey), ObjectExplorerIconPalette.IsDark(variant)), LoadImage);

    private static string NormalizeKey(string? iconKey)
    {
        if (ObjectExplorerIcons.IsKnownKey(iconKey))
            return iconKey!;

        Trace.TraceWarning("Unknown Object Explorer icon key '{0}'; falling back to '{1}'.", iconKey, ObjectExplorerIcons.FallbackKey);
        return ObjectExplorerIcons.FallbackKey;
    }

    private static IImage LoadImage((string Key, bool Dark) icon) =>
        SvgIconLoader.Load(new Uri($"avares://Tsdm.App/Assets/ObjectExplorer/{icon.Key}.svg"), 16, icon.Dark);
}
