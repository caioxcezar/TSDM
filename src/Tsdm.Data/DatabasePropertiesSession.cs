using System.Data;
using System.Globalization;
using Microsoft.Data.SqlClient;
using Tsdm.Core;

namespace Tsdm.Data;

/// <summary>Dedicated SqlClient session for the Database Properties task dialog (DLG-004 §7, §9).</summary>
public sealed class SqlDatabasePropertiesSession(SqlConnection connection, string databaseName) : IDatabasePropertiesSession
{
    internal const string CanAlterSql = """
        SELECT CASE
            WHEN IS_SRVROLEMEMBER('sysadmin') = 1
              OR HAS_PERMS_BY_NAME(@dbName, 'DATABASE', 'ALTER') = 1
            THEN 1 ELSE 0 END;
        """;

    internal const string GeneralServerSql = """
        DECLARE @dbId int;
        SELECT @dbId = database_id FROM sys.databases WHERE name = @dbName;

        SELECT d.name,
               d.database_id,
               d.state_desc,
               d.is_read_only,
               d.user_access_desc,
               SUSER_SNAME(d.owner_sid),
               d.create_date,
               d.collation_name,
               HAS_DBACCESS(d.name)
        FROM sys.databases AS d
        WHERE d.name = @dbName;

        SELECT SUM(CAST(size AS bigint))
        FROM sys.master_files
        WHERE database_id = @dbId;

        BEGIN TRY
            SELECT MAX(CASE WHEN type = 'D' THEN backup_finish_date END),
                   MAX(CASE WHEN type = 'L' THEN backup_finish_date END)
            FROM msdb.dbo.backupset
            WHERE database_name = @dbName;
        END TRY
        BEGIN CATCH
            SELECT CAST(NULL AS datetime), CAST(NULL AS datetime);
        END CATCH;

        IF HAS_PERMS_BY_NAME(NULL, NULL,
               CASE WHEN CONVERT(int, SERVERPROPERTY('ProductMajorVersion')) >= 16
               THEN 'VIEW SERVER PERFORMANCE STATE' ELSE 'VIEW SERVER STATE' END) = 1
            SELECT COUNT(*) FROM sys.dm_exec_sessions WHERE database_id = @dbId;
        ELSE
            SELECT CAST(NULL AS int);
        """;

    internal const string GeneralSpaceSql = """
        DECLARE @sql nvarchar(max) =
            N'USE ' + QUOTENAME(@dbName) + N';
              SELECT SUM(CAST(size AS bigint)) AS TotalPages,
                     SUM(CASE WHEN type <> 1
                              THEN CAST(size AS bigint) - ISNULL(CAST(FILEPROPERTY(name, ''SpaceUsed'') AS bigint), 0)
                              ELSE 0 END) AS FreeDataPages
              FROM sys.database_files;';
        EXEC (@sql);
        """;

    internal const string FilesServerSql = """
        SELECT SUSER_SNAME(owner_sid),
               state_desc,
               HAS_DBACCESS(name)
        FROM sys.databases
        WHERE name = @dbName;

        SELECT CONVERT(nvarchar(512), SERVERPROPERTY('InstanceDefaultDataPath')),
               CONVERT(nvarchar(512), SERVERPROPERTY('InstanceDefaultLogPath'));

        SELECT type_desc, size, growth, is_percent_growth, max_size
        FROM sys.master_files
        WHERE database_id = DB_ID('model')
        ORDER BY file_id;
        """;

    internal const string FilesDatabaseSql = """
        DECLARE @sql nvarchar(max) =
            N'USE ' + QUOTENAME(@dbName) + N';
              SELECT f.file_id,
                     f.name,
                     f.type_desc,
                     fg.name,
                     f.size,
                     f.growth,
                     f.is_percent_growth,
                     f.max_size,
                     f.physical_name
              FROM sys.database_files AS f
              LEFT JOIN sys.filegroups AS fg ON f.data_space_id = fg.data_space_id
              ORDER BY f.file_id;
              SELECT name
              FROM sys.filegroups
              WHERE type = ''FG''
              ORDER BY data_space_id;';
        EXEC (@sql);
        """;

    private readonly SqlConnection _connection = connection ?? throw new ArgumentNullException(nameof(connection));
    private readonly string _databaseName = !string.IsNullOrWhiteSpace(databaseName)
        ? databaseName
        : throw new ArgumentException("Database name is required.", nameof(databaseName));

