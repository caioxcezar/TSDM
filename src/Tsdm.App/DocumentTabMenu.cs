using System.Windows.Input;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Dock.Avalonia.Controls;
using Dock.Model.Avalonia.Controls;
using Dock.Model.Controls;
using Tsdm.Core;

namespace Tsdm.App;

/// <summary>Context menu for document tabs in the document well, including save, close, pinning,
/// path actions, and tab-group actions (SH-006 §5, §6, §7; S-16, S-17).</summary>
public sealed class DocumentTabMenu
{
    private static readonly KeyGesture SaveGesture = new(Key.S, KeyModifiers.Control);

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
        var pinnedStates = ShellDockFactory.GetPinnedStates(tabs);
        var isPinned = ShellDockFactory.IsDocumentPinned(document);
        var hasAnyPinned = DocumentTabPolicy.HasAnyPinned(pinnedStates);

        var fileName = factory.ResolveDocumentFileName?.Invoke(document) ?? document.Title;
        var canSave = factory.CanSaveDocument?.Invoke(document) == true;
        var saveItem = new MenuItem
        {
            Name = "SaveTab",
            InputGesture = SaveGesture,
            Command = new MenuCommand(() =>
            {
                if (factory.SaveDocumentAsync != null)
                    _ = factory.SaveDocumentAsync(document);
            }, canSave)
        };
        if (string.IsNullOrWhiteSpace(fileName))
            saveItem.Bind(MenuItem.HeaderProperty, factory.Localize("SaveDocument"));
        else
            saveItem.Header = factory.FormatLocalized("SaveDocumentNamed", EscapeAccessKey(fileName));
        items.Add(saveItem);

        items.Add(DocumentAction("RenameTab", enabled: document.GetValue(QueryDocument.StateProperty) is { FilePath: null }));
        var closeItem = Item("CloseTab", "Close", () => factory.CloseDockable(document), enabled: document.CanClose);
        var closeBinding = factory.KeyMap.GetBindingsForCommand("CloseDocument")
            .FirstOrDefault(binding => binding.Scope == KeyBindingScopes.Document);
        SetShortcut(closeItem, "Close", closeBinding?.Chord);
        items.Add(closeItem);

        var otherIndices = DocumentTabPolicy.GetCloseOtherIndices(pinnedStates, index);
        items.Add(Item("CloseOtherTabs", "CloseOtherTabs", () =>
        {
            if (tabs == null)
                return;
            var others = otherIndices
                .Where(i => i < tabs.Count)
                .Select(i => tabs[i])
                .OfType<Document>()
                .ToArray();
            _ = factory.CloseDocumentsAsync(others);
        }, enabled: otherIndices.Length > 0));

        var rightIndices = DocumentTabPolicy.GetCloseToRightIndices(pinnedStates, index);
        items.Add(Item("CloseTabsToTheRight", "CloseTabsToTheRight", () =>
        {
            if (tabs == null)
                return;
            var right = rightIndices
                .Where(i => i < tabs.Count)
                .Select(i => tabs[i])
                .OfType<Document>()
                .ToArray();
            _ = factory.CloseDocumentsAsync(right);
        }, enabled: rightIndices.Length > 0));

        items.Add(Item("CloseAllTabs", "CloseAllTabs", () =>
        {
            if (factory.FindRoot(document) is { } root)
                _ = factory.CloseDocumentsAsync(factory.GetOpenDocuments(root));
        }, enabled: tabCount > 0));

        var restoreItem = DocumentAction("RestoreClosedTab");
        SetShortcut(restoreItem, "RestoreClosedTab", factory.KeyMap.GetPrimaryBinding("RestoreClosedTab")?.Chord);
        items.Add(restoreItem);

        if (hasAnyPinned)
        {
            var unpinnedIndices = DocumentTabPolicy.GetCloseAllButPinnedIndices(pinnedStates);
            items.Add(Item("CloseAllButPinned", "CloseAllButPinned",
                () => factory.InvokeDocumentCommand("CloseAllButPinned", document),
                enabled: unpinnedIndices.Length > 0));
        }

        items.Add(new Separator());
        if (factory.IsFloatingDocument(document))
            items.Add(Item("DockTab", "ToolChromeControlDockString",
                () => factory.DockDocumentInMainWindow(document), enabled: true));
        else
            items.Add(Item("MoveToNewWindow", "MoveToNewWindow",
                () => factory.FloatDockable(document), enabled: document.CanFloat && index >= 0));

        var duplicateItem = new MenuItem { Name = "Duplicate", IsEnabled = false };
        duplicateItem.Bind(MenuItem.HeaderProperty, factory.Localize("Duplicate"));
        duplicateItem.Items.Add(DocumentAction("DuplicateDocumentView"));
        items.Add(duplicateItem);

        items.Add(new Separator());
        items.Add(Item("PinTab", isPinned ? "UnpinTab" : "PinTab",
            () => factory.InvokeDocumentCommand("PinTab", document),
            enabled: factory.CanInvokeDocumentCommand("PinTab", document)));

        items.Add(new Separator());
        var filePath = factory.ResolveDocumentFilePath?.Invoke(document);
        var hasFilePath = DocumentTabPolicy.HasFilePath(filePath);
        items.Add(Item("CopyFullPath", "CopyFullPath",
            () => factory.InvokeDocumentCommand("CopyFullPath", document),
            enabled: hasFilePath && factory.CanInvokeDocumentCommand("CopyFullPath", document)));
        items.Add(Item("OpenContainingFolder", "OpenContainingFolder",
            () => factory.InvokeDocumentCommand("OpenContainingFolder", document),
            enabled: hasFilePath && factory.CanInvokeDocumentCommand("OpenContainingFolder", document)));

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

        void SetShortcut(MenuItem item, string resourceKey, KeyChord? shortcut)
        {
            item.InputGesture = KeyStrokeAdapter.ToKeyGesture(shortcut);
            if (shortcut is not { } chord || item.InputGesture != null)
                return;

            var label = new TextBlock();
            label.Bind(TextBlock.TextProperty, factory.Localize(resourceKey));
            var shortcutText = chord.Second is { } second
                ? factory.FormatLocalized("MenuShortcutChord", chord.First.Format(), second.Format())
                : chord.First.Format();
            item.Header = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = 16,
                Children = { label, new TextBlock { Text = shortcutText } }
            };
            item.Bind(AutomationProperties.NameProperty, factory.Localize(resourceKey));
        }

        MenuItem DocumentAction(string command, bool enabled = true) =>
            Item(command, command, () => factory.InvokeDocumentCommand(command, document),
                enabled: enabled && factory.CanInvokeDocumentCommand(command, document));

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

    private static string EscapeAccessKey(string value) =>
        value.Replace("_", "__", StringComparison.Ordinal);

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
