namespace Tsdm.Core;

/// <summary>Default (bold / double-click / Enter) action for an Object Explorer node (OE-004 §5).</summary>
public enum ObjectExplorerDefaultActionKind
{
    None,
    Properties,
    Modify,
    ViewLog,
    ViewJobActivity,
    LaunchSession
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
    IReadOnlyList<ObjectExplorerContextMenuItem>? Children = null)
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
/// (OE-004 §5, §6, §7; C-SERVER, C-DATABASES, C-SYSDATABASES, C-SNAPSHOTS, C-DATABASE, C-DATABASE-TASKS).</summary>
public static class ObjectExplorerContextMenuBuilder
{
    /// <summary>Command name used by Object Explorer New Query items so they always target the
    /// selected Object Explorer server and database.</summary>
    public const string NewQueryCommandName = "ObjectExplorerNewQuery";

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

    private static readonly ObjectExplorerDefaultAction ViewLogDefaultAction = new(
        ObjectExplorerDefaultActionKind.ViewLog,
        Name: "ObjectExplorerViewLog",
        LabelKey: "ObjectExplorerViewLog",
        DefaultLabel: "View Log",
        CommandName: "ViewErrorLog");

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
                or ObjectExplorerNodeKind.Schema
                or ObjectExplorerNodeKind.AgentJob => PropertiesDefaultAction,

            ObjectExplorerNodeKind.PrimaryKey
                or ObjectExplorerNodeKind.UniqueKey
                or ObjectExplorerNodeKind.ForeignKey
                or ObjectExplorerNodeKind.CheckConstraint
                or ObjectExplorerNodeKind.Trigger
                or ObjectExplorerNodeKind.DisabledTrigger => ModifyDefaultAction,

            ObjectExplorerNodeKind.ErrorLog => ViewLogDefaultAction,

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

        var items = node.FolderKind switch
        {
            ObjectExplorerFolderKind.Server => BuildServerMenu(),
            ObjectExplorerFolderKind.Databases => BuildDatabasesFolderMenu(node),
            ObjectExplorerFolderKind.SystemDatabases => BuildSystemDatabasesFolderMenu(),
            ObjectExplorerFolderKind.DatabaseSnapshots => BuildDatabaseSnapshotsFolderMenu(),
            ObjectExplorerFolderKind.Database => BuildDatabaseMenu(node),
            ObjectExplorerFolderKind.Table or ObjectExplorerFolderKind.View => BuildTabularObjectMenu(node, options),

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

            _ => BuildNodeByKindMenu(node)
        };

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
    /// Activity Monitor, ---, Refresh, Properties. No bold item. Reports ▸ hidden before P2-016.</summary>
    private static List<ObjectExplorerContextMenuItem> BuildServerMenu() =>
    [
        ObjectExplorerContextMenuItem.Action("ObjectExplorerConnect", "ObjectExplorerConnectServer", "Connect...", "ConnectObjectExplorer"),
        ObjectExplorerContextMenuItem.Action("ObjectExplorerDisconnect", "ObjectExplorerDisconnect", "Disconnect", "DisconnectObjectExplorer"),
        ObjectExplorerContextMenuItem.Action("ObjectExplorerRegister", "ObjectExplorerRegister", "Register...", "RegisteredServers", isEnabled: false),
        ObjectExplorerContextMenuItem.Separator(),
        ObjectExplorerContextMenuItem.Action("ObjectExplorerNewQuery", "ObjectExplorerNewQuery", "New Query", NewQueryCommandName),
        ObjectExplorerContextMenuItem.Separator(),
        ObjectExplorerContextMenuItem.Action("ObjectExplorerActivityMonitor", "ObjectExplorerActivityMonitor", "Activity Monitor", "ActivityMonitor", isEnabled: false),
        ObjectExplorerContextMenuItem.Separator(),
        ObjectExplorerContextMenuItem.Action("Refresh", "Refresh", "Refresh", "RefreshObjectExplorer"),
        ObjectExplorerContextMenuItem.Action("ObjectExplorerProperties", "ObjectExplorerProperties", "Properties", "NodeProperties")
    ];

