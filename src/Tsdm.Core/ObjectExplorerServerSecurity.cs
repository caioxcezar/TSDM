namespace Tsdm.Core;

/// <summary>Catalog row returned from <c>sys.server_principals</c> for server logins (OE-002 §9, OE-003 §9).</summary>
public sealed record ServerLoginCatalogEntry(
    string Name,
    int PrincipalId,
    string Type,
    bool IsDisabled = false)
{
    private static readonly HashSet<string> AllowedLoginTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        "S", // SQL login
        "U", // Windows login
        "G", // Windows group
        "E", // External login from Microsoft Entra ID
        "X", // External group from Microsoft Entra ID
        "C", // Login mapped to a certificate
        "K"  // Login mapped to an asymmetric key
    };

    public bool IsSupportedLoginType => !string.IsNullOrWhiteSpace(Type) && AllowedLoginTypes.Contains(Type.Trim());
}

/// <summary>Catalog row returned from <c>sys.server_principals</c> for server roles (OE-002 §9).</summary>
public sealed record ServerRoleCatalogEntry(
    string Name,
    int PrincipalId,
    bool IsFixedRole = false);

/// <summary>Catalog row returned from <c>sys.credentials</c> (OE-002 §9).</summary>
public sealed record CredentialCatalogEntry(
    string Name,
    int CredentialId);

/// <summary>Builds server-level Security subfolders (<c>Logins</c>, <c>Server Roles</c>, <c>Credentials</c>)
/// and their server-scoped leaf nodes (OE-002 §4, §5, §9; OE-003 §5; OE-005 §5).</summary>
public static class ObjectExplorerServerSecurity
{
    /// <summary>OE-002 §5 (†): display-text sort order for server security objects.</summary>
    public static readonly StringComparer DisplayNameComparer = StringComparer.OrdinalIgnoreCase;

    private static readonly (ObjectExplorerFolderKind Kind, string Key, string LabelKey, string DefaultLabel, bool SupportsFiltering)[] SecurityFolders =
    [
        (ObjectExplorerFolderKind.Logins, "Folder:Logins", "ObjectExplorerLogins", "Logins", true),
        (ObjectExplorerFolderKind.ServerRoles, "Folder:ServerRoles", "ObjectExplorerServerRoles", "Server Roles", true),
        (ObjectExplorerFolderKind.Credentials, "Folder:Credentials", "ObjectExplorerCredentials", "Credentials", false)
    ];

    /// <summary>Returns the server-level Security child folders in OE-002 §4 order:
    /// Logins, Server Roles, Credentials. Out-of-scope folders are omitted.</summary>
    public static IReadOnlyList<ObjectExplorerNodeDescriptor> CreateSecurityChildFolders()
    {
        var folders = new ObjectExplorerNodeDescriptor[SecurityFolders.Length];
        for (var i = 0; i < SecurityFolders.Length; i++)
        {
            var folder = SecurityFolders[i];
            folders[i] = new ObjectExplorerNodeDescriptor(
                Key: folder.Key,
                Text: folder.DefaultLabel,
                Kind: ObjectExplorerNodeKind.Folder,
                FolderKind: folder.Kind,
                LabelKey: folder.LabelKey,
                HasLazyChildren: true,
                SupportsFiltering: folder.SupportsFiltering);
        }
        return folders;
    }

    public static ObjectExplorerNodeKind ResolveLoginIconKind(ServerLoginCatalogEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        return ObjectExplorerIcons.ResolveKind(
            ObjectExplorerNodeKind.Login,
            entry.IsDisabled ? ObjectExplorerIconState.Disabled : ObjectExplorerIconState.None);
    }

    public static ObjectExplorerNodeDescriptor CreateLoginNode(ServerLoginCatalogEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        ArgumentException.ThrowIfNullOrWhiteSpace(entry.Name);

        return new ObjectExplorerNodeDescriptor(
            Key: $"Login:{entry.Name}",
            Text: entry.Name,
            Kind: ResolveLoginIconKind(entry),
            FolderKind: ObjectExplorerFolderKind.None,
            HasLazyChildren: false,
            SupportsFiltering: false,
            ObjectName: entry.Name,
            ObjectId: entry.PrincipalId);
    }

    /// <summary>Returns server login nodes (<c>type IN ('S','U','G','E','X','C','K')</c>) ordered A–Z
    /// by display text using case-insensitive ordinal comparison (OE-002 §4, §5, §9).</summary>
    public static IReadOnlyList<ObjectExplorerNodeDescriptor> CreateLoginNodes(
        IEnumerable<ServerLoginCatalogEntry> entries)
    {
        ArgumentNullException.ThrowIfNull(entries);

        return entries
            .Where(entry => entry.IsSupportedLoginType)
            .Select(CreateLoginNode)
            .OrderBy(node => node.Text, DisplayNameComparer)
            .ToArray();
    }

    public static ObjectExplorerNodeDescriptor CreateServerRoleNode(ServerRoleCatalogEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        ArgumentException.ThrowIfNullOrWhiteSpace(entry.Name);

        return new ObjectExplorerNodeDescriptor(
            Key: $"ServerRole:{entry.Name}",
            Text: entry.Name,
            Kind: ObjectExplorerNodeKind.Role,
            FolderKind: ObjectExplorerFolderKind.None,
            HasLazyChildren: false,
            SupportsFiltering: false,
            ObjectName: entry.Name,
            ObjectId: entry.PrincipalId,
            IsFixedRole: entry.IsFixedRole);
    }

    /// <summary>Returns server role nodes (<c>type = 'R'</c>) ordered A–Z by display text (OE-002 §4, §5, §9).</summary>
    public static IReadOnlyList<ObjectExplorerNodeDescriptor> CreateServerRoleNodes(
        IEnumerable<ServerRoleCatalogEntry> entries)
    {
        ArgumentNullException.ThrowIfNull(entries);

        return entries
            .Select(CreateServerRoleNode)
            .OrderBy(node => node.Text, DisplayNameComparer)
            .ToArray();
    }

    public static ObjectExplorerNodeDescriptor CreateCredentialNode(CredentialCatalogEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        ArgumentException.ThrowIfNullOrWhiteSpace(entry.Name);

        return new ObjectExplorerNodeDescriptor(
            Key: $"Credential:{entry.Name}",
            Text: entry.Name,
            Kind: ObjectExplorerNodeKind.Credential,
            FolderKind: ObjectExplorerFolderKind.None,
            HasLazyChildren: false,
            SupportsFiltering: false,
            ObjectName: entry.Name,
            ObjectId: entry.CredentialId);
    }

    /// <summary>Returns credential nodes ordered A–Z by display text (OE-002 §4, §5, §9).</summary>
    public static IReadOnlyList<ObjectExplorerNodeDescriptor> CreateCredentialNodes(
        IEnumerable<CredentialCatalogEntry> entries)
    {
        ArgumentNullException.ThrowIfNull(entries);

        return entries
            .Select(CreateCredentialNode)
            .OrderBy(node => node.Text, DisplayNameComparer)
            .ToArray();
    }
}
