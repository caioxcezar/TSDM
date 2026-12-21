using System.Data;
using System.Globalization;
using Microsoft.Data.SqlClient;
using Tsdm.Core;

namespace Tsdm.Data;

/// <summary>Alert Properties connection (P2-013 §9): reads <c>sysalerts</c>, <c>sysnotifications</c>,
/// <c>sysoperators</c>, <c>sysjobs_view</c> and <c>sys.dm_os_performance_counters</c>, and saves through the
/// script <see cref="AgentAlerts.BuildScript"/> writes.</summary>
public sealed class SqlAgentAlertSession(SqlConnection connection) : IAgentAlertSession
{
    /// <summary>Creating or changing an alert needs sysadmin (<c>sp_add_alert</c>, <c>sp_update_alert</c>).</summary>
    internal const string CanAlterSql = "SELECT CONVERT(int, IS_SRVROLEMEMBER('sysadmin'));";

    internal const string CatalogSql = """
        SELECT name FROM sys.databases ORDER BY name;
        SELECT name FROM msdb.dbo.sysjobs_view ORDER BY name;
        SELECT name FROM msdb.dbo.sysoperators ORDER BY name;
        SELECT DISTINCT RTRIM(object_name), RTRIM(counter_name), RTRIM(instance_name)
        FROM sys.dm_os_performance_counters;
        """;

    internal const string AlertSql = """
        SELECT a.name, a.enabled, a.message_id, a.severity, a.database_name, a.event_description_keyword,
               a.performance_condition, j.name, a.include_event_description, a.notification_message,
               a.delay_between_responses
        FROM msdb.dbo.sysalerts AS a
        LEFT JOIN msdb.dbo.sysjobs_view AS j ON j.job_id = a.job_id
        WHERE a.name = @name;
        SELECT o.name, n.notification_method
        FROM msdb.dbo.sysnotifications AS n
        JOIN msdb.dbo.sysalerts AS a ON a.id = n.alert_id
        JOIN msdb.dbo.sysoperators AS o ON o.id = n.operator_id
        WHERE a.name = @name
        ORDER BY o.name;
        """;

    private readonly SqlConnection _connection = connection ?? throw new ArgumentNullException(nameof(connection));

    internal static async Task<bool> CanAlterAsync(SqlConnection connection, CancellationToken cancellationToken)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = CanAlterSql;
        return Convert.ToInt32(await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false),
            CultureInfo.InvariantCulture) == 1;
    }

    public Task<AgentAlertCatalog> LoadCatalogAsync(CancellationToken cancellationToken = default) =>
        LoadCatalogAsync(_connection, cancellationToken);

    internal static async Task<AgentAlertCatalog> LoadCatalogAsync(SqlConnection connection, CancellationToken cancellationToken)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = CatalogSql;
        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        var databases = await ReadNamesAsync(reader, cancellationToken).ConfigureAwait(false);
        await reader.NextResultAsync(cancellationToken).ConfigureAwait(false);
        var jobs = await ReadNamesAsync(reader, cancellationToken).ConfigureAwait(false);
        await reader.NextResultAsync(cancellationToken).ConfigureAwait(false);
        var operators = await ReadNamesAsync(reader, cancellationToken).ConfigureAwait(false);
        await reader.NextResultAsync(cancellationToken).ConfigureAwait(false);
        var counters = new List<AgentPerformanceCounter>();
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
            counters.Add(new(Text(reader, 0), Text(reader, 1), Text(reader, 2)));
        return new AgentAlertCatalog(databases, jobs, operators, counters);
    }

    public async Task<AgentAlertDefinition?> LoadAlertAsync(string name, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        await using var command = _connection.CreateCommand();
        command.CommandText = AlertSql;
        command.Parameters.Add(new SqlParameter("@name", SqlDbType.NVarChar, 128) { Value = name });
        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        if (!await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
            return null;

        var alert = ReadAlert(reader);

        await reader.NextResultAsync(cancellationToken).ConfigureAwait(false);
        var notifications = new List<AgentAlertNotification>();
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            var method = Number(reader, 1);
            notifications.Add(new(Text(reader, 0), (method & 1) != 0, (method & 2) != 0));
        }
        return alert with { Notifications = notifications };
    }

    internal static AgentAlertDefinition ReadAlert(SqlDataReader reader)
    {
        var messageId = Number(reader, 2);
        var severity = Number(reader, 3);
        var condition = AgentAlerts.ParsePerformanceCondition(reader.IsDBNull(6) ? null : reader.GetString(6));
        var include = Number(reader, 8);
        var delay = Number(reader, 10);
        return new AgentAlertDefinition
        {
            Name = Text(reader, 0),
            Enabled = Number(reader, 1) == 1,
            Type = condition is null ? AgentAlertType.Event : AgentAlertType.PerformanceCondition,
            DatabaseName = reader.IsDBNull(4) || reader.GetString(4).Length == 0 ? null : reader.GetString(4),
            UseErrorNumber = messageId != 0 || severity == 0,
            MessageId = messageId,
            Severity = severity == 0 ? AgentAlerts.MinimumSeverity : severity,
            MessageText = Text(reader, 5),
            PerformanceObject = condition?.Object ?? string.Empty,
            PerformanceCounter = condition?.Counter ?? string.Empty,
            PerformanceInstance = condition?.Instance ?? string.Empty,
            Comparison = condition?.Comparison ?? AgentAlertComparison.RisesAbove,
            Value = condition?.Value ?? 0,
            JobName = reader.IsDBNull(7) ? null : reader.GetString(7),
            IncludeTextInEmail = (include & 1) != 0,
            IncludeTextInPager = (include & 2) != 0,
            NotificationMessage = Text(reader, 9),
            DelayMinutes = delay / 60,
            DelaySeconds = delay % 60
        };
    }

    public async Task ExecuteAsync(string script, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(script);
        if (script.Length == 0)
            return;
        await using var transaction = (SqlTransaction)await _connection.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        await using var command = new SqlCommand(script, _connection, transaction);
        await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
    }

    public ValueTask DisposeAsync() => _connection.DisposeAsync();

    private static async Task<IReadOnlyList<string>> ReadNamesAsync(SqlDataReader reader, CancellationToken cancellationToken)
    {
        var names = new List<string>();
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
            names.Add(Text(reader, 0));
        return names;
    }

    private static string Text(SqlDataReader reader, int ordinal) =>
        reader.IsDBNull(ordinal) ? string.Empty : Convert.ToString(reader.GetValue(ordinal), CultureInfo.InvariantCulture) ?? string.Empty;

    private static int Number(SqlDataReader reader, int ordinal) =>
        reader.IsDBNull(ordinal) ? 0 : Convert.ToInt32(reader.GetValue(ordinal), CultureInfo.InvariantCulture);
}
