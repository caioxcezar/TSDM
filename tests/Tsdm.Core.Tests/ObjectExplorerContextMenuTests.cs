using Tsdm.Core;
using Xunit;

namespace Tsdm.Core.Tests;

public class ObjectExplorerContextMenuTests
{
    private static readonly string[] ForbiddenTerms = ["PowerShell", "Policies", "Facets", "Azure"];

    [Fact]
    public void OE004_1_ServerMenuMatchesCapturedOrderAndDisabledPhase2Items()
    {
        var server = CreateServerRoot();
        var items = ObjectExplorerContextMenuBuilder.Build(server);

        Assert.Equal(
            [
                "Connect...",
                "Disconnect",
                "Register...",
                "---",
                "New Query",
                "---",
                "Activity Monitor",
                "---",
                "Reports",
                "---",
                "Refresh",
                "Properties"
            ],
            items.Select(i => i.DefaultLabel).ToArray());

        Assert.All(items, item => Assert.False(item.IsDefault));
        Assert.True(FindByName(items, "ObjectExplorerConnect").IsEnabled);
        Assert.True(FindByName(items, "ObjectExplorerDisconnect").IsEnabled);
        Assert.True(FindByName(items, "ObjectExplorerRegister").IsEnabled);
        Assert.Equal("RegisterServer", FindByName(items, "ObjectExplorerRegister").CommandName);
        Assert.True(FindByName(items, "ObjectExplorerNewQuery").IsEnabled);
        Assert.Equal(ObjectExplorerContextMenuBuilder.NewQueryCommandName, FindByName(items, "ObjectExplorerNewQuery").CommandName);
        Assert.True(FindByName(items, "ObjectExplorerActivityMonitor").IsEnabled);
        Assert.True(FindByName(items, "Refresh").IsEnabled);
        Assert.True(FindByName(items, "ObjectExplorerProperties").IsEnabled);
    }

    [Fact]
    public void OE004_2_DatabasesSystemDatabasesAndSnapshotsFolderMenusMatchSpec()
    {
        var server = CreateServerRoot();
        var databases = server.Children[0];
        Assert.Equal(ObjectExplorerFolderKind.Databases, databases.FolderKind);

        var dbFolderMenu = ObjectExplorerContextMenuBuilder.Build(databases);
        Assert.Equal(
            [
                "New Database...",
                "---",
                "Restore Database...",
                "Restore Files and Filegroups...",
                "---",
                "Filter",
                "---",
                "Refresh"
            ],
            dbFolderMenu.Select(i => i.DefaultLabel).ToArray());

        Assert.True(FindByName(dbFolderMenu, "ObjectExplorerRestoreDatabase").IsEnabled); // P2-012
        Assert.False(FindByName(dbFolderMenu, "ObjectExplorerRestoreFilesAndFilegroups").IsEnabled);
        Assert.All(dbFolderMenu, item => Assert.False(item.IsDefault));

        var filterSubmenu = FindByName(dbFolderMenu, "ObjectExplorerFilter");
        Assert.NotNull(filterSubmenu.Children);
        Assert.Equal(["Remove Filter", "Filter Settings"], filterSubmenu.Children!.Select(c => c.DefaultLabel).ToArray());
        Assert.False(filterSubmenu.Children![0].IsEnabled);
        Assert.True(filterSubmenu.Children![1].IsEnabled);

        databases.IsFiltered = true;
        var filteredMenu = ObjectExplorerContextMenuBuilder.Build(databases);
        Assert.True(FindByName(filteredMenu, "ObjectExplorerFilter").Children![0].IsEnabled);

        var sysDbFolder = CreateNode(databases, ObjectExplorerDatabases.CreateSystemDatabasesFolder());
        var sysDbMenu = ObjectExplorerContextMenuBuilder.Build(sysDbFolder);
        Assert.Equal(
            ["Restore Database...", "Restore Files and Filegroups...", "---", "Refresh"],
            sysDbMenu.Select(i => i.DefaultLabel).ToArray());
        Assert.All(sysDbMenu, item => Assert.False(item.IsDefault));

        var snapshotsFolder = CreateNode(databases, ObjectExplorerDatabases.CreateDatabaseSnapshotsFolder());
        var snapshotsMenu = ObjectExplorerContextMenuBuilder.Build(snapshotsFolder);
        Assert.Equal(["Refresh"], snapshotsMenu.Select(i => i.DefaultLabel).ToArray());
        Assert.All(snapshotsMenu, item => Assert.False(item.IsDefault));
    }

    [Fact]
    public void OE004_3_UserDatabaseMenuShowsExpectedItemsInOrder()
    {
        var server = CreateServerRoot();
        var databases = server.Children[0];
        var sales = CreateNode(databases, ObjectExplorerDatabases.CreateDatabaseNode(
            new DatabaseCatalogEntry("Sales", 5, "ONLINE", false, "MULTI_USER")));

        var items = ObjectExplorerContextMenuBuilder.Build(sales);
        Assert.Equal(
            [
                "New Database...",
                "New Query",
                "Script Database as",
                "---",
                "Tasks",
                "---",
                "Reports",
                "---",
                "Rename",
                "Delete",
                "---",
                "Refresh",
                "Properties"
            ],
            items.Select(i => i.DefaultLabel).ToArray());

        Assert.All(items, item => Assert.False(item.IsDefault));
        Assert.NotNull(FindByName(items, "ObjectExplorerScriptAs").ScriptAsMenu);
        Assert.Equal(10, FindByName(items, "ObjectExplorerScriptAs").ScriptAsMenu!.Entries.Count);
    }

