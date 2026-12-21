namespace Tsdm.Core;

public enum ObjectExplorerNodeKind
{
    Unknown,
    Server,
    DisconnectedServer,
    Folder,
    FilteredFolder,
    Database,
    SystemDatabase,
    DatabaseSnapshot,
    OfflineDatabase,
    RestoringDatabase,
    DatabaseWarning,
    ReadOnlyDatabase,
    SingleUserDatabase,
    Table,
    SystemTable,
    TemporalTable,
    ExternalTable,
    GraphTable,
    Column,
    PrimaryKeyColumn,
    ForeignKeyColumn,
    ComputedColumn,
    PrimaryKey,
    UniqueKey,
    ForeignKey,
    CheckConstraint,
    DefaultConstraint,
    Trigger,
    DisabledTrigger,
    Index,
    ClusteredIndex,
    ColumnStoreIndex,
    DisabledIndex,
    Statistics,
    View,
    Synonym,
    StoredProcedure,
    ScalarFunction,
    TableValuedFunction,
    AggregateFunction,
    Parameter,
    OutputParameter,
    DataType,
    TableType,
    Sequence,
    Schema,
    User,
    DisabledUser,
    Role,
    ApplicationRole,
    Login,
    DisabledLogin,
    Credential,
    LinkedServer,
    BackupDevice,
    Filegroup,
    Partition,
    RunningEventSession,
    StoppedEventSession,
    ErrorLog,
    Agent,
    StoppedAgent,
    Loading,
    ReturnValue,
    FileTable,
    PartitionScheme,
    PartitionFunction,
    AgentJob,
    EventSession,
    DisabledAgentJob,
    AgentAlert,
    DisabledAgentAlert,
    AgentOperator,
    DisabledAgentOperator,
    AgentProxy,
    DisabledAgentProxy,
    AgentErrorLog,

    /// <summary>A report under a database's Query Store folder (P2-015 §4).</summary>
    QueryStoreReport,
}

/// <summary>State flags used to resolve OE-003 node icons and overlay badges (OE-003 §5, §7; OQ-012).</summary>
[Flags]
public enum ObjectExplorerIconState
{
    None = 0,
    Disconnected = 1 << 0,
    Offline = 1 << 1,
    Warning = 1 << 2,
    Restoring = 1 << 3,
    Snapshot = 1 << 4,
    ReadOnly = 1 << 5,
    SingleUser = 1 << 6,
    System = 1 << 7,
    Disabled = 1 << 8,
    Filtered = 1 << 9,
    PrimaryKey = 1 << 10,
    ForeignKey = 1 << 11,
    Computed = 1 << 12,
    Temporal = 1 << 13,
    External = 1 << 14,
    Graph = 1 << 15,
    FileTable = 1 << 16,
    Clustered = 1 << 17,
    ColumnStore = 1 << 18,
    Running = 1 << 19,
    Stopped = 1 << 20,
    Output = 1 << 21,
    Application = 1 << 22
}

public static class ObjectExplorerIcons
{
    /// <summary>OE-003 §7.4 fallback glyph for unknown node types.</summary>
    public const string FallbackKey = "object";

    private static readonly HashSet<string> KnownKeys = Enum.GetValues<ObjectExplorerNodeKind>()
        .Select(KeyFor)
        .ToHashSet(StringComparer.Ordinal);

    /// <summary>Returns true when <paramref name="iconKey"/> is a recognized OE-003 icon key (including <c>object</c>).</summary>
    public static bool IsKnownKey(string? iconKey) =>
        !string.IsNullOrEmpty(iconKey) && KnownKeys.Contains(iconKey);

