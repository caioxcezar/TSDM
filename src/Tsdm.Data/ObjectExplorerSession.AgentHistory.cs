using System.Data;
using System.Globalization;
using System.Text;
using Microsoft.Data.SqlClient;
using Tsdm.Core;

namespace Tsdm.Data;

/// <summary>Job history for the Log File Viewer (P2-013 §4, §9).</summary>
public sealed partial class ObjectExplorerSession
{
    internal const string AgentJobHistorySql = """
        SELECT h.instance_id, j.name, h.step_id, ISNULL(h.step_name, N''), h.run_status, h.run_date, h.run_time,
               h.run_duration, ISNULL(h.server, N''), ISNULL(h.message, N''), h.sql_severity, h.sql_message_id,
               ISNULL(oe.name, N''), ISNULL(op.name, N''), h.retries_attempted
        FROM msdb.dbo.sysjobhistory AS h
        INNER JOIN msdb.dbo.sysjobs_view AS j ON j.job_id = h.job_id
        LEFT JOIN msdb.dbo.sysoperators AS oe ON oe.id = h.operator_id_emailed
        LEFT JOIN msdb.dbo.sysoperators AS op ON op.id = h.operator_id_paged
        WHERE j.name IN ({0})
        ORDER BY h.instance_id;
        """;

    public async Task<IReadOnlyList<AgentJobHistoryEntry>> LoadAgentJobHistoryAsync(
        IReadOnlyList<string> jobNames,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(jobNames);
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (jobNames.Count == 0)
            return [];

        await using var connection = await _openPooled(cancellationToken).ConfigureAwait(false);
        await using var command = connection.CreateCommand();
        var names = new StringBuilder();
        for (var index = 0; index < jobNames.Count; index++)
        {
            var parameter = "@job" + index.ToString(CultureInfo.InvariantCulture);
            names.Append(index == 0 ? "" : ", ").Append(parameter);
            command.Parameters.Add(new SqlParameter(parameter, SqlDbType.NVarChar, 128) { Value = jobNames[index] });
        }
        command.CommandText = string.Format(CultureInfo.InvariantCulture, AgentJobHistorySql, names);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        var rows = new List<AgentJobHistoryEntry>();
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            int Int(int ordinal) => reader.IsDBNull(ordinal) ? 0 : Convert.ToInt32(reader.GetValue(ordinal), CultureInfo.InvariantCulture);
            rows.Add(new AgentJobHistoryEntry(
                InstanceId: Convert.ToInt64(reader.GetValue(0), CultureInfo.InvariantCulture),
                JobName: reader.GetString(1),
                StepId: Int(2),
                StepName: reader.GetString(3),
                RunStatus: Int(4),
                RunAt: AgentJobHistory.FromAgentDateTime(Int(5), Int(6)),
                Duration: AgentJobHistory.FromAgentDuration(Int(7)),
                Server: reader.GetString(8),
                Message: reader.GetString(9),
                SqlSeverity: Int(10),
                SqlMessageId: Int(11),
                OperatorEmailed: reader.GetString(12),
                OperatorPaged: reader.GetString(13),
                RetriesAttempted: Int(14)));
        }
        return rows;
    }
}