    /// <summary>OE-004 §6.2 (C-DATABASES): New Database..., ---, Restore Database...,
    /// Restore Files and Filegroups..., ---, Filter ▸, ---, Refresh. Attach... and Reports ▸ hidden in phase 1.</summary>
    private static List<ObjectExplorerContextMenuItem> BuildDatabasesFolderMenu(ObjectExplorerNode node) =>
    [
        ObjectExplorerContextMenuItem.Action("ObjectExplorerNewDatabase", "ObjectExplorerNewDatabase", "New Database...", "NewDatabase"),
        ObjectExplorerContextMenuItem.Separator(),
        ObjectExplorerContextMenuItem.Action("ObjectExplorerRestoreDatabase", "ObjectExplorerRestoreDatabase", "Restore Database...", "RestoreDatabase", isEnabled: false),
        ObjectExplorerContextMenuItem.Action("ObjectExplorerRestoreFilesAndFilegroups", "ObjectExplorerRestoreFilesAndFilegroups", "Restore Files and Filegroups...", "RestoreFilesAndFilegroups", isEnabled: false),
        ObjectExplorerContextMenuItem.Separator(),
        BuildFilterSubmenu(node),
        ObjectExplorerContextMenuItem.Separator(),
        ObjectExplorerContextMenuItem.Action("Refresh", "Refresh", "Refresh", "RefreshObjectExplorer")
    ];

    /// <summary>OE-004 §6.2 (C-SYSDATABASES): Restore Database..., Restore Files and Filegroups...,
    /// ---, Refresh. Reports ▸ hidden before P2-016.</summary>
    private static List<ObjectExplorerContextMenuItem> BuildSystemDatabasesFolderMenu() =>
    [
        ObjectExplorerContextMenuItem.Action("ObjectExplorerRestoreDatabase", "ObjectExplorerRestoreDatabase", "Restore Database...", "RestoreDatabase", isEnabled: false),
        ObjectExplorerContextMenuItem.Action("ObjectExplorerRestoreFilesAndFilegroups", "ObjectExplorerRestoreFilesAndFilegroups", "Restore Files and Filegroups...", "RestoreFilesAndFilegroups", isEnabled: false),
        ObjectExplorerContextMenuItem.Separator(),
        ObjectExplorerContextMenuItem.Action("Refresh", "Refresh", "Refresh", "RefreshObjectExplorer")
    ];