    public static async Task<bool> CanAlterDatabaseAsync(
        SqlConnection connection,
        string databaseName,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(connection);
        ArgumentException.ThrowIfNullOrWhiteSpace(databaseName);

        await using var command = connection.CreateCommand();
        command.CommandText = CanAlterSql;
        command.Parameters.Add(new SqlParameter("@dbName", SqlDbType.NVarChar, 128) { Value = databaseName });
        var result = await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false);
        return result is not null && result is not DBNull && Convert.ToInt32(result, CultureInfo.InvariantCulture) == 1;
    }

    public async Task<DatabaseGeneralProperties> LoadGeneralAsync(CancellationToken cancellationToken = default)
    {
        string name = _databaseName;
        int databaseId = 0;
        string stateDesc = "ONLINE";
        bool isReadOnly = false;
        string userAccessDesc = "MULTI_USER";
        string owner = string.Empty;
        DateTime? dateCreated = null;
        string collationName = string.Empty;
        bool hasDbAccess = true;
        long? masterTotalPages = null;
        DateTime? lastFullBackup = null;
        DateTime? lastLogBackup = null;
        int? numberOfUsers = null;

        await using (var command = _connection.CreateCommand())
        {
            command.CommandText = GeneralServerSql;
            command.Parameters.Add(new SqlParameter("@dbName", SqlDbType.NVarChar, 128) { Value = _databaseName });
            await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);

            if (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
            {
                name = ReadString(reader, 0);
                databaseId = ReadInt32(reader, 1);
                stateDesc = ReadString(reader, 2);
                isReadOnly = ReadBoolean(reader, 3);
                userAccessDesc = ReadString(reader, 4);
                owner = ReadString(reader, 5);
                dateCreated = ReadNullableDateTime(reader, 6);
                collationName = ReadString(reader, 7);
                hasDbAccess = ReadInt32(reader, 8) == 1;
            }

            if (await reader.NextResultAsync(cancellationToken).ConfigureAwait(false) &&
                await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
            {
                masterTotalPages = ReadNullableInt64(reader, 0);
            }

            if (await reader.NextResultAsync(cancellationToken).ConfigureAwait(false) &&
                await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
            {
                lastFullBackup = ReadNullableDateTime(reader, 0);
                lastLogBackup = ReadNullableDateTime(reader, 1);
            }

            if (await reader.NextResultAsync(cancellationToken).ConfigureAwait(false) &&
                await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
            {
                numberOfUsers = ReadNullableInt32(reader, 0);
            }
        }

        var isOffline = !string.Equals(stateDesc, "ONLINE", StringComparison.OrdinalIgnoreCase) || !hasDbAccess;
        decimal? sizeMb = PagesToDecimalMb(masterTotalPages);
        decimal? spaceAvailableMb = null;

        if (!isOffline)
        {
            await using var spaceCommand = _connection.CreateCommand();
            spaceCommand.CommandText = GeneralSpaceSql;
            spaceCommand.Parameters.Add(new SqlParameter("@dbName", SqlDbType.NVarChar, 128) { Value = _databaseName });
            await using var spaceReader = await spaceCommand.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
            if (await spaceReader.ReadAsync(cancellationToken).ConfigureAwait(false))
            {
                var dbTotalPages = ReadNullableInt64(spaceReader, 0);
                var freeDataPages = ReadNullableInt64(spaceReader, 1);
                if (dbTotalPages is not null)
                    sizeMb = PagesToDecimalMb(dbTotalPages);
                if (freeDataPages is not null)
                    spaceAvailableMb = PagesToDecimalMb(Math.Max(0L, freeDataPages.Value));
            }
        }

        return new DatabaseGeneralProperties(
            Name: name,
            Status: DatabasePropertiesModel.FormatStatus(stateDesc, isReadOnly, userAccessDesc),
            Owner: owner,
            DateCreated: dateCreated,
            SizeMb: sizeMb,
            SpaceAvailableMb: spaceAvailableMb,
            NumberOfUsers: numberOfUsers,
            CollationName: collationName,
            LastDatabaseBackup: lastFullBackup,
            LastDatabaseLogBackup: lastLogBackup,
            IsOffline: isOffline,
            IsSystemDatabase: databaseId > 0 && databaseId <= DatabaseCatalogEntry.MaxSystemDatabaseId);
    }

    public async Task<DatabaseFilesSnapshot> LoadFilesAsync(CancellationToken cancellationToken = default)
    {
        string owner = string.Empty;
        string stateDesc = "ONLINE";
        bool hasDbAccess = true;
        string defaultDataPath = NewDatabaseDefaults.FallbackPath;
        string defaultLogPath = NewDatabaseDefaults.FallbackPath;
        int defaultDataSizeMb = 8;
        DatabaseFileAutogrowth defaultDataAutogrowth = DatabaseFileAutogrowth.DefaultData;
        int defaultLogSizeMb = 8;
        DatabaseFileAutogrowth defaultLogAutogrowth = DatabaseFileAutogrowth.DefaultLog;

        await using (var serverCmd = _connection.CreateCommand())
        {
            serverCmd.CommandText = FilesServerSql;
            serverCmd.Parameters.Add(new SqlParameter("@dbName", SqlDbType.NVarChar, 128) { Value = _databaseName });
            await using var reader = await serverCmd.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);

            if (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
            {
                owner = ReadString(reader, 0);
                stateDesc = ReadString(reader, 1);
                hasDbAccess = ReadInt32(reader, 2) == 1;
            }

            if (await reader.NextResultAsync(cancellationToken).ConfigureAwait(false) &&
                await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
            {
                var dataPath = ReadNullableString(reader, 0);
                var logPath = ReadNullableString(reader, 1);
                if (!string.IsNullOrWhiteSpace(dataPath))
                    defaultDataPath = SqlNewDatabaseSession.NormalizeDirectory(dataPath);
                defaultLogPath = !string.IsNullOrWhiteSpace(logPath)
                    ? SqlNewDatabaseSession.NormalizeDirectory(logPath)
                    : defaultDataPath;
            }

            if (await reader.NextResultAsync(cancellationToken).ConfigureAwait(false))
            {
                bool gotData = false;
                bool gotLog = false;
                while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
                {
                    var typeDesc = ReadString(reader, 0);
                    var sizePages = ReadInt32(reader, 1);
                    var growthRaw = ReadInt32(reader, 2);
                    var isPercent = ReadBoolean(reader, 3);
                    var maxSizeRaw = ReadInt32(reader, 4);

                    if (!gotData && string.Equals(typeDesc, "ROWS", StringComparison.OrdinalIgnoreCase))
                    {
                        defaultDataSizeMb = SqlNewDatabaseSession.PagesToMb(sizePages);
                        defaultDataAutogrowth = SqlNewDatabaseSession.ParseAutogrowth(growthRaw, isPercent, maxSizeRaw);
                        gotData = true;
                    }
                    else if (!gotLog && string.Equals(typeDesc, "LOG", StringComparison.OrdinalIgnoreCase))
                    {
                        defaultLogSizeMb = SqlNewDatabaseSession.PagesToMb(sizePages);
                        defaultLogAutogrowth = SqlNewDatabaseSession.ParseAutogrowth(growthRaw, isPercent, maxSizeRaw);
                        gotLog = true;
                    }
                }
            }
        }

        var files = new List<DatabaseFileSnapshot>();
        var filegroups = new List<string>();
        var isOffline = !string.Equals(stateDesc, "ONLINE", StringComparison.OrdinalIgnoreCase) || !hasDbAccess;

        if (!isOffline)
        {
            await using var dbCmd = _connection.CreateCommand();
            dbCmd.CommandText = FilesDatabaseSql;
            dbCmd.Parameters.Add(new SqlParameter("@dbName", SqlDbType.NVarChar, 128) { Value = _databaseName });
            await using var reader = await dbCmd.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);

            bool seenLog = false;
            while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
            {
                var fileId = ReadInt32(reader, 0);
                var logicalName = ReadString(reader, 1);
                var typeDesc = ReadString(reader, 2);
                var filegroup = ReadNullableString(reader, 3);
                var sizePages = ReadInt32(reader, 4);
                var growthRaw = ReadInt32(reader, 5);
                var isPercent = ReadBoolean(reader, 6);
                var maxSizeRaw = ReadInt32(reader, 7);
                var physicalName = ReadString(reader, 8);

                var fileType = ParseFileType(typeDesc);
                var (path, fileName) = DatabasePropertiesModel.SplitServerFilePath(physicalName);
                var isPrimaryData = fileId == 1 && fileType == DatabaseFileType.Data;
                var isPrimaryLog = false;
                if (fileType == DatabaseFileType.Log && !seenLog)
                {
                    seenLog = true;
                    isPrimaryLog = true;
                }

                files.Add(new DatabaseFileSnapshot(
                    FileId: fileId,
                    LogicalName: logicalName,
                    FileType: fileType,
                    Filegroup: fileType == DatabaseFileType.Log ? null : (filegroup ?? "PRIMARY"),
                    SizeMb: SqlNewDatabaseSession.PagesToMb(sizePages),
                    Autogrowth: SqlNewDatabaseSession.ParseAutogrowth(growthRaw, isPercent, maxSizeRaw),
                    Path: path,
                    FileName: fileName,
                    IsPrimaryData: isPrimaryData,
                    IsPrimaryLog: isPrimaryLog));
            }

            if (await reader.NextResultAsync(cancellationToken).ConfigureAwait(false))
            {
                while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
                {
                    var fgName = ReadString(reader, 0);
                    if (!string.IsNullOrWhiteSpace(fgName))
                        filegroups.Add(fgName);
                }
            }
        }

        if (filegroups.Count == 0)
            filegroups.Add("PRIMARY");

        return new DatabaseFilesSnapshot(
            DatabaseName: _databaseName,
            Owner: owner,
            Files: files,
            Filegroups: filegroups,
            DefaultDataPath: defaultDataPath,
            DefaultLogPath: defaultLogPath,
            DefaultNewDataSizeMb: defaultDataSizeMb,
            DefaultNewDataAutogrowth: defaultDataAutogrowth,
            DefaultNewLogSizeMb: defaultLogSizeMb,
            DefaultNewLogAutogrowth: defaultLogAutogrowth,
            IsOwnerReadOnly: DatabasePropertiesModel.IsSystemDatabaseWithLockedOwner(_databaseName));
    }

    public async Task ApplyBatchesAsync(IReadOnlyList<string> batches, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(batches);

        foreach (var batch in batches)
        {
            if (string.IsNullOrWhiteSpace(batch))
                continue;
            await using var command = _connection.CreateCommand();
            command.CommandText = batch;
            await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        }
    }

    public ValueTask DisposeAsync() => _connection.DisposeAsync();

    internal static DatabaseFileType ParseFileType(string? typeDesc) =>
        (typeDesc ?? string.Empty).Trim().ToUpperInvariant() switch
        {
            "LOG" => DatabaseFileType.Log,
            "FILESTREAM" => DatabaseFileType.FilestreamData,
            _ => DatabaseFileType.Data
        };

    internal static decimal? PagesToDecimalMb(long? pages) =>
        pages is { } p and >= 0L
            ? Math.Round((decimal)p * 8m / 1024m, 2, MidpointRounding.AwayFromZero)
            : null;

    private static string ReadString(SqlDataReader reader, int ordinal) =>
        reader.IsDBNull(ordinal) ? string.Empty : reader.GetString(ordinal);

    private static string? ReadNullableString(SqlDataReader reader, int ordinal) =>
        reader.IsDBNull(ordinal) ? null : reader.GetString(ordinal);

    private static int ReadInt32(SqlDataReader reader, int ordinal) =>
        reader.IsDBNull(ordinal) ? 0 : Convert.ToInt32(reader.GetValue(ordinal), CultureInfo.InvariantCulture);

    private static int? ReadNullableInt32(SqlDataReader reader, int ordinal) =>
        reader.IsDBNull(ordinal) ? null : Convert.ToInt32(reader.GetValue(ordinal), CultureInfo.InvariantCulture);

    private static long? ReadNullableInt64(SqlDataReader reader, int ordinal) =>
        reader.IsDBNull(ordinal) ? null : Convert.ToInt64(reader.GetValue(ordinal), CultureInfo.InvariantCulture);

    private static bool ReadBoolean(SqlDataReader reader, int ordinal) =>
        !reader.IsDBNull(ordinal) && Convert.ToBoolean(reader.GetValue(ordinal), CultureInfo.InvariantCulture);

    private static DateTime? ReadNullableDateTime(SqlDataReader reader, int ordinal) =>
        reader.IsDBNull(ordinal) ? null : Convert.ToDateTime(reader.GetValue(ordinal), CultureInfo.InvariantCulture);
}
