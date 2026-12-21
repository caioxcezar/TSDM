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

    internal const string OptionsServerSql = """
        SELECT d.collation_name,
               d.recovery_model_desc,
               d.compatibility_level,
               d.containment_desc,
               d.is_auto_close_on,
               d.is_auto_create_stats_incremental_on,
               d.is_auto_create_stats_on,
               d.is_auto_shrink_on,
               d.is_auto_update_stats_on,
               d.is_auto_update_stats_async_on,
               d.default_fulltext_language_lcid,
               d.default_language_lcid,
               d.is_nested_triggers_on,
               d.is_transform_noise_words_on,
               d.two_digit_year_cutoff,
               d.is_cursor_close_on_commit_on,
               d.is_local_cursor_default,
               d.snapshot_isolation_state,
               d.is_ansi_null_default_on,
               d.is_ansi_nulls_on,
               d.is_ansi_padding_on,
               d.is_ansi_warnings_on,
               d.is_arithabort_on,
               d.is_concat_null_yields_null_on,
               d.is_db_chaining_on,
               d.is_date_correlation_on,
               d.delayed_durability_desc,
               d.is_read_committed_snapshot_on,
               d.is_numeric_roundabort_on,
               d.is_parameterization_forced,
               d.is_quoted_identifier_on,
               d.is_recursive_triggers_on,
               d.is_trustworthy_on,
               d.page_verify_option_desc,
               d.target_recovery_time_in_seconds,
               d.is_broker_enabled,
               d.is_honor_broker_priority_on,
               CONVERT(nvarchar(36), d.service_broker_guid),
               d.is_read_only,
               d.state_desc,
               d.is_encrypted,
               d.user_access_desc
        FROM sys.databases AS d
        WHERE d.name = @dbName;

        SELECT CONVERT(int, SERVERPROPERTY('ProductMajorVersion')),
               (SELECT CONVERT(int, value_in_use) FROM sys.configurations WHERE name = 'contained database authentication'),
               CONVERT(int, SERVERPROPERTY('FilestreamEffectiveLevel'));

        SELECT fo.directory_name, fo.non_transacted_access_desc
        FROM sys.database_filestream_options AS fo
        WHERE fo.database_id = DB_ID(@dbName);

        SELECT name FROM sys.fn_helpcollations() ORDER BY name;

        SELECT lcid, name FROM sys.syslanguages ORDER BY name;
        """;

    internal const string OptionsScopedSql = """
        IF EXISTS (
            SELECT 1
            FROM sys.databases
            WHERE name = @dbName
              AND state_desc = N'ONLINE'
              AND HAS_DBACCESS(name) = 1
        )
        BEGIN
            DECLARE @sql nvarchar(max) =
                N'USE ' + QUOTENAME(@dbName) + N';
                  SELECT name,
                         CONVERT(nvarchar(64), value),
                         CONVERT(nvarchar(64), value_for_secondary)
                  FROM sys.database_scoped_configurations
                  WHERE name IN (N''LEGACY_CARDINALITY_ESTIMATION'', N''MAXDOP'',
                                 N''PARAMETER_SNIFFING'', N''QUERY_OPTIMIZER_HOTFIXES'');';
            EXEC (@sql);
        END;
        """;

    internal const string DatabaseAccessAndCollationSql = """
        SELECT state_desc,
               HAS_DBACCESS(name),
               collation_name
        FROM sys.databases
        WHERE name = @dbName;
        """;

    internal const string FilegroupsDatabaseSql = """
        DECLARE @sql nvarchar(max) =
            N'USE ' + QUOTENAME(@dbName) + N';
              SELECT fg.data_space_id,
                     fg.name,
                     fg.type,
                     COUNT(f.file_id) AS file_count,
                     fg.is_read_only,
                     fg.is_default,
                     fg.is_autogrow_all_files
              FROM sys.filegroups AS fg
              LEFT JOIN sys.database_files AS f ON f.data_space_id = fg.data_space_id
              GROUP BY fg.data_space_id, fg.name, fg.type, fg.is_read_only, fg.is_default, fg.is_autogrow_all_files
              ORDER BY fg.data_space_id;';
        EXEC (@sql);
        """;

    internal const string ExtendedPropertiesDatabaseSql = """
        DECLARE @sql nvarchar(max) =
            N'USE ' + QUOTENAME(@dbName) + N';
              SELECT name, CONVERT(nvarchar(max), value)
              FROM sys.extended_properties
              WHERE class = 0
              ORDER BY name;';
        EXEC (@sql);
        """;

    /// <summary>DLG-004 Query Store page: the store options and the database's allocated size in MB.</summary>
    internal const string QueryStoreDatabaseSql = """
        DECLARE @sql nvarchar(max) =
            N'USE ' + QUOTENAME(@dbName) + N';
              SELECT o.actual_state_desc, o.desired_state_desc, o.flush_interval_seconds, o.interval_length_minutes,
                     o.max_storage_size_mb, o.current_storage_size_mb, o.max_plans_per_query, o.query_capture_mode_desc,
                     o.size_based_cleanup_mode_desc, o.stale_query_threshold_days, o.wait_stats_capture_mode_desc,
                     (SELECT SUM(CAST(f.size AS float)) * 8 / 1024 FROM sys.database_files AS f)
              FROM sys.database_query_store_options AS o;';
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

    public async Task<DatabaseFilegroupsSnapshot> LoadFilegroupsAsync(CancellationToken cancellationToken = default)
    {
        var (isOffline, _) = await ReadDatabaseAccessAndCollationAsync(cancellationToken).ConfigureAwait(false);
        var filegroups = new List<DatabaseFilegroupSnapshot>();

        if (!isOffline)
        {
            await using var command = _connection.CreateCommand();
            command.CommandText = FilegroupsDatabaseSql;
            command.Parameters.Add(new SqlParameter("@dbName", SqlDbType.NVarChar, 128) { Value = _databaseName });
            await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);

            while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
            {
                var dataSpaceId = ReadInt32(reader, 0);
                var name = ReadString(reader, 1);
                var type = ReadString(reader, 2);
                var fileCount = ReadInt32(reader, 3);
                var isReadOnly = ReadBoolean(reader, 4);
                var isDefault = ReadBoolean(reader, 5);
                var autogrowAllFiles = ReadBoolean(reader, 6);
                var kind = ParseFilegroupKind(type);
                var isPrimary = kind == DatabaseFilegroupKind.Rows &&
                    (dataSpaceId == 1 || string.Equals(name, "PRIMARY", StringComparison.OrdinalIgnoreCase));

                filegroups.Add(new DatabaseFilegroupSnapshot(
                    DataSpaceId: dataSpaceId,
                    Name: name,
                    Kind: kind,
                    FileCount: fileCount,
                    IsReadOnly: isReadOnly,
                    IsDefault: isDefault,
                    AutogrowAllFiles: autogrowAllFiles,
                    IsPrimary: isPrimary));
            }
        }

        return new DatabaseFilegroupsSnapshot(_databaseName, filegroups);
    }

    public async Task<DatabaseExtendedPropertiesSnapshot> LoadExtendedPropertiesAsync(CancellationToken cancellationToken = default)
    {
        var (isOffline, collation) = await ReadDatabaseAccessAndCollationAsync(cancellationToken).ConfigureAwait(false);
        var properties = new List<DatabaseExtendedPropertySnapshot>();

        if (!isOffline)
        {
            await using var command = _connection.CreateCommand();
            command.CommandText = ExtendedPropertiesDatabaseSql;
            command.Parameters.Add(new SqlParameter("@dbName", SqlDbType.NVarChar, 128) { Value = _databaseName });
            await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);

            while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
            {
                var name = ReadString(reader, 0);
                var value = ReadString(reader, 1);
                if (!string.IsNullOrEmpty(name))
                    properties.Add(new DatabaseExtendedPropertySnapshot(name, value));
            }
        }

        return new DatabaseExtendedPropertiesSnapshot(_databaseName, collation, properties);
    }

    public async Task<DatabaseQueryStoreSnapshot> LoadQueryStoreAsync(CancellationToken cancellationToken = default)
    {
        // Query Store cannot be enabled for master and tempdb.
        var canEdit = !string.Equals(_databaseName, "master", StringComparison.OrdinalIgnoreCase) &&
            !string.Equals(_databaseName, "tempdb", StringComparison.OrdinalIgnoreCase);
        await using var command = _connection.CreateCommand();
        command.CommandText = QueryStoreDatabaseSql;
        command.Parameters.Add(new SqlParameter("@dbName", SqlDbType.NVarChar, 128) { Value = _databaseName });
        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        if (!await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
            return new DatabaseQueryStoreSnapshot(_databaseName, "OFF", "OFF", 900, 60, 1000, 0, 200, "AUTO", "AUTO", 30,
                null, 0, false);
        return new DatabaseQueryStoreSnapshot(
            _databaseName,
            ActualState: ReadString(reader, 0),
            DesiredState: ReadString(reader, 1),
            FlushIntervalSeconds: ReadInt64(reader, 2),
            IntervalLengthMinutes: ReadInt64(reader, 3),
            MaxStorageSizeMb: ReadInt64(reader, 4),
            CurrentStorageSizeMb: ReadInt64(reader, 5),
            MaxPlansPerQuery: ReadInt64(reader, 6),
            QueryCaptureMode: ReadString(reader, 7),
            SizeBasedCleanupMode: ReadString(reader, 8),
            StaleQueryThresholdDays: ReadInt64(reader, 9),
            WaitStatsCaptureMode: reader.IsDBNull(10) ? null : ReadString(reader, 10),
            DatabaseSizeMb: reader.IsDBNull(11) ? 0 : Convert.ToDouble(reader.GetValue(11), CultureInfo.InvariantCulture),
            CanEdit: canEdit);

        static long ReadInt64(SqlDataReader reader, int ordinal) =>
            reader.IsDBNull(ordinal) ? 0 : Convert.ToInt64(reader.GetValue(ordinal), CultureInfo.InvariantCulture);
    }

    private async Task<(bool IsOffline, string Collation)> ReadDatabaseAccessAndCollationAsync(CancellationToken cancellationToken)
    {
        string stateDesc = "ONLINE";
        bool hasDbAccess = true;
        string collation = string.Empty;

        await using var command = _connection.CreateCommand();
        command.CommandText = DatabaseAccessAndCollationSql;
        command.Parameters.Add(new SqlParameter("@dbName", SqlDbType.NVarChar, 128) { Value = _databaseName });
        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);

        if (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            stateDesc = ReadString(reader, 0);
            hasDbAccess = ReadInt32(reader, 1) == 1;
            collation = ReadString(reader, 2);
        }

        var isOffline = !string.Equals(stateDesc, "ONLINE", StringComparison.OrdinalIgnoreCase) || !hasDbAccess;
        return (isOffline, collation);
    }

    internal static DatabaseFilegroupKind ParseFilegroupKind(string? typeCode) =>
        (typeCode ?? string.Empty).Trim().ToUpperInvariant() switch
        {
            "FD" => DatabaseFilegroupKind.Filestream,
            "FX" => DatabaseFilegroupKind.MemoryOptimized,
            _ => DatabaseFilegroupKind.Rows
        };

    public async Task<DatabaseOptionsSnapshot> LoadOptionsAsync(CancellationToken cancellationToken = default)
    {
        var options = new Dictionary<string, string>(StringComparer.Ordinal);
        string collation = string.Empty;
        string recoveryModel = DatabasePropertiesOptionsModel.RecoveryFull;
        int compatibilityLevel = 0;
        string containment = DatabasePropertiesOptionsModel.ContainmentNone;
        int productMajorVersion = 14;
        bool containmentSupported = false;
        bool filestreamEnabled = false;
        var collations = new List<string>();
        var languages = new List<PropertyChoice>();

        await using (var command = _connection.CreateCommand())
        {
            command.CommandText = OptionsServerSql;
            command.Parameters.Add(new SqlParameter("@dbName", SqlDbType.NVarChar, 128) { Value = _databaseName });
            await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);

            if (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
            {
                collation = ReadString(reader, 0);
                recoveryModel = ReadString(reader, 1);
                compatibilityLevel = ReadInt32(reader, 2);
                containment = ReadString(reader, 3);
                ReadOptions(reader, options);
            }

            if (await reader.NextResultAsync(cancellationToken).ConfigureAwait(false) &&
                await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
            {
                productMajorVersion = ReadInt32(reader, 0);
                containmentSupported = ReadInt32(reader, 1) == 1;
                filestreamEnabled = ReadInt32(reader, 2) > 0;
            }

            if (await reader.NextResultAsync(cancellationToken).ConfigureAwait(false) &&
                await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
            {
                options[DatabaseOptionIds.FilestreamDirectoryName] = ReadString(reader, 0);
                options[DatabaseOptionIds.FilestreamNonTransactedAccess] = ReadString(reader, 1);
            }

            if (await reader.NextResultAsync(cancellationToken).ConfigureAwait(false))
            {
                while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
                    collations.Add(ReadString(reader, 0));
            }

            if (await reader.NextResultAsync(cancellationToken).ConfigureAwait(false))
            {
                while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
                    languages.Add(new PropertyChoice(ReadInt32(reader, 0).ToString(CultureInfo.InvariantCulture), ReadString(reader, 1)));
            }
        }

        try
        {
            await using var scopedCommand = _connection.CreateCommand();
            scopedCommand.CommandText = OptionsScopedSql;
            scopedCommand.Parameters.Add(new SqlParameter("@dbName", SqlDbType.NVarChar, 128) { Value = _databaseName });
            await using var reader = await scopedCommand.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
            while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
                ReadScopedConfiguration(ReadString(reader, 0), ReadNullableString(reader, 1), ReadNullableString(reader, 2), options);
        }
        catch (SqlException ex) when (IsOptionalScopedAccessError(ex))
        {
            // Scoped configurations require database access (e.g. USE [model]); keep Options usable
            // when a login can create databases but lacks access to the template database (DLG-005 §7.1–2).
        }

        return new DatabaseOptionsSnapshot(
            DatabaseName: _databaseName,
            Collation: collation,
            RecoveryModel: recoveryModel,
            CompatibilityLevel: compatibilityLevel,
            ContainmentType: containment,
            Collations: collations,
            CompatibilityLevels: DatabaseCompatibilityLevels.Supported(productMajorVersion, compatibilityLevel),
            ContainmentSupported: containmentSupported,
            Options: options,
            Languages: languages,
            FilestreamEnabled: filestreamEnabled);
    }

    /// <summary>Maps the <see cref="OptionsServerSql"/> option columns (from ordinal 4) to canonical option values.</summary>
    private static void ReadOptions(SqlDataReader reader, Dictionary<string, string> options)
    {
        var ordinal = 4;
        string Bool() => ReadBoolean(reader, ordinal++) ? "True" : "False";
        string Text() => ReadString(reader, ordinal++);

        options[DatabaseOptionIds.AutoClose] = Bool();
        options[DatabaseOptionIds.AutoCreateIncrementalStatistics] = Bool();
        options[DatabaseOptionIds.AutoCreateStatistics] = Bool();
        options[DatabaseOptionIds.AutoShrink] = Bool();
        options[DatabaseOptionIds.AutoUpdateStatistics] = Bool();
        options[DatabaseOptionIds.AutoUpdateStatisticsAsync] = Bool();
        options[DatabaseOptionIds.DefaultFulltextLanguageLcid] = Number();
        options[DatabaseOptionIds.DefaultLanguage] = Number();
        options[DatabaseOptionIds.NestedTriggersEnabled] = NullableBool();
        options[DatabaseOptionIds.TransformNoiseWords] = NullableBool();
        options[DatabaseOptionIds.TwoDigitYearCutoff] = Number();
        options[DatabaseOptionIds.CloseCursorOnCommit] = Bool();
        options[DatabaseOptionIds.DefaultCursor] = Bool();
        // snapshot_isolation_state: 1 = ON, 3 = transitioning to ON.
        options[DatabaseOptionIds.AllowSnapshotIsolation] = ReadInt32(reader, ordinal++) is 1 or 3 ? "True" : "False";
        options[DatabaseOptionIds.AnsiNullDefault] = Bool();
        options[DatabaseOptionIds.AnsiNullsEnabled] = Bool();
        options[DatabaseOptionIds.AnsiPaddingEnabled] = Bool();
        options[DatabaseOptionIds.AnsiWarningsEnabled] = Bool();
        options[DatabaseOptionIds.ArithmeticAbortEnabled] = Bool();
        options[DatabaseOptionIds.ConcatenateNullYieldsNull] = Bool();
        options[DatabaseOptionIds.CrossDatabaseOwnershipChaining] = Bool();
        options[DatabaseOptionIds.DateCorrelationOptimization] = Bool();
        options[DatabaseOptionIds.DelayedDurability] = Text();
        options[DatabaseOptionIds.ReadCommittedSnapshot] = Bool();
        options[DatabaseOptionIds.NumericRoundAbort] = Bool();
        options[DatabaseOptionIds.Parameterization] = ReadBoolean(reader, ordinal++) ? "FORCED" : "SIMPLE";
        options[DatabaseOptionIds.QuotedIdentifiers] = Bool();
        options[DatabaseOptionIds.RecursiveTriggers] = Bool();
        options[DatabaseOptionIds.Trustworthy] = Bool();
        // VarDecimal storage is always enabled since SQL Server 2008 (DLG-004 §4: read-only).
        options[DatabaseOptionIds.VarDecimalStorageFormat] = "True";
        options[DatabaseOptionIds.PageVerify] = Text();
        options[DatabaseOptionIds.TargetRecoveryTime] = Number();
        options[DatabaseOptionIds.BrokerEnabled] = Bool();
        options[DatabaseOptionIds.HonorBrokerPriority] = Bool();
        options[DatabaseOptionIds.ServiceBrokerIdentifier] = Text();
        options[DatabaseOptionIds.DatabaseReadOnly] = Bool();
        options[DatabaseOptionIds.DatabaseState] = Text();
        options[DatabaseOptionIds.EncryptionEnabled] = Bool();
        options[DatabaseOptionIds.RestrictAccess] = Text();

        string Number()
        {
            var value = reader.IsDBNull(ordinal) ? string.Empty : ReadInt32(reader, ordinal).ToString(CultureInfo.InvariantCulture);
            ordinal++;
            return value;
        }

        string NullableBool()
        {
            var isNull = reader.IsDBNull(ordinal);
            var value = ReadBoolean(reader, ordinal++);
            return isNull ? string.Empty : value ? "True" : "False";
        }
    }

    internal static void ReadScopedConfiguration(string name, string? value, string? valueForSecondary, Dictionary<string, string> options)
    {
        var (primaryId, secondaryId, numeric) = name.ToUpperInvariant() switch
        {
            "LEGACY_CARDINALITY_ESTIMATION" => (DatabaseOptionIds.LegacyCardinalityEstimation, DatabaseOptionIds.LegacyCardinalityEstimationForSecondary, false),
            "MAXDOP" => (DatabaseOptionIds.MaxDop, DatabaseOptionIds.MaxDopForSecondary, true),
            "PARAMETER_SNIFFING" => (DatabaseOptionIds.ParameterSniffing, DatabaseOptionIds.ParameterSniffingForSecondary, false),
            "QUERY_OPTIMIZER_HOTFIXES" => (DatabaseOptionIds.QueryOptimizerFixes, DatabaseOptionIds.QueryOptimizerFixesForSecondary, false),
            _ => (null, null, false)
        };
        if (primaryId is null || secondaryId is null)
            return;

        options[primaryId] = numeric ? (value ?? "0").Trim() : OnOff(value);
        // value_for_secondary NULL means the secondary follows the primary.
        options[secondaryId] = valueForSecondary is null
            ? "PRIMARY"
            : numeric ? valueForSecondary.Trim() : OnOff(valueForSecondary);

        static string OnOff(string? raw) =>
            raw?.Trim().ToUpperInvariant() switch
            {
                "1" or "ON" => "ON",
                "PRIMARY" => "PRIMARY",
                _ => "OFF"
            };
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

    private SqlObjectPermissions Permissions => new(_connection, new(ObjectPermissionKind.Database, _databaseName));

    public Task<ObjectPermissionSnapshot> LoadObjectPermissionsAsync(CancellationToken token) =>
        Permissions.LoadAsync(token);

    public Task<IReadOnlyList<EffectiveObjectPermission>> LoadEffectiveObjectPermissionsAsync(
        ObjectPermissionPrincipal principal, CancellationToken token) => Permissions.LoadEffectiveAsync(principal, token);

    public Task ApplyObjectPermissionAsync(string sql, CancellationToken token) => Permissions.ApplyAsync(sql, token);

    public ValueTask DisposeAsync() => _connection.DisposeAsync();

    internal static bool IsOptionalScopedAccessError(SqlException ex) =>
        ex.Number is 229 or 297 or 916 or 942;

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
