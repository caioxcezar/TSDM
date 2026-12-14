using System.Collections.ObjectModel;
using System.Globalization;

namespace Tsdm.Core;

/// <summary>Catalog object kinds loaded for IntelliSense (QE-004 §9).</summary>
public enum IntelliSenseObjectKind
{
    UserTable,
    View,
    StoredProcedure,
    ScalarFunction,
    InlineTableValuedFunction,
    TableValuedFunction,
    Synonym,
    SystemTable,
    ClrStoredProcedure,
    ClrScalarFunction,
    ClrTableValuedFunction,
    ExtendedStoredProcedure
}

public static class IntelliSenseObjectKinds
{
    /// <summary>Maps a SQL Server <c>sys.all_objects.type</c> code (trimmed) to its IntelliSense kind.</summary>
    public static bool TryParse(string? typeCode, out IntelliSenseObjectKind kind)
    {
        switch (typeCode?.Trim().ToUpperInvariant())
        {
            case "U":
                kind = IntelliSenseObjectKind.UserTable;
                return true;
            case "V":
                kind = IntelliSenseObjectKind.View;
                return true;
            case "P":
                kind = IntelliSenseObjectKind.StoredProcedure;
                return true;
            case "FN":
                kind = IntelliSenseObjectKind.ScalarFunction;
                return true;
            case "IF":
                kind = IntelliSenseObjectKind.InlineTableValuedFunction;
                return true;
            case "TF":
                kind = IntelliSenseObjectKind.TableValuedFunction;
                return true;
            case "SN":
                kind = IntelliSenseObjectKind.Synonym;
                return true;
            case "S":
                kind = IntelliSenseObjectKind.SystemTable;
                return true;
            case "PC":
                kind = IntelliSenseObjectKind.ClrStoredProcedure;
                return true;
            case "FS":
                kind = IntelliSenseObjectKind.ClrScalarFunction;
                return true;
            case "FT":
                kind = IntelliSenseObjectKind.ClrTableValuedFunction;
                return true;
            case "X":
                kind = IntelliSenseObjectKind.ExtendedStoredProcedure;
                return true;
            default:
                kind = default;
                return false;
        }
    }
}

public sealed record IntelliSenseSchema(int SchemaId, string Name);

public sealed record IntelliSenseType(int UserTypeId, int SchemaId, string SchemaName, string Name, bool IsTableType);

public sealed record IntelliSenseObject(
    int ObjectId,
    int SchemaId,
    string SchemaName,
    string Name,
    IntelliSenseObjectKind Kind,
    bool IsSystem = false,
    bool IsFromScript = false);

public sealed record IntelliSenseColumn(
    int ObjectId,
    int ColumnId,
    string Name,
    int UserTypeId,
    string TypeName,
    short MaxLength,
    byte Precision,
    byte Scale,
    bool IsNullable)
{
    public string FormatType() => IntelliSenseTypeFormatter.Format(TypeName, MaxLength, Precision, Scale);
}

public sealed record IntelliSenseParameter(
    int ObjectId,
    int ParameterId,
    string Name,
    int UserTypeId,
    string TypeName,
    short MaxLength,
    byte Precision,
    byte Scale,
    bool IsOutput)
{
    public string FormatType() => IntelliSenseTypeFormatter.Format(TypeName, MaxLength, Precision, Scale);
}

