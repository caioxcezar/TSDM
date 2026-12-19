namespace Tsdm.Core;

/// <summary>Per-editor Query Options ▸ Results ▸ Multiserver state (QE-008 §5). Snapshotted from the
/// Tools ▸ Options ▸ Query Results ▸ Multiserver Results defaults when an editor opens and applied by
/// <see cref="MultiserverResultShaper"/> to queries run against a registered server group (P2-004 §7 rule 7).</summary>
public sealed record QueryMultiserverResultOptions
{
    public const bool DefaultInsertLoginNameColumn = false;
    public const bool DefaultInsertServerNameColumn = true;
    public const bool DefaultMergeResults = true;

    public bool InsertLoginNameColumn { get; init; } = DefaultInsertLoginNameColumn;
    public bool InsertServerNameColumn { get; init; } = DefaultInsertServerNameColumn;
    public bool MergeResults { get; init; } = DefaultMergeResults;

    public static QueryMultiserverResultOptions Default { get; } = new();

    public static QueryMultiserverResultOptions FromDefaults(SettingsStore? settings)
    {
        if (settings is null)
            return Default;

        return new QueryMultiserverResultOptions
        {
            InsertLoginNameColumn = settings.Get(SettingsStore.QueryResultsMultiserverAddLoginName),
            InsertServerNameColumn = settings.Get(SettingsStore.QueryResultsMultiserverAddServerName),
            MergeResults = settings.Get(SettingsStore.QueryResultsMultiserverMergeResults)
        };
    }

    public const string MiscCategoryId = "misc";
    public const string InsertLoginNameColumnId = nameof(InsertLoginNameColumn);
    public const string InsertServerNameColumnId = nameof(InsertServerNameColumn);
    public const string MergeResultsId = nameof(MergeResults);

    /// <summary>Property grid rows for the Query Options ▸ Results ▸ Multiserver page: one <c>Misc</c>
    /// category with the three Boolean properties (QE-008 §5). Each row resets to <paramref name="defaults"/>.</summary>
    public IReadOnlyList<PropertyGridEntry> BuildEntries(Func<string, string> localize, QueryMultiserverResultOptions defaults)
    {
        ArgumentNullException.ThrowIfNull(localize);
        ArgumentNullException.ThrowIfNull(defaults);
        var misc = new PropertyCategory(MiscCategoryId, localize("QueryOptionsMultiserverCategoryMisc"));

        PropertyGridEntry Entry(string id, string labelKey, string descriptionKey, bool value, bool defaultValue) =>
            new(id, localize(labelKey), misc, localize(descriptionKey), FormatBool(value),
                PropertyEditorKind.Boolean, FormatBool(defaultValue));

        return
        [
            Entry(InsertLoginNameColumnId, "QueryOptionsMultiserverInsertLoginNameColumn",
                "OptionsQueryMultiserverAddLoginNameDescription", InsertLoginNameColumn, defaults.InsertLoginNameColumn),
            Entry(InsertServerNameColumnId, "QueryOptionsMultiserverInsertServerNameColumn",
                "OptionsQueryMultiserverAddServerNameDescription", InsertServerNameColumn, defaults.InsertServerNameColumn),
            Entry(MergeResultsId, "QueryOptionsMultiserverMergeResults",
                "OptionsQueryMultiserverMergeResultsDescription", MergeResults, defaults.MergeResults)
        ];
    }

    /// <summary>Reads the page's property grid rows back; unknown or unparsable values keep this instance's value.</summary>
    public QueryMultiserverResultOptions FromEntries(IEnumerable<PropertyGridEntry> entries)
    {
        ArgumentNullException.ThrowIfNull(entries);
        var values = entries.ToDictionary(entry => entry.Id, entry => entry.Value, StringComparer.Ordinal);

        bool Read(string id, bool fallback) =>
            values.TryGetValue(id, out var raw) && bool.TryParse(raw, out var parsed) ? parsed : fallback;

        return this with
        {
            InsertLoginNameColumn = Read(InsertLoginNameColumnId, InsertLoginNameColumn),
            InsertServerNameColumn = Read(InsertServerNameColumnId, InsertServerNameColumn),
            MergeResults = Read(MergeResultsId, MergeResults)
        };
    }

