using System.Globalization;
using Microsoft.Data.SqlClient;
using Tsdm.Core;

namespace Tsdm.Data;

/// <summary>Dedicated SqlClient session for the Restore Database task dialog (P2-012 §9).</summary>
public sealed class SqlRestoreDatabaseSession(SqlConnection connection) : IRestoreDatabaseSession
{
    internal const string DefaultBackupDirectorySql = """
        SELECT COALESCE(CONVERT(nvarchar(512), SERVERPROPERTY('InstanceDefaultBackupPath')),
                        CONVERT(nvarchar(512), SERVERPROPERTY('InstanceDefaultDataPath')));
        """;

    private readonly SqlConnection _connection = connection ?? throw new ArgumentNullException(nameof(connection));

    /// <summary>Opens the dialog's own connection (DLG-002 §7.1). Restore permission is checked by
    /// the server on OK, like New Database.</summary>
    public static async Task<TaskDialogSession<IRestoreDatabaseSession>> OpenAsync(
        ObjectExplorerSession explorer, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(explorer);
        var raw = await explorer.OpenTaskSessionAsync((_, _) => Task.FromResult(true), cancellationToken)
            .ConfigureAwait(false);
        return new TaskDialogSession<IRestoreDatabaseSession>(
            new SqlRestoreDatabaseSession(raw.Connection), raw.Facts, raw.CanAlter);
    }

