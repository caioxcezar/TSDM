namespace Tsdm.Core;

/// <summary>Catalog row returned from <c>sys.synonyms</c> joined to <c>sys.schemas</c> (OE-002 §9).</summary>
public sealed record SynonymCatalogEntry(
    string SchemaName,
    string Name,
    int ObjectId,
    DateTime CreateDate = default);

/// <summary>Catalog row returned from <c>sys.filegroups</c> (OE-002 §9).</summary>
public sealed record FilegroupCatalogEntry(
    string Name,
    int DataSpaceId);

/// <summary>Catalog row returned from <c>sys.partition_schemes</c> (OE-002 §9).</summary>
public sealed record PartitionSchemeCatalogEntry(
    string Name,
    int DataSpaceId);

/// <summary>Catalog row returned from <c>sys.partition_functions</c> (OE-002 §9).</summary>
public sealed record PartitionFunctionCatalogEntry(
    string Name,
    int FunctionId);

/// <summary>Catalog row returned from <c>sys.database_principals</c> for database users (OE-002 §9, OE-003 §5).</summary>
public sealed record DatabaseUserCatalogEntry(
    string Name,
    int PrincipalId,
    string Type,
    bool HasConnect = true)
{
    private static readonly HashSet<string> AllowedUserTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        "S", // SQL user
        "U", // Windows user
        "G", // Windows group
        "E", // External user from Microsoft Entra ID
        "X", // External group from Microsoft Entra ID
        "C", // User mapped to a certificate
        "K"  // User mapped to an asymmetric key
    };

    public bool IsSupportedUserType => !string.IsNullOrWhiteSpace(Type) && AllowedUserTypes.Contains(Type.Trim());
}

/// <summary>Catalog row returned from <c>sys.database_principals</c> for database roles (OE-002 §9).</summary>
public sealed record DatabaseRoleCatalogEntry(
    string Name,
    int PrincipalId,
    bool IsFixedRole = false);

/// <summary>Catalog row returned from <c>sys.database_principals</c> for application roles (OE-002 §9).</summary>
public sealed record ApplicationRoleCatalogEntry(
    string Name,
    int PrincipalId);

/// <summary>Catalog row returned from <c>sys.schemas</c> (OE-002 §9).</summary>
public sealed record SchemaCatalogEntry(
    string Name,
    int SchemaId,
    int PrincipalId = 0);

/// <summary>Builds database-scoped Synonyms, Storage (<c>Filegroups</c>, <c>Partition Schemes</c>,
/// <c>Partition Functions</c>), and Security (<c>Users</c>, <c>Roles</c>, <c>Schemas</c>) folders
/// and leaf nodes (OE-002 §4, §5, §7, §9; OE-003 §5; OE-005 §5).</summary>
public static class ObjectExplorerDatabaseSecuritySynonymsStorage
{
    /// <summary>OE-002 §5 (†): display-text sort order for database security, synonym, and storage objects.</summary>
    public static readonly StringComparer DisplayNameComparer = ObjectExplorerTablesAndViews.DisplayNameComparer;

    private static readonly (ObjectExplorerFolderKind Kind, string Key, string LabelKey, string DefaultLabel, bool SupportsFiltering)[] StorageFolders =
    [
        (ObjectExplorerFolderKind.Filegroups, "Folder:Filegroups", "ObjectExplorerFilegroups", "Filegroups", false),
        (ObjectExplorerFolderKind.PartitionSchemes, "Folder:PartitionSchemes", "ObjectExplorerPartitionSchemes", "Partition Schemes", false),
        (ObjectExplorerFolderKind.PartitionFunctions, "Folder:PartitionFunctions", "ObjectExplorerPartitionFunctions", "Partition Functions", false)
    ];

    private static readonly (ObjectExplorerFolderKind Kind, string Key, string LabelKey, string DefaultLabel, bool SupportsFiltering)[] DatabaseSecurityFolders =
    [
        (ObjectExplorerFolderKind.Users, "Folder:Users", "ObjectExplorerUsers", "Users", true),
        (ObjectExplorerFolderKind.Roles, "Folder:Roles", "ObjectExplorerRoles", "Roles", false),
        (ObjectExplorerFolderKind.Schemas, "Folder:Schemas", "ObjectExplorerSchemas", "Schemas", true)
    ];

