using Microsoft.SqlServer.TransactSql.ScriptDom;

namespace Tsdm.Core;

/// <summary>Serializable representation of a single key binding in <see cref="SettingsStore"/>.</summary>
public sealed record KeyBindingRecord(string Command, string Chord, string Scope);

/// <summary>Persisted delta against <see cref="DefaultKeyBindings.Entries"/> (DLG-010 §5, §7).</summary>
public sealed record KeyBindingOverrides(
    KeyBindingRecord[] Added,
    KeyBindingRecord[] Removed);

/// <summary>Scope choice displayed in the Keyboard page's "Use new shortcut in" combo box.</summary>
public sealed record KeyboardScopeChoice(string ScopeId, string LabelKey);

/// <summary>A single row in the Query Shortcuts grid (DLG-010 §5, SH-007 §7 rule 4).</summary>
public sealed record QueryShortcutSlot(
    string Shortcut,
    string CommandName,
    string DefaultProcedure,
    bool IsFixed);

/// <summary>Persistence, diffing, command-list filtering and reset helpers for Environment ▸ Keyboard
/// (DLG-010 §5, SH-007 §7).</summary>
public static class KeyboardOptions
{
    public static IReadOnlyList<KeyboardScopeChoice> ScopeChoices { get; } =
    [
        new(KeyBindingScopes.Global, "KeyboardScopeGlobal"),
        new(KeyBindingScopes.QueryEditor, "KeyboardScopeQueryEditor"),
        new(KeyBindingScopes.TextEditor, "KeyboardScopeTextEditor"),
        new(KeyBindingScopes.ResultsGrid, "KeyboardScopeResultsGrid"),
        new(KeyBindingScopes.ObjectExplorer, "KeyboardScopeObjectExplorer"),
        new(KeyBindingScopes.ObjectExplorerDetails, "KeyboardScopeObjectExplorerDetails"),
        new(KeyBindingScopes.Document, "KeyboardScopeDocument"),
        new(KeyBindingScopes.Report, "KeyboardScopeReport")
    ];

    public static string GetScopeLabelKey(string scopeId) =>
        ScopeChoices.FirstOrDefault(choice => string.Equals(choice.ScopeId, scopeId, StringComparison.Ordinal))?.LabelKey
        ?? "KeyboardScopeGlobal";

    /// <summary>Returns all distinct command IDs sorted A–Z (DLG-010 §5).</summary>
    public static IReadOnlyList<string> GetAllCommandIds(CommandRegistry? registry = null, KeyBindingMap? map = null)
    {
        var names = new HashSet<string>(DefaultKeyBindings.Commands, StringComparer.Ordinal);
        if (registry != null)
            names.UnionWith(registry.GetKnownCommandNames());
        if (map != null)
        {
            foreach (var entry in map.Entries)
                names.Add(entry.Command);
        }
        foreach (var slot in QueryShortcutCatalog.Slots)
            names.Add(slot.CommandName);
        return [.. names.OrderBy(name => name, StringComparer.OrdinalIgnoreCase)];
    }

    public static IReadOnlyList<string> FilterCommands(IEnumerable<string> commands, string? filter)
    {
        var term = filter?.Trim() ?? string.Empty;
        if (term.Length == 0)
            return commands as IReadOnlyList<string> ?? [.. commands];
        return [.. commands.Where(command => command.Contains(term, StringComparison.OrdinalIgnoreCase))];
    }

    /// <summary>Computes the minimal diff between <paramref name="map"/> and <see cref="DefaultKeyBindings.Entries"/>.
    /// Returns null when the map matches defaults.</summary>
    public static KeyBindingOverrides? ComputeOverrides(KeyBindingMap map)
    {
        ArgumentNullException.ThrowIfNull(map);
        var defaultSet = DefaultKeyBindings.Entries.Select(ToRecord).ToHashSet();
        var currentList = map.Entries.Select(ToRecord).ToList();
        var currentSet = currentList.ToHashSet();

        var added = currentList.Where(record => !defaultSet.Contains(record)).Distinct().ToArray();
        var removed = DefaultKeyBindings.Entries
            .Select(ToRecord)
            .Where(record => !currentSet.Contains(record))
            .Distinct()
            .ToArray();

        return added.Length == 0 && removed.Length == 0
            ? null
            : new KeyBindingOverrides(added, removed);
    }

