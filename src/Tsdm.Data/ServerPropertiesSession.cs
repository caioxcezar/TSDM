using System.Globalization;
using Microsoft.Data.SqlClient;
using Tsdm.Core;

namespace Tsdm.Data;

/// <summary>Dedicated SqlClient session for the Server Properties task dialog (DLG-003 §7, §9).</summary>
public sealed class SqlServerPropertiesSession(SqlConnection connection) : IServerPropertiesSession
{
    internal const string CanAlterSql = """
        SELECT HAS_PERMS_BY_NAME(NULL, NULL, 'ALTER SETTINGS');
        """;

    internal const string GeneralSql = """
        SELECT CONVERT(nvarchar(256), SERVERPROPERTY('ServerName')),
               CONVERT(nvarchar(256), SERVERPROPERTY('Edition')),
               CONVERT(nvarchar(128), SERVERPROPERTY('ProductVersion')),
               CONVERT(nvarchar(128), SERVERPROPERTY('Collation')),
               CONVERT(int, SERVERPROPERTY('IsClustered')),
               CONVERT(int, SERVERPROPERTY('IsHadrEnabled')),
               CONVERT(nvarchar(512), SERVERPROPERTY('InstanceDefaultDataPath')),
               CONVERT(nvarchar(512), SERVERPROPERTY('ErrorLogFileName'));

        SELECT name, alias
        FROM sys.syslanguages
        WHERE langid = (SELECT CONVERT(int, value) FROM sys.configurations WHERE name = 'default language');

        IF HAS_PERMS_BY_NAME(NULL, NULL,
               CASE WHEN CONVERT(int, SERVERPROPERTY('ProductMajorVersion')) >= 16
               THEN 'VIEW SERVER PERFORMANCE STATE' ELSE 'VIEW SERVER STATE' END) = 1
            SELECT host_platform, host_distribution, host_release FROM sys.dm_os_host_info;
        ELSE
            SELECT CAST(NULL AS nvarchar(256)), CAST(NULL AS nvarchar(256)), CAST(NULL AS nvarchar(256));

        IF HAS_PERMS_BY_NAME(NULL, NULL,
               CASE WHEN CONVERT(int, SERVERPROPERTY('ProductMajorVersion')) >= 16
               THEN 'VIEW SERVER PERFORMANCE STATE' ELSE 'VIEW SERVER STATE' END) = 1
            SELECT cpu_count, physical_memory_kb FROM sys.dm_os_sys_info;
        ELSE
            SELECT CAST(NULL AS int), CAST(NULL AS bigint);

        DECLARE @sqlPath nvarchar(512) = NULL;
        IF IS_SRVROLEMEMBER('sysadmin') = 1
        BEGIN
            BEGIN TRY
                EXEC master.dbo.xp_instance_regread
                    N'HKEY_LOCAL_MACHINE',
                    N'SOFTWARE\Microsoft\MSSQLServer\Setup',
                    N'SQLPath',
                    @sqlPath OUTPUT;
            END TRY
            BEGIN CATCH
                SET @sqlPath = NULL;
            END CATCH
        END
        SELECT @sqlPath;
        """;

