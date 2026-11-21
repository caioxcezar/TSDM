using System.Globalization;

namespace Tsdm.Core;

/// <summary>Catalog row returned from <c>sys.databases</c> (OE-002 §9).</summary>
public sealed record DatabaseCatalogEntry(
    string Name,
    int DatabaseId,
    string StateDescription,
    bool IsReadOnly,
    string UserAccessDescription,
    int? SourceDatabaseId = null)
{
    public const int MaxSystemDatabaseId = 4;

    public bool IsSystemDatabase => DatabaseId > 0 && DatabaseId <= MaxSystemDatabaseId;

    public bool IsSnapshot => SourceDatabaseId.HasValue;

    public bool IsUserDatabase => !IsSystemDatabase && !IsSnapshot;
}

/// <summary>Resolved icon, state suffix format, and expandability for one database node (OE-002 §5, OE-003 §7).</summary>
public sealed record DatabasePresentation(
    ObjectExplorerNodeKind Kind,
    string? StateFormatKey,
    string? DefaultStateFormat,
    bool CanExpand);

/// <summary>Builds Databases folder children, database child folders, and database state presentations
/// (OE-002 §4, §5, §9; OQ-010).</summary>
public static class ObjectExplorerDatabases
{
    /// <summary>OE-002 §5 († / OQ-010): database state suffix resource keys and fallback formats.</summary>
    public const string OfflineFormatKey = "ObjectExplorerDatabaseOffline";
    public const string DefaultOfflineFormat = "{0} (Offline)";

    public const string ReadOnlyFormatKey = "ObjectExplorerDatabaseReadOnly";
    public const string DefaultReadOnlyFormat = "{0} (Read-Only)";

    public const string RestoringFormatKey = "ObjectExplorerDatabaseRestoring";
    public const string DefaultRestoringFormat = "{0} (Restoring...)";

    public const string RecoveringFormatKey = "ObjectExplorerDatabaseRecovering";
    public const string DefaultRecoveringFormat = "{0} (Recovering...)";

    public const string RecoveryPendingFormatKey = "ObjectExplorerDatabaseRecoveryPending";
    public const string DefaultRecoveryPendingFormat = "{0} (Recovery Pending)";

    public const string SingleUserFormatKey = "ObjectExplorerDatabaseSingleUser";
    public const string DefaultSingleUserFormat = "{0} (Single User)";

    public const string RestrictedUserFormatKey = "ObjectExplorerDatabaseRestrictedUser";
    public const string DefaultRestrictedUserFormat = "{0} (Restricted User)";

    public const string EmergencyFormatKey = "ObjectExplorerDatabaseEmergency";
    public const string DefaultEmergencyFormat = "{0} (Emergency)";

    public const string SuspectFormatKey = "ObjectExplorerDatabaseSuspect";
    public const string DefaultSuspectFormat = "{0} (Suspect)";

    public const string CopyingFormatKey = "ObjectExplorerDatabaseCopying";
    public const string DefaultCopyingFormat = "{0} (Copying...)";

    private static readonly (ObjectExplorerFolderKind Kind, string Key, string LabelKey, string DefaultLabel, bool SupportsFiltering)[] DatabaseFolders =
    [
        (ObjectExplorerFolderKind.Tables, "Folder:Tables", "ObjectExplorerTables", "Tables", true),
        (ObjectExplorerFolderKind.Views, "Folder:Views", "ObjectExplorerViews", "Views", true),
        (ObjectExplorerFolderKind.Synonyms, "Folder:Synonyms", "ObjectExplorerSynonyms", "Synonyms", true),
        (ObjectExplorerFolderKind.Programmability, "Folder:Programmability", "ObjectExplorerProgrammability", "Programmability", false),
        (ObjectExplorerFolderKind.Storage, "Folder:Storage", "ObjectExplorerStorage", "Storage", false),
        (ObjectExplorerFolderKind.DatabaseSecurity, "Folder:Security", "ObjectExplorerSecurity", "Security", false)
    ];