    private static readonly (ObjectExplorerFolderKind Kind, string Key, string LabelKey, string DefaultLabel, bool SupportsFiltering)[] RolesFolders =
    [
        (ObjectExplorerFolderKind.DatabaseRoles, "Folder:DatabaseRoles", "ObjectExplorerDatabaseRoles", "Database Roles", true),
        (ObjectExplorerFolderKind.ApplicationRoles, "Folder:ApplicationRoles", "ObjectExplorerApplicationRoles", "Application Roles", true)
    ];

    /// <summary>Returns the three Storage child folders in OE-002 §4 order:
    /// Filegroups, Partition Schemes, Partition Functions. Out-of-scope folders are omitted.</summary>
    public static IReadOnlyList<ObjectExplorerNodeDescriptor> CreateStorageChildFolders(string databaseName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(databaseName);
        return CreateDatabaseFolders(StorageFolders, databaseName);
    }

    /// <summary>Returns the three database Security child folders in OE-002 §4 order:
    /// Users, Roles, Schemas. Out-of-scope folders are omitted.</summary>
    public static IReadOnlyList<ObjectExplorerNodeDescriptor> CreateDatabaseSecurityChildFolders(string databaseName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(databaseName);
        return CreateDatabaseFolders(DatabaseSecurityFolders, databaseName);
    }

    /// <summary>Returns the two Roles child folders in OE-002 §4 order:
    /// Database Roles, Application Roles.</summary>
    public static IReadOnlyList<ObjectExplorerNodeDescriptor> CreateRolesChildFolders(string databaseName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(databaseName);
        return CreateDatabaseFolders(RolesFolders, databaseName);
    }

    public static ObjectExplorerNodeDescriptor CreateSynonymNode(string databaseName, SynonymCatalogEntry entry)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(databaseName);
        ArgumentNullException.ThrowIfNull(entry);