    /// <summary>Applies persisted overrides from <paramref name="settings"/> onto <paramref name="map"/>.</summary>
    public static void ApplyFromSettings(KeyBindingMap map, SettingsStore? settings)
    {
        ArgumentNullException.ThrowIfNull(map);
        var entries = new List<KeyBindingEntry>(DefaultKeyBindings.Entries);
        var overrides = settings?.Get(SettingsStore.KeyboardBindings);
        if (overrides != null)
        {
            if (overrides.Removed is { Length: > 0 })
            {
                foreach (var record in overrides.Removed)
                {
                    if (!TryParseEntry(record, out var target) || !KeyBindingMap.IsRebindable(target.Command))
                        continue;
                    entries.RemoveAll(entry =>
                        string.Equals(entry.Command, target.Command, StringComparison.Ordinal) &&
                        entry.Chord == target.Chord &&
                        string.Equals(entry.Scope, target.Scope, StringComparison.Ordinal));
                }
            }

            if (overrides.Added is { Length: > 0 })
            {
                // Insert in reverse order at index 0 so the first added binding stays primary for display.
                for (var i = overrides.Added.Length - 1; i >= 0; i--)
                {
                    if (!TryParseEntry(overrides.Added[i], out var target) || !KeyBindingMap.IsRebindable(target.Command))
                        continue;
                    entries.RemoveAll(entry =>
                        string.Equals(entry.Command, target.Command, StringComparison.Ordinal) &&
                        entry.Chord == target.Chord &&
                        string.Equals(entry.Scope, target.Scope, StringComparison.Ordinal));
                    entries.Insert(0, target);
                }
            }
        }

        map.Reset(entries);
    }

    public static void SaveToSettings(KeyBindingMap map, SettingsStore settings)
    {
        ArgumentNullException.ThrowIfNull(map);
        ArgumentNullException.ThrowIfNull(settings);
        settings.Set(SettingsStore.KeyboardBindings, ComputeOverrides(map));
    }

    public static void ResetKeyBindings(KeyBindingMap map, SettingsStore settings)
    {
        ArgumentNullException.ThrowIfNull(map);
        ArgumentNullException.ThrowIfNull(settings);
        map.ResetToDefaults();
        settings.Set(SettingsStore.KeyboardBindings, null);
    }

    public static bool HasAnyModification(SettingsStore settings)
    {
        if (settings.Get(SettingsStore.KeyboardBindings) != null)
            return true;
        if (settings.Get(SettingsStore.ExecuteQueryShortcutsWithoutAdditionalOptions))
            return true;
        var shortcuts = settings.Get(SettingsStore.QueryShortcuts);
        return shortcuts.Values.Any(value => !string.IsNullOrWhiteSpace(value));
    }

    private static KeyBindingRecord ToRecord(KeyBindingEntry entry) =>
        new(entry.Command, entry.Chord.Format(), entry.Scope);

    private static bool TryParseEntry(KeyBindingRecord record, out KeyBindingEntry entry)
    {
        entry = default!;
        if (string.IsNullOrWhiteSpace(record.Command) ||
            string.IsNullOrWhiteSpace(record.Chord) ||
            string.IsNullOrWhiteSpace(record.Scope))
            return false;

        try
        {
            var chord = KeyChord.Parse(record.Chord);
            entry = new KeyBindingEntry(record.Command.Trim(), chord, record.Scope.Trim());
            return true;
        }
        catch (FormatException)
        {
            return false;
        }
    }
}

/// <summary>Default table, persistence and SQL batch formatting for Environment ▸ Keyboard ▸
/// Query Shortcuts (DLG-010 §5, SH-007 §7 rule 4, §9).</summary>
public static class QueryShortcutCatalog
{
    public static IReadOnlyList<QueryShortcutSlot> Slots { get; } =
    [
        new("Alt+F1", "QueryShortcutSpHelp", "sp_help", IsFixed: true),
        new("Ctrl+F1", "QueryShortcutCtrlF1", string.Empty, IsFixed: false),
        new("Ctrl+1", "QueryShortcut1", "sp_who", IsFixed: true),
        new("Ctrl+2", "QueryShortcut2", "sp_lock", IsFixed: true),
        new("Ctrl+3", "QueryShortcut3", string.Empty, IsFixed: false),
        new("Ctrl+4", "QueryShortcut4", string.Empty, IsFixed: false),
        new("Ctrl+5", "QueryShortcut5", string.Empty, IsFixed: false),
        new("Ctrl+6", "QueryShortcut6", string.Empty, IsFixed: false),
        new("Ctrl+7", "QueryShortcut7", string.Empty, IsFixed: false),
        new("Ctrl+8", "QueryShortcut8", string.Empty, IsFixed: false),
        new("Ctrl+9", "QueryShortcut9", string.Empty, IsFixed: false),
        new("Ctrl+0", "QueryShortcut0", string.Empty, IsFixed: false)
    ];

    /// <summary>Returns whether <paramref name="command"/> is one of the query shortcut slot commands.</summary>
    public static bool IsShortcutCommand(string? command) =>
        command != null && Slots.Any(slot => string.Equals(slot.CommandName, command, StringComparison.Ordinal));

