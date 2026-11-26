using System.Data;
using System.Globalization;
using Microsoft.Data.SqlClient;
using Tsdm.Core;

namespace Tsdm.Data;

/// <summary>Dedicated SqlClient session for the Delete Object and Object Dependencies dialogs
/// (DLG-011 §7, §9; OE-004 §6.12, §9).</summary>
public sealed class SqlDeleteObjectSession(SqlConnection connection) : IDeleteObjectSession
{
    private const int MaxDependencyDepth = 8;

    internal const string DependentsSql = """
        SELECT DISTINCT
               COALESCE(r.referencing_schema_name, OBJECT_SCHEMA_NAME(r.referencing_id)) AS schema_name,
               r.referencing_entity_name AS object_name,
               o.type AS object_type,
               o.type_desc AS type_desc,
               CAST(MAX(CASE WHEN d.is_schema_bound_reference = 1 THEN 1 ELSE 0 END) AS bit) AS is_schema_bound
        FROM sys.dm_sql_referencing_entities(@entityName, @entityClass) AS r
        LEFT JOIN sys.objects AS o ON o.object_id = r.referencing_id
        LEFT JOIN sys.sql_expression_dependencies AS d
               ON d.referencing_id = r.referencing_id
              AND d.referenced_id = OBJECT_ID(@entityName)
        GROUP BY COALESCE(r.referencing_schema_name, OBJECT_SCHEMA_NAME(r.referencing_id)),
                 r.referencing_entity_name,
                 o.type,
                 o.type_desc
        UNION
        SELECT s.name AS schema_name,
               t.name AS object_name,
               t.type AS object_type,
               t.type_desc AS type_desc,
               CAST(1 AS bit) AS is_schema_bound
        FROM sys.foreign_keys AS fk
        INNER JOIN sys.objects AS t ON t.object_id = fk.parent_object_id
        INNER JOIN sys.schemas AS s ON s.schema_id = t.schema_id
        WHERE @entityClass = N'OBJECT'
          AND fk.referenced_object_id = OBJECT_ID(@entityName)
          AND fk.parent_object_id <> OBJECT_ID(@entityName)
        ORDER BY schema_name, object_name;
        """;

    internal const string DependenciesSql = """
        SELECT DISTINCT
               COALESCE(s.name, d.referenced_schema_name) AS schema_name,
               COALESCE(o.name, d.referenced_entity_name) AS object_name,
               o.type AS object_type,
               o.type_desc AS type_desc,
               CAST(MAX(CASE WHEN d.is_schema_bound_reference = 1 THEN 1 ELSE 0 END) AS bit) AS is_schema_bound,
               CAST(CASE WHEN d.referenced_id IS NULL THEN 1 ELSE 0 END AS bit) AS is_unresolved
        FROM sys.sql_expression_dependencies AS d
        LEFT JOIN sys.objects AS o ON o.object_id = d.referenced_id
        LEFT JOIN sys.schemas AS s ON s.schema_id = o.schema_id
        WHERE d.referencing_id = OBJECT_ID(@entityName)
          AND d.referenced_entity_name IS NOT NULL
          AND (d.referenced_id IS NULL OR d.referenced_id <> OBJECT_ID(@entityName))
        GROUP BY COALESCE(s.name, d.referenced_schema_name),
                 COALESCE(o.name, d.referenced_entity_name),
                 o.type,
                 o.type_desc,
                 CASE WHEN d.referenced_id IS NULL THEN 1 ELSE 0 END
        UNION
        SELECT s.name AS schema_name,
               t.name AS object_name,
               t.type AS object_type,
               t.type_desc AS type_desc,
               CAST(1 AS bit) AS is_schema_bound,
               CAST(0 AS bit) AS is_unresolved
        FROM sys.foreign_keys AS fk
        INNER JOIN sys.objects AS t ON t.object_id = fk.referenced_object_id
        INNER JOIN sys.schemas AS s ON s.schema_id = t.schema_id
        WHERE fk.parent_object_id = OBJECT_ID(@entityName)
          AND fk.referenced_object_id <> OBJECT_ID(@entityName)
        ORDER BY schema_name, object_name;
        """;

    private readonly SqlConnection _connection = connection ?? throw new ArgumentNullException(nameof(connection));

