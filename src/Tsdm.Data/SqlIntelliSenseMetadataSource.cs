using System.Collections.ObjectModel;
using Microsoft.Data.SqlClient;
using Tsdm.Core;

namespace Tsdm.Data;

/// <summary>Loads IntelliSense catalog metadata on a dedicated background <see cref="SqlConnection"/>
/// so it never blocks or interleaves with user batches (QE-004 §7, §9).</summary>
public sealed class SqlIntelliSenseMetadataSource : IIntelliSenseMetadataSource
{
    private const string ObjectTypeFilter = "'U','V','P','FN','IF','TF','SN','S','PC','FS','FT','X'";

    internal const string DatabasesSql =
        "SELECT name FROM sys.databases WHERE HAS_DBACCESS(name) = 1 ORDER BY name;";

    internal const string SystemCatalogSql = $"""
        SELECT schema_id, name FROM sys.schemas WHERE schema_id IN (3, 4);
        SELECT user_type_id, schema_id, name, is_table_type FROM sys.types WHERE is_user_defined = 0;
        SELECT object_id, schema_id, name, type FROM sys.all_objects
        WHERE object_id < 0 AND type IN ({ObjectTypeFilter});
        SELECT object_id, column_id, name, user_type_id, max_length, precision, scale, is_nullable
        FROM sys.all_columns
        WHERE object_id < 0;
        SELECT object_id, parameter_id, name, user_type_id, max_length, precision, scale, is_output
        FROM sys.all_parameters
        WHERE object_id < 0;
        """;

    internal const string DatabaseCatalogSql = $"""
        SELECT schema_id, name FROM sys.schemas;
        SELECT user_type_id, schema_id, name, is_table_type FROM sys.types;
        SELECT object_id, schema_id, name, type FROM sys.all_objects
        WHERE object_id >= 0 AND type IN ({ObjectTypeFilter});
        SELECT object_id, column_id, name, user_type_id, max_length, precision, scale, is_nullable
        FROM sys.all_columns
        WHERE object_id >= 0;
        SELECT object_id, parameter_id, name, user_type_id, max_length, precision, scale, is_output
        FROM sys.all_parameters
        WHERE object_id >= 0;
        SELECT SCHEMA_NAME();
        """;

    private readonly Func<CancellationToken, Task<SqlConnection>> _openConnection;

    public SqlIntelliSenseMetadataSource(
        Func<CancellationToken, Task<SqlConnection>> openConnection,
        int? engineMajorVersion)
    {
        ArgumentNullException.ThrowIfNull(openConnection);
        _openConnection = openConnection;
        EngineMajorVersion = engineMajorVersion;
    }

    public int? EngineMajorVersion { get; }

    public async Task<IReadOnlyList<string>> LoadDatabasesAsync(CancellationToken cancellationToken = default)
    {
        await using var connection = await _openConnection(cancellationToken).ConfigureAwait(false);
        await using var command = connection.CreateCommand();
        command.CommandText = DatabasesSql;
        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);

