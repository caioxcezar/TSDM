using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.Runtime.CompilerServices;

namespace Tsdm.Core;

/// <summary>Session and engine facts returned by the DLG-001 §9 connection batch.</summary>
public sealed record ServerFacts(
    string Server,
    string ProductVersion,
    string Login,
    string Database = "",
    string ServerName = "",
    string ProductLevel = "",
    string Edition = "",
    int EngineEdition = 0,
    bool IsSysAdmin = false,
    int Spid = 0,
    bool? AgentXpsEnabled = null,
    bool? DefaultTraceEnabled = null)
{
    public const string DefaultRootFormat = "{0} (SQL Server {1} - {2})";

    /// <summary>OE-002 §7 Engine version: minimum supported SQL Server major version (SQL Server 2017).</summary>
    public const int MinimumSupportedEngineMajorVersion = 14;

    public int? EngineMajorVersion => ParseEngineMajorVersion(ProductVersion);

    /// <summary>True when the server reports a valid major version older than <see cref="MinimumSupportedEngineMajorVersion"/>.</summary>
    public bool IsBelowMinimumSupportedVersion => EngineMajorVersion is < MinimumSupportedEngineMajorVersion;

    public string FormatRootLabel(string? format = null) =>
        string.Format(CultureInfo.InvariantCulture,
            string.IsNullOrEmpty(format) ? DefaultRootFormat : format,
            Server, ProductVersion, Login);

    public static int? ParseEngineMajorVersion(string? version)
    {
        if (string.IsNullOrWhiteSpace(version))
            return null;
        var dot = version.IndexOf('.', StringComparison.Ordinal);
        var majorText = dot >= 0 ? version.AsSpan(0, dot) : version.AsSpan();
        return int.TryParse(majorText, NumberStyles.None, CultureInfo.InvariantCulture, out var major) && major > 0
            ? major
            : null;
    }
}

/// <summary>Describes a child node produced by an Object Explorer metadata loader (OE-001, OE-002).</summary>
public sealed record ObjectExplorerNodeDescriptor(
    string Key,
    string Text,
    ObjectExplorerNodeKind Kind,
    ObjectExplorerFolderKind FolderKind = ObjectExplorerFolderKind.None,
    string? LabelKey = null,
    bool HasLazyChildren = false,
    bool SupportsFiltering = false,
    string? DatabaseName = null,
    string? SchemaName = null,
    string? ObjectName = null,
    int? ObjectId = null,
    IReadOnlyList<ObjectExplorerNodeDescriptor>? StaticChildren = null,
    string? LabelFormatArgument = null,
    string? DefaultLabelFormat = null,
    string? SecondLabelFormatArgument = null,
    bool IsFixedRole = false,
    bool IsIndexStatistic = false);

/// <summary>Metadata connection owned by one Object Explorer server root.</summary>
public interface IObjectExplorerConnection : IAsyncDisposable
{
    ConnectionProfile Profile { get; }
    ServerFacts Facts { get; }

    /// <summary>Re-reads the DLG-001 §9 session facts for Refresh on the server root (OE-001 §7).</summary>
    Task<ServerFacts> RefreshFactsAsync(CancellationToken cancellationToken = default);

    /// <summary>Streams direct children for a lazy node, invoking <paramref name="onChild"/> as each row
    /// arrives so Stop cancels in-flight queries and preserves partial results (OE-001 §7).</summary>
    Task LoadChildrenAsync(
        ObjectExplorerNode node,
        Action<ObjectExplorerNodeDescriptor> onChild,
        CancellationToken cancellationToken = default) =>
        Task.CompletedTask;

    /// <summary>Loads ordered column names for a table or view node without mutating tree expansion (OE-007 §9).</summary>
    async Task<IReadOnlyList<string>> LoadColumnNamesAsync(
        ObjectExplorerNode node,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(node);

        var probe = ObjectExplorerNode.CreateColumnsProbe(node);
        var columns = new List<string>();
        await LoadChildrenAsync(
            probe,
            descriptor =>
            {
                var name = !string.IsNullOrWhiteSpace(descriptor.ObjectName)
                    ? descriptor.ObjectName
                    : descriptor.Key;
                if (!string.IsNullOrWhiteSpace(name))
                    columns.Add(name);
            },
            cancellationToken).ConfigureAwait(false);
        return columns;
    }

    /// <summary>Loads a stored procedure's parameters in declaration order for the Execute Stored Procedure
    /// dialog (OE-004 §6.8).</summary>
    Task<IReadOnlyList<ExecuteProcedureParameter>> LoadProcedureParametersAsync(
        ObjectExplorerNode procedure,
        CancellationToken cancellationToken = default) =>
        throw new NotSupportedException("Reading procedure parameters is not supported by this connection.");

    /// <summary>Reads the optional Object Explorer Details values in <paramref name="columnIds"/> for the
    /// children of <paramref name="folder"/> (OE-008 §9). Columns the connection cannot read stay empty.</summary>
    Task<IReadOnlyList<ObjectExplorerDetailsRow>> LoadDetailsAsync(
        ObjectExplorerNode folder,
        IReadOnlyCollection<string> columnIds,
        CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<ObjectExplorerDetailsRow>>([]);

    /// <summary>Streams matching catalog objects in the named database, or in every accessible database.</summary>
    Task SearchDetailsAsync(
        string? databaseName,
        string pattern,
        Action<ObjectExplorerSearchResult> onResult,
        CancellationToken cancellationToken = default) => Task.CompletedTask;

    /// <summary>Executes the server-side rename statement for <paramref name="target"/> (OE-004 §7.3, §9).</summary>
    Task RenameObjectAsync(
        ObjectExplorerRenameTarget target,
        string newName,
        CancellationToken cancellationToken = default) =>
        throw new NotSupportedException("Renaming objects is not supported by this connection.");

    /// <summary>Runs an index or table-trigger maintenance operation in the target database (OE-004 §9).</summary>
    Task MaintainObjectAsync(
        ObjectExplorerMaintenanceTarget target,
        CancellationToken cancellationToken = default) =>
        throw new NotSupportedException("Object maintenance is not supported by this connection.");

    /// <summary>Takes <paramref name="databaseName"/> offline via <c>ALTER DATABASE ... SET OFFLINE</c>
    /// (OE-004 §6.3.1, §9).</summary>
    Task TakeDatabaseOfflineAsync(
        string databaseName,
        bool dropActiveConnections,
        CancellationToken cancellationToken = default) =>
        throw new NotSupportedException("Taking databases offline is not supported by this connection.");

    /// <summary>Brings <paramref name="databaseName"/> online via <c>ALTER DATABASE ... SET ONLINE</c>
    /// (OE-004 §6.3.1, §9).</summary>
    Task BringDatabaseOnlineAsync(
        string databaseName,
        CancellationToken cancellationToken = default) =>
        throw new NotSupportedException("Bringing databases online is not supported by this connection.");

    /// <summary>Reads the history rows of the given Agent jobs for the Log File Viewer (P2-013 §4, §7.7).</summary>
    Task<IReadOnlyList<AgentJobHistoryEntry>> LoadAgentJobHistoryAsync(
        IReadOnlyList<string> jobNames,
        CancellationToken cancellationToken = default) =>
        throw new NotSupportedException("Agent jobs are not supported by this connection.");

    /// <summary>Lists the steps of Agent job <paramref name="jobName"/> in step order (P2-013 §7.6).</summary>
    Task<IReadOnlyList<AgentJobStep>> LoadAgentJobStepsAsync(
        string jobName,
        CancellationToken cancellationToken = default) =>
        throw new NotSupportedException("Agent jobs are not supported by this connection.");

    /// <summary>Starts Agent job <paramref name="jobName"/>, optionally at <paramref name="stepName"/> (P2-013 §7.6).</summary>
    Task StartAgentJobAsync(
        string jobName,
        string? stepName,
        CancellationToken cancellationToken = default) =>
        throw new NotSupportedException("Agent jobs are not supported by this connection.");

    /// <summary>Stops the running Agent job <paramref name="jobName"/> (P2-013 §6).</summary>
    Task StopAgentJobAsync(
        string jobName,
        CancellationToken cancellationToken = default) =>
        throw new NotSupportedException("Agent jobs are not supported by this connection.");

    /// <summary>Enables or disables Agent job <paramref name="jobName"/> (P2-013 §6, §7.2).</summary>
    Task SetAgentJobEnabledAsync(
        string jobName,
        bool enabled,
        CancellationToken cancellationToken = default) =>
        throw new NotSupportedException("Agent jobs are not supported by this connection.");

    /// <summary>Reads the job's activity in the current Agent session, or null when it has none (P2-013 §7.6).</summary>
    Task<AgentJobActivity?> ReadAgentJobActivityAsync(
        string jobName,
        CancellationToken cancellationToken = default) =>
        throw new NotSupportedException("Agent jobs are not supported by this connection.");

    /// <summary>Reads a job with its steps and schedules for Script Job as (P2-013 #10), or null when it is gone.</summary>
    Task<AgentJobRecord?> LoadAgentJobAsync(
        string jobName,
        CancellationToken cancellationToken = default) =>
        throw new NotSupportedException("Agent jobs are not supported by this connection.");

    /// <summary>Reads every job for the Job Activity Monitor (<c>msdb.dbo.sp_help_job</c>; P2-013 §4).</summary>
    Task<IReadOnlyList<AgentJobActivityRow>> LoadAgentJobActivityAsync(CancellationToken cancellationToken = default) =>
        throw new NotSupportedException("Agent jobs are not supported by this connection.");

    /// <summary>Enables or disables Agent alert <paramref name="alertName"/> (P2-013 §6).</summary>
    Task SetAgentAlertEnabledAsync(
        string alertName,
        bool enabled,
        CancellationToken cancellationToken = default) =>
        throw new NotSupportedException("Agent alerts are not supported by this connection.");

    /// <summary>Lists the archive numbers under <c>SQL Server Agent ▸ Error Logs</c> (P2-013 §4, §9).</summary>
    Task<IReadOnlyList<int>> LoadAgentErrorLogArchivesAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<int>>([0]);

    /// <summary>Reads one SQL Server Agent error log archive (<c>xp_readerrorlog &lt;archive&gt;, 2</c>) (P2-013 §4, §9).</summary>
    Task<IReadOnlyList<AgentErrorLogEntry>> ReadAgentErrorLogAsync(
        int archiveNumber,
        CancellationToken cancellationToken = default) =>
        throw new NotSupportedException("Agent error logs are not supported by this connection.");

    /// <summary>Recycles the current SQL Server Agent error log (<c>msdb.dbo.sp_cycle_agent_errorlog</c>) (P2-013 §6, §9).</summary>
    Task RecycleAgentErrorLogAsync(CancellationToken cancellationToken = default) =>
        throw new NotSupportedException("Agent error logs are not supported by this connection.");
}

public enum ObjectExplorerFolderKind
{
    None,
    Server,
    Databases,
    SystemDatabases,
    DatabaseSnapshots,
    Security,
    ServerObjects,
    Management,
    Database,
    Tables,
    Views,
    Synonyms,
    Programmability,
    Storage,
    DatabaseSecurity,
    SystemTables,
    FileTables,
    ExternalTables,
    GraphTables,
    Table,
    SystemViews,
    View,
    Columns,
    Keys,
    Constraints,
    Triggers,
    Indexes,
    Statistics,
    Logins,
    ServerRoles,
    Credentials,
    StoredProcedures,
    SystemStoredProcedures,
    StoredProcedure,
    Functions,
    TableValuedFunctions,
    ScalarValuedFunctions,
    AggregateFunctions,
    SystemFunctions,
    TableValuedFunction,
    ScalarValuedFunction,
    AggregateFunction,
    Parameters,
    DatabaseTriggers,
    Types,
    Sequences,
    Filegroups,
    PartitionSchemes,
    PartitionFunctions,
    Users,
    Roles,
    DatabaseRoles,
    ApplicationRoles,
    Schemas,
    BackupDevices,
    LinkedServers,
    ServerTriggers,
    ExtendedEvents,
    EventSessions,
    ErrorLogs,

