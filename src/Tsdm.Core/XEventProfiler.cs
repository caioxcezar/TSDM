using System.Globalization;
using System.Text;
using System.Xml;
using System.Xml.Linq;

namespace Tsdm.Core;

/// <summary>One of the two XEvent Profiler session templates (P2-014 §4, §7.1–7.2).</summary>
public enum XEventProfilerTemplate
{
    Standard,
    Tsql
}

/// <summary>Server state of an Extended Events session as Object Explorer shows it (P2-014 §11 #7).</summary>
public enum XEventSessionState
{
    /// <summary>The caller lacks the permission to read the running sessions.</summary>
    Unknown,
    NotCreated,
    Stopped,
    Running
}

/// <summary>Definition of one XEvent Profiler session (P2-014 §7.1–7.2, §9; OQ-047 best guess).</summary>
public sealed record XEventProfilerSessionDefinition(
    XEventProfilerTemplate Template,
    string NodeText,
    string LabelKey,
    string SessionName,
    IReadOnlyList<string> Events,
    IReadOnlyList<string> DefaultColumns);

/// <summary>One captured event: its name, timestamp and every data and action field (P2-014 §4).</summary>
public sealed record XEventRecord(
    long Sequence,
    string Name,
    DateTime Timestamp,
    IReadOnlyList<KeyValuePair<string, string>> Fields)
{
    /// <summary>Returns the display value of <paramref name="column"/>, or an empty string.</summary>
    public string GetValue(string column)
    {
        if (string.Equals(column, XEventProfiler.NameColumn, StringComparison.Ordinal))
            return Name;
        if (string.Equals(column, XEventProfiler.TimestampColumn, StringComparison.Ordinal))
            return Timestamp.ToString("yyyy-MM-dd HH:mm:ss.fffffff", CultureInfo.InvariantCulture);
        foreach (var field in Fields)
        {
            if (string.Equals(field.Key, column, StringComparison.Ordinal))
                return field.Value;
        }
        return string.Empty;
    }
}

/// <summary>New events read from a session's ring buffer since the last poll (P2-014 §9 fallback).</summary>
/// <param name="LastSequence">Number of the newest event the server returned; the next poll continues after it.</param>
/// <param name="Missed">Events that left the ring buffer after the last poll without being returned.</param>
/// <param name="Waiting">Newer events still in the ring buffer that the server left out of its truncated XML.</param>
public sealed record XEventPollResult(bool IsRunning, IReadOnlyList<XEventRecord> Events, long LastSequence,
    long Missed = 0, long Waiting = 0);

/// <summary>XEvent Profiler sessions, their SQL and the ring-buffer event reader (P2-014).</summary>
public static class XEventProfiler
{
    public const string NameColumn = "name";
    public const string TimestampColumn = "timestamp";

    /// <summary>P2-014 §7.1 †: session names of the two templates.</summary>
    public const string StandardSessionName = "QuickSessionStandard";
    public const string TsqlSessionName = "QuickSessionTSQL";

    /// <summary>P2-014 §9 † (OQ-047): ring-buffer event cap used by the polling transport.</summary>
    public const int RingBufferMaxEvents = 1000;

    /// <summary>P2-014 §9 † (OQ-047): polling interval of the ring-buffer transport.</summary>
    public static readonly TimeSpan PollInterval = TimeSpan.FromSeconds(1);

    /// <summary>P2-014 §7.5 †: most recent events kept by the viewer.</summary>
    public const int DefaultCapacity = 100_000;

    /// <summary>Comment carried by the poll query so its own batch event is not shown.</summary>
    public const string PollMarker = "TSDM XEvent Profiler poll";

    /// <summary>P2-014 §7.4: closing the viewer stops the session (DLG-010 XEvent Profiler option, on).</summary>
    public const bool DefaultStopSessionWhenViewerClosed = true;