    [Fact]
    public void OE004_4_DatabaseTasksSubmenuReflectsOrderAndOnlineOfflineState()
    {
        var server = CreateServerRoot();
        var databases = server.Children[0];
        var onlineDb = CreateNode(databases, ObjectExplorerDatabases.CreateDatabaseNode(
            new DatabaseCatalogEntry("Sales", 5, "ONLINE", false, "MULTI_USER")));

        var onlineTasks = FindByName(ObjectExplorerContextMenuBuilder.Build(onlineDb), "ObjectExplorerTasks");
        Assert.NotNull(onlineTasks.Children);
        Assert.Equal(
            [
                "Take Offline",
                "Bring Online",
                "---",
                "Shrink",
                "---",
                "Back Up...",
                "Restore",
                "---",
                "Generate Scripts...",
                "---",
                "Import Flat File...",
                "Import Data...",
                "Export Data..."
            ],
            onlineTasks.Children!.Select(c => c.DefaultLabel).ToArray());

        Assert.True(FindByName(onlineTasks.Children!, "ObjectExplorerTakeOffline").IsEnabled);
        Assert.False(FindByName(onlineTasks.Children!, "ObjectExplorerBringOnline").IsEnabled);
        Assert.False(FindByName(onlineTasks.Children!, "ObjectExplorerShrink").IsEnabled);
        Assert.Equal(["Database", "Files"], FindByName(onlineTasks.Children!, "ObjectExplorerShrink").Children!.Select(c => c.DefaultLabel).ToArray());
        Assert.True(FindByName(onlineTasks.Children!, "ObjectExplorerBackUp").IsEnabled);
        Assert.True(FindByName(onlineTasks.Children!, "ObjectExplorerRestore").IsEnabled);
        Assert.True(FindByName(FindByName(onlineTasks.Children!, "ObjectExplorerRestore").Children!, "ObjectExplorerRestoreDatabaseSubitem").IsEnabled);
        Assert.Equal(["Database...", "Files and Filegroups...", "Transaction Log..."],
            FindByName(onlineTasks.Children!, "ObjectExplorerRestore").Children!.Select(c => c.DefaultLabel).ToArray());
        Assert.True(FindByName(onlineTasks.Children!, "ObjectExplorerGenerateScripts").IsEnabled);
        Assert.True(FindByName(onlineTasks.Children!, "ObjectExplorerImportFlatFile").IsEnabled);
        Assert.True(FindByName(onlineTasks.Children!, "ObjectExplorerImportData").IsEnabled);
        Assert.True(FindByName(onlineTasks.Children!, "ObjectExplorerExportData").IsEnabled);

        var offlineDb = CreateNode(databases, ObjectExplorerDatabases.CreateDatabaseNode(
            new DatabaseCatalogEntry("Archive", 6, "OFFLINE", false, "MULTI_USER")));
        var offlineTasks = FindByName(ObjectExplorerContextMenuBuilder.Build(offlineDb), "ObjectExplorerTasks").Children!;
        Assert.False(FindByName(offlineTasks, "ObjectExplorerTakeOffline").IsEnabled);
        Assert.True(FindByName(offlineTasks, "ObjectExplorerBringOnline").IsEnabled);
        Assert.False(FindByName(offlineTasks, "ObjectExplorerImportFlatFile").IsEnabled);
        Assert.False(FindByName(offlineTasks, "ObjectExplorerImportData").IsEnabled);
        Assert.False(FindByName(offlineTasks, "ObjectExplorerExportData").IsEnabled);

        var readOnly = CreateNode(databases, ObjectExplorerDatabases.CreateDatabaseNode(
            new DatabaseCatalogEntry("Readonly", 7, "ONLINE", true, "MULTI_USER")));
        var readOnlyTasks = FindByName(ObjectExplorerContextMenuBuilder.Build(readOnly), "ObjectExplorerTasks").Children!;
        Assert.False(FindByName(readOnlyTasks, "ObjectExplorerImportFlatFile").IsEnabled);
        Assert.False(FindByName(readOnlyTasks, "ObjectExplorerImportData").IsEnabled);
        Assert.True(FindByName(readOnlyTasks, "ObjectExplorerExportData").IsEnabled);
    }