    /// <summary>Per-schema subfolder shown while Group by schema is on (OE-002 §7.5).</summary>
    SchemaGroup,

    SystemDataTypes,
    UserDefinedDataTypes,
    UserDefinedTableTypes,

    /// <summary>Category folder of the static System Data Types list (OE-002 §7.6).</summary>
    SystemDataTypeCategory,

    /// <summary>Category folder of the static System Functions list (OE-002 §7.6).</summary>
    SystemFunctionCategory,

    /// <summary>Server-level XEvent Profiler folder with the Standard and TSQL sessions (P2-014 §4).</summary>
    XEventProfiler,

    /// <summary>SQL Server Agent node and its children (P2-013 §4).</summary>
    Agent,
    Jobs,
    JobActivityMonitor,
    AgentAlerts,
    AgentOperators,
    AgentProxies,

    /// <summary>One Agent subsystem under Proxies, listing the proxies active in it (P2-013 §4). Loaded with Proxies.</summary>
    AgentProxySubsystem,

    /// <summary>Unassigned Proxies under Proxies: proxies active in no subsystem (P2-013 §4). Loaded with Proxies.</summary>
    AgentUnassignedProxies,
    AgentErrorLogs,

    /// <summary>Query Store folder under a database where the store is not OFF (P2-015 §4).</summary>
    QueryStore
}

/// <summary>One node in the Object Explorer tree (OE-001, OE-002).</summary>
public sealed class ObjectExplorerNode : INotifyPropertyChanged
{
    private readonly ObjectExplorerModel? _owner;
    private ObjectExplorerNodeKind _kind;
    private string _baseText;
    private bool _isExpanded;
    private bool _isFiltered;
    private ObjectExplorerFolderFilter? _filter;
    private bool _isLoading;
    private bool _hasCompletedLoad;
    private bool _hasPartialLoad;
    private bool _suppressExpandLoad;
    private long _loadGeneration;
    private long _activeLoadId;
    private CancellationTokenSource? _activeLoadCts;
    private ObjectExplorerModel.RefreshRestoreState? _pendingRestore;
    private bool _overflowed;
    private bool _isBelowMinimumSupportedVersion;
    private bool _hideSystemObjects;

    internal ObjectExplorerNode(
        ObjectExplorerModel? owner,
        ObjectExplorerNode? parent,
        IObjectExplorerConnection? connection,
        ObjectExplorerNodeKind kind,
        ObjectExplorerFolderKind folderKind,
        string nodeKey,
        string text,
        string? labelKey = null,
        bool hasLazyChildren = false,
        bool supportsFiltering = false,
        bool isExpanded = false,
        string? databaseName = null,
        string? schemaName = null,
        string? objectName = null,
        int? objectId = null,
        string? labelFormatArgument = null,
        string? defaultLabelFormat = null,
        string? secondLabelFormatArgument = null,
        bool isFixedRole = false,
        bool isIndexStatistic = false,
        bool hideSystemObjects = false)
    {
        _owner = owner;
        Parent = parent;
        Connection = connection;
        _kind = kind;
        FolderKind = folderKind;
        NodeKey = nodeKey;
        _baseText = text;
        LabelKey = labelKey;
        LabelFormatArgument = labelFormatArgument;
        SecondLabelFormatArgument = secondLabelFormatArgument;
        DefaultLabelFormat = defaultLabelFormat;
        IsFixedRole = isFixedRole;
        IsIndexStatistic = isIndexStatistic;
        HasLazyChildren = hasLazyChildren;
        SupportsFiltering = supportsFiltering;
        _isExpanded = isExpanded;
        DatabaseName = databaseName;
        SchemaName = schemaName;
        ObjectName = objectName;
        ObjectId = objectId;
        _isBelowMinimumSupportedVersion = connection?.Facts.IsBelowMinimumSupportedVersion == true;
        _hideSystemObjects = hideSystemObjects;
        Children.CollectionChanged += (_, _) => OnPropertyChanged(nameof(ShowExpander));
    }

    internal static ObjectExplorerNode CreateColumnsProbe(ObjectExplorerNode parent)
    {
        ArgumentNullException.ThrowIfNull(parent);

        return new ObjectExplorerNode(
            owner: null,
            parent: parent,
            connection: null,
            kind: ObjectExplorerNodeKind.Folder,
            folderKind: ObjectExplorerFolderKind.Columns,
            nodeKey: "Folder:Columns",
            text: "Columns",
            labelKey: "ObjectExplorerColumns",
            hasLazyChildren: true,
            databaseName: parent.DatabaseName,
            schemaName: parent.SchemaName,
            objectName: parent.ObjectName,
            objectId: parent.ObjectId);
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    public ObjectExplorerNode? Parent { get; }

    public ObjectExplorerNode ServerRoot => Parent == null ? this : Parent.ServerRoot;

    public IObjectExplorerConnection? Connection { get; }

    public ObjectExplorerFolderKind FolderKind { get; }

    public string NodeKey { get; private set; }

    public string? LabelKey { get; }

    public string? LabelFormatArgument { get; private set; }

    private string? SecondLabelFormatArgument { get; }

    public string? DefaultLabelFormat { get; }

    public bool HasLazyChildren { get; }

    public bool SupportsFiltering { get; }

    public string? DatabaseName { get; private set; }

    public string? SchemaName { get; }

    public string? ObjectName { get; private set; }

    public int? ObjectId { get; }

    public bool IsFixedRole { get; }

    /// <summary>True for a statistics node that belongs to an index (OE-004 §6.6: Script and Delete disabled).</summary>
    public bool IsIndexStatistic { get; }

    public ObservableCollection<ObjectExplorerNode> Children { get; } = [];

    public ObjectExplorerNodeKind Kind
    {
        get => _kind;
        set
        {
            if (_kind == value)
                return;
            _kind = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(IconKind));
            OnPropertyChanged(nameof(IconKey));
        }
    }

    /// <summary>Resolved node kind factoring in dynamic state flags such as <see cref="IsFiltered"/> (OE-003 §7).</summary>
    public ObjectExplorerNodeKind IconKind => ObjectExplorerIcons.ResolveKind(
        _kind,
        _isFiltered ? ObjectExplorerIconState.Filtered : ObjectExplorerIconState.None);

    /// <summary>Resolved OE-003 icon key for this node; falls back to <c>object</c> for unknown kinds.</summary>
    public string IconKey => ObjectExplorerIcons.ResolveKey(
        _kind,
        _isFiltered ? ObjectExplorerIconState.Filtered : ObjectExplorerIconState.None,
        _owner != null ? _owner.ReportIconWarning : null);

    public string BaseText
    {
        get => _baseText;
        set
        {
            if (string.Equals(_baseText, value, StringComparison.Ordinal))
                return;
            _baseText = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(Text));
        }
    }

    public string Text
    {
        get => FormatDisplayText();
        set => BaseText = value;
    }

