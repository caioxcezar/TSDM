namespace Tsdm.Core;

public enum ObjectExplorerSearchStatus
{
    Running,
    Completed,
    Stopped,
    Limited,
    Failed
}

public sealed partial class ObjectExplorerDetailsModel
{
    private const string SearchTypeColumn = "type";
    public const string SearchPathColumn = "path";

    private static readonly ObjectExplorerDetailsColumn[] SearchColumns =
    [
        new(ObjectExplorerDetailsColumns.Name, "ObjectExplorerDetailsColumnName", true),
        new(SearchTypeColumn, "ObjectExplorerDetailsColumnType", true),
        new(ObjectExplorerDetailsColumns.Schema, "ObjectExplorerDetailsColumnSchema", true),
        new(SearchPathColumn, "ObjectExplorerDetailsColumnPath", true)
    ];

    private static readonly ObjectExplorerDetailsViewState DefaultSearchView =
        new([.. SearchColumns.Select(column => column.Id)], ObjectExplorerDetailsColumns.Name, false);

    private readonly Func<string, string> _translate;
    private readonly Dictionary<ObjectExplorerNode, ObjectExplorerSearchResult> _searchResults = new();
    private CancellationTokenSource? _searchCancellation;

    public string? SearchPattern { get; private set; }
    public string? SearchDatabase { get; private set; }
    public ObjectExplorerSearchStatus SearchStatus { get; private set; }
    public bool IsSearchView => SearchPattern != null;
    public bool CanSearch => _currentNode?.ServerRoot.Connection != null;
    public bool IsSearching => IsSearchView && SearchStatus == ObjectExplorerSearchStatus.Running;

    public Task SearchAsync(string pattern)
    {
        if (_disposed || _currentNode is not { } scope || !CanSearch || string.IsNullOrWhiteSpace(pattern))
            return Task.CompletedTask;
        if (IsSearchView && _explorer.SelectedNode is { } selected && selected.DatabaseName != scope.DatabaseName)
        {
            // Synchronizing a result can move the tree from server scope into a database.
            for (var ancestor = selected; ancestor != null; ancestor = ancestor.Parent)
            {
                if (ancestor.FolderKind != ObjectExplorerFolderKind.Database)
                    continue;
                scope = ancestor;
                Navigate(scope, select: null, addHistory: true, moveTree: false);
                break;
            }
        }
        if (CurrentHistoryEntry is not { } entry || entry.Pattern != pattern || !HasSameKeyPath(scope, entry.KeyPath))
            AddHistory(scope, pattern);
        return RunSearchAsync(scope, pattern);
    }

    public void StopSearch()
    {
        if (IsSearching)
            FinishSearch(ObjectExplorerSearchStatus.Stopped);
    }

    public Task<bool> SynchronizeAsync() =>
        IsSearchView ? SynchronizeSearchResultAsync() : Task.FromResult(Synchronize());

    private async Task<bool> SynchronizeSearchResultAsync()
    {
        if (_selectedItem is not { } selected || !_searchResults.TryGetValue(selected, out var result) ||
            result.Folders.Length == 0 || _currentNode is not { } scope)
            return false;

        var parent = await _explorer.ResolveDatabaseAsync(scope.ServerRoot, result.Database);
        if (parent == null)
            return false;
        foreach (var kind in result.Folders)
        {
            await _explorer.EnsureLoadedAsync(parent);
            parent = parent.Children.FirstOrDefault(child => child.FolderKind == kind);
            if (parent == null)
                return false;
        }

        await _explorer.EnsureLoadedAsync(parent);
        var group = parent.Children.FirstOrDefault(child => child.FolderKind == ObjectExplorerFolderKind.SchemaGroup &&
            string.Equals(child.SchemaName, result.Schema, StringComparison.Ordinal));
        if (group != null)
        {
            parent = group;
            await _explorer.EnsureLoadedAsync(parent);
        }

        var target = parent.Children.FirstOrDefault(child => child.ObjectId == result.ObjectId);
        if (target != null && result.ParentName != null)
        {
            await _explorer.EnsureLoadedAsync(target);
            var indexes = target.Children.FirstOrDefault(child => child.FolderKind == ObjectExplorerFolderKind.Indexes);
            if (indexes == null)
                return false;
            await _explorer.EnsureLoadedAsync(indexes);
            target = indexes.Children.FirstOrDefault(child => string.Equals(child.ObjectName, result.Name, StringComparison.Ordinal));
        }

        if (target == null || !ReferenceEquals(selected, _selectedItem) ||
            !_searchResults.ContainsKey(selected) || !_explorer.Contains(target))
            return false;
        SelectInTree(target);
        return true;
    }