    public static string GetProcedure(SettingsStore? settings, QueryShortcutSlot slot)
    {
        ArgumentNullException.ThrowIfNull(slot);
        if (slot.IsFixed)
            return slot.DefaultProcedure;

        var configured = settings?.Get(SettingsStore.QueryShortcuts);
        if (configured != null && configured.TryGetValue(slot.Shortcut, out var value) && !string.IsNullOrWhiteSpace(value))
            return value.Trim();

        return slot.DefaultProcedure;
    }

    public static bool SetProcedure(SettingsStore settings, string shortcut, string? procedure)
    {
        ArgumentNullException.ThrowIfNull(settings);
        var slot = Slots.FirstOrDefault(candidate =>
            string.Equals(candidate.Shortcut, shortcut, StringComparison.OrdinalIgnoreCase));
        if (slot == null || slot.IsFixed)
            return false;

        var current = new Dictionary<string, string>(
            settings.Get(SettingsStore.QueryShortcuts),
            StringComparer.OrdinalIgnoreCase);

        var trimmed = procedure?.Trim() ?? string.Empty;
        if (trimmed.Length == 0)
            current.Remove(slot.Shortcut);
        else
            current[slot.Shortcut] = trimmed;

        settings.Set(SettingsStore.QueryShortcuts, current);
        return true;
    }

    /// <summary>Captures a per-editor snapshot of effective query shortcuts keyed by command name
    /// so changes in Options take effect only in newly opened editors (DLG-010 §5, SH-007 §7 rule 4).</summary>
    public static IReadOnlyDictionary<string, string> Snapshot(SettingsStore? settings)
    {
        var result = new Dictionary<string, string>(Slots.Count, StringComparer.Ordinal);
        foreach (var slot in Slots)
            result[slot.CommandName] = GetProcedure(settings, slot);
        return result;
    }

    /// <summary>Builds the single-batch SQL sent by a query shortcut (SH-007 §9):
    /// <c>&lt;configured text&gt; &lt;selected text&gt;</c> when text is selected, or
    /// <c>&lt;configured text&gt;</c> otherwise. When the raw concatenation is not valid T-SQL for a
    /// stored procedure call (for example <c>sp_help dbo.Orders</c>, where SQL Server rejects the
    /// unquoted dot) or would strip delimiters around a dotted identifier (such as <c>sp_help [a.b]</c>),
    /// the trimmed selection is wrapped as a Unicode string literal (<c>N'...'</c>).</summary>
    public static string BuildBatch(string configuredText, string? selectedText)
    {
        var command = configuredText?.Trim() ?? string.Empty;
        if (command.Length == 0)
            return string.Empty;

        var trimmedSelection = selectedText?.Trim();
        if (string.IsNullOrEmpty(trimmedSelection))
            return command;

        var raw = $"{command} {trimmedSelection}";
        var selectionStartOffset = command.Length + 1;
        var parser = new TSql170Parser(initialQuotedIdentifiers: true);
        if (TryParseSingleBatch(parser, raw, out var rawScript) &&
            !HasDottedDelimitedIdentifierArgument(rawScript, selectionStartOffset, raw.Length))
            return raw;

        var quoted = $"{command} N'{trimmedSelection.Replace("'", "''", StringComparison.Ordinal)}'";
        if (TryParseSingleBatch(parser, quoted, out var quotedScript) && EndsWithProcedureCall(quotedScript))
            return quoted;

        return raw;
    }

    private static bool TryParseSingleBatch(TSqlParser parser, string sql, out TSqlScript script)
    {
        using var reader = new StringReader(sql);
        var fragment = parser.Parse(reader, out var errors);
        if (errors.Count == 0 && fragment is TSqlScript parsed && parsed.Batches.Count == 1)
        {
            script = parsed;
            return true;
        }

        script = null!;
        return false;
    }

    private static bool EndsWithProcedureCall(TSqlScript script) =>
        script.Batches[0].Statements is
        [
            ..,
            ExecuteStatement
        {
            ExecuteSpecification.ExecutableEntity: ExecutableProcedureReference
        }
        ];

    private static bool HasDottedDelimitedIdentifierArgument(TSqlScript script, int selectionStartOffset, int totalLength)
    {
        if (script.Batches[0].Statements is not
            [
                ..,
                ExecuteStatement
            {
                ExecuteSpecification.ExecutableEntity: ExecutableProcedureReference
                {
                    Parameters: [.., var parameter]
                }
            }
            ])
            return false;

        return parameter.Variable == null &&
               parameter.StartOffset == selectionStartOffset &&
               parameter.StartOffset + parameter.FragmentLength == totalLength &&
               parameter.ParameterValue is IdentifierLiteral
               {
                   QuoteType: QuoteType.SquareBracket or QuoteType.DoubleQuote,
                   Value: var value
               } &&
               value.Contains('.', StringComparison.Ordinal);
    }
}
