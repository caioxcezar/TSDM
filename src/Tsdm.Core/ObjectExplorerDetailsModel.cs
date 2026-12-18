using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace Tsdm.Core;

/// <summary>State of the Object Explorer Details document (OE-008 §4, §5, §7): the folder whose
/// children are listed, the row selection, the path bar text, and Back/Forward/Up navigation.</summary>
/// <remarks>The view follows <see cref="ObjectExplorerModel.SelectedNode"/>; navigating inside the
/// details view moves the tree selection to the shown folder so both stay in step.</remarks>
public sealed partial class ObjectExplorerDetailsModel : INotifyPropertyChanged, IDisposable
{
    /// <summary>Separator between node names in the path bar (OE-008 §5).</summary>
    public const string PathSeparator = "\\";

    /// <summary>Maximum number of folders kept in the Back/Forward history.</summary>
    public const int MaxHistoryEntries = 64;

    private readonly ObjectExplorerModel _explorer;
    private readonly SettingsStore? _settings;
    private readonly Dictionary<ObjectExplorerNode, IReadOnlyDictionary<string, object?>> _details =
        new(ReferenceEqualityComparer.Instance);
    private ObjectExplorerDetailsFolderType _folderType;
    private ObjectExplorerDetailsViewState _viewState =
        ObjectExplorerDetailsColumns.DefaultState(ObjectExplorerDetailsFolderType.Generic);
    private CancellationTokenSource? _detailsLoad;
    private readonly Dictionary<ObjectExplorerNode, IReadOnlyDictionary<string, object?>> _paneDetails =
        new(ReferenceEqualityComparer.Instance);
    private CancellationTokenSource? _paneLoad;
    private bool _paneLoadStarted;
    private IReadOnlyList<ObjectExplorerNode> _selectedItems = [];
    private readonly List<HistoryEntry> _history = [];
    private int _historyIndex = -1;
    private ObjectExplorerNode? _currentNode;
    private ObjectExplorerNode? _selectedItem;
    private string? _pendingSelectionKey;
    private bool _movingTree;
    private bool _disposed;