public static class IntelliSenseTypeFormatter
{
    /// <summary>Formats a SQL Server catalog type definition (for example <c>nvarchar(50)</c>,
    /// <c>varchar(max)</c>, <c>decimal(10, 2)</c>).</summary>
    public static string Format(string typeName, short maxLength, byte precision, byte scale)
    {
        if (string.IsNullOrWhiteSpace(typeName))
            return string.Empty;

        var trimmed = typeName.Trim();
        if (trimmed.Contains('(', StringComparison.Ordinal))
            return trimmed;

        return trimmed.ToLowerInvariant() switch
        {
            "nvarchar" or "nchar" => maxLength < 0
                ? $"{trimmed}(max)"
                : string.Create(CultureInfo.InvariantCulture, $"{trimmed}({maxLength / 2})"),
            "varchar" or "char" or "varbinary" or "binary" => maxLength < 0
                ? $"{trimmed}(max)"
                : string.Create(CultureInfo.InvariantCulture, $"{trimmed}({maxLength})"),
            "decimal" or "numeric" when precision > 0 =>
                string.Create(CultureInfo.InvariantCulture, $"{trimmed}({precision}, {scale})"),
            "datetime2" or "datetimeoffset" or "time" when scale <= 7 =>
                string.Create(CultureInfo.InvariantCulture, $"{trimmed}({scale})"),
            _ => trimmed
        };
    }
}

/// <summary>Shared system-object catalog loaded once per engine major version (QE-004 §9).</summary>
public sealed class IntelliSenseSystemMetadata
{
    public static IntelliSenseSystemMetadata Empty { get; } = new(
        null,
        [],
        new ReadOnlyDictionary<int, IReadOnlyList<IntelliSenseColumn>>(new Dictionary<int, IReadOnlyList<IntelliSenseColumn>>()),
        new ReadOnlyDictionary<int, IReadOnlyList<IntelliSenseParameter>>(new Dictionary<int, IReadOnlyList<IntelliSenseParameter>>()),
        []);

    public IntelliSenseSystemMetadata(
        int? engineMajorVersion,
        IReadOnlyList<IntelliSenseObject> objects,
        IReadOnlyDictionary<int, IReadOnlyList<IntelliSenseColumn>> columnsByObjectId,
        IReadOnlyDictionary<int, IReadOnlyList<IntelliSenseParameter>> parametersByObjectId,
        IReadOnlyList<IntelliSenseType> systemTypes)
    {
        EngineMajorVersion = engineMajorVersion;
        Objects = objects;
        ColumnsByObjectId = columnsByObjectId;
        ParametersByObjectId = parametersByObjectId;
        SystemTypes = systemTypes;
    }

    public int? EngineMajorVersion { get; }
    public IReadOnlyList<IntelliSenseObject> Objects { get; }
    public IReadOnlyDictionary<int, IReadOnlyList<IntelliSenseColumn>> ColumnsByObjectId { get; }
    public IReadOnlyDictionary<int, IReadOnlyList<IntelliSenseParameter>> ParametersByObjectId { get; }
    public IReadOnlyList<IntelliSenseType> SystemTypes { get; }
}

/// <summary>In-script objects extracted from unexecuted statements preceding the caret (QE-004 §7).</summary>
public sealed class IntelliSenseScriptOverlay
{
    public static IntelliSenseScriptOverlay Empty { get; } = new(
        [],
        new ReadOnlyDictionary<int, IReadOnlyList<IntelliSenseColumn>>(new Dictionary<int, IReadOnlyList<IntelliSenseColumn>>()),
        new ReadOnlyDictionary<int, IReadOnlyList<IntelliSenseParameter>>(new Dictionary<int, IReadOnlyList<IntelliSenseParameter>>()));

    public IntelliSenseScriptOverlay(
        IReadOnlyList<IntelliSenseObject> objects,
        IReadOnlyDictionary<int, IReadOnlyList<IntelliSenseColumn>> columnsByObjectId,
        IReadOnlyDictionary<int, IReadOnlyList<IntelliSenseParameter>> parametersByObjectId)
    {
        Objects = objects;
        ColumnsByObjectId = columnsByObjectId;
        ParametersByObjectId = parametersByObjectId;
    }

    public IReadOnlyList<IntelliSenseObject> Objects { get; }
    public IReadOnlyDictionary<int, IReadOnlyList<IntelliSenseColumn>> ColumnsByObjectId { get; }
    public IReadOnlyDictionary<int, IReadOnlyList<IntelliSenseParameter>> ParametersByObjectId { get; }
    public bool IsEmpty => Objects.Count == 0;
}

