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