    public async Task<string> LoadDefaultBackupDirectoryAsync(CancellationToken cancellationToken = default)
    {
        await using var command = _connection.CreateCommand();
        command.CommandText = DefaultBackupDirectorySql;
        var path = await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false) as string;
        return string.IsNullOrWhiteSpace(path)
            ? NewDatabaseDefaults.FallbackPath
            : SqlNewDatabaseSession.NormalizeDirectory(path);
    }

    internal const string DefaultFileFoldersSql = """
        SELECT CONVERT(nvarchar(512), SERVERPROPERTY('InstanceDefaultDataPath')),
               CONVERT(nvarchar(512), SERVERPROPERTY('InstanceDefaultLogPath'));
        """;

    public async Task<(string DataFolder, string LogFolder)> LoadDefaultFileFoldersAsync(CancellationToken cancellationToken = default)
    {
        await using var command = _connection.CreateCommand();
        command.CommandText = DefaultFileFoldersSql;
        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        string? data = null;
        string? log = null;
        if (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            data = reader.IsDBNull(0) ? null : reader.GetString(0);
            log = reader.IsDBNull(1) ? null : reader.GetString(1);
        }

        var dataFolder = string.IsNullOrWhiteSpace(data) ? NewDatabaseDefaults.FallbackPath : SqlNewDatabaseSession.NormalizeDirectory(data);
        return (dataFolder, string.IsNullOrWhiteSpace(log) ? dataFolder : SqlNewDatabaseSession.NormalizeDirectory(log));
    }

    public Task<IReadOnlyList<ServerFileSystemEntry>?> ListDirectoryAsync(string path, CancellationToken cancellationToken = default) =>
        SqlServerDirectory.ListAsync(_connection, path, cancellationToken);

    public async Task<IReadOnlyList<string>> ListDatabasesAsync(CancellationToken cancellationToken = default)
    {
        await using var command = _connection.CreateCommand();
        command.CommandText = "SELECT name FROM sys.databases WHERE database_id > 4 ORDER BY name;";
        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        var names = new List<string>();
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
            names.Add(reader.GetString(0));
        return names;
    }

    internal const string BackupHistoryDatabasesSql = """
        SELECT DISTINCT bs.database_name
        FROM msdb.dbo.backupset bs
        JOIN msdb.dbo.backupmediafamily bmf ON bmf.media_set_id = bs.media_set_id
        WHERE bmf.device_type IN (2, 102)
          AND bmf.family_sequence_number = 1
          AND NULLIF(bmf.physical_device_name, N'') IS NOT NULL
          AND bs.database_name IS NOT NULL
        ORDER BY bs.database_name;
        """;

    internal const string BackupHistorySetsSql = """
        SELECT bs.backup_set_id, bs.name, bs.type, bs.server_name, bs.database_name, bs.position,
               bs.first_lsn, bs.last_lsn, bs.checkpoint_lsn, bs.database_backup_lsn,
               bs.backup_start_date, bs.backup_finish_date, bs.backup_size, bs.user_name, bs.expiration_date,
               bmf.physical_device_name
        FROM msdb.dbo.backupset bs
        JOIN msdb.dbo.backupmediafamily bmf ON bmf.media_set_id = bs.media_set_id
        WHERE bs.database_name = @db
          AND bmf.device_type IN (2, 102)
          AND bmf.family_sequence_number = 1
          AND NULLIF(bmf.physical_device_name, N'') IS NOT NULL
        ORDER BY bs.backup_finish_date, bs.position;
        """;

    public async Task<IReadOnlyList<string>> ListBackupHistoryDatabasesAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            await using var command = _connection.CreateCommand();
            command.CommandText = BackupHistoryDatabasesSql;
            await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
            var names = new List<string>();
            while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
                names.Add(reader.GetString(0));
            return names;
        }
        catch (SqlException error) when (error.Number is 229 or 262 or 916)
        {
            // Logins without read access to msdb backup history can still restore from Device.
            return [];
        }
    }

    public async Task<IReadOnlyList<RestoreBackupSet>> ReadBackupHistoryAsync(string databaseName,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(databaseName);
        await using var command = _connection.CreateCommand();
        command.CommandText = BackupHistorySetsSql;
        command.Parameters.AddWithValue("@db", databaseName);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        var sets = new List<RestoreBackupSet>();
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            sets.Add(new RestoreBackupSet(
                DevicePath: Value("physical_device_name") as string ?? string.Empty,
                Position: Convert.ToInt32(Value("position") ?? 1, CultureInfo.InvariantCulture),
                Name: Value("name") as string,
                Type: RestorePlan.ParseHistoryBackupType(Value("type") as string),
                ServerName: Value("server_name") as string ?? string.Empty,
                DatabaseName: Value("database_name") as string ?? databaseName,
                FirstLsn: Lsn("first_lsn"),
                LastLsn: Lsn("last_lsn"),
                CheckpointLsn: Lsn("checkpoint_lsn"),
                DatabaseBackupLsn: Lsn("database_backup_lsn"),
                StartDate: Value("backup_start_date") as DateTime? ?? default,
                FinishDate: Value("backup_finish_date") as DateTime? ?? default,
                Size: Convert.ToInt64(Value("backup_size") ?? 0L, CultureInfo.InvariantCulture),
                UserName: Value("user_name") as string ?? string.Empty,
                Expiration: Value("expiration_date") as DateTime?));
        }

        return sets;

        object? Value(string column)
        {
            var ordinal = reader.GetOrdinal(column);
            return reader.IsDBNull(ordinal) ? null : reader.GetValue(ordinal);
        }

        decimal Lsn(string column) => Convert.ToDecimal(Value(column) ?? 0m, CultureInfo.InvariantCulture);
    }

    public async Task<IReadOnlyList<RestoreBackupSet>> ReadBackupSetsAsync(string devicePath,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(devicePath);
        await using var command = _connection.CreateCommand();
        command.CommandText = RestorePlan.BuildHeaderOnlyStatement(devicePath);
        command.CommandTimeout = 0;
        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        var sets = new List<RestoreBackupSet>();
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            sets.Add(new RestoreBackupSet(
                DevicePath: devicePath,
                Position: Convert.ToInt32(Value("Position") ?? 1, CultureInfo.InvariantCulture),
                Name: Value("BackupName") as string,
                Type: (RestoreBackupType)Convert.ToInt32(Value("BackupType") ?? 1, CultureInfo.InvariantCulture),
                ServerName: Value("ServerName") as string ?? string.Empty,
                DatabaseName: Value("DatabaseName") as string ?? string.Empty,
                FirstLsn: Lsn("FirstLSN"),
                LastLsn: Lsn("LastLSN"),
                CheckpointLsn: Lsn("CheckpointLSN"),
                DatabaseBackupLsn: Lsn("DatabaseBackupLSN"),
                StartDate: Value("BackupStartDate") as DateTime? ?? default,
                FinishDate: Value("BackupFinishDate") as DateTime? ?? default,
                Size: Convert.ToInt64(Value("BackupSize") ?? 0L, CultureInfo.InvariantCulture),
                UserName: Value("UserName") as string ?? string.Empty,
                Expiration: Value("ExpirationDate") as DateTime?));
        }

        return sets;

        object? Value(string column)
        {
            var ordinal = reader.GetOrdinal(column);
            return reader.IsDBNull(ordinal) ? null : reader.GetValue(ordinal);
        }

        decimal Lsn(string column) => Convert.ToDecimal(Value(column) ?? 0m, CultureInfo.InvariantCulture);
    }

    public async Task<IReadOnlyList<RestoreBackupFile>> ReadFileListAsync(RestoreBackupSet set,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(set);
        await using var command = _connection.CreateCommand();
        command.CommandText = RestorePlan.BuildFileListOnlyStatement(set.DevicePath, set.Position);
        command.CommandTimeout = 0;
        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        var files = new List<RestoreBackupFile>();
        var logical = reader.GetOrdinal("LogicalName");
        var physical = reader.GetOrdinal("PhysicalName");
        var type = reader.GetOrdinal("Type");
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            var typeText = reader.IsDBNull(type) ? "D" : reader.GetString(type);
            files.Add(new RestoreBackupFile(reader.GetString(logical), typeText.Length > 0 ? typeText[0] : 'D',
                reader.IsDBNull(physical) ? string.Empty : reader.GetString(physical)));
        }

        return files;
    }

    /// <summary>Runs RESTORE VERIFYONLY; a server error marks the set invalid and keeps its message.</summary>
    public async Task<RestoreVerifyResult> VerifyAsync(RestoreBackupSet set, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(set);
        await using var command = _connection.CreateCommand();
        command.CommandText = RestorePlan.BuildVerifyStatement(set);
        command.CommandTimeout = 0;
        string? message = null;
        void OnInfo(object? sender, SqlInfoMessageEventArgs args) => message = args.Message;
        _connection.InfoMessage += OnInfo;
        try
        {
            await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
            return new RestoreVerifyResult(set, true, message);
        }
        catch (SqlException error)
        {
            return new RestoreVerifyResult(set, false, error.Message);
        }
        finally
        {
            _connection.InfoMessage -= OnInfo;
        }
    }

    /// <summary>Runs the RESTORE batches in order on the dialog's connection; STATS messages drive
    /// overall progress (P2-012 §7.3). Errors are surfaced as-is.</summary>
    public async Task RestoreAsync(IReadOnlyList<string> batches, IProgress<int> progress,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(batches);
        ArgumentNullException.ThrowIfNull(progress);
        var step = 0;
        void OnInfo(object? sender, SqlInfoMessageEventArgs args)
        {
            foreach (SqlError error in args.Errors)
            {
                if (RestorePlan.ParseStatsPercent(error.Message) is { } percent)
                    progress.Report(RestorePlan.OverallPercent(step, batches.Count, percent));
            }
        }

        _connection.InfoMessage += OnInfo;
        try
        {
            for (; step < batches.Count; step++)
            {
                await using var command = _connection.CreateCommand();
                command.CommandText = batches[step];
                command.CommandTimeout = 0;
                await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
                progress.Report(RestorePlan.OverallPercent(step + 1, batches.Count, 0));
            }
        }
        finally
        {
            _connection.InfoMessage -= OnInfo;
        }
    }

    public ValueTask DisposeAsync() => _connection.DisposeAsync();
}
