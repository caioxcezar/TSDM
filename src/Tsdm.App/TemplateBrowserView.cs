using System.ComponentModel;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Markup.Xaml.MarkupExtensions;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Tsdm.Core;

namespace Tsdm.App;

/// <summary>Actions the Template Browser asks its host to carry out (P2-003 §6, §7).</summary>
internal interface ITemplateBrowserHost
{
    /// <summary>Opens a copy of the template in a new query editor (§7.1).</summary>
    Task OpenAsync(TemplateItem template);

    /// <summary>Opens the template file itself for editing (§7.2).</summary>
    Task EditAsync(TemplateItem template);

    /// <summary>Asks before deleting a user item.</summary>
    Task<bool> ConfirmDeleteAsync(TemplateItem item);

    /// <summary>Asks for the text to search a folder for (§6 Search... †); null on Cancel.</summary>
    Task<string?> PromptSearchAsync();

    /// <summary>Reports a failed file operation or refused name.</summary>
    Task ShowErrorAsync(string titleKey, string message);
}

/// <summary>Template Browser tool window (P2-003 §4–§7): the <c>SQL Server Templates</c> folder tree over
/// <see cref="TemplateLibrary"/> and the Recently Used Templates list. Double-click or Enter opens, F2
/// renames in place, Del deletes; folders offer New ▸ Folder / Template, Paste and Search..., templates
/// Open, Edit, Cut, Copy, Delete and Rename. A template dragged into an editor inserts its text †.</summary>
internal sealed class TemplateBrowserView : Grid
{
    private const string FolderIcon = "M1.5,4 H6 L7.5,5.5 H14.5 V12.5 H1.5 Z";
    private const string TemplateIcon = "M3.5,1.5 H9.5 L12.5,4.5 V14.5 H3.5 Z M9.5,1.5 V4.5 H12.5 M5.5,8 H10.5 M5.5,10.5 H10.5";
    private const double DragThreshold = 5;

    private readonly Localizer _language;
    private readonly TemplateLibrary _library;
    private readonly SettingsStore? _settings;
    private readonly HashSet<string> _expanded = new(StringComparer.Ordinal) { string.Empty };
    private (string Path, bool Move)? _clipboard;
    private Point? _dragStart;
    private PointerPressedEventArgs? _dragPressedArgs;
    private TemplateItem? _dragCandidate;
    private RenameSession? _rename;

