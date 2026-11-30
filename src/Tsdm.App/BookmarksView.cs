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

/// <summary>Bookmarks tool window (QE-002 §7 Bookmarks 4): toolbar, folder/bookmark tree with
/// enable check boxes, rename, delete, drag-and-drop into folders, and context menu.</summary>
internal sealed class BookmarksView : DockPanel
{
    private const double DragThreshold = 5;
    private static readonly DataFormat<string> BookmarkDragFormat = DataFormat.CreateStringApplicationFormat("tsdm-bookmark-id");
    private static readonly DataFormat<string> FolderDragFormat = DataFormat.CreateStringApplicationFormat("tsdm-bookmark-folder-id");

    // Original 16×16 stroke icons for the Bookmarks window toolbar.
    private static readonly Dictionary<string, string> IconGeometry = new(StringComparer.Ordinal)
    {
        ["ToggleBookmark"] = "M4,2.5 H12 V13.5 L8,10.5 L4,13.5 Z",
        ["NewFolder"] = "M1.5,4 H6 L7.5,5.5 H14.5 V12.5 H1.5 Z M8,7.2 V11.2 M6,9.2 H10",
        ["PreviousBookmark"] = "M4,3 H11 V13 L7.5,10.5 L4,13 Z M14,5 L11.5,8 L14,11",
        ["NextBookmark"] = "M5,3 H12 V13 L8.5,10.5 L5,13 Z M2,5 L4.5,8 L2,11",
        ["PreviousBookmarkInFolder"] = "M1.5,4 H5.5 L7,5.5 H13.5 V12.5 H1.5 Z M9.5,7 L7,9 L9.5,11",
        ["NextBookmarkInFolder"] = "M1.5,4 H5.5 L7,5.5 H13.5 V12.5 H1.5 Z M6.5,7 L9,9 L6.5,11",
        ["EnableAllBookmarks"] = "M3,2.5 H9.5 V11 L6.25,8.7 L3,11 Z M6.5,5 H13 V13.5 L9.75,11.2 L6.5,13.5 Z",
        ["Delete"] = "M3.5,3.5 L12.5,12.5 M12.5,3.5 L3.5,12.5"
    };

    private readonly Localizer _language;
    private readonly CommandRegistry _commands;
    private readonly BookmarkStore _store;
    private readonly TreeView _tree;
    private readonly Button _deleteButton;
    private readonly Button _newFolderButton;
    private readonly Dictionary<Guid, bool> _expandedFolders = [];
    private Guid? _selectedBookmarkId;
    private Guid? _selectedFolderId;
    private Guid? _editingId;
    private bool _editingIsFolder;
    private bool _rebuilding;
    private Point? _dragStart;
    private PointerPressedEventArgs? _dragPressedArgs;
    private object? _dragCandidate;