    [Fact]
    public void OE004_6_SystemDatabaseHasNoRenameOrDeleteAndRestrictedTasks()
    {
        var server = CreateServerRoot();
        var databases = server.Children[0];
        var sysFolder = CreateNode(databases, ObjectExplorerDatabases.CreateSystemDatabasesFolder());
        var master = CreateNode(sysFolder, ObjectExplorerDatabases.CreateDatabaseNode(
            new DatabaseCatalogEntry("master", 1, "ONLINE", false, "MULTI_USER")));

        var items = ObjectExplorerContextMenuBuilder.Build(master);
        Assert.Equal(
            [
                "New Database...",
                "New Query",
                "Script Database as",
                "---",
                "Tasks",
                "---",
                "Reports",
                "---",
                "Refresh",
                "Properties"
            ],
            items.Select(i => i.DefaultLabel).ToArray());

        Assert.DoesNotContain(items, i => i.Name is "ObjectExplorerRename" or "ObjectExplorerDelete");
        Assert.All(items, item => Assert.False(item.IsDefault));

        var tasks = FindByName(items, "ObjectExplorerTasks").Children!;
        Assert.Equal(
            ["Shrink", "---", "Back Up...", "---", "Generate Scripts..."],
            tasks.Select(c => c.DefaultLabel).ToArray());
    }

    [Fact]
    public void OE004_8_BoldDefaultItemsAppearExactlyOnSection5NodeTypes()
    {
        var server = CreateServerRoot();

        // Expected bold = Properties
        ObjectExplorerNodeKind[] boldPropertiesKinds =
        [
            ObjectExplorerNodeKind.Column,
            ObjectExplorerNodeKind.PrimaryKeyColumn,
            ObjectExplorerNodeKind.ForeignKeyColumn,
            ObjectExplorerNodeKind.ComputedColumn,
            ObjectExplorerNodeKind.Index,
            ObjectExplorerNodeKind.ClusteredIndex,
            ObjectExplorerNodeKind.ColumnStoreIndex,
            ObjectExplorerNodeKind.DisabledIndex,
            ObjectExplorerNodeKind.Statistics,
            ObjectExplorerNodeKind.Login,
            ObjectExplorerNodeKind.DisabledLogin,
            ObjectExplorerNodeKind.User,
            ObjectExplorerNodeKind.DisabledUser,
            ObjectExplorerNodeKind.Role,
            ObjectExplorerNodeKind.ApplicationRole,
            ObjectExplorerNodeKind.Schema,
            ObjectExplorerNodeKind.AgentJob
        ];

        foreach (var kind in boldPropertiesKinds)
        {
            var node = CreateLeafNode(server, kind, ObjectExplorerFolderKind.None);
            var menu = ObjectExplorerContextMenuBuilder.Build(node);
            var bold = Assert.Single(menu, i => i.IsDefault);
            Assert.Equal("Properties", bold.DefaultLabel);
            Assert.Equal(ObjectExplorerDefaultActionKind.Properties, ObjectExplorerContextMenuBuilder.GetDefaultAction(node)?.Kind);
        }

        // Expected bold = Modify
        ObjectExplorerNodeKind[] boldModifyKinds =
        [
            ObjectExplorerNodeKind.PrimaryKey,
            ObjectExplorerNodeKind.UniqueKey,
            ObjectExplorerNodeKind.ForeignKey,
            ObjectExplorerNodeKind.CheckConstraint,
            ObjectExplorerNodeKind.Trigger,
            ObjectExplorerNodeKind.DisabledTrigger
        ];

        foreach (var kind in boldModifyKinds)
        {
            var node = CreateLeafNode(server, kind, ObjectExplorerFolderKind.None);
            var menu = ObjectExplorerContextMenuBuilder.Build(node);
            var bold = Assert.Single(menu, i => i.IsDefault);
            Assert.Equal("Modify", bold.DefaultLabel);
            Assert.Equal(ObjectExplorerDefaultActionKind.Modify, ObjectExplorerContextMenuBuilder.GetDefaultAction(node)?.Kind);
        }

        // Expected bold = View Log
        var errorLog = CreateLeafNode(server, ObjectExplorerNodeKind.ErrorLog, ObjectExplorerFolderKind.None);
        var errorLogBold = Assert.Single(ObjectExplorerContextMenuBuilder.Build(errorLog), i => i.IsDefault);
        Assert.Equal("View Log", errorLogBold.DefaultLabel);

        // Expected NO bold item
        (ObjectExplorerNodeKind Kind, ObjectExplorerFolderKind FolderKind)[] noBoldCases =
        [
            (ObjectExplorerNodeKind.Server, ObjectExplorerFolderKind.Server),
            (ObjectExplorerNodeKind.Folder, ObjectExplorerFolderKind.Databases),
            (ObjectExplorerNodeKind.Folder, ObjectExplorerFolderKind.SystemDatabases),
            (ObjectExplorerNodeKind.Folder, ObjectExplorerFolderKind.DatabaseSnapshots),
            (ObjectExplorerNodeKind.Database, ObjectExplorerFolderKind.Database),
            (ObjectExplorerNodeKind.SystemDatabase, ObjectExplorerFolderKind.Database),
            (ObjectExplorerNodeKind.OfflineDatabase, ObjectExplorerFolderKind.Database),
            (ObjectExplorerNodeKind.Table, ObjectExplorerFolderKind.Table),
            (ObjectExplorerNodeKind.SystemTable, ObjectExplorerFolderKind.Table),
            (ObjectExplorerNodeKind.View, ObjectExplorerFolderKind.View),
            (ObjectExplorerNodeKind.StoredProcedure, ObjectExplorerFolderKind.StoredProcedure),
            (ObjectExplorerNodeKind.ScalarFunction, ObjectExplorerFolderKind.ScalarValuedFunction),
            (ObjectExplorerNodeKind.TableValuedFunction, ObjectExplorerFolderKind.TableValuedFunction),
            (ObjectExplorerNodeKind.AggregateFunction, ObjectExplorerFolderKind.AggregateFunction),
            (ObjectExplorerNodeKind.DefaultConstraint, ObjectExplorerFolderKind.None),
            (ObjectExplorerNodeKind.Parameter, ObjectExplorerFolderKind.None),
            (ObjectExplorerNodeKind.OutputParameter, ObjectExplorerFolderKind.None),
            (ObjectExplorerNodeKind.ReturnValue, ObjectExplorerFolderKind.None),
            (ObjectExplorerNodeKind.Synonym, ObjectExplorerFolderKind.None),
            (ObjectExplorerNodeKind.Sequence, ObjectExplorerFolderKind.None),
            (ObjectExplorerNodeKind.DataType, ObjectExplorerFolderKind.None),
            (ObjectExplorerNodeKind.TableType, ObjectExplorerFolderKind.None),
            (ObjectExplorerNodeKind.Credential, ObjectExplorerFolderKind.None)
        ];

        foreach (var (kind, folderKind) in noBoldCases)
        {
            var node = CreateLeafNode(server, kind, folderKind);
            var menu = ObjectExplorerContextMenuBuilder.Build(node);
            Assert.Null(ObjectExplorerContextMenuBuilder.GetDefaultAction(node));
            Assert.DoesNotContain(menu, i => i.IsDefault);
        }
    }