    private async Task RunSearchAsync(ObjectExplorerNode scope, string pattern, ObjectExplorerSearchResult? selection = null)
    {
        if (scope.ServerRoot.Connection is not { } connection)
            return;

        LeaveSearch();
        CancelDetailsLoad();
        ResetPaneDetails();
        SearchPattern = pattern;
        OnPropertyChanged(nameof(SearchPattern));
        SearchDatabase = scope.DatabaseName;
        SearchStatus = ObjectExplorerSearchStatus.Running;
        _viewState = DefaultSearchView;
        var cancellation = new CancellationTokenSource();
        _searchCancellation = cancellation;
        SelectedItem = null;
        Items.Clear();
        ViewChanged?.Invoke(this, EventArgs.Empty);
        NotifySearchChanged();

        var limit = _explorer.MaxChildrenPerFolder;
        var count = 0;
        var status = ObjectExplorerSearchStatus.Completed;
        try
        {
            await connection.SearchDetailsAsync(SearchDatabase, pattern, result =>
            {
                if (count > limit)
                    return;
                var withinLimit = count++ < limit;
                DispatchSearch(() =>
                {
                    if (!ReferenceEquals(_searchCancellation, cancellation))
                        return;
                    if (withinLimit)
                    {
                        var row = AddSearchResult(scope.ServerRoot, result);
                        if (_selectedItem == null && result == selection)
                            SelectedItem = row;
                    }
                    else
                        FinishSearch(ObjectExplorerSearchStatus.Limited);
                });
            }, cancellation.Token).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            status = cancellation.IsCancellationRequested
                ? ObjectExplorerSearchStatus.Stopped
                : ObjectExplorerSearchStatus.Failed;
        }
        finally
        {
            DispatchSearch(() =>
            {
                if (ReferenceEquals(_searchCancellation, cancellation))
                {
                    _searchCancellation = null;
                    SearchStatus = status;
                    NotifySearchChanged();
                }
                cancellation.Dispose();
            });
        }
    }

    private ObjectExplorerNode AddSearchResult(ObjectExplorerNode root, ObjectExplorerSearchResult result)
    {
        var row = new ObjectExplorerNode(null, root, null, result.NodeKind, ObjectExplorerFolderKind.None,
            result.Name, result.Name, databaseName: result.Database, schemaName: result.Schema,
            objectName: result.Name, objectId: result.ObjectId);
        _searchResults.Add(row, result);
        Items.Insert(FindInsertIndex(row), row);
        return row;
    }

    private string SearchPath(ObjectExplorerSearchResult result)
    {
        var parts = new List<string>
        {
            _currentNode!.ServerRoot.BaseText,
            _translate("ObjectExplorerDatabases")
        };
        if (result.Database is "master" or "tempdb" or "model" or "msdb")
            parts.Add(_translate("ObjectExplorerSystemDatabases"));
        parts.Add(result.Database);
        foreach (var folder in result.Folders)
            parts.Add(_translate("ObjectExplorer" + folder));
        if (result.ParentName is { } parentName)
        {
            parts.Add(result.Qualify(parentName));
            parts.Add(_translate("ObjectExplorerIndexes"));
            parts.Add(result.Name);
        }
        else
            parts.Add(result.QualifiedName);
        return string.Join(PathSeparator, parts);
    }

    private void FinishSearch(ObjectExplorerSearchStatus status)
    {
        CancelSearch();
        SearchStatus = status;
        NotifySearchChanged();
    }

    private void CancelSearch()
    {
        var cancellation = _searchCancellation;
        _searchCancellation = null;
        cancellation?.Cancel();
    }

    private void LeaveSearch()
    {
        CancelSearch();
        SearchPattern = null;
        SearchDatabase = null;
        _searchResults.Clear();
    }

    private void DispatchSearch(Action action)
    {
        if (_explorer.Dispatch is { } dispatch)
            dispatch(action);
        else
            action();
    }

    private void NotifySearchChanged()
    {
        OnPropertyChanged(nameof(SearchStatus));
        OnPropertyChanged(nameof(IsSearchView));
        OnPropertyChanged(nameof(CanGoBack));
        OnPropertyChanged(nameof(CanGoForward));
        OnPropertyChanged(nameof(CanFilter));
        OnPropertyChanged(nameof(PropertyPane));
    }
}