    public ObjectExplorerDetailsModel(ObjectExplorerModel explorer, SettingsStore? settings = null, Func<string, string>? translate = null)
    {
        ArgumentNullException.ThrowIfNull(explorer);
        _explorer = explorer;
        _settings = settings;
        _translate = translate ?? (key => key);
        _explorer.PropertyChanged += OnExplorerPropertyChanged;
        _explorer.NodeRefreshCompleted += OnExplorerNodeRefreshCompleted;
        FollowTree();
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>Raised when the visible columns, the sort, or the loaded column values change, so the list
    /// redraws its header and cells.</summary>
    public event EventHandler? ViewChanged;

    /// <summary>The folder type whose column and sort choice applies to the current folder (OE-008 §5).</summary>
    public ObjectExplorerDetailsFolderType FolderType => _folderType;

    /// <summary>Every column the header check list offers for the current folder type (C-OED-HEADER).</summary>
    public IReadOnlyList<ObjectExplorerDetailsColumn> AvailableColumns => IsSearchView ? SearchColumns : ObjectExplorerDetailsColumns.For(_folderType);

    /// <summary>The shown columns in check-list order; Name is always first (OE-008 §5 Columns).</summary>
    public IReadOnlyList<ObjectExplorerDetailsColumn> VisibleColumns =>
        [.. AvailableColumns.Where(column => IsColumnVisible(column.Id))];

    /// <summary>The column the list is sorted by (OE-008 §7.3).</summary>
    public string SortColumn => _viewState.SortColumn;

    public bool SortDescending => _viewState.SortDescending;

    public bool IsColumnVisible(string columnId) =>
        columnId == ObjectExplorerDetailsColumns.Name || _viewState.Columns.Contains(columnId, StringComparer.Ordinal);

    /// <summary>Header click: sorts ascending by <paramref name="columnId"/>, or flips the direction when it is
    /// already the sort column (OE-008 §7.3).</summary>
    public void ToggleSort(string columnId) =>
        Sort(columnId, string.Equals(columnId, SortColumn, StringComparison.Ordinal) && !SortDescending);

    /// <summary>Sort Ascending / Sort Descending from the header menu (OE-008 §6).</summary>
    public void Sort(string columnId, bool descending)
    {
        if (!AvailableColumns.Any(column => column.Id == columnId))
            return;
        ApplyViewState(_viewState with { SortColumn = columnId, SortDescending = descending });
    }

    /// <summary>Ticks or unticks a column in the header check list; Name cannot be hidden (OE-008 §5).</summary>
    public void SetColumnVisible(string columnId, bool visible)
    {
        if (IsSearchView || columnId == ObjectExplorerDetailsColumns.Name || !AvailableColumns.Any(column => column.Id == columnId) ||
            IsColumnVisible(columnId) == visible)
            return;
        var columns = AvailableColumns
            .Where(column => column.Id == columnId ? visible : _viewState.Columns.Contains(column.Id, StringComparer.Ordinal))
            .Select(column => column.Id)
            .ToArray();
        var sortColumn = !visible && columnId == SortColumn ? ObjectExplorerDetailsColumns.Name : SortColumn;
        var descending = sortColumn == SortColumn && SortDescending;
        ApplyViewState(new ObjectExplorerDetailsViewState(columns, sortColumn, descending));
    }

    /// <summary>Restores the default columns and sort for the current folder type (OE-008 §6 Reset View).</summary>
    public void ResetView() => ApplyViewState(IsSearchView ? DefaultSearchView : ObjectExplorerDetailsColumns.DefaultState(_folderType));

    /// <summary>The displayed text of <paramref name="item"/> in <paramref name="columnId"/>.</summary>
    public string GetCellText(ObjectExplorerNode item, string columnId)
    {
        ArgumentNullException.ThrowIfNull(item);
        return columnId == ObjectExplorerDetailsColumns.Name
            ? item.Text
            : ObjectExplorerDetailsColumns.Format(GetCellValue(item, columnId));
    }

    /// <summary>The Object Explorer tree this view follows.</summary>
    public ObjectExplorerModel Explorer => _explorer;

    /// <summary>The node whose children are listed, or null when nothing is selected in the tree.</summary>
    public ObjectExplorerNode? CurrentNode => _currentNode;

    /// <summary>One entry per child of <see cref="CurrentNode"/> (OE-008 §5 List).</summary>
    public ObservableCollection<ObjectExplorerNode> Items { get; } = [];

    /// <summary>The focused row; Synchronize and the default action use it. Setting it selects only that row.</summary>
    public ObjectExplorerNode? SelectedItem
    {
        get => _selectedItem;
        set
        {
            var normalized = value != null && Items.Contains(value) ? value : null;
            if (ReferenceEquals(_selectedItem, normalized) && _selectedItems.Count == (normalized == null ? 0 : 1))
                return;
            SetSelection(normalized == null ? [] : [normalized], normalized);
        }
    }

    /// <summary>Every selected row (OE-008 §7.4); <see cref="SelectedItem"/> is the first of them.</summary>
    public IReadOnlyList<ObjectExplorerNode> SelectedItems => _selectedItems;

    /// <summary>Replaces the row selection with the listed rows that are shown in the list (Ctrl+click,
    /// Shift+click, Ctrl+A).</summary>
    public void SelectItems(IEnumerable<ObjectExplorerNode> items)
    {
        ArgumentNullException.ThrowIfNull(items);
        var selected = items.Where(Items.Contains).Distinct(ReferenceEqualityComparer.Instance)
            .Cast<ObjectExplorerNode>().ToArray();
        if (selected.Length == _selectedItems.Count && selected.SequenceEqual(_selectedItems, ReferenceEqualityComparer.Instance))
            return;
        SetSelection(selected, selected.FirstOrDefault());
    }

    /// <summary>Property pane content for the current selection (OE-008 §7.5): the selected row's properties
    /// (every column of the folder type except Name), only the count for several rows, or the folder summary.</summary>
    public ObjectExplorerDetailsPane PropertyPane
    {
        get
        {
            if (IsSearchView)
                return new ObjectExplorerDetailsPane(ObjectExplorerDetailsPaneKind.Search, null, Items.Count, []);
            if (_currentNode is not { } folder)
                return ObjectExplorerDetailsPane.Empty;
            if (_selectedItems.Count > 1)
                return new ObjectExplorerDetailsPane(ObjectExplorerDetailsPaneKind.Multiple, null, _selectedItems.Count, []);
            if (_selectedItem is not { } item)
                return new ObjectExplorerDetailsPane(ObjectExplorerDetailsPaneKind.Summary, folder, Items.Count, []);
            ObjectExplorerDetailsProperty[] properties = item.Kind == ObjectExplorerNodeKind.Folder
                ? []
                : [.. AvailableColumns
                    .Where(column => column.Id != ObjectExplorerDetailsColumns.Name)
                    .Select(column => new ObjectExplorerDetailsProperty(column.Id, column.LabelKey,
                        ObjectExplorerDetailsColumns.FormatProperty(GetPropertyValue(item, column.Id))))];
            return new ObjectExplorerDetailsPane(ObjectExplorerDetailsPaneKind.Single, item, 1, properties);
        }
    }

    /// <summary>Path bar text: node names from the server root to <see cref="CurrentNode"/>, separated
    /// by <see cref="PathSeparator"/> (OE-008 §4).</summary>
    public string PathText => _currentNode == null ? string.Empty : BuildPath(_currentNode);

    /// <summary>True while the current folder's children are loading (path bar loading suffix, W-OED).</summary>
    public bool IsLoading => _currentNode?.IsLoading == true;

    public bool CanGoBack => FindReachable(-1) >= 0;

    public bool CanGoForward => FindReachable(1) >= 0;

    /// <summary>Up is enabled everywhere except at a server root (OE-008 §5).</summary>
    public bool CanGoUp => _currentNode?.Parent != null;

    public bool CanSynchronize => _selectedItem is { } item &&
        (!IsSearchView || (_searchResults.TryGetValue(item, out var result) && result.Folders.Length != 0));

    /// <summary>True when at least one row is selected and every selected row is deletable (OE-008 §6, §8).</summary>
    public bool CanDeleteSelection => !IsSearchView && ObjectExplorerContextMenuBuilder.CanDeleteAll(_selectedItems);

    /// <summary>Formats the displayed text of the selected rows for clipboard copy (visible columns,
    /// tab-separated, one row per line; OE-008 §7.4).</summary>
    public string FormatSelectedRowsForCopy()
    {
        if (_selectedItems.Count == 0)
            return string.Empty;

        var columns = VisibleColumns;
        return string.Join(
            Environment.NewLine,
            _selectedItems.Select(item => string.Join('\t', columns.Select(column => GetCellText(item, column.Id)))));
    }

    /// <summary>Filter is enabled when the current folder supports filtering (OE-008 §5).</summary>
    public bool CanFilter => !IsSearchView && _currentNode?.SupportsFiltering == true;

    public bool CanRefresh => _currentNode != null;

    /// <summary>Shows the previous folder in the history.</summary>
    public bool GoBack() => GoToHistory(FindReachable(-1));

    /// <summary>Shows the next folder in the history after <see cref="GoBack"/>.</summary>
    public bool GoForward() => GoToHistory(FindReachable(1));

    /// <summary>Moves to the parent of the current folder and selects the folder just left.</summary>
    public bool GoUp()
    {
        if (_currentNode?.Parent is not { } parent)
            return false;
        var previous = _currentNode;
        Navigate(parent, previous, addHistory: true, moveTree: true);
        return true;
    }

    /// <summary>Drills into a folder or expandable object row and adds a history entry (OE-008 §7.2).
    /// Returns false for leaf rows, whose default action the caller runs instead.</summary>
    public bool Open(ObjectExplorerNode item)
    {
        ArgumentNullException.ThrowIfNull(item);
        if (IsSearchView || !Items.Contains(item) || !IsContainer(item))
            return false;
        Navigate(item, select: null, addHistory: true, moveTree: true);
        return true;
    }

    /// <summary>Selects <see cref="SelectedItem"/> in the Object Explorer tree, expanding its ancestors,
    /// without changing the list (OE-008 §5 Synchronize).</summary>
    public bool Synchronize()
    {
        if (_selectedItem is not { } item || !_explorer.Contains(item))
            return false;
        SelectInTree(item);
        return true;
    }

    /// <summary>Reloads the current folder and keeps the selected row by object identity (OE-008 §7.9).</summary>
    public Task RefreshAsync()
    {
        if (_currentNode is not { } node || !_explorer.Contains(node))
            return Task.CompletedTask;
        if (SearchPattern is { } pattern)
        {
            var selection = _selectedItem == null ? null : _searchResults.GetValueOrDefault(_selectedItem);
            return RunSearchAsync(node, pattern, selection);
        }
        _pendingSelectionKey = _selectedItem?.NodeKey ?? (IsLoading ? _pendingSelectionKey : null);
        return _explorer.RefreshNodeAsync(node);
    }

    public void Dispose()
    {
        if (_disposed)
            return;
        _disposed = true;
        _explorer.PropertyChanged -= OnExplorerPropertyChanged;
        _explorer.NodeRefreshCompleted -= OnExplorerNodeRefreshCompleted;
        Detach(_currentNode);
        CancelDetailsLoad();
        CancelPaneLoad();
        LeaveSearch();
        _currentNode = null;
        _history.Clear();
        Items.Clear();
    }

    private void OnExplorerPropertyChanged(object? sender, PropertyChangedEventArgs args)
    {
        if (args.PropertyName != nameof(ObjectExplorerModel.SelectedNode) || _movingTree || _disposed)
            return;
        if (_explorer.IsRestoringRefreshSelection && _currentNode != null && _explorer.Contains(_currentNode))
            return;
        FollowTree();
    }

    private void OnExplorerNodeRefreshCompleted(object? sender, ObjectExplorerNode node)
    {
        if (_disposed || _movingTree)
            return;
        if (_currentNode != null && !_explorer.Contains(_currentNode))
            FollowTree();
        else
        {
            OnPropertyChanged(nameof(CanGoBack));
            OnPropertyChanged(nameof(CanGoForward));
        }
    }

    /// <summary>Shows the tree's selected node; a leaf shows its parent with the leaf selected (OE-008 §7.1).</summary>
    private void FollowTree()
    {
        var node = _explorer.SelectedNode;
        if (node == null)
        {
            if (_currentNode != null && !_explorer.Contains(_currentNode))
                Navigate(null, select: null, addHistory: false, moveTree: false);
            return;
        }

        if (!IsContainer(node) && node.Parent is { } parent)
            Navigate(parent, node, addHistory: true, moveTree: false);
        else
            Navigate(node, select: null, addHistory: true, moveTree: false);
    }

    private void Navigate(ObjectExplorerNode? folder, ObjectExplorerNode? select, bool addHistory, bool moveTree)
    {
        var leavingSearch = IsSearchView;
        LeaveSearch();
        if (addHistory && folder != null)
        {
            if (CurrentHistoryEntry is { Pattern: null } current && HasSameKeyPath(folder, current.KeyPath))
                _history[_historyIndex] = current with { Node = folder };
            else
                AddHistory(folder, pattern: null);
        }

        if (leavingSearch || !ReferenceEquals(folder, _currentNode))
        {
            Detach(_currentNode);
            _currentNode = folder;
            Attach(folder);
            _pendingSelectionKey = null;
            _details.Clear();
            ResetPaneDetails();
            LoadViewState();
            RebuildItems();
            LoadDetails();
            if (folder != null)
                _ = _explorer.LoadNodeAsync(folder);
        }

        SelectedItem = select;
        if (moveTree && folder != null)
            SelectInTree(folder);

        OnPropertyChanged(nameof(CurrentNode));
        OnPropertyChanged(nameof(PathText));
        OnPropertyChanged(nameof(IsLoading));
        OnPropertyChanged(nameof(CanGoBack));
        OnPropertyChanged(nameof(CanGoForward));
        OnPropertyChanged(nameof(CanGoUp));
        OnPropertyChanged(nameof(CanFilter));
        OnPropertyChanged(nameof(CanRefresh));
        OnPropertyChanged(nameof(PropertyPane));
    }

    private HistoryEntry? CurrentHistoryEntry =>
        _historyIndex >= 0 && _historyIndex < _history.Count ? _history[_historyIndex] : null;

    private int FindReachable(int direction)
    {
        for (var i = _historyIndex + direction; i >= 0 && i < _history.Count; i += direction)
        {
            if (ResolveHistoryNode(i) is { } resolved &&
                (!ReferenceEquals(resolved, _currentNode) || _history[i].Pattern != SearchPattern))
                return i;
        }
        return -1;
    }

    private bool GoToHistory(int index)
    {
        if (index < 0 || ResolveHistoryNode(index) is not { } target)
            return false;
        _historyIndex = index;
        if (_history[index].Pattern is { } pattern)
        {
            Navigate(target, select: null, addHistory: false, moveTree: true);
            _ = RunSearchAsync(target, pattern);
        }
        else
            Navigate(target, select: null, addHistory: false, moveTree: true);
        return true;
    }

    private ObjectExplorerNode? ResolveHistoryNode(int index)
    {
        var entry = _history[index];
        if (_explorer.Contains(entry.Node))
            return entry.Node;

        var resolved = ResolveKeyPath(entry.KeyPath);
        if (resolved != null)
            _history[index] = entry with { Node = resolved };
        return resolved;
    }

    private ObjectExplorerNode? ResolveKeyPath(IReadOnlyList<string> keyPath)
    {
        if (keyPath.Count == 0)
            return null;

        ObjectExplorerNode? current = null;
        foreach (var root in _explorer.Roots)
        {
            if (string.Equals(root.NodeKey, keyPath[0], StringComparison.Ordinal))
            {
                current = root;
                break;
            }
        }

        if (current == null)
            return null;

        for (var i = 1; i < keyPath.Count; i++)
        {
            ObjectExplorerNode? next = null;
            foreach (var child in current.Children)
            {
                if (string.Equals(child.NodeKey, keyPath[i], StringComparison.Ordinal))
                {
                    next = child;
                    break;
                }
            }

            if (next == null)
                return null;
            current = next;
        }

        return current;
    }

    private static bool IsContainer(ObjectExplorerNode node) =>
        node.Kind == ObjectExplorerNodeKind.Folder || node.HasLazyChildren || node.Children.Count > 0;

    private static IReadOnlyList<string> CaptureKeyPath(ObjectExplorerNode node)
    {
        var path = new List<string>();
        for (var current = node; current != null; current = current.Parent)
            path.Add(current.NodeKey);
        path.Reverse();
        return path;
    }

    private static bool HasSameKeyPath(ObjectExplorerNode node, IReadOnlyList<string> keyPath)
    {
        var index = keyPath.Count - 1;
        for (var current = node; current != null; current = current.Parent)
        {
            if (index < 0 || !string.Equals(current.NodeKey, keyPath[index], StringComparison.Ordinal))
                return false;
            index--;
        }
        return index == -1;
    }

    private sealed record HistoryEntry(ObjectExplorerNode Node, IReadOnlyList<string> KeyPath, string? Pattern);

    private void AddHistory(ObjectExplorerNode node, string? pattern)
    {
        if (_historyIndex < _history.Count - 1)
            _history.RemoveRange(_historyIndex + 1, _history.Count - _historyIndex - 1);
        _history.Add(new HistoryEntry(node, CaptureKeyPath(node), pattern));
        if (_history.Count > MaxHistoryEntries)
            _history.RemoveAt(0);
        _historyIndex = _history.Count - 1;
    }

    private void SelectInTree(ObjectExplorerNode node)
    {
        for (var ancestor = node.Parent; ancestor != null; ancestor = ancestor.Parent)
        {
            if (!ancestor.IsExpanded && ancestor.ShowExpander)
                ancestor.IsExpanded = true;
        }

        _movingTree = true;
        try
        {
            _explorer.SelectedNode = node;
        }
        finally
        {
            _movingTree = false;
        }
    }

    private void Attach(ObjectExplorerNode? node)
    {
        if (node == null)
            return;
        node.Children.CollectionChanged += OnChildrenChanged;
        node.PropertyChanged += OnCurrentNodePropertyChanged;
    }

    private void Detach(ObjectExplorerNode? node)
    {
        if (node == null)
            return;
        node.Children.CollectionChanged -= OnChildrenChanged;
        node.PropertyChanged -= OnCurrentNodePropertyChanged;
    }

    private void OnCurrentNodePropertyChanged(object? sender, PropertyChangedEventArgs args)
    {
        if (IsSearchView)
            return;
        if (args.PropertyName == nameof(ObjectExplorerNode.IsLoading))
        {
            if (!IsLoading)
            {
                _pendingSelectionKey = null;
                LoadDetails();
                ResetPaneDetails();
                LoadPaneDetails();
            }
            OnPropertyChanged(nameof(IsLoading));
        }
        else if (args.PropertyName is nameof(ObjectExplorerNode.BaseText) or nameof(ObjectExplorerNode.Text))
            OnPropertyChanged(nameof(PathText));
        else if (args.PropertyName == nameof(ObjectExplorerNode.IsFiltered))
            OnPropertyChanged(nameof(CanFilter));
    }

    private void OnChildrenChanged(object? sender, NotifyCollectionChangedEventArgs args)
    {
        if (IsSearchView)
            return;
        if (args.Action == NotifyCollectionChangedAction.Add && args.NewItems != null &&
            args.NewStartingIndex == Items.Count)
        {
            foreach (ObjectExplorerNode child in args.NewItems)
            {
                Items.Insert(FindInsertIndex(child), child);
                RestorePendingSelection(child);
            }
            return;
        }

        var selectedKey = _pendingSelectionKey ?? _selectedItem?.NodeKey;
        var selected = _selectedItem;
        var selection = _selectedItems;
        RebuildItems();
        if (selected != null && Items.Contains(selected))
            SetSelection([.. selection.Where(Items.Contains)], selected);
        else if (selectedKey != null)
        {
            if (_selectedItems.Count > 0)
                SetSelection([], null);
            _pendingSelectionKey = selectedKey;
            foreach (var item in Items)
                RestorePendingSelection(item);
        }
    }

    private void RestorePendingSelection(ObjectExplorerNode child)
    {
        if (_pendingSelectionKey != null && string.Equals(child.NodeKey, _pendingSelectionKey, StringComparison.Ordinal))
            SelectedItem = child;
    }

    private void RebuildItems()
    {
        Items.Clear();
        if (_currentNode == null)
            return;
        // Folders keep their tree order ahead of objects (OE-008 §7.3); OrderBy is stable.
        IEnumerable<ObjectExplorerNode> rows = IsSearchView ? _searchResults.Keys : _currentNode.Children;
        foreach (var child in rows.OrderBy(child => child, Comparer<ObjectExplorerNode>.Create(CompareItems)))
            Items.Add(child);
    }

    /// <summary>Re-sorts the list in place and keeps the selected row.</summary>
    private void ResortItems()
    {
        var selected = _selectedItem;
        var selection = _selectedItems;
        var pending = _pendingSelectionKey;
        RebuildItems();
        if (selected != null && Items.Contains(selected))
        {
            _selectedItems = [.. selection.Where(Items.Contains)];
            _selectedItem = selected;
            OnPropertyChanged(nameof(SelectedItem));
            OnPropertyChanged(nameof(SelectedItems));
            OnPropertyChanged(nameof(CanSynchronize));
            OnPropertyChanged(nameof(CanDeleteSelection));
        }
        _pendingSelectionKey = pending;
    }

    /// <summary>Index after every item that sorts before or equal to <paramref name="child"/>.</summary>
    private int FindInsertIndex(ObjectExplorerNode child)
    {
        int low = 0, high = Items.Count;
        while (low < high)
        {
            var middle = (low + high) / 2;
            if (CompareItems(child, Items[middle]) < 0)
                high = middle;
            else
                low = middle + 1;
        }
        return low;
    }

    private int CompareItems(ObjectExplorerNode left, ObjectExplorerNode right)
    {
        var leftFolder = left.Kind == ObjectExplorerNodeKind.Folder;
        var rightFolder = right.Kind == ObjectExplorerNodeKind.Folder;
        if (leftFolder || rightFolder)
            return leftFolder == rightFolder ? 0 : leftFolder ? -1 : 1;

        var result = SortColumn == ObjectExplorerDetailsColumns.Name
            ? StringComparer.OrdinalIgnoreCase.Compare(left.Text, right.Text)
            : ObjectExplorerDetailsColumns.CompareValues(GetCellValue(left, SortColumn), GetCellValue(right, SortColumn));
        return SortDescending ? -result : result;
    }

    private object? GetCellValue(ObjectExplorerNode item, string columnId)
    {
        if (columnId == ObjectExplorerDetailsColumns.Name)
            return item.Text;
        if (_searchResults.TryGetValue(item, out var result))
        {
            return columnId switch
            {
                SearchTypeColumn => result.TypeLabelKey == null ? result.TypeDescription : _translate(result.TypeLabelKey),
                SearchPathColumn => SearchPath(result),
                ObjectExplorerDetailsColumns.Schema => result.ParentName == null ? result.Schema : null,
                _ => null
            };
        }
        if (columnId == ObjectExplorerDetailsColumns.Schema && item.SchemaName != null &&
            item.Kind != ObjectExplorerNodeKind.Folder)
            return item.SchemaName;
        return _details.TryGetValue(item, out var values) && values.TryGetValue(columnId, out var value) ? value : null;
    }

    private void LoadViewState()
    {
        _folderType = ObjectExplorerDetailsColumns.ResolveFolderType(_currentNode);
        _viewState = Normalize(_settings?.Get(SettingsStore.ObjectExplorerDetailsView(_folderType)));
        OnPropertyChanged(nameof(FolderType));
        OnPropertyChanged(nameof(SortColumn));
        OnPropertyChanged(nameof(SortDescending));
        ViewChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Drops unknown column ids from a persisted state so a stale settings file cannot break the view.</summary>
    private ObjectExplorerDetailsViewState Normalize(ObjectExplorerDetailsViewState? state)
    {
        var defaults = IsSearchView ? DefaultSearchView : ObjectExplorerDetailsColumns.DefaultState(_folderType);
        if (state?.Columns == null)
            return defaults;
        var available = AvailableColumns;
        var columns = available
            .Where(column => column.Id != ObjectExplorerDetailsColumns.Name &&
                state.Columns.Contains(column.Id, StringComparer.Ordinal))
            .Select(column => column.Id)
            .Prepend(ObjectExplorerDetailsColumns.Name)
            .ToArray();
        var sort = available.Any(column => column.Id == state.SortColumn) && columns.Contains(state.SortColumn)
            ? state.SortColumn
            : ObjectExplorerDetailsColumns.Name;
        return new ObjectExplorerDetailsViewState(columns, sort, sort == state.SortColumn && state.SortDescending);
    }

    private void ApplyViewState(ObjectExplorerDetailsViewState state)
    {
        var normalized = Normalize(state);
        var columnsChanged = !normalized.Columns.SequenceEqual(_viewState.Columns, StringComparer.Ordinal);
        _viewState = normalized;
        if (!IsSearchView && _settings != null)
        {
            var isDefault = normalized.Columns.SequenceEqual(ObjectExplorerDetailsColumns.DefaultState(_folderType).Columns,
                StringComparer.Ordinal) && normalized.SortColumn == ObjectExplorerDetailsColumns.Name && !normalized.SortDescending;
            _settings.Set(SettingsStore.ObjectExplorerDetailsView(_folderType), isDefault ? null : normalized);
        }
        ResortItems();
        OnPropertyChanged(nameof(SortColumn));
        OnPropertyChanged(nameof(SortDescending));
        ViewChanged?.Invoke(this, EventArgs.Empty);
        if (columnsChanged && !IsSearchView)
            LoadDetails();
    }

    /// <summary>Reads the visible optional columns for the current folder once its children are loaded
    /// (OE-008 §5: optional columns are loaded only when visible).</summary>
    private void LoadDetails()
    {
        CancelDetailsLoad();
        if (_disposed || _currentNode is not { } folder || folder.IsLoading)
            return;
        var columns = VisibleColumns
            .Select(column => column.Id)
            .Where(id => id != ObjectExplorerDetailsColumns.Name)
            .ToArray();
        if (columns.Length == 0 || folder.ServerRoot.Connection is not { } connection)
            return;

        var cancellation = new CancellationTokenSource();
        _detailsLoad = cancellation;
        _ = LoadDetailsAsync(connection, folder, columns, cancellation);
    }

    private async Task LoadDetailsAsync(
        IObjectExplorerConnection connection,
        ObjectExplorerNode folder,
        string[] columns,
        CancellationTokenSource cancellation)
    {
        IReadOnlyList<ObjectExplorerDetailsRow> rows;
        try
        {
            rows = await connection.LoadDetailsAsync(folder, columns, cancellation.Token).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            // Optional columns stay empty when the server refuses the query (for example missing permissions).
            return;
        }

        void Apply()
        {
            if (cancellation.IsCancellationRequested || _disposed || !ReferenceEquals(folder, _currentNode))
                return;
            ApplyDetails(rows);
        }

        if (_explorer.Dispatch is { } dispatch)
            dispatch(Apply);
        else
            Apply();
    }

    private void ApplyDetails(IReadOnlyList<ObjectExplorerDetailsRow> rows)
    {
        MatchRows(rows, _details);
        if (SortColumn != ObjectExplorerDetailsColumns.Name)
            ResortItems();
        ViewChanged?.Invoke(this, EventArgs.Empty);
        OnPropertyChanged(nameof(PropertyPane));
    }

    /// <summary>Matches detail rows to the listed objects by object ID, else by name (OE-008 §9).</summary>
    private void MatchRows(
        IReadOnlyList<ObjectExplorerDetailsRow> rows,
        Dictionary<ObjectExplorerNode, IReadOnlyDictionary<string, object?>> target)
    {
        var byId = new Dictionary<int, ObjectExplorerDetailsRow>();
        var byName = new Dictionary<string, ObjectExplorerDetailsRow>(StringComparer.Ordinal);
        foreach (var row in rows)
        {
            if (row.ObjectId is { } id)
                byId[id] = row;
            else
                byName[row.Name] = row;
        }

        target.Clear();
        foreach (var item in Items)
        {
            if (item.Kind == ObjectExplorerNodeKind.Folder)
                continue;
            ObjectExplorerDetailsRow? match = null;
            if (item.ObjectId is { } id && byId.TryGetValue(id, out var byIdRow))
                match = byIdRow;
            else if ((item.FolderKind == ObjectExplorerFolderKind.Database ? item.DatabaseName : item.ObjectName) is { } name &&
                byName.TryGetValue(name, out var byNameRow))
                match = byNameRow;
            if (match != null)
                target[item] = match.Values;
        }
    }

    private object? GetPropertyValue(ObjectExplorerNode item, string columnId) =>
        GetCellValue(item, columnId) ??
        (_paneDetails.TryGetValue(item, out var values) && values.TryGetValue(columnId, out var value) ? value : null);

    private void SetSelection(IReadOnlyList<ObjectExplorerNode> items, ObjectExplorerNode? primary)
    {
        _selectedItems = items;
        _selectedItem = primary;
        _pendingSelectionKey = null;
        OnPropertyChanged(nameof(SelectedItem));
        OnPropertyChanged(nameof(SelectedItems));
        OnPropertyChanged(nameof(CanSynchronize));
        OnPropertyChanged(nameof(CanDeleteSelection));
        OnPropertyChanged(nameof(PropertyPane));
        LoadPaneDetails();
    }

    private void ResetPaneDetails()
    {
        CancelPaneLoad();
        _paneDetails.Clear();
        _paneLoadStarted = false;
    }

    /// <summary>Reads every optional column of the current folder once, the first time a single object row is
    /// selected, so the property pane can show the columns that are not visible in the list (OE-008 §7.5, §9).</summary>
    private void LoadPaneDetails()
    {
        if (IsSearchView || _paneLoadStarted || _disposed || _selectedItems.Count != 1 ||
            _selectedItem is not { Kind: not ObjectExplorerNodeKind.Folder } ||
            _currentNode is not { IsLoading: false } folder || folder.ServerRoot.Connection is not { } connection)
            return;
        var columns = AvailableColumns
            .Select(column => column.Id)
            .Where(id => id != ObjectExplorerDetailsColumns.Name)
            .ToArray();
        if (columns.Length == 0)
            return;

        _paneLoadStarted = true;
        var cancellation = new CancellationTokenSource();
        _paneLoad = cancellation;
        _ = LoadPaneDetailsAsync(connection, folder, columns, cancellation);
    }

    private async Task LoadPaneDetailsAsync(
        IObjectExplorerConnection connection,
        ObjectExplorerNode folder,
        string[] columns,
        CancellationTokenSource cancellation)
    {
        IReadOnlyList<ObjectExplorerDetailsRow> rows;
        try
        {
            rows = await connection.LoadDetailsAsync(folder, columns, cancellation.Token).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            // Properties the server refuses to return stay empty, like the list cells.
            return;
        }

        void Apply()
        {
            if (cancellation.IsCancellationRequested || _disposed || !ReferenceEquals(folder, _currentNode))
                return;
            MatchRows(rows, _paneDetails);
            OnPropertyChanged(nameof(PropertyPane));
        }

        if (_explorer.Dispatch is { } dispatch)
            dispatch(Apply);
        else
            Apply();
    }

    private void CancelPaneLoad()
    {
        _paneLoad?.Cancel();
        _paneLoad = null;
    }

    private void CancelDetailsLoad()
    {
        // Not disposed: the connection may still hold the token while its query unwinds.
        _detailsLoad?.Cancel();
        _detailsLoad = null;
    }

    private static string BuildPath(ObjectExplorerNode node)
    {
        var parts = new List<string>();
        for (var current = node; current != null; current = current.Parent)
            parts.Add(current.BaseText);
        parts.Reverse();
        return string.Join(PathSeparator, parts);
    }

    private void OnPropertyChanged([CallerMemberName] string? propertyName = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
}