    private static string FormatBool(bool value) => value ? "True" : "False";
}

/// <summary>One result set returned by a server, or one shaped set ready for display.</summary>
public sealed record MultiserverResultSet(IReadOnlyList<string> Columns, IReadOnlyList<IReadOnlyList<object?>> Rows);

/// <summary>The result sets one member server of a group returned for a batch, in order.</summary>
public sealed record MultiserverServerResults(
    string ServerName, string LoginName, IReadOnlyList<MultiserverResultSet> ResultSets);

/// <summary>Applies the Results ▸ Multiserver choices to the result sets returned by every member of a
/// registered server group (QE-008 §5, P2-004 §7 rule 7).</summary>
public static class MultiserverResultShaper
{
    /// <summary>Shapes per-server result sets for display.
    /// <list type="bullet">
    /// <item>InsertServerNameColumn adds a leading column holding the producing server's name.</item>
    /// <item>InsertLoginNameColumn adds a column (after the server name column) holding the login.</item>
    /// <item>MergeResults combines the n-th result set of every server into one set, rows in server order.
    /// Sets whose columns differ (name or count, case-insensitive) are not merged with each other;
    /// each distinct column layout becomes its own set in first-seen order (†).</item>
    /// <item>Without MergeResults each server's sets are returned separately, grouped by server.</item>
    /// </list></summary>
    public static IReadOnlyList<MultiserverResultSet> Shape(
        IEnumerable<MultiserverServerResults> servers,
        QueryMultiserverResultOptions options,
        string serverNameHeader,
        string loginNameHeader)
    {
        ArgumentNullException.ThrowIfNull(servers);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(serverNameHeader);
        ArgumentNullException.ThrowIfNull(loginNameHeader);

        var members = servers.ToArray();
        if (!options.MergeResults)
        {
            return members
                .SelectMany(server => server.ResultSets.Select(set => Decorate(set, server, options, serverNameHeader, loginNameHeader)))
                .ToArray();
        }

        var shaped = new List<MultiserverResultSet>();
        var setCount = members.Length == 0 ? 0 : members.Max(server => server.ResultSets.Count);
        for (var index = 0; index < setCount; index++)
        {
            var groups = new List<(IReadOnlyList<string> Columns, List<IReadOnlyList<object?>> Rows)>();
            foreach (var server in members)
            {
                if (index >= server.ResultSets.Count)
                    continue;

                var decorated = Decorate(server.ResultSets[index], server, options, serverNameHeader, loginNameHeader);
                var match = groups.FindIndex(group => SameColumns(group.Columns, decorated.Columns));
                if (match < 0)
                    groups.Add((decorated.Columns, [.. decorated.Rows]));
                else
                    groups[match].Rows.AddRange(decorated.Rows);
            }

            shaped.AddRange(groups.Select(group => new MultiserverResultSet(group.Columns, group.Rows)));
        }

        return shaped;
    }

    private static MultiserverResultSet Decorate(
        MultiserverResultSet set, MultiserverServerResults server, QueryMultiserverResultOptions options,
        string serverNameHeader, string loginNameHeader)
    {
        if (!options.InsertServerNameColumn && !options.InsertLoginNameColumn)
            return set;

        var leadingColumns = new List<string>(2);
        var leadingValues = new List<object?>(2);
        if (options.InsertServerNameColumn)
        {
            leadingColumns.Add(serverNameHeader);
            leadingValues.Add(server.ServerName);
        }

        if (options.InsertLoginNameColumn)
        {
            leadingColumns.Add(loginNameHeader);
            leadingValues.Add(server.LoginName);
        }

        var columns = leadingColumns.Concat(set.Columns).ToArray();
        var rows = set.Rows.Select(row => (IReadOnlyList<object?>)leadingValues.Concat(row).ToArray()).ToArray();
        return new MultiserverResultSet(columns, rows);
    }

    private static bool SameColumns(IReadOnlyList<string> left, IReadOnlyList<string> right) =>
        left.Count == right.Count &&
        left.Zip(right).All(pair => string.Equals(pair.First, pair.Second, StringComparison.OrdinalIgnoreCase));
}