    private static readonly string[] CommonActions =
    [
        "sqlserver.client_app_name",
        "sqlserver.database_name",
        "sqlserver.server_principal_name",
        "sqlserver.session_id"
    ];

    public static IReadOnlyList<XEventProfilerSessionDefinition> Sessions { get; } =
    [
        new(XEventProfilerTemplate.Standard, "Standard", "XEventProfilerStandard", StandardSessionName,
            ["sqlserver.sql_batch_completed", "sqlserver.rpc_completed", "sqlserver.login",
                "sqlserver.logout", "sqlserver.attention", "sqlserver.existing_connection"],
            [NameColumn, TimestampColumn, "batch_text", "client_app_name", "duration", "cpu_time", "session_id"]),
        new(XEventProfilerTemplate.Tsql, "TSQL", "XEventProfilerTsql", TsqlSessionName,
            ["sqlserver.sql_batch_starting", "sqlserver.rpc_starting"],
            [NameColumn, TimestampColumn, "batch_text", "statement", "client_app_name", "database_name", "session_id"])
    ];

    /// <summary>Returns the profiler definition for an XEvent Profiler ▸ Standard / TSQL node.</summary>
    public static XEventProfilerSessionDefinition? GetDefinition(ObjectExplorerNode? node)
    {
        if (node?.Parent?.FolderKind != ObjectExplorerFolderKind.XEventProfiler)
            return null;
        return Sessions.FirstOrDefault(session =>
            string.Equals(session.SessionName, node.ObjectName, StringComparison.Ordinal));
    }

    /// <summary>True for an XEvent Profiler ▸ Standard / TSQL node.</summary>
    public static bool IsProfilerSession(ObjectExplorerNode? node) => GetDefinition(node) != null;

    /// <summary>True for a Management ▸ Extended Events ▸ Sessions child.</summary>
    public static bool IsManagementSession(ObjectExplorerNode? node) =>
        node?.Parent?.FolderKind == ObjectExplorerFolderKind.EventSessions && IsSessionKind(node.Kind);

    private static bool IsSessionKind(ObjectExplorerNodeKind kind) => kind is ObjectExplorerNodeKind.RunningEventSession
        or ObjectExplorerNodeKind.StoppedEventSession or ObjectExplorerNodeKind.EventSession;

    /// <summary>Returns the server session name behind a profiler or management session node.</summary>
    public static string? GetSessionName(ObjectExplorerNode? node) =>
        IsProfilerSession(node) || IsManagementSession(node) ? node!.ObjectName : null;

    /// <summary>Running state the node's icon shows, from its kind.</summary>
    public static XEventSessionState GetNodeState(ObjectExplorerNode node)
    {
        ArgumentNullException.ThrowIfNull(node);
        return node.Kind switch
        {
            ObjectExplorerNodeKind.RunningEventSession => XEventSessionState.Running,
            ObjectExplorerNodeKind.StoppedEventSession => XEventSessionState.Stopped,
            _ => XEventSessionState.Unknown
        };
    }

    /// <summary>Stop Session applies unless the node is known to be stopped.</summary>
    public static bool CanStop(ObjectExplorerNode? node) =>
        GetSessionName(node) != null && GetNodeState(node!) != XEventSessionState.Stopped;

    /// <summary>Start Session applies unless the node is known to be running.</summary>
    public static bool CanStart(ObjectExplorerNode? node) =>
        IsManagementSession(node) && GetNodeState(node!) != XEventSessionState.Running;

    /// <summary>Builds the Standard and TSQL children from the server's session states (P2-014 §4).</summary>
    public static IReadOnlyList<ObjectExplorerNodeDescriptor> CreateSessionNodes(
        IReadOnlyDictionary<string, XEventSessionState> states)
    {
        ArgumentNullException.ThrowIfNull(states);
        return Sessions.Select(session =>
        {
            var state = states.TryGetValue(session.SessionName, out var found) ? found : XEventSessionState.NotCreated;
            var kind = state switch
            {
                XEventSessionState.Running => ObjectExplorerNodeKind.RunningEventSession,
                XEventSessionState.Unknown => ObjectExplorerNodeKind.EventSession,
                _ => ObjectExplorerNodeKind.StoppedEventSession
            };
            return new ObjectExplorerNodeDescriptor($"XEventProfiler:{session.SessionName}", session.NodeText, kind,
                LabelKey: session.LabelKey, ObjectName: session.SessionName);
        }).ToArray();
    }