    /// <summary>Pure resolver from base node kind and OE-002 state flags to the state-badged node kind
    /// (OE-003 §5, §7.1, §7.2; OQ-012). Badge priority:
    /// disconnected &gt; offline &gt; warning &gt; restoring &gt; snapshot &gt; read-only &gt; single-user &gt; system.</summary>
    public static ObjectExplorerNodeKind ResolveKind(
        ObjectExplorerNodeKind baseKind,
        ObjectExplorerIconState state = ObjectExplorerIconState.None)
    {
        if (!Enum.IsDefined(baseKind) || baseKind == ObjectExplorerNodeKind.Unknown)
            return ObjectExplorerNodeKind.Unknown;

        if (state == ObjectExplorerIconState.None)
            return baseKind;

        return baseKind switch
        {
            ObjectExplorerNodeKind.Server or ObjectExplorerNodeKind.DisconnectedServer =>
                state.HasFlag(ObjectExplorerIconState.Disconnected)
                    ? ObjectExplorerNodeKind.DisconnectedServer
                    : ObjectExplorerNodeKind.Server,

            ObjectExplorerNodeKind.Folder or ObjectExplorerNodeKind.FilteredFolder =>
                state.HasFlag(ObjectExplorerIconState.Filtered)
                    ? ObjectExplorerNodeKind.FilteredFolder
                    : ObjectExplorerNodeKind.Folder,

            ObjectExplorerNodeKind.Database
                or ObjectExplorerNodeKind.SystemDatabase
                or ObjectExplorerNodeKind.DatabaseSnapshot
                or ObjectExplorerNodeKind.OfflineDatabase
                or ObjectExplorerNodeKind.RestoringDatabase
                or ObjectExplorerNodeKind.DatabaseWarning
                or ObjectExplorerNodeKind.ReadOnlyDatabase
                or ObjectExplorerNodeKind.SingleUserDatabase => ResolveDatabaseKind(state),

            ObjectExplorerNodeKind.Table
                or ObjectExplorerNodeKind.SystemTable
                or ObjectExplorerNodeKind.TemporalTable
                or ObjectExplorerNodeKind.ExternalTable
                or ObjectExplorerNodeKind.GraphTable
                or ObjectExplorerNodeKind.FileTable => ResolveTableKind(state),

            ObjectExplorerNodeKind.Column
                or ObjectExplorerNodeKind.PrimaryKeyColumn
                or ObjectExplorerNodeKind.ForeignKeyColumn
                or ObjectExplorerNodeKind.ComputedColumn => ResolveColumnKind(state),

            ObjectExplorerNodeKind.Trigger or ObjectExplorerNodeKind.DisabledTrigger =>
                state.HasFlag(ObjectExplorerIconState.Disabled)
                    ? ObjectExplorerNodeKind.DisabledTrigger
                    : ObjectExplorerNodeKind.Trigger,

            ObjectExplorerNodeKind.Index
                or ObjectExplorerNodeKind.ClusteredIndex
                or ObjectExplorerNodeKind.ColumnStoreIndex
                or ObjectExplorerNodeKind.DisabledIndex => ResolveIndexKind(state),

            ObjectExplorerNodeKind.User or ObjectExplorerNodeKind.DisabledUser =>
                state.HasFlag(ObjectExplorerIconState.Disabled)
                    ? ObjectExplorerNodeKind.DisabledUser
                    : ObjectExplorerNodeKind.User,

            ObjectExplorerNodeKind.Login or ObjectExplorerNodeKind.DisabledLogin =>
                state.HasFlag(ObjectExplorerIconState.Disabled)
                    ? ObjectExplorerNodeKind.DisabledLogin
                    : ObjectExplorerNodeKind.Login,

            ObjectExplorerNodeKind.Role or ObjectExplorerNodeKind.ApplicationRole =>
                state.HasFlag(ObjectExplorerIconState.Application)
                    ? ObjectExplorerNodeKind.ApplicationRole
                    : ObjectExplorerNodeKind.Role,

            ObjectExplorerNodeKind.Parameter or ObjectExplorerNodeKind.OutputParameter =>
                state.HasFlag(ObjectExplorerIconState.Output)
                    ? ObjectExplorerNodeKind.OutputParameter
                    : ObjectExplorerNodeKind.Parameter,

            ObjectExplorerNodeKind.RunningEventSession or ObjectExplorerNodeKind.StoppedEventSession =>
                state.HasFlag(ObjectExplorerIconState.Stopped)
                    ? ObjectExplorerNodeKind.StoppedEventSession
                    : state.HasFlag(ObjectExplorerIconState.Running)
                        ? ObjectExplorerNodeKind.RunningEventSession
                        : baseKind,

            ObjectExplorerNodeKind.Agent or ObjectExplorerNodeKind.StoppedAgent =>
                state.HasFlag(ObjectExplorerIconState.Stopped)
                    ? ObjectExplorerNodeKind.StoppedAgent
                    : ObjectExplorerNodeKind.Agent,

            _ => baseKind
        };
    }

    /// <summary>Resolves a base node kind and state flags to an OE-003 icon key. Unknown node kinds fall back
    /// to <see cref="FallbackKey"/> (<c>object</c>) and emit a warning via <paramref name="logWarning"/> (OE-003 §7.4).</summary>
    public static string ResolveKey(
        ObjectExplorerNodeKind baseKind,
        ObjectExplorerIconState state = ObjectExplorerIconState.None,
        Action<string>? logWarning = null)
    {
        var resolved = ResolveKind(baseKind, state);
        if (resolved == ObjectExplorerNodeKind.Unknown)
        {
            logWarning?.Invoke($"Unknown Object Explorer node kind '{baseKind}'; falling back to '{FallbackKey}' icon.");
            return FallbackKey;
        }

        return KeyFor(resolved);
    }