/// <summary>Immutable IntelliSense catalog snapshot for a single database.</summary>
public sealed class IntelliSenseDatabaseMetadata
{
    private readonly Dictionary<string, IReadOnlyList<IntelliSenseObject>> _objectsByName;
    private readonly Dictionary<string, IReadOnlyList<IntelliSenseObject>> _objectsBySchema;

    public IntelliSenseDatabaseMetadata(
        string databaseName,
        IReadOnlyList<IntelliSenseSchema> schemas,
        IReadOnlyList<IntelliSenseObject> objects,
        IReadOnlyDictionary<int, IReadOnlyList<IntelliSenseColumn>> columnsByObjectId,
        IReadOnlyDictionary<int, IReadOnlyList<IntelliSenseParameter>> parametersByObjectId,
        IReadOnlyList<IntelliSenseType> types,
        string? defaultSchemaName = null)
    {
        DatabaseName = databaseName;
        DefaultSchemaName = string.IsNullOrWhiteSpace(defaultSchemaName) ? null : defaultSchemaName;
        Schemas = schemas;
        Objects = objects;
        ColumnsByObjectId = columnsByObjectId;
        ParametersByObjectId = parametersByObjectId;
        Types = types;

        _objectsByName = new Dictionary<string, IReadOnlyList<IntelliSenseObject>>(StringComparer.OrdinalIgnoreCase);
        _objectsBySchema = new Dictionary<string, IReadOnlyList<IntelliSenseObject>>(StringComparer.OrdinalIgnoreCase);

        var byName = new Dictionary<string, List<IntelliSenseObject>>(StringComparer.OrdinalIgnoreCase);
        var bySchema = new Dictionary<string, List<IntelliSenseObject>>(StringComparer.OrdinalIgnoreCase);
        foreach (var item in objects)
        {
            if (!byName.TryGetValue(item.Name, out var nameList))
            {
                nameList = [];
                byName[item.Name] = nameList;
            }
            nameList.Add(item);

            if (!string.IsNullOrEmpty(item.SchemaName))
            {
                if (!bySchema.TryGetValue(item.SchemaName, out var schemaList))
                {
                    schemaList = [];
                    bySchema[item.SchemaName] = schemaList;
                }
                schemaList.Add(item);
            }
        }

        foreach (var pair in byName)
            _objectsByName[pair.Key] = pair.Value;
        foreach (var pair in bySchema)
            _objectsBySchema[pair.Key] = pair.Value;
    }

    public static IntelliSenseDatabaseMetadata Empty(string databaseName) => new(
        databaseName,
        [],
        [],
        new ReadOnlyDictionary<int, IReadOnlyList<IntelliSenseColumn>>(new Dictionary<int, IReadOnlyList<IntelliSenseColumn>>()),
        new ReadOnlyDictionary<int, IReadOnlyList<IntelliSenseParameter>>(new Dictionary<int, IReadOnlyList<IntelliSenseParameter>>()),
        []);

    public string DatabaseName { get; }

    /// <summary>The connected user's default schema in this database (<c>SCHEMA_NAME()</c>), or null when unknown.</summary>
    public string? DefaultSchemaName { get; }
    public IReadOnlyList<IntelliSenseSchema> Schemas { get; }
    public IReadOnlyList<IntelliSenseObject> Objects { get; }
    public IReadOnlyDictionary<int, IReadOnlyList<IntelliSenseColumn>> ColumnsByObjectId { get; }
    public IReadOnlyDictionary<int, IReadOnlyList<IntelliSenseParameter>> ParametersByObjectId { get; }
    public IReadOnlyList<IntelliSenseType> Types { get; }

