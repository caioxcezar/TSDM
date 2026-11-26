using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace Tsdm.Core;

/// <summary>Object categories displayed in the Generate Scripts Choose Objects tree (DLG-009 §4, §5).</summary>
public enum GenerateScriptsObjectCategory
{
    Tables,
    Views,
    StoredProcedures,
    UserDefinedFunctions,
    UserDefinedDataTypes,
    UserDefinedTableTypes,
    DatabaseDdlTriggers,
    XmlSchemaCollections,
    Schemas,
    Sequences,
    Synonyms,
    Users,
    DatabaseRoles,
    ApplicationRoles,
    FullTextCatalogs
}

/// <summary>Selection mode on the Generate Scripts Choose Objects page (DLG-009 §4, §5).</summary>
public enum GenerateScriptsSelectionMode
{
    EntireDatabase,
    SpecificObjects
}

/// <summary>Identifies a single database object selectable in the Generate Scripts wizard (DLG-009 §5).</summary>
public sealed record GenerateScriptsObjectItem(
    GenerateScriptsObjectCategory Category,
    string? SchemaName,
    string ObjectName)
{
    public string DisplayName => string.IsNullOrWhiteSpace(SchemaName)
        ? ObjectName
        : $"{SchemaName}.{ObjectName}";
}

/// <summary>Immutable snapshot of the user's object selection in Generate Scripts, ready for SMO binding
/// and Summary display (DLG-009 §4, §7).</summary>
public sealed record GenerateScriptsSelectionSnapshot(
    string DatabaseName,
    GenerateScriptsSelectionMode Mode,
    IReadOnlyList<GenerateScriptsObjectCategory> UnloadedCheckedCategories,
    IReadOnlyList<GenerateScriptsObjectItem> CheckedObjects)
{
    public bool HasAnySelection =>
        Mode == GenerateScriptsSelectionMode.EntireDatabase ||
        UnloadedCheckedCategories.Count > 0 ||
        CheckedObjects.Count > 0;
}

/// <summary>Asynchronously discovers available object categories and child objects for a database
/// in the Generate Scripts wizard (DLG-009 §5, §7 rule 3).</summary>
public interface IGenerateScriptsObjectCatalog
{
    Task<IReadOnlyList<GenerateScriptsObjectCategory>> GetAvailableCategoriesAsync(
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<GenerateScriptsObjectItem>> GetObjectsAsync(
        GenerateScriptsObjectCategory category,
        CancellationToken cancellationToken = default);
}

/// <summary>Metadata and localization keys for <see cref="GenerateScriptsObjectCategory"/>.</summary>
public static class GenerateScriptsObjectCategories
{
    /// <summary>Ordered list of all supported Generate Scripts object categories (DLG-009 §4, §5).</summary>
    public static IReadOnlyList<GenerateScriptsObjectCategory> All { get; } =
    [
        GenerateScriptsObjectCategory.Tables,
        GenerateScriptsObjectCategory.Views,
        GenerateScriptsObjectCategory.StoredProcedures,
        GenerateScriptsObjectCategory.UserDefinedFunctions,
        GenerateScriptsObjectCategory.UserDefinedDataTypes,
        GenerateScriptsObjectCategory.UserDefinedTableTypes,
        GenerateScriptsObjectCategory.DatabaseDdlTriggers,
        GenerateScriptsObjectCategory.XmlSchemaCollections,
        GenerateScriptsObjectCategory.Schemas,
        GenerateScriptsObjectCategory.Sequences,
        GenerateScriptsObjectCategory.Synonyms,
        GenerateScriptsObjectCategory.Users,
        GenerateScriptsObjectCategory.DatabaseRoles,
        GenerateScriptsObjectCategory.ApplicationRoles,
        GenerateScriptsObjectCategory.FullTextCatalogs
    ];