    internal const string ConfigurationSql = """
        SELECT name, CONVERT(bigint, value), CONVERT(bigint, value_in_use), CONVERT(bigint, minimum),
               CONVERT(bigint, maximum), CONVERT(bit, is_dynamic), CONVERT(bit, is_advanced)
        FROM sys.configurations;

        DECLARE @data nvarchar(512) = NULL, @log nvarchar(512) = NULL, @backup nvarchar(512) = NULL;
        IF IS_SRVROLEMEMBER('sysadmin') = 1
        BEGIN
            BEGIN TRY
                EXEC master.dbo.xp_instance_regread N'HKEY_LOCAL_MACHINE',
                    N'Software\Microsoft\MSSQLServer\MSSQLServer', N'DefaultData', @data OUTPUT;
                EXEC master.dbo.xp_instance_regread N'HKEY_LOCAL_MACHINE',
                    N'Software\Microsoft\MSSQLServer\MSSQLServer', N'DefaultLog', @log OUTPUT;
                EXEC master.dbo.xp_instance_regread N'HKEY_LOCAL_MACHINE',
                    N'Software\Microsoft\MSSQLServer\MSSQLServer', N'BackupDirectory', @backup OUTPUT;
            END TRY
            BEGIN CATCH
            END CATCH
        END
        SELECT COALESCE(NULLIF(@data, N''), CONVERT(nvarchar(512), SERVERPROPERTY('InstanceDefaultDataPath'))),
               COALESCE(NULLIF(@log, N''), CONVERT(nvarchar(512), SERVERPROPERTY('InstanceDefaultLogPath'))),
               COALESCE(NULLIF(@backup, N''), CONVERT(nvarchar(512), SERVERPROPERTY('InstanceDefaultBackupPath')));

        DECLARE @loginMode int = NULL, @auditLevel int = NULL;
        IF IS_SRVROLEMEMBER('sysadmin') = 1
        BEGIN
            BEGIN TRY
                EXEC master.dbo.xp_instance_regread N'HKEY_LOCAL_MACHINE',
                    N'Software\Microsoft\MSSQLServer\MSSQLServer', N'LoginMode', @loginMode OUTPUT;
            END TRY
            BEGIN CATCH
            END CATCH
            BEGIN TRY
                EXEC master.dbo.xp_instance_regread N'HKEY_LOCAL_MACHINE',
                    N'Software\Microsoft\MSSQLServer\MSSQLServer', N'AuditLevel', @auditLevel OUTPUT;
            END TRY
            BEGIN CATCH
            END CATCH
        END
        SELECT COALESCE(@loginMode, CASE CONVERT(int, SERVERPROPERTY('IsIntegratedSecurityOnly')) WHEN 1 THEN 1 WHEN 0 THEN 2 END),
               @auditLevel,
               (SELECT credential_identity FROM sys.credentials WHERE name = N'##xp_cmdshell_proxy_account##'),
               CONVERT(nvarchar(256), SERVERPROPERTY('FilestreamShareName')),
               CASE WHEN FULLTEXTSERVICEPROPERTY('IsFulltextInstalled') = 1
                    THEN CONVERT(int, FULLTEXTSERVICEPROPERTY('UpgradeOption')) END;

        SELECT langid, COALESCE(NULLIF(alias, N''), name) FROM sys.syslanguages ORDER BY langid;

        SELECT CONVERT(int, lcid), name FROM sys.fulltext_languages ORDER BY name;

        IF HAS_PERMS_BY_NAME(NULL, NULL,
               CASE WHEN CONVERT(int, SERVERPROPERTY('ProductMajorVersion')) >= 16
               THEN 'VIEW SERVER PERFORMANCE STATE' ELSE 'VIEW SERVER STATE' END) = 1
        BEGIN
            SELECT CONVERT(int, s.cpu_id), CONVERT(int, s.parent_node_id), s.is_online,
                   CONVERT(bit, CASE WHEN i.affinity_type = 1 THEN 1 ELSE 0 END),
                   CONVERT(bit, CASE WHEN h.host_platform = N'Windows' THEN 1 ELSE 0 END)
            FROM sys.dm_os_schedulers AS s
            CROSS JOIN sys.dm_os_sys_info AS i
            CROSS JOIN sys.dm_os_host_info AS h
            WHERE s.status IN (N'VISIBLE ONLINE', N'VISIBLE OFFLINE')
            ORDER BY s.parent_node_id, s.cpu_id;
        END;
        """;

    private readonly SqlConnection _connection = connection ?? throw new ArgumentNullException(nameof(connection));

