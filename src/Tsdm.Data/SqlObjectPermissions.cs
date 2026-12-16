using Microsoft.Data.SqlClient;
using Tsdm.Core;
using static Tsdm.Core.DeleteObjectSql;

namespace Tsdm.Data;

internal sealed class SqlObjectPermissions(SqlConnection connection, ObjectPermissionTarget target)
{
    private const string ServerPermissions = """
        SELECT principal_id, name, type_desc FROM sys.server_principals
        WHERE type IN ('S','U','G','R','E','X') AND name NOT LIKE N'##%##' ORDER BY name;

        SELECT permission_name FROM sys.fn_builtin_permissions(N'SERVER') ORDER BY permission_name;

        SELECT grantee_principal_id, permission_name, SUSER_NAME(grantor_principal_id), state,
               CONVERT(sysname, NULL)
        FROM sys.server_permissions WHERE class = 100 AND major_id = 0;

        SELECT CONVERT(sysname, NULL), CONVERT(int, NULL) WHERE 1 = 0;
        """;

    private string DatabasePermissions()
    {
        var table = target.Kind == ObjectPermissionKind.Table;
        var id = table ? $"OBJECT_ID({QuoteUnicodeLiteral(target.Entity!)}, N'U')" : "NULL";
        var filter = table ? "p.class = 1 AND p.major_id = @objectId" : "p.class = 0 AND p.major_id = 0";
        var tablePermissions = table ? " WHERE permission_name NOT IN (N'EXECUTE', N'RECEIVE')" : "";
        return $"""
            DECLARE @objectId int = {id};

            SELECT principal_id, name, type_desc FROM sys.database_principals
            WHERE type IN ('S','U','G','R','A','E','X') AND name NOT IN (N'sys', N'INFORMATION_SCHEMA')
            ORDER BY name;

            SELECT permission_name FROM sys.fn_builtin_permissions({QuoteUnicodeLiteral(target.SqlClass)}){tablePermissions} ORDER BY permission_name;

            SELECT p.grantee_principal_id, p.permission_name, USER_NAME(p.grantor_principal_id), p.state, c.name
            FROM sys.database_permissions AS p
            LEFT JOIN sys.columns AS c ON c.object_id = p.major_id AND c.column_id = p.minor_id AND p.minor_id <> 0
            WHERE {filter};

            SELECT name, @objectId FROM sys.columns WHERE object_id = @objectId AND is_hidden = 0 ORDER BY column_id;
            """;
    }

    public async Task<ObjectPermissionSnapshot> LoadAsync(CancellationToken token)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = Scoped(target.Kind == ObjectPermissionKind.Server ? ServerPermissions : DatabasePermissions());
        await using var reader = await command.ExecuteReaderAsync(token).ConfigureAwait(false);

        var principals = new List<ObjectPermissionPrincipal>();
        while (await reader.ReadAsync(token).ConfigureAwait(false))
            principals.Add(new(reader.GetInt32(0), reader.GetString(1), reader.GetString(2)));

        await reader.NextResultAsync(token).ConfigureAwait(false);
        var available = new List<string>();
        while (await reader.ReadAsync(token).ConfigureAwait(false))
            available.Add(reader.GetString(0));

        await reader.NextResultAsync(token).ConfigureAwait(false);
        var permissions = new List<ObjectPermissionEntry>();
        while (await reader.ReadAsync(token).ConfigureAwait(false))
        {
            var state = reader.GetString(3) switch
            {
                "G" => LoginPermissionState.Grant,
                "W" => LoginPermissionState.GrantWithOption,
                "D" => LoginPermissionState.Deny,
                _ => LoginPermissionState.None
            };
            permissions.Add(new(reader.GetInt32(0),
                new LoginPermission(reader.GetString(1), reader.IsDBNull(2) ? null : reader.GetString(2), state),
                reader.IsDBNull(4) ? null : reader.GetString(4)));
        }

        await reader.NextResultAsync(token).ConfigureAwait(false);
        var columns = new List<string>();
        int? objectId = null;
        while (await reader.ReadAsync(token).ConfigureAwait(false))
        {
            columns.Add(reader.GetString(0));
            objectId ??= reader.GetInt32(1);
        }

        return new(target, principals, available, columns, permissions, objectId);
    }

    public async Task<IReadOnlyList<EffectiveObjectPermission>> LoadEffectiveAsync(ObjectPermissionPrincipal principal, CancellationToken token)
    {
        var entity = target.Kind == ObjectPermissionKind.Table ? QuoteUnicodeLiteral(target.Entity!) : "NULL";
        var context = target.Kind == ObjectPermissionKind.Server ? "LOGIN" : "USER";
        var sql = $"SELECT permission_name, NULLIF(subentity_name, N'') FROM sys.fn_my_permissions({entity}, " +
            $"{QuoteUnicodeLiteral(target.SqlClass)}) ORDER BY permission_name, subentity_name;";

        await using var command = connection.CreateCommand();
        command.CommandText = Scoped($"EXEC ({QuoteUnicodeLiteral(sql)}) AS {context} = {QuoteUnicodeLiteral(principal.Name)};");
        await using var reader = await command.ExecuteReaderAsync(token).ConfigureAwait(false);
        var permissions = new List<EffectiveObjectPermission>();
        while (await reader.ReadAsync(token).ConfigureAwait(false))
            permissions.Add(new(reader.GetString(0), reader.IsDBNull(1) ? null : reader.GetString(1)));
        return permissions;
    }

    public async Task ApplyAsync(string sql, CancellationToken token)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = Scoped(sql);
        await command.ExecuteNonQueryAsync(token).ConfigureAwait(false);
    }

    private string Scoped(string sql) => target.Database == null ? sql : $"EXEC ({QuoteUnicodeLiteral(target.InDatabase(sql))});";
}
