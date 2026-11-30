using System.Data;
using System.Globalization;
using Microsoft.Data.SqlClient;
using Tsdm.Core;

namespace Tsdm.Data;

internal static class SqlServerDirectory
{
    private const string EnumerateSql = """
        SELECT file_or_directory_name, CONVERT(bit, is_directory)
        FROM sys.dm_os_enumerate_filesystem(@path, N'*')
        WHERE level = 0;
        """;

    // Extended stored procedures reject nvarchar(max) arguments ("Invalid Parameter").
    private const int MaxPathLength = 4000;

    private const string DirectoryTreeSql = "EXEC master.sys.xp_dirtree @path, 1, 1;";

    /// <summary>Lists the immediate entries of a server directory (DLG-005 §7.7): the filesystem DMF first,
    /// then xp_dirtree; null when the login may use neither.</summary>
    public static async Task<IReadOnlyList<ServerFileSystemEntry>?> ListAsync(
        SqlConnection connection, string path, CancellationToken cancellationToken) =>
        await ListWithFilesystemAsync(connection, path, cancellationToken).ConfigureAwait(false)
        ?? await ListWithDirectoryTreeAsync(connection, path, cancellationToken).ConfigureAwait(false);

    // The DMF recurses by default; the level filter is pushed into the enumeration, so only one level is read.
    internal static Task<IReadOnlyList<ServerFileSystemEntry>?> ListWithFilesystemAsync(
        SqlConnection connection, string path, CancellationToken cancellationToken) =>
        TryListAsync(connection, EnumerateSql, path, 1, isFileFlag: false, cancellationToken);

    internal static Task<IReadOnlyList<ServerFileSystemEntry>?> ListWithDirectoryTreeAsync(
        SqlConnection connection, string path, CancellationToken cancellationToken) =>
        TryListAsync(connection, DirectoryTreeSql, path, 2, isFileFlag: true, cancellationToken);

    private static async Task<IReadOnlyList<ServerFileSystemEntry>?> TryListAsync(
        SqlConnection connection, string sql, string path, int flagColumn, bool isFileFlag, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        command.Parameters.Add(new SqlParameter("@path", SqlDbType.NVarChar, MaxPathLength) { Value = path });

        try
        {
            await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
            var entries = new List<ServerFileSystemEntry>();
            while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
            {
                var isDirectory = isFileFlag ? Convert.ToInt32(reader.GetValue(flagColumn), CultureInfo.InvariantCulture) == 0 : reader.GetBoolean(flagColumn);
                entries.Add(new ServerFileSystemEntry(reader.GetString(0), isDirectory));
            }

            return entries;
        }
        catch (SqlException)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return null;
        }
    }
}
