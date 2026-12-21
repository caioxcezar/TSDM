namespace Tsdm.Core;

/// <summary>Default (bold / double-click / Enter) action for an Object Explorer node (OE-004 §5).</summary>
public enum ObjectExplorerDefaultActionKind
{
    None,
    Properties,
    Modify,
    ViewLog,
    ViewJobActivity,
    LaunchSession,
    Open
}

/// <summary>Resolved default action metadata for one Object Explorer node (OE-004 §5).</summary>
public sealed record ObjectExplorerDefaultAction(
    ObjectExplorerDefaultActionKind Kind,
    string Name,
    string LabelKey,
    string DefaultLabel,
    string CommandName);

/// <summary>Options supplied when constructing an Object Explorer context menu (OE-004, OE-007).</summary>
public sealed record ObjectExplorerContextMenuOptions(
    int SelectTopRows = 1000,
    int EditTopRows = 200);

/// <summary>UI-independent model of one row (item, submenu, Script As branch, or separator) in an
/// Object Explorer context menu (OE-004 §5, §6, §7).</summary>
public sealed record ObjectExplorerContextMenuItem(
    string Name,
    string LabelKey,
    string DefaultLabel,
    string? CommandName = null,
    bool IsSeparator = false,
    bool IsDefault = false,
    bool IsEnabled = true,
    ScriptAsMenu? ScriptAsMenu = null,
    IReadOnlyList<ObjectExplorerContextMenuItem>? Children = null,
    string? CommandParameter = null)
{
    public bool IsSubmenu => ScriptAsMenu != null || (Children != null && Children.Count > 0);

    public static ObjectExplorerContextMenuItem Separator() =>
        new(string.Empty, string.Empty, "---", IsSeparator: true);

    public static ObjectExplorerContextMenuItem Action(
        string name,
        string labelKey,
        string defaultLabel,
        string? commandName = null,
        bool isDefault = false,
        bool isEnabled = true) =>
        new(name, labelKey, defaultLabel, commandName, IsDefault: isDefault, IsEnabled: isEnabled);

    public static ObjectExplorerContextMenuItem Submenu(
        string name,
        string labelKey,
        string defaultLabel,
        IReadOnlyList<ObjectExplorerContextMenuItem> children,
        bool isEnabled = true) =>
        new(name, labelKey, defaultLabel, IsEnabled: isEnabled, Children: children);

    public static ObjectExplorerContextMenuItem ScriptAs(ScriptAsMenu menu)
    {
        ArgumentNullException.ThrowIfNull(menu);
        return new(
            Name: "ObjectExplorerScriptAs",
            LabelKey: "ObjectExplorerScriptAs",
            DefaultLabel: $"Script {menu.DefaultTypeDisplayName} as",
            IsEnabled: menu.IsEnabled,
            ScriptAsMenu: menu);
    }
}

/// <summary>Constructs Object Explorer context menus from the selected node's type and state
/// (OE-004 §5, §6, §7; C-SERVER … C-DATABASE-TASKS, C-TABLES … C-STATISTIC, C-VIEWS, C-VIEW).
/// Rows whose command is not registered yet (for example DLG-008 designer items or O-20 index and
/// trigger actions) stay in the menu and render disabled through the command's availability.</summary>
public static partial class ObjectExplorerContextMenuBuilder
{
    /// <summary>Command name used by Object Explorer New Query items so they always target the
    /// selected Object Explorer server and database.</summary>
    public const string NewQueryCommandName = "ObjectExplorerNewQuery";

    /// <summary>Opens an empty Table Designer (DLG-008).</summary>
    public const string NewTableCommandName = "NewTable";

    /// <summary>Opens the Table Designer for the selected table or table child (DLG-008).</summary>
    public const string DesignTableCommandName = "DesignTable";

    /// <summary>Opens the Table Designer with the caret on a new column row (DLG-008).</summary>
    public const string NewColumnCommandName = "NewColumn";

    /// <summary>Opens the Table Designer on its Relationships dialog (DLG-008).</summary>
    public const string NewForeignKeyCommandName = "NewForeignKey";

    /// <summary>Opens the Table Designer on its Check Constraints dialog (DLG-008).</summary>
    public const string NewConstraintCommandName = "NewConstraint";

    private static readonly ObjectExplorerDefaultAction PropertiesDefaultAction = new(
        ObjectExplorerDefaultActionKind.Properties,
        Name: "ObjectExplorerProperties",
        LabelKey: "ObjectExplorerProperties",
        DefaultLabel: "Properties",
        CommandName: "NodeProperties");

    private static readonly ObjectExplorerDefaultAction ModifyDefaultAction = new(
        ObjectExplorerDefaultActionKind.Modify,
        Name: "ObjectExplorerModify",
        LabelKey: "ObjectExplorerModify",
        DefaultLabel: "Modify",
        CommandName: "ModifyObject");

    private static readonly ObjectExplorerDefaultAction DesignModifyDefaultAction = new(
        ObjectExplorerDefaultActionKind.Modify,
        Name: "ObjectExplorerModify",
        LabelKey: "ObjectExplorerModify",
        DefaultLabel: "Modify",
        CommandName: DesignTableCommandName);

    private static readonly ObjectExplorerDefaultAction ViewLogDefaultAction = new(
        ObjectExplorerDefaultActionKind.ViewLog,
        Name: "ObjectExplorerViewLog",
        LabelKey: "ObjectExplorerViewLog",
        DefaultLabel: "View Log",
        CommandName: "ViewErrorLog");

    private static readonly ObjectExplorerDefaultAction OpenQueryStoreReportDefaultAction = new(
        ObjectExplorerDefaultActionKind.Open,
        Name: "ObjectExplorerOpenQueryStoreReport",
        LabelKey: "ObjectExplorerOpen",
        DefaultLabel: "Open",
        CommandName: QueryStore.OpenReportCommandName);

    private static readonly ObjectExplorerDefaultAction LaunchSessionDefaultAction = new(
        ObjectExplorerDefaultActionKind.LaunchSession,
        Name: "XEventLaunchSession",
        LabelKey: "XEventLaunchSession",
        DefaultLabel: "Launch Session",
        CommandName: XEventProfiler.LaunchSessionCommandName);

    /// <summary>Returns true when <paramref name="node"/> represents a system database (master, model, msdb, tempdb).</summary>
    public static bool IsSystemDatabase(ObjectExplorerNode node)
    {
        ArgumentNullException.ThrowIfNull(node);
        return node.FolderKind == ObjectExplorerFolderKind.Database &&
            (node.Kind == ObjectExplorerNodeKind.SystemDatabase ||
             node.Parent?.FolderKind == ObjectExplorerFolderKind.SystemDatabases);
    }

    /// <summary>Returns true when <paramref name="node"/> represents an offline database.</summary>
    public static bool IsOfflineDatabase(ObjectExplorerNode node)
    {
        ArgumentNullException.ThrowIfNull(node);
        return node.FolderKind == ObjectExplorerFolderKind.Database &&
            node.Kind == ObjectExplorerNodeKind.OfflineDatabase;
    }