    [Fact]
    public void OE004_7_ProgrammabilityFolderAndRoutineMenusMatchCapturedOrderAndNoBoldDefault()
    {
        var server = CreateServerRoot();
        var databases = server.Children[0];
        var sales = CreateNode(databases, ObjectExplorerDatabases.CreateDatabaseNode(
            new DatabaseCatalogEntry("Sales", 5, "ONLINE", false, "MULTI_USER")));
        var programmability = CreateNode(sales, ObjectExplorerDatabases.CreateDatabaseChildFolders("Sales")
            .Single(f => f.FolderKind == ObjectExplorerFolderKind.Programmability));

        // Programmability folder (C-PROGRAMMABILITY)
        Assert.Equal(["Refresh"], ObjectExplorerContextMenuBuilder.Build(programmability).Select(i => i.DefaultLabel).ToArray());

        var progFolders = ObjectExplorerProgrammability.CreateProgrammabilityChildFolders("Sales");
        var procsFolder = CreateNode(programmability, progFolders.Single(f => f.FolderKind == ObjectExplorerFolderKind.StoredProcedures));
        var procsMenu = ObjectExplorerContextMenuBuilder.Build(procsFolder);
        Assert.Equal(["New", "---", "Filter", "---", "Refresh"], procsMenu.Select(i => i.DefaultLabel).ToArray());
        Assert.Equal(["Stored Procedure..."], FindByName(procsMenu, "ObjectExplorerNew").Children!.Select(c => c.DefaultLabel).ToArray());
        Assert.All(procsMenu, item => Assert.False(item.IsDefault));

        // System Stored Procedures folder
        var sysProcsFolder = CreateNode(procsFolder, ObjectExplorerProgrammability.CreateSystemStoredProceduresFolder("Sales"));
        Assert.Equal(["Filter", "---", "Refresh"], ObjectExplorerContextMenuBuilder.Build(sysProcsFolder).Select(i => i.DefaultLabel).ToArray());

        // User Stored Procedure (C-PROC)
        var proc = CreateNode(procsFolder, ObjectExplorerProgrammability.CreateStoredProcedureNode(
            "Sales", new StoredProcedureCatalogEntry("dbo", "GetCustomerOrders", 101, IsMsShipped: false)));
        var procMenu = ObjectExplorerContextMenuBuilder.Build(proc);
        Assert.Equal(
            [
                "New Stored Procedure...",
                "Modify",
                "Execute Stored Procedure...",
                "Script Stored Procedure as",
                "View Dependencies",
                "---",
                "Rename",
                "Delete",
                "---",
                "Refresh",
                "Properties"
            ],
            procMenu.Select(i => i.DefaultLabel).ToArray());
        Assert.All(procMenu, item => Assert.False(item.IsDefault));
        Assert.Null(ObjectExplorerContextMenuBuilder.GetDefaultAction(proc));
        Assert.True(ObjectExplorerContextMenuBuilder.CanModifyViaAlterScript(proc));
        Assert.Equal("ModifyObject", FindByName(procMenu, "ObjectExplorerModify").CommandName);

        // System Stored Procedure omits Modify, Rename, Delete
        var sysProc = CreateNode(sysProcsFolder, ObjectExplorerProgrammability.CreateStoredProcedureNode(
            "Sales", new StoredProcedureCatalogEntry("sys", "sp_help", 102, IsMsShipped: true)));
        var sysProcMenu = ObjectExplorerContextMenuBuilder.Build(sysProc);
        Assert.DoesNotContain(sysProcMenu, i => i.Name is "ObjectExplorerModify" or "ObjectExplorerRename" or "ObjectExplorerDelete");
        Assert.False(ObjectExplorerContextMenuBuilder.CanModifyViaAlterScript(sysProc));

        // Functions folder (C-FUNCTIONS): New ▸ (Inline, Multi-statement, Scalar), ---, Refresh (no Filter)
        var functionsFolder = CreateNode(programmability, progFolders.Single(f => f.FolderKind == ObjectExplorerFolderKind.Functions));
        var functionsMenu = ObjectExplorerContextMenuBuilder.Build(functionsFolder);
        Assert.Equal(["New", "---", "Refresh"], functionsMenu.Select(i => i.DefaultLabel).ToArray());
        Assert.Equal(
            [
                "Inline Table-valued Function...",
                "Multi-statement Table-valued Function...",
                "Scalar-valued Function..."
            ],
            FindByName(functionsMenu, "ObjectExplorerNew").Children!.Select(c => c.DefaultLabel).ToArray());

        // Table-valued Functions folder & node (C-TVFS, C-TVF)
        var funcSubfolders = ObjectExplorerProgrammability.CreateFunctionsChildFolders("Sales");
        var tvfsFolder = CreateNode(functionsFolder, funcSubfolders.Single(f => f.FolderKind == ObjectExplorerFolderKind.TableValuedFunctions));
        Assert.Equal(
            [
                "New Inline Table-valued Function...",
                "New Multi-statement Table-valued Function...",
                "---",
                "Filter",
                "---",
                "Refresh"
            ],
            ObjectExplorerContextMenuBuilder.Build(tvfsFolder).Select(i => i.DefaultLabel).ToArray());

        var tvf = CreateNode(tvfsFolder, ObjectExplorerProgrammability.CreateFunctionNode(
            "Sales", new FunctionCatalogEntry("dbo", "fnOrders", 201, "IF")));
        var tvfMenu = ObjectExplorerContextMenuBuilder.Build(tvf);
        Assert.Equal(
            [
                "New Inline Table-valued Function...",
                "New Multi-statement Table-valued Function...",
                "Modify",
                "Script Function as",
                "View Dependencies",
                "---",
                "Rename",
                "Delete",
                "---",
                "Refresh",
                "Properties"
            ],
            tvfMenu.Select(i => i.DefaultLabel).ToArray());
        Assert.All(tvfMenu, item => Assert.False(item.IsDefault));
        Assert.True(ObjectExplorerContextMenuBuilder.CanModifyViaAlterScript(tvf));

        // Scalar-valued Functions folder & node (C-SCALARS, C-SCALAR)
        var scalarsFolder = CreateNode(functionsFolder, funcSubfolders.Single(f => f.FolderKind == ObjectExplorerFolderKind.ScalarValuedFunctions));
        Assert.Equal(
            ["New Scalar-valued Function...", "---", "Filter", "---", "Refresh"],
            ObjectExplorerContextMenuBuilder.Build(scalarsFolder).Select(i => i.DefaultLabel).ToArray());

        var scalar = CreateNode(scalarsFolder, ObjectExplorerProgrammability.CreateFunctionNode(
            "Sales", new FunctionCatalogEntry("dbo", "fnTotal", 202, "FN")));
        var scalarMenu = ObjectExplorerContextMenuBuilder.Build(scalar);
        Assert.Equal(
            [
                "New Scalar-valued Function...",
                "Modify",
                "Script Function as",
                "View Dependencies",
                "---",
                "Rename",
                "Delete",
                "---",
                "Refresh",
                "Properties"
            ],
            scalarMenu.Select(i => i.DefaultLabel).ToArray());
        Assert.All(scalarMenu, item => Assert.False(item.IsDefault));
        Assert.True(ObjectExplorerContextMenuBuilder.CanModifyViaAlterScript(scalar));

        // Parameters folder
        var parametersFolder = CreateNode(proc, ObjectExplorerProgrammability.CreateRoutineChildFolders("Sales", "dbo", "GetCustomerOrders", 101).Single());
        Assert.Equal(["Refresh"], ObjectExplorerContextMenuBuilder.Build(parametersFolder).Select(i => i.DefaultLabel).ToArray());
    }