    public TemplateBrowserView(Localizer language, TemplateLibrary library, SettingsStore? settings)
    {
        _language = language;
        _library = library;
        _settings = settings;
        Name = "TemplateBrowserView";
        this.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "TemplateBrowserTitle"));
        RowDefinitions = new RowDefinitions("*,Auto,Auto,Auto");

        Tree = new TreeView { Name = "TemplateBrowserTree", SelectionMode = SelectionMode.Single };
        Tree.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "TemplateBrowserTitle"));
        Tree.AddHandler(DoubleTappedEvent, (_, e) =>
        {
            if (ItemFrom(e.Source) is { Kind: TemplateItemKind.Template } item && _rename == null)
            {
                e.Handled = true;
                _ = OpenAsync(item);
            }
        }, RoutingStrategies.Bubble, handledEventsToo: true);
        Tree.AddHandler(KeyDownEvent, OnTreeKeyDown, RoutingStrategies.Tunnel);
        Tree.AddHandler(PointerPressedEvent, OnTreePointerPressed, RoutingStrategies.Tunnel);
        Tree.AddHandler(PointerMovedEvent, OnTreePointerMoved, RoutingStrategies.Tunnel);
        Tree.AddHandler(PointerReleasedEvent, (_, _) => ClearDragCandidate(), RoutingStrategies.Tunnel);
        Children.Add(Tree);

        var splitter = new GridSplitter { Height = 4, ResizeDirection = GridResizeDirection.Rows };
        SetRow(splitter, 1);
        Children.Add(splitter);

        var heading = new TextBlock { Name = "TemplateBrowserRecentHeading", Margin = new Thickness(6, 4), FontWeight = FontWeight.SemiBold };
        heading.Bind(TextBlock.TextProperty, LocExtension.Bind(language, "TemplateBrowserRecent"));
        SetRow(heading, 2);
        Children.Add(heading);

        RecentList = new ListBox { Name = "TemplateBrowserRecentList", Height = 140, SelectionMode = SelectionMode.Single };
        RecentList.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "TemplateBrowserRecent"));
        RecentList.AddHandler(DoubleTappedEvent, (_, e) =>
        {
            if ((e.Source as Control)?.FindAncestorOfType<ListBoxItem>(includeSelf: true)?.Tag is TemplateItem item)
            {
                e.Handled = true;
                _ = OpenAsync(item);
            }
        }, RoutingStrategies.Bubble, handledEventsToo: true);
        RecentList.AddHandler(KeyDownEvent, (_, e) =>
        {
            if (e is { Key: Key.Enter, KeyModifiers: KeyModifiers.None } &&
                (RecentList.SelectedItem as ListBoxItem)?.Tag is TemplateItem item)
            {
                e.Handled = true;
                _ = OpenAsync(item);
            }
        }, RoutingStrategies.Tunnel);
        SetRow(RecentList, 3);
        Children.Add(RecentList);

        AttachedToVisualTree += (_, _) => _language.PropertyChanged += LanguageChanged;
        DetachedFromVisualTree += (_, _) => _language.PropertyChanged -= LanguageChanged;
        Refresh();
    }

    internal TreeView Tree { get; }

    internal ListBox RecentList { get; }

    internal TemplateLibrary Library => _library;

    /// <summary>Receives Open, Edit and confirmation requests; set by the shell.</summary>
    internal ITemplateBrowserHost? Host { get; set; }

    internal TemplateItem? SelectedItem => (Tree.SelectedItem as TreeViewItem)?.Tag as TemplateItem;

    /// <summary>The root <c>SQL Server Templates</c> item.</summary>
    internal TreeViewItem? RootItem => Tree.Items.OfType<TreeViewItem>().FirstOrDefault();

    /// <summary>The in-place name editor while a rename is in progress.</summary>
    internal TextBox? RenameBox => _rename?.Box;

    /// <summary>Finds the tree item for a relative path; the root is the empty string.</summary>
    internal TreeViewItem? FindItem(string path) =>
        Descendants(Tree.Items.OfType<TreeViewItem>()).FirstOrDefault(item => item.Tag is TemplateItem template
            ? template.Path == path
            : path.Length == 0);

    /// <summary>Selects (and reveals) the item at <paramref name="path"/>.</summary>
    internal bool Select(string path)
    {
        for (var folder = TemplateLibrary.Parent(path); ; folder = TemplateLibrary.Parent(folder))
        {
            if (FindItem(folder) is { } parent)
                parent.IsExpanded = true;
            _expanded.Add(folder);
            if (folder.Length == 0)
                break;
        }
        if (FindItem(path) is not { } item)
            return false;
        Tree.SelectedItem = item;
        item.BringIntoView();
        return true;
    }

    /// <summary>Re-reads the library and the recent list, keeping expansion and selection.</summary>
    internal void Refresh()
    {
        var selected = SelectedItem?.Path;
        CancelRename();
        Tree.Items.Clear();
        var root = CreateItem(null, _language["TemplateBrowserRoot"]);
        AddChildren(root, string.Empty);
        root.IsExpanded = true;
        Tree.Items.Add(root);
        if (selected != null)
            Select(selected);
        RefreshRecent();
    }

    internal void RefreshRecent()
    {
        RecentList.Items.Clear();
        if (_settings == null)
            return;
        foreach (var template in TemplateRecentList.Read(_settings, _library))
        {
            var item = new ListBoxItem { Tag = template, Content = CreateHeader(TemplateIcon, template.Name) };
            AutomationProperties.SetName(item, template.Name);
            ToolTip.SetTip(item, template.Path);
            RecentList.Items.Add(item);
        }
    }

    /// <summary>Opens a copy of the template and records it as recently used (P2-003 §5, §7.1).</summary>
    internal async Task OpenAsync(TemplateItem template)
    {
        if (template.Kind != TemplateItemKind.Template || Host == null)
            return;
        await Host.OpenAsync(template);
        if (_settings != null)
        {
            TemplateRecentList.Record(_settings, template.Path);
            RefreshRecent();
        }
    }

    /// <summary>Builds the context menu for an item; null is the root folder (P2-003 §6).</summary>
    internal ContextMenu BuildContextMenu(TemplateItem? item)
    {
        var menu = new ContextMenu();
        if (item is { Kind: TemplateItemKind.Template })
        {
            menu.Items.Add(Item("TemplateBrowserOpen", () => OpenAsync(item), gesture: "Enter"));
            menu.Items.Add(Item("TemplateBrowserEdit", () => Host?.EditAsync(item)));
            menu.Items.Add(new Separator());
            menu.Items.Add(Item("TemplateBrowserCut", () => SetClipboard(item, move: true), !item.IsReadOnly, "Ctrl+X"));
            menu.Items.Add(Item("TemplateBrowserCopy", () => SetClipboard(item, move: false), gesture: "Ctrl+C"));
            menu.Items.Add(Item("TemplateBrowserDelete", () => DeleteAsync(item), !item.IsReadOnly, "Delete"));
            menu.Items.Add(Item("TemplateBrowserRename", () => BeginRename(item), !item.IsReadOnly, "F2"));
            return menu;
        }

        var folder = item?.Path ?? string.Empty;
        var newMenu = new MenuItem { Name = "TemplateBrowserNew" };
        newMenu.Bind(MenuItem.HeaderProperty, LocExtension.Bind(_language, "TemplateBrowserNew"));
        newMenu.Items.Add(Item("TemplateBrowserNewFolder", () => CreateAsync(folder, TemplateItemKind.Folder)));
        newMenu.Items.Add(Item("TemplateBrowserNewTemplate", () => CreateAsync(folder, TemplateItemKind.Template)));
        menu.Items.Add(newMenu);
        menu.Items.Add(Item("TemplateBrowserPaste", () => PasteAsync(folder), _clipboard != null, "Ctrl+V"));
        var writable = item is { IsReadOnly: false };
        menu.Items.Add(Item("TemplateBrowserDelete", () => DeleteAsync(item!), writable, "Delete"));
        menu.Items.Add(Item("TemplateBrowserRename", () => BeginRename(item!), writable, "F2"));
        menu.Items.Add(Item("TemplateBrowserSearch", () => SearchAsync(folder)));
        return menu;
    }

    /// <summary>Cut (move) or Copy an item to the Template Browser's own clipboard.</summary>
    internal void SetClipboard(TemplateItem item, bool move)
    {
        if (!move || !item.IsReadOnly)
            _clipboard = (item.Path, move);
    }

    /// <summary>Pastes the clipboard item into <paramref name="folder"/>; a cut item is pasted once.</summary>
    internal async Task PasteAsync(string folder)
    {
        if (_clipboard is not { } entry)
            return;
        if (entry.Move)
            _clipboard = null;
        var pasted = await RunAsync("TemplateBrowserPaste", () => _library.Paste(entry.Path, folder, entry.Move));
        if (pasted != null)
        {
            if (entry.Move && _settings != null)
                TemplateRecentList.Rename(_settings, entry.Path, pasted);
            Refresh();
            Select(pasted);
        }
    }

    /// <summary>Creates a folder or empty template with a default unique name and starts editing the
    /// name in place (P2-003 §6 New, §7.3).</summary>
    internal async Task CreateAsync(string folder, TemplateItemKind kind)
    {
        var key = kind == TemplateItemKind.Folder ? "TemplateBrowserNewFolderName" : "TemplateBrowserNewTemplateName";
        var name = _library.UniqueName(folder, _language[key], kind);
        var path = await RunAsync(kind == TemplateItemKind.Folder ? "TemplateBrowserNewFolder" : "TemplateBrowserNewTemplate",
            () => kind == TemplateItemKind.Folder ? _library.CreateFolder(folder, name) : _library.CreateTemplate(folder, name));
        if (path == null)
            return;
        _expanded.Add(folder);
        Refresh();
        if (_library.Find(path) is { } created && Select(path))
            BeginRename(created);
    }

    /// <summary>Deletes a user item after confirmation.</summary>
    internal async Task DeleteAsync(TemplateItem item)
    {
        if (item.IsReadOnly || Host == null || !await Host.ConfirmDeleteAsync(item))
            return;
        if (await RunAsync("TemplateBrowserDelete", () =>
        {
            _library.Delete(item.Path);
            return item.Path;
        }) != null)
        {
            Refresh();
        }
    }

    /// <summary>Starts editing an item's name in the tree (F2, Rename, New ▸ …).</summary>
    internal void BeginRename(TemplateItem item)
    {
        if (item.IsReadOnly || FindItem(item.Path) is not { Header: Panel header } treeItem)
            return;
        CancelRename();
        var label = header.Children.OfType<TextBlock>().First();
        var box = new TextBox
        {
            Name = "TemplateBrowserRenameBox",
            Text = item.Name,
            MinWidth = 120,
            Padding = new Thickness(2, 0),
            VerticalAlignment = VerticalAlignment.Center
        };
        box.Bind(AutomationProperties.NameProperty, LocExtension.Bind(_language, "TemplateBrowserRename"));
        _rename = new RenameSession(item, treeItem, label, box);
        label.IsVisible = false;
        header.Children.Add(box);
        box.AddHandler(KeyDownEvent, (_, e) =>
        {
            if (e.Key == Key.Enter)
            {
                e.Handled = true;
                _ = CommitRenameAsync();
            }
            else if (e.Key == Key.Escape)
            {
                e.Handled = true;
                CancelRename();
                Tree.Focus();
            }
        }, RoutingStrategies.Tunnel);
        box.LostFocus += (_, _) =>
        {
            if (_rename?.Box == box)
                _ = CommitRenameAsync();
        };
        box.AttachedToVisualTree += (_, _) => Dispatcher.UIThread.Post(() =>
        {
            box.Focus();
            box.SelectAll();
        }, DispatcherPriority.Input);
    }

    /// <summary>Applies the name typed in the in-place editor.</summary>
    internal async Task CommitRenameAsync()
    {
        if (_rename is not { } session)
            return;
        var name = session.Box.Text?.Trim() ?? string.Empty;
        CancelRename();
        if (name == session.Item.Name)
            return;
        var folder = TemplateLibrary.Parent(session.Item.Path);
        if (_library.ValidateName(folder, name, session.Item.Kind, session.Item.Path) is { } error)
        {
            if (Host != null)
                await Host.ShowErrorAsync("TemplateBrowserRename", _language.Format(error switch
                {
                    TemplateNameError.Empty => "TemplateBrowserNameEmpty",
                    TemplateNameError.Invalid => "TemplateBrowserNameInvalid",
                    _ => "TemplateBrowserNameExists"
                }, name));
            return;
        }
        var renamed = await RunAsync("TemplateBrowserRename", () => _library.Rename(session.Item.Path, name));
        if (renamed == null)
            return;
        if (_settings != null)
            TemplateRecentList.Rename(_settings, session.Item.Path, renamed);
        if (session.Item.Kind == TemplateItemKind.Folder && _expanded.Remove(session.Item.Path))
            _expanded.Add(renamed);
        Refresh();
        Select(renamed);
        Tree.Focus();
    }

    /// <summary>Selects the first template below <paramref name="folder"/> whose name contains the
    /// text the user enters (§6 Search... †).</summary>
    internal async Task SearchAsync(string folder)
    {
        if (Host == null || await Host.PromptSearchAsync() is not { Length: > 0 } text)
            return;
        if (FindTemplate(folder, text.Trim()) is { } match)
        {
            Select(match.Path);
            Tree.Focus();
        }
        else
        {
            await Host.ShowErrorAsync("TemplateBrowserSearchTitle", _language.Format("TemplateBrowserSearchNone", text.Trim()));
        }
    }

    private TemplateItem? FindTemplate(string folder, string text)
    {
        foreach (var child in _library.GetChildren(folder))
        {
            if (child.Kind == TemplateItemKind.Template)
            {
                if (child.Name.Contains(text, StringComparison.CurrentCultureIgnoreCase))
                    return child;
            }
            else if (FindTemplate(child.Path, text) is { } nested)
            {
                return nested;
            }
        }
        return null;
    }

    private void CancelRename()
    {
        if (_rename is not { } session)
            return;
        _rename = null;
        session.Label.IsVisible = true;
        (session.TreeItem.Header as Panel)?.Children.Remove(session.Box);
    }

    private async Task<string?> RunAsync(string titleKey, Func<string> action)
    {
        try
        {
            return action();
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException
            or InvalidOperationException)
        {
            Refresh();
            if (Host != null)
                await Host.ShowErrorAsync(titleKey, error.Message);
            return null;
        }
    }

    private void OnTreeKeyDown(object? sender, KeyEventArgs e)
    {
        if (_rename != null || Tree.SelectedItem is not TreeViewItem selected)
            return;
        var item = selected.Tag as TemplateItem;
        var folder = item is { Kind: TemplateItemKind.Template } ? TemplateLibrary.Parent(item.Path) : item?.Path ?? string.Empty;
        var writable = item is { IsReadOnly: false };
        Task? action = (e.Key, e.KeyModifiers) switch
        {
            (Key.Enter, KeyModifiers.None) when item is { Kind: TemplateItemKind.Template } => OpenAsync(item),
            (Key.F2, KeyModifiers.None) when writable => Done(() => BeginRename(item!)),
            (Key.Delete, KeyModifiers.None) when writable => DeleteAsync(item!),
            (Key.X, KeyModifiers.Control) when writable => Done(() => SetClipboard(item!, move: true)),
            (Key.C, KeyModifiers.Control) when item != null => Done(() => SetClipboard(item, move: false)),
            (Key.V, KeyModifiers.Control) when _clipboard != null => PasteAsync(folder),
            _ => null
        };
        if (action != null)
            e.Handled = true;

        static Task Done(Action act)
        {
            act();
            return Task.CompletedTask;
        }
    }

    private void OnTreePointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (!e.GetCurrentPoint(Tree).Properties.IsLeftButtonPressed || _rename != null)
            return;
        if (ItemFrom(e.Source) is { Kind: TemplateItemKind.Template } item)
        {
            _dragStart = e.GetPosition(Tree);
            _dragPressedArgs = e;
            _dragCandidate = item;
        }
    }

    private async void OnTreePointerMoved(object? sender, PointerEventArgs e)
    {
        if (_dragStart is not { } start || _dragPressedArgs is not { } pressed || _dragCandidate is not { } item)
            return;
        if (!e.GetCurrentPoint(Tree).Properties.IsLeftButtonPressed)
        {
            ClearDragCandidate();
            return;
        }
        var current = e.GetPosition(Tree);
        if (double.Hypot(current.X - start.X, current.Y - start.Y) < DragThreshold)
            return;
        ClearDragCandidate();
        if (CreateDragData(item) is { } data)
            await DragDrop.DoDragDropAsync(pressed, data, DragDropEffects.Copy);
    }

    /// <summary>Drag payload that a query editor inserts at the drop point (P2-003 §5 †).</summary>
    internal DataTransfer? CreateDragData(TemplateItem item)
    {
        string text;
        try
        {
            text = _library.ReadText(item.Path);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return null;
        }
        var data = new DataTransfer();
        data.Add(DataTransferItem.Create(ObjectExplorerDragDrop.NodeTextFormat, text));
        data.Add(DataTransferItem.CreateText(text));
        return data;
    }

    private void ClearDragCandidate()
    {
        _dragStart = null;
        _dragPressedArgs = null;
        _dragCandidate = null;
    }

    private static TemplateItem? ItemFrom(object? source) =>
        (source as Control)?.FindAncestorOfType<TreeViewItem>(includeSelf: true)?.Tag as TemplateItem;

    private void AddChildren(TreeViewItem parent, string folder)
    {
        foreach (var child in _library.GetChildren(folder))
        {
            var item = CreateItem(child, child.Name);
            if (child.Kind == TemplateItemKind.Folder)
            {
                AddChildren(item, child.Path);
                item.IsExpanded = _expanded.Contains(child.Path);
            }
            parent.Items.Add(item);
        }
    }

    private TreeViewItem CreateItem(TemplateItem? template, string text)
    {
        var item = new TreeViewItem
        {
            Header = CreateHeader(template is { Kind: TemplateItemKind.Template } ? TemplateIcon : FolderIcon, text),
            Tag = template
        };
        AutomationProperties.SetName(item, text);
        var path = template?.Path ?? string.Empty;
        item.PropertyChanged += (_, e) =>
        {
            if (e.Property != TreeViewItem.IsExpandedProperty)
                return;
            if (item.IsExpanded)
                _expanded.Add(path);
            else
                _expanded.Remove(path);
        };
        item.ContextRequested += (_, e) =>
        {
            if (!ReferenceEquals((e.Source as Control)?.FindAncestorOfType<TreeViewItem>(includeSelf: true), item))
                return;
            Tree.SelectedItem = item;
            BuildContextMenu(template).Open(item);
            e.Handled = true;
        };
        return item;
    }

    private static StackPanel CreateHeader(string icon, string text)
    {
        var path = new Avalonia.Controls.Shapes.Path
        {
            Width = 16,
            Height = 16,
            Data = Geometry.Parse(icon),
            StrokeThickness = 1.3,
            StrokeLineCap = PenLineCap.Round,
            StrokeJoin = PenLineJoin.Round,
            Stretch = Stretch.None
        };
        path.Bind(Avalonia.Controls.Shapes.Shape.StrokeProperty, new DynamicResourceExtension("TextBrush"));
        return new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 4,
            Children = { path, new TextBlock { Text = text, VerticalAlignment = VerticalAlignment.Center } }
        };
    }

    private MenuItem Item(string key, Func<Task?> action, bool enabled = true, string? gesture = null)
    {
        var item = new MenuItem { Name = key, IsEnabled = enabled };
        item.Bind(MenuItem.HeaderProperty, LocExtension.Bind(_language, key));
        if (gesture != null)
            item.InputGesture = KeyGesture.Parse(gesture);
        item.Click += (_, _) => _ = action();
        return item;
    }

    private MenuItem Item(string key, Action action, bool enabled = true, string? gesture = null) =>
        Item(key, () =>
        {
            action();
            return Task.CompletedTask;
        }, enabled, gesture);

    private static IEnumerable<TreeViewItem> Descendants(IEnumerable<TreeViewItem> items)
    {
        foreach (var item in items)
        {
            yield return item;
            foreach (var child in Descendants(item.Items.OfType<TreeViewItem>()))
                yield return child;
        }
    }

    private void LanguageChanged(object? sender, PropertyChangedEventArgs e) => Refresh();

    private sealed record RenameSession(TemplateItem Item, TreeViewItem TreeItem, TextBlock Label, TextBox Box);
}
