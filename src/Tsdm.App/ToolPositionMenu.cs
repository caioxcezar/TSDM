using System.ComponentModel;
using System.Windows.Input;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.VisualTree;
using Dock.Avalonia.Controls;
using Dock.Model.Controls;
using Dock.Model.Core;

namespace Tsdm.App;

public sealed class ToolPositionMenu : MenuFlyout
{
    public static readonly AttachedProperty<bool> UseOnToolTabsProperty =
        AvaloniaProperty.RegisterAttached<ToolPositionMenu, DocumentTabStripItem, bool>("UseOnToolTabs");

    static ToolPositionMenu()
    {
        UseOnToolTabsProperty.Changed.AddClassHandler<DocumentTabStripItem>((tab, _) =>
        {
            tab.DataContextChanged -= UpdateTabMenu;
            if (tab.GetValue(UseOnToolTabsProperty))
            {
                tab.DataContextChanged += UpdateTabMenu;
                UpdateTabMenu(tab, EventArgs.Empty);
            }
            else
            {
                tab.ClearValue(DocumentTabStripItem.DocumentContextMenuProperty);
            }
        });
    }

    private static void UpdateTabMenu(object? sender, EventArgs e)
    {
        var tab = (DocumentTabStripItem)sender!;
        if (tab.DataContext is ITool tool)
        {
            var menu = new ContextMenu();
            menu.Opened += (_, _) =>
            {
                if (tool.Factory is ShellDockFactory factory)
                    menu.ItemsSource = CreateItems(factory, tool);
            };
            tab.DocumentContextMenu = menu;
        }
        else if (tab.DataContext is not Dock.Model.Avalonia.Controls.Document)
        {
            tab.ClearValue(DocumentTabStripItem.DocumentContextMenuProperty);
        }
    }

    protected override void OnOpening(CancelEventArgs args)
    {
        if (Target != null && FindTool(Target) is ITool { Factory: ShellDockFactory factory } tool &&
            Popup.Child is MenuFlyoutPresenter presenter)
            presenter.ItemsSource = CreateItems(factory, tool);
        else
            args.Cancel = true;
        base.OnOpening(args);
    }

    private static IDockable? FindTool(Control control) =>
        (control.FindAncestorOfType<ToolChromeControl>(includeSelf: true)?.DataContext as IDock)?.ActiveDockable
        ?? control.DataContext as ITool
        ?? (control.FindAncestorOfType<DocumentDockControl>()?.DataContext as IDock)?.ActiveDockable;

    private static MenuItem[] CreateItems(ShellDockFactory factory, IDockable tool)
    {
        var states = tool.DockingState;
        var current = states.HasFlag(DockingWindowState.Floating) ? DockingWindowState.Floating : states;
        return
        [
            Item("ToolChromeControlDockString", () => factory.DockToolInMainWindow(tool), DockingWindowState.Docked),
            Item("ToolChromeControlDockAsDocumentString", () => factory.TabTool(tool), DockingWindowState.Document),
            Item("ToolChromeControlAutoHideString", () => factory.AutoHideTool(tool), DockingWindowState.Pinned),
            Item("ToolChromeControlFloatString", () => factory.FloatDockable(tool), DockingWindowState.Floating),
            new MenuItem { Header = "-" },
            Item("ToolChromeControlCloseString", () => factory.CloseDockable(tool), gesture: CloseGesture)
        ];

        MenuItem Item(string key, Action action, DockingWindowState? state = null, KeyGesture? gesture = null)
        {
            var item = new MenuItem
            {
                Command = new MenuCommand(action, state != current),
                InputGesture = gesture
            };
            item.Bind(MenuItem.HeaderProperty, factory.Localize(key));
            return item;
        }
    }

    private static readonly KeyGesture CloseGesture = new(Key.Escape, KeyModifiers.Shift);
    private static readonly KeyGesture PositionGesture = new(Key.OemMinus, KeyModifiers.Alt);

    internal static ITool? FindFocusedTool(Control control) =>
        FindTool(control) as ITool;

    internal static bool CanHandleTool(Control control) =>
        FindTool(control) is ITool { Factory: ShellDockFactory };

    internal static bool CloseTool(Control control)
    {
        if (FindTool(control) is not ITool { Factory: ShellDockFactory factory } tool)
            return false;
        factory.CloseDockable(tool);
        return true;
    }

    internal static bool OpenMenu(Control control)
    {
        var chrome = control.FindAncestorOfType<ToolChromeControl>(includeSelf: true);
        if (FindTool(control) is not ITool { Factory: ShellDockFactory })
            return false;
        if (chrome?.ToolFlyout is MenuFlyout menu)
            menu.ShowAt(chrome);
        else
            new ToolPositionMenu().ShowAt(control);
        return true;
    }

    internal static bool HandleShortcut(KeyEventArgs args)
    {
        if (args.Source is not Control control)
            return false;

        if (CloseGesture.Matches(args))
            return CloseTool(control);
        if (PositionGesture.Matches(args))
            return OpenMenu(control);
        return false;
    }

    private sealed class MenuCommand(Action action, bool enabled) : ICommand
    {
        public bool CanExecute(object? parameter) => enabled;
        public void Execute(object? parameter) => action();
        public event EventHandler? CanExecuteChanged { add { } remove { } }
    }
}
