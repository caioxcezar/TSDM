using System.Data.Common;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Tsdm.Core;

public sealed class ConnectionHistory(AppPaths paths, Action<string> report)
{
    public const int MaximumEntries = 60;
    private static readonly JsonSerializerOptions ExportFormat = new() { WriteIndented = true };
    private static readonly Setting<ConnectionProfile[]> Servers = new("servers", []);
    private static readonly Setting<ConnectionProfile[]> FavoriteServers = new("favorites", []);
    private readonly SettingsStore _store = new(paths, report, "connections.json");

    public IReadOnlyList<ConnectionProfile> Entries =>
        DistinctProfiles((_store.Get(Servers) ?? []).Concat(Favorites)).Take(MaximumEntries).ToArray();

    public IReadOnlyList<ConnectionProfile> Favorites =>
        DistinctProfiles(_store.Get(FavoriteServers) ?? []).Take(MaximumEntries).ToArray();

    public IReadOnlyList<ConnectionProfile> RecentConnections
    {
        get
        {
            var favorites = Favorites.Select(ProfileKey).ToHashSet();
            return DistinctProfiles(_store.Get(Servers) ?? [])
                .Where(entry => !favorites.Contains(ProfileKey(entry)))
                .Take(MaximumEntries)
                .ToArray();
        }
    }

    public IReadOnlyList<string> RecentDatabases =>
        Entries.Select(entry => ConnectionProfile.NormalizeDatabase(entry.Database))
            .Where(database => database.Length > 0)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();

    public void Reload() => Persist(_store.Reload);

    public bool Contains(string server) => Entries.Any(entry => MatchesServer(entry, server)) ||
        Favorites.Any(entry => MatchesServer(entry, server));

    public bool IsFavorite(ConnectionProfile profile) => Favorites.Any(entry => SameConnection(entry, profile));

    public void Record(ConnectionProfile profile) =>
        UpdateHistory((entries, favorites) => (Prepend(entries, profile),
            favorites.Any(entry => SameConnection(entry, profile)) ? Prepend(favorites, profile) : favorites));

    public void Pin(ConnectionProfile profile) =>
        UpdateHistory((entries, favorites) => (Prepend(entries, profile), Prepend(favorites, profile)));

    public void Unpin(ConnectionProfile profile) =>
        UpdateHistory((entries, favorites) =>
        {
            var existing = favorites.FirstOrDefault(entry => SameConnection(entry, profile));
            return existing is null ? (entries, favorites) :
                (Prepend(entries, existing), Without(favorites, profile));
        });

    public void Remove(ConnectionProfile profile) =>
        UpdateHistory((entries, favorites) => (Without(entries, profile), Without(favorites, profile)));

    public void ClearFavorites() =>
        UpdateHistory((entries, favorites) =>
        {
            var favoriteKeys = favorites.Select(ProfileKey).ToHashSet();
            return (entries.Where(entry => !favoriteKeys.Contains(ProfileKey(entry))).ToArray(), []);
        });

    public void ClearRecent() =>
        UpdateHistory((entries, favorites) =>
        {
            var favoriteKeys = favorites.Select(ProfileKey).ToHashSet();
            return (entries.Where(entry => favoriteKeys.Contains(ProfileKey(entry))).ToArray(), favorites);
        });

    /// <summary>Exports favorites and recent connections as formatted JSON without passwords (P2-017 §7.5).</summary>
    public string ExportJson()
    {
        var payload = new JsonObject
        {
            ["favorites"] = JsonSerializer.SerializeToNode(Favorites.Select(StripSecrets).ToArray()),
            ["servers"] = JsonSerializer.SerializeToNode(RecentConnections.Select(StripSecrets).ToArray())
        };
        return payload.ToJsonString(ExportFormat);
    }

    /// <summary>Imports favorites and recent connections from a JSON document without passwords (P2-017 §7.5).
    /// Merges valid entries into history up to <see cref="MaximumEntries"/> and returns the count imported.</summary>
    public int ImportJson(string json)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(json);
        var root = JsonNode.Parse(json, documentOptions: new() { AllowDuplicateProperties = false })
            ?? throw new JsonException("Connection history JSON is empty.");

        List<ConnectionProfile> importedFavorites = [];
        List<ConnectionProfile> importedRecent = [];