    [Fact]
    public void OE004_10_ServerAndDatabaseSecurityMenusMatchCapturedOrderAndBoldProperties()
    {
        var server = CreateServerRoot();
        var serverSecurity = server.Children.Single(c => c.FolderKind == ObjectExplorerFolderKind.Security);

        // Server Security folder (C-SRVSECURITY)
        var srvSecMenu = ObjectExplorerContextMenuBuilder.Build(serverSecurity);
        Assert.Equal(["New", "---", "Refresh"], srvSecMenu.Select(i => i.DefaultLabel).ToArray());
        Assert.Equal(["Login...", "Server Role..."], FindByName(srvSecMenu, "ObjectExplorerNew").Children!.Select(c => c.DefaultLabel).ToArray());

        // Logins folder & Login node (C-LOGINS, C-LOGIN)
        var secFolders = ObjectExplorerServerSecurity.CreateSecurityChildFolders();
        var loginsFolder = CreateNode(serverSecurity, secFolders.Single(f => f.FolderKind == ObjectExplorerFolderKind.Logins));
        Assert.Equal(
            ["New Login...", "Filter", "---", "Refresh"],
            ObjectExplorerContextMenuBuilder.Build(loginsFolder).Select(i => i.DefaultLabel).ToArray());

        var login = CreateNode(loginsFolder, ObjectExplorerServerSecurity.CreateLoginNode(
            new ServerLoginCatalogEntry("app_login", 10, "S", IsDisabled: false)));
        var loginMenu = ObjectExplorerContextMenuBuilder.Build(login);
        Assert.Equal(
            ["New Login...", "Script Login as", "---", "Rename", "Delete", "---", "Refresh", "Properties"],
            loginMenu.Select(i => i.DefaultLabel).ToArray());
        Assert.Equal("Properties", Assert.Single(loginMenu, i => i.IsDefault).DefaultLabel);
        Assert.Equal(ObjectExplorerDefaultActionKind.Properties, ObjectExplorerContextMenuBuilder.GetDefaultAction(login)?.Kind);

        // Server Roles folder & user-defined vs fixed Server Role (C-SRVROLES, C-SRVROLE)
        var srvRolesFolder = CreateNode(serverSecurity, secFolders.Single(f => f.FolderKind == ObjectExplorerFolderKind.ServerRoles));
        Assert.Equal(
            ["New Server Role...", "Filter", "---", "Refresh"],
            ObjectExplorerContextMenuBuilder.Build(srvRolesFolder).Select(i => i.DefaultLabel).ToArray());

        var customSrvRole = CreateNode(srvRolesFolder, ObjectExplorerServerSecurity.CreateServerRoleNode(
            new ServerRoleCatalogEntry("app_role", 20, IsFixedRole: false)));
        var customSrvRoleMenu = ObjectExplorerContextMenuBuilder.Build(customSrvRole);
        Assert.Equal(
            ["New Server Role...", "Script Server Role as", "---", "Rename", "Delete", "---", "Refresh", "Properties"],
            customSrvRoleMenu.Select(i => i.DefaultLabel).ToArray());
        Assert.Equal("Properties", Assert.Single(customSrvRoleMenu, i => i.IsDefault).DefaultLabel);

        var fixedSrvRole = CreateNode(srvRolesFolder, ObjectExplorerServerSecurity.CreateServerRoleNode(
            new ServerRoleCatalogEntry("sysadmin", 3, IsFixedRole: true)));
        var fixedSrvRoleMenu = ObjectExplorerContextMenuBuilder.Build(fixedSrvRole);
        Assert.Equal(
            ["New Server Role...", "Script Server Role as", "---", "Refresh", "Properties"],
            fixedSrvRoleMenu.Select(i => i.DefaultLabel).ToArray());
        Assert.DoesNotContain(fixedSrvRoleMenu, i => i.Name is "ObjectExplorerRename" or "ObjectExplorerDelete");
        Assert.Equal("Properties", Assert.Single(fixedSrvRoleMenu, i => i.IsDefault).DefaultLabel);

        // Database Security folder & children (C-DBSECURITY, C-USERS, C-USER, C-DBROLES, Schemas)
        var databases = server.Children[0];
        var sales = CreateNode(databases, ObjectExplorerDatabases.CreateDatabaseNode(
            new DatabaseCatalogEntry("Sales", 5, "ONLINE", false, "MULTI_USER")));
        var dbSecurity = CreateNode(sales, ObjectExplorerDatabases.CreateDatabaseChildFolders("Sales")
            .Single(f => f.FolderKind == ObjectExplorerFolderKind.DatabaseSecurity));

        var dbSecMenu = ObjectExplorerContextMenuBuilder.Build(dbSecurity);
        Assert.Equal(["New", "---", "Refresh"], dbSecMenu.Select(i => i.DefaultLabel).ToArray());
        Assert.Equal(["User...", "Database Role...", "Schema..."], FindByName(dbSecMenu, "ObjectExplorerNew").Children!.Select(c => c.DefaultLabel).ToArray());

        var dbSecFolders = ObjectExplorerDatabaseSecuritySynonymsStorage.CreateDatabaseSecurityChildFolders("Sales");
        var usersFolder = CreateNode(dbSecurity, dbSecFolders.Single(f => f.FolderKind == ObjectExplorerFolderKind.Users));
        Assert.Equal(["New User...", "Filter", "---", "Refresh"], ObjectExplorerContextMenuBuilder.Build(usersFolder).Select(i => i.DefaultLabel).ToArray());

        var user = CreateNode(usersFolder, ObjectExplorerDatabaseSecuritySynonymsStorage.CreateUserNode(
            "Sales", new DatabaseUserCatalogEntry("app_user", 5, "S", HasConnect: true)));
        var userMenu = ObjectExplorerContextMenuBuilder.Build(user);
        Assert.Equal(
            ["New User...", "Script User as", "---", "Rename", "Delete", "---", "Refresh", "Properties"],
            userMenu.Select(i => i.DefaultLabel).ToArray());
        Assert.Equal("Properties", Assert.Single(userMenu, i => i.IsDefault).DefaultLabel);

        var rolesParent = CreateNode(dbSecurity, dbSecFolders.Single(f => f.FolderKind == ObjectExplorerFolderKind.Roles));
        var rolesParentMenu = ObjectExplorerContextMenuBuilder.Build(rolesParent);
        Assert.Equal(["New", "---", "Refresh"], rolesParentMenu.Select(i => i.DefaultLabel).ToArray());
        Assert.Equal(["New Database Role..."], FindByName(rolesParentMenu, "ObjectExplorerNew").Children!.Select(c => c.DefaultLabel).ToArray());

        var roleSubfolders = ObjectExplorerDatabaseSecuritySynonymsStorage.CreateRolesChildFolders("Sales");
        var dbRolesFolder = CreateNode(rolesParent, roleSubfolders.Single(f => f.FolderKind == ObjectExplorerFolderKind.DatabaseRoles));
        Assert.Equal(["New Database Role...", "Filter", "---", "Refresh"], ObjectExplorerContextMenuBuilder.Build(dbRolesFolder).Select(i => i.DefaultLabel).ToArray());

        var customDbRole = CreateNode(dbRolesFolder, ObjectExplorerDatabaseSecuritySynonymsStorage.CreateDatabaseRoleNode(
            "Sales", new DatabaseRoleCatalogEntry("sales_reader", 10, IsFixedRole: false)));
        var customDbRoleMenu = ObjectExplorerContextMenuBuilder.Build(customDbRole);
        Assert.Equal(
            ["New Database Role...", "Script Database Role as", "---", "Delete", "---", "Refresh", "Properties"],
            customDbRoleMenu.Select(i => i.DefaultLabel).ToArray());
        Assert.Equal("Properties", Assert.Single(customDbRoleMenu, i => i.IsDefault).DefaultLabel);

        var fixedDbRole = CreateNode(dbRolesFolder, ObjectExplorerDatabaseSecuritySynonymsStorage.CreateDatabaseRoleNode(
            "Sales", new DatabaseRoleCatalogEntry("db_owner", 16384, IsFixedRole: true)));
        var fixedDbRoleMenu = ObjectExplorerContextMenuBuilder.Build(fixedDbRole);
        Assert.DoesNotContain(fixedDbRoleMenu, i => i.Name == "ObjectExplorerDelete");
        Assert.Equal("Properties", Assert.Single(fixedDbRoleMenu, i => i.IsDefault).DefaultLabel);

        var schemasFolder = CreateNode(dbSecurity, dbSecFolders.Single(f => f.FolderKind == ObjectExplorerFolderKind.Schemas));
        Assert.Equal(["New Schema...", "Filter", "---", "Refresh"], ObjectExplorerContextMenuBuilder.Build(schemasFolder).Select(i => i.DefaultLabel).ToArray());

        var schema = CreateNode(schemasFolder, ObjectExplorerDatabaseSecuritySynonymsStorage.CreateSchemaNode(
            "Sales", new SchemaCatalogEntry("reporting", 6)));
        var schemaMenu = ObjectExplorerContextMenuBuilder.Build(schema);
        Assert.Equal(
            ["Script Schema as", "---", "Delete", "---", "Refresh", "Properties"],
            schemaMenu.Select(i => i.DefaultLabel).ToArray());
        Assert.Equal("Properties", Assert.Single(schemaMenu, i => i.IsDefault).DefaultLabel);
    }