    /// <summary>OE-004 §6.11 (C-XEVENT-SESSION): Stop Session, Launch Session (bold), ---, Refresh.</summary>
    public static List<ObjectExplorerContextMenuItem> BuildProfilerSessionMenu(ObjectExplorerNode node) =>
    [
        StopSessionItem(node),
        ObjectExplorerContextMenuItem.Action("XEventLaunchSession", "XEventLaunchSession", "Launch Session",
            LaunchSessionCommandName, isDefault: true),
        ObjectExplorerContextMenuItem.Separator(),
        ObjectExplorerContextMenuItem.Action("Refresh", "Refresh", "Refresh", "RefreshObjectExplorer")
    ];

    /// <summary>P2-014 §6: Start Session and Stop Session rows of a Management session menu.</summary>
    public static IReadOnlyList<ObjectExplorerContextMenuItem> BuildManagementSessionItems(ObjectExplorerNode node) =>
    [
        ObjectExplorerContextMenuItem.Action("XEventStartSession", "XEventStartSession", "Start Session",
            StartSessionCommandName, isEnabled: CanStart(node)),
        StopSessionItem(node),
        ObjectExplorerContextMenuItem.Separator()
    ];

    public const string LaunchSessionCommandName = "LaunchXEventSession";
    public const string StartSessionCommandName = "StartXEventSession";
    public const string StopSessionCommandName = "StopXEventSession";

    private static ObjectExplorerContextMenuItem StopSessionItem(ObjectExplorerNode node) =>
        ObjectExplorerContextMenuItem.Action("XEventStopSession", "XEventStopSession", "Stop Session",
            StopSessionCommandName, isEnabled: CanStop(node));

    /// <summary>Quotes an event session name as a bracketed identifier.</summary>
    public static string QuoteName(string name)
    {
        ArgumentException.ThrowIfNullOrEmpty(name);
        return "[" + name.Replace("]", "]]", StringComparison.Ordinal) + "]";
    }

    /// <summary>P2-014 §9: <c>ALTER EVENT SESSION … STATE = START | STOP</c>.</summary>
    public static string BuildStateSql(string sessionName, bool start) =>
        $"ALTER EVENT SESSION {QuoteName(sessionName)} ON SERVER STATE = {(start ? "START" : "STOP")};";

    /// <summary>The ring-buffer target the polling transport reads (P2-014 §9 †, OQ-047).</summary>
    public static string RingBufferTargetSql { get; } = string.Create(CultureInfo.InvariantCulture,
        $"package0.ring_buffer (SET max_events_limit = {RingBufferMaxEvents})");

    /// <summary>P2-014 §9: <c>CREATE EVENT SESSION</c> for a profiler template, with no file target.</summary>
    public static string BuildCreateSql(XEventProfilerSessionDefinition definition)
    {
        ArgumentNullException.ThrowIfNull(definition);
        var actions = string.Join(", ", CommonActions);
        var builder = new StringBuilder();
        builder.Append("CREATE EVENT SESSION ").Append(QuoteName(definition.SessionName)).Append(" ON SERVER");
        for (var i = 0; i < definition.Events.Count; i++)
        {
            builder.Append(i == 0 ? "\n  " : ",\n  ")
                .Append("ADD EVENT ").Append(definition.Events[i]).Append(" (ACTION (").Append(actions).Append("))");
        }
        builder.Append("\n  ADD TARGET ").Append(RingBufferTargetSql)
            .Append("\nWITH (MAX_DISPATCH_LATENCY = 1 SECONDS, EVENT_RETENTION_MODE = ALLOW_SINGLE_EVENT_LOSS,")
            .Append(" MEMORY_PARTITION_MODE = NONE, TRACK_CAUSALITY = OFF, STARTUP_STATE = OFF);");
        return builder.ToString();
    }