    public bool IsExpanded
    {
        get => _isExpanded;
        set
        {
            if (value && !ShowExpander)
                return;
            if (_isExpanded == value)
                return;
            _isExpanded = value;
            OnPropertyChanged();
            if (value && !_suppressExpandLoad)
                _owner?.OnNodeExpanded(this);
        }
    }

    public ObjectExplorerFolderFilter? Filter
    {
        get => _filter;
        set
        {
            var normalized = value is { HasActiveCriteria: true } ? value : null;
            var filterChanged = !Equals(_filter, normalized);
            var filteredChanged = _isFiltered != (normalized != null);
            if (!filterChanged && !filteredChanged)
                return;

            _filter = normalized;
            if (filterChanged)
                OnPropertyChanged();

            if (filteredChanged)
            {
                _isFiltered = normalized != null;
                OnPropertyChanged(nameof(IsFiltered));
                OnPropertyChanged(nameof(Text));
                OnPropertyChanged(nameof(IconKind));
                OnPropertyChanged(nameof(IconKey));
            }

            _owner?.OnNodeFilterChanged(this);
        }
    }

    public bool IsFiltered
    {
        get => _isFiltered;
        set
        {
            if (_isFiltered == value)
                return;
            _isFiltered = value;
            if (!value && _filter != null)
            {
                _filter = null;
                OnPropertyChanged(nameof(Filter));
            }
            OnPropertyChanged();
            OnPropertyChanged(nameof(Text));
            OnPropertyChanged(nameof(IconKind));
            OnPropertyChanged(nameof(IconKey));
            _owner?.OnNodeFilterChanged(this);
        }
    }

    public bool IsLoading
    {
        get => _isLoading;
        private set
        {
            if (_isLoading == value)
                return;
            _isLoading = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(Text));
        }
    }

    public bool HasCompletedLoad
    {
        get => _hasCompletedLoad;
        private set
        {
            if (_hasCompletedLoad == value)
                return;
            _hasCompletedLoad = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(ShowExpander));
        }
    }

    public bool HasPartialLoad
    {
        get => _hasPartialLoad;
        private set => SetField(ref _hasPartialLoad, value);
    }

    /// <summary>Retains the expand arrow until a current load finishes with zero children
    /// (OE-001 §7, OE-002 §7).</summary>
    public bool ShowExpander => Children.Count > 0 || (HasLazyChildren && !HasCompletedLoad);

    internal bool NeedsLoadOnExpand => HasLazyChildren && !HasCompletedLoad && !HasPartialLoad && !IsLoading;

    internal ObjectExplorerModel.RefreshRestoreState? PendingRestore => _pendingRestore;

    internal bool Overflowed
    {
        get => _overflowed;
        set => _overflowed = value;
    }

    public bool IsBelowMinimumSupportedVersion => _isBelowMinimumSupportedVersion;

    /// <summary>Snapshot of the "Hide system objects in Object Explorer" preference captured for this
    /// server root on connect or root refresh (OE-001 §7, DLG-010 §5/§7).</summary>
    public bool HideSystemObjects
    {
        get => _hideSystemObjects;
        internal set => SetField(ref _hideSystemObjects, value);
    }

    public void UpdateServerFacts(ServerFacts facts, string? serverNodeFormat = null)
    {
        ArgumentNullException.ThrowIfNull(facts);
        BaseText = facts.FormatRootLabel(serverNodeFormat);
        Kind = ObjectExplorerNodeKind.Server;
        SetField(ref _isBelowMinimumSupportedVersion, facts.IsBelowMinimumSupportedVersion, nameof(IsBelowMinimumSupportedVersion));
    }

    public void MarkDisconnected() => Kind = ObjectExplorerNodeKind.DisconnectedServer;

    internal void ApplyRename(
        ObjectExplorerRenameTarget target,
        string newName,
        Func<string, string>? localize)
    {
        ArgumentNullException.ThrowIfNull(target);
        ArgumentException.ThrowIfNullOrWhiteSpace(newName);

        NodeKey = ObjectExplorerRenameModel.ComputeRenamedNodeKey(this, target, newName);
        OnPropertyChanged(nameof(NodeKey));

        ObjectName = newName;
        OnPropertyChanged(nameof(ObjectName));

        if (target.Kind == ObjectExplorerRenameKind.Database)
        {
            DatabaseName = newName;
            OnPropertyChanged(nameof(DatabaseName));
        }

        if (LabelKey != null && LabelFormatArgument != null)
        {
            LabelFormatArgument = newName;
            OnPropertyChanged(nameof(LabelFormatArgument));
            var format = ObjectExplorerModel.ResolveText(localize, LabelKey, DefaultLabelFormat ?? "{0}");
            BaseText = string.Format(CultureInfo.InvariantCulture, format, LabelFormatArgument, SecondLabelFormatArgument);
        }
        else if (target.IsSchemaScoped)
        {
            BaseText = Parent?.FolderKind == ObjectExplorerFolderKind.SchemaGroup
                ? newName
                : target.FormatDisplayName(newName);
        }
        else
        {
            BaseText = newName;
        }
    }

    internal void SetExpandedSilently(bool expanded)
    {
        if (_isExpanded == expanded)
            return;
        _suppressExpandLoad = true;
        try
        {
            _isExpanded = expanded;
            OnPropertyChanged(nameof(IsExpanded));
        }
        finally
        {
            _suppressExpandLoad = false;
        }
    }

    internal long BeginLoad(
        out CancellationTokenSource cts,
        out bool hadActiveLoad,
        ObjectExplorerModel.RefreshRestoreState? restore = null)
    {
        hadActiveLoad = CancelActiveLoadInternal(clearPendingRestore: true);
        cts = new CancellationTokenSource();
        var loadId = ++_loadGeneration;
        _activeLoadId = loadId;
        _activeLoadCts = cts;
        _pendingRestore = restore;
        _overflowed = false;
        IsLoading = true;
        return loadId;
    }

    internal bool AcceptsLoad(long loadId) => loadId != 0 && loadId == _activeLoadId;

    internal void CancelActiveToken()
    {
        try
        {
            _activeLoadCts?.Cancel();
        }
        catch (ObjectDisposedException)
        {
            // Token was already disposed while finalizing the load.
        }
    }

    internal bool StopActiveLoad(out bool hasPartialChildren)
    {
        var hadActive = CancelActiveLoadInternal(clearPendingRestore: true);
        IsLoading = false;
        hasPartialChildren = Children.Count > 0;
        if (hadActive && FolderKind != ObjectExplorerFolderKind.Server)
        {
            if (hasPartialChildren)
                HasPartialLoad = true;
            else
                SetExpandedSilently(false);
        }
        return hadActive;
    }

    internal ObjectExplorerModel.RefreshRestoreState? EndLoad(bool completed, bool partial)
    {
        var restore = _pendingRestore;
        _pendingRestore = null;
        _activeLoadId = 0;
        var cts = _activeLoadCts;
        _activeLoadCts = null;
        cts?.Dispose();
        IsLoading = false;
        if (FolderKind != ObjectExplorerFolderKind.Server)
        {
            HasCompletedLoad = completed;
            HasPartialLoad = !completed && partial;
        }
        return restore;
    }

    internal void ResetUnloaded()
    {
        Children.Clear();
        HasCompletedLoad = false;
        HasPartialLoad = false;
        _overflowed = false;
        OnPropertyChanged(nameof(ShowExpander));
    }

    internal void ApplyLocalization(Func<string, string> localize, string? serverNodeFormat)
    {
        if (FolderKind == ObjectExplorerFolderKind.Server && Connection != null)
            BaseText = Connection.Facts.FormatRootLabel(serverNodeFormat);
        else if (LabelKey != null && LabelFormatArgument != null)
        {
            var format = ObjectExplorerModel.ResolveText(localize, LabelKey, DefaultLabelFormat ?? "{0}");
            BaseText = string.Format(CultureInfo.InvariantCulture, format, LabelFormatArgument, SecondLabelFormatArgument);
        }
        else if (LabelKey != null)
            BaseText = ObjectExplorerModel.ResolveText(localize, LabelKey, _baseText);
        else
            OnPropertyChanged(nameof(Text));

        foreach (var child in Children)
            child.ApplyLocalization(localize, serverNodeFormat);
    }

    private bool CancelActiveLoadInternal(bool clearPendingRestore)
    {
        var hadActive = _activeLoadId != 0;
        _activeLoadId = 0;
        if (clearPendingRestore)
            _pendingRestore = null;
        var cts = _activeLoadCts;
        _activeLoadCts = null;
        if (cts != null)
        {
            try
            {
                cts.Cancel();
            }
            catch (ObjectDisposedException)
            {
                // Ignore races when a previous load already disposed the token source.
            }
            cts.Dispose();
        }
        return hadActive;
    }

    private string FormatDisplayText()
    {
        var label = _isFiltered
            ? string.Format(
                CultureInfo.InvariantCulture,
                _owner?.FilteredFormat ?? ObjectExplorerModel.DefaultFilteredFormat,
                _baseText)
            : _baseText;

        if (_isLoading && FolderKind != ObjectExplorerFolderKind.Server)
        {
            return string.Format(
                CultureInfo.InvariantCulture,
                _owner?.ExpandingFormat ?? ObjectExplorerModel.DefaultExpandingFormat,
                label);
        }

        return label;
    }

    private void SetField<T>(ref T field, T value, [CallerMemberName] string? propertyName = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value))
            return;
        field = value;
        OnPropertyChanged(propertyName);
    }

    private void OnPropertyChanged([CallerMemberName] string? propertyName = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
}