        var displayName = ObjectExplorerTablesAndViews.FormatSchemaQualifiedName(entry.SchemaName, entry.Name);
        return new ObjectExplorerNodeDescriptor(
            Key: $"Synonym:{displayName}",
            Text: displayName,
            Kind: ObjectExplorerNodeKind.Synonym,
            FolderKind: ObjectExplorerFolderKind.None,
            HasLazyChildren: false,
            SupportsFiltering: false,
            DatabaseName: databaseName,
            SchemaName: entry.SchemaName,
            ObjectName: entry.Name,
            ObjectId: entry.ObjectId);
    }

    /// <summary>Returns synonym nodes formatted as <c>&lt;schema&gt;.&lt;synonym&gt;</c> ordered A–Z
    /// by display text (OE-002 §4, §5, §9).</summary>
    public static IReadOnlyList<ObjectExplorerNodeDescriptor> CreateSynonymNodes(
        string databaseName,
        IEnumerable<SynonymCatalogEntry> entries)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(databaseName);
        ArgumentNullException.ThrowIfNull(entries);

        return entries
            .Select(entry => CreateSynonymNode(databaseName, entry))
            .OrderBy(node => node.Text, DisplayNameComparer)
            .ToArray();
    }

    public static ObjectExplorerNodeDescriptor CreateFilegroupNode(string databaseName, FilegroupCatalogEntry entry)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(databaseName);
        ArgumentNullException.ThrowIfNull(entry);
        ArgumentException.ThrowIfNullOrWhiteSpace(entry.Name);

        return new ObjectExplorerNodeDescriptor(
            Key: $"Filegroup:{entry.Name}",
            Text: entry.Name,
            Kind: ObjectExplorerNodeKind.Filegroup,
            FolderKind: ObjectExplorerFolderKind.None,
            HasLazyChildren: false,
            SupportsFiltering: false,
            DatabaseName: databaseName,
            ObjectName: entry.Name,
            ObjectId: entry.DataSpaceId);
    }

    /// <summary>Returns filegroup nodes ordered A–Z by display text (OE-002 §4, §5, §9).</summary>
    public static IReadOnlyList<ObjectExplorerNodeDescriptor> CreateFilegroupNodes(
        string databaseName,
        IEnumerable<FilegroupCatalogEntry> entries)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(databaseName);
        ArgumentNullException.ThrowIfNull(entries);

        return entries
            .Select(entry => CreateFilegroupNode(databaseName, entry))
            .OrderBy(node => node.Text, DisplayNameComparer)
            .ToArray();
    }

    public static ObjectExplorerNodeDescriptor CreatePartitionSchemeNode(string databaseName, PartitionSchemeCatalogEntry entry)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(databaseName);
        ArgumentNullException.ThrowIfNull(entry);
        ArgumentException.ThrowIfNullOrWhiteSpace(entry.Name);

        return new ObjectExplorerNodeDescriptor(
            Key: $"PartitionScheme:{entry.Name}",
            Text: entry.Name,
            Kind: ObjectExplorerNodeKind.PartitionScheme,
            FolderKind: ObjectExplorerFolderKind.None,
            HasLazyChildren: false,
            SupportsFiltering: false,
            DatabaseName: databaseName,
            ObjectName: entry.Name,
            ObjectId: entry.DataSpaceId);
    }

    /// <summary>Returns partition scheme nodes ordered A–Z by display text (OE-002 §4, §5, §9).</summary>
    public static IReadOnlyList<ObjectExplorerNodeDescriptor> CreatePartitionSchemeNodes(
        string databaseName,
        IEnumerable<PartitionSchemeCatalogEntry> entries)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(databaseName);
        ArgumentNullException.ThrowIfNull(entries);

        return entries
            .Select(entry => CreatePartitionSchemeNode(databaseName, entry))
            .OrderBy(node => node.Text, DisplayNameComparer)
            .ToArray();
    }

    public static ObjectExplorerNodeDescriptor CreatePartitionFunctionNode(string databaseName, PartitionFunctionCatalogEntry entry)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(databaseName);
        ArgumentNullException.ThrowIfNull(entry);
        ArgumentException.ThrowIfNullOrWhiteSpace(entry.Name);

        return new ObjectExplorerNodeDescriptor(
            Key: $"PartitionFunction:{entry.Name}",
            Text: entry.Name,
            Kind: ObjectExplorerNodeKind.PartitionFunction,
            FolderKind: ObjectExplorerFolderKind.None,
            HasLazyChildren: false,
            SupportsFiltering: false,
            DatabaseName: databaseName,
            ObjectName: entry.Name,
            ObjectId: entry.FunctionId);
    }

    /// <summary>Returns partition function nodes ordered A–Z by display text (OE-002 §4, §5, §9).</summary>
    public static IReadOnlyList<ObjectExplorerNodeDescriptor> CreatePartitionFunctionNodes(
        string databaseName,
        IEnumerable<PartitionFunctionCatalogEntry> entries)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(databaseName);
        ArgumentNullException.ThrowIfNull(entries);

        return entries
            .Select(entry => CreatePartitionFunctionNode(databaseName, entry))
            .OrderBy(node => node.Text, DisplayNameComparer)
            .ToArray();
    }

    public static ObjectExplorerNodeKind ResolveUserIconKind(DatabaseUserCatalogEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        return ObjectExplorerIcons.ResolveKind(
            ObjectExplorerNodeKind.User,
            entry.HasConnect ? ObjectExplorerIconState.None : ObjectExplorerIconState.Disabled);
    }

    public static ObjectExplorerNodeDescriptor CreateUserNode(string databaseName, DatabaseUserCatalogEntry entry)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(databaseName);
        ArgumentNullException.ThrowIfNull(entry);
        ArgumentException.ThrowIfNullOrWhiteSpace(entry.Name);

        return new ObjectExplorerNodeDescriptor(
            Key: $"User:{entry.Name}",
            Text: entry.Name,
            Kind: ResolveUserIconKind(entry),
            FolderKind: ObjectExplorerFolderKind.None,
            HasLazyChildren: false,
            SupportsFiltering: false,
            DatabaseName: databaseName,
            ObjectName: entry.Name,
            ObjectId: entry.PrincipalId);
    }

    /// <summary>Returns database user nodes (<c>type IN ('S','U','G','E','X','C','K')</c>) ordered A–Z
    /// by display text (OE-002 §4, §5, §9; OE-003 §5).</summary>
    public static IReadOnlyList<ObjectExplorerNodeDescriptor> CreateUserNodes(
        string databaseName,
        IEnumerable<DatabaseUserCatalogEntry> entries)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(databaseName);
        ArgumentNullException.ThrowIfNull(entries);

        return entries
            .Where(entry => entry.IsSupportedUserType)
            .Select(entry => CreateUserNode(databaseName, entry))
            .OrderBy(node => node.Text, DisplayNameComparer)
            .ToArray();
    }

    public static ObjectExplorerNodeDescriptor CreateDatabaseRoleNode(string databaseName, DatabaseRoleCatalogEntry entry)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(databaseName);
        ArgumentNullException.ThrowIfNull(entry);
        ArgumentException.ThrowIfNullOrWhiteSpace(entry.Name);

        return new ObjectExplorerNodeDescriptor(
            Key: $"DatabaseRole:{entry.Name}",
            Text: entry.Name,
            Kind: ObjectExplorerNodeKind.Role,
            FolderKind: ObjectExplorerFolderKind.None,
            HasLazyChildren: false,
            SupportsFiltering: false,
            DatabaseName: databaseName,
            ObjectName: entry.Name,
            ObjectId: entry.PrincipalId,
            IsFixedRole: entry.IsFixedRole);
    }

    /// <summary>Returns database role nodes (<c>type = 'R'</c>) ordered A–Z by display text (OE-002 §4, §5, §9).</summary>
    public static IReadOnlyList<ObjectExplorerNodeDescriptor> CreateDatabaseRoleNodes(
        string databaseName,
        IEnumerable<DatabaseRoleCatalogEntry> entries)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(databaseName);
        ArgumentNullException.ThrowIfNull(entries);

        return entries
            .Select(entry => CreateDatabaseRoleNode(databaseName, entry))
            .OrderBy(node => node.Text, DisplayNameComparer)
            .ToArray();
    }

    public static ObjectExplorerNodeDescriptor CreateApplicationRoleNode(string databaseName, ApplicationRoleCatalogEntry entry)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(databaseName);
        ArgumentNullException.ThrowIfNull(entry);
        ArgumentException.ThrowIfNullOrWhiteSpace(entry.Name);

        return new ObjectExplorerNodeDescriptor(
            Key: $"ApplicationRole:{entry.Name}",
            Text: entry.Name,
            Kind: ObjectExplorerNodeKind.ApplicationRole,
            FolderKind: ObjectExplorerFolderKind.None,
            HasLazyChildren: false,
            SupportsFiltering: false,
            DatabaseName: databaseName,
            ObjectName: entry.Name,
            ObjectId: entry.PrincipalId);
    }

    /// <summary>Returns application role nodes (<c>type = 'A'</c>) ordered A–Z by display text (OE-002 §4, §5, §9).</summary>
    public static IReadOnlyList<ObjectExplorerNodeDescriptor> CreateApplicationRoleNodes(
        string databaseName,
        IEnumerable<ApplicationRoleCatalogEntry> entries)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(databaseName);
        ArgumentNullException.ThrowIfNull(entries);

        return entries
            .Select(entry => CreateApplicationRoleNode(databaseName, entry))
            .OrderBy(node => node.Text, DisplayNameComparer)
            .ToArray();
    }

    public static ObjectExplorerNodeDescriptor CreateSchemaNode(string databaseName, SchemaCatalogEntry entry)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(databaseName);
        ArgumentNullException.ThrowIfNull(entry);
        ArgumentException.ThrowIfNullOrWhiteSpace(entry.Name);

        return new ObjectExplorerNodeDescriptor(
            Key: $"Schema:{entry.Name}",
            Text: entry.Name,
            Kind: ObjectExplorerNodeKind.Schema,
            FolderKind: ObjectExplorerFolderKind.None,
            HasLazyChildren: false,
            SupportsFiltering: false,
            DatabaseName: databaseName,
            ObjectName: entry.Name,
            ObjectId: entry.SchemaId);
    }

    /// <summary>Returns schema nodes ordered A–Z by display text (OE-002 §4, §5, §9).</summary>
    public static IReadOnlyList<ObjectExplorerNodeDescriptor> CreateSchemaNodes(
        string databaseName,
        IEnumerable<SchemaCatalogEntry> entries)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(databaseName);
        ArgumentNullException.ThrowIfNull(entries);

        return entries
            .Select(entry => CreateSchemaNode(databaseName, entry))
            .OrderBy(node => node.Text, DisplayNameComparer)
            .ToArray();
    }

    private static ObjectExplorerNodeDescriptor[] CreateDatabaseFolders(
        (ObjectExplorerFolderKind Kind, string Key, string LabelKey, string DefaultLabel, bool SupportsFiltering)[] folders,
        string databaseName)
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
                SupportsFiltering: folder.SupportsFiltering,
                DatabaseName: databaseName);
        }
        return result;
    }
}
