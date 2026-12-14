namespace Tsdm.Core;

public enum ConnectionHistorySortOrder
{
    DateAdded,
    Name
}

public enum ModernConnectionBrowseRoot
{
    Local,
    Network,
    RegisteredServers
}

public sealed record ModernConnectionListItem(
    ConnectionProfile Profile,
    string DisplayText,
    bool IsFavorite);

public sealed record ModernConnectionGroups(
    IReadOnlyList<ModernConnectionListItem> Favorites,
    IReadOnlyList<ModernConnectionListItem> Recent);

/// <summary>Pure list, formatting, filtering, and sorting logic for the modern connection dialog (P2-017 §4–§7).</summary>
public static class ModernConnectionListModel
{
    /// <summary>P2-017 §5 Linux adaptation: Browse roots without cloud subscription nodes.</summary>
    public static IReadOnlyList<ModernConnectionBrowseRoot> BrowseRoots { get; } =
    [
        ModernConnectionBrowseRoot.Local,
        ModernConnectionBrowseRoot.Network,
        ModernConnectionBrowseRoot.RegisteredServers
    ];

    /// <summary>Formats a connection history row as documented in P2-017 §5 and D-CONNECT-HISTORY:
    /// <c>&lt;custom name&gt; - &lt;server&gt;, &lt;database or &lt;default&gt;&gt; (&lt;user&gt;)</c>
    /// (omitting the custom-name prefix when empty, and omitting <c>(&lt;user&gt;)</c> when no user applies).</summary>
    public static string FormatEntryText(
        ConnectionProfile profile,
        string? defaultDatabaseLabel = null,
        string? kerberosPrincipal = null)
    {
        ArgumentNullException.ThrowIfNull(profile);
        var server = profile.Server.Trim();
        var customName = profile.CustomName.Trim();
        var database = ConnectionProfile.NormalizeDatabase(profile.Database);
        if (database.Length == 0)
            database = string.IsNullOrWhiteSpace(defaultDatabaseLabel)
                ? ConnectionProfile.DefaultSelectionToken
                : defaultDatabaseLabel.Trim();

        var user = profile.Authentication == ConnectionAuthentication.Kerberos
            ? (string.IsNullOrWhiteSpace(profile.Login) ? kerberosPrincipal?.Trim() ?? "" : profile.Login.Trim())
            : profile.Login.Trim();

        var prefix = customName.Length > 0 ? $"{customName} - {server}" : server;
        var suffix = user.Length > 0 ? $" ({user})" : "";
        return $"{prefix}, {database}{suffix}";
    }

    public static ModernConnectionGroups BuildGroups(
        ConnectionHistory? history,
        string? filter,
        ConnectionHistorySortOrder sortOrder,
        string? defaultDatabaseLabel = null,
        string? kerberosPrincipal = null)
    {
        if (history == null)
            return new([], []);

        var trimmedFilter = filter?.Trim() ?? "";
        var favorites = BuildGroup(history.Favorites, isFavorite: true, trimmedFilter, sortOrder,
            defaultDatabaseLabel, kerberosPrincipal);
        var recent = BuildGroup(history.RecentConnections, isFavorite: false, trimmedFilter, sortOrder,
            defaultDatabaseLabel, kerberosPrincipal);
        return new(favorites, recent);
    }

    private static IReadOnlyList<ModernConnectionListItem> BuildGroup(
        IReadOnlyList<ConnectionProfile> profiles,
        bool isFavorite,
        string filter,
        ConnectionHistorySortOrder sortOrder,
        string? defaultDatabaseLabel,
        string? kerberosPrincipal)
    {
        IEnumerable<ModernConnectionListItem> items = profiles
            .Select(profile => new ModernConnectionListItem(
                profile,
                FormatEntryText(profile, defaultDatabaseLabel, kerberosPrincipal),
                isFavorite));

        if (filter.Length > 0)
            items = items.Where(item => item.DisplayText.Contains(filter, StringComparison.OrdinalIgnoreCase));

        if (sortOrder == ConnectionHistorySortOrder.Name)
        {
            items = items
                .OrderBy(item => item.DisplayText, StringComparer.CurrentCultureIgnoreCase)
                .ThenBy(item => item.DisplayText, StringComparer.OrdinalIgnoreCase);
        }

        return items.ToArray();
    }
}
