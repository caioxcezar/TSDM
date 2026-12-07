namespace Tsdm.Core;

/// <summary>Eligibility checks and T-SQL builders for taking a user database offline or bringing it
/// online from Object Explorer (OE-004 §6.3.1, §9).</summary>
public static class ObjectExplorerDatabaseAvailability
{
    /// <summary>Resolves the unquoted database name from a database node, or null when unavailable.</summary>
    public static string? ResolveDatabaseName(ObjectExplorerNode? node)
    {
        if (node is not { FolderKind: ObjectExplorerFolderKind.Database })
            return null;

        if (!string.IsNullOrWhiteSpace(node.DatabaseName))
            return node.DatabaseName;
        if (!string.IsNullOrWhiteSpace(node.ObjectName))
            return node.ObjectName;
        return string.IsNullOrWhiteSpace(node.BaseText) ? null : node.BaseText;
    }

    /// <summary>Returns true when <paramref name="node"/> is a connected, non-system, non-snapshot,
    /// online database that can be taken offline (OE-004 §6.3.1).</summary>
    public static bool CanTakeOffline(ObjectExplorerNode? node) =>
        node is { FolderKind: ObjectExplorerFolderKind.Database } &&
        node.ServerRoot.Connection is not null &&
        !ObjectExplorerContextMenuBuilder.IsSystemDatabase(node) &&
        !ObjectExplorerContextMenuBuilder.IsDatabaseSnapshot(node) &&
        !ObjectExplorerContextMenuBuilder.IsOfflineDatabase(node) &&
        !string.IsNullOrWhiteSpace(ResolveDatabaseName(node));

    /// <summary>Returns true when <paramref name="node"/> is a connected, non-system, non-snapshot,
    /// offline database that can be brought online (OE-004 §6.3.1).</summary>
    public static bool CanBringOnline(ObjectExplorerNode? node) =>
        node is { FolderKind: ObjectExplorerFolderKind.Database } &&
        node.ServerRoot.Connection is not null &&
        !ObjectExplorerContextMenuBuilder.IsSystemDatabase(node) &&
        !ObjectExplorerContextMenuBuilder.IsDatabaseSnapshot(node) &&
        ObjectExplorerContextMenuBuilder.IsOfflineDatabase(node) &&
        !string.IsNullOrWhiteSpace(ResolveDatabaseName(node));

    /// <summary>Builds <c>ALTER DATABASE [&lt;db&gt;] SET OFFLINE [WITH ROLLBACK IMMEDIATE];</c> (OE-004 §9).</summary>
    public static string BuildTakeOfflineStatement(string databaseName, bool dropActiveConnections)
    {
        var quoted = QuoteIdentifier(databaseName);
        return dropActiveConnections
            ? $"ALTER DATABASE {quoted} SET OFFLINE WITH ROLLBACK IMMEDIATE;"
            : $"ALTER DATABASE {quoted} SET OFFLINE;";
    }

    /// <summary>Builds <c>ALTER DATABASE [&lt;db&gt;] SET ONLINE;</c> (OE-004 §9).</summary>
    public static string BuildBringOnlineStatement(string databaseName)
    {
        var quoted = QuoteIdentifier(databaseName);
        return $"ALTER DATABASE {quoted} SET ONLINE;";
    }

    /// <summary>Quotes a T-SQL identifier in brackets, escaping closing brackets as <c>]]</c>.</summary>
    public static string QuoteIdentifier(string identifier)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(identifier);
        return $"[{identifier.Replace("]", "]]", StringComparison.Ordinal)}]";
    }
}