    public async Task DropObjectAsync(
        DeleteObjectTarget target,
        DeleteObjectOptions options,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(target);
        ArgumentNullException.ThrowIfNull(options);

        var executionDatabase = DeleteObjectSql.ResolveExecutionDatabase(target);
        if (!string.IsNullOrWhiteSpace(executionDatabase) &&
            !string.Equals(_connection.Database, executionDatabase, StringComparison.OrdinalIgnoreCase))
        {
            await _connection.ChangeDatabaseAsync(executionDatabase, cancellationToken).ConfigureAwait(false);
        }

        foreach (var statement in DeleteObjectSql.BuildDropStatements(target, options))
        {
            cancellationToken.ThrowIfCancellationRequested();
            await using var command = _connection.CreateCommand();
            command.CommandText = statement;
            await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        }
    }

    public async Task<ObjectDependencyItem> LoadDependenciesAsync(
        DeleteObjectTarget target,
        ObjectDependencyDirection direction,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(target);

        if (!string.IsNullOrWhiteSpace(target.DatabaseName) &&
            !string.Equals(_connection.Database, target.DatabaseName, StringComparison.OrdinalIgnoreCase))
        {
            await _connection.ChangeDatabaseAsync(target.DatabaseName, cancellationToken).ConfigureAwait(false);
        }

        var rootKey = BuildVisitedKey(target.SchemaName, target.Name);
        var visited = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { rootKey };
        var entityClass = target.Kind == DeleteObjectKind.UserDefinedType ? "TYPE" : "OBJECT";

        var children = await LoadChildrenRecursiveAsync(
            target.QualifiedIdentifier,
            entityClass,
            direction,
            depth: 0,
            visited,
            cancellationToken).ConfigureAwait(false);

        return new ObjectDependencyItem(
            SchemaName: target.SchemaName,
            Name: target.Name,
            TypeDescription: target.DefaultObjectTypeLabel,
            DependencyType: string.Empty,
            NodeKind: MapDeleteKindToNodeKind(target.Kind),
            IsUnresolved: false,
            Children: children);
    }

    public ValueTask DisposeAsync() => _connection.DisposeAsync();

    private async Task<IReadOnlyList<ObjectDependencyItem>> LoadChildrenRecursiveAsync(
        string entityName,
        string entityClass,
        ObjectDependencyDirection direction,
        int depth,
        HashSet<string> visited,
        CancellationToken cancellationToken)
    {
        if (depth >= MaxDependencyDepth)
            return [];

        var rows = new List<(string? Schema, string Name, string? ObjectType, string? TypeDesc, bool IsSchemaBound, bool IsUnresolved)>();

        await using (var command = _connection.CreateCommand())
        {
            command.CommandText = direction == ObjectDependencyDirection.Dependents
                ? DependentsSql
                : DependenciesSql;
            command.Parameters.Add(new SqlParameter("@entityName", SqlDbType.NVarChar, 520) { Value = entityName });
            if (direction == ObjectDependencyDirection.Dependents)
                command.Parameters.Add(new SqlParameter("@entityClass", SqlDbType.NVarChar, 60) { Value = entityClass });

            await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
            while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
            {
                var schema = reader.IsDBNull(0) ? null : reader.GetString(0);
                var name = reader.IsDBNull(1) ? string.Empty : reader.GetString(1);
                if (string.IsNullOrWhiteSpace(name))
                    continue;
                var objectType = reader.IsDBNull(2) ? null : reader.GetString(2).Trim();
                var typeDesc = reader.IsDBNull(3) ? null : reader.GetString(3);
                var isSchemaBound = !reader.IsDBNull(4) && Convert.ToBoolean(reader.GetValue(4), CultureInfo.InvariantCulture);
                var isUnresolved = direction == ObjectDependencyDirection.Dependencies &&
                    !reader.IsDBNull(5) && Convert.ToBoolean(reader.GetValue(5), CultureInfo.InvariantCulture);

                rows.Add((schema, name, objectType, typeDesc, isSchemaBound, isUnresolved));
            }
        }

        if (rows.Count == 0)
            return [];

        var result = new List<ObjectDependencyItem>(rows.Count);
        foreach (var row in rows)
        {
            var key = BuildVisitedKey(row.Schema, row.Name);
            IReadOnlyList<ObjectDependencyItem> grandChildren = [];
            if (!row.IsUnresolved && visited.Add(key))
            {
                try
                {
                    var childEntity = string.IsNullOrWhiteSpace(row.Schema)
                        ? DeleteObjectSql.QuoteIdentifier(row.Name)
                        : $"{DeleteObjectSql.QuoteIdentifier(row.Schema)}.{DeleteObjectSql.QuoteIdentifier(row.Name)}";
                    grandChildren = await LoadChildrenRecursiveAsync(
                        childEntity,
                        "OBJECT",
                        direction,
                        depth + 1,
                        visited,
                        cancellationToken).ConfigureAwait(false);
                }
                finally
                {
                    visited.Remove(key);
                }
            }

            var dependencyType = row.IsUnresolved
                ? "Unresolved Entity"
                : row.IsSchemaBound
                    ? "Schema-bound dependency"
                    : "Non-schema-bound dependency";

            result.Add(new ObjectDependencyItem(
                SchemaName: row.Schema,
                Name: row.Name,
                TypeDescription: FormatObjectType(row.ObjectType, row.TypeDesc, row.IsUnresolved),
                DependencyType: dependencyType,
                NodeKind: MapObjectTypeToNodeKind(row.ObjectType),
                IsUnresolved: row.IsUnresolved,
                Children: grandChildren));
        }

        return result;
    }