    [Fact]
    public void OE004_NewObjectTemplatesGenerateValidSqlForProgrammabilityAndSecurity()
    {
        var procSql = ObjectExplorerNewObjectTemplates.TryBuildTemplate("NewStoredProcedure", "Sales");
        Assert.NotNull(procSql);
        Assert.StartsWith("USE [Sales]", procSql, StringComparison.Ordinal);
        Assert.Contains("CREATE PROCEDURE", procSql, StringComparison.Ordinal);

        var inlineTvfSql = ObjectExplorerNewObjectTemplates.TryBuildTemplate("NewInlineTableValuedFunction", "Sales");
        Assert.NotNull(inlineTvfSql);
        Assert.Contains("RETURNS TABLE", inlineTvfSql, StringComparison.Ordinal);

        var multiTvfSql = ObjectExplorerNewObjectTemplates.TryBuildTemplate("NewMultiStatementTableValuedFunction", "Sales");
        Assert.NotNull(multiTvfSql);
        Assert.Contains("RETURNS @Result TABLE", multiTvfSql, StringComparison.Ordinal);

        var scalarSql = ObjectExplorerNewObjectTemplates.TryBuildTemplate("NewScalarValuedFunction", "Sales");
        Assert.NotNull(scalarSql);
        Assert.Contains("RETURNS int", scalarSql, StringComparison.Ordinal);

        var srvRoleSql = ObjectExplorerNewObjectTemplates.TryBuildTemplate("NewServerRole", "Sales");
        Assert.NotNull(srvRoleSql);
        Assert.DoesNotContain("USE [Sales]", srvRoleSql, StringComparison.Ordinal);
        Assert.Contains("CREATE SERVER ROLE", srvRoleSql, StringComparison.Ordinal);

        Assert.Contains("CREATE USER", ObjectExplorerNewObjectTemplates.TryBuildTemplate("NewUser", "Sales"), StringComparison.Ordinal);
        Assert.Contains("CREATE ROLE", ObjectExplorerNewObjectTemplates.TryBuildTemplate("NewDatabaseRole", "Sales"), StringComparison.Ordinal);
        Assert.Contains("CREATE SCHEMA", ObjectExplorerNewObjectTemplates.TryBuildTemplate("NewSchema", "Sales"), StringComparison.Ordinal);
        Assert.Null(ObjectExplorerNewObjectTemplates.TryBuildTemplate("UnknownCommand", "Sales"));
    }

