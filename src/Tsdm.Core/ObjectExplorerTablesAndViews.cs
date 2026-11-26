namespace Tsdm.Core;

/// <summary>Catalog row returned from <c>sys.tables</c> joined to <c>sys.schemas</c> (OE-002 §9).</summary>
public sealed record TableCatalogEntry(
    string SchemaName,
    string Name,
    int ObjectId,
    bool IsMsShipped,
    DateTime CreateDate = default,
    byte TemporalType = 0,
    bool IsExternal = false,
    bool IsNode = false,
    bool IsEdge = false,
    bool IsFileTable = false)
{
    /// <summary>SQL Server <c>sys.tables.temporal_type</c> value for a system-versioned temporal table.</summary>
    public const byte SystemVersionedTemporalType = 2;

    public bool IsSystemTable => IsMsShipped;

    public bool IsFileTableEntry => !IsMsShipped && IsFileTable;

    public bool IsExternalTableEntry => !IsMsShipped && !IsFileTable && IsExternal;

    public bool IsGraphTable => !IsMsShipped && !IsFileTable && !IsExternal && (IsNode || IsEdge);

    public bool IsUserTable => !IsMsShipped && !IsFileTable && !IsExternal && !IsNode && !IsEdge;

    public bool IsSystemVersionedTemporal => TemporalType == SystemVersionedTemporalType;
}

/// <summary>Catalog row returned from <c>sys.views</c> or <c>sys.all_views</c> joined to <c>sys.schemas</c> (OE-002 §9).</summary>
public sealed record ViewCatalogEntry(
    string SchemaName,
    string Name,
    int ObjectId,
    bool IsMsShipped,
    DateTime CreateDate = default)
{
    public bool IsSystemView => IsMsShipped;

    public bool IsUserView => !IsMsShipped;
}

/// <summary>Builds Tables and Views folder children, their system/special subfolders, and table/view child folders
/// (OE-002 §4, §5, §7, §9; OE-003 §5; OE-005 §5).</summary>
public static class ObjectExplorerTablesAndViews
{
    /// <summary>OE-002 §5 (†): display-text sort order for schema-scoped objects.</summary>
    public static readonly StringComparer DisplayNameComparer = StringComparer.OrdinalIgnoreCase;

    private static readonly (ObjectExplorerFolderKind Kind, string Key, string LabelKey, string DefaultLabel)[] TableChildFolders =
    [
        (ObjectExplorerFolderKind.Columns, "Folder:Columns", "ObjectExplorerColumns", "Columns"),
        (ObjectExplorerFolderKind.Keys, "Folder:Keys", "ObjectExplorerKeys", "Keys"),
        (ObjectExplorerFolderKind.Constraints, "Folder:Constraints", "ObjectExplorerConstraints", "Constraints"),
        (ObjectExplorerFolderKind.Triggers, "Folder:Triggers", "ObjectExplorerTriggers", "Triggers"),
        (ObjectExplorerFolderKind.Indexes, "Folder:Indexes", "ObjectExplorerIndexes", "Indexes"),
        (ObjectExplorerFolderKind.Statistics, "Folder:Statistics", "ObjectExplorerStatistics", "Statistics")
    ];

    private static readonly (ObjectExplorerFolderKind Kind, string Key, string LabelKey, string DefaultLabel)[] ViewChildFolders =
    [
        (ObjectExplorerFolderKind.Columns, "Folder:Columns", "ObjectExplorerColumns", "Columns"),
        (ObjectExplorerFolderKind.Triggers, "Folder:Triggers", "ObjectExplorerTriggers", "Triggers"),
        (ObjectExplorerFolderKind.Indexes, "Folder:Indexes", "ObjectExplorerIndexes", "Indexes"),
        (ObjectExplorerFolderKind.Statistics, "Folder:Statistics", "ObjectExplorerStatistics", "Statistics")
    ];