    public BookmarksView(Localizer language, CommandRegistry commands, BookmarkStore store)
    {
        _language = language;
        _commands = commands;
        _store = store;

        Name = "BookmarksView";
        this.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "BookmarksWindow"));

        var toolbarBorder = new Border { Classes = { "toolbar" } };
        var toolbarPanel = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 2,
            Margin = new Thickness(4, 2)
        };

        toolbarPanel.Children.Add(CreateCommandButton("ToggleBookmark", "BookmarksToggleTooltip"));
        _newFolderButton = CreateActionButton("NewFolder", "BookmarksNewFolderTooltip", () => CreateNewFolder());
        toolbarPanel.Children.Add(_newFolderButton);
        toolbarPanel.Children.Add(CreateSeparator());
        toolbarPanel.Children.Add(CreateCommandButton("PreviousBookmark", "BookmarksPreviousTooltip"));
        toolbarPanel.Children.Add(CreateCommandButton("NextBookmark", "BookmarksNextTooltip"));
        toolbarPanel.Children.Add(CreateCommandButton("PreviousBookmarkInFolder", "BookmarksPreviousInFolderTooltip"));
        toolbarPanel.Children.Add(CreateCommandButton("NextBookmarkInFolder", "BookmarksNextInFolderTooltip"));
        toolbarPanel.Children.Add(CreateSeparator());
        toolbarPanel.Children.Add(CreateCommandButton("EnableAllBookmarks", "BookmarksToggleAllTooltip"));
        _deleteButton = CreateActionButton("Delete", "BookmarksDeleteTooltip", () => DeleteSelected());
        toolbarPanel.Children.Add(_deleteButton);

        toolbarBorder.Child = toolbarPanel;
        DockPanel.SetDock(toolbarBorder, Avalonia.Controls.Dock.Top);
        Children.Add(toolbarBorder);

        var header = BuildColumnHeader();
        DockPanel.SetDock(header, Avalonia.Controls.Dock.Top);
        Children.Add(header);

        _tree = new TreeView
        {
            Name = "BookmarksTree",
            SelectionMode = SelectionMode.Single
        };
        _tree.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "BookmarksWindow"));
        _tree.SelectionChanged += (_, _) => OnTreeSelectionChanged();
        _tree.AddHandler(KeyDownEvent, OnTreeKeyDown, RoutingStrategies.Tunnel);
        _tree.AddHandler(PointerPressedEvent, OnTreePointerPressed, RoutingStrategies.Tunnel);
        _tree.AddHandler(PointerMovedEvent, OnTreePointerMoved, RoutingStrategies.Tunnel);
        _tree.AddHandler(PointerReleasedEvent, (_, _) => ClearDragCandidate(), RoutingStrategies.Tunnel);
        DragDrop.SetAllowDrop(_tree, true);
        _tree.AddHandler(DragDrop.DragOverEvent, OnTreeDragOver);
        _tree.AddHandler(DragDrop.DropEvent, OnTreeDrop);

        Children.Add(_tree);

        _store.Changed += StoreChanged;
        AttachedToVisualTree += (_, _) => _language.PropertyChanged += LanguageChanged;
        DetachedFromVisualTree += (_, _) => _language.PropertyChanged -= LanguageChanged;

        RebuildTree();
        UpdateLocalButtonStates();
    }

    internal TreeView Tree => _tree;

    internal event EventHandler? SelectionChanged;

    internal event Action<BookmarkEntry>? NavigateRequested;

    /// <summary>The currently selected folder, or the parent folder of the currently selected bookmark.</summary>
    internal Guid? ActiveFolderId
    {
        get
        {
            if (_selectedFolderId is { } folderId && _store.GetFolder(folderId) != null)
                return folderId;
            if (_selectedBookmarkId is { } bookmarkId && _store.GetBookmark(bookmarkId) is { FolderId: { } parent })
                return parent;
            return null;
        }
    }

    internal Guid? SelectedBookmarkId => _selectedBookmarkId;

    internal Guid? SelectedFolderId => _selectedFolderId;

    internal void FocusList() => _tree.Focus();

    internal void SelectBookmark(Guid bookmarkId)
    {
        _selectedBookmarkId = bookmarkId;
        _selectedFolderId = null;
        SelectMatchingItem();
        UpdateLocalButtonStates();
        SelectionChanged?.Invoke(this, EventArgs.Empty);
    }

    internal void SelectFolder(Guid folderId)
    {
        _selectedFolderId = folderId;
        _selectedBookmarkId = null;
        SelectMatchingItem();
        UpdateLocalButtonStates();
        SelectionChanged?.Invoke(this, EventArgs.Empty);
    }

    internal BookmarkFolder CreateNewFolder()
    {
        var parentId = _selectedFolderId is { } fid && _store.GetFolder(fid) != null
            ? (Guid?)fid
            : null;
        var folder = _store.CreateFolder(parentFolderId: parentId, nameFactory: n => _language.Format("BookmarkDefaultFolderName", n));
        _expandedFolders[folder.Id] = true;
        if (parentId is { } pid)
            _expandedFolders[pid] = true;
        _selectedFolderId = folder.Id;
        _selectedBookmarkId = null;
        RebuildTree();
        UpdateLocalButtonStates();
        SelectionChanged?.Invoke(this, EventArgs.Empty);
        return folder;
    }

    internal bool DeleteSelected()
    {
        if (_selectedBookmarkId is { } bookmarkId)
            return _store.DeleteBookmark(bookmarkId);
        if (_selectedFolderId is { } folderId)
            return _store.DeleteFolder(folderId);
        return false;
    }

    internal void BeginRenameSelected()
    {
        if (_selectedBookmarkId is { } bookmarkId && _store.GetBookmark(bookmarkId) != null)
        {
            _editingId = bookmarkId;
            _editingIsFolder = false;
            RebuildTree();
        }
        else if (_selectedFolderId is { } folderId && _store.GetFolder(folderId) != null)
        {
            _editingId = folderId;
            _editingIsFolder = true;
            RebuildTree();
        }
    }

    private Border BuildColumnHeader()
    {
        var grid = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("28,*,160,60"),
            Margin = new Thickness(18, 2, 8, 2)
        };

        AddHeaderCell("BookmarksColumnName", 1);
        AddHeaderCell("BookmarksColumnFile", 2);
        AddHeaderCell("BookmarksColumnLine", 3);

        var border = new Border
        {
            BorderThickness = new Thickness(0, 0, 0, 1),
            Child = grid
        };
        border.Bind(Border.BackgroundProperty, new DynamicResourceExtension("HeaderBrush"));
        border.Bind(Border.BorderBrushProperty, new DynamicResourceExtension("BorderBrush"));
        return border;

        void AddHeaderCell(string key, int column)
        {
            var text = new TextBlock
            {
                FontWeight = FontWeight.SemiBold,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(4, 2)
            };
            text.Bind(TextBlock.TextProperty, LocExtension.Bind(_language, key));
            Grid.SetColumn(text, column);
            grid.Children.Add(text);
        }
    }

    private Button CreateCommandButton(string commandName, string tooltipKey)
    {
        var button = new Button
        {
            Name = $"BookmarksToolbar_{commandName}",
            Content = CreateIcon(commandName),
            Command = _commands[commandName],
            Classes = { "standardToolButton" }
        };
        button.Bind(ToolTip.TipProperty, LocExtension.Bind(_language, tooltipKey));
        button.Bind(AutomationProperties.NameProperty, LocExtension.Bind(_language, tooltipKey));
        return button;
    }

    private Button CreateActionButton(string iconKey, string tooltipKey, Action action)
    {
        var button = new Button
        {
            Name = $"BookmarksToolbar_{iconKey}",
            Content = CreateIcon(iconKey),
            Classes = { "standardToolButton" }
        };
        button.Click += (_, _) => action();
        button.Bind(ToolTip.TipProperty, LocExtension.Bind(_language, tooltipKey));
        button.Bind(AutomationProperties.NameProperty, LocExtension.Bind(_language, tooltipKey));
        return button;
    }

    private static Control CreateIcon(string key)
    {
        var path = new Avalonia.Controls.Shapes.Path
        {
            Width = 16,
            Height = 16,
            Data = Geometry.Parse(IconGeometry[key]),
            StrokeThickness = 1.3,
            StrokeLineCap = PenLineCap.Round,
            StrokeJoin = PenLineJoin.Round,
            Stretch = Stretch.None
        };
        path.Bind(Avalonia.Controls.Shapes.Shape.StrokeProperty, new DynamicResourceExtension("TextBrush"));
        return path;
    }

    private static Border CreateSeparator()
    {
        var separator = new Border();
        separator.Classes.Add("toolbarSeparator");
        return separator;
    }

    private void StoreChanged(object? sender, EventArgs e)
    {
        if (Dispatcher.UIThread.CheckAccess())
        {
            RefreshFromStore();
        }
        else
        {
            Dispatcher.UIThread.Post(RefreshFromStore);
        }
    }

    private void RefreshFromStore()
    {
        if (_selectedBookmarkId is { } bid && _store.GetBookmark(bid) == null)
            _selectedBookmarkId = null;
        if (_selectedFolderId is { } fid && _store.GetFolder(fid) == null)
            _selectedFolderId = null;
        RebuildTree();
        UpdateLocalButtonStates();
        SelectionChanged?.Invoke(this, EventArgs.Empty);
    }

    private void LanguageChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == "Item[]")
            RebuildTree();
    }

    private void RebuildTree()
    {
        _rebuilding = true;
        try
        {
            _tree.Items.Clear();
            foreach (var folder in _store.GetChildFolders(null))
                _tree.Items.Add(BuildFolderItem(folder));
            foreach (var bookmark in _store.GetFolderBookmarks(null))
                _tree.Items.Add(BuildBookmarkItem(bookmark));
            SelectMatchingItem();
        }
        finally
        {
            _rebuilding = false;
        }
    }

    private TreeViewItem BuildFolderItem(BookmarkFolder folder)
    {
        var expanded = _expandedFolders.GetValueOrDefault(folder.Id, true);
        var item = new TreeViewItem
        {
            Name = $"BookmarkFolder_{folder.Id:N}",
            Tag = folder,
            IsExpanded = expanded,
            Header = BuildFolderHeader(folder),
            ContextMenu = BuildFolderContextMenu(folder)
        };
        item.Bind(AutomationProperties.NameProperty, new Avalonia.Data.Binding { Source = folder.Name });
        item.PropertyChanged += (_, args) =>
        {
            if (args.Property == TreeViewItem.IsExpandedProperty)
                _expandedFolders[folder.Id] = item.IsExpanded;
        };

        foreach (var childFolder in _store.GetChildFolders(folder.Id))
            item.Items.Add(BuildFolderItem(childFolder));
        foreach (var bookmark in _store.GetFolderBookmarks(folder.Id))
            item.Items.Add(BuildBookmarkItem(bookmark));

        return item;
    }

    private Control BuildFolderHeader(BookmarkFolder folder)
    {
        var panel = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 6,
            VerticalAlignment = VerticalAlignment.Center
        };
        var icon = new Avalonia.Controls.Shapes.Path
        {
            Width = 14,
            Height = 14,
            Data = Geometry.Parse("M1,3.5 H5.5 L7,5 H13 V11.5 H1 Z"),
            StrokeThickness = 1.2,
            Stretch = Stretch.None,
            VerticalAlignment = VerticalAlignment.Center
        };
        icon.Bind(Avalonia.Controls.Shapes.Shape.StrokeProperty, new DynamicResourceExtension("TextBrush"));
        panel.Children.Add(icon);

        if (_editingIsFolder && _editingId == folder.Id)
            panel.Children.Add(CreateInlineRenameBox(folder.Name, name => _store.RenameFolder(folder.Id, name)));
        else
            panel.Children.Add(new TextBlock { Text = folder.Name, VerticalAlignment = VerticalAlignment.Center });

        return panel;
    }

    private TreeViewItem BuildBookmarkItem(BookmarkEntry bookmark)
    {
        var item = new TreeViewItem
        {
            Name = $"BookmarkRow_{bookmark.Id:N}",
            Tag = bookmark,
            Header = BuildBookmarkHeader(bookmark),
            ContextMenu = BuildBookmarkContextMenu(bookmark)
        };
        item.DoubleTapped += (_, args) =>
        {
            if (args.Source is Control src && src.FindAncestorOfType<CheckBox>(includeSelf: true) != null)
                return;
            args.Handled = true;
            NavigateRequested?.Invoke(bookmark);
        };
        return item;
    }

    private Control BuildBookmarkHeader(BookmarkEntry bookmark)
    {
        var grid = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("28,*,160,60"),
            VerticalAlignment = VerticalAlignment.Center
        };

        var checkBox = new CheckBox
        {
            Name = "BookmarkEnabledCheckBox",
            IsChecked = bookmark.IsEnabled,
            VerticalAlignment = VerticalAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Center,
            MinWidth = 0,
            Padding = new Thickness(0)
        };
        AutomationProperties.SetName(checkBox, _language.Format("BookmarkEnableCheckBoxName", bookmark.Name));
        checkBox.IsCheckedChanged += (_, _) =>
        {
            if (_rebuilding)
                return;
            _store.SetEnabled(bookmark.Id, checkBox.IsChecked == true);
        };
        Grid.SetColumn(checkBox, 0);
        grid.Children.Add(checkBox);

        var namePanel = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 6,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(4, 0)
        };
        var glyph = new Avalonia.Controls.Shapes.Path
        {
            Width = 12,
            Height = 14,
            Data = Geometry.Parse("M2,1.5 H10 V12.5 L6,9.5 L2,12.5 Z"),
            StrokeThickness = 1.2,
            Stretch = Stretch.None,
            VerticalAlignment = VerticalAlignment.Center
        };
        if (bookmark.IsEnabled)
        {
            glyph.Bind(Avalonia.Controls.Shapes.Shape.FillProperty, new DynamicResourceExtension("BookmarkBrush"));
            glyph.Bind(Avalonia.Controls.Shapes.Shape.StrokeProperty, new DynamicResourceExtension("BookmarkBorderBrush"));
        }
        else
        {
            glyph.Bind(Avalonia.Controls.Shapes.Shape.StrokeProperty, new DynamicResourceExtension("BookmarkDisabledBrush"));
        }
        namePanel.Children.Add(glyph);

        if (!_editingIsFolder && _editingId == bookmark.Id)
        {
            namePanel.Children.Add(CreateInlineRenameBox(bookmark.Name, name => _store.RenameBookmark(bookmark.Id, name)));
        }
        else
        {
            var nameText = new TextBlock
            {
                Text = bookmark.Name,
                VerticalAlignment = VerticalAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis,
                Opacity = bookmark.IsEnabled ? 1.0 : 0.6
            };
            namePanel.Children.Add(nameText);
        }
        Grid.SetColumn(namePanel, 1);
        grid.Children.Add(namePanel);

        var fileText = new TextBlock
        {
            Text = bookmark.FileName,
            VerticalAlignment = VerticalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis,
            Margin = new Thickness(4, 0),
            Opacity = bookmark.IsEnabled ? 1.0 : 0.6
        };
        Grid.SetColumn(fileText, 2);
        grid.Children.Add(fileText);

        var lineText = new TextBlock
        {
            Text = bookmark.LineNumber.ToString(System.Globalization.CultureInfo.InvariantCulture),
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(4, 0),
            Opacity = bookmark.IsEnabled ? 1.0 : 0.6
        };
        Grid.SetColumn(lineText, 3);
        grid.Children.Add(lineText);

        return grid;
    }

    private TextBox CreateInlineRenameBox(string initialName, Func<string, bool> commit)
    {
        var box = new TextBox
        {
            Name = "BookmarkRenameBox",
            Text = initialName,
            MinWidth = 120,
            Padding = new Thickness(3, 1)
        };
        box.Bind(AutomationProperties.NameProperty, LocExtension.Bind(_language, "BookmarksRename"));
        var completed = false;

        void Finish(bool save)
        {
            if (completed)
                return;
            completed = true;
            var text = box.Text ?? string.Empty;
            _editingId = null;
            if (save && !string.IsNullOrWhiteSpace(text))
                commit(text);
            else
                RebuildTree();
        }

        box.AddHandler(KeyDownEvent, (_, e) =>
        {
            if (e.Key == Key.Enter)
            {
                e.Handled = true;
                Finish(save: true);
            }
            else if (e.Key == Key.Escape)
            {
                e.Handled = true;
                Finish(save: false);
            }
        }, RoutingStrategies.Tunnel);
        box.LostFocus += (_, _) => Finish(save: true);
        box.AttachedToVisualTree += (_, _) => Dispatcher.UIThread.Post(() =>
        {
            box.Focus();
            box.SelectAll();
        }, DispatcherPriority.Input);
        return box;
    }

    private ContextMenu BuildBookmarkContextMenu(BookmarkEntry bookmark)
    {
        var menu = new ContextMenu();
        menu.Items.Add(CreateMenuItem("BookmarksDelete", () => _store.DeleteBookmark(bookmark.Id)));
        menu.Items.Add(CreateMenuItem("BookmarksRename", () =>
        {
            _selectedBookmarkId = bookmark.Id;
            _selectedFolderId = null;
            BeginRenameSelected();
        }));
        menu.Items.Add(CreateMenuItem(
            bookmark.IsEnabled ? "BookmarksDisableBookmark" : "BookmarksEnableBookmark",
            () => _store.ToggleEnabled(bookmark.Id)));
        menu.Items.Add(CreateMenuItem(
            _store.HasEnabledBookmarks ? "BookmarksDisableAll" : "BookmarksEnableAll",
            () => _store.ToggleAllEnabled()));
        return menu;
    }

    private ContextMenu BuildFolderContextMenu(BookmarkFolder folder)
    {
        var menu = new ContextMenu();
        menu.Items.Add(CreateMenuItem("BookmarksDelete", () => _store.DeleteFolder(folder.Id)));
        menu.Items.Add(CreateMenuItem("BookmarksRename", () =>
        {
            _selectedFolderId = folder.Id;
            _selectedBookmarkId = null;
            BeginRenameSelected();
        }));
        menu.Items.Add(CreateMenuItem(
            _store.HasEnabledBookmarks ? "BookmarksDisableAll" : "BookmarksEnableAll",
            () => _store.ToggleAllEnabled()));
        return menu;
    }

    private MenuItem CreateMenuItem(string key, Action action)
    {
        var item = new MenuItem { Name = key };
        item.Bind(MenuItem.HeaderProperty, LocExtension.Bind(_language, key));
        item.Click += (_, _) => action();
        return item;
    }

    private void SelectMatchingItem()
    {
        var target = FindItemByTag(_tree.Items, _selectedBookmarkId, _selectedFolderId);
        if (!ReferenceEquals(_tree.SelectedItem, target))
            _tree.SelectedItem = target;
    }

    private static TreeViewItem? FindItemByTag(ItemCollection items, Guid? bookmarkId, Guid? folderId)
    {
        foreach (var obj in items)
        {
            if (obj is not TreeViewItem item)
                continue;
            if (bookmarkId is { } bid && item.Tag is BookmarkEntry b && b.Id == bid)
                return item;
            if (folderId is { } fid && item.Tag is BookmarkFolder f && f.Id == fid)
                return item;
            var nested = FindItemByTag(item.Items, bookmarkId, folderId);
            if (nested != null)
                return nested;
        }
        return null;
    }

    private void OnTreeSelectionChanged()
    {
        if (_rebuilding)
            return;

        if (_tree.SelectedItem is TreeViewItem item)
        {
            if (item.Tag is BookmarkEntry bookmark)
            {
                _selectedBookmarkId = bookmark.Id;
                _selectedFolderId = null;
            }
            else if (item.Tag is BookmarkFolder folder)
            {
                _selectedFolderId = folder.Id;
                _selectedBookmarkId = null;
            }
        }
        else
        {
            _selectedBookmarkId = null;
            _selectedFolderId = null;
        }

        UpdateLocalButtonStates();
        SelectionChanged?.Invoke(this, EventArgs.Empty);
    }

    private void UpdateLocalButtonStates()
    {
        _deleteButton.IsEnabled = _selectedBookmarkId != null || _selectedFolderId != null;
    }

    private void OnTreeKeyDown(object? sender, KeyEventArgs e)
    {
        if (_editingId != null)
            return;

        if (e.Key == Key.F2 && e.KeyModifiers == KeyModifiers.None)
        {
            BeginRenameSelected();
            e.Handled = true;
        }
        else if (e.Key == Key.Delete && e.KeyModifiers == KeyModifiers.None)
        {
            if (DeleteSelected())
                e.Handled = true;
        }
        else if (e.Key == Key.Enter && e.KeyModifiers == KeyModifiers.None &&
            _selectedBookmarkId is { } bid && _store.GetBookmark(bid) is { } bookmark)
        {
            NavigateRequested?.Invoke(bookmark);
            e.Handled = true;
        }
    }

    private void OnTreePointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (!e.GetCurrentPoint(_tree).Properties.IsLeftButtonPressed || _editingId != null)
            return;
        if (e.Source is not Control src || src.FindAncestorOfType<CheckBox>(includeSelf: true) != null)
            return;
        var row = src.FindAncestorOfType<TreeViewItem>(includeSelf: true);
        if (row?.Tag is BookmarkEntry or BookmarkFolder)
        {
            _dragStart = e.GetPosition(_tree);
            _dragPressedArgs = e;
            _dragCandidate = row.Tag;
        }
    }

    private async void OnTreePointerMoved(object? sender, PointerEventArgs e)
    {
        if (_dragStart is not { } start || _dragPressedArgs is not { } pressedArgs || _dragCandidate is not { } candidate)
            return;
        if (!e.GetCurrentPoint(_tree).Properties.IsLeftButtonPressed)
        {
            ClearDragCandidate();
            return;
        }

        var current = e.GetPosition(_tree);
        if (double.Hypot(current.X - start.X, current.Y - start.Y) < DragThreshold)
            return;

        ClearDragCandidate();
        var data = new DataTransfer();
        if (candidate is BookmarkEntry bookmark)
            data.Add(DataTransferItem.Create(BookmarkDragFormat, bookmark.Id.ToString("D")));
        else if (candidate is BookmarkFolder folder)
            data.Add(DataTransferItem.Create(FolderDragFormat, folder.Id.ToString("D")));
        else
            return;

        await DragDrop.DoDragDropAsync(pressedArgs, data, DragDropEffects.Move);
    }

    private void ClearDragCandidate()
    {
        _dragStart = null;
        _dragPressedArgs = null;
        _dragCandidate = null;
    }

    private void OnTreeDragOver(object? sender, DragEventArgs e)
    {
        var hasBookmark = e.DataTransfer.TryGetValue(BookmarkDragFormat) != null;
        var hasFolder = e.DataTransfer.TryGetValue(FolderDragFormat) != null;
        if (!hasBookmark && !hasFolder)
        {
            e.DragEffects = DragDropEffects.None;
            return;
        }

        e.DragEffects = DragDropEffects.Move;
        e.Handled = true;
    }

    private void OnTreeDrop(object? sender, DragEventArgs e)
    {
        var targetFolderId = ResolveDropTargetFolderId(e.Source as Control);
        if (e.DataTransfer.TryGetValue(BookmarkDragFormat) is { } bookmarkText &&
            Guid.TryParse(bookmarkText, out var bookmarkId))
        {
            if (_store.MoveBookmarkToFolder(bookmarkId, targetFolderId) && targetFolderId is { } fid)
                _expandedFolders[fid] = true;
            e.Handled = true;
        }
        else if (e.DataTransfer.TryGetValue(FolderDragFormat) is { } folderText &&
            Guid.TryParse(folderText, out var folderId))
        {
            if (_store.MoveFolderToFolder(folderId, targetFolderId) && targetFolderId is { } fid)
                _expandedFolders[fid] = true;
            e.Handled = true;
        }
    }

    private static Guid? ResolveDropTargetFolderId(Control? source)
    {
        var row = source?.FindAncestorOfType<TreeViewItem>(includeSelf: true);
        return row?.Tag switch
        {
            BookmarkFolder folder => folder.Id,
            BookmarkEntry bookmark => bookmark.FolderId,
            _ => null
        };
    }
}

