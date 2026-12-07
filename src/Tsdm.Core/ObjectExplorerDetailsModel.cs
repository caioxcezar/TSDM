using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace Tsdm.Core;

/// <summary>State of the Object Explorer Details document (OE-008 §4, §5, §7): the folder whose
/// children are listed, the row selection, the path bar text, and Back/Forward/Up navigation.</summary>
/// <remarks>The view follows <see cref="ObjectExplorerModel.SelectedNode"/>; navigating inside the
/// details view moves the tree selection to the shown folder so both stay in step.</remarks>
public sealed class ObjectExplorerDetailsModel : INotifyPropertyChanged, IDisposable
{
    /// <summary>Separator between node names in the path bar (OE-008 §5).</summary>
    public const string PathSeparator = "\\";

    /// <summary>Maximum number of folders kept in the Back/Forward history.</summary>
    public const int MaxHistoryEntries = 64;

    private readonly ObjectExplorerModel _explorer;
    private readonly List<ObjectExplorerNode> _history = [];
    private int _historyIndex = -1;
    private ObjectExplorerNode? _currentNode;
    private ObjectExplorerNode? _selectedItem;
    private string? _pendingSelectionKey;
    private bool _movingTree;
    private bool _disposed;

    public ObjectExplorerDetailsModel(ObjectExplorerModel explorer)
    {
        ArgumentNullException.ThrowIfNull(explorer);
        _explorer = explorer;
        _explorer.PropertyChanged += OnExplorerPropertyChanged;
        _explorer.NodeRefreshCompleted += OnExplorerNodeRefreshCompleted;
        FollowTree();
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>The Object Explorer tree this view follows.</summary>
    public ObjectExplorerModel Explorer => _explorer;

    /// <summary>The node whose children are listed, or null when nothing is selected in the tree.</summary>
    public ObjectExplorerNode? CurrentNode => _currentNode;

    /// <summary>One entry per child of <see cref="CurrentNode"/> (OE-008 §5 List).</summary>
    public ObservableCollection<ObjectExplorerNode> Items { get; } = [];

    /// <summary>The focused row; Synchronize and the default action use it.</summary>
    public ObjectExplorerNode? SelectedItem
    {
        get => _selectedItem;
        set
        {
            var normalized = value != null && Items.Contains(value) ? value : null;
            if (ReferenceEquals(_selectedItem, normalized))
                return;
            _selectedItem = normalized;
            _pendingSelectionKey = null;
            OnPropertyChanged();
            OnPropertyChanged(nameof(CanSynchronize));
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

    public bool CanSynchronize => _selectedItem != null;

    /// <summary>Filter is enabled when the current folder supports filtering (OE-008 §5).</summary>
    public bool CanFilter => _currentNode?.SupportsFiltering == true;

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
        if (!Items.Contains(item) || !item.ShowExpander)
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
        _pendingSelectionKey = _selectedItem?.NodeKey;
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

        if (!node.ShowExpander && node.Parent is { } parent)
            Navigate(parent, node, addHistory: true, moveTree: false);
        else
            Navigate(node, select: null, addHistory: true, moveTree: false);
    }

    private void Navigate(ObjectExplorerNode? folder, ObjectExplorerNode? select, bool addHistory, bool moveTree)
    {
        if (addHistory && folder != null && !ReferenceEquals(folder, CurrentHistoryEntry))
        {
            if (_historyIndex < _history.Count - 1)
                _history.RemoveRange(_historyIndex + 1, _history.Count - _historyIndex - 1);
            _history.Add(folder);
            if (_history.Count > MaxHistoryEntries)
                _history.RemoveAt(0);
            _historyIndex = _history.Count - 1;
        }

        if (!ReferenceEquals(folder, _currentNode))
        {
            Detach(_currentNode);
            _currentNode = folder;
            Attach(folder);
            _pendingSelectionKey = null;
            RebuildItems();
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
    }

    private ObjectExplorerNode? CurrentHistoryEntry =>
        _historyIndex >= 0 && _historyIndex < _history.Count ? _history[_historyIndex] : null;

    private int FindReachable(int direction)
    {
        for (var i = _historyIndex + direction; i >= 0 && i < _history.Count; i += direction)
        {
            if (_explorer.Contains(_history[i]))
                return i;
        }
        return -1;
    }

    private bool GoToHistory(int index)
    {
        if (index < 0)
            return false;
        _historyIndex = index;
        Navigate(_history[index], select: null, addHistory: false, moveTree: true);
        return true;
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
        if (args.PropertyName == nameof(ObjectExplorerNode.IsLoading))
            OnPropertyChanged(nameof(IsLoading));
        else if (args.PropertyName is nameof(ObjectExplorerNode.BaseText) or nameof(ObjectExplorerNode.Text))
            OnPropertyChanged(nameof(PathText));
        else if (args.PropertyName == nameof(ObjectExplorerNode.IsFiltered))
            OnPropertyChanged(nameof(CanFilter));
    }

    private void OnChildrenChanged(object? sender, NotifyCollectionChangedEventArgs args)
    {
        if (args.Action == NotifyCollectionChangedAction.Add && args.NewItems != null &&
            args.NewStartingIndex == Items.Count)
        {
            foreach (ObjectExplorerNode child in args.NewItems)
            {
                Items.Add(child);
                RestorePendingSelection(child);
            }
            return;
        }

        var selectedKey = _pendingSelectionKey ?? _selectedItem?.NodeKey;
        var selected = _selectedItem;
        RebuildItems();
        if (selected != null && Items.Contains(selected))
            SelectedItem = selected;
        else if (selectedKey != null)
        {
            if (_selectedItem != null)
            {
                _selectedItem = null;
                OnPropertyChanged(nameof(SelectedItem));
                OnPropertyChanged(nameof(CanSynchronize));
            }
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
        foreach (var child in _currentNode.Children)
            Items.Add(child);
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