    [Fact]
    public void OE004_14_NoMenuContainsPowerShellPoliciesFacetsOrAzureItems()
    {
        var server = CreateServerRoot();

        foreach (var folderKind in Enum.GetValues<ObjectExplorerFolderKind>())
        {
            var node = CreateLeafNode(server, ObjectExplorerNodeKind.Folder, folderKind);
            AssertNoForbiddenItems(ObjectExplorerContextMenuBuilder.Build(node));
        }

        foreach (var nodeKind in Enum.GetValues<ObjectExplorerNodeKind>())
        {
            var folderKind = nodeKind is ObjectExplorerNodeKind.Database or ObjectExplorerNodeKind.SystemDatabase
                or ObjectExplorerNodeKind.OfflineDatabase or ObjectExplorerNodeKind.DatabaseSnapshot
                ? ObjectExplorerFolderKind.Database
                : ObjectExplorerFolderKind.None;
            var node = CreateLeafNode(server, nodeKind, folderKind);
            AssertNoForbiddenItems(ObjectExplorerContextMenuBuilder.Build(node));
        }
    }

    private static void AssertNoForbiddenItems(IReadOnlyList<ObjectExplorerContextMenuItem> items)
    {
        foreach (var item in items)
        {
            foreach (var forbidden in ForbiddenTerms)
            {
                Assert.DoesNotContain(forbidden, item.DefaultLabel, StringComparison.OrdinalIgnoreCase);
                Assert.DoesNotContain(forbidden, item.Name, StringComparison.OrdinalIgnoreCase);
            }

            if (item.Children != null)
                AssertNoForbiddenItems(item.Children);
        }
    }

