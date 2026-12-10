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

    public IReadOnlyList<ConnectionProfile> Entries
    {
        get
        {
            var servers = (_store.Get(Servers) ?? []).Where(IsValid).ToList();
            foreach (var favorite in Favorites)
            {
                if (!servers.Any(entry => Matches(entry, favorite.Server)))
                    servers.Add(favorite);
            }
            return servers.Take(MaximumEntries).ToArray();
        }
    }

    public IReadOnlyList<ConnectionProfile> Favorites =>
        (_store.Get(FavoriteServers) ?? []).Where(IsValid).Take(MaximumEntries).ToArray();

    public IReadOnlyList<ConnectionProfile> RecentConnections
    {
        get
        {
            var favorites = Favorites;
            return (_store.Get(Servers) ?? [])
                .Where(entry => IsValid(entry) && !favorites.Any(fav => Matches(fav, entry.Server)))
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

    public bool Contains(string server) => Entries.Any(entry => Matches(entry, server));

    public bool IsFavorite(string server) => Favorites.Any(entry => Matches(entry, server));

    public void Record(ConnectionProfile profile) =>
        Persist(() =>
        {
            _store.Update(Servers, entries => new[] { profile }
                .Concat(Without(entries, profile.Server)).Take(MaximumEntries).ToArray());
            if (IsFavorite(profile.Server))
            {
                _store.Update(FavoriteServers, favorites => new[] { profile }
                    .Concat(Without(favorites, profile.Server)).Take(MaximumEntries).ToArray());
            }
        });

    public void Pin(ConnectionProfile profile) =>
        Persist(() =>
        {
            _store.Update(FavoriteServers, favorites => new[] { profile }
                .Concat(Without(favorites, profile.Server)).Take(MaximumEntries).ToArray());
            _store.Update(Servers, entries => new[] { profile }
                .Concat(Without(entries, profile.Server)).Take(MaximumEntries).ToArray());
        });

    public void Unpin(string server) =>
        Persist(() =>
        {
            var existing = Favorites.FirstOrDefault(entry => Matches(entry, server));
            _store.Update(FavoriteServers, favorites => Without(favorites, server).ToArray());
            if (existing != null)
            {
                _store.Update(Servers, entries => new[] { existing }
                    .Concat(Without(entries, server)).Take(MaximumEntries).ToArray());
            }
        });

    public void Remove(string server) =>
        Persist(() =>
        {
            _store.Update(Servers, entries => Without(entries, server).ToArray());
            _store.Update(FavoriteServers, favorites => Without(favorites, server).ToArray());
        });

    public void ClearFavorites() =>
        Persist(() =>
        {
            var favoriteNames = Favorites.Select(entry => entry.Server).ToHashSet(StringComparer.OrdinalIgnoreCase);
            _store.Update(FavoriteServers, _ => []);
            if (favoriteNames.Count > 0)
            {
                _store.Update(Servers, entries => (entries ?? [])
                    .Where(entry => IsValid(entry) && !favoriteNames.Contains(entry.Server))
                    .ToArray());
            }
        });

    public void ClearRecent() =>
        Persist(() =>
        {
            var favoriteNames = Favorites.Select(entry => entry.Server).ToHashSet(StringComparer.OrdinalIgnoreCase);
            _store.Update(Servers, entries => (entries ?? [])
                .Where(entry => IsValid(entry) && favoriteNames.Contains(entry.Server))
                .ToArray());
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

        var mergedFavorites = DeduplicateByServer(importedFavorites.Concat(Favorites)).Take(MaximumEntries).ToArray();
        var mergedServers = DeduplicateByServer(importedFavorites.Concat(importedRecent).Concat(Entries))
            .Take(MaximumEntries).ToArray();

        Persist(() =>
        {
            _store.Update(FavoriteServers, _ => mergedFavorites);
            _store.Update(Servers, _ => mergedServers);
        });

        return DeduplicateByServer(importedFavorites.Concat(importedRecent)).Count();
    }

    private static IEnumerable<ConnectionProfile> DeduplicateByServer(IEnumerable<ConnectionProfile> profiles)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var profile in profiles)
        {
            if (IsValid(profile) && seen.Add(profile.Server))
                yield return profile;
        }
    }

    private static ConnectionProfile StripSecrets(ConnectionProfile profile)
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

    private static IEnumerable<ConnectionProfile> Without(ConnectionProfile[]? entries, string server) =>
        (entries ?? []).Where(entry => IsValid(entry) && !Matches(entry, server));

    private static bool IsValid(ConnectionProfile? entry) =>
        entry != null && !string.IsNullOrWhiteSpace(entry.Server) &&
        Enum.IsDefined(entry.Authentication) && Enum.IsDefined(entry.Encryption) &&
        Enum.IsDefined(entry.NetworkProtocol);

    private static bool Matches(ConnectionProfile entry, string server) =>
        string.Equals(entry.Server, server, StringComparison.OrdinalIgnoreCase);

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
