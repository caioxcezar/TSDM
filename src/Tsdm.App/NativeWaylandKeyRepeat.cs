using System.Reflection;
using Avalonia;
using Avalonia.Controls;

namespace Tsdm.App;

/// <summary>Workaround for F-27: Avalonia 12.1.6's native Wayland backend keeps repeating a key
/// whose key-down opened a modal dialog. The owner is disabled while the dialog is open, so the
/// backend drops the key-up and keyboard-leave events that would stop the repeat, while its repeat
/// timer keeps sending the key and opening the dialog again. Stopping the owner's repeat when an
/// owned window opens breaks the loop. Remove once Avalonia stops the repeat itself:
/// https://github.com/AvaloniaUI/Avalonia/issues/23134 (ADR-0001, F-27).</summary>
internal static class NativeWaylandKeyRepeat
{
    private const BindingFlags Members = BindingFlags.Instance | BindingFlags.NonPublic;

    internal static readonly Type? WindowBaseImplType =
        typeof(AvaloniaWaylandPlatformExtensions).Assembly.GetType("Avalonia.Wayland.WindowBaseImpl");

    internal static readonly PropertyInfo? CurrentSinkProperty =
        WindowBaseImplType?.GetProperty("CurrentSink", Members);

    internal static readonly MethodInfo? StopKeyRepeatMethod =
        CurrentSinkProperty?.PropertyType.GetMethod("StopKeyRepeat", Members, Type.EmptyTypes);

    /// <summary>Calls <paramref name="stop"/> with the owner of every window that opens with one.
    /// Dispose the result to remove the handler.</summary>
    internal static IDisposable Install(Action<Window> stop)
    {
        ArgumentNullException.ThrowIfNull(stop);
        // WindowOpenedEvent is raised before ShowDialog assigns Owner; Opened follows in the same call.
        return Window.WindowOpenedEvent.AddClassHandler<Window>((window, _) =>
        {
            window.Opened += OnOpened;

            void OnOpened(object? sender, EventArgs e)
            {
                window.Opened -= OnOpened;
                if (window.Owner is Window owner)
                    stop(owner);
            }
        });
    }

    internal static IDisposable Install() => Install(window => Stop(window));

    /// <summary>Stops a pending key repeat on a native Wayland window; does nothing for other backends.</summary>
    internal static bool Stop(Window window)
    {
        var impl = window.PlatformImpl;
        if (impl == null || WindowBaseImplType?.IsInstanceOfType(impl) != true || StopKeyRepeatMethod == null)
            return false;
        var sink = CurrentSinkProperty!.GetValue(impl);
        if (sink == null)
            return false;
        StopKeyRepeatMethod.Invoke(sink, null);
        return true;
    }
}