    private static ObjectExplorerNodeKind ResolveDatabaseKind(ObjectExplorerIconState state)
    {
        if (state.HasFlag(ObjectExplorerIconState.Offline))
            return ObjectExplorerNodeKind.OfflineDatabase;
        if (state.HasFlag(ObjectExplorerIconState.Warning))
            return ObjectExplorerNodeKind.DatabaseWarning;
        if (state.HasFlag(ObjectExplorerIconState.Restoring))
            return ObjectExplorerNodeKind.RestoringDatabase;
        if (state.HasFlag(ObjectExplorerIconState.Snapshot))
            return ObjectExplorerNodeKind.DatabaseSnapshot;
        if (state.HasFlag(ObjectExplorerIconState.ReadOnly))
            return ObjectExplorerNodeKind.ReadOnlyDatabase;
        if (state.HasFlag(ObjectExplorerIconState.SingleUser))
            return ObjectExplorerNodeKind.SingleUserDatabase;
        if (state.HasFlag(ObjectExplorerIconState.System))
            return ObjectExplorerNodeKind.SystemDatabase;
        return ObjectExplorerNodeKind.Database;
    }

    private static ObjectExplorerNodeKind ResolveTableKind(ObjectExplorerIconState state)
    {
        if (state.HasFlag(ObjectExplorerIconState.System))
            return ObjectExplorerNodeKind.SystemTable;
        if (state.HasFlag(ObjectExplorerIconState.FileTable))
            return ObjectExplorerNodeKind.FileTable;
        if (state.HasFlag(ObjectExplorerIconState.External))
            return ObjectExplorerNodeKind.ExternalTable;
        if (state.HasFlag(ObjectExplorerIconState.Graph))
            return ObjectExplorerNodeKind.GraphTable;
        if (state.HasFlag(ObjectExplorerIconState.Temporal))
            return ObjectExplorerNodeKind.TemporalTable;
        return ObjectExplorerNodeKind.Table;
    }

    private static ObjectExplorerNodeKind ResolveColumnKind(ObjectExplorerIconState state)
    {
        if (state.HasFlag(ObjectExplorerIconState.PrimaryKey))
            return ObjectExplorerNodeKind.PrimaryKeyColumn;
        if (state.HasFlag(ObjectExplorerIconState.ForeignKey))
            return ObjectExplorerNodeKind.ForeignKeyColumn;
        if (state.HasFlag(ObjectExplorerIconState.Computed))
            return ObjectExplorerNodeKind.ComputedColumn;
        return ObjectExplorerNodeKind.Column;
    }

    private static ObjectExplorerNodeKind ResolveIndexKind(ObjectExplorerIconState state)
    {
        if (state.HasFlag(ObjectExplorerIconState.Disabled))
            return ObjectExplorerNodeKind.DisabledIndex;
        if (state.HasFlag(ObjectExplorerIconState.ColumnStore))
            return ObjectExplorerNodeKind.ColumnStoreIndex;
        if (state.HasFlag(ObjectExplorerIconState.Clustered))
            return ObjectExplorerNodeKind.ClusteredIndex;
        return ObjectExplorerNodeKind.Index;
    }

