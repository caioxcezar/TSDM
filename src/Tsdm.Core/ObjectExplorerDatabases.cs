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
        var access = entry.UserAccessDescription.Trim().ToUpperInvariant();
        var flags = ObjectExplorerIconState.None;
        string? formatKey = null;
        string? defaultFormat = null;
        var canExpand = true;

        switch (state)
        {
            case "OFFLINE":
            case "OFFLINE_SECONDARY":
                flags |= ObjectExplorerIconState.Offline;
                formatKey = OfflineFormatKey;
                defaultFormat = DefaultOfflineFormat;
                canExpand = false;
                break;
            case "SUSPECT":
                flags |= ObjectExplorerIconState.Warning;
                formatKey = SuspectFormatKey;
                defaultFormat = DefaultSuspectFormat;
                canExpand = false;
                break;
            case "RECOVERY_PENDING":
                flags |= ObjectExplorerIconState.Warning;
                formatKey = RecoveryPendingFormatKey;
                defaultFormat = DefaultRecoveryPendingFormat;
                canExpand = false;
                break;
            case "EMERGENCY":
                flags |= ObjectExplorerIconState.Warning;
                formatKey = EmergencyFormatKey;
                defaultFormat = DefaultEmergencyFormat;
                break;
            case "RESTORING":
                flags |= ObjectExplorerIconState.Restoring;
                formatKey = RestoringFormatKey;
                defaultFormat = DefaultRestoringFormat;
                canExpand = false;
                break;
            case "RECOVERING":
                flags |= ObjectExplorerIconState.Restoring;
                formatKey = RecoveringFormatKey;
                defaultFormat = DefaultRecoveringFormat;
                canExpand = false;
                break;
            case "COPYING":
                flags |= ObjectExplorerIconState.Restoring;
                formatKey = CopyingFormatKey;
                defaultFormat = DefaultCopyingFormat;
                canExpand = false;
                break;
        }

        if (entry.IsSnapshot)
            flags |= ObjectExplorerIconState.Snapshot;
        if (entry.IsReadOnly)
            flags |= ObjectExplorerIconState.ReadOnly;
        if (string.Equals(access, "SINGLE_USER", StringComparison.Ordinal) ||
            string.Equals(access, "RESTRICTED_USER", StringComparison.Ordinal))
            flags |= ObjectExplorerIconState.SingleUser;
        if (entry.IsSystemDatabase)
            flags |= ObjectExplorerIconState.System;

        var kind = ObjectExplorerIcons.ResolveKind(ObjectExplorerNodeKind.Database, flags);
        if (formatKey == null && !entry.IsSnapshot)
        {
            if (entry.IsReadOnly)
            {
                formatKey = ReadOnlyFormatKey;
                defaultFormat = DefaultReadOnlyFormat;
            }
            else if (string.Equals(access, "SINGLE_USER", StringComparison.Ordinal))
            {
                formatKey = SingleUserFormatKey;
                defaultFormat = DefaultSingleUserFormat;
            }
            else if (string.Equals(access, "RESTRICTED_USER", StringComparison.Ordinal))
            {
                formatKey = RestrictedUserFormatKey;
                defaultFormat = DefaultRestrictedUserFormat;
            }
        }

        return new(kind, formatKey, defaultFormat, canExpand);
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

    /// <summary>Returns the child folders of an accessible database in OE-002 #4 order:
    /// Tables, Views, Synonyms, Programmability, Query Store (only when <paramref name="includeQueryStore"/>,
    /// OE-002 §7.4), Storage, Security.</summary>
    public static IReadOnlyList<ObjectExplorerNodeDescriptor> CreateDatabaseChildFolders(
        string databaseName,
        bool includeQueryStore = false)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(databaseName);

        var folders = new List<ObjectExplorerNodeDescriptor>(DatabaseFolders.Length + 1);
        foreach (var folder in DatabaseFolders)
        {
            if (folder.Kind == ObjectExplorerFolderKind.Storage && includeQueryStore)
                folders.Add(QueryStore.CreateFolder(databaseName));
            folders.Add(new ObjectExplorerNodeDescriptor(
                Key: folder.Key,
                Text: folder.DefaultLabel,
                Kind: ObjectExplorerNodeKind.Folder,
                FolderKind: folder.Kind,
                LabelKey: folder.LabelKey,
                HasLazyChildren: true,
                SupportsFiltering: folder.SupportsFiltering,
                DatabaseName: databaseName));
        }
        return folders;
    }
}