    public IReadOnlyList<IntelliSenseObject> GetObjectsInSchema(string schemaName) =>
        !string.IsNullOrWhiteSpace(schemaName) && _objectsBySchema.TryGetValue(schemaName, out var list)
            ? list
            : [];

    public IReadOnlyList<IntelliSenseObject> FindObjects(string name, string? schemaName = null)
    {
        if (string.IsNullOrWhiteSpace(name) || !_objectsByName.TryGetValue(name, out var matches))
            return [];
        if (string.IsNullOrWhiteSpace(schemaName))
            return matches;

        List<IntelliSenseObject>? filtered = null;
        foreach (var item in matches)
        {
            if (string.Equals(item.SchemaName, schemaName, StringComparison.OrdinalIgnoreCase))
            {
                filtered ??= [];
                filtered.Add(item);
            }
        }
        return filtered ?? (IReadOnlyList<IntelliSenseObject>)[];
    }

    public IReadOnlyList<IntelliSenseColumn> GetColumns(int objectId) =>
        ColumnsByObjectId.TryGetValue(objectId, out var columns) ? columns : [];

    public IReadOnlyList<IntelliSenseColumn> GetColumns(string objectName, string? schemaName = null)
    {
        var target = ResolvePreferredObject(objectName, schemaName);
        return target != null ? GetColumns(target.ObjectId) : [];
    }

    public IReadOnlyList<IntelliSenseParameter> GetParameters(int objectId) =>
        ParametersByObjectId.TryGetValue(objectId, out var parameters) ? parameters : [];

    public IReadOnlyList<IntelliSenseParameter> GetParameters(string objectName, string? schemaName = null)
    {
        var target = ResolvePreferredObject(objectName, schemaName);
        return target != null ? GetParameters(target.ObjectId) : [];
    }

    /// <summary>Merges in-script object definitions into this database metadata snapshot.
    /// In-script definitions take precedence over catalog definitions with the same schema and name.</summary>
    public IntelliSenseDatabaseMetadata WithOverlay(IntelliSenseScriptOverlay overlay)
    {
        ArgumentNullException.ThrowIfNull(overlay);
        if (overlay.IsEmpty)
            return this;

        var overlayKeys = new HashSet<(string Schema, string Name)>(SchemaNameComparer.Instance);
        foreach (var obj in overlay.Objects)
            overlayKeys.Add((obj.SchemaName, obj.Name));

        List<IntelliSenseObject> mergedObjects = new(Objects.Count + overlay.Objects.Count);
        foreach (var existing in Objects)
        {
            if (!overlayKeys.Contains((existing.SchemaName, existing.Name)))
                mergedObjects.Add(existing);
        }
        mergedObjects.AddRange(overlay.Objects);

        Dictionary<int, IReadOnlyList<IntelliSenseColumn>> mergedColumns = new(ColumnsByObjectId);
        foreach (var pair in overlay.ColumnsByObjectId)
            mergedColumns[pair.Key] = pair.Value;

        Dictionary<int, IReadOnlyList<IntelliSenseParameter>> mergedParameters = new(ParametersByObjectId);
        foreach (var pair in overlay.ParametersByObjectId)
            mergedParameters[pair.Key] = pair.Value;

        return new IntelliSenseDatabaseMetadata(
            DatabaseName,
            Schemas,
            mergedObjects,
            new ReadOnlyDictionary<int, IReadOnlyList<IntelliSenseColumn>>(mergedColumns),
            new ReadOnlyDictionary<int, IReadOnlyList<IntelliSenseParameter>>(mergedParameters),
            Types,
            DefaultSchemaName);
    }

