using Avalonia.Controls;
using Avalonia.Media.Imaging;
using Avalonia.Platform;

namespace Tsdm.App;

/// <summary>The TSDM application icon (S-39): window icon and title bar mark.</summary>
/// <remarks>The PNGs are rendered from packaging/linux/org.tsdm.TSDM.svg, the launcher icon:
/// <c>rsvg-convert -w N -h N org.tsdm.TSDM.svg -o tsdm-N.png</c>.</remarks>
internal static class AppIcon
{
    internal static readonly int[] Sizes = [16, 32, 48, 64, 128, 256];

    internal static Uri UriFor(int size) => new($"avares://Tsdm.App/Assets/AppIcon/tsdm-{size}.png");

    internal static Bitmap Load(int size)
    {
        using var stream = AssetLoader.Open(UriFor(size));
        return new Bitmap(stream);
    }

    /// <summary>The largest rendition; the platform scales it for the taskbar and window switcher.</summary>
    internal static WindowIcon CreateWindowIcon()
    {
        using var stream = AssetLoader.Open(UriFor(Sizes[^1]));
        return new WindowIcon(stream);
    }
}