    /// <summary>OE-004 §6.2 (C-SNAPSHOTS): Refresh. Reports ▸ hidden before P2-016.</summary>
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
                    ObjectExplorerContextMenuItem.Action("ObjectExplorerBackUp", "ObjectExplorerBackUp", "Back Up...", "BackUpDatabase", isEnabled: false),
                    ObjectExplorerContextMenuItem.Separator(),
                    ObjectExplorerContextMenuItem.Action("ObjectExplorerGenerateScripts", "ObjectExplorerGenerateScripts", "Generate Scripts...", "GenerateScripts")
                ]));
        }

        var isOffline = IsOfflineDatabase(node);
        var restoreSubmenu = ObjectExplorerContextMenuItem.Submenu(
            "ObjectExplorerRestore",
            "ObjectExplorerRestore",
            "Restore",
            [
                ObjectExplorerContextMenuItem.Action("ObjectExplorerRestoreDatabaseSubitem", "ObjectExplorerRestoreDatabaseSubitem", "Database...", "RestoreDatabase", isEnabled: false),
                ObjectExplorerContextMenuItem.Action("ObjectExplorerRestoreFilesAndFilegroupsSubitem", "ObjectExplorerRestoreFilesAndFilegroupsSubitem", "Files and Filegroups...", "RestoreFilesAndFilegroups", isEnabled: false),
                ObjectExplorerContextMenuItem.Action("ObjectExplorerRestoreTransactionLog", "ObjectExplorerRestoreTransactionLog", "Transaction Log...", "RestoreTransactionLog", isEnabled: false)
            ],
            isEnabled: false);

        return ObjectExplorerContextMenuItem.Submenu(
            "ObjectExplorerTasks",
            "ObjectExplorerTasks",
            "Tasks",
            NormalizeSeparators(
            [
                ObjectExplorerContextMenuItem.Action("ObjectExplorerTakeOffline", "ObjectExplorerTakeOffline", "Take Offline", "TakeDatabaseOffline", isEnabled: !isOffline),
                ObjectExplorerContextMenuItem.Action("ObjectExplorerBringOnline", "ObjectExplorerBringOnline", "Bring Online", "BringDatabaseOnline", isEnabled: isOffline),
                ObjectExplorerContextMenuItem.Separator(),
                shrinkSubmenu,
                ObjectExplorerContextMenuItem.Separator(),
                ObjectExplorerContextMenuItem.Action("ObjectExplorerBackUp", "ObjectExplorerBackUp", "Back Up...", "BackUpDatabase", isEnabled: false),
                restoreSubmenu,
                ObjectExplorerContextMenuItem.Separator(),
                ObjectExplorerContextMenuItem.Action("ObjectExplorerGenerateScripts", "ObjectExplorerGenerateScripts", "Generate Scripts...", "GenerateScripts"),
                ObjectExplorerContextMenuItem.Separator(),
                ObjectExplorerContextMenuItem.Action("ObjectExplorerImportFlatFile", "ObjectExplorerImportFlatFile", "Import Flat File...", "ImportFlatFile", isEnabled: false),
                ObjectExplorerContextMenuItem.Action("ObjectExplorerImportData", "ObjectExplorerImportData", "Import Data...", "ImportData", isEnabled: false),
                ObjectExplorerContextMenuItem.Action("ObjectExplorerExportData", "ObjectExplorerExportData", "Export Data...", "ExportData", isEnabled: false)
            ]));
    }

    /// <summary>Baseline Table/View menu preserved for existing commands and tests until O-15 expands it.</summary>
    private static List<ObjectExplorerContextMenuItem> BuildTabularObjectMenu(
        ObjectExplorerNode node,
        ObjectExplorerContextMenuOptions options)
    {
        var selectLabel = options.SelectTopRows <= 0
            ? "Select All Rows"
            : $"Select Top {options.SelectTopRows} Rows";
        var editLabel = options.EditTopRows <= 0
            ? "Edit All Rows"
            : $"Edit Top {options.EditTopRows} Rows";

        var items = new List<ObjectExplorerContextMenuItem>
        {
            ObjectExplorerContextMenuItem.Action(
                "ObjectExplorerSelectTopRows",
                options.SelectTopRows <= 0 ? "ObjectExplorerSelectAllRows" : "ObjectExplorerSelectTopRows",
                selectLabel,
                "SelectTopRows"),
            ObjectExplorerContextMenuItem.Action(
                "ObjectExplorerEditTopRows",
                options.EditTopRows <= 0 ? "ObjectExplorerEditAllRows" : "ObjectExplorerEditTopRows",
                editLabel,
                "EditTopRows")
        };

        if (ScriptAsMenuBuilder.BuildMenu(node) is { } scriptAsMenu)
            items.Add(ObjectExplorerContextMenuItem.ScriptAs(scriptAsMenu));

        items.Add(ObjectExplorerContextMenuItem.Separator());
        if (node.Kind != ObjectExplorerNodeKind.SystemTable && node.Parent?.FolderKind != ObjectExplorerFolderKind.SystemTables)
        {
            items.Add(ObjectExplorerContextMenuItem.Action("ObjectExplorerRename", "ObjectExplorerRename", "Rename", "Rename"));
            items.Add(ObjectExplorerContextMenuItem.Action("ObjectExplorerDelete", "ObjectExplorerDelete", "Delete", "Delete"));
            items.Add(ObjectExplorerContextMenuItem.Separator());
        }
        items.Add(ObjectExplorerContextMenuItem.Action("Refresh", "Refresh", "Refresh", "RefreshObjectExplorer"));
        items.Add(ObjectExplorerContextMenuItem.Action("ObjectExplorerProperties", "ObjectExplorerProperties", "Properties", "NodeProperties"));
        return items;
    }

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

        if (!node.HasLazyChildren && defaultAction?.Kind != ObjectExplorerDefaultActionKind.Modify)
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

