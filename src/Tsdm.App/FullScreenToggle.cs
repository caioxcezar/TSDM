using Avalonia;
using Avalonia.Controls;

namespace Tsdm.App;

/// <summary>
/// Toggles a window between full screen and the state it had before (SH-006 §8, Shift+Alt+Enter).
/// </summary>
internal static class FullScreenToggle
{
    private static readonly AttachedProperty<WindowState> RestoreStateProperty =
        AvaloniaProperty.RegisterAttached<Window, WindowState>("FullScreenRestoreState", typeof(FullScreenToggle));

    public static bool IsFullScreen(Window window) => window.WindowState == WindowState.FullScreen;

    public static void Toggle(Window window)
    {
        if (IsFullScreen(window))
        {
            window.WindowState = window.GetValue(RestoreStateProperty);
            return;
        }

        // A minimized window cannot be the target of a key press; restore it to normal instead.
        window.SetValue(RestoreStateProperty,
            window.WindowState == WindowState.Maximized ? WindowState.Maximized : WindowState.Normal);
        window.WindowState = WindowState.FullScreen;
    }
}