/// <summary>State and commands model for the Object Explorer window (OE-001, OE-002).</summary>
public sealed partial class ObjectExplorerModel : INotifyPropertyChanged
{
    public const string DefaultExpandingFormat = "{0} (expanding...)";
    public const string DefaultFilteredFormat = "{0} (filtered)";
    public const string DefaultMoreItemsText = "(more items not shown; apply a filter)";

    /// <summary>OE-001 §7 Lazy loading #5 († / OQ-048): cap per folder before showing the overflow node.</summary>
    public const int DefaultMaxChildrenPerFolder = 65_536;

    private static readonly (ObjectExplorerFolderKind Kind, string LabelKey, string DefaultLabel, bool SupportsFiltering)[] TopLevelFolders =
    [
        (ObjectExplorerFolderKind.Databases, "ObjectExplorerDatabases", "Databases", true),
        (ObjectExplorerFolderKind.Security, "ObjectExplorerSecurity", "Security", false),
        (ObjectExplorerFolderKind.ServerObjects, "ObjectExplorerServerObjects", "Server Objects", false),
        (ObjectExplorerFolderKind.Management, "ObjectExplorerManagement", "Management", false),
        (ObjectExplorerFolderKind.XEventProfiler, "ObjectExplorerXEventProfiler", "XEvent Profiler", false)
    ];

    private ObjectExplorerNode? _selectedNode;
    private int _activeLoadCount;
    private bool _hasUnsupportedEngineVersion;
    private Func<string, string>? _localize;
    private string? _serverNodeFormat;
    private bool _groupBySchema;

