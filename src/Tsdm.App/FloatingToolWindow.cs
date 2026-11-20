using Avalonia;
using Avalonia.Input;
using Avalonia.Interactivity;
using Dock.Avalonia.Controls;
using Dock.Model.Core;

namespace Tsdm.App;

internal sealed class FloatingToolWindow : HostWindow, IHostWindow
{
    public FloatingToolWindow()
    {
        Classes.Add("detachedTool");
        AddHandler(KeyDownEvent, (_, e) => e.Handled = ToolPositionMenu.HandleShortcut(e),
            RoutingStrategies.Tunnel);
    }

    void IHostWindow.SetPosition(double x, double y)
    {
        if (Environment.GetEnvironmentVariable("TSDM_NATIVE_WAYLAND") == "1" ||
            !double.IsFinite(x) || !double.IsFinite(y))
            return;

        var position = new PixelPoint((int)x, (int)y);
        if (Screens.ScreenFromPoint(position) == null && Screens.Primary is { } primary)
            position = primary.WorkingArea.Position;

        SetPosition(position.X, position.Y);
    }
}
