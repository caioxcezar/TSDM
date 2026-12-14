using System.Reflection;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Themes.Fluent;
using Avalonia.Threading;

// Pressing F2 in the main window opens a modal dialog. On native Wayland the dialog reopens
// after every close, because the key repeat that F2 started is never stopped.
//   dotnet run                      X11 backend (XWayland in a Wayland session)
//   dotnet run -- --wayland         native Wayland backend
//   --auto-close                    close each dialog after 500 ms and exit after 6 s
//   --workaround                    stop the owner's key repeat when a dialog opens
internal static class Program
{
    internal static readonly string[] Args = Environment.GetCommandLineArgs();
    internal static bool Has(string flag) => Args.Contains(flag);

    [STAThread]
    public static int Main()
    {
        var builder = AppBuilder.Configure<App>().UsePlatformDetect();
        if (Has("--wayland"))
            builder.UseWayland();
        return builder.StartWithClassicDesktopLifetime([]);
    }
}

internal sealed class App : Application
{
    public override void Initialize() => Styles.Add(new FluentTheme());

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            if (Program.Has("--workaround"))
                // WindowOpenedEvent is raised before Owner is assigned; Opened follows it in the same call.
                Window.WindowOpenedEvent.AddClassHandler<Window>((window, _) =>
                    window.Opened += (_, _) => StopKeyRepeat(window.Owner as Window));
            desktop.MainWindow = new MainWindow();
        }
        base.OnFrameworkInitializationCompleted();
    }

    private static void StopKeyRepeat(Window? owner)
    {
        var impl = owner?.PlatformImpl;
        if (impl == null)
            return;
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
        var sink = impl.GetType().GetProperty("CurrentSink", flags)?.GetValue(impl);
        sink?.GetType().GetMethod("StopKeyRepeat", flags)?.Invoke(sink, null);
    }
}

internal sealed class MainWindow : Window
{
    private int _opened;

    public MainWindow()
    {
        Title = "Wayland key repeat repro";
        Width = 420;
        Height = 160;
        Content = new TextBlock
        {
            Text = "Press F2 once. Each press should open one dialog.",
            Margin = new Thickness(16),
            VerticalAlignment = VerticalAlignment.Center
        };
        AddHandler(KeyDownEvent, OnKeyDown, RoutingStrategies.Tunnel);
        if (Program.Has("--auto-close"))
            DispatcherTimer.RunOnce(() =>
            {
                Console.WriteLine($"dialogs opened: {_opened}");
                Close();
            }, TimeSpan.FromSeconds(6));
    }

    private async void OnKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key != Key.F2)
            return;
        e.Handled = true;
        _opened++;
        Console.WriteLine($"{DateTime.Now:HH:mm:ss.fff} F2 key-down, opening dialog #{_opened}");
        var dialog = new Window
        {
            Title = $"Dialog #{_opened}",
            Width = 260,
            Height = 100,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Content = new TextBlock { Text = "Close this dialog.", Margin = new Thickness(16) }
        };
        if (Program.Has("--auto-close"))
            DispatcherTimer.RunOnce(dialog.Close, TimeSpan.FromMilliseconds(500));
        await dialog.ShowDialog(this);
    }
}
