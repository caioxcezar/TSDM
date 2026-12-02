using System.Windows.Input;
using Avalonia;
using Avalonia.Controls;
using Dock.Avalonia.Controls;
using Dock.Model.Avalonia.Controls;
using Dock.Model.Controls;
using Dock.Model.Core;

namespace Tsdm.App;

/// <summary>Context menu for document tabs in the document well, including S-16 tab-group actions
/// (SH-006 §6, §7).</summary>
public sealed class DocumentTabMenu
{
    public static readonly AttachedProperty<bool> UseOnDocumentTabsProperty =
        AvaloniaProperty.RegisterAttached<DocumentTabMenu, DocumentTabStripItem, bool>("UseOnDocumentTabs");

    static DocumentTabMenu()
    {
        UseOnDocumentTabsProperty.Changed.AddClassHandler<DocumentTabStripItem>((tab, _) =>
        {
            tab.DataContextChanged -= UpdateTabMenu;
            if (tab.GetValue(UseOnDocumentTabsProperty))
            {
                tab.DataContextChanged += UpdateTabMenu;
                UpdateTabMenu(tab, EventArgs.Empty);
            }
            else if (tab.DataContext is Document)
            {
                tab.ClearValue(DocumentTabStripItem.DocumentContextMenuProperty);
            }
        });
    }

    public static bool GetUseOnDocumentTabs(DocumentTabStripItem tab) =>
        tab.GetValue(UseOnDocumentTabsProperty);

    public static void SetUseOnDocumentTabs(DocumentTabStripItem tab, bool value) =>
        tab.SetValue(UseOnDocumentTabsProperty, value);

    private static void UpdateTabMenu(object? sender, EventArgs e)
    {
        var tab = (DocumentTabStripItem)sender!;
        if (tab.DataContext is Document)
        {
            if (tab.DocumentContextMenu is DocumentContextMenuInstance)
                return;

            var menu = new DocumentContextMenuInstance();
            void Populate()
            {
                menu.Items.Clear();
                if (tab.DataContext is Document { Factory: ShellDockFactory factory } document)
                {
                    foreach (var item in CreateItems(factory, document))
                        menu.Items.Add(item);
                }
            }
            menu.Opening += (_, _) => Populate();
            menu.Opened += (_, _) => Populate();
            tab.DocumentContextMenu = menu;
        }
        else if (tab.DocumentContextMenu is DocumentContextMenuInstance)
        {
            tab.ClearValue(DocumentTabStripItem.DocumentContextMenuProperty);
        }
    }

    internal static IReadOnlyList<Control> CreateItems(ShellDockFactory factory, Document document)
    {
        var items = new List<Control>();
        var dock = document.Owner as IDocumentDock;
        var tabs = dock?.VisibleDockables;
        var tabCount = tabs?.Count ?? 0;
        var index = tabs?.IndexOf(document) ?? -1;

        items.Add(Item("CloseTab", "Close", () => factory.CloseDockable(document), enabled: document.CanClose));
        items.Add(Item("CloseOtherTabs", "CloseOtherTabs", () =>
        {
            if (tabs == null)
                return;
            var others = tabs.OfType<Document>().Where(tab => !ReferenceEquals(tab, document)).ToArray();
            _ = factory.CloseDocumentsAsync(others);
        }, enabled: tabCount > 1));
        items.Add(Item("CloseTabsToTheRight", "CloseTabsToTheRight", () =>
        {
            if (tabs == null || index < 0)
                return;
            var right = tabs.Skip(index + 1).OfType<Document>().ToArray();
            _ = factory.CloseDocumentsAsync(right);
        }, enabled: index >= 0 && index + 1 < tabCount));
        items.Add(Item("CloseAllTabs", "CloseAllTabs", () =>
        {
            if (factory.FindRoot(document) is { } root)
                _ = factory.CloseDocumentsAsync(factory.GetOpenDocuments(root));
        }, enabled: tabCount > 0));

        var capabilities = factory.GetTabGroupCapabilities(document);
        if (capabilities.ShowTabGroupMenuItems && capabilities.HasAnyAction)
        {
            items.Add(new Separator());
            if (capabilities.CanNewHorizontalTabGroup)
                items.Add(Item("NewHorizontalTabGroup", "NewHorizontalTabGroup",
                    () => factory.InvokeTabGroupCommand("NewHorizontalTabGroup", document), enabled: true));
            if (capabilities.CanNewVerticalTabGroup)
                items.Add(Item("NewVerticalTabGroup", "NewVerticalTabGroup",
                    () => factory.InvokeTabGroupCommand("NewVerticalTabGroup", document), enabled: true));
            if (capabilities.CanMoveToNextTabGroup)
                items.Add(Item("MoveToNextTabGroup", "MoveToNextTabGroup",
                    () => factory.InvokeTabGroupCommand("MoveToNextTabGroup", document), enabled: true));
            if (capabilities.CanMoveToPreviousTabGroup)
                items.Add(Item("MoveToPreviousTabGroup", "MoveToPreviousTabGroup",
                    () => factory.InvokeTabGroupCommand("MoveToPreviousTabGroup", document), enabled: true));
        }

        return items;

        MenuItem Item(string name, string resourceKey, Action execute, bool enabled)
        {
            var item = new MenuItem
            {
                Name = name,
                Command = new MenuCommand(execute, enabled)
            };
            item.Bind(MenuItem.HeaderProperty, factory.Localize(resourceKey));
            return item;
        }
    }

    private sealed class DocumentContextMenuInstance : ContextMenu
    {
        protected override Type StyleKeyOverride => typeof(ContextMenu);
    }

    private sealed class MenuCommand(Action execute, bool enabled) : ICommand
    {
        public bool CanExecute(object? parameter) => enabled;
        public void Execute(object? parameter) => execute();
        public event EventHandler? CanExecuteChanged { add { } remove { } }
    }
}