    public static async Task<bool> CanAlterServerAsync(SqlConnection connection, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(connection);
        await using var command = connection.CreateCommand();
        command.CommandText = CanAlterSql;
        var result = await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false);
        return result is not null && result is not DBNull && Convert.ToInt32(result, CultureInfo.InvariantCulture) == 1;
    }

    public async Task<ServerGeneralProperties> LoadGeneralAsync(CancellationToken cancellationToken = default)
    {
        await using var command = _connection.CreateCommand();
        command.CommandText = GeneralSql;
        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);

        var serverName = string.Empty;
        var edition = string.Empty;
        var version = string.Empty;
        var collation = string.Empty;
        var isClustered = false;
        var isHadrEnabled = false;
        string? defaultDataPath = null;
        string? errorLogFileName = null;

        if (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            serverName = ReadString(reader, 0);
            edition = ReadString(reader, 1);
            version = ReadString(reader, 2);
            collation = ReadString(reader, 3);
            isClustered = ReadInt32(reader, 4) == 1;
            isHadrEnabled = ReadInt32(reader, 5) == 1;
            defaultDataPath = ReadNullableString(reader, 6);
            errorLogFileName = ReadNullableString(reader, 7);
        }

        string? languageName = null;
        string? languageAlias = null;
        if (await reader.NextResultAsync(cancellationToken).ConfigureAwait(false) &&
            await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            languageName = ReadNullableString(reader, 0);
            languageAlias = ReadNullableString(reader, 1);
        }

        string? hostPlatform = null;
        string? hostDistribution = null;
        string? hostRelease = null;
        if (await reader.NextResultAsync(cancellationToken).ConfigureAwait(false) &&
            await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            hostPlatform = ReadNullableString(reader, 0);
            hostDistribution = ReadNullableString(reader, 1);
            hostRelease = ReadNullableString(reader, 2);
        }

        int? cpuCount = null;
        long? physicalMemoryKb = null;
        if (await reader.NextResultAsync(cancellationToken).ConfigureAwait(false) &&
            await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            cpuCount = ReadNullableInt32(reader, 0);
            physicalMemoryKb = ReadNullableInt64(reader, 1);
        }

        string? sqlPath = null;
        if (await reader.NextResultAsync(cancellationToken).ConfigureAwait(false) &&
            await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            sqlPath = ReadNullableString(reader, 0);
        }

        return new ServerGeneralProperties(
            Name: serverName,
            Product: ServerPropertiesModel.FormatProduct(edition),
            OperatingSystem: ServerPropertiesModel.FormatOperatingSystem(hostDistribution, hostRelease),
            Platform: ServerPropertiesModel.FormatPlatform(hostPlatform, edition),
            Version: version,
            Language: ServerPropertiesModel.FormatLanguage(languageName, languageAlias),
            MemoryMb: ServerPropertiesModel.KilobytesToMegabytes(physicalMemoryKb),
            Processors: cpuCount,
            RootDirectory: ServerPropertiesModel.DeriveRootDirectory(sqlPath, defaultDataPath, errorLogFileName),
            ServerCollation: collation,
            IsClustered: isClustered,
            IsHadrEnabled: isHadrEnabled);
    }

    public async Task<ServerConfigurationSnapshot> LoadConfigurationAsync(CancellationToken cancellationToken = default)
    {
        await using var command = _connection.CreateCommand();
        command.CommandText = ConfigurationSql;
        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);

        var options = new List<ServerConfigurationOption>();
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            options.Add(new ServerConfigurationOption(
                Name: ReadString(reader, 0),
                Value: ReadNullableInt64(reader, 1) ?? 0,
                ValueInUse: ReadNullableInt64(reader, 2) ?? 0,
                Minimum: ReadNullableInt64(reader, 3) ?? 0,
                Maximum: ReadNullableInt64(reader, 4) ?? 0,
                IsDynamic: !reader.IsDBNull(5) && reader.GetBoolean(5),
                IsAdvanced: !reader.IsDBNull(6) && reader.GetBoolean(6)));
        }

        var locations = new ServerDefaultLocations(null, null, null);
        if (await reader.NextResultAsync(cancellationToken).ConfigureAwait(false) &&
            await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            locations = new ServerDefaultLocations(
                ReadNullableString(reader, 0),
                ReadNullableString(reader, 1),
                ReadNullableString(reader, 2));
        }

        var security = ServerSecuritySettings.Unknown;
        string? shareName = null;
        int? fullTextUpgrade = null;
        if (await reader.NextResultAsync(cancellationToken).ConfigureAwait(false) &&
            await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            security = new ServerSecuritySettings(
                ReadNullableInt32(reader, 0) is { } mode && Enum.IsDefined((ServerAuthenticationMode)mode) ? (ServerAuthenticationMode)mode : null,
                ReadNullableInt32(reader, 1) is { } audit && Enum.IsDefined((ServerLoginAuditing)audit) ? (ServerLoginAuditing)audit : null,
                ReadNullableString(reader, 2) is { Length: > 0 } proxy ? proxy : null);
            shareName = ReadNullableString(reader, 3);
            fullTextUpgrade = ReadNullableInt32(reader, 4);
        }

        var languages = await ReadLanguagesAsync(reader, cancellationToken).ConfigureAwait(false);
        var fullTextLanguages = await ReadLanguagesAsync(reader, cancellationToken).ConfigureAwait(false);
        var processors = await ReadProcessorsAsync(reader, cancellationToken).ConfigureAwait(false);
        return new ServerConfigurationSnapshot(options, locations, security,
            new ServerAdvancedSettings(shareName, fullTextUpgrade, languages, fullTextLanguages), processors);
    }

    private static async Task<ServerProcessorTopology?> ReadProcessorsAsync(SqlDataReader reader, CancellationToken token)
    {
        if (!await reader.NextResultAsync(token).ConfigureAwait(false))
            return null;
        var processors = new List<ServerLogicalProcessor>();
        var isManual = false;
        var supportsIoAffinity = false;
        while (await reader.ReadAsync(token).ConfigureAwait(false))
        {
            processors.Add(new(reader.GetInt32(0), reader.GetInt32(1), reader.GetBoolean(2)));
            isManual = reader.GetBoolean(3);
            supportsIoAffinity = reader.GetBoolean(4);
        }
        return new ServerProcessorTopology(processors, isManual, supportsIoAffinity);
    }

    private static async Task<IReadOnlyList<ServerLanguage>> ReadLanguagesAsync(SqlDataReader reader, CancellationToken cancellationToken)
    {
        var languages = new List<ServerLanguage>();
        if (!await reader.NextResultAsync(cancellationToken).ConfigureAwait(false))
            return languages;
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            if (ReadNullableInt32(reader, 0) is { } id)
                languages.Add(new ServerLanguage(id, ReadString(reader, 1)));
        }
        return languages;
    }

    public async Task ApplyAsync(string batch, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(batch))
            return;
        await using var command = _connection.CreateCommand();
        command.CommandText = batch;
        await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
    }

    public Task<IReadOnlyList<ServerFileSystemEntry>?> ListDirectoryAsync(string path, CancellationToken cancellationToken = default) =>
        SqlServerDirectory.ListAsync(_connection, path, cancellationToken);

    private SqlObjectPermissions Permissions => new(_connection, new(ObjectPermissionKind.Server));

    public Task<ObjectPermissionSnapshot> LoadObjectPermissionsAsync(CancellationToken token) =>
        Permissions.LoadAsync(token);

    public Task<IReadOnlyList<EffectiveObjectPermission>> LoadEffectiveObjectPermissionsAsync(
        ObjectPermissionPrincipal principal, CancellationToken token) => Permissions.LoadEffectiveAsync(principal, token);

    public Task ApplyObjectPermissionAsync(string sql, CancellationToken token) => Permissions.ApplyAsync(sql, token);

    public ValueTask DisposeAsync() => _connection.DisposeAsync();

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
}