        if (root is JsonObject obj)
        {
            var recognized = false;
            if (obj.TryGetPropertyValue("favorites", out var favNode) && favNode is not null)
            {
                recognized = true;
                importedFavorites.AddRange((favNode.Deserialize<ConnectionProfile[]>() ?? [])
                    .Where(IsValid).Select(StripSecrets));
            }
            if (obj.TryGetPropertyValue("servers", out var srvNode) && srvNode is not null)
            {
                recognized = true;
                importedRecent.AddRange((srvNode.Deserialize<ConnectionProfile[]>() ?? [])
                    .Where(IsValid).Select(StripSecrets));
            }
            if (!recognized)
                throw new JsonException("Connection history JSON must contain a 'favorites' or 'servers' array.");
        }
        else if (root is JsonArray array)
        {
            importedRecent.AddRange((array.Deserialize<ConnectionProfile[]>() ?? [])
                .Where(IsValid).Select(StripSecrets));
        }
        else
        {
            throw new JsonException("Connection history JSON must be an object or array.");
        }

        var imported = DistinctProfiles(importedFavorites.Concat(importedRecent)).ToArray();
        UpdateHistory((entries, favorites) =>
            (DistinctProfiles(imported.Concat(entries).Concat(favorites)).Take(MaximumEntries).ToArray(),
                DistinctProfiles(importedFavorites.Concat(favorites)).Take(MaximumEntries).ToArray()));
        return imported.Length;
    }

    public static bool SameConnection(ConnectionProfile? first, ConnectionProfile second) =>
        first is not null && ProfileKey(first) == ProfileKey(second);

    private static (string Server, string Database, string Login, ConnectionAuthentication Authentication)
        ProfileKey(ConnectionProfile profile) =>
        (profile.Server.Trim().ToUpperInvariant(), ConnectionProfile.NormalizeDatabase(profile.Database),
            profile.Login?.Trim() ?? "", profile.Authentication);

    private static IEnumerable<ConnectionProfile> DistinctProfiles(IEnumerable<ConnectionProfile> profiles) =>
        profiles.Where(IsValid).DistinctBy(ProfileKey);

    private static ConnectionProfile[] Prepend(ConnectionProfile[] entries, ConnectionProfile profile) =>
        DistinctProfiles(new[] { profile }.Concat(entries)).Take(MaximumEntries).ToArray();

    private void UpdateHistory(
        Func<ConnectionProfile[], ConnectionProfile[], (ConnectionProfile[], ConnectionProfile[])> update) =>
        Persist(() => _store.Update(Servers, FavoriteServers, (entries, favorites) =>
            update(DistinctProfiles(entries ?? []).ToArray(), DistinctProfiles(favorites ?? []).ToArray())));

    internal static ConnectionProfile StripSecrets(ConnectionProfile profile)
    {
        if (string.IsNullOrWhiteSpace(profile.AdditionalParameters))
            return profile;
        try
        {
            var parsed = new DbConnectionStringBuilder { ConnectionString = profile.AdditionalParameters.ReplaceLineEndings(";") };
            var cleaned = new DbConnectionStringBuilder();
            var removed = false;
            foreach (string key in parsed.Keys)
            {
                if (string.Equals(key, "Password", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(key, "PWD", StringComparison.OrdinalIgnoreCase))
                {
                    removed = true;
                    continue;
                }
                cleaned[key] = parsed[key];
            }
            return removed ? profile with { AdditionalParameters = cleaned.ConnectionString } : profile;
        }
        catch (ArgumentException)
        {
            return profile;
        }
    }

    private static ConnectionProfile[] Without(ConnectionProfile[] entries, ConnectionProfile profile) =>
        entries.Where(entry => !SameConnection(entry, profile)).ToArray();

    private static bool IsValid(ConnectionProfile? entry) =>
        entry != null && !string.IsNullOrWhiteSpace(entry.Server) &&
        Enum.IsDefined(entry.Authentication) && Enum.IsDefined(entry.Encryption) &&
        Enum.IsDefined(entry.NetworkProtocol);

    private static bool MatchesServer(ConnectionProfile entry, string server) =>
        string.Equals(entry.Server.Trim(), server.Trim(), StringComparison.OrdinalIgnoreCase);

    private void Persist(Action operation)
    {
        try
        {
            operation();
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            report(Localizer.CoreText("ConnectionHistoryStorageError", error.Message));
        }
    }
}