/// <summary>Modal confirmation dialog shown before clearing bookmarks (QE-002 §7 Bookmarks 3).</summary>
internal sealed class ConfirmClearBookmarksDialog : Window
{
    internal ConfirmClearBookmarksDialog(Localizer language)
    {
        Name = "ConfirmClearBookmarksDialog";
        Bind(TitleProperty, LocExtension.Bind(language, "ProductName"));
        Width = 380;
        SizeToContent = SizeToContent.Height;
        CanResize = false;
        CanMinimize = false;
        CanMaximize = false;
        ShowInTaskbar = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;

        var message = new TextBlock
        {
            Name = "ConfirmClearBookmarksMessage",
            TextWrapping = TextWrapping.Wrap
        };
        message.Bind(TextBlock.TextProperty, LocExtension.Bind(language, "ConfirmClearBookmarksPrompt"));

        var yes = new Button
        {
            Name = "YesButton",
            MinWidth = 75,
            IsDefault = true,
            HorizontalContentAlignment = HorizontalAlignment.Center,
            Classes = { "accent" }
        };
        yes.Bind(ContentControl.ContentProperty, LocExtension.Bind(language, "DialogYes"));
        yes.Click += (_, _) => Close(true);

        var no = new Button
        {
            Name = "NoButton",
            MinWidth = 75,
            IsCancel = true,
            HorizontalContentAlignment = HorizontalAlignment.Center
        };
        no.Bind(ContentControl.ContentProperty, LocExtension.Bind(language, "DialogNo"));
        no.Click += (_, _) => Close(false);

        Content = new StackPanel
        {
            Margin = new Thickness(16),
            Spacing = 12,
            Children =
            {
                message,
                new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    HorizontalAlignment = HorizontalAlignment.Right,
                    Spacing = 8,
                    Children = { yes, no }
                }
            }
        };

        AddHandler(KeyDownEvent, (_, e) =>
        {
            if (e.KeyModifiers != KeyModifiers.None)
                return;
            if (e.Key == Key.Escape)
            {
                e.Handled = true;
                Close(false);
            }
        }, RoutingStrategies.Tunnel);
    }
}
