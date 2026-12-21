namespace Tsdm.Core;

/// <summary>SQL Server Agent context menus (P2-013 §6; OE-004 §6; C-AGENT, C-JOBS, C-JOB, C-JOBACTIVITY).
/// Rows whose dialog belongs to a later backlog item use command names that are not registered yet, so they
/// render disabled. Service Start / Stop / Restart are never offered (P2-013 §10).</summary>
public static partial class ObjectExplorerContextMenuBuilder
{
    public const string StartAgentJobCommandName = "StartAgentJobAtStep";
    public const string StopAgentJobCommandName = "StopAgentJob";
    public const string EnableAgentJobCommandName = "EnableAgentJob";
    public const string DisableAgentJobCommandName = "DisableAgentJob";
    public const string NewAgentJobCommandName = "AgentNewJob";
    public const string AgentJobPropertiesCommandName = "AgentJobProperties";
    public const string AgentJobHistoryCommandName = "ViewAgentJobHistory";
    public const string ViewJobActivityCommandName = "ViewJobActivity";
    public const string NewAgentAlertCommandName = "AgentNewAlert";
    public const string AgentAlertPropertiesCommandName = "AgentAlertProperties";
    public const string EnableAgentAlertCommandName = "EnableAgentAlert";
    public const string DisableAgentAlertCommandName = "DisableAgentAlert";
    public const string NewAgentOperatorCommandName = "AgentNewOperator";
    public const string AgentOperatorPropertiesCommandName = "AgentOperatorProperties";
    public const string NewAgentProxyCommandName = "AgentNewProxy";
    public const string AgentProxyPropertiesCommandName = "AgentProxyProperties";
    public const string AgentPropertiesCommandName = "AgentProperties";
    public const string ConfigureAgentErrorLogsCommandName = "ConfigureAgentErrorLogs";
    public const string RecycleAgentErrorLogCommandName = "RecycleAgentErrorLog";
    public const string ViewAgentLogCommandName = "ViewAgentLog";

    private static readonly ObjectExplorerDefaultAction ViewAgentLogDefaultAction = new(
        ObjectExplorerDefaultActionKind.ViewLog,
        Name: "ObjectExplorerViewAgentLog",
        LabelKey: "ObjectExplorerViewAgentLog",
        DefaultLabel: "View Agent Log",
        CommandName: ViewAgentLogCommandName);

    private static readonly ObjectExplorerDefaultAction AgentProxyPropertiesDefaultAction = new(
        ObjectExplorerDefaultActionKind.Properties,
        Name: "ObjectExplorerProperties",
        LabelKey: "ObjectExplorerProperties",
        DefaultLabel: "Properties",
        CommandName: AgentProxyPropertiesCommandName);

    private static readonly ObjectExplorerDefaultAction AgentOperatorPropertiesDefaultAction = new(
        ObjectExplorerDefaultActionKind.Properties,
        Name: "ObjectExplorerProperties",
        LabelKey: "ObjectExplorerProperties",
        DefaultLabel: "Properties",
        CommandName: AgentOperatorPropertiesCommandName);

    private static readonly ObjectExplorerDefaultAction AgentAlertPropertiesDefaultAction = new(
        ObjectExplorerDefaultActionKind.Properties,
        Name: "ObjectExplorerProperties",
        LabelKey: "ObjectExplorerProperties",
        DefaultLabel: "Properties",
        CommandName: AgentAlertPropertiesCommandName);

    private static readonly ObjectExplorerDefaultAction AgentJobPropertiesDefaultAction = new(
        ObjectExplorerDefaultActionKind.Properties,
        Name: "ObjectExplorerProperties",
        LabelKey: "ObjectExplorerProperties",
        DefaultLabel: "Properties",
        CommandName: AgentJobPropertiesCommandName);

    private static readonly ObjectExplorerDefaultAction ViewJobActivityDefaultAction = new(
        ObjectExplorerDefaultActionKind.ViewJobActivity,
        Name: "ObjectExplorerViewJobActivity",
        LabelKey: "ObjectExplorerViewJobActivity",
        DefaultLabel: "View Job Activity",
        CommandName: ViewJobActivityCommandName);