    /// <summary>Resolves the node icon kind, optional state suffix format, and expandability for a
    /// database catalog row. Follows OE-003 §7 badge priority:
    /// offline &gt; warning &gt; restoring &gt; snapshot &gt; read-only &gt; single-user &gt; system.</summary>
    public static DatabasePresentation ResolvePresentation(DatabaseCatalogEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);

        var state = entry.StateDescription.Trim().ToUpperInvariant();
        switch (state)
        {
            case "OFFLINE":
            case "OFFLINE_SECONDARY":
                return new(ObjectExplorerNodeKind.OfflineDatabase, OfflineFormatKey, DefaultOfflineFormat, CanExpand: false);
            case "SUSPECT":
                return new(ObjectExplorerNodeKind.DatabaseWarning, SuspectFormatKey, DefaultSuspectFormat, CanExpand: false);
            case "RECOVERY_PENDING":
                return new(ObjectExplorerNodeKind.DatabaseWarning, RecoveryPendingFormatKey, DefaultRecoveryPendingFormat, CanExpand: false);
            case "EMERGENCY":
                return new(ObjectExplorerNodeKind.DatabaseWarning, EmergencyFormatKey, DefaultEmergencyFormat, CanExpand: true);
            case "RESTORING":
                return new(ObjectExplorerNodeKind.RestoringDatabase, RestoringFormatKey, DefaultRestoringFormat, CanExpand: false);
            case "RECOVERING":
                return new(ObjectExplorerNodeKind.RestoringDatabase, RecoveringFormatKey, DefaultRecoveringFormat, CanExpand: false);
            case "COPYING":
                return new(ObjectExplorerNodeKind.RestoringDatabase, CopyingFormatKey, DefaultCopyingFormat, CanExpand: false);
        }

        if (entry.IsSnapshot)
            return new(ObjectExplorerNodeKind.DatabaseSnapshot, null, null, CanExpand: true);

        if (entry.IsReadOnly)
            return new(ObjectExplorerNodeKind.ReadOnlyDatabase, ReadOnlyFormatKey, DefaultReadOnlyFormat, CanExpand: true);

        var access = entry.UserAccessDescription.Trim().ToUpperInvariant();
        if (string.Equals(access, "SINGLE_USER", StringComparison.Ordinal))
            return new(ObjectExplorerNodeKind.SingleUserDatabase, SingleUserFormatKey, DefaultSingleUserFormat, CanExpand: true);

        if (string.Equals(access, "RESTRICTED_USER", StringComparison.Ordinal))
            return new(ObjectExplorerNodeKind.SingleUserDatabase, RestrictedUserFormatKey, DefaultRestrictedUserFormat, CanExpand: true);

        if (entry.IsSystemDatabase)
            return new(ObjectExplorerNodeKind.SystemDatabase, null, null, CanExpand: true);