    private static ObjectExplorerContextMenuItem FindByName(
        IReadOnlyList<ObjectExplorerContextMenuItem> items,
        string name) =>
        Assert.Single(items, i => i.Name == name);

    private static ObjectExplorerNode CreateServerRoot()
    {
        var model = new ObjectExplorerModel();
        var (root, _) = model.ConnectServer(new StubConnection());
        return root;
    }

    private static ObjectExplorerNode CreateNode(ObjectExplorerNode parent, ObjectExplorerNodeDescriptor descriptor)
    {
        var model = new ObjectExplorerModel();
        var (root, _) = model.ConnectServer(new StubConnection());
        var target = parent.FolderKind == ObjectExplorerFolderKind.Server ? root : parent;
        return new ObjectExplorerNode(
            owner: null,
            parent: target,
            connection: target.Connection,
            kind: descriptor.Kind,
            folderKind: descriptor.FolderKind,
            nodeKey: descriptor.Key,
            text: descriptor.Text,
            labelKey: descriptor.LabelKey,
            hasLazyChildren: descriptor.HasLazyChildren,
            supportsFiltering: descriptor.SupportsFiltering,
            databaseName: descriptor.DatabaseName,
            schemaName: descriptor.SchemaName,
            objectName: descriptor.ObjectName,
            objectId: descriptor.ObjectId,
            labelFormatArgument: descriptor.LabelFormatArgument,
            defaultLabelFormat: descriptor.DefaultLabelFormat,
            isFixedRole: descriptor.IsFixedRole);
    }

    private static ObjectExplorerNode CreateLeafNode(
        ObjectExplorerNode parent,
        ObjectExplorerNodeKind kind,
        ObjectExplorerFolderKind folderKind) =>
        new(
            owner: null,
            parent: parent,
            connection: parent.Connection,
            kind: kind,
            folderKind: folderKind,
            nodeKey: $"{folderKind}:{kind}",
            text: "SampleObject",
            hasLazyChildren: false,
            supportsFiltering: folderKind is ObjectExplorerFolderKind.Databases or ObjectExplorerFolderKind.Tables,
            databaseName: "Sales",
            schemaName: "dbo",
            objectName: "SampleObject");

    private sealed class StubConnection : IObjectExplorerConnection
    {
        public ConnectionProfile Profile { get; } = new("srv01", "sa");
        public ServerFacts Facts { get; } = new("srv01", "16.0.4135", "sa");
        public Task<ServerFacts> RefreshFactsAsync(CancellationToken cancellationToken = default) => Task.FromResult(Facts);
        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
