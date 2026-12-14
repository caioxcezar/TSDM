using System.Runtime.InteropServices;

namespace Tsdm.App;

/// <summary>Reconnects the Windows GUI build to the console of the terminal that started it, so
/// <c>--help</c>, startup errors and standard error messages still reach that terminal (SH-001 §10).
/// The app is built as <c>WinExe</c>, which opens no console window of its own.</summary>
internal static class ParentConsole
{
    private const uint AttachParentProcess = unchecked((uint)-1);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool AttachConsole(uint processId);

    /// <summary>Attaches to the parent process's console on Windows. Must run before anything
    /// touches <see cref="Console"/>, which binds its streams on first use. Returns false when
    /// there is no parent console (started from Explorer or a shortcut) and on other platforms.</summary>
    public static bool Attach()
    {
        if (!OperatingSystem.IsWindows())
            return false;
        try
        {
            return AttachConsole(AttachParentProcess);
        }
        catch (Exception error) when (error is DllNotFoundException or EntryPointNotFoundException)
        {
            return false;
        }
    }
}