        return new(ObjectExplorerNodeKind.Database, null, null, CanExpand: true);
    }

    public static ObjectExplorerNodeDescriptor CreateSystemDatabasesFolder() => new(
        Key: "Folder:SystemDatabases",
        Text: "System Databases",
        Kind: ObjectExplorerNodeKind.Folder,
        FolderKind: ObjectExplorerFolderKind.SystemDatabases,
        LabelKey: "ObjectExplorerSystemDatabases",
        HasLazyChildren: true,
        SupportsFiltering: false);

    public static ObjectExplorerNodeDescriptor CreateDatabaseSnapshotsFolder() => new(
        Key: "Folder:DatabaseSnapshots",
        Text: "Database Snapshots",
        Kind: ObjectExplorerNodeKind.Folder,
        FolderKind: ObjectExplorerFolderKind.DatabaseSnapshots,
        LabelKey: "ObjectExplorerDatabaseSnapshots",
        HasLazyChildren: true,
        SupportsFiltering: false);

    public static ObjectExplorerNodeDescriptor CreateDatabaseNode(DatabaseCatalogEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        var presentation = ResolvePresentation(entry);
        var text = presentation.DefaultStateFormat != null
            ? string.Format(CultureInfo.InvariantCulture, presentation.DefaultStateFormat, entry.Name)
            : entry.Name;

        return new ObjectExplorerNodeDescriptor(
            Key: $"Database:{entry.Name}",
            Text: text,
            Kind: presentation.Kind,
            FolderKind: ObjectExplorerFolderKind.Database,
            LabelKey: presentation.StateFormatKey,
            HasLazyChildren: presentation.CanExpand,
            SupportsFiltering: false,
            DatabaseName: entry.Name,
            LabelFormatArgument: presentation.StateFormatKey != null ? entry.Name : null,
            DefaultLabelFormat: presentation.DefaultStateFormat);
    }

    /// <summary>Returns <c>System Databases</c>, <c>Database Snapshots</c>, then user databases ordered A–Z
    /// by display text using case-insensitive ordinal comparison (OE-002 #3, §5).</summary>
    public static IReadOnlyList<ObjectExplorerNodeDescriptor> CreateDatabasesFolderChildren(
        IEnumerable<DatabaseCatalogEntry> entries)
    {
        ArgumentNullException.ThrowIfNull(entries);

        var children = new List<ObjectExplorerNodeDescriptor>
        {
            CreateSystemDatabasesFolder(),
            CreateDatabaseSnapshotsFolder()
        };

        var userDatabases = entries
            .Where(entry => entry.IsUserDatabase)
            .Select(CreateDatabaseNode)
            .OrderBy(node => node.Text, StringComparer.OrdinalIgnoreCase);

        children.AddRange(userDatabases);
        return children;
    }

    /// <summary>Returns system databases (<c>database_id &lt;= 4</c>) ordered A–Z (OE-002 §4, §9).</summary>
    public static IReadOnlyList<ObjectExplorerNodeDescriptor> CreateSystemDatabaseNodes(
        IEnumerable<DatabaseCatalogEntry> entries)
    {
        ArgumentNullException.ThrowIfNull(entries);

        return entries
            .Where(entry => entry.IsSystemDatabase)
            .Select(CreateDatabaseNode)
            .OrderBy(node => node.Text, StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }

    /// <summary>Returns database snapshots (<c>source_database_id IS NOT NULL</c>) ordered A–Z (OE-002 §4, §9).</summary>
    public static IReadOnlyList<ObjectExplorerNodeDescriptor> CreateSnapshotNodes(
        IEnumerable<DatabaseCatalogEntry> entries)
    {
        ArgumentNullException.ThrowIfNull(entries);

        return entries
            .Where(entry => entry.IsSnapshot)
            .Select(CreateDatabaseNode)
            .OrderBy(node => node.Text, StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }

    /// <summary>Returns the six child folders of an accessible database in OE-002 #4 order:
    /// Tables, Views, Synonyms, Programmability, Storage, Security.</summary>
    public static IReadOnlyList<ObjectExplorerNodeDescriptor> CreateDatabaseChildFolders(string databaseName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(databaseName);

        var folders = new ObjectExplorerNodeDescriptor[DatabaseFolders.Length];
        for (var i = 0; i < DatabaseFolders.Length; i++)
        {
            var folder = DatabaseFolders[i];
            folders[i] = new ObjectExplorerNodeDescriptor(
                Key: folder.Key,
                Text: folder.DefaultLabel,
                Kind: ObjectExplorerNodeKind.Folder,
                FolderKind: folder.Kind,
                LabelKey: folder.LabelKey,
                HasLazyChildren: true,
                SupportsFiltering: folder.SupportsFiltering,
                DatabaseName: databaseName);
        }
        return folders;
    }
}