    /// <summary>Tasks ▸ Back Up... (P2-011 §6): any online database except tempdb and snapshots, which cannot be backed up.</summary>
    public static bool CanBackUpDatabase(ObjectExplorerNode node)
    {
        ArgumentNullException.ThrowIfNull(node);
        return node.FolderKind == ObjectExplorerFolderKind.Database &&
            !IsOfflineDatabase(node) && !IsDatabaseSnapshot(node) &&
            !string.Equals(ObjectExplorerDatabaseAvailability.ResolveDatabaseName(node), "tempdb", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Returns true when <paramref name="node"/> represents a database snapshot.</summary>
    public static bool IsDatabaseSnapshot(ObjectExplorerNode node)
    {
        ArgumentNullException.ThrowIfNull(node);
        return node.FolderKind == ObjectExplorerFolderKind.Database &&
            (node.Kind == ObjectExplorerNodeKind.DatabaseSnapshot ||
             node.Parent?.FolderKind == ObjectExplorerFolderKind.DatabaseSnapshots);
    }

    /// <summary>Returns the OE-004 §5 default (bold) action for <paramref name="node"/>, or null when
    /// the node has no bold default item (for example servers, folders, databases, tables, views,
    /// stored procedures, functions, default constraints, and parameters).</summary>
    public static ObjectExplorerDefaultAction? GetDefaultAction(ObjectExplorerNode node)
    {
        ArgumentNullException.ThrowIfNull(node);

        if (node.FolderKind is ObjectExplorerFolderKind.Server
            or ObjectExplorerFolderKind.Databases
            or ObjectExplorerFolderKind.SystemDatabases
            or ObjectExplorerFolderKind.DatabaseSnapshots
            or ObjectExplorerFolderKind.Database
            or ObjectExplorerFolderKind.Table
            or ObjectExplorerFolderKind.View
            or ObjectExplorerFolderKind.StoredProcedure
            or ObjectExplorerFolderKind.TableValuedFunction
            or ObjectExplorerFolderKind.ScalarValuedFunction
            or ObjectExplorerFolderKind.AggregateFunction)
        {
            return null;
        }

        return node.Kind switch
        {
            ObjectExplorerNodeKind.Column
                or ObjectExplorerNodeKind.PrimaryKeyColumn
                or ObjectExplorerNodeKind.ForeignKeyColumn
                or ObjectExplorerNodeKind.ComputedColumn
                or ObjectExplorerNodeKind.Index
                or ObjectExplorerNodeKind.ClusteredIndex
                or ObjectExplorerNodeKind.ColumnStoreIndex
                or ObjectExplorerNodeKind.DisabledIndex
                or ObjectExplorerNodeKind.Statistics
                or ObjectExplorerNodeKind.Login
                or ObjectExplorerNodeKind.DisabledLogin
                or ObjectExplorerNodeKind.User
                or ObjectExplorerNodeKind.DisabledUser
                or ObjectExplorerNodeKind.Role
                or ObjectExplorerNodeKind.ApplicationRole
                or ObjectExplorerNodeKind.Schema => PropertiesDefaultAction,

            ObjectExplorerNodeKind.AgentJob
                or ObjectExplorerNodeKind.DisabledAgentJob => AgentJobPropertiesDefaultAction,

            ObjectExplorerNodeKind.AgentAlert
                or ObjectExplorerNodeKind.DisabledAgentAlert => AgentAlertPropertiesDefaultAction,

            ObjectExplorerNodeKind.AgentOperator
                or ObjectExplorerNodeKind.DisabledAgentOperator => AgentOperatorPropertiesDefaultAction,

            ObjectExplorerNodeKind.AgentProxy
                or ObjectExplorerNodeKind.DisabledAgentProxy => AgentProxyPropertiesDefaultAction,

            ObjectExplorerNodeKind.PrimaryKey
                or ObjectExplorerNodeKind.UniqueKey
                or ObjectExplorerNodeKind.ForeignKey
                or ObjectExplorerNodeKind.CheckConstraint => DesignModifyDefaultAction,

            ObjectExplorerNodeKind.Trigger or ObjectExplorerNodeKind.DisabledTrigger
                when node.Parent?.FolderKind != ObjectExplorerFolderKind.ServerTriggers => ModifyDefaultAction,

            ObjectExplorerNodeKind.ErrorLog => ViewLogDefaultAction,
            ObjectExplorerNodeKind.AgentErrorLog => ViewAgentLogDefaultAction,
            ObjectExplorerNodeKind.QueryStoreReport when QueryStore.GetReport(node) != null => OpenQueryStoreReportDefaultAction,

            _ when XEventProfiler.IsProfilerSession(node) => LaunchSessionDefaultAction,
            ObjectExplorerNodeKind.Agent when node.FolderKind == ObjectExplorerFolderKind.JobActivityMonitor =>
                ViewJobActivityDefaultAction,

            _ => null
        };
    }

    /// <summary>Builds the ordered context menu items for <paramref name="node"/>.</summary>
    public static IReadOnlyList<ObjectExplorerContextMenuItem> Build(
        ObjectExplorerNode node,
        ObjectExplorerContextMenuOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(node);
        options ??= new ObjectExplorerContextMenuOptions();

        // Static System Data Types / System Functions lists (OE-002 §7.6, OE-004 §6.11): Refresh only.
        if (ObjectExplorerSystemCatalog.IsStaticSystemNode(node))
            return BuildRefreshOnlyMenu();

        var items = node.FolderKind switch
        {
            ObjectExplorerFolderKind.Server => BuildServerMenu(node),
            ObjectExplorerFolderKind.Databases => BuildDatabasesFolderMenu(node),
            ObjectExplorerFolderKind.SystemDatabases => BuildSystemDatabasesFolderMenu(),
            ObjectExplorerFolderKind.DatabaseSnapshots => BuildDatabaseSnapshotsFolderMenu(),
            ObjectExplorerFolderKind.Database => BuildDatabaseMenu(node),
            ObjectExplorerFolderKind.Table or ObjectExplorerFolderKind.View => BuildTabularObjectMenu(node, options),

            // Tables and views folders and table child folders (OE-004 §6.4, §6.6, §6.11)
            ObjectExplorerFolderKind.Tables => BuildTablesFolderMenu(node),
            ObjectExplorerFolderKind.Views => BuildViewsFolderMenu(node),
            ObjectExplorerFolderKind.Synonyms => BuildSynonymsFolderMenu(node),
            ObjectExplorerFolderKind.SystemTables
                or ObjectExplorerFolderKind.SystemViews
                or ObjectExplorerFolderKind.FileTables
                or ObjectExplorerFolderKind.ExternalTables
                or ObjectExplorerFolderKind.GraphTables => BuildSystemFolderMenu(node),
            ObjectExplorerFolderKind.Columns => BuildColumnsFolderMenu(node),
            ObjectExplorerFolderKind.Keys => BuildKeysFolderMenu(),
            ObjectExplorerFolderKind.Constraints => BuildConstraintsFolderMenu(),
            ObjectExplorerFolderKind.Triggers => BuildTriggersFolderMenu(),
            ObjectExplorerFolderKind.Indexes => BuildIndexesFolderMenu(node),
            ObjectExplorerFolderKind.Statistics => BuildStatisticsFolderMenu(),

            // Programmability folders and objects (OE-004 §6.4, §6.8, §6.9, §6.11)
            ObjectExplorerFolderKind.Programmability => BuildRefreshOnlyMenu(),
            ObjectExplorerFolderKind.StoredProcedures => BuildStoredProceduresFolderMenu(node),
            ObjectExplorerFolderKind.SystemStoredProcedures => BuildSystemFolderMenu(node),
            ObjectExplorerFolderKind.StoredProcedure => BuildStoredProcedureMenu(node),
            ObjectExplorerFolderKind.Functions => BuildFunctionsFolderMenu(),
            ObjectExplorerFolderKind.TableValuedFunctions => BuildTableValuedFunctionsFolderMenu(node),
            ObjectExplorerFolderKind.TableValuedFunction => BuildTableValuedFunctionMenu(node),
            ObjectExplorerFolderKind.ScalarValuedFunctions => BuildScalarValuedFunctionsFolderMenu(node),
            ObjectExplorerFolderKind.ScalarValuedFunction => BuildScalarValuedFunctionMenu(node),
            ObjectExplorerFolderKind.AggregateFunctions => BuildRefreshOnlyMenu(),
            ObjectExplorerFolderKind.AggregateFunction => BuildAggregateFunctionMenu(node),
            ObjectExplorerFolderKind.SystemFunctions => BuildRefreshOnlyMenu(),
            ObjectExplorerFolderKind.Parameters => BuildRefreshOnlyMenu(),
            ObjectExplorerFolderKind.DatabaseTriggers => BuildDatabaseTriggersFolderMenu(),
            ObjectExplorerFolderKind.UserDefinedDataTypes => BuildUserDefinedDataTypesFolderMenu(node),
            ObjectExplorerFolderKind.UserDefinedTableTypes => BuildUserDefinedTableTypesFolderMenu(node),
            ObjectExplorerFolderKind.Sequences => BuildSequencesFolderMenu(node),
            ObjectExplorerFolderKind.Types
                or ObjectExplorerFolderKind.SystemDataTypes => BuildRefreshOnlyMenu(),

            // Server and database security folders (OE-004 §6.10)
            ObjectExplorerFolderKind.Security => BuildServerSecurityFolderMenu(),
            ObjectExplorerFolderKind.Logins => BuildLoginsFolderMenu(node),
            ObjectExplorerFolderKind.ServerRoles => BuildServerRolesFolderMenu(node),
            ObjectExplorerFolderKind.Credentials => BuildRefreshOnlyMenu(),
            ObjectExplorerFolderKind.DatabaseSecurity => BuildDatabaseSecurityFolderMenu(),
            ObjectExplorerFolderKind.Users => BuildUsersFolderMenu(node),
            ObjectExplorerFolderKind.Roles => BuildDatabaseRolesParentFolderMenu(),
            ObjectExplorerFolderKind.DatabaseRoles => BuildDatabaseRolesFolderMenu(node),
            ObjectExplorerFolderKind.ApplicationRoles => BuildSystemFolderMenu(node),
            ObjectExplorerFolderKind.Schemas => BuildSchemasFolderMenu(node),

            // Group by schema subfolder (OE-002 §7.5 †): Refresh reloads the grouped folder.
            ObjectExplorerFolderKind.SchemaGroup => BuildRefreshOnlyMenu(),

            // XEvent Profiler folder (C-XEVENT): Refresh; Reports is dropped (OE-004 §6.11).
            ObjectExplorerFolderKind.XEventProfiler => BuildRefreshOnlyMenu(),

            // Query Store folder (P2-015 §6): Refresh.
            ObjectExplorerFolderKind.QueryStore => BuildRefreshOnlyMenu(),

            // SQL Server Agent subtree (P2-013 §6)
            _ when IsAgentNode(node) => BuildAgentMenu(node),

            _ => BuildNodeByKindMenu(node)
        };

        return NormalizeSeparators(items);
    }

    /// <summary>Returns true when <paramref name="nodes"/> is non-empty, belongs to one server, and every
    /// node can be deleted through DLG-011 (OE-008 §6, DLG-011 §7.1, §7.7).</summary>
    public static bool CanDeleteAll(IReadOnlyList<ObjectExplorerNode> nodes)
    {
        ArgumentNullException.ThrowIfNull(nodes);
        if (nodes.Count == 0)
            return false;

        var serverRoot = nodes[0].ServerRoot;
        foreach (var node in nodes)
        {
            if (node is null || !ReferenceEquals(node.ServerRoot, serverRoot) || !DeleteObjectModel.CanDelete(node))
                return false;
        }
        return true;
    }

    /// <summary>Builds the Object Explorer Details context menu for the selected row(s) (OE-008 §6).
    /// A single row receives the equivalent Object Explorer menu (OE-004); several rows receive only
    /// commands supporting multiple objects: <c>Script &lt;Type&gt; as ▸</c>, <c>Delete</c>, and
    /// <c>Refresh</c>.</summary>
    public static IReadOnlyList<ObjectExplorerContextMenuItem> BuildMultiSelect(
        IReadOnlyList<ObjectExplorerNode> nodes,
        ObjectExplorerContextMenuOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(nodes);
        if (nodes.Count == 0)
            return [];
        if (nodes.Count == 1)
            return Build(nodes[0], options);

        var items = new List<ObjectExplorerContextMenuItem>(4);
        if (ScriptAsMenuBuilder.BuildMenu(nodes) is { } scriptAsMenu)
            items.Add(ObjectExplorerContextMenuItem.ScriptAs(scriptAsMenu));

        if (CanDeleteAll(nodes))
            items.Add(DeleteItem());

        items.Add(ObjectExplorerContextMenuItem.Separator());
        items.Add(RefreshItem());
        return NormalizeSeparators(items);
    }

    /// <summary>Returns true when <paramref name="node"/> is a system stored procedure.</summary>
    public static bool IsSystemStoredProcedure(ObjectExplorerNode node)
    {
        ArgumentNullException.ThrowIfNull(node);
        return node.FolderKind == ObjectExplorerFolderKind.StoredProcedure &&
            node.Parent?.FolderKind == ObjectExplorerFolderKind.SystemStoredProcedures;
    }

    /// <summary>Returns true when a role node is server-scoped rather than database-scoped.</summary>
    public static bool IsServerRole(ObjectExplorerNode node)
    {
        ArgumentNullException.ThrowIfNull(node);
        if (node.Kind != ObjectExplorerNodeKind.Role)
            return false;
        if (node.Parent?.FolderKind == ObjectExplorerFolderKind.ServerRoles)
            return true;
        if (node.Parent?.FolderKind == ObjectExplorerFolderKind.DatabaseRoles)
            return false;
        return string.IsNullOrWhiteSpace(ResolveDatabaseName(node));
    }

    /// <summary>Returns true when <paramref name="node"/> supports the Modify command via ALTER scripting
    /// (OE-004 §6.8, §6.9).</summary>
    public static bool CanModifyViaAlterScript(ObjectExplorerNode node)
    {
        ArgumentNullException.ThrowIfNull(node);
        if (IsSystemStoredProcedure(node))
            return false;
        return ScriptAsMenuBuilder.TryCreateRequest(node) is { } request &&
            ScriptAsMenuBuilder.IsActionSupported(
                request.ObjectType,
                ScriptAsAction.Alter,
                request.IsSystemObject,
                request.IsIndexStatistic);
    }

    private static string? ResolveDatabaseName(ObjectExplorerNode node)
    {
        for (var current = node; current != null; current = current.Parent)
        {
            if (!string.IsNullOrWhiteSpace(current.DatabaseName))
                return current.DatabaseName;
        }
        return null;
    }

    /// <summary>OE-004 §6.1 (C-SERVER): Connect..., Disconnect, Register..., ---, New Query, ---,
    /// Activity Monitor (P2-002), ---, Reports ▸, ---, Refresh, Properties. No bold item.</summary>
    private static List<ObjectExplorerContextMenuItem> BuildServerMenu(ObjectExplorerNode node) => [.. NormalizeSeparators(
    [
        ObjectExplorerContextMenuItem.Action("ObjectExplorerConnect", "ObjectExplorerConnectServer", "Connect...", "ConnectObjectExplorer"),
        ObjectExplorerContextMenuItem.Action("ObjectExplorerDisconnect", "ObjectExplorerDisconnect", "Disconnect", "DisconnectObjectExplorer"),
        ObjectExplorerContextMenuItem.Action("ObjectExplorerRegister", "ObjectExplorerRegister", "Register...", "RegisterServer"),
        ObjectExplorerContextMenuItem.Separator(),
        ObjectExplorerContextMenuItem.Action("ObjectExplorerNewQuery", "ObjectExplorerNewQuery", "New Query", NewQueryCommandName),
        ObjectExplorerContextMenuItem.Separator(),
        ObjectExplorerContextMenuItem.Action("ObjectExplorerActivityMonitor", "ObjectExplorerActivityMonitor", "Activity Monitor", "ActivityMonitor"),
        ObjectExplorerContextMenuItem.Separator(),
        .. BuildReportsSubmenu(ReportScope.Server, node),
        ObjectExplorerContextMenuItem.Separator(),
        ObjectExplorerContextMenuItem.Action("Refresh", "Refresh", "Refresh", "RefreshObjectExplorer"),
        ObjectExplorerContextMenuItem.Action("ObjectExplorerProperties", "ObjectExplorerProperties", "Properties", "NodeProperties")
    ])];

    /// <summary>Command that opens the standard report whose id is the command parameter (P2-016).</summary>
    public const string OpenStandardReportCommandName = "OpenStandardReport";

    /// <summary>P2-016 §4, §6: Reports ▸ Standard Reports ▸ &lt;report&gt; on server and database nodes, listing
    /// the built-in reports in TSDM order. The reference's Custom Reports... entry is dropped; with no
    /// built-in report for the scope the submenu stays hidden. Reports that read the default trace (‡) are listed
    /// only when the server reports it enabled.</summary>
    private static List<ObjectExplorerContextMenuItem> BuildReportsSubmenu(ReportScope scope, ObjectExplorerNode node)
    {
        var defaultTrace = node.ServerRoot.Connection?.Facts.DefaultTraceEnabled == true;
        var reports = StandardReportCatalog.For(scope).Where(report => !report.RequiresDefaultTrace || defaultTrace).ToList();
        if (reports.Count == 0)
            return [];

        var standard = ObjectExplorerContextMenuItem.Submenu(
            "ObjectExplorerStandardReports",
            "ObjectExplorerStandardReports",
            "Standard Reports",
            reports.Select(report => new ObjectExplorerContextMenuItem(
                "ObjectExplorerReport" + report.Id,
                report.Title,
                report.Id,
                OpenStandardReportCommandName,
                CommandParameter: report.Id)).ToArray());
        return [ObjectExplorerContextMenuItem.Submenu("ObjectExplorerReports", "ObjectExplorerReports", "Reports", [standard])];
    }

    /// <summary>OE-004 §6.2 (C-DATABASES): New Database..., ---, Restore Database...,
    /// Restore Files and Filegroups..., ---, Filter ▸, ---, Refresh. Attach... and Reports ▸ hidden in phase 1.</summary>
    private static List<ObjectExplorerContextMenuItem> BuildDatabasesFolderMenu(ObjectExplorerNode node) =>
    [
        ObjectExplorerContextMenuItem.Action("ObjectExplorerNewDatabase", "ObjectExplorerNewDatabase", "New Database...", "NewDatabase"),
        ObjectExplorerContextMenuItem.Separator(),
        ObjectExplorerContextMenuItem.Action("ObjectExplorerRestoreDatabase", "ObjectExplorerRestoreDatabase", "Restore Database...", "RestoreDatabase"),
        ObjectExplorerContextMenuItem.Action("ObjectExplorerRestoreFilesAndFilegroups", "ObjectExplorerRestoreFilesAndFilegroups", "Restore Files and Filegroups...", "RestoreFilesAndFilegroups", isEnabled: false),
        ObjectExplorerContextMenuItem.Separator(),
        BuildFilterSubmenu(node),
        ObjectExplorerContextMenuItem.Separator(),
        ObjectExplorerContextMenuItem.Action("Refresh", "Refresh", "Refresh", "RefreshObjectExplorer")
    ];

    /// <summary>OE-004 §6.2 (C-SYSDATABASES): Restore Database..., Restore Files and Filegroups...,
    /// ---, Refresh. Reports ▸ is hidden: only server and database nodes have Standard Reports (P2-016 §4).</summary>
    private static List<ObjectExplorerContextMenuItem> BuildSystemDatabasesFolderMenu() =>
    [
        ObjectExplorerContextMenuItem.Action("ObjectExplorerRestoreDatabase", "ObjectExplorerRestoreDatabase", "Restore Database...", "RestoreDatabase"),
        ObjectExplorerContextMenuItem.Action("ObjectExplorerRestoreFilesAndFilegroups", "ObjectExplorerRestoreFilesAndFilegroups", "Restore Files and Filegroups...", "RestoreFilesAndFilegroups", isEnabled: false),
        ObjectExplorerContextMenuItem.Separator(),
        ObjectExplorerContextMenuItem.Action("Refresh", "Refresh", "Refresh", "RefreshObjectExplorer")
    ];

    /// <summary>OE-004 §6.2 (C-SNAPSHOTS): Refresh. Reports ▸ is hidden (P2-016 §4).</summary>
    private static List<ObjectExplorerContextMenuItem> BuildDatabaseSnapshotsFolderMenu() =>
    [
        ObjectExplorerContextMenuItem.Action("Refresh", "Refresh", "Refresh", "RefreshObjectExplorer")
    ];

    /// <summary>OE-004 §6.3 (C-DATABASE) and §6.3.1 (C-DATABASE-TASKS).</summary>
    private static List<ObjectExplorerContextMenuItem> BuildDatabaseMenu(ObjectExplorerNode node)
    {
        var isSystem = IsSystemDatabase(node);
        var items = new List<ObjectExplorerContextMenuItem>
        {
            ObjectExplorerContextMenuItem.Action("ObjectExplorerNewDatabase", "ObjectExplorerNewDatabase", "New Database...", "NewDatabase"),
            ObjectExplorerContextMenuItem.Action("ObjectExplorerNewQuery", "ObjectExplorerNewQuery", "New Query", NewQueryCommandName)
        };

        if (ScriptAsMenuBuilder.BuildMenu(node) is { } scriptAsMenu)
            items.Add(ObjectExplorerContextMenuItem.ScriptAs(scriptAsMenu));

        items.Add(ObjectExplorerContextMenuItem.Separator());
        items.Add(BuildDatabaseTasksSubmenu(node, isSystem));
        items.Add(ObjectExplorerContextMenuItem.Separator());
        if (BuildReportsSubmenu(ReportScope.Database, node) is { Count: > 0 } reports)
        {
            items.AddRange(reports);
            items.Add(ObjectExplorerContextMenuItem.Separator());
        }

        if (!isSystem)
        {
            items.Add(ObjectExplorerContextMenuItem.Action("ObjectExplorerRename", "ObjectExplorerRename", "Rename", "Rename"));
            items.Add(ObjectExplorerContextMenuItem.Action("ObjectExplorerDelete", "ObjectExplorerDelete", "Delete", "Delete"));
            items.Add(ObjectExplorerContextMenuItem.Separator());
        }

        items.Add(ObjectExplorerContextMenuItem.Action("Refresh", "Refresh", "Refresh", "RefreshObjectExplorer"));
        items.Add(ObjectExplorerContextMenuItem.Action("ObjectExplorerProperties", "ObjectExplorerProperties", "Properties", "NodeProperties"));
        return items;
    }

    /// <summary>OE-004 §6.3.1 (C-DATABASE-TASKS): Detach... hidden in phase 1; system databases are
    /// limited to Shrink ▸, Back Up..., Generate Scripts...; Take Offline and Bring Online are
    /// mutually exclusive based on online/offline state.</summary>
    private static ObjectExplorerContextMenuItem BuildDatabaseTasksSubmenu(ObjectExplorerNode node, bool isSystem)
    {
        var shrinkSubmenu = ObjectExplorerContextMenuItem.Submenu(
            "ObjectExplorerShrink",
            "ObjectExplorerShrink",
            "Shrink",
            [
                ObjectExplorerContextMenuItem.Action("ObjectExplorerShrinkDatabase", "ObjectExplorerShrinkDatabase", "Database", "ShrinkDatabase", isEnabled: false),
                ObjectExplorerContextMenuItem.Action("ObjectExplorerShrinkFiles", "ObjectExplorerShrinkFiles", "Files", "ShrinkFiles", isEnabled: false)
            ],
            isEnabled: false);

        if (isSystem)
        {
            return ObjectExplorerContextMenuItem.Submenu(
                "ObjectExplorerTasks",
                "ObjectExplorerTasks",
                "Tasks",
                NormalizeSeparators(
                [
                    shrinkSubmenu,
                    ObjectExplorerContextMenuItem.Separator(),
                    ObjectExplorerContextMenuItem.Action("ObjectExplorerBackUp", "ObjectExplorerBackUp", "Back Up...", "BackUpDatabase", isEnabled: CanBackUpDatabase(node)),
                    ObjectExplorerContextMenuItem.Separator(),
                    ObjectExplorerContextMenuItem.Action("ObjectExplorerGenerateScripts", "ObjectExplorerGenerateScripts", "Generate Scripts...", "GenerateScripts")
                ]));
        }

        var isOffline = IsOfflineDatabase(node);
        var isSnapshot = IsDatabaseSnapshot(node);
        var restoreSubmenu = ObjectExplorerContextMenuItem.Submenu(
            "ObjectExplorerRestore",
            "ObjectExplorerRestore",
            "Restore",
            [
                ObjectExplorerContextMenuItem.Action("ObjectExplorerRestoreDatabaseSubitem", "ObjectExplorerRestoreDatabaseSubitem", "Database...", "RestoreDatabase"),
                ObjectExplorerContextMenuItem.Action("ObjectExplorerRestoreFilesAndFilegroupsSubitem", "ObjectExplorerRestoreFilesAndFilegroupsSubitem", "Files and Filegroups...", "RestoreFilesAndFilegroups", isEnabled: false),
                ObjectExplorerContextMenuItem.Action("ObjectExplorerRestoreTransactionLog", "ObjectExplorerRestoreTransactionLog", "Transaction Log...", "RestoreTransactionLog", isEnabled: false)
            ]);

        return ObjectExplorerContextMenuItem.Submenu(
            "ObjectExplorerTasks",
            "ObjectExplorerTasks",
            "Tasks",
            NormalizeSeparators(
            [
                ObjectExplorerContextMenuItem.Action("ObjectExplorerTakeOffline", "ObjectExplorerTakeOffline", "Take Offline", "TakeDatabaseOffline", isEnabled: !isSnapshot && !isOffline),
                ObjectExplorerContextMenuItem.Action("ObjectExplorerBringOnline", "ObjectExplorerBringOnline", "Bring Online", "BringDatabaseOnline", isEnabled: !isSnapshot && isOffline),
                ObjectExplorerContextMenuItem.Separator(),
                shrinkSubmenu,
                ObjectExplorerContextMenuItem.Separator(),
                ObjectExplorerContextMenuItem.Action("ObjectExplorerBackUp", "ObjectExplorerBackUp", "Back Up...", "BackUpDatabase", isEnabled: CanBackUpDatabase(node)),
                restoreSubmenu,
                ObjectExplorerContextMenuItem.Separator(),
                ObjectExplorerContextMenuItem.Action("ObjectExplorerGenerateScripts", "ObjectExplorerGenerateScripts", "Generate Scripts...", "GenerateScripts"),
                ObjectExplorerContextMenuItem.Separator(),
                ObjectExplorerContextMenuItem.Action("ObjectExplorerImportFlatFile", "ObjectExplorerImportFlatFile", "Import Flat File...", "ImportFlatFile", isEnabled: FlatFileImport.CanOpen(node)),
                ObjectExplorerContextMenuItem.Action("ObjectExplorerImportData", "ObjectExplorerImportData", "Import Data...", "ImportData", isEnabled: ImportExportWizard.CanImport(node)),
                ObjectExplorerContextMenuItem.Action("ObjectExplorerExportData", "ObjectExplorerExportData", "Export Data...", "ExportData", isEnabled: ImportExportWizard.CanExport(node))
            ]));
    }

    /// <summary>OE-004 §6.5 (C-TABLE) and §6.7 (C-VIEW) menus. Tables: New Table..., Design, Select Top n
    /// Rows, Edit Top n Rows, Script Table as ▸, View Dependencies, ---, Rename, Delete, ---, Refresh,
    /// Properties. Storage ▸ (`could`) is hidden in phase 1. Views: New View... in place of New Table...;
    /// Design is hidden because the View Designer is out of scope. System tables and system views have no
    /// Design, Rename or Delete. No bold item.</summary>
    private static List<ObjectExplorerContextMenuItem> BuildTabularObjectMenu(
        ObjectExplorerNode node,
        ObjectExplorerContextMenuOptions options)
    {
        var isTable = node.FolderKind == ObjectExplorerFolderKind.Table;
        var isSystem = isTable ? IsSystemTable(node) : IsSystemView(node);
        var selectLabel = options.SelectTopRows <= 0
            ? "Select All Rows"
            : $"Select Top {options.SelectTopRows} Rows";
        var editLabel = options.EditTopRows <= 0
            ? "Edit All Rows"
            : $"Edit Top {options.EditTopRows} Rows";

        var items = new List<ObjectExplorerContextMenuItem>
        {
            isTable
                ? Item("ObjectExplorerNewTable", "New Table...", NewTableCommandName)
                : Item("ObjectExplorerNewView", "New View...", "NewView")
        };

        if (isTable && !isSystem)
            items.Add(Item("ObjectExplorerDesign", "Design", DesignTableCommandName));

        items.Add(ObjectExplorerContextMenuItem.Action(
            "ObjectExplorerSelectTopRows",
            options.SelectTopRows <= 0 ? "ObjectExplorerSelectAllRows" : "ObjectExplorerSelectTopRows",
            selectLabel,
            "SelectTopRows"));
        items.Add(ObjectExplorerContextMenuItem.Action(
            "ObjectExplorerEditTopRows",
            options.EditTopRows <= 0 ? "ObjectExplorerEditAllRows" : "ObjectExplorerEditTopRows",
            editLabel,
            "EditTopRows"));

        if (ScriptAsMenuBuilder.BuildMenu(node) is { } scriptAsMenu)
            items.Add(ObjectExplorerContextMenuItem.ScriptAs(scriptAsMenu));

        items.Add(ViewDependenciesItem());
        items.Add(ObjectExplorerContextMenuItem.Separator());
        if (!isSystem)
        {
            items.Add(RenameItem());
            items.Add(DeleteItem());
            items.Add(ObjectExplorerContextMenuItem.Separator());
        }
        items.Add(RefreshItem());
        items.Add(PropertiesItem());
        return items;
    }

    /// <summary>Returns true when <paramref name="node"/> is a system table (OE-004 §6.5).</summary>
    public static bool IsSystemTable(ObjectExplorerNode node)
    {
        ArgumentNullException.ThrowIfNull(node);
        return node.FolderKind == ObjectExplorerFolderKind.Table &&
            (node.Kind == ObjectExplorerNodeKind.SystemTable ||
             node.Parent?.FolderKind == ObjectExplorerFolderKind.SystemTables);
    }

    /// <summary>Returns true when <paramref name="node"/> is a system view (OE-004 §6.7 †).</summary>
    public static bool IsSystemView(ObjectExplorerNode node)
    {
        ArgumentNullException.ThrowIfNull(node);
        return node.FolderKind == ObjectExplorerFolderKind.View &&
            node.Parent?.FolderKind == ObjectExplorerFolderKind.SystemViews;
    }

    /// <summary>Returns the Tables folder of <paramref name="databaseName"/> under <paramref name="serverRoot"/>
    /// (Databases ▸ database ▸ Tables), or null when that branch is not loaded (DLG-008 §7 New table 4).</summary>
    public static ObjectExplorerNode? FindTablesFolder(ObjectExplorerNode serverRoot, string databaseName)
    {
        ArgumentNullException.ThrowIfNull(serverRoot);
        var database = serverRoot.Children
            .Where(child => child.FolderKind == ObjectExplorerFolderKind.Databases)
            .SelectMany(folder => folder.Children)
            .FirstOrDefault(child => child.FolderKind == ObjectExplorerFolderKind.Database &&
                                     string.Equals(child.DatabaseName, databaseName, StringComparison.OrdinalIgnoreCase));
        return database?.Children.FirstOrDefault(child => child.FolderKind == ObjectExplorerFolderKind.Tables);
    }

    /// <summary>Returns the table or view that owns <paramref name="node"/> (a table child folder or item),
    /// or null when the node is not below a table or view.</summary>
    public static ObjectExplorerNode? FindParentTableOrView(ObjectExplorerNode node)
    {
        ArgumentNullException.ThrowIfNull(node);
        for (var current = node.Parent; current != null; current = current.Parent)
        {
            if (current.FolderKind is ObjectExplorerFolderKind.Table or ObjectExplorerFolderKind.View)
                return current;
        }
        return null;
    }

    /// <summary>Returns true when the loaded Indexes folder of the table or view that owns
    /// <paramref name="node"/> already contains a clustered (rowstore or columnstore) index. An Indexes
    /// folder that has not been loaded yet counts as having none (OE-004 §6.6, C-INDEX-NEW).</summary>
    public static bool HasClusteredIndex(ObjectExplorerNode node)
    {
        ArgumentNullException.ThrowIfNull(node);
        var owner = node.FolderKind is ObjectExplorerFolderKind.Table or ObjectExplorerFolderKind.View
            ? node
            : FindParentTableOrView(node);
        if (owner == null)
            return false;

        var indexes = owner.Children.FirstOrDefault(child => child.FolderKind == ObjectExplorerFolderKind.Indexes);
        return indexes != null && indexes.Children.Any(IsClusteredIndexNode);
    }

    private static bool IsClusteredIndexNode(ObjectExplorerNode index) =>
        index.Kind == ObjectExplorerNodeKind.ClusteredIndex ||
        index.LabelKey is "ObjectExplorerIndexClustered"
            or "ObjectExplorerIndexUniqueClustered"
            or "ObjectExplorerIndexNonUniqueClustered"
            or "ObjectExplorerIndexClusteredColumnstore";

    /// <summary>OE-004 §6.4 (C-TABLES): New ▸ (Table...), ---, Filter ▸, ---, Refresh. The special table
    /// kinds of the reference's New ▸ submenu are not carried over.</summary>
    private static List<ObjectExplorerContextMenuItem> BuildTablesFolderMenu(ObjectExplorerNode node) =>
    [
        ObjectExplorerContextMenuItem.Submenu(
            "ObjectExplorerNew",
            "ObjectExplorerNew",
            "New",
            [Item("ObjectExplorerNewTableSubitem", "Table...", NewTableCommandName)]),
        ObjectExplorerContextMenuItem.Separator(),
        BuildFilterSubmenu(node),
        ObjectExplorerContextMenuItem.Separator(),
        RefreshItem()
    ];

    /// <summary>OE-004 §6.4 (C-VIEWS): New View..., ---, Filter ▸, ---, Refresh.</summary>
    private static List<ObjectExplorerContextMenuItem> BuildViewsFolderMenu(ObjectExplorerNode node) =>
    [
        Item("ObjectExplorerNewView", "New View...", ObjectExplorerNewObjectTemplates.NewViewCommandName),
        ObjectExplorerContextMenuItem.Separator(),
        BuildFilterSubmenu(node),
        ObjectExplorerContextMenuItem.Separator(),
        RefreshItem()
    ];

    /// <summary>OE-004 §6.4: Synonyms folder — New Synonym..., ---, Filter ▸, ---, Refresh.</summary>
    private static List<ObjectExplorerContextMenuItem> BuildSynonymsFolderMenu(ObjectExplorerNode node) =>
    [
        Item("ObjectExplorerNewSynonym", "New Synonym...", ObjectExplorerNewObjectTemplates.NewSynonymCommandName),
        ObjectExplorerContextMenuItem.Separator(),
        BuildFilterSubmenu(node),
        ObjectExplorerContextMenuItem.Separator(),
        RefreshItem()
    ];

    /// <summary>OE-004 §6.4: Database Triggers folder — New Database Trigger..., ---, Refresh.</summary>
    private static List<ObjectExplorerContextMenuItem> BuildDatabaseTriggersFolderMenu() =>
    [
        Item("ObjectExplorerNewDatabaseTrigger", "New Database Trigger...", ObjectExplorerNewObjectTemplates.NewDatabaseTriggerCommandName),
        ObjectExplorerContextMenuItem.Separator(),
        RefreshItem()
    ];

    /// <summary>OE-004 §6.4: User-Defined Data Types folder — New User-Defined Data Type..., ---, Filter ▸, ---, Refresh.</summary>
    private static List<ObjectExplorerContextMenuItem> BuildUserDefinedDataTypesFolderMenu(ObjectExplorerNode node) =>
    [
        Item("ObjectExplorerNewUserDefinedDataType", "New User-Defined Data Type...", ObjectExplorerNewObjectTemplates.NewUserDefinedDataTypeCommandName),
        ObjectExplorerContextMenuItem.Separator(),
        BuildFilterSubmenu(node),
        ObjectExplorerContextMenuItem.Separator(),
        RefreshItem()
    ];

    /// <summary>OE-004 §6.4: User-Defined Table Types folder — New User-Defined Table Type..., ---, Filter ▸, ---, Refresh.</summary>
    private static List<ObjectExplorerContextMenuItem> BuildUserDefinedTableTypesFolderMenu(ObjectExplorerNode node) =>
    [
        Item("ObjectExplorerNewUserDefinedTableType", "New User-Defined Table Type...", ObjectExplorerNewObjectTemplates.NewUserDefinedTableTypeCommandName),
        ObjectExplorerContextMenuItem.Separator(),
        BuildFilterSubmenu(node),
        ObjectExplorerContextMenuItem.Separator(),
        RefreshItem()
    ];

    /// <summary>OE-004 §6.4: Sequences folder — New Sequence..., ---, Filter ▸, ---, Refresh.</summary>
    private static List<ObjectExplorerContextMenuItem> BuildSequencesFolderMenu(ObjectExplorerNode node) =>
    [
        Item("ObjectExplorerNewSequence", "New Sequence...", ObjectExplorerNewObjectTemplates.NewSequenceCommandName),
        ObjectExplorerContextMenuItem.Separator(),
        BuildFilterSubmenu(node),
        ObjectExplorerContextMenuItem.Separator(),
        RefreshItem()
    ];

    /// <summary>OE-004 §6.6 (C-COLUMNS): New Column..., ---, Refresh. View columns cannot be added in a
    /// designer, so a view's Columns folder shows Refresh only †.</summary>
    private static List<ObjectExplorerContextMenuItem> BuildColumnsFolderMenu(ObjectExplorerNode node)
    {
        if (FindParentTableOrView(node)?.FolderKind == ObjectExplorerFolderKind.View)
            return BuildRefreshOnlyMenu();

        return
        [
            Item("ObjectExplorerNewColumn", "New Column...", NewColumnCommandName),
            ObjectExplorerContextMenuItem.Separator(),
            RefreshItem()
        ];
    }

    /// <summary>OE-004 §6.6 (C-KEYS): New Foreign Key..., ---, Refresh.</summary>
    private static List<ObjectExplorerContextMenuItem> BuildKeysFolderMenu() =>
    [
        Item("ObjectExplorerNewForeignKey", "New Foreign Key...", NewForeignKeyCommandName),
        ObjectExplorerContextMenuItem.Separator(),
        RefreshItem()
    ];

    /// <summary>OE-004 §6.6 (C-CONSTRAINTS): New Constraint..., ---, Refresh.</summary>
    private static List<ObjectExplorerContextMenuItem> BuildConstraintsFolderMenu() =>
    [
        Item("ObjectExplorerNewConstraint", "New Constraint...", NewConstraintCommandName),
        ObjectExplorerContextMenuItem.Separator(),
        RefreshItem()
    ];

    /// <summary>OE-004 §6.6 (C-TRIGGERS): New Trigger..., ---, Refresh.</summary>
    private static List<ObjectExplorerContextMenuItem> BuildTriggersFolderMenu() =>
    [
        Item("ObjectExplorerNewTrigger", "New Trigger...", "NewTrigger"),
        ObjectExplorerContextMenuItem.Separator(),
        RefreshItem()
    ];

    /// <summary>OE-004 §6.6 (C-INDEXES): New Index ▸, Rebuild All, Reorganize All, Disable All, ---,
    /// Filter ▸, ---, Refresh.</summary>
    private static List<ObjectExplorerContextMenuItem> BuildIndexesFolderMenu(ObjectExplorerNode node) =>
    [
        BuildNewIndexSubmenu(node),
        Item("ObjectExplorerRebuildAll", "Rebuild All", "RebuildAllIndexes"),
        Item("ObjectExplorerReorganizeAll", "Reorganize All", "ReorganizeAllIndexes"),
        Item("ObjectExplorerDisableAll", "Disable All", "DisableAllIndexes"),
        ObjectExplorerContextMenuItem.Separator(),
        BuildFilterSubmenu(node),
        ObjectExplorerContextMenuItem.Separator(),
        RefreshItem()
    ];

    /// <summary>OE-004 §6.6 (C-STATISTICS): New Statistics..., ---, Refresh.</summary>
    private static List<ObjectExplorerContextMenuItem> BuildStatisticsFolderMenu() =>
    [
        Item("ObjectExplorerNewStatistics", "New Statistics...", "NewStatistics"),
        ObjectExplorerContextMenuItem.Separator(),
        RefreshItem()
    ];

    /// <summary>OE-004 §6.6 (C-INDEX-NEW): Clustered Index..., Non-Clustered Index..., Clustered
    /// Columnstore Index..., Non-Clustered Columnstore Index...; the clustered items are disabled when the
    /// table already has a clustered index.</summary>
    private static ObjectExplorerContextMenuItem BuildNewIndexSubmenu(ObjectExplorerNode node)
    {
        var hasClustered = HasClusteredIndex(node);
        return ObjectExplorerContextMenuItem.Submenu(
            "ObjectExplorerNewIndex",
            "ObjectExplorerNewIndex",
            "New Index",
            [
                Item("ObjectExplorerNewClusteredIndex", "Clustered Index...", "NewClusteredIndex", isEnabled: !hasClustered),
                Item("ObjectExplorerNewNonClusteredIndex", "Non-Clustered Index...", "NewNonClusteredIndex"),
                Item("ObjectExplorerNewClusteredColumnstoreIndex", "Clustered Columnstore Index...", "NewClusteredColumnstoreIndex", isEnabled: !hasClustered),
                Item("ObjectExplorerNewNonClusteredColumnstoreIndex", "Non-Clustered Columnstore Index...", "NewNonClusteredColumnstoreIndex")
            ]);
    }

    /// <summary>OE-004 §6.6 (C-COLUMN, C-COLUMN-PK): New Column..., Modify, ---, Rename, Delete, ---,
    /// Refresh, Properties (bold). View columns show Refresh and Properties (bold) only †.</summary>
    private static List<ObjectExplorerContextMenuItem> BuildColumnMenu(ObjectExplorerNode node)
    {
        if (FindParentTableOrView(node)?.FolderKind == ObjectExplorerFolderKind.View)
            return [RefreshItem(), PropertiesItem(isDefault: true)];

        return
        [
            Item("ObjectExplorerNewColumn", "New Column...", NewColumnCommandName),
            Item("ObjectExplorerModify", "Modify", DesignTableCommandName),
            ObjectExplorerContextMenuItem.Separator(),
            RenameItem(),
            DeleteItem(),
            ObjectExplorerContextMenuItem.Separator(),
            RefreshItem(),
            PropertiesItem(isDefault: true)
        ];
    }

    /// <summary>OE-004 §6.6 key and constraint menus (C-KEY-PK, C-KEY-UQ, C-KEY-FK, C-CONSTRAINT-CK,
    /// C-CONSTRAINT-DF). Modify (bold) opens the table designer on the matching page; default
    /// constraints have no Modify and no bold item.</summary>
    private static List<ObjectExplorerContextMenuItem> BuildKeyOrConstraintMenu(ObjectExplorerNode node)
    {
        var items = new List<ObjectExplorerContextMenuItem>();
        if (node.Kind == ObjectExplorerNodeKind.ForeignKey)
            items.Add(Item("ObjectExplorerNewForeignKey", "New Foreign Key...", NewForeignKeyCommandName));
        else if (node.Kind == ObjectExplorerNodeKind.CheckConstraint)
            items.Add(Item("ObjectExplorerNewConstraint", "New Constraint...", NewConstraintCommandName));

        if (ScriptAsMenuBuilder.BuildMenu(node) is { } scriptAsMenu)
            items.Add(ObjectExplorerContextMenuItem.ScriptAs(scriptAsMenu));

        if (node.Kind != ObjectExplorerNodeKind.DefaultConstraint)
            items.Add(Item("ObjectExplorerModify", "Modify", DesignTableCommandName, isDefault: true));

        items.Add(ObjectExplorerContextMenuItem.Separator());
        items.Add(RenameItem());
        items.Add(DeleteItem());
        items.Add(ObjectExplorerContextMenuItem.Separator());
        items.Add(RefreshItem());
        return items;
    }

    /// <summary>OE-004 §6.6 (C-TRIGGER): New Trigger..., Modify (bold), Script Trigger as ▸, View
    /// Dependencies, Enable, Disable, ---, Delete, ---, Refresh. Enable is disabled while the trigger is
    /// enabled and Disable while it is disabled.</summary>
    private static List<ObjectExplorerContextMenuItem> BuildTableTriggerMenu(ObjectExplorerNode node)
    {
        var isDisabled = node.Kind == ObjectExplorerNodeKind.DisabledTrigger;
        var items = new List<ObjectExplorerContextMenuItem>
        {
            Item("ObjectExplorerNewTrigger", "New Trigger...", "NewTrigger"),
            Item("ObjectExplorerModify", "Modify", "ModifyObject", isDefault: true)
        };

        if (ScriptAsMenuBuilder.BuildMenu(node) is { } scriptAsMenu)
            items.Add(ObjectExplorerContextMenuItem.ScriptAs(scriptAsMenu));

        items.Add(ViewDependenciesItem());
        items.Add(Item("ObjectExplorerEnable", "Enable", "EnableTrigger", isEnabled: isDisabled));
        items.Add(Item("ObjectExplorerDisable", "Disable", "DisableTrigger", isEnabled: !isDisabled));
        items.Add(ObjectExplorerContextMenuItem.Separator());
        items.Add(DeleteItem());
        items.Add(ObjectExplorerContextMenuItem.Separator());
        items.Add(RefreshItem());
        return items;
    }

    /// <summary>OE-004 §6.6 (C-INDEX-PK, C-INDEX-UQ, C-INDEX-NC): New Index ▸, Script Index as ▸, Rebuild,
    /// Reorganize, Disable, ---, Rename, Delete, ---, Refresh, Properties (bold). Reorganize and Disable are
    /// disabled on an index that is already disabled †.</summary>
    private static List<ObjectExplorerContextMenuItem> BuildIndexMenu(ObjectExplorerNode node)
    {
        var isDisabled = node.Kind == ObjectExplorerNodeKind.DisabledIndex;
        var items = new List<ObjectExplorerContextMenuItem> { BuildNewIndexSubmenu(node) };

        if (ScriptAsMenuBuilder.BuildMenu(node) is { } scriptAsMenu)
            items.Add(ObjectExplorerContextMenuItem.ScriptAs(scriptAsMenu));

        items.Add(Item("ObjectExplorerRebuild", "Rebuild", "RebuildIndex"));
        items.Add(Item("ObjectExplorerReorganize", "Reorganize", "ReorganizeIndex", isEnabled: !isDisabled));
        items.Add(Item("ObjectExplorerDisable", "Disable", "DisableIndex", isEnabled: !isDisabled));
        items.Add(ObjectExplorerContextMenuItem.Separator());
        items.Add(RenameItem());
        items.Add(DeleteItem());
        items.Add(ObjectExplorerContextMenuItem.Separator());
        items.Add(RefreshItem());
        items.Add(PropertiesItem(isDefault: true));
        return items;
    }

    /// <summary>OE-004 §6.6 (C-STATISTIC): New Statistics..., Script Statistic as ▸, ---, Delete, ---,
    /// Refresh, Properties (bold). Script and Delete are disabled for index statistics.</summary>
    private static List<ObjectExplorerContextMenuItem> BuildStatisticMenu(ObjectExplorerNode node)
    {
        var items = new List<ObjectExplorerContextMenuItem>
        {
            Item("ObjectExplorerNewStatistics", "New Statistics...", "NewStatistics")
        };

        if (ScriptAsMenuBuilder.BuildMenu(node) is { } scriptAsMenu)
            items.Add(ObjectExplorerContextMenuItem.ScriptAs(scriptAsMenu));

        items.Add(ObjectExplorerContextMenuItem.Separator());
        items.Add(DeleteItem(isEnabled: !node.IsIndexStatistic));
        items.Add(ObjectExplorerContextMenuItem.Separator());
        items.Add(RefreshItem());
        items.Add(PropertiesItem(isDefault: true));
        return items;
    }

    private static ObjectExplorerContextMenuItem Item(
        string name,
        string defaultLabel,
        string commandName,
        bool isDefault = false,
        bool isEnabled = true) =>
        ObjectExplorerContextMenuItem.Action(name, name, defaultLabel, commandName, isDefault, isEnabled);

    private static ObjectExplorerContextMenuItem RefreshItem() =>
        ObjectExplorerContextMenuItem.Action("Refresh", "Refresh", "Refresh", "RefreshObjectExplorer");

    private static ObjectExplorerContextMenuItem PropertiesItem(bool isDefault = false) =>
        Item("ObjectExplorerProperties", "Properties", "NodeProperties", isDefault);

    private static ObjectExplorerContextMenuItem RenameItem() =>
        Item("ObjectExplorerRename", "Rename", "Rename");

    private static ObjectExplorerContextMenuItem DeleteItem(bool isEnabled = true) =>
        Item("ObjectExplorerDelete", "Delete", "Delete", isEnabled: isEnabled);

    private static ObjectExplorerContextMenuItem ViewDependenciesItem() =>
        Item("ObjectExplorerViewDependencies", "View Dependencies", "ViewDependencies");

    /// <summary>Generic folder and leaf-object menu with OE-004 §5 bold default item support.</summary>
    private static List<ObjectExplorerContextMenuItem> BuildRefreshOnlyMenu() =>
    [
        ObjectExplorerContextMenuItem.Action("Refresh", "Refresh", "Refresh", "RefreshObjectExplorer")
    ];

    /// <summary>OE-004 §6.11 System folders: Filter ▸, ---, Refresh.</summary>
    private static List<ObjectExplorerContextMenuItem> BuildSystemFolderMenu(ObjectExplorerNode node)
    {
        var items = new List<ObjectExplorerContextMenuItem>();
        if (node.SupportsFiltering)
        {
            items.Add(BuildFilterSubmenu(node));
            items.Add(ObjectExplorerContextMenuItem.Separator());
        }
        items.Add(ObjectExplorerContextMenuItem.Action("Refresh", "Refresh", "Refresh", "RefreshObjectExplorer"));
        return items;
    }

    /// <summary>OE-004 §6.4 (C-PROCS): New ▸ (Stored Procedure...), ---, Filter ▸, ---, Refresh.
    /// Natively Compiled Stored Procedure is dropped.</summary>
    private static List<ObjectExplorerContextMenuItem> BuildStoredProceduresFolderMenu(ObjectExplorerNode node) =>
    [
        ObjectExplorerContextMenuItem.Submenu(
            "ObjectExplorerNew",
            "ObjectExplorerNew",
            "New",
            [
                ObjectExplorerContextMenuItem.Action(
                    "ObjectExplorerNewStoredProcedureSubitem",
                    "ObjectExplorerNewStoredProcedureSubitem",
                    "Stored Procedure...",
                    "NewStoredProcedure")
            ]),
        ObjectExplorerContextMenuItem.Separator(),
        BuildFilterSubmenu(node),
        ObjectExplorerContextMenuItem.Separator(),
        ObjectExplorerContextMenuItem.Action("Refresh", "Refresh", "Refresh", "RefreshObjectExplorer")
    ];

    /// <summary>OE-004 §6.8 (C-PROC): New Stored Procedure..., Modify, Execute Stored Procedure...,
    /// Script Stored Procedure as ▸, View Dependencies, ---, Rename, Delete, ---, Refresh, Properties.
    /// No bold item; double-click expands to Parameters.</summary>
    private static List<ObjectExplorerContextMenuItem> BuildStoredProcedureMenu(ObjectExplorerNode node)
    {
        var isSystem = IsSystemStoredProcedure(node);
        var items = new List<ObjectExplorerContextMenuItem>
        {
            ObjectExplorerContextMenuItem.Action("ObjectExplorerNewStoredProcedure", "ObjectExplorerNewStoredProcedure", "New Stored Procedure...", "NewStoredProcedure")
        };

        if (!isSystem)
            items.Add(ObjectExplorerContextMenuItem.Action("ObjectExplorerModify", "ObjectExplorerModify", "Modify", "ModifyObject"));

        items.Add(ObjectExplorerContextMenuItem.Action("ObjectExplorerExecuteStoredProcedure", "ObjectExplorerExecuteStoredProcedure", "Execute Stored Procedure...", "ExecuteStoredProcedure"));

        if (ScriptAsMenuBuilder.BuildMenu(node) is { } scriptAsMenu)
            items.Add(ObjectExplorerContextMenuItem.ScriptAs(scriptAsMenu));

        items.Add(ObjectExplorerContextMenuItem.Action("ObjectExplorerViewDependencies", "ObjectExplorerViewDependencies", "View Dependencies", "ViewDependencies"));
        items.Add(ObjectExplorerContextMenuItem.Separator());

        if (!isSystem)
        {
            items.Add(ObjectExplorerContextMenuItem.Action("ObjectExplorerRename", "ObjectExplorerRename", "Rename", "Rename"));
            items.Add(ObjectExplorerContextMenuItem.Action("ObjectExplorerDelete", "ObjectExplorerDelete", "Delete", "Delete"));
            items.Add(ObjectExplorerContextMenuItem.Separator());
        }

        items.Add(ObjectExplorerContextMenuItem.Action("Refresh", "Refresh", "Refresh", "RefreshObjectExplorer"));
        items.Add(ObjectExplorerContextMenuItem.Action("ObjectExplorerProperties", "ObjectExplorerProperties", "Properties", "NodeProperties"));
        return items;
    }

    /// <summary>OE-004 §6.4 (C-FUNCTIONS): New ▸ (Inline/Multi-statement Table-valued, Scalar-valued), ---, Refresh (no Filter).</summary>
    private static List<ObjectExplorerContextMenuItem> BuildFunctionsFolderMenu() =>
    [
        ObjectExplorerContextMenuItem.Submenu(
            "ObjectExplorerNew",
            "ObjectExplorerNew",
            "New",
            [
                ObjectExplorerContextMenuItem.Action(
                    "ObjectExplorerNewInlineTableValuedFunctionSubitem",
                    "ObjectExplorerNewInlineTableValuedFunctionSubitem",
                    "Inline Table-valued Function...",
                    "NewInlineTableValuedFunction"),
                ObjectExplorerContextMenuItem.Action(
                    "ObjectExplorerNewMultiStatementTableValuedFunctionSubitem",
                    "ObjectExplorerNewMultiStatementTableValuedFunctionSubitem",
                    "Multi-statement Table-valued Function...",
                    "NewMultiStatementTableValuedFunction"),
                ObjectExplorerContextMenuItem.Action(
                    "ObjectExplorerNewScalarValuedFunctionSubitem",
                    "ObjectExplorerNewScalarValuedFunctionSubitem",
                    "Scalar-valued Function...",
                    "NewScalarValuedFunction")
            ]),
        ObjectExplorerContextMenuItem.Separator(),
        ObjectExplorerContextMenuItem.Action("Refresh", "Refresh", "Refresh", "RefreshObjectExplorer")
    ];

    /// <summary>OE-004 §6.4 (C-TVFS): New Inline Table-valued Function..., New Multi-statement Table-valued Function..., ---, Filter ▸, ---, Refresh.</summary>
    private static List<ObjectExplorerContextMenuItem> BuildTableValuedFunctionsFolderMenu(ObjectExplorerNode node) =>
    [
        ObjectExplorerContextMenuItem.Action("ObjectExplorerNewInlineTableValuedFunction", "ObjectExplorerNewInlineTableValuedFunction", "New Inline Table-valued Function...", "NewInlineTableValuedFunction"),
        ObjectExplorerContextMenuItem.Action("ObjectExplorerNewMultiStatementTableValuedFunction", "ObjectExplorerNewMultiStatementTableValuedFunction", "New Multi-statement Table-valued Function...", "NewMultiStatementTableValuedFunction"),
        ObjectExplorerContextMenuItem.Separator(),
        BuildFilterSubmenu(node),
        ObjectExplorerContextMenuItem.Separator(),
        ObjectExplorerContextMenuItem.Action("Refresh", "Refresh", "Refresh", "RefreshObjectExplorer")
    ];

    /// <summary>OE-004 §6.9 (C-TVF): New Inline..., New Multi-statement..., Modify, Script Function as ▸, View Dependencies, ---, Rename, Delete, ---, Refresh, Properties. No bold item.</summary>
    private static List<ObjectExplorerContextMenuItem> BuildTableValuedFunctionMenu(ObjectExplorerNode node)
    {
        var items = new List<ObjectExplorerContextMenuItem>
        {
            ObjectExplorerContextMenuItem.Action("ObjectExplorerNewInlineTableValuedFunction", "ObjectExplorerNewInlineTableValuedFunction", "New Inline Table-valued Function...", "NewInlineTableValuedFunction"),
            ObjectExplorerContextMenuItem.Action("ObjectExplorerNewMultiStatementTableValuedFunction", "ObjectExplorerNewMultiStatementTableValuedFunction", "New Multi-statement Table-valued Function...", "NewMultiStatementTableValuedFunction"),
            ObjectExplorerContextMenuItem.Action("ObjectExplorerModify", "ObjectExplorerModify", "Modify", "ModifyObject")
        };

        if (ScriptAsMenuBuilder.BuildMenu(node) is { } scriptAsMenu)
            items.Add(ObjectExplorerContextMenuItem.ScriptAs(scriptAsMenu));

        items.Add(ObjectExplorerContextMenuItem.Action("ObjectExplorerViewDependencies", "ObjectExplorerViewDependencies", "View Dependencies", "ViewDependencies"));
        items.Add(ObjectExplorerContextMenuItem.Separator());
        items.Add(ObjectExplorerContextMenuItem.Action("ObjectExplorerRename", "ObjectExplorerRename", "Rename", "Rename"));
        items.Add(ObjectExplorerContextMenuItem.Action("ObjectExplorerDelete", "ObjectExplorerDelete", "Delete", "Delete"));
        items.Add(ObjectExplorerContextMenuItem.Separator());
        items.Add(ObjectExplorerContextMenuItem.Action("Refresh", "Refresh", "Refresh", "RefreshObjectExplorer"));
        items.Add(ObjectExplorerContextMenuItem.Action("ObjectExplorerProperties", "ObjectExplorerProperties", "Properties", "NodeProperties"));
        return items;
    }

    /// <summary>OE-004 §6.4 (C-SCALARS): New Scalar-valued Function..., ---, Filter ▸, ---, Refresh.</summary>
    private static List<ObjectExplorerContextMenuItem> BuildScalarValuedFunctionsFolderMenu(ObjectExplorerNode node) =>
    [
        ObjectExplorerContextMenuItem.Action("ObjectExplorerNewScalarValuedFunction", "ObjectExplorerNewScalarValuedFunction", "New Scalar-valued Function...", "NewScalarValuedFunction"),
        ObjectExplorerContextMenuItem.Separator(),
        BuildFilterSubmenu(node),
        ObjectExplorerContextMenuItem.Separator(),
        ObjectExplorerContextMenuItem.Action("Refresh", "Refresh", "Refresh", "RefreshObjectExplorer")
    ];

    /// <summary>OE-004 §6.9 (C-SCALAR): New Scalar-valued Function..., Modify, Script Function as ▸, View Dependencies, ---, Rename, Delete, ---, Refresh, Properties. No bold item.</summary>
    private static List<ObjectExplorerContextMenuItem> BuildScalarValuedFunctionMenu(ObjectExplorerNode node)
    {
        var items = new List<ObjectExplorerContextMenuItem>
        {
            ObjectExplorerContextMenuItem.Action("ObjectExplorerNewScalarValuedFunction", "ObjectExplorerNewScalarValuedFunction", "New Scalar-valued Function...", "NewScalarValuedFunction"),
            ObjectExplorerContextMenuItem.Action("ObjectExplorerModify", "ObjectExplorerModify", "Modify", "ModifyObject")
        };

        if (ScriptAsMenuBuilder.BuildMenu(node) is { } scriptAsMenu)
            items.Add(ObjectExplorerContextMenuItem.ScriptAs(scriptAsMenu));

        items.Add(ObjectExplorerContextMenuItem.Action("ObjectExplorerViewDependencies", "ObjectExplorerViewDependencies", "View Dependencies", "ViewDependencies"));
        items.Add(ObjectExplorerContextMenuItem.Separator());
        items.Add(ObjectExplorerContextMenuItem.Action("ObjectExplorerRename", "ObjectExplorerRename", "Rename", "Rename"));
        items.Add(ObjectExplorerContextMenuItem.Action("ObjectExplorerDelete", "ObjectExplorerDelete", "Delete", "Delete"));
        items.Add(ObjectExplorerContextMenuItem.Separator());
        items.Add(ObjectExplorerContextMenuItem.Action("Refresh", "Refresh", "Refresh", "RefreshObjectExplorer"));
        items.Add(ObjectExplorerContextMenuItem.Action("ObjectExplorerProperties", "ObjectExplorerProperties", "Properties", "NodeProperties"));
        return items;
    }

    /// <summary>Aggregate function node: Script Function as ▸, View Dependencies, ---, Rename, Delete, ---, Refresh, Properties. No bold item.</summary>
    private static List<ObjectExplorerContextMenuItem> BuildAggregateFunctionMenu(ObjectExplorerNode node)
    {
        var items = new List<ObjectExplorerContextMenuItem>();
        if (ScriptAsMenuBuilder.BuildMenu(node) is { } scriptAsMenu)
            items.Add(ObjectExplorerContextMenuItem.ScriptAs(scriptAsMenu));

        items.Add(ObjectExplorerContextMenuItem.Action("ObjectExplorerViewDependencies", "ObjectExplorerViewDependencies", "View Dependencies", "ViewDependencies"));
        items.Add(ObjectExplorerContextMenuItem.Separator());
        items.Add(ObjectExplorerContextMenuItem.Action("ObjectExplorerRename", "ObjectExplorerRename", "Rename", "Rename"));
        items.Add(ObjectExplorerContextMenuItem.Action("ObjectExplorerDelete", "ObjectExplorerDelete", "Delete", "Delete"));
        items.Add(ObjectExplorerContextMenuItem.Separator());
        items.Add(ObjectExplorerContextMenuItem.Action("Refresh", "Refresh", "Refresh", "RefreshObjectExplorer"));
        items.Add(ObjectExplorerContextMenuItem.Action("ObjectExplorerProperties", "ObjectExplorerProperties", "Properties", "NodeProperties"));
        return items;
    }

    /// <summary>OE-004 §6.10 (C-SRVSECURITY): New ▸ (Login..., Server Role...), ---, Refresh.</summary>
    private static List<ObjectExplorerContextMenuItem> BuildServerSecurityFolderMenu() =>
    [
        ObjectExplorerContextMenuItem.Submenu(
            "ObjectExplorerNew",
            "ObjectExplorerNew",
            "New",
            [
                ObjectExplorerContextMenuItem.Action("ObjectExplorerNewLoginSubitem", "ObjectExplorerNewLoginSubitem", "Login...", "NewLogin"),
                ObjectExplorerContextMenuItem.Action("ObjectExplorerNewServerRoleSubitem", "ObjectExplorerNewServerRoleSubitem", "Server Role...", "NewServerRole")
            ]),
        ObjectExplorerContextMenuItem.Separator(),
        ObjectExplorerContextMenuItem.Action("Refresh", "Refresh", "Refresh", "RefreshObjectExplorer")
    ];

    /// <summary>OE-004 §6.10 (C-LOGINS): New Login..., Filter ▸, ---, Refresh.</summary>
    private static List<ObjectExplorerContextMenuItem> BuildLoginsFolderMenu(ObjectExplorerNode node) =>
    [
        ObjectExplorerContextMenuItem.Action("ObjectExplorerNewLogin", "ObjectExplorerNewLogin", "New Login...", "NewLogin"),
        BuildFilterSubmenu(node),
        ObjectExplorerContextMenuItem.Separator(),
        ObjectExplorerContextMenuItem.Action("Refresh", "Refresh", "Refresh", "RefreshObjectExplorer")
    ];

    /// <summary>OE-004 §6.10 (C-SRVROLES): New Server Role..., Filter ▸, ---, Refresh.</summary>
    private static List<ObjectExplorerContextMenuItem> BuildServerRolesFolderMenu(ObjectExplorerNode node) =>
    [
        ObjectExplorerContextMenuItem.Action("ObjectExplorerNewServerRole", "ObjectExplorerNewServerRole", "New Server Role...", "NewServerRole"),
        BuildFilterSubmenu(node),
        ObjectExplorerContextMenuItem.Separator(),
        ObjectExplorerContextMenuItem.Action("Refresh", "Refresh", "Refresh", "RefreshObjectExplorer")
    ];

    /// <summary>OE-004 §6.10 (C-DBSECURITY): New ▸ (User..., Database Role..., Schema...), ---, Refresh.</summary>
    private static List<ObjectExplorerContextMenuItem> BuildDatabaseSecurityFolderMenu() =>
    [
        ObjectExplorerContextMenuItem.Submenu(
            "ObjectExplorerNew",
            "ObjectExplorerNew",
            "New",
            [
                ObjectExplorerContextMenuItem.Action("ObjectExplorerNewUserSubitem", "ObjectExplorerNewUserSubitem", "User...", "NewUser"),
                ObjectExplorerContextMenuItem.Action("ObjectExplorerNewDatabaseRoleSubitem", "ObjectExplorerNewDatabaseRoleSubitem", "Database Role...", "NewDatabaseRole"),
                ObjectExplorerContextMenuItem.Action("ObjectExplorerNewSchemaSubitem", "ObjectExplorerNewSchemaSubitem", "Schema...", "NewSchema")
            ]),
        ObjectExplorerContextMenuItem.Separator(),
        ObjectExplorerContextMenuItem.Action("Refresh", "Refresh", "Refresh", "RefreshObjectExplorer")
    ];

    /// <summary>OE-004 §6.10 (C-USERS): New User..., Filter ▸, ---, Refresh.</summary>
    private static List<ObjectExplorerContextMenuItem> BuildUsersFolderMenu(ObjectExplorerNode node) =>
    [
        ObjectExplorerContextMenuItem.Action("ObjectExplorerNewUser", "ObjectExplorerNewUser", "New User...", "NewUser"),
        BuildFilterSubmenu(node),
        ObjectExplorerContextMenuItem.Separator(),
        ObjectExplorerContextMenuItem.Action("Refresh", "Refresh", "Refresh", "RefreshObjectExplorer")
    ];

    /// <summary>OE-004 §6.10 (C-DBROLES): New ▸ (New Database Role...), ---, Refresh.</summary>
    private static List<ObjectExplorerContextMenuItem> BuildDatabaseRolesParentFolderMenu() =>
    [
        ObjectExplorerContextMenuItem.Submenu(
            "ObjectExplorerNew",
            "ObjectExplorerNew",
            "New",
            [
                ObjectExplorerContextMenuItem.Action("ObjectExplorerNewDatabaseRole", "ObjectExplorerNewDatabaseRole", "New Database Role...", "NewDatabaseRole")
            ]),
        ObjectExplorerContextMenuItem.Separator(),
        ObjectExplorerContextMenuItem.Action("Refresh", "Refresh", "Refresh", "RefreshObjectExplorer")
    ];

    /// <summary>Database Roles subfolder: New Database Role..., Filter ▸, ---, Refresh.</summary>
    private static List<ObjectExplorerContextMenuItem> BuildDatabaseRolesFolderMenu(ObjectExplorerNode node) =>
    [
        ObjectExplorerContextMenuItem.Action("ObjectExplorerNewDatabaseRole", "ObjectExplorerNewDatabaseRole", "New Database Role...", "NewDatabaseRole"),
        BuildFilterSubmenu(node),
        ObjectExplorerContextMenuItem.Separator(),
        ObjectExplorerContextMenuItem.Action("Refresh", "Refresh", "Refresh", "RefreshObjectExplorer")
    ];

    /// <summary>OE-004 §6.10: Schemas folder — New Schema..., Filter ▸, ---, Refresh.</summary>
    private static List<ObjectExplorerContextMenuItem> BuildSchemasFolderMenu(ObjectExplorerNode node) =>
    [
        ObjectExplorerContextMenuItem.Action("ObjectExplorerNewSchema", "ObjectExplorerNewSchema", "New Schema...", "NewSchema"),
        BuildFilterSubmenu(node),
        ObjectExplorerContextMenuItem.Separator(),
        ObjectExplorerContextMenuItem.Action("Refresh", "Refresh", "Refresh", "RefreshObjectExplorer")
    ];

    /// <summary>Routes leaf nodes whose menu is determined by <see cref="ObjectExplorerNode.Kind"/>.</summary>
    private static List<ObjectExplorerContextMenuItem> BuildNodeByKindMenu(ObjectExplorerNode node) => node.Kind switch
    {
        ObjectExplorerNodeKind.Login or ObjectExplorerNodeKind.DisabledLogin => BuildLoginMenu(node),
        ObjectExplorerNodeKind.User or ObjectExplorerNodeKind.DisabledUser => BuildUserMenu(node),
        ObjectExplorerNodeKind.Role when IsServerRole(node) => BuildServerRoleMenu(node),
        ObjectExplorerNodeKind.Role or ObjectExplorerNodeKind.ApplicationRole => BuildDatabaseRoleMenu(node),
        ObjectExplorerNodeKind.Schema => BuildSchemaMenu(node),
        ObjectExplorerNodeKind.Column
            or ObjectExplorerNodeKind.PrimaryKeyColumn
            or ObjectExplorerNodeKind.ForeignKeyColumn
            or ObjectExplorerNodeKind.ComputedColumn => BuildColumnMenu(node),
        ObjectExplorerNodeKind.PrimaryKey
            or ObjectExplorerNodeKind.UniqueKey
            or ObjectExplorerNodeKind.ForeignKey
            or ObjectExplorerNodeKind.CheckConstraint
            or ObjectExplorerNodeKind.DefaultConstraint => BuildKeyOrConstraintMenu(node),
        ObjectExplorerNodeKind.Trigger or ObjectExplorerNodeKind.DisabledTrigger
            when node.Parent?.FolderKind == ObjectExplorerFolderKind.Triggers => BuildTableTriggerMenu(node),
        ObjectExplorerNodeKind.Trigger or ObjectExplorerNodeKind.DisabledTrigger
            when node.Parent?.FolderKind == ObjectExplorerFolderKind.DatabaseTriggers => BuildDatabaseTriggerMenu(node),
        ObjectExplorerNodeKind.Synonym => BuildSynonymMenu(node),
        ObjectExplorerNodeKind.DataType => BuildUserDefinedTypeOrSequenceMenu(
            node,
            "ObjectExplorerNewUserDefinedDataType",
            "New User-Defined Data Type...",
            ObjectExplorerNewObjectTemplates.NewUserDefinedDataTypeCommandName),
        ObjectExplorerNodeKind.TableType => BuildUserDefinedTypeOrSequenceMenu(
            node,
            "ObjectExplorerNewUserDefinedTableType",
            "New User-Defined Table Type...",
            ObjectExplorerNewObjectTemplates.NewUserDefinedTableTypeCommandName),
        ObjectExplorerNodeKind.Sequence => BuildUserDefinedTypeOrSequenceMenu(
            node,
            "ObjectExplorerNewSequence",
            "New Sequence...",
            ObjectExplorerNewObjectTemplates.NewSequenceCommandName),
        ObjectExplorerNodeKind.Index
            or ObjectExplorerNodeKind.ClusteredIndex
            or ObjectExplorerNodeKind.ColumnStoreIndex
            or ObjectExplorerNodeKind.DisabledIndex => BuildIndexMenu(node),
        ObjectExplorerNodeKind.Statistics => BuildStatisticMenu(node),
        // P2-015 §6: a report node offers Open (bold); reports owned by later backlog items render it disabled.
        ObjectExplorerNodeKind.QueryStoreReport when QueryStore.GetReport(node) != null =>
            [DefaultActionItem(OpenQueryStoreReportDefaultAction)],
        _ when XEventProfiler.IsProfilerSession(node) => XEventProfiler.BuildProfilerSessionMenu(node),
        _ when XEventProfiler.IsManagementSession(node) => [.. XEventProfiler.BuildManagementSessionItems(node), .. BuildGenericMenu(node)],
        _ => BuildGenericMenu(node)
    };

    /// <summary>OE-004 §6.10 (C-LOGIN): New Login..., Script Login as ▸, ---, Rename, Delete, ---, Refresh, Properties (bold).</summary>
    private static List<ObjectExplorerContextMenuItem> BuildLoginMenu(ObjectExplorerNode node)
    {
        var items = new List<ObjectExplorerContextMenuItem>
        {
            ObjectExplorerContextMenuItem.Action("ObjectExplorerNewLogin", "ObjectExplorerNewLogin", "New Login...", "NewLogin")
        };

        if (ScriptAsMenuBuilder.BuildMenu(node) is { } scriptAsMenu)
            items.Add(ObjectExplorerContextMenuItem.ScriptAs(scriptAsMenu));

        items.Add(ObjectExplorerContextMenuItem.Separator());
        items.Add(ObjectExplorerContextMenuItem.Action("ObjectExplorerRename", "ObjectExplorerRename", "Rename", "Rename"));
        items.Add(ObjectExplorerContextMenuItem.Action("ObjectExplorerDelete", "ObjectExplorerDelete", "Delete", "Delete"));
        items.Add(ObjectExplorerContextMenuItem.Separator());
        items.Add(ObjectExplorerContextMenuItem.Action("Refresh", "Refresh", "Refresh", "RefreshObjectExplorer"));
        items.Add(ObjectExplorerContextMenuItem.Action("ObjectExplorerProperties", "ObjectExplorerProperties", "Properties", "NodeProperties", isDefault: true));
        return items;
    }

    /// <summary>OE-004 §6.10 (C-SRVROLE): New Server Role..., Script Server Role as ▸, ---,
    /// [Rename, Delete, --- (user-defined only)], Refresh, Properties (bold).</summary>
    private static List<ObjectExplorerContextMenuItem> BuildServerRoleMenu(ObjectExplorerNode node)
    {
        var items = new List<ObjectExplorerContextMenuItem>
        {
            ObjectExplorerContextMenuItem.Action("ObjectExplorerNewServerRole", "ObjectExplorerNewServerRole", "New Server Role...", "NewServerRole")
        };

        if (ScriptAsMenuBuilder.BuildMenu(node) is { } scriptAsMenu)
            items.Add(ObjectExplorerContextMenuItem.ScriptAs(scriptAsMenu));

        items.Add(ObjectExplorerContextMenuItem.Separator());
        if (!node.IsFixedRole)
        {
            items.Add(ObjectExplorerContextMenuItem.Action("ObjectExplorerRename", "ObjectExplorerRename", "Rename", "Rename"));
            items.Add(ObjectExplorerContextMenuItem.Action("ObjectExplorerDelete", "ObjectExplorerDelete", "Delete", "Delete"));
            items.Add(ObjectExplorerContextMenuItem.Separator());
        }
        items.Add(ObjectExplorerContextMenuItem.Action("Refresh", "Refresh", "Refresh", "RefreshObjectExplorer"));
        items.Add(ObjectExplorerContextMenuItem.Action("ObjectExplorerProperties", "ObjectExplorerProperties", "Properties", "NodeProperties", isDefault: true));
        return items;
    }

    /// <summary>OE-004 §6.10 (C-USER): New User..., Script User as ▸, ---, Rename, Delete, ---, Refresh, Properties (bold).</summary>
    private static List<ObjectExplorerContextMenuItem> BuildUserMenu(ObjectExplorerNode node)
    {
        var items = new List<ObjectExplorerContextMenuItem>
        {
            ObjectExplorerContextMenuItem.Action("ObjectExplorerNewUser", "ObjectExplorerNewUser", "New User...", "NewUser")
        };

        if (ScriptAsMenuBuilder.BuildMenu(node) is { } scriptAsMenu)
            items.Add(ObjectExplorerContextMenuItem.ScriptAs(scriptAsMenu));

        items.Add(ObjectExplorerContextMenuItem.Separator());
        items.Add(ObjectExplorerContextMenuItem.Action("ObjectExplorerRename", "ObjectExplorerRename", "Rename", "Rename"));
        items.Add(ObjectExplorerContextMenuItem.Action("ObjectExplorerDelete", "ObjectExplorerDelete", "Delete", "Delete"));
        items.Add(ObjectExplorerContextMenuItem.Separator());
        items.Add(ObjectExplorerContextMenuItem.Action("Refresh", "Refresh", "Refresh", "RefreshObjectExplorer"));
        items.Add(ObjectExplorerContextMenuItem.Action("ObjectExplorerProperties", "ObjectExplorerProperties", "Properties", "NodeProperties", isDefault: true));
        return items;
    }

    /// <summary>OE-004 §6.10: Database role — New Database Role..., Script Database Role as ▸, ---,
    /// [Delete, --- (user-defined only)], Refresh, Properties (bold).</summary>
    private static List<ObjectExplorerContextMenuItem> BuildDatabaseRoleMenu(ObjectExplorerNode node)
    {
        var items = new List<ObjectExplorerContextMenuItem>();
        if (node.Kind == ObjectExplorerNodeKind.Role)
            items.Add(ObjectExplorerContextMenuItem.Action("ObjectExplorerNewDatabaseRole", "ObjectExplorerNewDatabaseRole", "New Database Role...", "NewDatabaseRole"));

        if (ScriptAsMenuBuilder.BuildMenu(node) is { } scriptAsMenu)
            items.Add(ObjectExplorerContextMenuItem.ScriptAs(scriptAsMenu));

        items.Add(ObjectExplorerContextMenuItem.Separator());
        if (!node.IsFixedRole)
        {
            items.Add(ObjectExplorerContextMenuItem.Action("ObjectExplorerDelete", "ObjectExplorerDelete", "Delete", "Delete"));
            items.Add(ObjectExplorerContextMenuItem.Separator());
        }
        items.Add(ObjectExplorerContextMenuItem.Action("Refresh", "Refresh", "Refresh", "RefreshObjectExplorer"));
        items.Add(ObjectExplorerContextMenuItem.Action("ObjectExplorerProperties", "ObjectExplorerProperties", "Properties", "NodeProperties", isDefault: true));
        return items;
    }

    /// <summary>OE-004 §6.10: Schema — Script Schema as ▸, ---, Delete, ---, Refresh, Properties (bold).</summary>
    private static List<ObjectExplorerContextMenuItem> BuildSchemaMenu(ObjectExplorerNode node)
    {
        var items = new List<ObjectExplorerContextMenuItem>();
        if (ScriptAsMenuBuilder.BuildMenu(node) is { } scriptAsMenu)
            items.Add(ObjectExplorerContextMenuItem.ScriptAs(scriptAsMenu));

        items.Add(ObjectExplorerContextMenuItem.Separator());
        items.Add(ObjectExplorerContextMenuItem.Action("ObjectExplorerDelete", "ObjectExplorerDelete", "Delete", "Delete"));
        items.Add(ObjectExplorerContextMenuItem.Separator());
        items.Add(ObjectExplorerContextMenuItem.Action("Refresh", "Refresh", "Refresh", "RefreshObjectExplorer"));
        items.Add(ObjectExplorerContextMenuItem.Action("ObjectExplorerProperties", "ObjectExplorerProperties", "Properties", "NodeProperties", isDefault: true));
        return items;
    }

    /// <summary>OE-004 §6.6, §6.11: Database trigger — New Database Trigger..., Modify (bold), Script Trigger as ▸,
    /// ---, Delete, ---, Refresh.</summary>
    private static List<ObjectExplorerContextMenuItem> BuildDatabaseTriggerMenu(ObjectExplorerNode node)
    {
        var items = new List<ObjectExplorerContextMenuItem>
        {
            Item("ObjectExplorerNewDatabaseTrigger", "New Database Trigger...", ObjectExplorerNewObjectTemplates.NewDatabaseTriggerCommandName),
            Item("ObjectExplorerModify", "Modify", "ModifyObject", isDefault: true)
        };

        if (ScriptAsMenuBuilder.BuildMenu(node) is { } scriptAsMenu)
            items.Add(ObjectExplorerContextMenuItem.ScriptAs(scriptAsMenu));

        items.Add(ObjectExplorerContextMenuItem.Separator());
        items.Add(DeleteItem());
        items.Add(ObjectExplorerContextMenuItem.Separator());
        items.Add(RefreshItem());
        return items;
    }

    /// <summary>OE-004 §6.11: Synonym — New Synonym..., Script Synonym as ▸, ---, Delete, ---, Refresh, Properties.</summary>
    private static List<ObjectExplorerContextMenuItem> BuildSynonymMenu(ObjectExplorerNode node)
    {
        var items = new List<ObjectExplorerContextMenuItem>
        {
            Item("ObjectExplorerNewSynonym", "New Synonym...", ObjectExplorerNewObjectTemplates.NewSynonymCommandName)
        };

        if (ScriptAsMenuBuilder.BuildMenu(node) is { } scriptAsMenu)
            items.Add(ObjectExplorerContextMenuItem.ScriptAs(scriptAsMenu));

        items.Add(ObjectExplorerContextMenuItem.Separator());
        items.Add(DeleteItem());
        items.Add(ObjectExplorerContextMenuItem.Separator());
        items.Add(RefreshItem());
        items.Add(PropertiesItem());
        return items;
    }

    /// <summary>OE-004 §6.11: User-defined type / table type / sequence — New …, Script … as ▸, View Dependencies,
    /// ---, Delete, ---, Refresh.</summary>
    private static List<ObjectExplorerContextMenuItem> BuildUserDefinedTypeOrSequenceMenu(
        ObjectExplorerNode node,
        string newItemName,
        string newItemLabel,
        string newCommandName)
    {
        var items = new List<ObjectExplorerContextMenuItem>
        {
            Item(newItemName, newItemLabel, newCommandName)
        };

        if (ScriptAsMenuBuilder.BuildMenu(node) is { } scriptAsMenu)
            items.Add(ObjectExplorerContextMenuItem.ScriptAs(scriptAsMenu));

        items.Add(ViewDependenciesItem());
        items.Add(ObjectExplorerContextMenuItem.Separator());
        items.Add(DeleteItem());
        items.Add(ObjectExplorerContextMenuItem.Separator());
        items.Add(RefreshItem());
        return items;
    }

    private static List<ObjectExplorerContextMenuItem> BuildGenericMenu(ObjectExplorerNode node)
    {
        var defaultAction = GetDefaultAction(node);
        var items = new List<ObjectExplorerContextMenuItem>();

        if (defaultAction?.Kind == ObjectExplorerDefaultActionKind.ViewLog)
        {
            items.Add(ObjectExplorerContextMenuItem.Action(
                defaultAction.Name,
                defaultAction.LabelKey,
                defaultAction.DefaultLabel,
                defaultAction.CommandName,
                isDefault: true));
            return items;
        }

        if (ScriptAsMenuBuilder.BuildMenu(node) is { } scriptAsMenu)
        {
            items.Add(ObjectExplorerContextMenuItem.ScriptAs(scriptAsMenu));
            if (defaultAction?.Kind == ObjectExplorerDefaultActionKind.Modify)
            {
                items.Add(ObjectExplorerContextMenuItem.Action(
                    defaultAction.Name,
                    defaultAction.LabelKey,
                    defaultAction.DefaultLabel,
                    defaultAction.CommandName,
                    isDefault: true));
            }
            items.Add(ObjectExplorerContextMenuItem.Separator());
        }
        else if (defaultAction?.Kind == ObjectExplorerDefaultActionKind.Modify)
        {
            items.Add(ObjectExplorerContextMenuItem.Action(
                defaultAction.Name,
                defaultAction.LabelKey,
                defaultAction.DefaultLabel,
                defaultAction.CommandName,
                isDefault: true));
            items.Add(ObjectExplorerContextMenuItem.Separator());
        }

        if (node.SupportsFiltering)
        {
            items.Add(BuildFilterSubmenu(node));
            items.Add(ObjectExplorerContextMenuItem.Separator());
        }

        items.Add(ObjectExplorerContextMenuItem.Action("Refresh", "Refresh", "Refresh", "RefreshObjectExplorer"));

        if (!node.HasLazyChildren && defaultAction?.Kind != ObjectExplorerDefaultActionKind.Modify
            && node.Parent?.FolderKind is not (ObjectExplorerFolderKind.BackupDevices
                or ObjectExplorerFolderKind.LinkedServers or ObjectExplorerFolderKind.ServerTriggers
                or ObjectExplorerFolderKind.EventSessions))
        {
            var isDefaultProperties = defaultAction?.Kind == ObjectExplorerDefaultActionKind.Properties;
            items.Add(ObjectExplorerContextMenuItem.Action(
                "ObjectExplorerProperties",
                "ObjectExplorerProperties",
                "Properties",
                "NodeProperties",
                isDefault: isDefaultProperties));
        }

        return items;
    }

    private static ObjectExplorerContextMenuItem BuildFilterSubmenu(ObjectExplorerNode node) =>
        ObjectExplorerContextMenuItem.Submenu(
            "ObjectExplorerFilter",
            "ObjectExplorerFilter",
            "Filter",
            [
                ObjectExplorerContextMenuItem.Action(
                    "ObjectExplorerRemoveFilter",
                    "ObjectExplorerRemoveFilter",
                    "Remove Filter",
                    "RemoveObjectExplorerFilter",
                    isEnabled: node.IsFiltered),
                ObjectExplorerContextMenuItem.Action(
                    "ObjectExplorerFilterSettings",
                    "ObjectExplorerFilterSettings",
                    "Filter Settings",
                    "FilterObjectExplorer")
            ]);

    private static IReadOnlyList<ObjectExplorerContextMenuItem> NormalizeSeparators(
        IReadOnlyList<ObjectExplorerContextMenuItem> source)
    {
        var result = new List<ObjectExplorerContextMenuItem>(source.Count);
        foreach (var item in source)
        {
            if (item.IsSeparator)
            {
                if (result.Count == 0 || result[^1].IsSeparator)
                    continue;
            }
            result.Add(item);
        }

        while (result.Count > 0 && result[^1].IsSeparator)
            result.RemoveAt(result.Count - 1);

        return result;
    }
}
