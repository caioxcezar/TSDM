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
            _ => BuildGenericMenu(node)
        };

        return NormalizeSeparators(items);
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