    public ObjectExplorerModel()
    {
        Roots.CollectionChanged += (_, _) => OnPropertyChanged(nameof(CanGroupBySchema));
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>Raised on the model thread when a current (non-stopped, non-superseded) load fails.</summary>
    public event Action<ObjectExplorerNode, Exception>? LoadFailed;

    /// <summary>Raised when Object Explorer emits a warning for the Output window (e.g. unknown node kind fallback, OE-003 §7.4).</summary>
    public event Action<string>? WarningLogged;

    internal void ReportIconWarning(string message) => WarningLogged?.Invoke(message);

    /// <summary>Marshals async loader callbacks onto the UI thread when set. Defaults to inline execution.</summary>
    public Action<Action>? Dispatch { get; set; }

    /// <summary>DLG-001 §7 Duplicate connections († / OQ-048): selecting an existing server+login root
    /// instead of adding a duplicate. Kept configurable until confirmed.</summary>
    public bool ReuseExistingServerConnection { get; set; } = true;

    /// <summary>OE-001 §7 Lazy loading #5 († / OQ-048): maximum children displayed per folder.</summary>
    public int MaxChildrenPerFolder { get; set; } = DefaultMaxChildrenPerFolder;

    /// <summary>OE-001 §7 Hide system objects / DLG-010 §5: removes System Databases, System Tables,
    /// System Views, and System Stored Procedures folders on servers connected after the change or on
    /// server root refresh.</summary>
    public bool HideSystemObjects { get; set; }

    /// <summary>Returns true for system object folders omitted when <see cref="HideSystemObjects"/> is enabled
    /// (OE-001 §7).</summary>
    public static bool IsSystemObjectFolder(ObjectExplorerFolderKind folderKind) => folderKind is
        ObjectExplorerFolderKind.SystemDatabases
        or ObjectExplorerFolderKind.SystemTables
        or ObjectExplorerFolderKind.SystemViews
        or ObjectExplorerFolderKind.SystemStoredProcedures;

    /// <summary>OE-001 control 7 / OE-002 §7.5: Group by schema toolbar toggle. Setting it regroups the
    /// loaded folders of every connected server; the initial value comes from DLG-010 ▸ Object Explorer ▸
    /// General ▸ Group objects by schema.</summary>
    public bool GroupBySchema
    {
        get => _groupBySchema;
        set => _ = SetGroupBySchemaAsync(value);
    }

    /// <summary>OE-001 control 7: the toggle is enabled while a server is connected.</summary>
    public bool CanGroupBySchema => Roots.Count > 0;

    /// <summary>OE-002 §7.5: folders whose schema-scoped objects move into one subfolder per schema while
    /// Group by schema is on. System and special subfolders (System Tables, FileTables, System Views, …)
    /// keep a flat list (†).</summary>
    public static bool IsSchemaGroupableFolder(ObjectExplorerFolderKind folderKind) => folderKind is
        ObjectExplorerFolderKind.Tables
        or ObjectExplorerFolderKind.Views
        or ObjectExplorerFolderKind.Synonyms
        or ObjectExplorerFolderKind.StoredProcedures
        or ObjectExplorerFolderKind.TableValuedFunctions
        or ObjectExplorerFolderKind.ScalarValuedFunctions
        or ObjectExplorerFolderKind.AggregateFunctions;

    /// <summary>Turns Group by schema on or off and reloads every loaded groupable folder: expanded folders
    /// are re-queried in place, collapsed ones load again on next expand (OE-002 §7.5).</summary>
    public Task SetGroupBySchemaAsync(bool value)
    {
        if (_groupBySchema == value)
            return Task.CompletedTask;
        _groupBySchema = value;
        OnPropertyChanged(nameof(GroupBySchema));

        var tasks = new List<Task>();
        foreach (var root in Roots.ToArray())
            RegroupLoadedFolders(root, tasks);
        return tasks.Count == 0 ? Task.CompletedTask : Task.WhenAll(tasks);
    }

    private void RegroupLoadedFolders(ObjectExplorerNode node, List<Task> tasks)
    {
        foreach (var child in node.Children.ToArray())
        {
            if (!IsSchemaGroupableFolder(child.FolderKind) || !child.HasLazyChildren)
            {
                RegroupLoadedFolders(child, tasks);
                continue;
            }

            if (child.IsExpanded || child.IsLoading)
            {
                tasks.Add(RefreshNodeAsync(child));
            }
            else if (child.HasCompletedLoad || child.HasPartialLoad || child.Children.Count > 0)
            {
                var selectionInside = _selectedNode != null && IsDescendantOf(_selectedNode, child);
                foreach (var grandchild in child.Children.ToArray())
                    CancelSubtreeLoads(grandchild);
                child.ResetUnloaded();
                if (selectionInside)
                    SelectedNode = child;
                NodeRefreshCompleted?.Invoke(this, child);
            }
        }
    }

    private static bool IsDescendantOf(ObjectExplorerNode node, ObjectExplorerNode ancestor)
    {
        for (var current = node.Parent; current != null; current = current.Parent)
        {
            if (ReferenceEquals(current, ancestor))
                return true;
        }
        return false;
    }

    private static bool IsSchemaScopedObject(ObjectExplorerNodeDescriptor descriptor) =>
        descriptor.Kind is not (ObjectExplorerNodeKind.Folder or ObjectExplorerNodeKind.FilteredFolder) &&
        !string.IsNullOrEmpty(descriptor.SchemaName) &&
        !string.IsNullOrEmpty(descriptor.ObjectName);

    private static string SchemaGroupKey(string schemaName) => "Schema:" + schemaName;

    private ObjectExplorerNode GetOrAddSchemaGroup(ObjectExplorerNode parent, string schemaName)
    {
        var key = SchemaGroupKey(schemaName);
        var insertAt = parent.Children.Count;
        for (var i = 0; i < parent.Children.Count; i++)
        {
            var child = parent.Children[i];
            if (child.FolderKind != ObjectExplorerFolderKind.SchemaGroup)
                continue;
            if (string.Equals(child.NodeKey, key, StringComparison.Ordinal))
                return child;
            if (insertAt == parent.Children.Count &&
                ObjectExplorerTablesAndViews.DisplayNameComparer.Compare(child.BaseText, schemaName) > 0)
                insertAt = i;
        }

        var group = new ObjectExplorerNode(
            owner: this,
            parent: parent,
            connection: null,
            kind: ObjectExplorerNodeKind.Folder,
            folderKind: ObjectExplorerFolderKind.SchemaGroup,
            nodeKey: key,
            text: schemaName,
            hasLazyChildren: false,
            supportsFiltering: false,
            isExpanded: false,
            databaseName: parent.DatabaseName);
        parent.Children.Insert(insertAt, group);
        return group;
    }

    private static int CountDisplayedObjects(ObjectExplorerNode parent)
    {
        var count = 0;
        foreach (var child in parent.Children)
            count += child.FolderKind == ObjectExplorerFolderKind.SchemaGroup ? child.Children.Count : 1;
        return count;
    }

    internal string ExpandingFormat { get; private set; } = DefaultExpandingFormat;

    internal string FilteredFormat { get; private set; } = DefaultFilteredFormat;

    internal string MoreItemsText { get; private set; } = DefaultMoreItemsText;

    public ObservableCollection<ObjectExplorerNode> Roots { get; } = [];

    internal bool IsRestoringRefreshSelection { get; private set; }

    internal event EventHandler<ObjectExplorerNode>? NodeRefreshCompleted;

    public ObjectExplorerNode? SelectedNode
    {
        get => _selectedNode;
        set
        {
            var normalized = value != null && Contains(value) ? value : null;
            if (ReferenceEquals(_selectedNode, normalized))
                return;
            _selectedNode = normalized;
            NotifySelectionChanged();
        }
    }

    public ObjectExplorerNode? SelectedServerRoot => _selectedNode?.ServerRoot;

    public IObjectExplorerConnection? SelectedServer => SelectedServerRoot?.Connection;

    public int ActiveLoadCount
    {
        get => _activeLoadCount;
        set
        {
            var clamped = Math.Max(0, value);
            if (_activeLoadCount == clamped)
                return;
            _activeLoadCount = clamped;
            OnPropertyChanged();
            OnPropertyChanged(nameof(CanStop));
        }
    }

    public bool CanDisconnect => SelectedServer != null;

    public bool CanStop => _activeLoadCount > 0;

    public bool CanFilter => _selectedNode?.SupportsFiltering == true;

    public bool CanRemoveFilter => _selectedNode is { SupportsFiltering: true, IsFiltered: true };

    public bool IsSelectedNodeFiltered => _selectedNode?.IsFiltered == true;

    public bool CanRefresh => _selectedNode != null;

    /// <summary>OE-002 §7 Engine version: true when any connected server is older than 14.0.</summary>
    public bool HasUnsupportedEngineVersion => _hasUnsupportedEngineVersion;

    /// <summary>Adds a server root at the bottom of the tree, selects it, and expands it one level
    /// (OE-001 §7). When <see cref="ReuseExistingServerConnection"/> is enabled and the same
    /// server + login is already connected, selects the existing root instead.</summary>
    public (ObjectExplorerNode Node, bool Added) ConnectServer(
        IObjectExplorerConnection connection,
        Func<string, string>? localize = null,
        string? serverNodeFormat = null)
    {
        ArgumentNullException.ThrowIfNull(connection);
        if (localize != null)
            UpdateLocalizedFormats(localize, serverNodeFormat);

        if (ReuseExistingServerConnection)
        {
            if (FindServerRoot(connection.Facts.Server, connection.Facts.Login) is { } existing)
            {
                existing.IsExpanded = true;
                SelectedNode = existing;
                return (existing, false);
            }
        }

        var root = new ObjectExplorerNode(
            owner: this,
            parent: null,
            connection: connection,
            kind: ObjectExplorerNodeKind.Server,
            folderKind: ObjectExplorerFolderKind.Server,
            nodeKey: $"Server:{connection.Facts.Server}|{connection.Facts.Login}",
            text: connection.Facts.FormatRootLabel(serverNodeFormat ?? _serverNodeFormat),
            hasLazyChildren: false,
            isExpanded: true,
            hideSystemObjects: HideSystemObjects);

        foreach (var folder in TopLevelFolders)
        {
            root.Children.Add(new ObjectExplorerNode(
                owner: this,
                parent: root,
                connection: null,
                kind: ObjectExplorerNodeKind.Folder,
                folderKind: folder.Kind,
                nodeKey: $"Folder:{folder.Kind}",
                text: ResolveText(localize ?? _localize, folder.LabelKey, folder.DefaultLabel),
                labelKey: folder.LabelKey,
                hasLazyChildren: true,
                supportsFiltering: folder.SupportsFiltering,
                isExpanded: false));
        }

        AddAgentNode(root, connection.Facts);
        Roots.Add(root);
        UpdateUnsupportedEngineVersion();
        SelectedNode = root;
        return (root, true);
    }

    /// <summary>Removes the server root that owns <see cref="SelectedNode"/> without confirmation
    /// (OE-001 §7 Disconnect), cancels its active loads, and returns its connection for disposal.</summary>
    public IObjectExplorerConnection? DisconnectSelected()
    {
        var root = SelectedServerRoot;
        if (root == null)
            return null;

        CancelSubtreeLoads(root);
        Roots.Remove(root);
        UpdateUnsupportedEngineVersion();
        SelectedNode = null;
        return root.Connection;
    }

    /// <summary>Expands a node and awaits its first lazy load when applicable (OE-001 §7).</summary>
    public Task ExpandNodeAsync(ObjectExplorerNode node)
    {
        ArgumentNullException.ThrowIfNull(node);
        if (!Contains(node) || !node.ShowExpander)
            return Task.CompletedTask;

        node.SetExpandedSilently(true);
        return node.NeedsLoadOnExpand
            ? StartFolderLoadAsync(node, isRefresh: false, restore: null)
            : Task.CompletedTask;
    }

    /// <summary>Starts loading a lazy node if it has not been loaded yet.</summary>
    public Task LoadNodeAsync(ObjectExplorerNode node)
    {
        ArgumentNullException.ThrowIfNull(node);
        if (!Contains(node) || !node.NeedsLoadOnExpand)
            return Task.CompletedTask;

        return StartFolderLoadAsync(node, isRefresh: false, restore: null);
    }

    /// <summary>Refreshes a server root, lazy folder, or object node's child folders (OE-001 §7 Refresh).</summary>
    public Task RefreshNodeAsync(ObjectExplorerNode node)
    {
        ArgumentNullException.ThrowIfNull(node);
        if (!Contains(node))
            return Task.CompletedTask;

        if (node == node.ServerRoot)
            return RefreshServerRootAsync(node);

        // OE-002 §7.5: a schema subfolder has no query of its own; Refresh reloads the folder it groups.
        if (node.FolderKind == ObjectExplorerFolderKind.SchemaGroup && node.Parent is { } groupedFolder)
            return RefreshNodeAsync(groupedFolder);

        // P2-013 §4: subsystem folders are filled by the Proxies query; Refresh reloads Proxies.
        if (AgentProxies.IsProxyGroup(node) && node.Parent is { } proxies)
            return RefreshNodeAsync(proxies);

        if (node.HasLazyChildren)
        {
            var restore = CaptureRefreshState(node);
            if (restore.RestoreSelection)
                SetSelectedNodeForRefresh(node);
            return StartFolderLoadAsync(node, isRefresh: true, restore: restore);
        }

        var tasks = new List<Task>();
        foreach (var child in node.Children.ToArray())
        {
            if (!child.HasLazyChildren)
                continue;

            if (child.IsExpanded || child.IsLoading)
                tasks.Add(RefreshNodeAsync(child));
            else if (child.HasCompletedLoad || child.HasPartialLoad || child.Children.Count > 0)
            {
                child.ResetUnloaded();
                NodeRefreshCompleted?.Invoke(this, child);
            }
        }

        return tasks.Count == 0 ? Task.CompletedTask : Task.WhenAll(tasks);
    }

    /// <summary>Expands and refreshes the Databases folder under <paramref name="serverRoot"/>,
    /// then selects the database named <paramref name="databaseName"/> if present (DLG-005 §7.5).</summary>
    public async Task RefreshAndSelectDatabaseAsync(ObjectExplorerNode serverRoot, string databaseName)
    {
        ArgumentNullException.ThrowIfNull(serverRoot);
        ArgumentException.ThrowIfNullOrWhiteSpace(databaseName);
        if (!Contains(serverRoot))
            return;

        var databasesFolder = serverRoot.Children.FirstOrDefault(child => child.FolderKind == ObjectExplorerFolderKind.Databases);
        if (databasesFolder == null)
            return;

        serverRoot.SetExpandedSilently(true);
        databasesFolder.SetExpandedSilently(true);

        var restore = new RefreshRestoreState
        {
            Expanded = CaptureExpandedBranches(databasesFolder),
            SelectedPath = [$"Database:{databaseName}"],
            FallbackSelectionNode = databasesFolder,
            RestoreSelection = true
        };
        SelectedNode = databasesFolder;
        await StartFolderLoadAsync(databasesFolder, isRefresh: true, restore: restore).ConfigureAwait(false);

        RunOnModelThread(() =>
        {
            var match = databasesFolder.Children.FirstOrDefault(child =>
                child.FolderKind == ObjectExplorerFolderKind.Database &&
                string.Equals(child.DatabaseName, databaseName, StringComparison.OrdinalIgnoreCase));
            if (match != null)
                SelectedNode = match;
        });
    }

    /// <summary>Expands Security ▸ Logins under <paramref name="serverRoot"/>, refreshes it and selects
    /// the login named <paramref name="loginName"/> if present (DLG-007 §11).</summary>
    public async Task RefreshAndSelectLoginAsync(ObjectExplorerNode serverRoot, string loginName)
    {
        ArgumentNullException.ThrowIfNull(serverRoot);
        ArgumentException.ThrowIfNullOrWhiteSpace(loginName);
        if (!Contains(serverRoot))
            return;

        var security = serverRoot.Children.FirstOrDefault(child => child.FolderKind == ObjectExplorerFolderKind.Security);
        if (security == null)
            return;

        serverRoot.SetExpandedSilently(true);
        if (security.NeedsLoadOnExpand)
            await StartFolderLoadAsync(security, isRefresh: false, restore: null).ConfigureAwait(false);
        security.SetExpandedSilently(true);

        var logins = security.Children.FirstOrDefault(child => child.FolderKind == ObjectExplorerFolderKind.Logins);
        if (logins == null)
            return;

        logins.SetExpandedSilently(true);
        var restore = new RefreshRestoreState
        {
            Expanded = CaptureExpandedBranches(logins),
            SelectedPath = [$"Login:{loginName}"],
            FallbackSelectionNode = logins,
            RestoreSelection = true
        };
        SelectedNode = logins;
        await StartFolderLoadAsync(logins, isRefresh: true, restore: restore).ConfigureAwait(false);

        RunOnModelThread(() =>
        {
            var match = logins.Children.FirstOrDefault(child =>
                string.Equals(child.ObjectName, loginName, StringComparison.OrdinalIgnoreCase));
            if (match != null)
                SelectedNode = match;
        });
    }

    /// <summary>Returns the connected server root for <paramref name="server"/> + <paramref name="login"/>
    /// (case-insensitive), or null when Object Explorer has none (QE-005 §7 Open Server in Object Explorer).</summary>
    public ObjectExplorerNode? FindServerRoot(string server, string login) =>
        Roots.FirstOrDefault(root =>
            root.Connection is { } current &&
            string.Equals(current.Facts.Server, server, StringComparison.OrdinalIgnoreCase) &&
            string.Equals(current.Facts.Login, login, StringComparison.OrdinalIgnoreCase));

    /// <summary>Expands <paramref name="serverRoot"/> and its Databases folder, then selects the node for
    /// <paramref name="databaseName"/> (QE-005 §7 Open Server in Object Explorer). User databases are
    /// searched first, then System Databases and Database Snapshots; only the group that holds the
    /// database is expanded. When the name is missing from an already loaded tree, the Databases folder
    /// is refreshed once. Falls back to selecting the Databases folder. Returns the selected node.</summary>
    public async Task<ObjectExplorerNode?> SelectDatabaseAsync(ObjectExplorerNode serverRoot, string? databaseName)
    {
        ArgumentNullException.ThrowIfNull(serverRoot);
        if (!Contains(serverRoot))
            return null;

        serverRoot.SetExpandedSilently(true);
        var databasesFolder = serverRoot.Children.FirstOrDefault(child => child.FolderKind == ObjectExplorerFolderKind.Databases);
        if (databasesFolder == null)
        {
            SelectedNode = serverRoot;
            return serverRoot;
        }

        databasesFolder.SetExpandedSilently(true);
        var wasLoaded = databasesFolder.HasCompletedLoad;
        await EnsureLoadedAsync(databasesFolder);
        if (string.IsNullOrEmpty(databaseName))
        {
            SelectedNode = databasesFolder;
            return databasesFolder;
        }

        var match = await FindDatabaseNodeAsync(databasesFolder, databaseName);
        if (match == null && wasLoaded && Contains(databasesFolder))
        {
            await RefreshNodeAsync(databasesFolder);
            match = await FindDatabaseNodeAsync(databasesFolder, databaseName);
        }

        if (match == null || !Contains(match))
        {
            SelectedNode = Contains(databasesFolder) ? databasesFolder : serverRoot;
            return SelectedNode;
        }

        for (var parent = match.Parent; parent != null && parent != databasesFolder; parent = parent.Parent)
            parent.SetExpandedSilently(true);
        SelectedNode = match;
        return match;
    }

    internal async Task<ObjectExplorerNode?> ResolveDatabaseAsync(ObjectExplorerNode serverRoot, string databaseName)
    {
        var folder = serverRoot.Children.FirstOrDefault(child => child.FolderKind == ObjectExplorerFolderKind.Databases);
        if (folder == null)
            return null;
        await EnsureLoadedAsync(folder);
        return await FindDatabaseNodeAsync(folder, databaseName);
    }

    private async Task<ObjectExplorerNode?> FindDatabaseNodeAsync(ObjectExplorerNode databasesFolder, string databaseName)
    {
        if (FindDatabaseChild(databasesFolder, databaseName) is { } userDatabase)
            return userDatabase;

        foreach (var kind in DatabaseGroupFolders)
        {
            if (databasesFolder.Children.FirstOrDefault(child => child.FolderKind == kind) is not { } group)
                continue;
            await EnsureLoadedAsync(group);
            if (FindDatabaseChild(group, databaseName) is { } found)
                return found;
        }
        return null;
    }

    private static readonly ObjectExplorerFolderKind[] DatabaseGroupFolders =
        [ObjectExplorerFolderKind.SystemDatabases, ObjectExplorerFolderKind.DatabaseSnapshots];

    private static ObjectExplorerNode? FindDatabaseChild(ObjectExplorerNode folder, string databaseName) =>
        folder.Children.FirstOrDefault(child =>
            child.FolderKind == ObjectExplorerFolderKind.Database &&
            string.Equals(child.DatabaseName, databaseName, StringComparison.OrdinalIgnoreCase));

    /// <summary>Loads a lazy folder once, or waits for its in-flight load to finish.</summary>
    internal async Task EnsureLoadedAsync(ObjectExplorerNode node)
    {
        if (node.NeedsLoadOnExpand)
        {
            await StartFolderLoadAsync(node, isRefresh: false, restore: null);
            return;
        }
        if (!node.IsLoading)
            return;

        var finished = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        void OnChanged(object? sender, PropertyChangedEventArgs args)
        {
            if (args.PropertyName == nameof(ObjectExplorerNode.IsLoading) && !node.IsLoading)
                finished.TrySetResult();
        }
        node.PropertyChanged += OnChanged;
        try
        {
            if (node.IsLoading)
                await finished.Task;
        }
        finally
        {
            node.PropertyChanged -= OnChanged;
        }
    }

    /// <summary>Applies a session-only filter to a filterable folder and reloads it from the server
    /// (OE-005 §7). Passing null or an empty filter removes the active filter and reloads unfiltered.</summary>
    public Task ApplyFilterAsync(ObjectExplorerNode node, ObjectExplorerFolderFilter? filter)
    {
        ArgumentNullException.ThrowIfNull(node);
        if (!Contains(node) || !node.SupportsFiltering)
            return Task.CompletedTask;

        node.Filter = filter is { HasActiveCriteria: true } ? filter : null;
        if (!node.HasLazyChildren)
            return Task.CompletedTask;

        var restore = CaptureRefreshState(node);
        if (restore.RestoreSelection)
            SetSelectedNodeForRefresh(node);
        node.SetExpandedSilently(true);
        return StartFolderLoadAsync(node, isRefresh: true, restore: restore);
    }

    /// <summary>Removes any active filter from <paramref name="node"/> and reloads it unfiltered (OE-005 §7.4).</summary>
    public Task ClearFilterAsync(ObjectExplorerNode node) => ApplyFilterAsync(node, null);

    /// <summary>Renames <paramref name="node"/> on the server and updates its displayed name and parent folder
    /// once accepted (OE-004 §7.3, §7.6, §9). Empty or unchanged names cancel silently and return false.</summary>
    public async Task<bool> RenameNodeAsync(
        ObjectExplorerNode node,
        string newName,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(node);
        if (!Contains(node) ||
            node.ServerRoot.Connection is not { } connection ||
            ObjectExplorerRenameModel.TryFromNode(node) is not { } target ||
            !ObjectExplorerRenameModel.IsEffectiveRename(target, newName))
        {
            return false;
        }

        await connection.RenameObjectAsync(target, newName, cancellationToken).ConfigureAwait(false);

        var refreshReady = new TaskCompletionSource<Task?>(TaskCreationOptions.RunContinuationsAsynchronously);
        RunOnModelThread(() =>
        {
            try
            {
                if (!Contains(node))
                {
                    refreshReady.TrySetResult(null);
                    return;
                }

                node.ApplyRename(target, newName, _localize);
                var parent = node.Parent?.FolderKind == ObjectExplorerFolderKind.SchemaGroup
                    ? node.Parent.Parent
                    : node.Parent;
                refreshReady.TrySetResult(
                    parent is { HasLazyChildren: true } && Contains(parent)
                        ? RefreshNodeAsync(parent)
                        : null);
            }
            catch (Exception error)
            {
                refreshReady.TrySetException(error);
            }
        });

        var refreshTask = await refreshReady.Task.ConfigureAwait(false);
        if (refreshTask != null)
            await refreshTask.ConfigureAwait(false);

        return true;
    }

    public async Task MaintainObjectAsync(
        ObjectExplorerNode node,
        ObjectExplorerMaintenanceAction action,
        bool allIndexes = false,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(node);
        if (!Contains(node) ||
            node.ServerRoot.Connection is not { } connection ||
            ObjectExplorerMaintenanceTarget.TryResolve(node, action, allIndexes) is not { } target)
        {
            return;
        }

        var folder = allIndexes ? node : node.Parent!;
        try
        {
            await connection.MaintainObjectAsync(target, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            // A canceled or failed statement can still leave catalog changes (e.g. REORGANIZE).
            await RefreshFolderOnModelThreadAsync(() => folder).ConfigureAwait(false);
        }
    }

    /// <summary>Takes a user database offline and refreshes its parent <c>Databases</c> folder so
    /// the tree reflects the resulting <c>(Offline)</c> state (OE-004 §6.3.1, §7.6, §9).</summary>
    public async Task<bool> TakeDatabaseOfflineAsync(
        ObjectExplorerNode node,
        bool dropActiveConnections,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(node);
        if (!Contains(node) ||
            node.ServerRoot.Connection is not { } connection ||
            !ObjectExplorerDatabaseAvailability.CanTakeOffline(node) ||
            ObjectExplorerDatabaseAvailability.ResolveDatabaseName(node) is not { } databaseName)
        {
            return false;
        }

        await connection.TakeDatabaseOfflineAsync(databaseName, dropActiveConnections, cancellationToken)
            .ConfigureAwait(false);
        await RefreshFolderOnModelThreadAsync(() => Contains(node) ? node.Parent : null).ConfigureAwait(false);
        return true;
    }

    /// <summary>Brings an offline user database online and refreshes its parent <c>Databases</c> folder so
    /// the tree reflects the resulting online state (OE-004 §6.3.1, §7.6, §9).</summary>
    public async Task<bool> BringDatabaseOnlineAsync(
        ObjectExplorerNode node,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(node);
        if (!Contains(node) ||
            node.ServerRoot.Connection is not { } connection ||
            !ObjectExplorerDatabaseAvailability.CanBringOnline(node) ||
            ObjectExplorerDatabaseAvailability.ResolveDatabaseName(node) is not { } databaseName)
        {
            return false;
        }

        await connection.BringDatabaseOnlineAsync(databaseName, cancellationToken).ConfigureAwait(false);
        await RefreshFolderOnModelThreadAsync(() => Contains(node) ? node.Parent : null).ConfigureAwait(false);
        return true;
    }

    private async Task RefreshFolderOnModelThreadAsync(Func<ObjectExplorerNode?> resolveFolder)
    {
        var refreshReady = new TaskCompletionSource<Task>(TaskCreationOptions.RunContinuationsAsynchronously);
        RunOnModelThread(() =>
        {
            try
            {
                var folder = resolveFolder();
                refreshReady.SetResult(folder is { HasLazyChildren: true } ? RefreshNodeAsync(folder) : Task.CompletedTask);
            }
            catch (Exception error)
            {
                refreshReady.SetException(error);
            }
        });

        var refresh = await refreshReady.Task.ConfigureAwait(false);
        await refresh.ConfigureAwait(false);
    }

    /// <summary>Stops and invalidates the active load for one node (OE-001 §7).</summary>
    public void Stop(ObjectExplorerNode node)
    {
        ArgumentNullException.ThrowIfNull(node);
        if (node.StopActiveLoad(out _))
            ActiveLoadCount--;
    }

    /// <summary>Stops and invalidates all active tree loads across every connected server (OE-001 §5).</summary>
    public void StopAll()
    {
        foreach (var root in Roots.ToArray())
            CancelSubtreeLoads(root);
    }

    public void ApplyLocalization(Func<string, string> localize, string? serverNodeFormat)
    {
        ArgumentNullException.ThrowIfNull(localize);
        UpdateLocalizedFormats(localize, serverNodeFormat);
        foreach (var root in Roots)
            root.ApplyLocalization(localize, serverNodeFormat);
    }

    internal void OnNodeExpanded(ObjectExplorerNode node)
    {
        if (!Contains(node) || !node.NeedsLoadOnExpand)
            return;

        _ = StartFolderLoadAsync(node, isRefresh: false, restore: null);
    }

    internal static string ResolveText(Func<string, string>? localize, string key, string fallback)
    {
        if (localize == null)
            return fallback;
        var text = localize(key);
        return string.IsNullOrEmpty(text) || string.Equals(text, key, StringComparison.Ordinal)
            ? fallback
            : text;
    }

    private void UpdateLocalizedFormats(Func<string, string> localize, string? serverNodeFormat)
    {
        _localize = localize;
        if (serverNodeFormat != null)
            _serverNodeFormat = serverNodeFormat;
        ExpandingFormat = ResolveText(localize, "ObjectExplorerExpandingNode", DefaultExpandingFormat);
        FilteredFormat = ResolveText(localize, "ObjectExplorerFilteredNode", DefaultFilteredFormat);
        MoreItemsText = ResolveText(localize, "ObjectExplorerMoreItems", DefaultMoreItemsText);
    }

    private async Task RefreshServerRootAsync(ObjectExplorerNode root)
    {
        if (root.Connection is not { } server)
            return;

        var loadId = root.BeginLoad(out var cts, out var hadActiveLoad);
        if (!hadActiveLoad)
            ActiveLoadCount++;

        var reloadReady = new TaskCompletionSource<Task?>(TaskCreationOptions.RunContinuationsAsynchronously);
        try
        {
            var facts = await server.RefreshFactsAsync(cts.Token).ConfigureAwait(false);
            RunOnModelThread(() =>
            {
                if (!root.AcceptsLoad(loadId))
                {
                    reloadReady.TrySetResult(null);
                    return;
                }
                root.EndLoad(completed: true, partial: false);
                ActiveLoadCount--;
                root.UpdateServerFacts(facts, _serverNodeFormat);
                SyncAgentNode(root, facts);
                UpdateUnsupportedEngineVersion();

                var nextHideSystemObjects = HideSystemObjects;
                if (root.HideSystemObjects != nextHideSystemObjects)
                {
                    root.HideSystemObjects = nextHideSystemObjects;
                    reloadReady.TrySetResult(RefreshSystemObjectBranchesAsync(root));
                }
                else
                {
                    reloadReady.TrySetResult(null);
                }
            });
            var reloadTask = await reloadReady.Task.ConfigureAwait(false);
            if (reloadTask != null)
                await reloadTask.ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            RunOnModelThread(() =>
            {
                if (!root.AcceptsLoad(loadId))
                    return;
                root.EndLoad(completed: false, partial: false);
                ActiveLoadCount--;
            });
        }
        catch (Exception error)
        {
            RunOnModelThread(() =>
            {
                if (!root.AcceptsLoad(loadId))
                    return;
                root.EndLoad(completed: false, partial: false);
                ActiveLoadCount--;
                root.MarkDisconnected();
                LoadFailed?.Invoke(root, error);
            });
        }
    }

    private Task RefreshSystemObjectBranchesAsync(ObjectExplorerNode root)
    {
        var databasesFolder = root.Children.FirstOrDefault(child => child.FolderKind == ObjectExplorerFolderKind.Databases);
        if (databasesFolder == null)
            return Task.CompletedTask;

        if (databasesFolder.IsExpanded || databasesFolder.IsLoading)
            return RefreshNodeAsync(databasesFolder);

        if (databasesFolder.HasCompletedLoad || databasesFolder.HasPartialLoad || databasesFolder.Children.Count > 0)
            databasesFolder.ResetUnloaded();

        return Task.CompletedTask;
    }

    private async Task StartFolderLoadAsync(
        ObjectExplorerNode node,
        bool isRefresh,
        RefreshRestoreState? restore)
    {
        if (node.ServerRoot.Connection is not { } server)
            return;

        if (isRefresh)
        {
            foreach (var child in node.Children.ToArray())
                CancelSubtreeLoads(child);
            node.ResetUnloaded();
        }

        var loadId = node.BeginLoad(out var cts, out var hadActiveLoad, restore);
        if (!hadActiveLoad)
            ActiveLoadCount++;

        try
        {
            await server.LoadChildrenAsync(
                node,
                descriptor => OnChildReceived(node, loadId, descriptor),
                cts.Token).ConfigureAwait(false);

            RunOnModelThread(() => CompleteFolderLoadSuccess(node, loadId));
        }
        catch (OperationCanceledException)
        {
            RunOnModelThread(() => CompleteFolderLoadCanceled(node, loadId));
        }
        catch (Exception error)
        {
            RunOnModelThread(() => CompleteFolderLoadFailed(node, loadId, error));
        }
    }

    private void OnChildReceived(ObjectExplorerNode parent, long loadId, ObjectExplorerNodeDescriptor descriptor)
    {
        ArgumentNullException.ThrowIfNull(descriptor);
        RunOnModelThread(() =>
        {
            if (!parent.AcceptsLoad(loadId) || parent.Overflowed)
                return;

            if (parent.ServerRoot.HideSystemObjects && IsSystemObjectFolder(descriptor.FolderKind))
                return;

            var groupBySchema = _groupBySchema &&
                IsSchemaGroupableFolder(parent.FolderKind) &&
                IsSchemaScopedObject(descriptor);
            var displayedCount = _groupBySchema && IsSchemaGroupableFolder(parent.FolderKind)
                ? CountDisplayedObjects(parent)
                : parent.Children.Count;
            if (displayedCount >= MaxChildrenPerFolder)
            {
                parent.Overflowed = true;
                parent.Children.Add(new ObjectExplorerNode(
                    owner: this,
                    parent: parent,
                    connection: null,
                    kind: ObjectExplorerNodeKind.Unknown,
                    folderKind: ObjectExplorerFolderKind.None,
                    nodeKey: "__more_items__",
                    text: MoreItemsText,
                    labelKey: "ObjectExplorerMoreItems",
                    hasLazyChildren: false,
                    supportsFiltering: false,
                    isExpanded: false));
                parent.CancelActiveToken();
                return;
            }

            if (groupBySchema)
            {
                var group = GetOrAddSchemaGroup(parent, descriptor.SchemaName!);
                group.Children.Add(CreateNodeFromDescriptor(group, descriptor, textOverride: descriptor.ObjectName));
                return;
            }

            parent.Children.Add(CreateNodeFromDescriptor(parent, descriptor));
        });
    }

    private void CompleteFolderLoadSuccess(ObjectExplorerNode node, long loadId)
    {
        if (!node.AcceptsLoad(loadId))
            return;

        var restore = node.EndLoad(completed: true, partial: false);
        try
        {
            if (node.Children.Count == 0)
            {
                node.SetExpandedSilently(false);
                if (restore?.RestoreSelection == true && ReferenceEquals(SelectedNode, restore.FallbackSelectionNode))
                    SetSelectedNodeForRefresh(restore.FallbackSelectionNode);
            }
            else if (restore != null)
            {
                ApplyRefreshRestore(node, restore);
            }
        }
        finally
        {
            ActiveLoadCount--;
        }

        NodeRefreshCompleted?.Invoke(this, node);
    }

    private void CompleteFolderLoadCanceled(ObjectExplorerNode node, long loadId)
    {
        if (!node.AcceptsLoad(loadId))
            return;

        if (node.Overflowed)
        {
            CompleteFolderLoadSuccess(node, loadId);
            return;
        }

        var partial = node.Children.Count > 0;
        node.EndLoad(completed: false, partial: partial);
        ActiveLoadCount--;
        if (!partial)
            node.SetExpandedSilently(false);
        NodeRefreshCompleted?.Invoke(this, node);
    }

    private void CompleteFolderLoadFailed(ObjectExplorerNode node, long loadId, Exception error)
    {
        if (!node.AcceptsLoad(loadId))
            return;

        var partial = node.Children.Count > 0;
        node.EndLoad(completed: false, partial: partial);
        ActiveLoadCount--;
        if (!partial)
            node.SetExpandedSilently(false);
        LoadFailed?.Invoke(node, error);
        NodeRefreshCompleted?.Invoke(this, node);
    }

    private ObjectExplorerNode CreateNodeFromDescriptor(
        ObjectExplorerNode parent,
        ObjectExplorerNodeDescriptor descriptor,
        string? textOverride = null)
    {
        string text;
        if (textOverride != null)
        {
            text = textOverride;
        }
        else if (descriptor.LabelKey != null && descriptor.LabelFormatArgument != null)
        {
            var format = ResolveText(_localize, descriptor.LabelKey, descriptor.DefaultLabelFormat ?? "{0}");
            text = string.Format(CultureInfo.InvariantCulture, format, descriptor.LabelFormatArgument, descriptor.SecondLabelFormatArgument);
        }
        else if (descriptor.LabelKey != null)
        {
            text = ResolveText(_localize, descriptor.LabelKey, descriptor.Text);
        }
        else
        {
            text = descriptor.Text;
        }

        var node = new ObjectExplorerNode(
            owner: this,
            parent: parent,
            connection: null,
            kind: descriptor.Kind,
            folderKind: descriptor.FolderKind,
            nodeKey: string.IsNullOrEmpty(descriptor.Key) ? descriptor.Text : descriptor.Key,
            text: text,
            labelKey: descriptor.LabelKey,
            hasLazyChildren: descriptor.HasLazyChildren,
            supportsFiltering: descriptor.SupportsFiltering,
            isExpanded: false,
            databaseName: descriptor.DatabaseName ?? parent.DatabaseName,
            schemaName: descriptor.SchemaName ?? parent.SchemaName,
            objectName: descriptor.ObjectName ?? parent.ObjectName,
            objectId: descriptor.ObjectId ?? parent.ObjectId,
            labelFormatArgument: descriptor.LabelFormatArgument,
            defaultLabelFormat: descriptor.DefaultLabelFormat,
            secondLabelFormatArgument: descriptor.SecondLabelFormatArgument,
            isFixedRole: descriptor.IsFixedRole,
            isIndexStatistic: descriptor.IsIndexStatistic);

        if (descriptor.StaticChildren != null)
        {
            var hideSystemObjects = parent.ServerRoot.HideSystemObjects;
            foreach (var child in descriptor.StaticChildren)
            {
                if (hideSystemObjects && IsSystemObjectFolder(child.FolderKind))
                    continue;
                node.Children.Add(CreateNodeFromDescriptor(node, child));
            }
        }

        return node;
    }

    private void CancelSubtreeLoads(ObjectExplorerNode node)
    {
        foreach (var child in node.Children)
            CancelSubtreeLoads(child);

        if (node.StopActiveLoad(out _))
            ActiveLoadCount--;
    }

    private RefreshRestoreState CaptureRefreshState(ObjectExplorerNode node)
    {
        var existing = node.IsLoading ? node.PendingRestore : null;
        var expanded = CaptureExpandedBranches(node);
        if (expanded.Count == 0 && existing is { Expanded.Count: > 0 })
            expanded = existing.Expanded;

        var selectedPath = CaptureRelativeSelectedPath(node);
        if (selectedPath is { Count: > 0 })
        {
            return new RefreshRestoreState
            {
                Expanded = expanded,
                SelectedPath = selectedPath,
                FallbackSelectionNode = node,
                RestoreSelection = true
            };
        }

        if (existing is { RestoreSelection: true, SelectedPath.Count: > 0 } &&
            ReferenceEquals(_selectedNode, existing.FallbackSelectionNode))
        {
            return new RefreshRestoreState
            {
                Expanded = expanded,
                SelectedPath = existing.SelectedPath,
                FallbackSelectionNode = existing.FallbackSelectionNode,
                RestoreSelection = true
            };
        }

        return new RefreshRestoreState
        {
            Expanded = expanded,
            SelectedPath = null,
            FallbackSelectionNode = node,
            RestoreSelection = false
        };
    }

    private static Dictionary<string, ExpandedBranch> CaptureExpandedBranches(ObjectExplorerNode parent)
    {
        var map = new Dictionary<string, ExpandedBranch>(StringComparer.Ordinal);
        foreach (var child in parent.Children)
        {
            if (!child.IsExpanded)
                continue;
            var branch = new ExpandedBranch();
            foreach (var grandChild in CaptureExpandedBranches(child))
                branch.Children[grandChild.Key] = grandChild.Value;
            map[child.NodeKey] = branch;
        }
        return map;
    }

    private List<string>? CaptureRelativeSelectedPath(ObjectExplorerNode ancestor)
    {
        if (_selectedNode == null || ReferenceEquals(_selectedNode, ancestor))
            return null;

        var path = new List<string>();
        var current = _selectedNode;
        while (current != null && !ReferenceEquals(current, ancestor))
        {
            path.Add(current.NodeKey);
            current = current.Parent;
        }

        if (!ReferenceEquals(current, ancestor))
            return null;

        path.Reverse();
        return path;
    }

    private void ApplyRefreshRestore(ObjectExplorerNode parent, RefreshRestoreState restore)
    {
        var canRestoreSelection = restore.RestoreSelection &&
            ReferenceEquals(SelectedNode, restore.FallbackSelectionNode);
        var selectedNextKey = canRestoreSelection && restore.SelectedPath is { Count: > 0 }
            ? restore.SelectedPath[0]
            : null;
        var matchedSelectionKey = false;

        foreach (var child in parent.Children.ToArray())
        {
            var isSelectedStep = selectedNextKey != null &&
                string.Equals(child.NodeKey, selectedNextKey, StringComparison.Ordinal);
            List<string>? remainingSelectedPath = null;
            if (isSelectedStep)
            {
                matchedSelectionKey = true;
                if (restore.SelectedPath!.Count == 1)
                    SetSelectedNodeForRefresh(child);
                else
                    remainingSelectedPath = restore.SelectedPath.Skip(1).ToList();
            }

            if (!restore.Expanded.TryGetValue(child.NodeKey, out var branch))
                continue;

            var childRestore = new RefreshRestoreState
            {
                Expanded = branch.Children,
                SelectedPath = remainingSelectedPath,
                FallbackSelectionNode = restore.FallbackSelectionNode,
                RestoreSelection = remainingSelectedPath is { Count: > 0 }
            };

            if (child.HasLazyChildren)
            {
                child.SetExpandedSilently(true);
                if (child.NeedsLoadOnExpand)
                    _ = StartFolderLoadAsync(child, isRefresh: false, restore: childRestore);
                else
                    ApplyRefreshRestore(child, childRestore);
            }
            else if (child.ShowExpander)
            {
                child.SetExpandedSilently(true);
                ApplyRefreshRestore(child, childRestore);
            }
        }

        if (canRestoreSelection && !matchedSelectionKey && restore.FallbackSelectionNode != null)
            SetSelectedNodeForRefresh(restore.FallbackSelectionNode);
    }

    private void SetSelectedNodeForRefresh(ObjectExplorerNode? node)
    {
        var previous = IsRestoringRefreshSelection;
        IsRestoringRefreshSelection = true;
        try
        {
            SelectedNode = node;
        }
        finally
        {
            IsRestoringRefreshSelection = previous;
        }
    }

    private void RunOnModelThread(Action action)
    {
        if (Dispatch != null)
            Dispatch(action);
        else
            action();
    }

    internal bool Contains(ObjectExplorerNode node)
    {
        var current = node;
        while (current.Parent is { } parent)
        {
            if (!parent.Children.Contains(current))
                return false;
            current = parent;
        }
        return Roots.Contains(current);
    }

    private void UpdateUnsupportedEngineVersion()
    {
        var hasUnsupported = Roots.Any(root => root.IsBelowMinimumSupportedVersion);
        if (_hasUnsupportedEngineVersion == hasUnsupported)
            return;
        _hasUnsupportedEngineVersion = hasUnsupported;
        OnPropertyChanged(nameof(HasUnsupportedEngineVersion));
    }

    internal void OnNodeFilterChanged(ObjectExplorerNode node)
    {
        if (!ReferenceEquals(node, _selectedNode))
            return;
        OnPropertyChanged(nameof(CanRemoveFilter));
        OnPropertyChanged(nameof(IsSelectedNodeFiltered));
    }

    private void NotifySelectionChanged()
    {
        OnPropertyChanged(nameof(SelectedNode));
        OnPropertyChanged(nameof(SelectedServerRoot));
        OnPropertyChanged(nameof(SelectedServer));
        OnPropertyChanged(nameof(CanDisconnect));
        OnPropertyChanged(nameof(CanFilter));
        OnPropertyChanged(nameof(CanRemoveFilter));
        OnPropertyChanged(nameof(IsSelectedNodeFiltered));
        OnPropertyChanged(nameof(CanRefresh));
    }

    private void OnPropertyChanged([CallerMemberName] string? propertyName = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));

    internal sealed class RefreshRestoreState
    {
        public required Dictionary<string, ExpandedBranch> Expanded { get; init; }
        public IReadOnlyList<string>? SelectedPath { get; init; }
        public ObjectExplorerNode? FallbackSelectionNode { get; init; }
        public bool RestoreSelection { get; init; }
    }

    internal sealed class ExpandedBranch
    {
        public Dictionary<string, ExpandedBranch> Children { get; } = new(StringComparer.Ordinal);
    }
}