    /// <summary>Launch Session (P2-014 §7.1): creates the session if missing, adds the ring buffer
    /// the viewer reads when an existing session lacks it, and starts the session if stopped.</summary>
    public static string BuildLaunchSql(XEventProfilerSessionDefinition definition)
    {
        ArgumentNullException.ThrowIfNull(definition);
        var name = definition.SessionName.Replace("'", "''", StringComparison.Ordinal);
        var quoted = QuoteName(definition.SessionName);
        return $"""
            DECLARE @running bit = CASE WHEN EXISTS (SELECT 1 FROM sys.dm_xe_sessions WHERE name = N'{name}') THEN 1 ELSE 0 END;
            IF NOT EXISTS (SELECT 1 FROM sys.server_event_sessions WHERE name = N'{name}')
            BEGIN
            {BuildCreateSql(definition)}
            END
            ELSE IF NOT EXISTS (SELECT 1 FROM sys.server_event_session_targets AS t
                JOIN sys.server_event_sessions AS s ON s.event_session_id = t.event_session_id
                WHERE s.name = N'{name}' AND t.name = N'ring_buffer')
            BEGIN
                IF @running = 1 ALTER EVENT SESSION {quoted} ON SERVER STATE = STOP;
                SET @running = 0;
                ALTER EVENT SESSION {quoted} ON SERVER ADD TARGET {RingBufferTargetSql};
            END;
            IF @running = 0 ALTER EVENT SESSION {quoted} ON SERVER STATE = START;
            """;
    }

    /// <summary>Reads the running state of <paramref name="sessionNames"/>; the running list needs
    /// VIEW SERVER STATE (VIEW SERVER PERFORMANCE STATE from version 16), otherwise state is NULL.</summary>
    public const string SessionStatesSql = """
        IF HAS_PERMS_BY_NAME(NULL, NULL, CASE WHEN CONVERT(int, SERVERPROPERTY('ProductMajorVersion')) >= 16
            THEN 'VIEW SERVER PERFORMANCE STATE' ELSE 'VIEW SERVER STATE' END) = 1
        BEGIN
            SELECT s.name, CONVERT(bit, CASE WHEN r.name IS NULL THEN 0 ELSE 1 END)
            FROM sys.server_event_sessions AS s
            LEFT JOIN sys.dm_xe_sessions AS r ON r.name = s.name
            WHERE s.name IN (@standard, @tsql);
        END
        ELSE
        BEGIN
            SELECT name, CONVERT(bit, NULL) FROM sys.server_event_sessions WHERE name IN (@standard, @tsql);
        END;
        """;

    /// <summary>Reads the ring buffer of a running session (P2-014 §9 polling fallback).</summary>
    public const string PollSql = $"""
        /* {PollMarker} */
        SELECT CAST(t.target_data AS nvarchar(max))
        FROM sys.dm_xe_sessions AS s
        JOIN sys.dm_xe_session_targets AS t
            ON t.event_session_address = s.address AND t.target_name = N'ring_buffer'
        WHERE s.name = @name;
        """;

