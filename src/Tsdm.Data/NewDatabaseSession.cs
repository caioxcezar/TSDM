using System.Data;
using System.Globalization;
using System.Text;
using System.Xml.Linq;
using Microsoft.Data.SqlClient;
using Tsdm.Core;

namespace Tsdm.Data;

/// <summary>Dedicated SqlClient session for the New Database task dialog (DLG-005 §7, §9).</summary>
public sealed class SqlNewDatabaseSession(SqlConnection connection) : INewDatabaseSession
{
    internal const string DefaultsSql = """
        SELECT name, type_desc, size, growth, is_percent_growth, max_size
        FROM sys.master_files
        WHERE database_id = DB_ID('model')
        ORDER BY file_id;

        SELECT CONVERT(nvarchar(512), SERVERPROPERTY('InstanceDefaultDataPath')),
               CONVERT(nvarchar(512), SERVERPROPERTY('InstanceDefaultLogPath'));

        SELECT recovery_model_desc, compatibility_level, collation_name
        FROM sys.databases
        WHERE name = 'model';
        """;

    private readonly SqlConnection _connection = connection ?? throw new ArgumentNullException(nameof(connection));

    public async Task<NewDatabaseDefaults> LoadDefaultsAsync(CancellationToken cancellationToken = default)
    {
        await using var command = _connection.CreateCommand();
        command.CommandText = DefaultsSql;
        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);

        NewDatabaseFileDefaults? primaryData = null;
        NewDatabaseFileDefaults? logFile = null;

        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            var typeDesc = reader.IsDBNull(1) ? string.Empty : reader.GetString(1);
            var sizePages = reader.IsDBNull(2) ? 1024 : Convert.ToInt32(reader.GetValue(2), CultureInfo.InvariantCulture);
            var growthRaw = reader.IsDBNull(3) ? 8192 : Convert.ToInt32(reader.GetValue(3), CultureInfo.InvariantCulture);
            var isPercent = !reader.IsDBNull(4) && Convert.ToBoolean(reader.GetValue(4), CultureInfo.InvariantCulture);
            var maxSizeRaw = reader.IsDBNull(5) ? -1 : Convert.ToInt32(reader.GetValue(5), CultureInfo.InvariantCulture);

            var sizeMb = PagesToMb(sizePages);
            var autogrowth = ParseAutogrowth(growthRaw, isPercent, maxSizeRaw);

