using System.Globalization;
using Microsoft.Data.SqlClient;
using Tsdm.Core;

namespace Tsdm.Data;

/// <summary>Dedicated SqlClient session for the Back Up Database task dialog (P2-011 §7, §9).</summary>
public sealed class SqlBackupDatabaseSession(SqlConnection connection) : IBackupDatabaseSession
{
    // tempdb cannot be backed up and snapshots are not backup sources, so neither is offered.
    internal const string DatabasesSql = """
        SELECT name, recovery_model_desc
        FROM sys.databases
        WHERE state_desc = N'ONLINE' AND source_database_id IS NULL AND name <> N'tempdb'
        ORDER BY name;
        """;

    // InstanceDefaultBackupPath is NULL before SQL Server 2019; fall back to the instance registry value
    // (emulated on Linux) and then to the default data directory.
    internal const string BackupDirectorySql = """
        DECLARE @path nvarchar(512) = CONVERT(nvarchar(512), SERVERPROPERTY('InstanceDefaultBackupPath'));
        IF @path IS NULL OR @path = N''
        BEGIN TRY
            EXEC master.dbo.xp_instance_regread N'HKEY_LOCAL_MACHINE',
                N'Software\Microsoft\MSSQLServer\MSSQLServer', N'BackupDirectory', @path OUTPUT;
        END TRY
        BEGIN CATCH
            SET @path = NULL;
        END CATCH;
        IF @path IS NULL OR @path = N''
            SET @path = CONVERT(nvarchar(512), SERVERPROPERTY('InstanceDefaultDataPath'));
        SELECT @path;
        """;

    internal const string BackupDevicesSql = "SELECT name FROM sys.backup_devices WHERE type = 2 ORDER BY name;";

    // Backup encryption uses a server certificate or asymmetric key in master; system ## objects are excluded.
    internal const string EncryptorsSql = """
        SELECT CONVERT(bit, 0), name FROM master.sys.certificates WHERE name NOT LIKE N'##%'
        UNION ALL
        SELECT CONVERT(bit, 1), name FROM master.sys.asymmetric_keys WHERE name NOT LIKE N'##%'
        ORDER BY 1, 2;
        """;

    private readonly SqlConnection _connection = connection ?? throw new ArgumentNullException(nameof(connection));

    public async Task<BackupDatabaseDefaults> LoadDefaultsAsync(CancellationToken cancellationToken = default)
    {
        var databases = new List<BackupDatabaseInfo>();
        await using (var command = _connection.CreateCommand())
        {
            command.CommandText = DatabasesSql;
            await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
            while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
                databases.Add(new BackupDatabaseInfo(reader.GetString(0), reader.IsDBNull(1) ? string.Empty : reader.GetString(1)));
        }

        string? directory;
        await using (var command = _connection.CreateCommand())
        {
            command.CommandText = BackupDirectorySql;
            directory = await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false) as string;
        }

        return new BackupDatabaseDefaults(databases, NormalizeDirectory(directory));
    }

    public async Task<IReadOnlyList<string>> LoadBackupDevicesAsync(CancellationToken cancellationToken = default)
    {
        var devices = new List<string>();
        await using var command = _connection.CreateCommand();
        command.CommandText = BackupDevicesSql;
        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
            devices.Add(reader.GetString(0));
        return devices;
    }

    public async Task<IReadOnlyList<BackupEncryptor>> LoadEncryptorsAsync(CancellationToken cancellationToken = default)
    {
        var encryptors = new List<BackupEncryptor>();
        await using var command = _connection.CreateCommand();
        command.CommandText = EncryptorsSql;
        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
            encryptors.Add(new BackupEncryptor(
                reader.GetBoolean(0) ? BackupEncryptorKind.AsymmetricKey : BackupEncryptorKind.Certificate, reader.GetString(1)));
        return encryptors;
    }

    /// <summary>Contents: the backup sets already in a destination (RESTORE HEADERONLY, P2-011 §5).</summary>
    public async Task<IReadOnlyList<BackupSetInfo>> ReadBackupSetsAsync(BackupDestination destination,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(destination);
        await using var command = _connection.CreateCommand();
        command.CommandText = destination.Kind == BackupDestinationKind.Device
            ? "RESTORE HEADERONLY FROM @device;"
            : "RESTORE HEADERONLY FROM DISK = @device;";
        command.Parameters.Add(new SqlParameter("@device", System.Data.SqlDbType.NVarChar, 4000) { Value = destination.Value });
        command.CommandTimeout = 0;

        var sets = new List<BackupSetInfo>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        var name = reader.GetOrdinal("BackupName");
        var type = reader.GetOrdinal("BackupType");
        var database = reader.GetOrdinal("DatabaseName");
        var finish = reader.GetOrdinal("BackupFinishDate");
        var size = reader.GetOrdinal("BackupSize");
        var position = reader.GetOrdinal("Position");
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            sets.Add(new BackupSetInfo(
                reader.IsDBNull(name) ? string.Empty : reader.GetString(name),
                reader.IsDBNull(type) ? 0 : Convert.ToInt32(reader.GetValue(type), CultureInfo.InvariantCulture),
                reader.IsDBNull(database) ? string.Empty : reader.GetString(database),
                reader.IsDBNull(finish) ? null : reader.GetDateTime(finish),
                reader.IsDBNull(size) ? null : Convert.ToInt64(reader.GetValue(size), CultureInfo.InvariantCulture),
                reader.IsDBNull(position) ? 0 : Convert.ToInt32(reader.GetValue(position), CultureInfo.InvariantCulture)));
        }

        return sets;
    }

    public Task<IReadOnlyList<ServerFileSystemEntry>?> ListDirectoryAsync(string path, CancellationToken cancellationToken = default) =>
        SqlServerDirectory.ListAsync(_connection, path, cancellationToken);

    /// <summary>Runs the BACKUP statement; each "n percent processed." message (3211) is reported as it
    /// arrives, and cancelling the token (Stop action now) sends an attention to the server (P2-011 §7.1).</summary>
    public async Task ExecuteBackupAsync(string statement, IProgress<int> progress, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(statement);
        ArgumentNullException.ThrowIfNull(progress);

        void OnInfoMessage(object? sender, SqlInfoMessageEventArgs args)
        {
            foreach (SqlError error in args.Errors)
            {
                if (BackupProgress.TryParsePercent(error.Number, error.Message, out var percent))
                    progress.Report(percent);
            }
        }

        _connection.InfoMessage += OnInfoMessage;
        try
        {
            await using var command = _connection.CreateCommand();
            command.CommandText = statement;
            command.CommandTimeout = 0;
            await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (SqlException error) when (cancellationToken.IsCancellationRequested)
        {
            // Stop action now: SqlClient surfaces the attention as "Operation cancelled by user".
            throw new OperationCanceledException(error.Message, error, cancellationToken);
        }
        finally
        {
            _connection.InfoMessage -= OnInfoMessage;
        }
    }

    public ValueTask DisposeAsync() => _connection.DisposeAsync();

    internal static string NormalizeDirectory(string? directory)
    {
        if (string.IsNullOrWhiteSpace(directory))
            return BackupDatabaseModel.FallbackBackupDirectory;
        var trimmed = directory.Trim();
        return trimmed.Length > 1 && (trimmed.EndsWith('/') || (trimmed.EndsWith('\\') && !trimmed.EndsWith(@":\", StringComparison.Ordinal)))
            ? trimmed[..^1]
            : trimmed;
    }
}
