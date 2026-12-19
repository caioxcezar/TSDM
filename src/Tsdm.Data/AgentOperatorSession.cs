using System.Data;
using System.Globalization;
using Microsoft.Data.SqlClient;
using Tsdm.Core;

namespace Tsdm.Data;

/// <summary>Operator Properties connection (P2-013 §9): reads <c>sysoperators</c>, <c>sysnotifications</c>,
/// <c>sysalerts</c> and <c>sysjobs_view</c>, and saves through the script <see cref="AgentOperators.BuildScript"/> writes.</summary>
public sealed class SqlAgentOperatorSession(SqlConnection connection) : IAgentOperatorSession
{
    internal const string AlertNamesSql = "SELECT name FROM msdb.dbo.sysalerts ORDER BY name;";

    internal const string OperatorSql = """
        SELECT name, enabled, email_address, pager_address, pager_days,
               weekday_pager_start_time, weekday_pager_end_time,
               saturday_pager_start_time, saturday_pager_end_time,
               sunday_pager_start_time, sunday_pager_end_time
        FROM msdb.dbo.sysoperators
        WHERE name = @name;
        SELECT a.name, n.notification_method
        FROM msdb.dbo.sysnotifications AS n
        JOIN msdb.dbo.sysalerts AS a ON a.id = n.alert_id
        JOIN msdb.dbo.sysoperators AS o ON o.id = n.operator_id
        WHERE o.name = @name
        ORDER BY a.name;
        SELECT j.name,
               CASE WHEN j.notify_email_operator_id = o.id AND j.notify_level_email > 0 THEN 1 ELSE 0 END,
               CASE WHEN j.notify_page_operator_id = o.id AND j.notify_level_page > 0 THEN 1 ELSE 0 END
        FROM msdb.dbo.sysjobs_view AS j
        JOIN msdb.dbo.sysoperators AS o ON o.name = @name
        WHERE (j.notify_email_operator_id = o.id AND j.notify_level_email > 0)
           OR (j.notify_page_operator_id = o.id AND j.notify_level_page > 0)
        ORDER BY j.name;
        """;

    private readonly SqlConnection _connection = connection ?? throw new ArgumentNullException(nameof(connection));

    public async Task<IReadOnlyList<string>> LoadAlertNamesAsync(CancellationToken cancellationToken = default)
    {
        await using var command = _connection.CreateCommand();
        command.CommandText = AlertNamesSql;
        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        var names = new List<string>();
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
            names.Add(Text(reader, 0));
        return names;
    }

    public async Task<AgentOperatorDefinition?> LoadOperatorAsync(string name, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        await using var command = _connection.CreateCommand();
        command.CommandText = OperatorSql;
        command.Parameters.Add(new SqlParameter("@name", SqlDbType.NVarChar, 128) { Value = name });
        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        if (!await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
            return null;

        var definition = new AgentOperatorDefinition
        {
            Name = Text(reader, 0),
            Enabled = Number(reader, 1) == 1,
            EmailAddress = Text(reader, 2),
            PagerAddress = Text(reader, 3),
            PagerDays = (AgentPagerDays)Number(reader, 4),
            WeekdayBegin = AgentOperators.FromAgentTime(Number(reader, 5)),
            WeekdayEnd = AgentOperators.FromAgentTime(Number(reader, 6)),
            SaturdayBegin = AgentOperators.FromAgentTime(Number(reader, 7)),
            SaturdayEnd = AgentOperators.FromAgentTime(Number(reader, 8)),
            SundayBegin = AgentOperators.FromAgentTime(Number(reader, 9)),
            SundayEnd = AgentOperators.FromAgentTime(Number(reader, 10))
        };

        await reader.NextResultAsync(cancellationToken).ConfigureAwait(false);
        var alerts = new List<AgentOperatorNotification>();
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            var method = Number(reader, 1);
            alerts.Add(new(Text(reader, 0), (method & 1) != 0, (method & 2) != 0));
        }

        await reader.NextResultAsync(cancellationToken).ConfigureAwait(false);
        var jobs = new List<AgentOperatorNotification>();
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
            jobs.Add(new(Text(reader, 0), Number(reader, 1) == 1, Number(reader, 2) == 1));
        return definition with { AlertNotifications = alerts, JobNotifications = jobs };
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

    private static string Text(SqlDataReader reader, int ordinal) =>
        reader.IsDBNull(ordinal) ? string.Empty : Convert.ToString(reader.GetValue(ordinal), CultureInfo.InvariantCulture) ?? string.Empty;

    private static int Number(SqlDataReader reader, int ordinal) =>
        reader.IsDBNull(ordinal) ? 0 : Convert.ToInt32(reader.GetValue(ordinal), CultureInfo.InvariantCulture);
}