    public static string KeyFor(ObjectExplorerNodeKind kind) => kind switch
    {
        ObjectExplorerNodeKind.Server => "server",
        ObjectExplorerNodeKind.DisconnectedServer => "server.disconnected",
        ObjectExplorerNodeKind.Folder => "folder",
        ObjectExplorerNodeKind.FilteredFolder => "folder.filtered",
        ObjectExplorerNodeKind.Database => "database",
        ObjectExplorerNodeKind.SystemDatabase => "database.system",
        ObjectExplorerNodeKind.DatabaseSnapshot => "database.snapshot",
        ObjectExplorerNodeKind.OfflineDatabase => "database.offline",
        ObjectExplorerNodeKind.RestoringDatabase => "database.restoring",
        ObjectExplorerNodeKind.DatabaseWarning => "database.warning",
        ObjectExplorerNodeKind.ReadOnlyDatabase => "database.readonly",
        ObjectExplorerNodeKind.SingleUserDatabase => "database.singleuser",
        ObjectExplorerNodeKind.Table => "table",
        ObjectExplorerNodeKind.SystemTable => "table.system",
        ObjectExplorerNodeKind.TemporalTable => "table.temporal",
        ObjectExplorerNodeKind.ExternalTable => "table.external",
        ObjectExplorerNodeKind.GraphTable => "table.graph",
        ObjectExplorerNodeKind.Column => "column",
        ObjectExplorerNodeKind.PrimaryKeyColumn => "column.pk",
        ObjectExplorerNodeKind.ForeignKeyColumn => "column.fk",
        ObjectExplorerNodeKind.ComputedColumn => "column.computed",
        ObjectExplorerNodeKind.PrimaryKey => "key.primary",
        ObjectExplorerNodeKind.UniqueKey => "key.unique",
        ObjectExplorerNodeKind.ForeignKey => "key.foreign",
        ObjectExplorerNodeKind.CheckConstraint => "constraint.check",
        ObjectExplorerNodeKind.DefaultConstraint => "constraint.default",
        ObjectExplorerNodeKind.Trigger => "trigger",
        ObjectExplorerNodeKind.DisabledTrigger => "trigger.disabled",
        ObjectExplorerNodeKind.Index => "index",
        ObjectExplorerNodeKind.ClusteredIndex => "index.clustered",
        ObjectExplorerNodeKind.ColumnStoreIndex => "index.columnstore",
        ObjectExplorerNodeKind.DisabledIndex => "index.disabled",
        ObjectExplorerNodeKind.Statistics => "statistics",
        ObjectExplorerNodeKind.View => "view",
        ObjectExplorerNodeKind.Synonym => "synonym",
        ObjectExplorerNodeKind.StoredProcedure => "procedure",
        ObjectExplorerNodeKind.ScalarFunction => "function.scalar",
        ObjectExplorerNodeKind.TableValuedFunction => "function.table",
        ObjectExplorerNodeKind.AggregateFunction => "function.aggregate",
        ObjectExplorerNodeKind.Parameter => "parameter",
        ObjectExplorerNodeKind.OutputParameter => "parameter.output",
        ObjectExplorerNodeKind.DataType => "type",
        ObjectExplorerNodeKind.TableType => "type.table",
        ObjectExplorerNodeKind.Sequence => "sequence",
        ObjectExplorerNodeKind.Schema => "schema",
        ObjectExplorerNodeKind.User => "user",
        ObjectExplorerNodeKind.DisabledUser => "user.disabled",
        ObjectExplorerNodeKind.Role => "role",
        ObjectExplorerNodeKind.ApplicationRole => "role.application",
        ObjectExplorerNodeKind.Login => "login",
        ObjectExplorerNodeKind.DisabledLogin => "login.disabled",
        ObjectExplorerNodeKind.Credential => "credential",
        ObjectExplorerNodeKind.LinkedServer => "linkedserver",
        ObjectExplorerNodeKind.BackupDevice => "backupdevice",
        ObjectExplorerNodeKind.Filegroup => "filegroup",
        ObjectExplorerNodeKind.Partition => "partition",
        ObjectExplorerNodeKind.RunningEventSession => "xesession.running",
        ObjectExplorerNodeKind.StoppedEventSession => "xesession.stopped",
        ObjectExplorerNodeKind.ErrorLog => "errorlog",
        ObjectExplorerNodeKind.AgentErrorLog => "errorlog",
        ObjectExplorerNodeKind.QueryStoreReport => "report",
        ObjectExplorerNodeKind.Agent => "agent",
        ObjectExplorerNodeKind.StoppedAgent => "agent.stopped",
        ObjectExplorerNodeKind.Loading => "loading",
        ObjectExplorerNodeKind.ReturnValue => "parameter.output",
        ObjectExplorerNodeKind.FileTable => "table",
        ObjectExplorerNodeKind.PartitionScheme => "partition",
        ObjectExplorerNodeKind.PartitionFunction => "partition",
        ObjectExplorerNodeKind.AgentJob => "agent",
        ObjectExplorerNodeKind.DisabledAgentJob => "agent.stopped",
        ObjectExplorerNodeKind.AgentAlert => "alert",
        ObjectExplorerNodeKind.DisabledAgentAlert => "alert.disabled",
        ObjectExplorerNodeKind.AgentOperator => "user",
        ObjectExplorerNodeKind.DisabledAgentOperator => "user.disabled",
        ObjectExplorerNodeKind.AgentProxy => "proxy",
        ObjectExplorerNodeKind.DisabledAgentProxy => "proxy.disabled",
        _ => "object"
    };
}