    public static string GetLabelKey(GenerateScriptsObjectCategory category) => category switch
    {
        GenerateScriptsObjectCategory.Tables => "GenerateScriptsCategoryTables",
        GenerateScriptsObjectCategory.Views => "GenerateScriptsCategoryViews",
        GenerateScriptsObjectCategory.StoredProcedures => "GenerateScriptsCategoryStoredProcedures",
        GenerateScriptsObjectCategory.UserDefinedFunctions => "GenerateScriptsCategoryUserDefinedFunctions",
        GenerateScriptsObjectCategory.UserDefinedDataTypes => "GenerateScriptsCategoryUserDefinedDataTypes",
        GenerateScriptsObjectCategory.UserDefinedTableTypes => "GenerateScriptsCategoryUserDefinedTableTypes",
        GenerateScriptsObjectCategory.DatabaseDdlTriggers => "GenerateScriptsCategoryDatabaseDdlTriggers",
        GenerateScriptsObjectCategory.XmlSchemaCollections => "GenerateScriptsCategoryXmlSchemaCollections",
        GenerateScriptsObjectCategory.Schemas => "GenerateScriptsCategorySchemas",
        GenerateScriptsObjectCategory.Sequences => "GenerateScriptsCategorySequences",
        GenerateScriptsObjectCategory.Synonyms => "GenerateScriptsCategorySynonyms",
        GenerateScriptsObjectCategory.Users => "GenerateScriptsCategoryUsers",
        GenerateScriptsObjectCategory.DatabaseRoles => "GenerateScriptsCategoryDatabaseRoles",
        GenerateScriptsObjectCategory.ApplicationRoles => "GenerateScriptsCategoryApplicationRoles",
        GenerateScriptsObjectCategory.FullTextCatalogs => "GenerateScriptsCategoryFullTextCatalogs",
        _ => throw new ArgumentOutOfRangeException(nameof(category), category, null)
    };
}

/// <summary>A category or leaf object node in the Choose Objects tri-state check tree (DLG-009 §4, §5).</summary>
public sealed class GenerateScriptsObjectNode : INotifyPropertyChanged
{
    private bool? _isChecked = false;
    private bool _isExpanded;
    private bool _isLoading;
    private bool _childrenLoaded;

    private GenerateScriptsObjectNode(
        GenerateScriptsObjectCategory category,
        GenerateScriptsObjectItem? item,
        GenerateScriptsObjectNode? parent)
    {
        Category = category;
        Item = item;
        Parent = parent;
    }

    public static GenerateScriptsObjectNode CreateCategory(GenerateScriptsObjectCategory category) =>
        new(category, item: null, parent: null);

    public static GenerateScriptsObjectNode CreateObject(
        GenerateScriptsObjectNode parent,
        GenerateScriptsObjectItem item)
    {
        ArgumentNullException.ThrowIfNull(parent);
        ArgumentNullException.ThrowIfNull(item);
        return new(item.Category, item, parent);
    }

    public GenerateScriptsObjectCategory Category { get; }
    public GenerateScriptsObjectItem? Item { get; }
    public GenerateScriptsObjectNode? Parent { get; }
    public bool IsCategory => Item is null;
    public string DisplayName => Item?.DisplayName ?? Category.ToString();

    public ObservableCollection<GenerateScriptsObjectNode> Children { get; } = [];

    public bool? IsChecked
    {
        get => _isChecked;
        internal set
        {
            if (_isChecked == value)
                return;
            _isChecked = value;
            OnPropertyChanged();
        }
    }

    public bool IsExpanded
    {
        get => _isExpanded;
        set
        {
            if (_isExpanded == value)
                return;
            _isExpanded = value;
            OnPropertyChanged();
        }
    }

    public bool IsLoading
    {
        get => _isLoading;
        internal set
        {
            if (_isLoading == value)
                return;
            _isLoading = value;
            OnPropertyChanged();
        }
    }

