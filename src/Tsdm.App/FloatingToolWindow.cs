using Avalonia;
using Avalonia.Input;
using Avalonia.Interactivity;
using Dock.Avalonia.Controls;
using Dock.Model.Core;

namespace Tsdm.App;

internal sealed class FloatingToolWindow : HostWindow, IHostWindow
{
    public FloatingToolWindow(Func<KeyEventArgs, bool>? handleShortcut = null)
    {
        Classes.Add("detachedTool");
        AddHandler(KeyDownEvent, (_, e) =>
        {
            if (!e.Handled && (handleShortcut?.Invoke(e) == true || ToolPositionMenu.HandleShortcut(e)))
                e.Handled = true;
        }, RoutingStrategies.Tunnel);
        AddHandler(PointerPressedEvent, (_, e) =>
        {
            if (!e.Handled && ShellDockFactory.HandleCaptionDoubleClick(e))
                e.Handled = true;
        }, RoutingStrategies.Tunnel);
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
