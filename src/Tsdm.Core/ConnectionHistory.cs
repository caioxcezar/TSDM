namespace Tsdm.Core;

public sealed class ConnectionHistory(AppPaths paths, Action<string> report)
{
    private const int MaximumEntries = 20;
    private static readonly Setting<ConnectionProfile[]> Servers = new("servers", []);
    private readonly SettingsStore _store = new(paths, report, "connections.json");

    public IReadOnlyList<ConnectionProfile> Entries =>
        (_store.Get(Servers) ?? []).Where(IsValid).Take(MaximumEntries).ToArray();

    public IReadOnlyList<string> RecentDatabases =>
        Entries.Select(entry => ConnectionProfile.NormalizeDatabase(entry.Database))
            .Where(database => database.Length > 0)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();

    public void Reload() => Persist(_store.Reload);

    public bool Contains(string server) => Entries.Any(entry => Matches(entry, server));

    public void Record(ConnectionProfile profile) =>
        Persist(() => _store.Update(Servers, entries => new[] { profile }
            .Concat(Without(entries, profile.Server)).Take(MaximumEntries).ToArray()));

    public void Remove(string server) =>
        Persist(() => _store.Update(Servers, entries => Without(entries, server).ToArray()));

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