/// <summary>Static CREATE templates for Object Explorer "New &lt;Type&gt;..." commands that open a
/// connected query editor instead of a dedicated designer or dialog (OE-004 §6.4, §6.8–§6.10, §7.5; OE-006 §9).</summary>
public static class ObjectExplorerNewObjectTemplates
{
    /// <summary>Builds a T-SQL CREATE template for <paramref name="commandName"/>, or returns null when
    /// the command does not correspond to a template-backed object type.</summary>
    public static string? TryBuildTemplate(string commandName, string? databaseName = null)
    {
        var body = commandName switch
        {
            "NewStoredProcedure" => """
                SET ANSI_NULLS ON
                GO
                SET QUOTED_IDENTIFIER ON
                GO
                CREATE PROCEDURE [dbo].[ProcedureName]
                    @Param1 int = 0
                AS
                BEGIN
                    SET NOCOUNT ON;

                    SELECT @Param1 AS [Result];
                END
                GO
                """,
            "NewInlineTableValuedFunction" => """
                SET ANSI_NULLS ON
                GO
                SET QUOTED_IDENTIFIER ON
                GO
                CREATE FUNCTION [dbo].[InlineTableValuedFunctionName]
                (
                    @Param1 int
                )
                RETURNS TABLE
                AS
                RETURN
                (
                    SELECT @Param1 AS [Result]
                );
                GO
                """,
            "NewMultiStatementTableValuedFunction" => """
                SET ANSI_NULLS ON
                GO
                SET QUOTED_IDENTIFIER ON
                GO
                CREATE FUNCTION [dbo].[MultiStatementTableValuedFunctionName]
                (
                    @Param1 int
                )
                RETURNS @Result TABLE
                (
                    [Id] int
                )
                AS
                BEGIN
                    INSERT INTO @Result ([Id])
                    VALUES (@Param1);

                    RETURN;
                END
                GO
                """,
            "NewScalarValuedFunction" => """
                SET ANSI_NULLS ON
                GO
                SET QUOTED_IDENTIFIER ON
                GO
                CREATE FUNCTION [dbo].[ScalarValuedFunctionName]
                (
                    @Param1 int
                )
                RETURNS int
                AS
                BEGIN
                    RETURN @Param1;
                END
                GO
                """,
            "NewServerRole" => """
                CREATE SERVER ROLE [ServerRoleName];
                GO
                """,
            "NewUser" => """
                CREATE USER [UserName] FOR LOGIN [LoginName]
                    WITH DEFAULT_SCHEMA = [dbo];
                GO
                """,
            "NewDatabaseRole" => """
                CREATE ROLE [DatabaseRoleName];
                GO
                """,
            "NewSchema" => """
                CREATE SCHEMA [SchemaName];
                GO
                """,
            _ => null
        };

        if (body == null)
            return null;

        if (!string.IsNullOrWhiteSpace(databaseName) && commandName != "NewServerRole")
        {
            var escapedDb = ObjectExplorerCommands.EscapeBracketIdentifier(databaseName);
            return $"USE {escapedDb}\nGO\n\n{body.Replace("\r\n", "\n", StringComparison.Ordinal)}\n";
        }

        return body.Replace("\r\n", "\n", StringComparison.Ordinal) + "\n";
    }
}
