using System.Collections.Frozen;
using System.Collections.Immutable;
using System.Text.Json;

namespace Tsdm.Core;

/// <summary>Versioned T-SQL keyword and built-in name tables loaded from embedded JSON files
/// (QE-002 §7 Tokenizer 2). An unknown or disconnected engine selects <see cref="Latest"/>.</summary>
public sealed class SqlVocabulary
{
    private static readonly JsonSerializerOptions Options = new() { PropertyNameCaseInsensitive = true };
    private static readonly ImmutableDictionary<int, SqlVocabulary> Versions = LoadAll();

    /// <summary>Supported engine major versions (14 = SQL Server 2017 through 17 = SQL Server 2025).</summary>
    public static IReadOnlyList<int> SupportedVersions { get; } = [.. Versions.Keys.Order()];

    /// <summary>Vocabulary for the newest supported SQL Server version.</summary>
    public static SqlVocabulary Latest { get; } = Versions[SupportedVersions[^1]];

    private readonly FrozenSet<string> _keywords;
    private readonly FrozenSet<string> _operators;
    private readonly FrozenSet<string> _dualFunctionOperators;
    private readonly FrozenSet<string> _systemFunctions;
    private readonly FrozenSet<string> _systemSchemas;
    private readonly FrozenSet<string> _systemObjects;
    private readonly FrozenSet<string> _storedProcedures;

    private SqlVocabulary(
        int engineMajorVersion,
        FrozenSet<string> keywords,
        FrozenSet<string> operators,
        FrozenSet<string> dualFunctionOperators,
        FrozenSet<string> systemFunctions,
        FrozenSet<string> systemSchemas,
        FrozenSet<string> systemObjects,
        FrozenSet<string> storedProcedures)
    {
        EngineMajorVersion = engineMajorVersion;
        _keywords = keywords;
        _operators = operators;
        _dualFunctionOperators = dualFunctionOperators;
        _systemFunctions = systemFunctions;
        _systemSchemas = systemSchemas;
        _systemObjects = systemObjects;
        _storedProcedures = storedProcedures;
    }

    public int EngineMajorVersion { get; }

    public IReadOnlySet<string> Keywords => _keywords;
    public IReadOnlySet<string> Operators => _operators;
    public IReadOnlySet<string> DualFunctionOperators => _dualFunctionOperators;
    public IReadOnlySet<string> SystemFunctions => _systemFunctions;
    public IReadOnlySet<string> SystemSchemas => _systemSchemas;
    public IReadOnlySet<string> SystemObjects => _systemObjects;
    public IReadOnlySet<string> StoredProcedures => _storedProcedures;

    /// <summary>Returns the vocabulary for <paramref name="majorVersion"/>, or <see cref="Latest"/>
    /// when disconnected or the engine version is not in the shipped tables.</summary>
    public static SqlVocabulary ForEngineVersion(int? majorVersion) =>
        majorVersion is { } version && Versions.TryGetValue(version, out var vocabulary) ? vocabulary : Latest;

    public bool IsKeyword(ReadOnlySpan<char> word) =>
        _keywords.GetAlternateLookup<ReadOnlySpan<char>>().Contains(word);

    public bool IsOperator(ReadOnlySpan<char> word) =>
        _operators.GetAlternateLookup<ReadOnlySpan<char>>().Contains(word);

    public bool IsDualFunctionOperator(ReadOnlySpan<char> word) =>
        _dualFunctionOperators.GetAlternateLookup<ReadOnlySpan<char>>().Contains(word);

    public bool IsSystemFunction(ReadOnlySpan<char> word) =>
        _systemFunctions.GetAlternateLookup<ReadOnlySpan<char>>().Contains(word);

    public bool IsSystemSchema(ReadOnlySpan<char> word) =>
        _systemSchemas.GetAlternateLookup<ReadOnlySpan<char>>().Contains(word);

    public bool IsSystemObject(ReadOnlySpan<char> word) =>
        _systemObjects.GetAlternateLookup<ReadOnlySpan<char>>().Contains(word);

    /// <summary>Matches built-in <c>sp_*</c> procedures from the engine table and any <c>xp_*</c>
    /// extended stored procedure (QE-002 §5).</summary>
    public bool IsStoredProcedure(ReadOnlySpan<char> word) =>
        (word.Length > 3 && word.StartsWith("xp_", StringComparison.OrdinalIgnoreCase)) ||
        _storedProcedures.GetAlternateLookup<ReadOnlySpan<char>>().Contains(word);

    private static ImmutableDictionary<int, SqlVocabulary> LoadAll()
    {
        var assembly = typeof(SqlVocabulary).Assembly;
        const string prefix = "Tsdm.Core.SqlVocabulary.tsql-";
        var raw = new Dictionary<int, VocabularyData>();
        foreach (var resource in assembly.GetManifestResourceNames())
        {
            if (!resource.StartsWith(prefix, StringComparison.Ordinal) ||
                !resource.EndsWith(".json", StringComparison.Ordinal))
                continue;
            using var stream = assembly.GetManifestResourceStream(resource)!;
            var data = JsonSerializer.Deserialize<VocabularyData>(stream, Options)
                ?? throw new InvalidDataException($"Empty SQL vocabulary resource '{resource}'.");
            raw.Add(data.Version, data);
        }

        var built = new Dictionary<int, SqlVocabulary>();
        foreach (var version in raw.Keys.Order())
            Build(version);
        return built.ToImmutableDictionary();

        SqlVocabulary Build(int version)
        {
            if (built.TryGetValue(version, out var existing))
                return existing;
            var data = raw[version];
            var parent = data.Extends is { } baseVersion ? Build(baseVersion) : null;
            var vocabulary = new SqlVocabulary(
                version,
                Merge(parent?._keywords, data.Keywords),
                Merge(parent?._operators, data.Operators),
                Merge(parent?._dualFunctionOperators, data.DualFunctionOperators),
                Merge(parent?._systemFunctions, data.SystemFunctions),
                Merge(parent?._systemSchemas, data.SystemSchemas),
                Merge(parent?._systemObjects, data.SystemObjects),
                Merge(parent?._storedProcedures, data.StoredProcedures));
            built[version] = vocabulary;
            return vocabulary;
        }

        static FrozenSet<string> Merge(FrozenSet<string>? parent, string[]? additions)
        {
            var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (parent != null)
                set.UnionWith(parent);
            if (additions != null)
                set.UnionWith(additions);
            return set.ToFrozenSet(StringComparer.OrdinalIgnoreCase);
        }
    }

    private sealed record VocabularyData(
        int Version,
        int? Extends,
        string[]? Keywords,
        string[]? Operators,
        string[]? DualFunctionOperators,
        string[]? SystemFunctions,
        string[]? SystemSchemas,
        string[]? SystemObjects,
        string[]? StoredProcedures);
}