    /// <summary>Parses ring-buffer XML and returns the events after <paramref name="lastSequence"/>.
    /// Events are numbered from the target's running total, so a restarted session starts over.
    /// The server lists events oldest first and leaves the newest out when the XML would exceed 4 MB
    /// (<c>truncated="1"</c>), while <c>eventCount</c> still counts them. Numbering therefore starts from
    /// <c>eventCount</c>, and the last sequence stops at the last event returned, so later polls
    /// return the omitted events once older ones leave the buffer.</summary>
    public static XEventPollResult ParseRingBuffer(string? xml, long lastSequence)
    {
        if (string.IsNullOrWhiteSpace(xml))
            return new XEventPollResult(true, [], lastSequence);

        XElement root;
        try
        {
            root = XElement.Parse(xml);
        }
        catch (XmlException)
        {
            return new XEventPollResult(true, [], lastSequence);
        }

        var events = root.Elements("event").ToArray();
        var buffered = Math.Max(ReadCount(root, "eventCount") ?? 0, events.Length);
        var total = ReadCount(root, "totalEventsProcessed") ?? buffered;
        if (total < lastSequence)
            lastSequence = 0;

        var first = total - buffered + 1;
        var lastReturned = first + events.Length - 1;
        // Events that left the buffer before the first poll were never this reader's to show.
        var missed = lastSequence > 0 ? Math.Max(0, first - lastSequence - 1) : 0;
        var result = new List<XEventRecord>();
        for (var i = 0; i < events.Length; i++)
        {
            var sequence = first + i;
            if (sequence <= lastSequence)
                continue;
            var record = ReadEvent(events[i], sequence);
            if (!IsPollEvent(record))
                result.Add(record);
        }
        var newLast = Math.Max(lastReturned, lastSequence);
        return new XEventPollResult(true, result, newLast, missed, total - newLast);
    }

    private static long? ReadCount(XElement root, string attribute) =>
        long.TryParse((string?)root.Attribute(attribute), NumberStyles.Integer, CultureInfo.InvariantCulture,
            out var count) ? count : null;

    /// <summary>True when any field carries the poll marker. The poll runs with a parameter, so SqlClient
    /// sends it as an <c>sp_executesql</c> RPC and its text lands in <c>statement</c> of <c>rpc_*</c>
    /// events, not in <c>batch_text</c>.</summary>
    private static bool IsPollEvent(XEventRecord record)
    {
        ArgumentNullException.ThrowIfNull(record);
        foreach (var field in record.Fields)
        {
            if (field.Value.Contains(PollMarker, StringComparison.Ordinal))
                return true;
        }
        return false;
    }

    private static XEventRecord ReadEvent(XElement element, long sequence)
    {
        var timestamp = DateTime.TryParse((string?)element.Attribute("timestamp"), CultureInfo.InvariantCulture,
            DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var parsed)
            ? parsed.ToLocalTime() : default;
        var fields = new List<KeyValuePair<string, string>>();
        foreach (var child in element.Elements())
        {
            if (child.Name.LocalName is not ("data" or "action") || (string?)child.Attribute("name") is not { } name)
                continue;
            var text = (string?)child.Element("text");
            var value = string.IsNullOrEmpty(text) ? (string?)child.Element("value") ?? string.Empty : text;
            fields.Add(new(name, value));
        }
        return new XEventRecord(sequence, (string?)element.Attribute("name") ?? string.Empty, timestamp, fields);
    }
}

/// <summary>Bounded list of events the live viewer shows, newest last (P2-014 §7.5).</summary>
public sealed class XEventEventBuffer(int capacity = XEventProfiler.DefaultCapacity)
{
    private readonly List<XEventRecord> _events = [];

    public int Capacity { get; } = capacity > 0 ? capacity : throw new ArgumentOutOfRangeException(nameof(capacity));

    public IReadOnlyList<XEventRecord> Events => _events;

    /// <summary>Events dropped because the buffer was full.</summary>
    public long Dropped { get; private set; }

    public void Append(IEnumerable<XEventRecord> events)
    {
        ArgumentNullException.ThrowIfNull(events);
        _events.AddRange(events);
        var excess = _events.Count - Capacity;
        if (excess > 0)
        {
            _events.RemoveRange(0, excess);
            Dropped += excess;
        }
    }

    public void Clear()
    {
        _events.Clear();
        Dropped = 0;
    }
}
