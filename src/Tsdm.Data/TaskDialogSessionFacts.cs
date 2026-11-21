using Microsoft.Data.SqlClient;
using Tsdm.Core;

namespace Tsdm.Data;

internal static class TaskDialogSessionFacts
{
    public static async Task<TaskDialogConnection> ReadAsync(SqlConnection connection, string server,
        CancellationToken cancellationToken)
    {
        using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT SUSER_SNAME(),
                   CONVERT(nvarchar(128), SERVERPROPERTY('ProductVersion')),
                   CONVERT(nvarchar(128), SERVERPROPERTY('Edition')),
                   CONVERT(nvarchar(128), CONNECTIONPROPERTY('auth_scheme')),
                   CONVERT(nvarchar(128), SERVERPROPERTY('Collation'));
            """;

        string login;
        string version;
        string edition;
        string authentication;
        string collation;
        await using (var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false))
        {
            await reader.ReadAsync(cancellationToken).ConfigureAwait(false);
            login = ReadText(0);
            version = ReadText(1);
            edition = ReadText(2);
            authentication = ReadText(3);
            collation = ReadText(4);

            string ReadText(int ordinal) => reader.IsDBNull(ordinal) ? "" : reader.GetString(ordinal);
        }

        // Reading encryption state needs server-level DMV access, which a read-only login may lack.
        command.CommandText = """
            IF HAS_PERMS_BY_NAME(NULL, NULL,
                   CASE WHEN CONVERT(int, SERVERPROPERTY('ProductMajorVersion')) >= 16
                   THEN 'VIEW SERVER PERFORMANCE STATE' ELSE 'VIEW SERVER STATE' END) = 1
                SELECT encrypt_option FROM sys.dm_exec_connections WHERE session_id = @@SPID;
            """;
        var encryption = await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false) as string;

        return new TaskDialogConnection(server, login, version, edition,
            connection.ServerProcessId, authentication, encryption, collation);
    }
}
