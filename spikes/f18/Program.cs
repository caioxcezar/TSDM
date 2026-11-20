using System.Collections.Specialized;
using Avalonia;
using Avalonia.Collections;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Themes.Fluent;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Dock.Avalonia.Controls;
using Dock.Avalonia.Themes.Fluent;
using Dock.Model.Avalonia;
using Dock.Model.Avalonia.Controls;
using Dock.Model.Avalonia.Json;
using Dock.Model.Core;

var builder = AppBuilder.Configure<ReproApp>().UsePlatformDetect();
if (args.Contains("--wayland"))
    builder.UseWayland();

return builder.StartWithClassicDesktopLifetime(args);

internal sealed class ReproApp : Application
{
    public override void Initialize()
    {
        Styles.Add(new FluentTheme());
        Styles.Add(new DockFluentTheme());
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
            desktop.MainWindow = CreateWindow(desktop.Args ?? []);
        base.OnFrameworkInitializationCompleted();
    }

    private static Window CreateWindow(string[] args)
    {
        var factory = new Factory();
        var tool = new Tool { Id = "tool", Title = "Sample tool" };
        var pane = new ToolDock
        {
            Alignment = Alignment.Left,
            Proportion = 0.35,
            ActiveDockable = tool,
            VisibleDockables = factory.CreateList<IDockable>(tool)
        };
        var documents = new DocumentDock { IsCollapsable = false };
        var split = new ProportionalDock
        {
            Orientation = Orientation.Horizontal,
            ActiveDockable = documents,
            VisibleDockables = factory.CreateList<IDockable>(pane, new ProportionalDockSplitter(), documents)
        };
        var root = (RootDock)factory.CreateRootDock();
        root.ActiveDockable = split;
        root.VisibleDockables = factory.CreateList<IDockable>(split);

        if (!args.Contains("--fresh"))
        {
            var serializer = new AvaloniaDockSerializer();
            root = serializer.Deserialize<RootDock>(serializer.Serialize(root))!;
        }

        if (args.Contains("--observable"))
            root.LeftPinnedDockables = new AvaloniaList<IDockable>(root.LeftPinnedDockables ?? []);

        factory.InitLayout(root);
        var host = new DockControl { Factory = factory, Layout = root };
        var window = new Window { Title = "Dock edge tab reproduction", Width = 650, Height = 400, Content = host };

        if (args.Contains("--check"))
        {
            window.Opened += async (_, _) =>
            {
                await Task.Delay(500);
                var activeTool = factory.FindDockable(root, item => item.Id == "tool")!;
                factory.PinDockable(activeTool);
                await Dispatcher.UIThread.InvokeAsync(() =>
                {
                    var pinned = root.LeftPinnedDockables!;
                    var visible = host.GetVisualDescendants().OfType<ToolPinItemControl>()
                        .Any(tab => tab.IsEffectivelyVisible && tab.Bounds.Width > 0 && tab.Bounds.Height > 0);
                    Console.WriteLine($"Pinned tools: {pinned.Count}; collection notifies: {pinned is INotifyCollectionChanged}; visible edge tab: {visible}");
                    window.Close();
                }, DispatcherPriority.Background);
            };
        }

        return window;
    }
}