    /// <summary>True for the Agent node, its folders and job nodes.</summary>
    public static bool IsAgentNode(ObjectExplorerNode node)
    {
        ArgumentNullException.ThrowIfNull(node);
        return node.FolderKind is ObjectExplorerFolderKind.Agent
                or ObjectExplorerFolderKind.Jobs
                or ObjectExplorerFolderKind.JobActivityMonitor
                or ObjectExplorerFolderKind.AgentAlerts
                or ObjectExplorerFolderKind.AgentOperators
                or ObjectExplorerFolderKind.AgentProxies
                or ObjectExplorerFolderKind.AgentProxySubsystem
                or ObjectExplorerFolderKind.AgentUnassignedProxies
                or ObjectExplorerFolderKind.AgentErrorLogs
            || ObjectExplorerAgent.IsJob(node)
            || AgentAlerts.IsAlert(node)
            || AgentOperators.IsOperator(node)
            || AgentProxies.IsProxy(node)
            || AgentProperties.IsAgentErrorLog(node);
    }

    private static List<ObjectExplorerContextMenuItem> BuildAgentMenu(ObjectExplorerNode node) => node.FolderKind switch
    {
        ObjectExplorerFolderKind.Agent => BuildAgentRootMenu(),
        ObjectExplorerFolderKind.Jobs => BuildJobsFolderMenu(node),
        ObjectExplorerFolderKind.JobActivityMonitor =>
        [
            DefaultActionItem(ViewJobActivityDefaultAction),
            ObjectExplorerContextMenuItem.Separator(),
            RefreshItem()
        ],
        ObjectExplorerFolderKind.AgentAlerts => BuildAgentObjectFolderMenu("ObjectExplorerNewAlert", "New Alert...", NewAgentAlertCommandName),
        ObjectExplorerFolderKind.AgentOperators => BuildAgentObjectFolderMenu("ObjectExplorerNewOperator", "New Operator...", NewAgentOperatorCommandName),
        ObjectExplorerFolderKind.AgentProxies
            or ObjectExplorerFolderKind.AgentProxySubsystem
            or ObjectExplorerFolderKind.AgentUnassignedProxies => BuildAgentObjectFolderMenu("ObjectExplorerNewProxy", "New Proxy...", NewAgentProxyCommandName),
        ObjectExplorerFolderKind.AgentErrorLogs =>
        [
            Item("ObjectExplorerConfigureAgentErrorLogs", "Configure", ConfigureAgentErrorLogsCommandName),
            Item("ObjectExplorerRecycleAgentErrorLog", "Recycle", RecycleAgentErrorLogCommandName),
            ObjectExplorerContextMenuItem.Separator(),
            RefreshItem()
        ],
        _ when AgentProperties.IsAgentErrorLog(node) =>
        [
            DefaultActionItem(ViewAgentLogDefaultAction),
            ObjectExplorerContextMenuItem.Separator(),
            RefreshItem()
        ],
        _ when AgentAlerts.IsAlert(node) => BuildAgentAlertMenu(node),
        _ when AgentOperators.IsOperator(node) => BuildAgentOperatorMenu(),
        _ when AgentProxies.IsProxy(node) => BuildAgentProxyMenu(),
        _ => BuildAgentJobMenu(node)
    };

    // P2-013 §6: alert item — New Alert... · --- · Script Alert as ▸ · --- · Enable / Disable · --- · Rename ·
    // Delete · --- · Refresh · Properties. Script, Rename and Delete stay disabled until their backlog items land.
    private static List<ObjectExplorerContextMenuItem> BuildAgentAlertMenu(ObjectExplorerNode node)
    {
        var disabled = AgentAlerts.IsDisabledAlert(node);
        return
        [
            Item("ObjectExplorerNewAlert", "New Alert...", NewAgentAlertCommandName),
            ObjectExplorerContextMenuItem.Separator(),
            ObjectExplorerContextMenuItem.Submenu("ObjectExplorerScriptAlertAs", "ObjectExplorerScriptAlertAs", "Script Alert as",
            [
                ObjectExplorerContextMenuItem.Action("ScriptAsCreateTo", "ScriptAsCreateTo", "CREATE To", "ScriptAgentAlertCreate"),
                ObjectExplorerContextMenuItem.Action("ScriptAsDropTo", "ScriptAsDropTo", "DROP To", "ScriptAgentAlertDrop"),
                ObjectExplorerContextMenuItem.Action("ScriptAsDropAndCreateTo", "ScriptAsDropAndCreateTo", "DROP And CREATE To",
                    "ScriptAgentAlertDropAndCreate")
            ]),
            ObjectExplorerContextMenuItem.Separator(),
            Item("ObjectExplorerEnable", "Enable", EnableAgentAlertCommandName, isEnabled: disabled),
            Item("ObjectExplorerDisable", "Disable", DisableAgentAlertCommandName, isEnabled: !disabled),
            ObjectExplorerContextMenuItem.Separator(),
            Item("ObjectExplorerRename", "Rename", "RenameAgentAlert"),
            Item("ObjectExplorerDelete", "Delete", "DeleteAgentAlert"),
            ObjectExplorerContextMenuItem.Separator(),
            RefreshItem(),
            DefaultActionItem(AgentAlertPropertiesDefaultAction)
        ];
    }

