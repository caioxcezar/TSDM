using System.Runtime.InteropServices;
using Avalonia.Controls;

namespace Tsdm.App;

public sealed class MainWindow : Window
{
    [DllImport("libc", EntryPoint = "geteuid")]
    private static extern uint GetEffectiveUserId();

    public MainWindow()
    {
        Title = OperatingSystem.IsLinux() && GetEffectiveUserId() == 0 ? "TSDM (Administrator)" : "TSDM";
        Width = 1280;
        Height = 800;
        MinWidth = 800;
        MinHeight = 500;
    }
}