    /// <summary>The stored procedure <c>EXEC</c> runs for <paramref name="name"/>. A schema-qualified name matches
    /// only that schema; an unqualified one is looked up as SQL Server does in a batch: the <c>sys</c> schema, the
    /// caller's default schema, then <c>dbo</c>. When the default schema is unknown, a procedure in another schema is
    /// still offered, since it may be the default.</summary>
    public IntelliSenseObject? FindProcedure(string name, string? schemaName = null)
    {
        IntelliSenseObject? fallback = null;
        IntelliSenseObject? inDefault = null;
        IntelliSenseObject? inDbo = null;
        foreach (var candidate in FindObjects(name, schemaName))
        {
            if (candidate.Kind is not (IntelliSenseObjectKind.StoredProcedure or IntelliSenseObjectKind.ClrStoredProcedure
                or IntelliSenseObjectKind.ExtendedStoredProcedure))
                continue;
            if (!string.IsNullOrWhiteSpace(schemaName))
                return candidate;
            if (string.Equals(candidate.SchemaName, "sys", StringComparison.OrdinalIgnoreCase))
                return candidate;
            if (DefaultSchemaName != null && string.Equals(candidate.SchemaName, DefaultSchemaName, StringComparison.OrdinalIgnoreCase))
                inDefault ??= candidate;
            else if (string.Equals(candidate.SchemaName, "dbo", StringComparison.OrdinalIgnoreCase))
                inDbo ??= candidate;
            else if (DefaultSchemaName == null)
                fallback ??= candidate;
        }
        return inDefault ?? inDbo ?? fallback;
    }

    private IntelliSenseObject? ResolvePreferredObject(string objectName, string? schemaName)
    {
        var matches = FindObjects(objectName, schemaName);
        if (matches.Count == 0)
            return null;
        if (matches.Count == 1)
            return matches[0];

        // Prefer in-script definitions, then dbo schema, then user objects over system objects.
        IntelliSenseObject? best = null;
        int bestScore = int.MinValue;
        foreach (var candidate in matches)
        {
            int score = 0;
            if (candidate.IsFromScript)
                score += 100;
            if (string.IsNullOrWhiteSpace(schemaName) &&
                string.Equals(candidate.SchemaName, "dbo", StringComparison.OrdinalIgnoreCase))
                score += 20;
            if (!candidate.IsSystem)
                score += 10;
            if (score > bestScore)
            {
                bestScore = score;
                best = candidate;
            }
        }
        return best;
    }

    private sealed class SchemaNameComparer : IEqualityComparer<(string Schema, string Name)>
    {
        public static SchemaNameComparer Instance { get; } = new();

        public bool Equals((string Schema, string Name) x, (string Schema, string Name) y) =>
            string.Equals(x.Schema, y.Schema, StringComparison.OrdinalIgnoreCase) &&
            string.Equals(x.Name, y.Name, StringComparison.OrdinalIgnoreCase);

        public int GetHashCode((string Schema, string Name) obj) =>
            HashCode.Combine(
                StringComparer.OrdinalIgnoreCase.GetHashCode(obj.Schema),
                StringComparer.OrdinalIgnoreCase.GetHashCode(obj.Name));
    }
}

/// <summary>Immutable snapshot of an editor's IntelliSense metadata cache (apart from a memo of the last script
/// overlay, see <see cref="GetEffectiveDatabaseBefore"/>).</summary>
public sealed class IntelliSenseCatalogSnapshot
{
    public static IntelliSenseCatalogSnapshot Empty { get; } = new(
        [],
        null,
        new ReadOnlyDictionary<string, IntelliSenseDatabaseMetadata>(
            new Dictionary<string, IntelliSenseDatabaseMetadata>(StringComparer.OrdinalIgnoreCase)),
        isLoading: false,
        lastError: null,
        version: 0);

    public IntelliSenseCatalogSnapshot(
        IReadOnlyList<string> databases,
        string? currentDatabase,
        IReadOnlyDictionary<string, IntelliSenseDatabaseMetadata> loadedDatabases,
        bool isLoading,
        string? lastError,
        long version)
    {
        Databases = databases;
        CurrentDatabase = currentDatabase;
        LoadedDatabases = loadedDatabases;
        IsLoading = isLoading;
        LastError = lastError;
        Version = version;
    }