    private static string BuildVisitedKey(string? schema, string name) =>
        string.IsNullOrWhiteSpace(schema) ? name : $"{schema}.{name}";

    private static string FormatObjectType(string? objectType, string? typeDesc, bool isUnresolved)
    {
        if (isUnresolved)
            return "Unresolved Entity";

        return objectType?.ToUpperInvariant() switch
        {
            "U" => "Table",
            "V" => "View",
            "P" or "PC" or "X" => "Stored procedure",
            "FN" or "FS" => "Scalar-valued function",
            "IF" or "TF" or "FT" => "Table-valued function",
            "AF" => "Aggregate function",
            "TR" or "TA" => "Trigger",
            "SN" => "Synonym",
            "SO" => "Sequence",
            "TT" => "User-defined table type",
            _ => string.IsNullOrWhiteSpace(typeDesc) ? "Object" : typeDesc
        };
    }

    private static ObjectExplorerNodeKind MapObjectTypeToNodeKind(string? objectType) =>
        objectType?.ToUpperInvariant() switch
        {
            "U" => ObjectExplorerNodeKind.Table,
            "V" => ObjectExplorerNodeKind.View,
            "P" or "PC" or "X" => ObjectExplorerNodeKind.StoredProcedure,
            "FN" or "FS" => ObjectExplorerNodeKind.ScalarFunction,
            "IF" or "TF" or "FT" => ObjectExplorerNodeKind.TableValuedFunction,
            "AF" => ObjectExplorerNodeKind.AggregateFunction,
            "TR" or "TA" => ObjectExplorerNodeKind.Trigger,
            "SN" => ObjectExplorerNodeKind.Synonym,
            "SO" => ObjectExplorerNodeKind.Sequence,
            "TT" => ObjectExplorerNodeKind.TableType,
            _ => ObjectExplorerNodeKind.Unknown
        };

    private static ObjectExplorerNodeKind MapDeleteKindToNodeKind(DeleteObjectKind kind) =>
        kind switch
        {
            DeleteObjectKind.Database => ObjectExplorerNodeKind.Database,
            DeleteObjectKind.Table => ObjectExplorerNodeKind.Table,
            DeleteObjectKind.View => ObjectExplorerNodeKind.View,
            DeleteObjectKind.StoredProcedure => ObjectExplorerNodeKind.StoredProcedure,
            DeleteObjectKind.Function => ObjectExplorerNodeKind.ScalarFunction,
            DeleteObjectKind.Synonym => ObjectExplorerNodeKind.Synonym,
            DeleteObjectKind.Sequence => ObjectExplorerNodeKind.Sequence,
            DeleteObjectKind.UserDefinedType => ObjectExplorerNodeKind.DataType,
            DeleteObjectKind.DmlTrigger or DeleteObjectKind.DatabaseTrigger => ObjectExplorerNodeKind.Trigger,
            DeleteObjectKind.Index => ObjectExplorerNodeKind.Index,
            DeleteObjectKind.KeyOrConstraint => ObjectExplorerNodeKind.CheckConstraint,
            DeleteObjectKind.Column => ObjectExplorerNodeKind.Column,
            DeleteObjectKind.Statistics => ObjectExplorerNodeKind.Statistics,
            DeleteObjectKind.User => ObjectExplorerNodeKind.User,
            DeleteObjectKind.DatabaseRole or DeleteObjectKind.ServerRole => ObjectExplorerNodeKind.Role,
            DeleteObjectKind.ApplicationRole => ObjectExplorerNodeKind.ApplicationRole,
            DeleteObjectKind.Schema => ObjectExplorerNodeKind.Schema,
            DeleteObjectKind.Login => ObjectExplorerNodeKind.Login,
            DeleteObjectKind.XEventSession => ObjectExplorerNodeKind.RunningEventSession,
            _ => ObjectExplorerNodeKind.Unknown
        };
}