    // OE-004 §6 (C-AGENT): New ▸, ---, Refresh, Properties. Multi Server Administration and the service
    // Start / Stop / Restart rows are dropped.
    private static List<ObjectExplorerContextMenuItem> BuildAgentRootMenu() =>
    [
        ObjectExplorerContextMenuItem.Submenu("ObjectExplorerNew", "ObjectExplorerNew", "New",
        [
            Item("ObjectExplorerNewAgentJobSubitem", "Job...", NewAgentJobCommandName),
            Item("ObjectExplorerNewAgentScheduleSubitem", "Schedule...", "AgentNewSchedule"),
            Item("ObjectExplorerNewAgentOperatorSubitem", "Operator...", NewAgentOperatorCommandName),
            Item("ObjectExplorerNewAgentAlertSubitem", "Alert...", "AgentNewAlert")
        ]),
        ObjectExplorerContextMenuItem.Separator(),
        RefreshItem(),
        Item("ObjectExplorerProperties", "Properties", AgentPropertiesCommandName)
    ];

    // P2-013 §6 (C-JOBS): New Job... · Manage Job Categories · --- · View History · --- · Filter ▸ · --- · Refresh.
    private static List<ObjectExplorerContextMenuItem> BuildJobsFolderMenu(ObjectExplorerNode node) =>
    [
        Item("ObjectExplorerNewAgentJob", "New Job...", NewAgentJobCommandName),
        Item("ObjectExplorerManageJobCategories", "Manage Job Categories", "ManageAgentJobCategories"),
        ObjectExplorerContextMenuItem.Separator(),
        Item("ObjectExplorerViewHistory", "View History", AgentJobHistoryCommandName),
        ObjectExplorerContextMenuItem.Separator(),
        BuildFilterSubmenu(node),
        ObjectExplorerContextMenuItem.Separator(),
        RefreshItem()
    ];

    // P2-013 §6 (C-JOB): New Job... · Start Job at Step... · Stop Job · Script Job as ▸ · View History · ---
    // · Enable / Disable · --- · Rename · Delete · --- · Refresh · Properties.
    private static List<ObjectExplorerContextMenuItem> BuildAgentJobMenu(ObjectExplorerNode node)
    {
        var disabled = ObjectExplorerAgent.IsDisabledJob(node);
        return
        [
            Item("ObjectExplorerNewAgentJob", "New Job...", NewAgentJobCommandName),
            ObjectExplorerContextMenuItem.Separator(),
            Item("ObjectExplorerStartAgentJob", "Start Job at Step...", StartAgentJobCommandName),
            Item("ObjectExplorerStopAgentJob", "Stop Job", StopAgentJobCommandName),
            ObjectExplorerContextMenuItem.Separator(),
            ObjectExplorerContextMenuItem.Submenu("ObjectExplorerScriptJobAs", "ObjectExplorerScriptJobAs", "Script Job as",
            [
                ObjectExplorerContextMenuItem.Action("ScriptAsCreateTo", "ScriptAsCreateTo", "CREATE To", "ScriptAgentJobCreate"),
                ObjectExplorerContextMenuItem.Action("ScriptAsDropTo", "ScriptAsDropTo", "DROP To", "ScriptAgentJobDrop"),
                ObjectExplorerContextMenuItem.Action("ScriptAsDropAndCreateTo", "ScriptAsDropAndCreateTo", "DROP And CREATE To",
                    "ScriptAgentJobDropAndCreate")
            ]),
            Item("ObjectExplorerViewHistory", "View History", AgentJobHistoryCommandName),
            ObjectExplorerContextMenuItem.Separator(),
            Item("ObjectExplorerEnable", "Enable", EnableAgentJobCommandName, isEnabled: disabled),
            Item("ObjectExplorerDisable", "Disable", DisableAgentJobCommandName, isEnabled: !disabled),
            ObjectExplorerContextMenuItem.Separator(),
            RenameItem(),
            DeleteItem(),
            ObjectExplorerContextMenuItem.Separator(),
            RefreshItem(),
            DefaultActionItem(AgentJobPropertiesDefaultAction)
        ];
    }