    public bool ChildrenLoaded
    {
        get => _childrenLoaded;
        internal set
        {
            if (_childrenLoaded == value)
                return;
            _childrenLoaded = value;
            OnPropertyChanged();
        }
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    private void OnPropertyChanged([CallerMemberName] string? propertyName = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
}

/// <summary>UI-independent state and tri-state selection logic for the Generate Scripts Choose Objects
/// page (DLG-009 §4, §5, §7).</summary>
public sealed class GenerateScriptsChooseObjectsModel : INotifyPropertyChanged
{
    private readonly string _databaseName;
    private GenerateScriptsSelectionMode _mode = GenerateScriptsSelectionMode.EntireDatabase;
    private bool _isLoadingCategories;
    private bool _categoriesLoaded;
    private string? _loadError;

    public GenerateScriptsChooseObjectsModel(string databaseName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(databaseName);
        _databaseName = databaseName;
    }

    public string DatabaseName => _databaseName;

    public ObservableCollection<GenerateScriptsObjectNode> Categories { get; } = [];

    public GenerateScriptsSelectionMode Mode
    {
        get => _mode;
        set
        {
            if (_mode == value)
                return;
            _mode = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(IsSpecificObjectsMode));
            OnPropertyChanged(nameof(CanProceed));
            SelectionChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    public bool IsSpecificObjectsMode => _mode == GenerateScriptsSelectionMode.SpecificObjects;

    public bool IsLoadingCategories
    {
        get => _isLoadingCategories;
        private set
        {
            if (_isLoadingCategories == value)
                return;
            _isLoadingCategories = value;
            OnPropertyChanged();
        }
    }

    public bool CategoriesLoaded
    {
        get => _categoriesLoaded;
        private set
        {
            if (_categoriesLoaded == value)
                return;
            _categoriesLoaded = value;
            OnPropertyChanged();
        }
    }

    public string? LoadError
    {
        get => _loadError;
        private set
        {
            if (_loadError == value)
                return;
            _loadError = value;
            OnPropertyChanged();
        }
    }

    /// <summary>DLG-009 #3: Next is enabled for EntireDatabase, or for SpecificObjects when at least
    /// one object (or unloaded category) is checked.</summary>
    public bool CanProceed =>
        _mode == GenerateScriptsSelectionMode.EntireDatabase ||
        HasCheckedObjects();

    public event PropertyChangedEventHandler? PropertyChanged;
    public event EventHandler? SelectionChanged;

    public async Task LoadCategoriesAsync(
        IGenerateScriptsObjectCatalog catalog,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        if (_categoriesLoaded || _isLoadingCategories)
            return;

        IsLoadingCategories = true;
        LoadError = null;
        try
        {
            var available = await catalog.GetAvailableCategoriesAsync(cancellationToken);
            Categories.Clear();
            foreach (var category in GenerateScriptsObjectCategories.All)
            {
                if (available.Contains(category))
                    Categories.Add(GenerateScriptsObjectNode.CreateCategory(category));
            }

            CategoriesLoaded = true;
            NotifySelectionChanged();
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            LoadError = ex.Message;
        }
        finally
        {
            IsLoadingCategories = false;
        }
    }

    public async Task LoadCategoryChildrenAsync(
        GenerateScriptsObjectNode categoryNode,
        IGenerateScriptsObjectCatalog catalog,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(categoryNode);
        ArgumentNullException.ThrowIfNull(catalog);

        if (!categoryNode.IsCategory || categoryNode.ChildrenLoaded || categoryNode.IsLoading)
            return;

        categoryNode.IsLoading = true;
        try
        {
            var items = await catalog.GetObjectsAsync(categoryNode.Category, cancellationToken);
            var ordered = items
                .OrderBy(item => item.DisplayName, StringComparer.OrdinalIgnoreCase)
                .ThenBy(item => item.DisplayName, StringComparer.Ordinal)
                .ToArray();

            var initialChecked = categoryNode.IsChecked == true;
            categoryNode.Children.Clear();
            foreach (var item in ordered)
            {
                var child = GenerateScriptsObjectNode.CreateObject(categoryNode, item);
                child.IsChecked = initialChecked;
                categoryNode.Children.Add(child);
            }

            categoryNode.ChildrenLoaded = true;
            if (categoryNode.Children.Count == 0)
                categoryNode.IsChecked = false;
            else
                RecomputeCategoryState(categoryNode);

            NotifySelectionChanged();
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            LoadError = ex.Message;
        }
        finally
        {
            categoryNode.IsLoading = false;
        }
    }

    /// <summary>Sets the checked state of a category or leaf node and updates parent/child tri-state
    /// consistency (DLG-009 #4).</summary>
    public void SetChecked(GenerateScriptsObjectNode node, bool isChecked)
    {
        ArgumentNullException.ThrowIfNull(node);

        if (node.IsCategory)
        {
            node.IsChecked = isChecked;
            foreach (var child in node.Children)
                child.IsChecked = isChecked;
        }
        else
        {
            node.IsChecked = isChecked;
            if (node.Parent is not null)
                RecomputeCategoryState(node.Parent);
        }

        NotifySelectionChanged();
    }

    /// <summary>Toggles a category or leaf node (tri-state category toggles to checked if unchecked or
    /// indeterminate, and to unchecked if fully checked).</summary>
    public void ToggleChecked(GenerateScriptsObjectNode node)
    {
        ArgumentNullException.ThrowIfNull(node);
        SetChecked(node, node.IsChecked != true);
    }

    public void SelectAll()
    {
        foreach (var category in Categories)
        {
            category.IsChecked = true;
            foreach (var child in category.Children)
                child.IsChecked = true;
        }

        NotifySelectionChanged();
    }

    public void DeselectAll()
    {
        foreach (var category in Categories)
        {
            category.IsChecked = false;
            foreach (var child in category.Children)
                child.IsChecked = false;
        }

        NotifySelectionChanged();
    }

    public GenerateScriptsSelectionSnapshot CreateSnapshot()
    {
        if (_mode == GenerateScriptsSelectionMode.EntireDatabase)
        {
            return new GenerateScriptsSelectionSnapshot(
                _databaseName,
                GenerateScriptsSelectionMode.EntireDatabase,
                [],
                []);
        }

        var unloadedChecked = new List<GenerateScriptsObjectCategory>();
        var checkedObjects = new List<GenerateScriptsObjectItem>();

        foreach (var category in Categories)
        {
            if (!category.ChildrenLoaded)
            {
                if (category.IsChecked == true)
                    unloadedChecked.Add(category.Category);
                continue;
            }

            foreach (var child in category.Children)
            {
                if (child.IsChecked == true && child.Item is not null)
                    checkedObjects.Add(child.Item);
            }
        }

        return new GenerateScriptsSelectionSnapshot(
            _databaseName,
            GenerateScriptsSelectionMode.SpecificObjects,
            unloadedChecked,
            checkedObjects);
    }

    private bool HasCheckedObjects()
    {
        foreach (var category in Categories)
        {
            if (!category.ChildrenLoaded)
            {
                if (category.IsChecked == true)
                    return true;
                continue;
            }

            foreach (var child in category.Children)
            {
                if (child.IsChecked == true)
                    return true;
            }
        }

        return false;
    }

    private static void RecomputeCategoryState(GenerateScriptsObjectNode categoryNode)
    {
        if (categoryNode.Children.Count == 0)
        {
            categoryNode.IsChecked = false;
            return;
        }

        var checkedCount = 0;
        foreach (var child in categoryNode.Children)
        {
            if (child.IsChecked == true)
                checkedCount++;
        }

        categoryNode.IsChecked = checkedCount == 0
            ? false
            : checkedCount == categoryNode.Children.Count
                ? true
                : null;
    }

    private void NotifySelectionChanged()
    {
        OnPropertyChanged(nameof(CanProceed));
        SelectionChanged?.Invoke(this, EventArgs.Empty);
    }

    private void OnPropertyChanged([CallerMemberName] string? propertyName = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
}