        List<string> databases = [];
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            if (!reader.IsDBNull(0))
                databases.Add(reader.GetString(0));
        }
        return databases;
    }

    public async Task<IntelliSenseSystemMetadata> LoadSystemMetadataAsync(CancellationToken cancellationToken = default)
    {
        await using var connection = await _openConnection(cancellationToken).ConfigureAwait(false);
        await using var command = connection.CreateCommand();
        command.CommandText = SystemCatalogSql;
        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);

        var schemas = await ReadSchemasAsync(reader, cancellationToken).ConfigureAwait(false);
        var schemaNames = BuildSchemaMap(schemas);

        await reader.NextResultAsync(cancellationToken).ConfigureAwait(false);
        var types = await ReadTypesAsync(reader, schemaNames, cancellationToken).ConfigureAwait(false);
        var typeNames = BuildTypeMap(types);

        await reader.NextResultAsync(cancellationToken).ConfigureAwait(false);
        var objects = await ReadObjectsAsync(reader, schemaNames, isSystemDefault: true, cancellationToken)
            .ConfigureAwait(false);

        await reader.NextResultAsync(cancellationToken).ConfigureAwait(false);
        var columns = await ReadColumnsAsync(reader, typeNames, cancellationToken).ConfigureAwait(false);

        await reader.NextResultAsync(cancellationToken).ConfigureAwait(false);
        var parameters = await ReadParametersAsync(reader, typeNames, cancellationToken).ConfigureAwait(false);

        return new IntelliSenseSystemMetadata(
            EngineMajorVersion,
            objects,
            ToReadOnlyMap(columns),
            ToReadOnlyMap(parameters),
            types);
    }

    public async Task<IntelliSenseDatabaseMetadata> LoadDatabaseMetadataAsync(
        string database,
        IntelliSenseSystemMetadata systemMetadata,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(database);
        ArgumentNullException.ThrowIfNull(systemMetadata);

        await using var connection = await _openConnection(cancellationToken).ConfigureAwait(false);
        if (!string.Equals(connection.Database, database, StringComparison.OrdinalIgnoreCase))
            await connection.ChangeDatabaseAsync(database, cancellationToken).ConfigureAwait(false);

        await using var command = connection.CreateCommand();
        command.CommandText = DatabaseCatalogSql;
        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);

        var schemas = await ReadSchemasAsync(reader, cancellationToken).ConfigureAwait(false);
        var schemaNames = BuildSchemaMap(schemas);

        await reader.NextResultAsync(cancellationToken).ConfigureAwait(false);
        var types = await ReadTypesAsync(reader, schemaNames, cancellationToken).ConfigureAwait(false);
        var typeNames = BuildTypeMap(types, systemMetadata.SystemTypes);

        await reader.NextResultAsync(cancellationToken).ConfigureAwait(false);
        var dbObjects = await ReadObjectsAsync(reader, schemaNames, isSystemDefault: false, cancellationToken)
            .ConfigureAwait(false);

        await reader.NextResultAsync(cancellationToken).ConfigureAwait(false);
        var dbColumns = await ReadColumnsAsync(reader, typeNames, cancellationToken).ConfigureAwait(false);

        await reader.NextResultAsync(cancellationToken).ConfigureAwait(false);
        var dbParameters = await ReadParametersAsync(reader, typeNames, cancellationToken).ConfigureAwait(false);

        // The caller's default schema, which unqualified EXEC names resolve against after sys.
        string? defaultSchema = null;
        if (await reader.NextResultAsync(cancellationToken).ConfigureAwait(false) &&
            await reader.ReadAsync(cancellationToken).ConfigureAwait(false) && !reader.IsDBNull(0))
            defaultSchema = reader.GetString(0);

        List<IntelliSenseObject> allObjects = new(dbObjects.Count + systemMetadata.Objects.Count);
        allObjects.AddRange(dbObjects);
        allObjects.AddRange(systemMetadata.Objects);

        Dictionary<int, IReadOnlyList<IntelliSenseColumn>> allColumns = new(
            dbColumns.Count + systemMetadata.ColumnsByObjectId.Count);
        foreach (var pair in systemMetadata.ColumnsByObjectId)
            allColumns[pair.Key] = pair.Value;
        foreach (var pair in dbColumns)
            allColumns[pair.Key] = pair.Value;

        Dictionary<int, IReadOnlyList<IntelliSenseParameter>> allParameters = new(
            dbParameters.Count + systemMetadata.ParametersByObjectId.Count);
        foreach (var pair in systemMetadata.ParametersByObjectId)
            allParameters[pair.Key] = pair.Value;
        foreach (var pair in dbParameters)
            allParameters[pair.Key] = pair.Value;

        return new IntelliSenseDatabaseMetadata(
            database,
            schemas,
            allObjects,
            new ReadOnlyDictionary<int, IReadOnlyList<IntelliSenseColumn>>(allColumns),
            new ReadOnlyDictionary<int, IReadOnlyList<IntelliSenseParameter>>(allParameters),
            types,
            defaultSchema);
    }

    private static async Task<List<IntelliSenseSchema>> ReadSchemasAsync(
        SqlDataReader reader,
        CancellationToken cancellationToken)
    {
        List<IntelliSenseSchema> schemas = [];
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            var id = reader.GetInt32(0);
            var name = reader.IsDBNull(1) ? string.Empty : reader.GetString(1);
            schemas.Add(new IntelliSenseSchema(id, name));
        }
        return schemas;
    }

    private static async Task<List<IntelliSenseType>> ReadTypesAsync(
        SqlDataReader reader,
        Dictionary<int, string> schemaNames,
        CancellationToken cancellationToken)
    {
        List<IntelliSenseType> types = [];
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            var userTypeId = reader.GetInt32(0);
            var schemaId = reader.GetInt32(1);
            var name = reader.IsDBNull(2) ? string.Empty : reader.GetString(2);
            var isTableType = !reader.IsDBNull(3) && reader.GetBoolean(3);
            var schemaName = schemaNames.GetValueOrDefault(schemaId, string.Empty);
            types.Add(new IntelliSenseType(userTypeId, schemaId, schemaName, name, isTableType));
        }
        return types;
    }

    private static async Task<List<IntelliSenseObject>> ReadObjectsAsync(
        SqlDataReader reader,
        Dictionary<int, string> schemaNames,
        bool isSystemDefault,
        CancellationToken cancellationToken)
    {
        List<IntelliSenseObject> objects = [];
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            var objectId = reader.GetInt32(0);
            var schemaId = reader.GetInt32(1);
            var name = reader.IsDBNull(2) ? string.Empty : reader.GetString(2);
            var typeCode = reader.IsDBNull(3) ? null : reader.GetString(3);
            if (!IntelliSenseObjectKinds.TryParse(typeCode, out var kind))
                continue;

            var schemaName = schemaNames.GetValueOrDefault(schemaId, string.Empty);
            var isSystem = isSystemDefault || objectId < 0 || kind == IntelliSenseObjectKind.SystemTable;
            objects.Add(new IntelliSenseObject(objectId, schemaId, schemaName, name, kind, IsSystem: isSystem));
        }
        return objects;
    }

    private static async Task<Dictionary<int, List<IntelliSenseColumn>>> ReadColumnsAsync(
        SqlDataReader reader,
        Dictionary<int, string> typeNames,
        CancellationToken cancellationToken)
    {
        Dictionary<int, List<IntelliSenseColumn>> byObject = [];
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            var objectId = reader.GetInt32(0);
            var columnId = reader.GetInt32(1);
            var name = reader.IsDBNull(2) ? string.Empty : reader.GetString(2);
            var userTypeId = reader.GetInt32(3);
            var maxLength = reader.GetInt16(4);
            var precision = reader.GetByte(5);
            var scale = reader.GetByte(6);
            var isNullable = !reader.IsDBNull(7) && reader.GetBoolean(7);
            var typeName = typeNames.GetValueOrDefault(userTypeId, string.Empty);

            if (!byObject.TryGetValue(objectId, out var list))
            {
                list = [];
                byObject[objectId] = list;
            }
            list.Add(new IntelliSenseColumn(objectId, columnId, name, userTypeId, typeName, maxLength, precision, scale, isNullable));
        }
        return byObject;
    }

    private static async Task<Dictionary<int, List<IntelliSenseParameter>>> ReadParametersAsync(
        SqlDataReader reader,
        Dictionary<int, string> typeNames,
        CancellationToken cancellationToken)
    {
        Dictionary<int, List<IntelliSenseParameter>> byObject = [];
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            var objectId = reader.GetInt32(0);
            var parameterId = reader.GetInt32(1);
            var name = reader.IsDBNull(2) ? string.Empty : reader.GetString(2);
            var userTypeId = reader.GetInt32(3);
            var maxLength = reader.GetInt16(4);
            var precision = reader.GetByte(5);
            var scale = reader.GetByte(6);
            var isOutput = !reader.IsDBNull(7) && reader.GetBoolean(7);
            var typeName = typeNames.GetValueOrDefault(userTypeId, string.Empty);

            if (!byObject.TryGetValue(objectId, out var list))
            {
                list = [];
                byObject[objectId] = list;
            }
            list.Add(new IntelliSenseParameter(objectId, parameterId, name, userTypeId, typeName, maxLength, precision, scale, isOutput));
        }
        return byObject;
    }

    private static Dictionary<int, string> BuildSchemaMap(IReadOnlyList<IntelliSenseSchema> schemas)
    {
        Dictionary<int, string> map = new(schemas.Count);
        foreach (var schema in schemas)
            map[schema.SchemaId] = schema.Name;
        return map;
    }

    private static Dictionary<int, string> BuildTypeMap(
        IReadOnlyList<IntelliSenseType> types,
        IReadOnlyList<IntelliSenseType>? fallbackTypes = null)
    {
        Dictionary<int, string> map = [];
        if (fallbackTypes != null)
        {
            foreach (var type in fallbackTypes)
                map[type.UserTypeId] = type.Name;
        }
        foreach (var type in types)
            map[type.UserTypeId] = type.Name;
        return map;
    }

    private static ReadOnlyDictionary<int, IReadOnlyList<T>> ToReadOnlyMap<T>(Dictionary<int, List<T>> source)
    {
        Dictionary<int, IReadOnlyList<T>> result = new(source.Count);
        foreach (var pair in source)
            result[pair.Key] = pair.Value;
        return new ReadOnlyDictionary<int, IReadOnlyList<T>>(result);
    }
}