            if (primaryData is null && string.Equals(typeDesc, "ROWS", StringComparison.OrdinalIgnoreCase))
                primaryData = new NewDatabaseFileDefaults(sizeMb, autogrowth, NewDatabaseDefaults.FallbackPath);
            else if (logFile is null && string.Equals(typeDesc, "LOG", StringComparison.OrdinalIgnoreCase))
                logFile = new NewDatabaseFileDefaults(sizeMb, autogrowth, NewDatabaseDefaults.FallbackPath);
        }

        var defaultDataPath = NewDatabaseDefaults.FallbackPath;
        var defaultLogPath = NewDatabaseDefaults.FallbackPath;
        if (await reader.NextResultAsync(cancellationToken).ConfigureAwait(false) &&
            await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            var dataPath = ReadPath(reader, 0);
            var logPath = ReadPath(reader, 1);
            if (!string.IsNullOrWhiteSpace(dataPath))
                defaultDataPath = NormalizeDirectory(dataPath);
            defaultLogPath = !string.IsNullOrWhiteSpace(logPath)
                ? NormalizeDirectory(logPath)
                : defaultDataPath;
        }

        var recoveryModel = NewDatabaseDefaults.Fallback.ModelRecoveryModel;
        var compatibilityLevel = NewDatabaseDefaults.Fallback.ModelCompatibilityLevel;
        var collationName = NewDatabaseDefaults.Fallback.ModelCollation;
        if (await reader.NextResultAsync(cancellationToken).ConfigureAwait(false) &&
            await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            if (!reader.IsDBNull(0))
                recoveryModel = reader.GetString(0);
            if (!reader.IsDBNull(1))
                compatibilityLevel = Convert.ToInt32(reader.GetValue(1), CultureInfo.InvariantCulture);
            if (!reader.IsDBNull(2))
                collationName = reader.GetString(2);
        }

        var resolvedData = (primaryData ?? NewDatabaseDefaults.Fallback.PrimaryData) with { DefaultPath = defaultDataPath };
        var resolvedLog = (logFile ?? NewDatabaseDefaults.Fallback.Log) with { DefaultPath = defaultLogPath };

        return new NewDatabaseDefaults(
            PrimaryData: resolvedData,
            Log: resolvedLog,
            DefaultDataPath: defaultDataPath,
            DefaultLogPath: defaultLogPath,
            ModelRecoveryModel: recoveryModel,
            ModelCompatibilityLevel: compatibilityLevel,
            ModelCollation: collationName);
    }

    public async Task<DatabaseOptionsSnapshot> LoadOptionsAsync(CancellationToken cancellationToken = default)
    {
        var modelSession = new SqlDatabasePropertiesSession(_connection, "model");
        var modelSnapshot = await modelSession.LoadOptionsAsync(cancellationToken).ConfigureAwait(false);
        return NewDatabaseModel.CreateInitialOptionsSnapshot(modelSnapshot);
    }

    public async Task<DatabaseFilegroupsValidationError?> ValidateFilegroupNamesAsync(
        string? collation, bool isContained, IReadOnlyList<string> names, int firstIndexToValidate,
        CancellationToken cancellationToken = default)
    {
        if (names.Count <= 1)
            return null;

        // SQL Server applies its catalog collation to filegroup names. Compare on the server
        // so SQL, Windows, binary and locale-specific sort rules all match CREATE and ALTER.
        const string sql = """
            DECLARE @catalog sysname = CASE WHEN @contained = 1 THEN N'Latin1_General_100_CI_AS_KS_WS_SC'
                ELSE COALESCE(@collation, CONVERT(sysname, SERVERPROPERTY('Collation'))) END;
            DECLARE @catalogName sysname = (SELECT name FROM sys.fn_helpcollations() WHERE name = @catalog);
            IF @catalogName IS NULL
                THROW 50000, 'Unknown database collation.', 1;

            DECLARE @sql nvarchar(max) = REPLACE(N'
                WITH names AS (
                    SELECT n.value(''@index'', ''int'') AS idx,
                           CONVERT(nvarchar(128), n.value(''xs:base64Binary((text())[1])'', ''varbinary(256)'')) COLLATE {catalog} AS name
                    FROM @names.nodes(''/names/name'') AS entries(n)
                )
                SELECT TOP (1) candidate.idx, reserved.matches
                FROM names AS candidate
                CROSS APPLY (VALUES (CASE WHEN candidate.name IN (N''DEFAULT'', N''PRIMARY_LOG'')
                    THEN 1 ELSE 0 END)) AS reserved(matches)
                WHERE candidate.idx >= @first AND (reserved.matches = 1 OR EXISTS (
                    SELECT 1 FROM names AS earlier WHERE earlier.idx < candidate.idx AND earlier.name = candidate.name
                ))
                ORDER BY candidate.idx;', N'{catalog}', @catalogName);
            EXEC sys.sp_executesql @sql, N'@names xml, @first int', @names, @first;
            """;

        // Encode the UTF-16 values so XML escaping and newline normalization cannot change a name.
        var payload = new XElement("names", names.Select((name, index) =>
            new XElement("name", new XAttribute("index", index), Convert.ToBase64String(Encoding.Unicode.GetBytes(name)))));

        await using var command = _connection.CreateCommand();
        command.CommandText = sql;
        command.Parameters.Add("@collation", SqlDbType.NVarChar, 128).Value = (object?)collation ?? DBNull.Value;
        command.Parameters.Add("@contained", SqlDbType.Bit).Value = isContained;
        command.Parameters.Add("@names", SqlDbType.Xml).Value = payload.ToString(SaveOptions.DisableFormatting);
        command.Parameters.Add("@first", SqlDbType.Int).Value = firstIndexToValidate;

        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        if (!await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
            return null;

        var index = reader.GetInt32(0);
        var kind = reader.GetInt32(1) == 1
            ? DatabaseFilegroupsValidationErrorKind.ReservedName
            : DatabaseFilegroupsValidationErrorKind.DuplicateName;
        return new DatabaseFilegroupsValidationError(kind, index, names[index]);
    }

    public async Task<bool> CanSetReadOnlyAfterOwnerChangeAsync(string owner, CancellationToken cancellationToken = default)
    {
        await using var command = _connection.CreateCommand();
        command.CommandText = """
            SELECT CONVERT(bit, CASE WHEN SUSER_SID(@owner) = SUSER_SID()
                OR HAS_PERMS_BY_NAME(NULL, NULL, 'ALTER ANY DATABASE') = 1
                OR IS_SRVROLEMEMBER('dbcreator') = 1 THEN 1 ELSE 0 END);
            """;
        command.Parameters.Add("@owner", SqlDbType.NVarChar, -1).Value = owner;
        return await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false) is true;
    }

    public async Task CreateDatabaseAsync(IReadOnlyList<string> batches, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(batches);

        // DLG-005 §7.4: CREATE DATABASE must execute in autocommit mode (never inside a transaction).
        var databaseCreated = false;
        foreach (var batch in batches)
        {
            if (string.IsNullOrWhiteSpace(batch))
                continue;
            try
            {
                await using var command = _connection.CreateCommand();
                command.CommandText = batch;
                await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
                databaseCreated = true;
            }
            catch (Exception ex) when (databaseCreated)
            {
                throw new NewDatabasePartialCreateException(ex);
            }
        }
    }

    public Task<IReadOnlyList<ServerFileSystemEntry>?> ListDirectoryAsync(string path, CancellationToken cancellationToken = default) =>
        SqlServerDirectory.ListAsync(_connection, path, cancellationToken);

    public ValueTask DisposeAsync() => _connection.DisposeAsync();

    internal static int PagesToMb(int pages) =>
        Math.Max(1, (int)(((long)pages + 127L) / 128L));

    internal static DatabaseFileAutogrowth ParseAutogrowth(int growthRaw, bool isPercent, int maxSizeRaw)
    {
        int? maxSizeMb = maxSizeRaw switch
        {
            < 0 => null,
            0 => 0,
            _ => PagesToMb(maxSizeRaw)
        };

        if (growthRaw <= 0 || maxSizeRaw == 0)
            return new DatabaseFileAutogrowth(Enabled: false, IsPercent: isPercent, GrowthValue: 0, MaxSizeMb: maxSizeMb == 0 ? null : maxSizeMb);

        var value = isPercent ? growthRaw : PagesToMb(growthRaw);
        return new DatabaseFileAutogrowth(Enabled: true, IsPercent: isPercent, GrowthValue: value, MaxSizeMb: maxSizeMb);
    }

    internal static string NormalizeDirectory(string path)
    {
        var trimmed = path.Trim();
        if (trimmed.Length <= 1)
            return trimmed;
        if (trimmed.Length == 3 && trimmed[1] == ':' && (trimmed[2] == '\\' || trimmed[2] == '/'))
            return trimmed;
        return trimmed.TrimEnd('/', '\\');
    }

    private static string? ReadPath(SqlDataReader reader, int ordinal) =>
        reader.IsDBNull(ordinal) ? null : reader.GetString(ordinal);
}