    public static string FormatSchemaQualifiedName(string schemaName, string objectName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(schemaName);
        ArgumentException.ThrowIfNullOrWhiteSpace(objectName);
        return $"{schemaName}.{objectName}";
    }

    public static ObjectExplorerNodeKind ResolveTableIconKind(TableCatalogEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);

        var flags = ObjectExplorerIconState.None;
        if (entry.IsSystemTable)
            flags |= ObjectExplorerIconState.System;
        if (entry.IsFileTable)
            flags |= ObjectExplorerIconState.FileTable;
        if (entry.IsExternal)
            flags |= ObjectExplorerIconState.External;
        if (entry.IsNode || entry.IsEdge)
            flags |= ObjectExplorerIconState.Graph;
        if (entry.IsSystemVersionedTemporal)
            flags |= ObjectExplorerIconState.Temporal;

        return ObjectExplorerIcons.ResolveKind(ObjectExplorerNodeKind.Table, flags);
    }

    public static ObjectExplorerNodeDescriptor CreateSystemTablesFolder(string databaseName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(databaseName);
        return new ObjectExplorerNodeDescriptor(
            Key: "Folder:SystemTables",
            Text: "System Tables",
            Kind: ObjectExplorerNodeKind.Folder,
            FolderKind: ObjectExplorerFolderKind.SystemTables,
            LabelKey: "ObjectExplorerSystemTables",
            HasLazyChildren: true,
            SupportsFiltering: true,
            DatabaseName: databaseName);
    }

    public static ObjectExplorerNodeDescriptor CreateFileTablesFolder(string databaseName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(databaseName);
        return new ObjectExplorerNodeDescriptor(
            Key: "Folder:FileTables",
            Text: "FileTables",
            Kind: ObjectExplorerNodeKind.Folder,
            FolderKind: ObjectExplorerFolderKind.FileTables,
            LabelKey: "ObjectExplorerFileTables",
            HasLazyChildren: true,
            SupportsFiltering: false,
            DatabaseName: databaseName);
    }

    public static ObjectExplorerNodeDescriptor CreateExternalTablesFolder(string databaseName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(databaseName);
        return new ObjectExplorerNodeDescriptor(
            Key: "Folder:ExternalTables",
            Text: "External Tables",
            Kind: ObjectExplorerNodeKind.Folder,
            FolderKind: ObjectExplorerFolderKind.ExternalTables,
            LabelKey: "ObjectExplorerExternalTables",
            HasLazyChildren: true,
            SupportsFiltering: false,
            DatabaseName: databaseName);
    }

    public static ObjectExplorerNodeDescriptor CreateGraphTablesFolder(string databaseName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(databaseName);
        return new ObjectExplorerNodeDescriptor(
            Key: "Folder:GraphTables",
            Text: "Graph Tables",
            Kind: ObjectExplorerNodeKind.Folder,
            FolderKind: ObjectExplorerFolderKind.GraphTables,
            LabelKey: "ObjectExplorerGraphTables",
            HasLazyChildren: true,
            SupportsFiltering: false,
            DatabaseName: databaseName);
    }

    public static ObjectExplorerNodeDescriptor CreateSystemViewsFolder(string databaseName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(databaseName);
        return new ObjectExplorerNodeDescriptor(
            Key: "Folder:SystemViews",
            Text: "System Views",
            Kind: ObjectExplorerNodeKind.Folder,
            FolderKind: ObjectExplorerFolderKind.SystemViews,
            LabelKey: "ObjectExplorerSystemViews",
            HasLazyChildren: true,
            SupportsFiltering: true,
            DatabaseName: databaseName);
    }

    public static ObjectExplorerNodeDescriptor CreateTableNode(string databaseName, TableCatalogEntry entry)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(databaseName);
        ArgumentNullException.ThrowIfNull(entry);

        var displayName = FormatSchemaQualifiedName(entry.SchemaName, entry.Name);
        return new ObjectExplorerNodeDescriptor(
            Key: $"Table:{displayName}",
            Text: displayName,
            Kind: ResolveTableIconKind(entry),
            FolderKind: ObjectExplorerFolderKind.Table,
            HasLazyChildren: true,
            SupportsFiltering: false,
            DatabaseName: databaseName,
            SchemaName: entry.SchemaName,
            ObjectName: entry.Name,
            ObjectId: entry.ObjectId);
    }

    public static ObjectExplorerNodeDescriptor CreateViewNode(string databaseName, ViewCatalogEntry entry)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(databaseName);
        ArgumentNullException.ThrowIfNull(entry);

        var displayName = FormatSchemaQualifiedName(entry.SchemaName, entry.Name);
        return new ObjectExplorerNodeDescriptor(
            Key: $"View:{displayName}",
            Text: displayName,
            Kind: ObjectExplorerNodeKind.View,
            FolderKind: ObjectExplorerFolderKind.View,
            HasLazyChildren: true,
            SupportsFiltering: false,
            DatabaseName: databaseName,
            SchemaName: entry.SchemaName,
            ObjectName: entry.Name,
            ObjectId: entry.ObjectId);
    }

    /// <summary>Returns <c>System Tables</c>, <c>FileTables</c>, <c>External Tables</c>, <c>Graph Tables</c>
    /// followed by regular user tables ordered A–Z by display text (OE-002 #8, #12, §5).</summary>
    public static IReadOnlyList<ObjectExplorerNodeDescriptor> CreateTablesFolderChildren(
        string databaseName,
        IEnumerable<TableCatalogEntry> entries)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(databaseName);
        ArgumentNullException.ThrowIfNull(entries);

        var children = new List<ObjectExplorerNodeDescriptor>
        {
            CreateSystemTablesFolder(databaseName),
            CreateFileTablesFolder(databaseName),
            CreateExternalTablesFolder(databaseName),
            CreateGraphTablesFolder(databaseName)
        };

        var userTables = entries
            .Where(entry => entry.IsUserTable)
            .Select(entry => CreateTableNode(databaseName, entry))
            .OrderBy(node => node.Text, DisplayNameComparer);

        children.AddRange(userTables);
        return children;
    }

    /// <summary>Returns system tables (<c>is_ms_shipped = 1</c>) ordered A–Z (OE-002 #8, §7).</summary>
    public static IReadOnlyList<ObjectExplorerNodeDescriptor> CreateSystemTableNodes(
        string databaseName,
        IEnumerable<TableCatalogEntry> entries)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(databaseName);
        ArgumentNullException.ThrowIfNull(entries);

        return entries
            .Where(entry => entry.IsSystemTable)
            .Select(entry => CreateTableNode(databaseName, entry))
            .OrderBy(node => node.Text, DisplayNameComparer)
            .ToArray();
    }

    /// <summary>Returns FileTables (<c>is_filetable = 1</c>, non-system) ordered A–Z (OE-002 §4, §9).</summary>
    public static IReadOnlyList<ObjectExplorerNodeDescriptor> CreateFileTableNodes(
        string databaseName,
        IEnumerable<TableCatalogEntry> entries)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(databaseName);
        ArgumentNullException.ThrowIfNull(entries);

        return entries
            .Where(entry => entry.IsFileTableEntry)
            .Select(entry => CreateTableNode(databaseName, entry))
            .OrderBy(node => node.Text, DisplayNameComparer)
            .ToArray();
    }

    /// <summary>Returns external tables (<c>is_external = 1</c>, non-system) ordered A–Z (OE-002 §4, §9).</summary>
    public static IReadOnlyList<ObjectExplorerNodeDescriptor> CreateExternalTableNodes(
        string databaseName,
        IEnumerable<TableCatalogEntry> entries)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(databaseName);
        ArgumentNullException.ThrowIfNull(entries);

        return entries
            .Where(entry => entry.IsExternalTableEntry)
            .Select(entry => CreateTableNode(databaseName, entry))
            .OrderBy(node => node.Text, DisplayNameComparer)
            .ToArray();
    }

    /// <summary>Returns graph node and edge tables (<c>is_node = 1 OR is_edge = 1</c>, non-system) ordered A–Z (OE-002 §4, §9).</summary>
    public static IReadOnlyList<ObjectExplorerNodeDescriptor> CreateGraphTableNodes(
        string databaseName,
        IEnumerable<TableCatalogEntry> entries)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(databaseName);
        ArgumentNullException.ThrowIfNull(entries);

        return entries
            .Where(entry => entry.IsGraphTable)
            .Select(entry => CreateTableNode(databaseName, entry))
            .OrderBy(node => node.Text, DisplayNameComparer)
            .ToArray();
    }

    /// <summary>Returns <c>System Views</c> followed by user views ordered A–Z by display text (OE-002 §4, §5, §7).</summary>
    public static IReadOnlyList<ObjectExplorerNodeDescriptor> CreateViewsFolderChildren(
        string databaseName,
        IEnumerable<ViewCatalogEntry> entries)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(databaseName);
        ArgumentNullException.ThrowIfNull(entries);

        var children = new List<ObjectExplorerNodeDescriptor>
        {
            CreateSystemViewsFolder(databaseName)
        };

        var userViews = entries
            .Where(entry => entry.IsUserView)
            .Select(entry => CreateViewNode(databaseName, entry))
            .OrderBy(node => node.Text, DisplayNameComparer);

        children.AddRange(userViews);
        return children;
    }

    /// <summary>Returns system views (<c>is_ms_shipped = 1</c>) ordered A–Z (OE-002 §4, §7).</summary>
    public static IReadOnlyList<ObjectExplorerNodeDescriptor> CreateSystemViewNodes(
        string databaseName,
        IEnumerable<ViewCatalogEntry> entries)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(databaseName);
        ArgumentNullException.ThrowIfNull(entries);

        return entries
            .Where(entry => entry.IsSystemView)
            .Select(entry => CreateViewNode(databaseName, entry))
            .OrderBy(node => node.Text, DisplayNameComparer)
            .ToArray();
    }

    /// <summary>Returns the six child folders of a table node in OE-002 §4 order:
    /// Columns, Keys, Constraints, Triggers, Indexes, Statistics.</summary>
    public static IReadOnlyList<ObjectExplorerNodeDescriptor> CreateTableChildFolders(
        string databaseName,
        string? schemaName,
        string? tableName,
        int? objectId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(databaseName);
        return CreateObjectChildFolders(TableChildFolders, databaseName, schemaName, tableName, objectId);
    }

    /// <summary>Returns the four child folders of a view node in OE-002 §4 order:
    /// Columns, Triggers, Indexes, Statistics.</summary>
    public static IReadOnlyList<ObjectExplorerNodeDescriptor> CreateViewChildFolders(
        string databaseName,
        string? schemaName,
        string? viewName,
        int? objectId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(databaseName);
        return CreateObjectChildFolders(ViewChildFolders, databaseName, schemaName, viewName, objectId);
    }

    private static ObjectExplorerNodeDescriptor[] CreateObjectChildFolders(
        (ObjectExplorerFolderKind Kind, string Key, string LabelKey, string DefaultLabel)[] folders,
        string databaseName,
        string? schemaName,
        string? objectName,
        int? objectId)
    {
        var result = new ObjectExplorerNodeDescriptor[folders.Length];
        for (var i = 0; i < folders.Length; i++)
        {
            var folder = folders[i];
            result[i] = new ObjectExplorerNodeDescriptor(
                Key: folder.Key,
                Text: folder.DefaultLabel,
                Kind: ObjectExplorerNodeKind.Folder,
                FolderKind: folder.Kind,
                LabelKey: folder.LabelKey,
                HasLazyChildren: true,
                SupportsFiltering: false,
                DatabaseName: databaseName,
                SchemaName: schemaName,
                ObjectName: objectName,
                ObjectId: objectId);
        }
        return result;
    }
}