    public IReadOnlyList<string> Databases { get; }
    public string? CurrentDatabase { get; }
    public IReadOnlyDictionary<string, IntelliSenseDatabaseMetadata> LoadedDatabases { get; }
    public bool IsLoading { get; }
    public string? LastError { get; }
    public long Version { get; }

    public IntelliSenseDatabaseMetadata? TryGetDatabase(string? databaseName = null)
    {
        var key = string.IsNullOrWhiteSpace(databaseName) ? CurrentDatabase : databaseName;
        return !string.IsNullOrWhiteSpace(key) && LoadedDatabases.TryGetValue(key, out var metadata)
            ? metadata
            : null;
    }

    /// <summary>Returns cached metadata for <paramref name="databaseName"/> (or <see cref="CurrentDatabase"/>)
    /// overlaid with in-script objects declared before <paramref name="caretOffset"/> (QE-004 §7, #11).</summary>
    public IntelliSenseDatabaseMetadata GetEffectiveDatabase(
        string? scriptText,
        int caretOffset,
        string? databaseName = null,
        string batchSeparator = BatchSplitter.DefaultSeparator,
        int? engineMajorVersion = null)
    {
        var targetName = string.IsNullOrWhiteSpace(databaseName) ? CurrentDatabase ?? string.Empty : databaseName;
        var baseMetadata = TryGetDatabase(targetName) ?? IntelliSenseDatabaseMetadata.Empty(targetName);
        if (string.IsNullOrWhiteSpace(scriptText) || caretOffset <= 0)
            return baseMetadata;

        var overlay = IntelliSenseScriptScanner.Scan(scriptText, caretOffset, batchSeparator, engineMajorVersion);
        return baseMetadata.WithOverlay(overlay);
    }

    private EffectiveDatabaseMemo? _effectiveDatabaseMemo;
    private int _scriptScanCount;

    /// <summary>Number of script scans <see cref="GetEffectiveDatabaseBefore"/> performed (memo misses).</summary>
    internal int ScriptScanCount => Volatile.Read(ref _scriptScanCount);

    /// <summary>Like <see cref="GetEffectiveDatabase"/> for the script before <paramref name="offset"/>, remembering
    /// the last result: while the text before <paramref name="offset"/> is unchanged (caret movement or typing after
    /// it, as when Parameter Info follows the caret through a call), the script is not parsed again. The offset must
    /// be the start of a token, such as a called name, so that the line it is on is never a batch separator and the
    /// result depends only on the text before it.</summary>
    public IntelliSenseDatabaseMetadata GetEffectiveDatabaseBefore(
        string scriptText,
        int offset,
        string? databaseName = null,
        string batchSeparator = BatchSplitter.DefaultSeparator,
        int? engineMajorVersion = null)
    {
        offset = Math.Clamp(offset, 0, scriptText.Length);
        var memo = Volatile.Read(ref _effectiveDatabaseMemo);
        if (memo != null && memo.Prefix.Length == offset && memo.DatabaseName == databaseName &&
            memo.BatchSeparator == batchSeparator && memo.EngineMajorVersion == engineMajorVersion &&
            scriptText.AsSpan(0, offset).SequenceEqual(memo.Prefix))
            return memo.Metadata;

        Interlocked.Increment(ref _scriptScanCount);
        var metadata = GetEffectiveDatabase(scriptText, offset, databaseName, batchSeparator, engineMajorVersion);
        Volatile.Write(ref _effectiveDatabaseMemo,
            new EffectiveDatabaseMemo(scriptText[..offset], databaseName, batchSeparator, engineMajorVersion, metadata));
        return metadata;
    }

    private sealed record EffectiveDatabaseMemo(
        string Prefix,
        string? DatabaseName,
        string BatchSeparator,
        int? EngineMajorVersion,
        IntelliSenseDatabaseMetadata Metadata);
}