    // P2-013 §6: operator item — New Operator... · --- · Script Operator as ▸ · --- · Rename · Delete · --- · Refresh ·
    // Properties. Script, Rename and Delete stay disabled until their backlog items land.
    private static List<ObjectExplorerContextMenuItem> BuildAgentOperatorMenu() =>
    [
        Item("ObjectExplorerNewOperator", "New Operator...", NewAgentOperatorCommandName),
        ObjectExplorerContextMenuItem.Separator(),
        ObjectExplorerContextMenuItem.Submenu("ObjectExplorerScriptOperatorAs", "ObjectExplorerScriptOperatorAs", "Script Operator as",
        [
            ObjectExplorerContextMenuItem.Action("ScriptAsCreateTo", "ScriptAsCreateTo", "CREATE To", "ScriptAgentOperatorCreate"),
            ObjectExplorerContextMenuItem.Action("ScriptAsDropTo", "ScriptAsDropTo", "DROP To", "ScriptAgentOperatorDrop"),
            ObjectExplorerContextMenuItem.Action("ScriptAsDropAndCreateTo", "ScriptAsDropAndCreateTo", "DROP And CREATE To",
                "ScriptAgentOperatorDropAndCreate")
        ]),
        ObjectExplorerContextMenuItem.Separator(),
        Item("ObjectExplorerRename", "Rename", "RenameAgentOperator"),
        Item("ObjectExplorerDelete", "Delete", "DeleteAgentOperator"),
        ObjectExplorerContextMenuItem.Separator(),
        RefreshItem(),
        DefaultActionItem(AgentOperatorPropertiesDefaultAction)
    ];

    // P2-013 §6: proxy item — New Proxy... · --- · Script Proxy as ▸ · --- · Rename · Delete · --- · Refresh ·
    // Properties. Script, Rename and Delete stay disabled until their backlog items land.
    private static List<ObjectExplorerContextMenuItem> BuildAgentProxyMenu() =>
    [
        Item("ObjectExplorerNewProxy", "New Proxy...", NewAgentProxyCommandName),
        ObjectExplorerContextMenuItem.Separator(),
        ObjectExplorerContextMenuItem.Submenu("ObjectExplorerScriptProxyAs", "ObjectExplorerScriptProxyAs", "Script Proxy as",
        [
            ObjectExplorerContextMenuItem.Action("ScriptAsCreateTo", "ScriptAsCreateTo", "CREATE To", "ScriptAgentProxyCreate"),
            ObjectExplorerContextMenuItem.Action("ScriptAsDropTo", "ScriptAsDropTo", "DROP To", "ScriptAgentProxyDrop"),
            ObjectExplorerContextMenuItem.Action("ScriptAsDropAndCreateTo", "ScriptAsDropAndCreateTo", "DROP And CREATE To",
                "ScriptAgentProxyDropAndCreate")
        ]),
        ObjectExplorerContextMenuItem.Separator(),
        Item("ObjectExplorerRename", "Rename", "RenameAgentProxy"),
        Item("ObjectExplorerDelete", "Delete", "DeleteAgentProxy"),
        ObjectExplorerContextMenuItem.Separator(),
        RefreshItem(),
        DefaultActionItem(AgentProxyPropertiesDefaultAction)
    ];

    private static List<ObjectExplorerContextMenuItem> BuildAgentObjectFolderMenu(string labelKey, string label, string commandName) =>
    [
        Item(labelKey, label, commandName),
        ObjectExplorerContextMenuItem.Separator(),
        RefreshItem()
    ];

    private static ObjectExplorerContextMenuItem DefaultActionItem(ObjectExplorerDefaultAction action) =>
        ObjectExplorerContextMenuItem.Action(action.Name, action.LabelKey, action.DefaultLabel, action.CommandName, isDefault: true);
}
